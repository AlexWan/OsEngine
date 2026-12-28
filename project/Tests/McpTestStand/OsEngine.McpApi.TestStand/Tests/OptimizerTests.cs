/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace OsEngine.McpApi.TestStand.Tests
{
    /// <summary>
    /// Tests for optimizer tools (optimizer_*): data config/status, dividends, trade settings,
    /// position support, phases, filters, bot selection, params, threads, start/stop, reports
    /// and a full E2E optimization run. The E2E run uses the persistent data set
    /// 'OptimizerToTestStend' (SBER, VTBR, GAZP, Min30): it is downloaded once via Os.Data
    /// and reused afterwards. Settings are restored after the run.
    /// </summary>
    public class OptimizerTests
    {
        private const string Module = "OPTIMIZER";
        private readonly TestContext _context;

        // сет данных для E2E-прогона оптимизации: качается один раз и остаётся на диске
        private const string DataSetName = "OptimizerToTestStend";
        private const string DataServerType = "MoexDataServer";
        private const string DataSetTimeFrame = "Min30";
        private static readonly string[] DataSetSecurities = new[] { "SBER", "VTBR", "GAZP" };

        private string _originalDateFrom = string.Empty;
        private string _originalDateTo = string.Empty;
        private string _originalSourceType = string.Empty;
        private string _originalSetName = string.Empty;
        private string _originalFolderPath = string.Empty;
        private bool _originalTaxesIsOn;
        private string _originalMarginRegime = "Off";
        private bool _originalFundingMoexIsOn;
        private bool _originalFundingBybitIsOn;
        private bool _originalFundingBinanceIsOn;
        private string _originalFundingMoexTimeZone = string.Empty;
        private string _originalFundingBybitTimeZone = string.Empty;
        private string _originalFundingBinanceTimeZone = string.Empty;
        private bool _fundingConfigCaptured;

        // фиксированное окно в прошлом (3 месяца) для E2E фандинга:
        // у архивных источников (BinanceData/BybitData) данные текущего месяца ещё не полны,
        // а 3 месяца дают больше событий фандинга, чтобы начисление гарантированно случилось
        private static readonly DateTime FundFromUtc = new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc);

        private static readonly DateTime FundToUtc = new DateTime(2026, 11, 30, 23, 59, 59, DateTimeKind.Utc);

        private sealed class FundingExchangeCase
        {
            public string Exchange;
            public string Security;
            public string SecurityClass;
            public string ServerType;
            public string SetName;
        }

        private sealed class FundingFileSnapshot
        {
            public string Path = string.Empty;
            public bool Existed;
            public byte[] Content = Array.Empty<byte>();
        }

        private sealed class FundingRobotSnapshot
        {
            public string PreviousStrategy = string.Empty;
            public bool PreviousIsScript;
            public readonly List<FundingFileSnapshot> Files = new List<FundingFileSnapshot>();
        }

        private string _originalStrategy = string.Empty;
        private bool _originalIsScript;
        private JsonElement _originalTradeSettings;
        private JsonElement _originalPositionSupport;
        private JsonElement _originalPhases;
        private JsonElement _originalFilters;

        public OptimizerTests(TestContext context)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
        }

        public void RunAll()
        {
            _context.PrintModuleHeader(Module);

            if (!EnsureOptimizerDataSet())
            {
                return;
            }

            if (!WaitForOptimizer())
            {
                _context.RecordFail(Module, "optimizer_open", "optimizer master is not available after mode open");
                return;
            }

            TestStrictSpecsContract();

            try
            {
                if (!TestDataGetConfig())
                {
                    return;
                }

                TestDataSetConfig();
                TestDataGetStatus();
                TestDividendsConfig();
                TestFundingConfig();
                TestReport();
                TestTradeSettings();
                TestPositionSupport();
                TestPhases();
                TestFilters();
                TestBotGetSet();
                TestParams();
                TestFundingAccrual();
                TestPassCountAndThreads();
                TestStartStopStatus();
                TestBotSetUnknown();
                TestOptimizerRun();
                TestFixedParamsPreservedInReport();
                TestOptimizerRunScreener();
            }
            finally
            {
                RestoreSettings();
            }
        }

        private bool TestDataGetConfig()
        {
            const string method = "optimizer_data_get_config";
            object request = new { };

            try
            {
                _context.PrintRequest(Module, method, request);
                string response = _context.Client.ToolsCall(method, request);
                _context.PrintResponse(response);

                if (!TryParseConfig(response, method, out JsonElement config))
                {
                    return false;
                }

                string[] requiredFields = new[]
                {
                    "source_type", "set_name", "folder_path", "type_tester_data", "date_from", "date_to"
                };

                foreach (string field in requiredFields)
                {
                    if (!config.TryGetProperty(field, out _))
                    {
                        _context.RecordFail(Module, method, $"{field} missing");
                        return false;
                    }
                }

                _originalDateFrom = config.GetProperty("date_from").GetString() ?? string.Empty;
                _originalDateTo = config.GetProperty("date_to").GetString() ?? string.Empty;
                _originalSourceType = config.GetProperty("source_type").GetString() ?? string.Empty;
                _originalSetName = config.GetProperty("set_name").GetString() ?? string.Empty;
                _originalFolderPath = config.GetProperty("folder_path").GetString() ?? string.Empty;

                _context.RecordPass(Module, method, "config received");
                return true;
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
                return false;
            }
        }

        private void TestDataSetConfig()
        {
            const string method = "optimizer_data_set_config";

            object request = new
            {
                date_from = "2024-01-01T00:00:00",
                date_to = "2024-06-30T00:00:00"
            };

            try
            {
                _context.PrintRequest(Module, method, request);

                // хранилище перезаписывает даты мастера событиями загрузки —
                // применяем повторно, пока значения не закрепятся
                if (!ApplyDataConfigUntilStable(request, null, "2024-01-01", "2024-06-30"))
                {
                    _context.PrintResponse("");
                    _context.RecordFail(Module, method, "dates were not applied");
                    return;
                }

                string response = _context.Client.ToolsCall("optimizer_data_get_config", new { });
                _context.PrintResponse(response);

                _context.RecordPass(Module, method, "dates updated");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private bool ApplyDataConfigUntilStable(object request, string expectedSetName,
            string expectedDateFrom, string expectedDateTo)
        {
            // пока хранилище грузится, его события перезаписывают даты мастера.
            // ждём два стабильных чтения подряд; при откате применяем конфиг заново
            DateTime deadline = DateTime.Now.AddSeconds(180);
            int stableReads = 0;

            _context.Client.ToolsCall("optimizer_data_set_config", request);

            while (DateTime.Now < deadline)
            {
                Thread.Sleep(1500);

                string response = _context.Client.ToolsCall("optimizer_data_get_config", new { });

                if (!IsSuccessResponse(response, out string text) || string.IsNullOrEmpty(text))
                {
                    stableReads = 0;
                    continue;
                }

                try
                {
                    using (JsonDocument document = JsonDocument.Parse(text))
                    {
                        JsonElement config = document.RootElement;

                        bool datesMatch = config.GetProperty("date_from").GetString().StartsWith(expectedDateFrom)
                            && config.GetProperty("date_to").GetString().StartsWith(expectedDateTo);

                        bool setMatches = expectedSetName == null
                            || (config.TryGetProperty("set_name", out JsonElement setNameElement)
                                && setNameElement.GetString() == expectedSetName);

                        if (datesMatch && setMatches)
                        {
                            stableReads++;

                            if (stableReads >= 2)
                            {
                                return true;
                            }
                        }
                        else
                        {
                            stableReads = 0;
                            _context.Client.ToolsCall("optimizer_data_set_config", request);
                        }
                    }
                }
                catch
                {
                    stableReads = 0;
                }
            }

            return false;
        }

        private void TestDataGetStatus()
        {
            const string method = "optimizer_data_get_status";
            object request = new { };

            try
            {
                _context.PrintRequest(Module, method, request);
                string response = _context.Client.ToolsCall(method, request);
                _context.PrintResponse(response);

                if (!TryParseConfig(response, method, out JsonElement config))
                {
                    return;
                }

                string[] requiredFields = new[]
                {
                    "is_loaded", "securities_count", "time_min", "time_max", "available_sets"
                };

                foreach (string field in requiredFields)
                {
                    if (!config.TryGetProperty(field, out _))
                    {
                        _context.RecordFail(Module, method, $"{field} missing");
                        return;
                    }
                }

                _context.RecordPass(Module, method, $"securities={config.GetProperty("securities_count").GetInt32()}");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private void TestDividendsConfig()
        {
            const string getMethod = "optimizer_dividends_get_config";
            const string setMethod = "optimizer_dividends_set_config";

            try
            {
                object getRequest = new { };
                _context.PrintRequest(Module, getMethod, getRequest);
                string getResponse = _context.Client.ToolsCall(getMethod, getRequest);
                _context.PrintResponse(getResponse);

                if (!TryParseConfig(getResponse, getMethod, out JsonElement getConfig))
                {
                    return;
                }

                _originalTaxesIsOn = getConfig.GetProperty("taxes_is_on").GetBoolean();
                _originalMarginRegime = getConfig.GetProperty("margin_regime").GetString() ?? "Off";

                object setRequest = new { taxes_is_on = !_originalTaxesIsOn, margin_regime = "Percent" };
                _context.PrintRequest(Module, setMethod, setRequest);
                string setResponse = _context.Client.ToolsCall(setMethod, setRequest);
                _context.PrintResponse(setResponse);

                if (!TryParseConfig(setResponse, setMethod, out JsonElement setConfig))
                {
                    return;
                }

                if (setConfig.GetProperty("taxes_is_on").GetBoolean() != !_originalTaxesIsOn
                    || setConfig.GetProperty("margin_regime").GetString() != "Percent")
                {
                    _context.RecordFail(Module, setMethod, "dividends config was not applied");
                    return;
                }

                _context.RecordPass(Module, setMethod, "dividends config updated");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, setMethod, error.Message);
            }
        }

        private void TestFundingConfig()
        {
            const string getMethod = "optimizer_funding_get_config";
            const string setMethod = "optimizer_funding_set_config";

            try
            {
                object getRequest = new { };
                _context.PrintRequest(Module, getMethod, getRequest);
                string getResponse = _context.Client.ToolsCall(getMethod, getRequest);
                _context.PrintResponse(getResponse);

                if (!TryParseConfig(getResponse, getMethod, out JsonElement getConfig))
                {
                    return;
                }

                _originalFundingMoexIsOn = getConfig.GetProperty("moex_is_on").GetBoolean();
                _originalFundingBybitIsOn = getConfig.GetProperty("bybit_is_on").GetBoolean();
                _originalFundingBinanceIsOn = getConfig.GetProperty("binance_is_on").GetBoolean();
                _originalFundingMoexTimeZone = getConfig.GetProperty("moex_time_zone").GetString() ?? string.Empty;
                _originalFundingBybitTimeZone = getConfig.GetProperty("bybit_time_zone").GetString() ?? string.Empty;
                _originalFundingBinanceTimeZone = getConfig.GetProperty("binance_time_zone").GetString() ?? string.Empty;
                _fundingConfigCaptured = true;

                string flippedMoexTimeZone = _originalFundingMoexTimeZone == "Russian Standard Time" ? "UTC" : "Russian Standard Time";

                object setRequest = new
                {
                    moex_is_on = !_originalFundingMoexIsOn,
                    bybit_is_on = !_originalFundingBybitIsOn,
                    binance_is_on = !_originalFundingBinanceIsOn,
                    moex_time_zone = flippedMoexTimeZone
                };
                _context.PrintRequest(Module, setMethod, setRequest);
                string setResponse = _context.Client.ToolsCall(setMethod, setRequest);
                _context.PrintResponse(setResponse);

                if (!TryParseConfig(setResponse, setMethod, out JsonElement setConfig))
                {
                    return;
                }

                if (setConfig.GetProperty("moex_is_on").GetBoolean() != !_originalFundingMoexIsOn
                    || setConfig.GetProperty("bybit_is_on").GetBoolean() != !_originalFundingBybitIsOn
                    || setConfig.GetProperty("binance_is_on").GetBoolean() != !_originalFundingBinanceIsOn
                    || setConfig.GetProperty("moex_time_zone").GetString() != flippedMoexTimeZone)
                {
                    _context.RecordFail(Module, setMethod, "funding config was not applied");
                    return;
                }

                string invalidResponse = _context.Client.ToolsCall(setMethod, new
                {
                    moex_is_on = _originalFundingMoexIsOn,
                    moex_time_zone = "InvalidZone"
                });

                if (IsSuccessResponse(invalidResponse, out _))
                {
                    _context.RecordFail(Module, setMethod, "invalid time zone was accepted");
                    return;
                }

                string currentResponse = _context.Client.ToolsCall(getMethod, new { });

                if (!TryParseConfig(currentResponse, getMethod, out JsonElement currentConfig))
                {
                    return;
                }

                bool unchanged = currentConfig.GetProperty("moex_is_on").GetBoolean() == setConfig.GetProperty("moex_is_on").GetBoolean()
                    && currentConfig.GetProperty("bybit_is_on").GetBoolean() == setConfig.GetProperty("bybit_is_on").GetBoolean()
                    && currentConfig.GetProperty("binance_is_on").GetBoolean() == setConfig.GetProperty("binance_is_on").GetBoolean()
                    && currentConfig.GetProperty("moex_time_zone").GetString() == setConfig.GetProperty("moex_time_zone").GetString()
                    && currentConfig.GetProperty("bybit_time_zone").GetString() == setConfig.GetProperty("bybit_time_zone").GetString()
                    && currentConfig.GetProperty("binance_time_zone").GetString() == setConfig.GetProperty("binance_time_zone").GetString();

                if (!unchanged)
                {
                    _context.RecordFail(Module, setMethod, "invalid payload partially changed funding config");
                    return;
                }

                _context.RecordPass(Module, setMethod, "funding config updated; invalid payload left settings unchanged");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, setMethod, error.Message);
            }
            finally
            {
                if (_fundingConfigCaptured)
                {
                    RestoreOriginalFundingConfig();
                }
            }
        }

        private void TestFundingAccrual()
        {
            string exchangeFilter = Environment.GetEnvironmentVariable("OSENGINE_FUNDING_TEST_EXCHANGE") ?? string.Empty;

            FundingExchangeCase[] cases = new[]
            {
                new FundingExchangeCase { Exchange = "MOEX", Security = "CNYRUBF", ServerType = "MoexDataServer", SetName = "McpFundingMoex" },
                new FundingExchangeCase { Exchange = "Bybit", Security = "BTCUSDT.P", ServerType = "BybitData", SetName = "McpFundingBybit" },
                new FundingExchangeCase { Exchange = "Binance", Security = "BTCUSDT", SecurityClass = "FUT_USDT-M_USDT", ServerType = "BinanceData", SetName = "McpFundingBinance" }
            };

            for (int i = 0; i < cases.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(exchangeFilter) == false
                    && string.Equals(cases[i].Exchange, exchangeFilter, StringComparison.OrdinalIgnoreCase) == false)
                {
                    continue;
                }

                RunFundingAccrualCase(cases[i]);
            }
        }

        private void RunFundingAccrualCase(FundingExchangeCase exchangeCase)
        {
            string method = "funding_accrual_" + exchangeCase.Exchange.ToLowerInvariant();

            if (!DownloadFundingForCase(exchangeCase, out string fundingError))
            {
                _context.RecordFail(Module, method, fundingError);
                return;
            }

            if (!DownloadCandlesForCase(exchangeCase, out string candlesError))
            {
                _context.RecordFail(Module, method, candlesError);
                return;
            }

            object dataRequest = new
            {
                source_type = "Set",
                set_name = exchangeCase.SetName,
                date_from = FundFromUtc.ToString("yyyy-MM-dd'T'HH:mm:ss"),
                date_to = FundToUtc.ToString("yyyy-MM-dd'T'HH:mm:ss")
            };

            if (!ApplyDataConfigUntilStable(dataRequest, exchangeCase.SetName, "2026-09-01", "2026-11-30"))
            {
                _context.RecordFail(Module, method, "data config was not applied");
                return;
            }

            if (!WaitForStorageLoaded(1))
            {
                _context.RecordFail(Module, method, "optimizer storage was not loaded");
                return;
            }

            JsonElement originalFundingConfig = default;
            FundingRobotSnapshot robotSnapshot = new FundingRobotSnapshot();

            try
            {
                string fundingConfigResponse = _context.Client.ToolsCall("optimizer_funding_get_config", new { });

                if (!TryParseConfig(fundingConfigResponse, "optimizer_funding_get_config", out JsonElement fundingConfig))
                {
                    return;
                }

                originalFundingConfig = fundingConfig.Clone();
                CaptureFundingRobotSnapshot(robotSnapshot);
                SetFundingCaseConfig(exchangeCase, true);

                // стартовый депозит как в тестере (модуль 10) — объём робота считается от депозита,
                // иначе начисления разойдутся в кратное число раз
                _context.Client.ToolsCall("optimizer_trade_settings_set", new { start_deposit = 1000000 });

                string botResponse = _context.Client.ToolsCall("optimizer_bot_set", new { strategy_name = "SmaTrendSample" });

                if (!TryParseConfig(botResponse, "optimizer_bot_set", out _))
                {
                    _context.RecordFail(Module, method, "failed to select robot");
                    return;
                }

                string tabsResponse = _context.Client.ToolsCall("optimizer_bot_tab_get_config", new { });

                if (!TryParseConfig(tabsResponse, "optimizer_bot_tab_get_config", out JsonElement tabsConfig)
                    || tabsConfig.GetProperty("count").GetInt32() == 0)
                {
                    _context.RecordFail(Module, method, "no tabs in robot");
                    return;
                }

                CaptureFundingTabFiles(robotSnapshot, tabsConfig);

                foreach (JsonElement tab in tabsConfig.GetProperty("tabs").EnumerateArray())
                {
                    string tabName = tab.GetProperty("tab_name").GetString() ?? string.Empty;

                    object tabSetRequest = new
                    {
                        tab_name = tabName,
                        security_name = exchangeCase.Security + ".txt",
                        time_frame = "Min30"
                    };

                    string tabSetResponse = _context.Client.ToolsCall("optimizer_bot_tab_set_config", tabSetRequest);

                    if (!TryParseConfig(tabSetResponse, "optimizer_bot_tab_set_config", out _))
                    {
                        _context.RecordFail(Module, method, "failed to configure robot tab");
                        return;
                    }
                }

                _context.Client.ToolsCall("optimizer_filters_set", new
                {
                    filter_profit_is_on = false,
                    filter_max_draw_down_is_on = false,
                    filter_middle_profit_is_on = false,
                    filter_profit_factor_is_on = false,
                    filter_deals_count_is_on = false
                });

                _context.Client.ToolsCall("optimizer_params_set", new
                {
                    parameters = new object[]
                    {
                        new { name = "Regime", value = "On" },
                        new { name = "Sma length", value = 10, start = 10, stop = 10, step = 1, on = true },
                        new { name = "Base Stop Percent", value = 50m }
                    }
                });

                _context.Client.ToolsCall("optimizer_phases_set", new
                {
                    time_start = FundFromUtc.ToString("yyyy-MM-dd'T'HH:mm:ss"),
                    time_end = FundToUtc.ToString("yyyy-MM-dd'T'HH:mm:ss"),
                    iteration_count = 1,
                    last_in_sample = true
                });

                if (!RunAndGetReportMetrics(out int positionsOn, out decimal profitOn, out TimeSpan durationOn, method))
                {
                    return;
                }

                SetFundingCaseConfig(exchangeCase, false);

                if (!RunAndGetReportMetrics(out int positionsOff, out decimal profitOff, out TimeSpan durationOff, method))
                {
                    return;
                }

                double deltaPercent = durationOff.TotalSeconds > 0
                    ? (durationOn.TotalSeconds - durationOff.TotalSeconds) / durationOff.TotalSeconds * 100
                    : 0;
                string timing = $", time ON={durationOn.TotalSeconds:F3}s, OFF={durationOff.TotalSeconds:F3}s, delta={deltaPercent:F1}%";

                if (positionsOn > positionsOff && profitOn != profitOff)
                {
                    _context.RecordPass(Module, method,
                        $"funding smoke passed on {exchangeCase.Exchange}: positions {positionsOff}->{positionsOn}, profit {profitOff}->{profitOn}{timing}");
                }
                else
                {
                    _context.RecordFail(Module, method,
                        $"funding smoke found no accrual on {exchangeCase.Exchange}: positions {positionsOff}->{positionsOn}, profit {profitOff}->{profitOn}{timing}");
                }

                if (exchangeCase.Exchange == "Bybit")
                {
                    RunFundingRobotAutoSmoke(exchangeCase, robotSnapshot);
                }
            }
            catch (Exception error)
            {
                _context.RecordFail(Module, method, error.Message);
            }
            finally
            {
                RestoreFundingRobotSnapshot(robotSnapshot);

                if (originalFundingConfig.ValueKind == JsonValueKind.Object)
                {
                    RestoreFundingConfig(originalFundingConfig, "funding case " + exchangeCase.Exchange);
                }
            }
        }

        private void RunFundingRobotAutoSmoke(FundingExchangeCase exchangeCase, FundingRobotSnapshot robotSnapshot)
        {
            const string method = "funding_robot_auto_optimizer";

            try
            {
                string botResponse = _context.Client.ToolsCall("optimizer_bot_set", new { strategy_name = "FundingHistoryScreener" });

                if (!TryParseConfig(botResponse, "optimizer_bot_set", out _))
                {
                    _context.RecordFail(Module, method, "failed to select FundingHistoryScreener");
                    return;
                }

                string tabsResponse = _context.Client.ToolsCall("optimizer_bot_tab_get_config", new { });

                if (!TryParseConfig(tabsResponse, "optimizer_bot_tab_get_config", out JsonElement tabsConfig)
                    || tabsConfig.GetProperty("count").GetInt32() == 0)
                {
                    _context.RecordFail(Module, method, "no screener tabs in FundingHistoryScreener");
                    return;
                }

                CaptureFundingTabFiles(robotSnapshot, tabsConfig);

                foreach (JsonElement tab in tabsConfig.GetProperty("tabs").EnumerateArray())
                {
                    string tabName = tab.GetProperty("tab_name").GetString() ?? string.Empty;
                    string tabSetResponse = _context.Client.ToolsCall("optimizer_bot_tab_set_config", new
                    {
                        tab_name = tabName,
                        time_frame = "Min30",
                        securities = new object[]
                        {
                            new { name = exchangeCase.Security + ".txt", class_name = "", is_on = true }
                        }
                    });

                    if (!TryParseConfig(tabSetResponse, "optimizer_bot_tab_set_config", out _))
                    {
                        _context.RecordFail(Module, method, "failed to configure FundingHistoryScreener tab");
                        return;
                    }
                }

                string paramsResponse = _context.Client.ToolsCall("optimizer_params_set", new
                {
                    parameters = new object[]
                    {
                        new { name = "Regime", value = "On" },
                        new { name = "Funding exchange", value = "Auto" },
                        new { name = "Min history count", value = 1 },
                        new { name = "Min average abs funding", value = 0m },
                        new { name = "Max settled age days", value = 500 }
                    }
                });

                if (!TryParseConfig(paramsResponse, "optimizer_params_set", out _))
                {
                    _context.RecordFail(Module, method, "failed to configure FundingHistoryScreener parameters");
                    return;
                }

                if (!RunAndGetReportMetrics(out int positions, out decimal profit, out TimeSpan duration, method))
                {
                    return;
                }

                if (positions > 0)
                {
                    _context.RecordPass(Module, method,
                        $"Auto resolved Bybit set metadata, positions={positions}, time={duration.TotalSeconds:F3}s");
                }
                else
                {
                    _context.RecordFail(Module, method, "Auto produced no trades in optimizer");
                }
            }
            catch (Exception error)
            {
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private void SetFundingCaseConfig(FundingExchangeCase exchangeCase, bool enabled)
        {
            string response = _context.Client.ToolsCall("optimizer_funding_set_config", new
            {
                moex_is_on = enabled && exchangeCase.Exchange == "MOEX",
                bybit_is_on = enabled && exchangeCase.Exchange == "Bybit",
                binance_is_on = enabled && exchangeCase.Exchange == "Binance",
                moex_time_zone = "Russian Standard Time",
                bybit_time_zone = "UTC",
                binance_time_zone = "UTC"
            });

            if (!IsSuccessResponse(response, out _))
            {
                throw new InvalidOperationException("optimizer_funding_set_config failed: " + response);
            }
        }

        private void CaptureFundingRobotSnapshot(FundingRobotSnapshot snapshot)
        {
            string response = _context.Client.ToolsCall("optimizer_bot_get", new { });

            if (!IsSuccessResponse(response, out string text))
            {
                throw new InvalidOperationException("optimizer_bot_get failed before funding smoke: " + response);
            }

            using (JsonDocument document = JsonDocument.Parse(text))
            {
                JsonElement root = document.RootElement;
                snapshot.PreviousStrategy = root.GetProperty("strategy_name").GetString() ?? string.Empty;
                snapshot.PreviousIsScript = root.GetProperty("is_script").GetBoolean();
            }

            string engineDirectory = GetFundingEngineDirectory();
            snapshot.Files.Add(CaptureFundingFile(Path.Combine(engineDirectory, "SmaTrendSample_StandartOptimizerParameters.txt")));
            snapshot.Files.Add(CaptureFundingFile(Path.Combine(engineDirectory, "SmaTrendSample_StandartOptimizerParametersOnOff.txt")));
            snapshot.Files.Add(CaptureFundingFile(Path.Combine(engineDirectory, "FundingHistoryScreener_StandartOptimizerParameters.txt")));
            snapshot.Files.Add(CaptureFundingFile(Path.Combine(engineDirectory, "FundingHistoryScreener_StandartOptimizerParametersOnOff.txt")));
        }

        private void CaptureFundingTabFiles(FundingRobotSnapshot snapshot, JsonElement tabsConfig)
        {
            string engineDirectory = GetFundingEngineDirectory();

            foreach (JsonElement tab in tabsConfig.GetProperty("tabs").EnumerateArray())
            {
                string tabName = tab.GetProperty("tab_name").GetString() ?? string.Empty;

                if (string.IsNullOrWhiteSpace(tabName))
                {
                    throw new InvalidOperationException("Funding smoke found a tab with empty tab_name");
                }

                snapshot.Files.Add(CaptureFundingFile(Path.Combine(engineDirectory, tabName + "ConnectorPrime.txt")));
                snapshot.Files.Add(CaptureFundingFile(Path.Combine(engineDirectory, tabName + "TimeFrameBuilder.txt")));

                if (tab.TryGetProperty("tab_type", out JsonElement tabType)
                    && tabType.GetString() == "Screener")
                {
                    snapshot.Files.Add(CaptureFundingFile(Path.Combine(engineDirectory, tabName + "ScreenerSet.txt")));
                }
            }
        }

        private string GetFundingEngineDirectory()
        {
            string binDirectory = Path.GetDirectoryName(_context.OsEnginePath) ?? string.Empty;
            return Path.Combine(binDirectory, "Engine");
        }

        private FundingFileSnapshot CaptureFundingFile(string path)
        {
            FundingFileSnapshot snapshot = new FundingFileSnapshot();
            snapshot.Path = path;
            snapshot.Existed = File.Exists(path);

            if (snapshot.Existed)
            {
                snapshot.Content = File.ReadAllBytes(path);
            }

            return snapshot;
        }

        private void RestoreFundingRobotSnapshot(FundingRobotSnapshot snapshot)
        {
            if (string.IsNullOrWhiteSpace(snapshot.PreviousStrategy) == false)
            {
                RestoreCall("funding temporary strategy", "optimizer_bot_set", new { strategy_name = "TwoTimeFramesBot" });
            }

            for (int i = 0; i < snapshot.Files.Count; i++)
            {
                try
                {
                    RestoreFundingFile(snapshot.Files[i]);
                }
                catch (Exception error)
                {
                    Console.WriteLine($"  [OPTIMIZER] WARNING: restore funding file '{snapshot.Files[i].Path}' failed: {error.Message}");
                }
            }

            if (string.IsNullOrWhiteSpace(snapshot.PreviousStrategy) == false
                && snapshot.PreviousStrategy != "TwoTimeFramesBot")
            {
                RestoreCall("funding previous strategy", "optimizer_bot_set", new
                {
                    strategy_name = snapshot.PreviousStrategy,
                    is_script = snapshot.PreviousIsScript
                });
            }
        }

        private void RestoreFundingFile(FundingFileSnapshot snapshot)
        {
            if (snapshot.Existed)
            {
                File.WriteAllBytes(snapshot.Path, snapshot.Content);
            }
            else if (File.Exists(snapshot.Path))
            {
                File.Delete(snapshot.Path);
            }
        }

        private bool DownloadFundingForCase(FundingExchangeCase exchangeCase, out string error)
        {
            error = string.Empty;

            try
            {
                string start = _context.Client.ToolsCall("wiki_funding_download_start", new
                {
                    exchange = exchangeCase.Exchange,
                    securities = new[] { exchangeCase.Security },
                    mode = "Range",
                    date_from = FundFromUtc.ToString("o"),
                    date_to = FundToUtc.ToString("o")
                });

                if (!IsSuccessResponse(start, out _))
                {
                    error = "wiki_funding_download_start failed for " + exchangeCase.Security + ": " + start;
                    return false;
                }

                DateTime deadline = DateTime.Now.AddSeconds(120);
                string lastStatus = string.Empty;

                while (DateTime.Now < deadline)
                {
                    string status = _context.Client.ToolsCall("wiki_funding_download_status", new { });

                    if (IsSuccessResponse(status, out string statusText))
                    {
                        lastStatus = statusText;

                        using (JsonDocument document = JsonDocument.Parse(statusText))
                        {
                            JsonElement root = document.RootElement;

                            if (root.TryGetProperty("is_running", out JsonElement isRunning)
                                && !isRunning.GetBoolean())
                            {
                                bool success = root.TryGetProperty("success", out JsonElement successElement)
                                    && successElement.ValueKind == JsonValueKind.True;

                                if (!success)
                                {
                                    error = "funding download failed for " + exchangeCase.Security + ": " + statusText;
                                    return false;
                                }

                                if (root.TryGetProperty("no_data", out JsonElement noData)
                                    && noData.ValueKind == JsonValueKind.Array)
                                {
                                    foreach (JsonElement item in noData.EnumerateArray())
                                    {
                                        if (string.Equals(item.GetString(), exchangeCase.Security, StringComparison.OrdinalIgnoreCase))
                                        {
                                            error = "funding download returned no_data for " + exchangeCase.Security + ": " + statusText;
                                            return false;
                                        }
                                    }
                                }

                                return VerifyFundingHistory(exchangeCase, out error);
                            }
                        }
                    }

                    Thread.Sleep(1000);
                }

                error = "timeout waiting funding download for " + exchangeCase.Security + ". Last status: " + lastStatus;
                return false;
            }
            catch (Exception exception)
            {
                error = "funding download exception for " + exchangeCase.Security + ": " + exception;
                return false;
            }
        }

        private bool VerifyFundingHistory(FundingExchangeCase exchangeCase, out string error)
        {
            error = string.Empty;
            string response = _context.Client.ToolsCall("wiki_funding_get_history", new
            {
                security_name = exchangeCase.Security,
                exchange = exchangeCase.Exchange,
                date_from = FundFromUtc.ToString("o"),
                date_to = FundToUtc.ToString("o"),
                limit = 1,
                refresh = true
            });

            if (!IsSuccessResponse(response, out string text))
            {
                error = "wiki_funding_get_history failed for " + exchangeCase.Security + ": " + response;
                return false;
            }

            using (JsonDocument document = JsonDocument.Parse(text))
            {
                int count = document.RootElement.TryGetProperty("count", out JsonElement countElement)
                    ? countElement.GetInt32()
                    : 0;

                if (count == 0)
                {
                    error = "funding history is empty after download for " + exchangeCase.Security + ": " + text;
                    return false;
                }
            }

            return true;
        }

        private bool DownloadCandlesForCase(FundingExchangeCase exchangeCase, out string error)
        {
            error = string.Empty;

            try
            {
                // в режиме оптимизатора OsData недоступен — перезапускаем процесс в главное окно
                _context.RestartOsEngine(string.Empty);
                _context.Client.ToolsCall("terminal_open_mode", new { mode = "data" });

                if (!WaitForOsDataMode())
                {
                    error = "OsData mode is not available for " + exchangeCase.Security;
                    return false;
                }

                _context.Client.ToolsCall("server_management_activate", new { type = exchangeCase.ServerType });
                Thread.Sleep(2000);
                _context.Client.ToolsCall("server_instance_connect", new { type = exchangeCase.ServerType, number = 0 });

                if (!WaitForServerSecuritiesForFunding(exchangeCase.ServerType))
                {
                    error = "no securities from " + exchangeCase.ServerType + " for " + exchangeCase.Security;
                    return false;
                }

                try { _context.Client.ToolsCall("data_set_off", new { name = exchangeCase.SetName }); } catch { }
                try { _context.Client.ToolsCall("data_delete_set", new { name = exchangeCase.SetName }); } catch { }

                string create = _context.Client.ToolsCall("data_create_set", new
                {
                    name = exchangeCase.SetName,
                    source = exchangeCase.ServerType,
                    source_name = exchangeCase.ServerType,
                    timeframes = new[] { "Min30" },
                    date_from = FundFromUtc.ToString("yyyy-MM-dd'T'HH:mm:ss"),
                    date_to = FundToUtc.ToString("yyyy-MM-dd'T'HH:mm:ss")
                });

                if (!IsSuccessResponse(create, out _))
                {
                    error = "data_create_set failed for " + exchangeCase.SetName + ": " + create;
                    return false;
                }

                object securityInput;

                if (string.IsNullOrEmpty(exchangeCase.SecurityClass))
                {
                    securityInput = new { name = exchangeCase.Security };
                }
                else
                {
                    securityInput = new { name = exchangeCase.Security, @class = exchangeCase.SecurityClass };
                }

                string add = _context.Client.ToolsCall("data_set_securities_add", new
                {
                    name = exchangeCase.SetName,
                    securities = new object[] { securityInput }
                });

                if (!IsSuccessResponse(add, out _))
                {
                    error = "data_set_securities_add failed for " + exchangeCase.Security + ": " + add;
                    return false;
                }

                string setOn = _context.Client.ToolsCall("data_set_on", new { name = exchangeCase.SetName });

                if (!IsSuccessResponse(setOn, out _))
                {
                    error = "data_set_on failed for " + exchangeCase.SetName + ": " + setOn;
                    return false;
                }

                bool loaded = WaitForFundingSetLoaded(exchangeCase.SetName, exchangeCase.Security, out error);
                _context.Client.ToolsCall("data_set_off", new { name = exchangeCase.SetName });
                return loaded;
            }
            catch (Exception exception)
            {
                error = "candle download exception for " + exchangeCase.Security + ": " + exception;
                return false;
            }
            finally
            {
                // возвращаем процесс в режим оптимизатора
                _context.RestartOsEngine("-optimizer");

                // ждём готовность мастера оптимизатора, иначе следующий тест
                // упирается в "Optimizer mode is not open" (особенно при быстром падении скачивания)
                if (!WaitForOptimizer())
                {
                    Console.WriteLine("  [OPTIMIZER] WARNING: optimizer master is not ready after funding data download");
                }
            }
        }

        private bool WaitForServerSecuritiesForFunding(string serverType)
        {
            DateTime deadline = DateTime.Now.AddSeconds(120);

            while (DateTime.Now < deadline)
            {
                string response = _context.Client.ToolsCall("server_instance_get_securities", new { type = serverType });

                if (IsSuccessResponse(response, out string text))
                {
                    using (JsonDocument document = JsonDocument.Parse(text))
                    {
                        if (document.RootElement.TryGetProperty("count", out JsonElement countElement)
                            && countElement.GetInt32() > 0)
                        {
                            return true;
                        }
                    }
                }

                Thread.Sleep(2000);
            }

            return false;
        }

        private bool WaitForFundingSetLoaded(string setName, string security, out string error)
        {
            error = string.Empty;
            DateTime deadline = DateTime.Now.AddSeconds(600);
            int zeroSeconds = 0;
            decimal lastPercent = 0;
            string lastStatus = string.Empty;
            int lastObjectsCount = 0;

            while (DateTime.Now < deadline)
            {
                string setResponse = _context.Client.ToolsCall("data_get_set_status", new { name = setName });

                if (IsSuccessResponse(setResponse, out string setText))
                {
                    using (JsonDocument document = JsonDocument.Parse(setText))
                    {
                        if (document.RootElement.TryGetProperty("percent_load", out JsonElement percentElement)
                            && percentElement.ValueKind == JsonValueKind.Number)
                        {
                            lastPercent = percentElement.GetDecimal();
                        }
                    }
                }

                string securityResponse = _context.Client.ToolsCall("data_get_security_status", new
                {
                    name = setName,
                    security = security,
                    timeframe = "Min30"
                });

                if (IsSuccessResponse(securityResponse, out string securityText))
                {
                    using (JsonDocument document = JsonDocument.Parse(securityText))
                    {
                        lastStatus = document.RootElement.TryGetProperty("status", out JsonElement statusElement)
                            ? statusElement.GetString() ?? string.Empty
                            : string.Empty;

                        lastObjectsCount = document.RootElement.TryGetProperty("objects_count", out JsonElement objectsElement)
                            ? objectsElement.GetInt32()
                            : 0;
                    }
                }

                if (lastPercent >= 100m && lastObjectsCount > 0)
                {
                    return true;
                }

                zeroSeconds = lastPercent > 0m || lastObjectsCount > 0 ? 0 : zeroSeconds + 3;

                // архивные источники (BinanceData/BybitData) листируют S3 + качают месячный zip —
                // первая свеча может появиться заметно позже
                if (zeroSeconds >= 180)
                {
                    break;
                }

                Thread.Sleep(3000);
            }

            error = $"timeout waiting set '{setName}' security '{security}': "
                + $"percent_load={lastPercent}, status={lastStatus}, objects_count={lastObjectsCount}";
            return false;
        }

        private bool RunAndGetReportMetrics(out int positions, out decimal profit, out TimeSpan duration, string method)
        {
            positions = 0;
            profit = 0m;
            duration = TimeSpan.Zero;

            Stopwatch stopwatch = Stopwatch.StartNew();
            string startResponse = _context.Client.ToolsCall("optimizer_start", new { });

            if (!TryParseConfig(startResponse, "optimizer_start", out JsonElement startConfig)
                || startConfig.GetProperty("started").GetBoolean() != true)
            {
                stopwatch.Stop();
                duration = stopwatch.Elapsed;
                _context.RecordFail(Module, method, "optimization was not started");
                return false;
            }

            bool finished = WaitForOptimizationEnd();
            stopwatch.Stop();
            duration = stopwatch.Elapsed;

            if (!finished)
            {
                _context.RecordFail(Module, method, "optimization did not finish in time");
                return false;
            }

            string reportResponse = _context.Client.ToolsCall("optimizer_get_report", new { });

            if (!TryParseConfig(reportResponse, "optimizer_get_report", out JsonElement reportConfig))
            {
                return false;
            }

            foreach (JsonElement faze in reportConfig.GetProperty("fazes").EnumerateArray())
            {
                foreach (JsonElement report in faze.GetProperty("reports").EnumerateArray())
                {
                    positions += report.GetProperty("positions_count").GetInt32();
                    profit += report.GetProperty("total_profit").GetDecimal();
                }
            }

            return true;
        }

        private void TestTradeSettings()
        {
            const string getMethod = "optimizer_trade_settings_get";
            const string setMethod = "optimizer_trade_settings_set";

            try
            {
                object getRequest = new { };
                _context.PrintRequest(Module, getMethod, getRequest);
                string getResponse = _context.Client.ToolsCall(getMethod, getRequest);
                _context.PrintResponse(getResponse);

                if (!TryParseConfig(getResponse, getMethod, out JsonElement getConfig))
                {
                    return;
                }

                string[] requiredFields = new[]
                {
                    "commission_type", "commission_value", "order_execution_type",
                    "market_slippage_steps",
                    "slippage_to_simple_order", "slippage_to_stop_order", "start_deposit"
                };

                foreach (string field in requiredFields)
                {
                    if (!getConfig.TryGetProperty(field, out _))
                    {
                        _context.RecordFail(Module, getMethod, $"{field} missing");
                        return;
                    }
                }

                _originalTradeSettings = getConfig.Clone();

                object setRequest = new
                {
                    commission_type = "Percent",
                    commission_value = 0.05m,
                    order_execution_type = "Intersection",
                    market_slippage_steps = 3,
                    slippage_to_simple_order = 2,
                    slippage_to_stop_order = 3,
                    start_deposit = 250000m
                };

                _context.PrintRequest(Module, setMethod, setRequest);
                string setResponse = _context.Client.ToolsCall(setMethod, setRequest);
                _context.PrintResponse(setResponse);

                if (!TryParseConfig(setResponse, setMethod, out JsonElement setConfig))
                {
                    return;
                }

                if (setConfig.GetProperty("commission_type").GetString() != "Percent"
                    || setConfig.GetProperty("commission_value").GetDecimal() != 0.05m
                    || setConfig.GetProperty("order_execution_type").GetString() != "Intersection"
                    || setConfig.GetProperty("market_slippage_steps").GetInt32() != 3
                    || setConfig.GetProperty("slippage_to_simple_order").GetInt32() != 2
                    || setConfig.GetProperty("slippage_to_stop_order").GetInt32() != 3
                    || setConfig.GetProperty("start_deposit").GetDecimal() != 250000m)
                {
                    _context.RecordFail(Module, setMethod, "trade settings were not applied");
                    return;
                }

                object invalidPayload = new
                {
                    market_slippage_steps = -1,
                    slippage_to_simple_order = 99
                };
                string invalidResponse = _context.Client.ToolsCall(setMethod, invalidPayload);
                if (!invalidResponse.Contains("market_slippage_steps", StringComparison.OrdinalIgnoreCase)
                    || !invalidResponse.Contains("non-negative", StringComparison.OrdinalIgnoreCase))
                {
                    _context.RecordFail(Module, setMethod, "negative market_slippage_steps was not rejected");
                    return;
                }

                string verifyResponse = _context.Client.ToolsCall(getMethod, new { });
                JsonElement verifyConfig;
                if (!TryParseConfig(verifyResponse, getMethod, out verifyConfig)
                    || verifyConfig.GetProperty("market_slippage_steps").GetInt32() != 3
                    || verifyConfig.GetProperty("slippage_to_simple_order").GetInt32() != 2)
                {
                    _context.RecordFail(Module, setMethod, "negative market_slippage_steps mutated state");
                    return;
                }

                _context.RecordPass(Module, setMethod, "trade settings updated");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, setMethod, error.Message);
            }
        }

        private void TestPositionSupport()
        {
            const string getMethod = "optimizer_position_support_get";
            const string setMethod = "optimizer_position_support_set";

            try
            {
                object getRequest = new { };
                _context.PrintRequest(Module, getMethod, getRequest);
                string getResponse = _context.Client.ToolsCall(getMethod, getRequest);
                _context.PrintResponse(getResponse);

                if (!TryParseConfig(getResponse, getMethod, out JsonElement getConfig))
                {
                    return;
                }

                string[] requiredFields = new[]
                {
                    "stop_is_on", "stop_distance", "profit_is_on", "second_to_open",
                    "setback_to_open_position", "setback_to_close_position",
                    "double_exit_is_on", "values_type", "order_type_time", "limits_maker_only"
                };

                foreach (string field in requiredFields)
                {
                    if (!getConfig.TryGetProperty(field, out _))
                    {
                        _context.RecordFail(Module, getMethod, $"{field} missing");
                        return;
                    }
                }

                _originalPositionSupport = getConfig.Clone();

                object setRequest = new
                {
                    stop_is_on = true,
                    stop_distance = 42m,
                    second_to_open_is_on = true,
                    second_to_open = 77,
                    setback_to_open_is_on = true,
                    setback_to_open_position = 9m,
                    setback_to_close_is_on = true,
                    setback_to_close_position = 21m,
                    limits_maker_only = true
                };

                _context.PrintRequest(Module, setMethod, setRequest);
                string setResponse = _context.Client.ToolsCall(setMethod, setRequest);
                _context.PrintResponse(setResponse);

                if (!TryParseConfig(setResponse, setMethod, out JsonElement setConfig))
                {
                    return;
                }

                if (setConfig.GetProperty("stop_is_on").GetBoolean() != true
                    || setConfig.GetProperty("stop_distance").GetDecimal() != 42m
                    || setConfig.GetProperty("second_to_open").GetDouble() != 77
                    || setConfig.GetProperty("setback_to_open_position").GetDecimal() != 9m
                    || setConfig.GetProperty("setback_to_close_position").GetDecimal() != 21m
                    || setConfig.GetProperty("limits_maker_only").GetBoolean() != true)
                {
                    _context.RecordFail(Module, setMethod, "position support was not applied");
                    return;
                }

                _context.RecordPass(Module, setMethod, "position support updated");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, setMethod, error.Message);
            }
        }

        private void TestPhases()
        {
            const string getMethod = "optimizer_phases_get";
            const string setMethod = "optimizer_phases_set";

            try
            {
                object getRequest = new { };
                _context.PrintRequest(Module, getMethod, getRequest);
                string getResponse = _context.Client.ToolsCall(getMethod, getRequest);
                _context.PrintResponse(getResponse);

                if (!TryParseConfig(getResponse, getMethod, out JsonElement getConfig))
                {
                    return;
                }

                string[] requiredFields = new[]
                {
                    "time_start", "time_end", "iteration_count", "percent_on_filtration",
                    "last_in_sample", "fazes"
                };

                foreach (string field in requiredFields)
                {
                    if (!getConfig.TryGetProperty(field, out _))
                    {
                        _context.RecordFail(Module, getMethod, $"{field} missing");
                        return;
                    }
                }

                _originalPhases = getConfig.Clone();

                object setRequest = new
                {
                    iteration_count = 2,
                    percent_on_filtration = 25m,
                    last_in_sample = false
                };

                _context.PrintRequest(Module, setMethod, setRequest);
                string setResponse = _context.Client.ToolsCall(setMethod, setRequest);
                _context.PrintResponse(setResponse);

                if (!TryParseConfig(setResponse, setMethod, out JsonElement setConfig))
                {
                    return;
                }

                if (setConfig.GetProperty("iteration_count").GetInt32() != 2
                    || setConfig.GetProperty("percent_on_filtration").GetDecimal() != 25m
                    || setConfig.GetProperty("last_in_sample").GetBoolean() != false)
                {
                    _context.RecordFail(Module, setMethod, "phases were not applied");
                    return;
                }

                // при 2 итерациях и выключенном last_in_sample должно быть 4 фазы
                if (setConfig.GetProperty("fazes_count").GetInt32() != 4)
                {
                    _context.RecordFail(Module, setMethod, $"expected 4 rebuilt fazes, got {setConfig.GetProperty("fazes_count").GetInt32()}");
                    return;
                }

                _context.RecordPass(Module, setMethod, "phases updated and rebuilt");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, setMethod, error.Message);
            }
        }

        private void TestFilters()
        {
            const string getMethod = "optimizer_filters_get";
            const string setMethod = "optimizer_filters_set";

            try
            {
                object getRequest = new { };
                _context.PrintRequest(Module, getMethod, getRequest);
                string getResponse = _context.Client.ToolsCall(getMethod, getRequest);
                _context.PrintResponse(getResponse);

                if (!TryParseConfig(getResponse, getMethod, out JsonElement getConfig))
                {
                    return;
                }

                string[] requiredFields = new[]
                {
                    "filter_profit_value", "filter_profit_is_on",
                    "filter_max_draw_down_value", "filter_max_draw_down_is_on",
                    "filter_middle_profit_value", "filter_profit_factor_value",
                    "filter_deals_count_value", "filter_deals_count_is_on"
                };

                foreach (string field in requiredFields)
                {
                    if (!getConfig.TryGetProperty(field, out _))
                    {
                        _context.RecordFail(Module, getMethod, $"{field} missing");
                        return;
                    }
                }

                _originalFilters = getConfig.Clone();

                object setRequest = new
                {
                    filter_profit_value = 15m,
                    filter_profit_is_on = true,
                    filter_deals_count_value = 7,
                    filter_deals_count_is_on = true
                };

                _context.PrintRequest(Module, setMethod, setRequest);
                string setResponse = _context.Client.ToolsCall(setMethod, setRequest);
                _context.PrintResponse(setResponse);

                if (!TryParseConfig(setResponse, setMethod, out JsonElement setConfig))
                {
                    return;
                }

                if (setConfig.GetProperty("filter_profit_value").GetDecimal() != 15m
                    || setConfig.GetProperty("filter_profit_is_on").GetBoolean() != true
                    || setConfig.GetProperty("filter_deals_count_value").GetInt32() != 7
                    || setConfig.GetProperty("filter_deals_count_is_on").GetBoolean() != true)
                {
                    _context.RecordFail(Module, setMethod, "filters were not applied");
                    return;
                }

                _context.RecordPass(Module, setMethod, "filters updated");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, setMethod, error.Message);
            }
        }

        private void TestBotGetSet()
        {
            const string getMethod = "optimizer_bot_get";
            const string setMethod = "optimizer_bot_set";

            try
            {
                object getRequest = new { };
                _context.PrintRequest(Module, getMethod, getRequest);
                string getResponse = _context.Client.ToolsCall(getMethod, getRequest);
                _context.PrintResponse(getResponse);

                if (!TryParseConfig(getResponse, getMethod, out JsonElement getConfig))
                {
                    return;
                }

                _originalStrategy = getConfig.GetProperty("strategy_name").GetString() ?? string.Empty;
                _originalIsScript = getConfig.GetProperty("is_script").GetBoolean();

                object setRequest = new { strategy_name = "TwoTimeFramesBot" };
                _context.PrintRequest(Module, setMethod, setRequest);
                string setResponse = _context.Client.ToolsCall(setMethod, setRequest);
                _context.PrintResponse(setResponse);

                if (!TryParseConfig(setResponse, setMethod, out JsonElement setConfig))
                {
                    return;
                }

                if (setConfig.GetProperty("strategy_name").GetString() != "TwoTimeFramesBot"
                    || setConfig.GetProperty("is_loaded").GetBoolean() != true)
                {
                    _context.RecordFail(Module, setMethod, "robot was not selected");
                    return;
                }

                _context.RecordPass(Module, setMethod, "robot selected and loaded");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, setMethod, error.Message);
            }
        }

        private void TestParams()
        {
            const string getMethod = "optimizer_params_get";
            const string setMethod = "optimizer_params_set";
            const string resetMethod = "optimizer_params_reset";

            try
            {
                object getRequest = new { };
                _context.PrintRequest(Module, getMethod, getRequest);
                string getResponse = _context.Client.ToolsCall(getMethod, getRequest);
                _context.PrintResponse(getResponse);

                if (!TryParseConfig(getResponse, getMethod, out JsonElement getConfig))
                {
                    return;
                }

                JsonElement pcLength = default;
                bool found = false;

                foreach (JsonElement parameter in getConfig.GetProperty("parameters").EnumerateArray())
                {
                    if (parameter.GetProperty("name").GetString() == "PC length")
                    {
                        pcLength = parameter;
                        found = true;
                        break;
                    }
                }

                if (!found)
                {
                    _context.RecordFail(Module, getMethod, "parameter 'PC length' not found in TwoTimeFramesBot");
                    return;
                }

                _originalPcLength = pcLength.Clone();

                // set value, range and on-flag
                object setRequest = new
                {
                    parameters = new object[]
                    {
                        new { name = "PC length", value = 25, start = 10, stop = 40, step = 5, on = true }
                    }
                };

                _context.PrintRequest(Module, setMethod, setRequest);
                string setResponse = _context.Client.ToolsCall(setMethod, setRequest);
                _context.PrintResponse(setResponse);

                if (!TryParseConfig(setResponse, setMethod, out JsonElement setConfig))
                {
                    return;
                }

                if (!FindParam(setConfig, "PC length", out JsonElement changed)
                    || changed.GetProperty("value").GetInt32() != 25
                    || changed.GetProperty("start").GetInt32() != 10
                    || changed.GetProperty("stop").GetInt32() != 40
                    || changed.GetProperty("step").GetInt32() != 5
                    || changed.GetProperty("on").GetBoolean() != true)
                {
                    _context.RecordFail(Module, setMethod, "parameter was not applied");
                    return;
                }

                // start > stop must be rejected
                object badRange = new
                {
                    parameters = new object[]
                    {
                        new { name = "PC length", start = 50, stop = 10 }
                    }
                };

                string badRangeResponse = _context.Client.ToolsCall(setMethod, badRange);

                if (!ExpectIsError(badRangeResponse, setMethod))
                {
                    return;
                }

                // unknown parameter must be rejected
                object badName = new
                {
                    parameters = new object[]
                    {
                        new { name = "McpNoSuchParam", value = 1 }
                    }
                };

                string badNameResponse = _context.Client.ToolsCall(setMethod, badName);

                if (!ExpectIsError(badNameResponse, setMethod))
                {
                    return;
                }

                _context.RecordPass(Module, setMethod, "parameter updated, bad range and unknown name rejected");

                // reset to standard
                _context.PrintRequest(Module, resetMethod, new { });
                string resetResponse = _context.Client.ToolsCall(resetMethod, new { });
                _context.PrintResponse(resetResponse);

                if (!TryParseConfig(resetResponse, resetMethod, out JsonElement resetConfig))
                {
                    return;
                }

                if (!FindParam(resetConfig, "PC length", out JsonElement resetParam)
                    || resetParam.GetProperty("value").GetInt32() != 20
                    || resetParam.GetProperty("start").GetInt32() != 5
                    || resetParam.GetProperty("stop").GetInt32() != 50)
                {
                    _context.RecordFail(Module, resetMethod, "parameter was not reset to standard");
                    return;
                }

                _context.RecordPass(Module, resetMethod, "parameters reset to standard");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, setMethod, error.Message);
            }
        }

        private bool FindParam(JsonElement config, string paramName, out JsonElement parameter)
        {
            parameter = default;

            foreach (JsonElement item in config.GetProperty("parameters").EnumerateArray())
            {
                if (item.GetProperty("name").GetString() == paramName)
                {
                    parameter = item;
                    return true;
                }
            }

            return false;
        }

        private JsonElement _originalPcLength;

        private void TestPassCountAndThreads()
        {
            const string passMethod = "optimizer_get_pass_count";
            const string getMethod = "optimizer_get_threads";
            const string setMethod = "optimizer_set_threads";

            try
            {
                object passRequest = new { };
                _context.PrintRequest(Module, passMethod, passRequest);
                string passResponse = _context.Client.ToolsCall(passMethod, passRequest);
                _context.PrintResponse(passResponse);

                if (!TryParseConfig(passResponse, passMethod, out JsonElement passConfig))
                {
                    return;
                }

                if (!passConfig.TryGetProperty("pass_count", out JsonElement passCount)
                    || passCount.GetInt32() < 0)
                {
                    _context.RecordFail(Module, passMethod, "pass_count missing or negative");
                    return;
                }

                _context.RecordPass(Module, passMethod, $"pass_count={passCount.GetInt32()}");

                object getRequest = new { };
                _context.PrintRequest(Module, getMethod, getRequest);
                string getResponse = _context.Client.ToolsCall(getMethod, getRequest);
                _context.PrintResponse(getResponse);

                if (!TryParseConfig(getResponse, getMethod, out JsonElement getConfig))
                {
                    return;
                }

                _originalThreads = getConfig.GetProperty("threads_count").GetInt32();

                object setRequest = new { threads_count = 3 };
                _context.PrintRequest(Module, setMethod, setRequest);
                string setResponse = _context.Client.ToolsCall(setMethod, setRequest);
                _context.PrintResponse(setResponse);

                if (!TryParseConfig(setResponse, setMethod, out JsonElement setConfig))
                {
                    return;
                }

                if (setConfig.GetProperty("threads_count").GetInt32() != 3)
                {
                    _context.RecordFail(Module, setMethod, "threads were not applied");
                    return;
                }

                string badZero = _context.Client.ToolsCall(setMethod, new { threads_count = 0 });

                if (!ExpectIsError(badZero, setMethod))
                {
                    return;
                }

                // Value above MaxThreadsCount must be rejected.
                string badAbove = _context.Client.ToolsCall(setMethod, new { threads_count = 1000 });

                if (!ExpectIsError(badAbove, setMethod))
                {
                    return;
                }

                _context.RecordPass(Module, setMethod, "threads updated, out-of-range rejected");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, setMethod, error.Message);
            }
        }

        private int _originalThreads;

        private void TestStartStopStatus()
        {
            const string startMethod = "optimizer_start";
            const string stopMethod = "optimizer_stop";
            const string statusMethod = "optimizer_get_status";

            try
            {
                object statusRequest = new { };
                _context.PrintRequest(Module, statusMethod, statusRequest);
                string statusResponse = _context.Client.ToolsCall(statusMethod, statusRequest);
                _context.PrintResponse(statusResponse);

                if (!TryParseConfig(statusResponse, statusMethod, out JsonElement statusConfig))
                {
                    return;
                }

                if (statusConfig.GetProperty("is_running").GetBoolean() != false
                    || !statusConfig.TryGetProperty("prime_progress", out _)
                    || !statusConfig.TryGetProperty("threads", out _))
                {
                    _context.RecordFail(Module, statusMethod, "status response mismatch");
                    return;
                }

                object stopRequest = new { };
                _context.PrintRequest(Module, stopMethod, stopRequest);
                string stopResponse = _context.Client.ToolsCall(stopMethod, stopRequest);
                _context.PrintResponse(stopResponse);

                if (!TryParseConfig(stopResponse, stopMethod, out JsonElement stopConfig))
                {
                    return;
                }

                if (stopConfig.GetProperty("stopped").GetBoolean() != false)
                {
                    _context.RecordFail(Module, stopMethod, "stop while not running must return stopped=false");
                    return;
                }

                // в среде стенда вкладки робота без бумаг — старт должен отказать со списком ошибок
                object startRequest = new { };
                _context.PrintRequest(Module, startMethod, startRequest);
                string startResponse = _context.Client.ToolsCall(startMethod, startRequest);
                _context.PrintResponse(startResponse);

                if (!TryParseConfig(startResponse, startMethod, out JsonElement startConfig))
                {
                    return;
                }

                if (startConfig.GetProperty("started").GetBoolean() == true)
                {
                    // оптимизация реально пошла — глушим её, чтобы не мешала остальным тестам
                    _context.Client.ToolsCall(stopMethod, stopRequest);

                    DateTime stopDeadline = DateTime.Now.AddSeconds(60);

                    while (DateTime.Now < stopDeadline)
                    {
                        string waitResponse = _context.Client.ToolsCall(statusMethod, statusRequest);

                        if (IsSuccessResponse(waitResponse, out string waitText)
                            && !string.IsNullOrEmpty(waitText))
                        {
                            try
                            {
                                using (JsonDocument waitDocument = JsonDocument.Parse(waitText))
                                {
                                    if (waitDocument.RootElement.TryGetProperty("is_running", out JsonElement isRunningElement)
                                        && isRunningElement.GetBoolean() == false)
                                    {
                                        break;
                                    }
                                }
                            }
                            catch
                            {
                                // статус ещё не прочитался — ждём дальше
                            }
                        }

                        Thread.Sleep(1000);
                    }

                    _context.RecordPass(Module, startMethod, "optimization started in this environment, stopped");
                    return;
                }

                if (!startConfig.TryGetProperty("errors", out JsonElement errors)
                    || errors.GetArrayLength() == 0)
                {
                    _context.RecordFail(Module, startMethod, "start failed without errors list");
                    return;
                }

                string statusAfter = _context.Client.ToolsCall(statusMethod, statusRequest);

                if (!TryParseConfig(statusAfter, statusMethod, out JsonElement afterConfig)
                    || afterConfig.GetProperty("is_running").GetBoolean() != false)
                {
                    _context.RecordFail(Module, startMethod, "is_running must stay false after rejected start");
                    return;
                }

                _context.RecordPass(Module, startMethod, $"rejected with {errors.GetArrayLength()} readiness errors");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, startMethod, error.Message);
            }
        }

        private void TestReport()
        {
            const string getMethod = "optimizer_get_report";
            const string saveMethod = "optimizer_save_report";
            const string loadMethod = "optimizer_load_report";
            string reportFile = System.IO.Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory, "mcp-test-report.txt");

            try
            {
                if (System.IO.File.Exists(reportFile))
                {
                    System.IO.File.Delete(reportFile);
                }

                // пустой отчёт: структура ответа
                object getRequest = new { };
                _context.PrintRequest(Module, getMethod, getRequest);
                string getResponse = _context.Client.ToolsCall(getMethod, getRequest);
                _context.PrintResponse(getResponse);

                if (!TryParseConfig(getResponse, getMethod, out JsonElement getConfig))
                {
                    return;
                }

                if (!getConfig.TryGetProperty("is_partial", out _)
                    || !getConfig.TryGetProperty("fazes", out _)
                    || !getConfig.TryGetProperty("fazes_count", out _)
                    || !getConfig.TryGetProperty("reports_count", out _))
                {
                    _context.RecordFail(Module, getMethod, "report response is incomplete");
                    return;
                }

                // сохранение без результатов — ошибка
                string saveEmptyResponse = _context.Client.ToolsCall(saveMethod, new { path = reportFile });

                if (!ExpectIsError(saveEmptyResponse, saveMethod))
                {
                    return;
                }

                // загрузка несуществующего файла — ошибка
                string loadMissingResponse = _context.Client.ToolsCall(loadMethod, new { path = reportFile });

                if (!ExpectIsError(loadMissingResponse, loadMethod))
                {
                    return;
                }

                // фабрикованный файл с одной фазой без отчётов
                System.IO.File.WriteAllText(reportFile,
                    "InSample%01/01/2024 00:00:00%06/30/2024 00:00:00%180%^\r\n");

                _context.PrintRequest(Module, loadMethod, new { path = reportFile });
                string loadResponse = _context.Client.ToolsCall(loadMethod, new { path = reportFile });
                _context.PrintResponse(loadResponse);

                if (!TryParseConfig(loadResponse, loadMethod, out JsonElement loadConfig))
                {
                    return;
                }

                if (loadConfig.GetProperty("fazes_count").GetInt32() != 1
                    || loadConfig.GetProperty("reports_count").GetInt32() != 0)
                {
                    _context.RecordFail(Module, loadMethod, "loaded report mismatch");
                    return;
                }

                // теперь результаты есть — сохранение должно сработать
                _context.PrintRequest(Module, saveMethod, new { path = reportFile });
                string saveResponse = _context.Client.ToolsCall(saveMethod, new { path = reportFile });
                _context.PrintResponse(saveResponse);

                if (!TryParseConfig(saveResponse, saveMethod, out JsonElement saveConfig))
                {
                    return;
                }

                if (saveConfig.GetProperty("saved").GetBoolean() != true
                    || !System.IO.File.Exists(reportFile))
                {
                    _context.RecordFail(Module, saveMethod, "report was not saved");
                    return;
                }

                _context.RecordPass(Module, getMethod, "report get/load/save roundtrip works");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, getMethod, error.Message);
            }
            finally
            {
                try
                {
                    if (System.IO.File.Exists(reportFile))
                    {
                        System.IO.File.Delete(reportFile);
                    }
                }
                catch
                {
                    // ignore cleanup errors
                }
            }
        }

        private void TestOptimizerRun()
        {
            const string method = "optimizer_run_e2e";
            const string setName = DataSetName;
            SseCollector? collector = null;

            if (_context.Client.StreamableHttp)
            {
                // прогон ждёт v1 SSE-события optimizer.test.finished
                _context.RecordPass(Module, method, "event-driven run — skipped on v2 transport (v1 SSE channel)");
                return;
            }

            try
            {
                // сет гарантируется шагом data_ensure_set в начале модуля — здесь только проверяем
                string statusResponse = _context.Client.ToolsCall("optimizer_data_get_status", new { });

                if (!TryParseConfig(statusResponse, "optimizer_data_get_status", out JsonElement statusConfig))
                {
                    _context.RecordFail(Module, method, "failed to get optimizer data status");
                    return;
                }

                bool setPresent = false;

                foreach (JsonElement availableSet in statusConfig.GetProperty("available_sets").EnumerateArray())
                {
                    if (availableSet.GetString() == setName)
                    {
                        setPresent = true;
                        break;
                    }
                }

                if (!setPresent)
                {
                    _context.RecordFail(Module, method, $"data set '{setName}' not found after data_ensure_set");
                    return;
                }

                // 2. Конфигурация данных оптимизатора
                object dataRequest = new
                {
                    source_type = "Set",
                    set_name = setName,
                    date_from = "2024-01-01T00:00:00",
                    date_to = "2024-03-31T00:00:00"
                };

                _context.PrintRequest(Module, "optimizer_data_set_config", dataRequest);

                if (!ApplyDataConfigUntilStable(dataRequest, setName, "2024-01-01", "2024-03-31"))
                {
                    _context.RecordFail(Module, method, "data config was not applied");
                    return;
                }

                if (!WaitForStorageLoaded(DataSetSecurities.Length))
                {
                    _context.RecordFail(Module, method, "optimizer storage was not loaded in time");
                    return;
                }

                // 4. Робот и вкладка
                string botResponse = _context.Client.ToolsCall("optimizer_bot_set", new { strategy_name = "TwoTimeFramesBot" });

                if (!TryParseConfig(botResponse, "optimizer_bot_set", out _))
                {
                    _context.RecordFail(Module, method, "failed to select robot");
                    return;
                }

                _context.PrintRequest(Module, "optimizer_bot_tab_get_config", new { });
                string tabsResponse = _context.Client.ToolsCall("optimizer_bot_tab_get_config", new { });
                _context.PrintResponse(tabsResponse);

                if (!TryParseConfig(tabsResponse, "optimizer_bot_tab_get_config", out JsonElement tabsConfig)
                    || tabsConfig.GetProperty("count").GetInt32() == 0)
                {
                    _context.RecordFail(Module, method, "no tabs in optimization robot");
                    return;
                }

                // вкладок у робота может быть несколько — бумага нужна в каждой,
                // иначе старт откажет с "No securities configured in robot tabs".
                // имена бумаг в хранилище оптимизатора — имена файлов с расширением ("SBER.txt")
                foreach (JsonElement tab in tabsConfig.GetProperty("tabs").EnumerateArray())
                {
                    string tabName = tab.GetProperty("tab_name").GetString() ?? string.Empty;

                    object tabSetRequest = new
                    {
                        tab_name = tabName,
                        security_name = "SBER.txt",
                        time_frame = "Min30"
                    };

                    _context.PrintRequest(Module, "optimizer_bot_tab_set_config", tabSetRequest);
                    string tabSetResponse = _context.Client.ToolsCall("optimizer_bot_tab_set_config", tabSetRequest);
                    _context.PrintResponse(tabSetResponse);

                    if (!TryParseConfig(tabSetResponse, "optimizer_bot_tab_set_config", out JsonElement tabSetConfig)
                        || tabSetConfig.GetProperty("security_name").GetString() != "SBER.txt")
                    {
                        _context.RecordFail(Module, method, $"failed to configure robot tab '{tabName}'");
                        return;
                    }
                }

                // 5. Параметры и фазы. Фильтры гасим явно: конфиг-тесты выше
                // включали свои, иначе отчёты E2E будут отфильтрованы
                _context.Client.ToolsCall("optimizer_filters_set", new
                {
                    filter_profit_is_on = false,
                    filter_max_draw_down_is_on = false,
                    filter_middle_profit_is_on = false,
                    filter_profit_factor_is_on = false,
                    filter_deals_count_is_on = false
                });

                _context.Client.ToolsCall("optimizer_params_set", new
                {
                    parameters = new object[]
                    {
                        new { name = "PC length", value = 20, start = 20, stop = 22, step = 1, on = true },
                        new { name = "Regime", value = "On" }
                    }
                });

                _context.Client.ToolsCall("optimizer_phases_set", new
                {
                    time_start = "2024-01-01T00:00:00",
                    time_end = "2024-03-31T00:00:00",
                    iteration_count = 1,
                    last_in_sample = false
                });

                string passResponse = _context.Client.ToolsCall("optimizer_get_pass_count", new { });

                if (!TryParseConfig(passResponse, "optimizer_get_pass_count", out JsonElement passConfig)
                    || passConfig.GetProperty("pass_count").GetInt32() == 0)
                {
                    _context.RecordFail(Module, method, "pass count is zero");
                    return;
                }

                // 6. Запуск с сбором SSE
                collector = new SseCollector(_context.Client, eventName => eventName.StartsWith("optimizer.test."));
                collector.OnEvent = ValidateSseEventWithContext;
                collector.Start();

                _context.PrintRequest(Module, "optimizer_start", new { });
                string startResponse = _context.Client.ToolsCall("optimizer_start", new { });
                _context.PrintResponse(startResponse);

                if (!TryParseConfig(startResponse, "optimizer_start", out JsonElement startConfig)
                    || startConfig.GetProperty("started").GetBoolean() != true)
                {
                    _context.RecordFail(Module, method, "optimization was not started");
                    return;
                }

                if (!WaitForOptimizationEnd())
                {
                    _context.RecordFail(Module, method, "optimization did not finish in time");
                    return;
                }

                collector.Stop(TimeSpan.FromSeconds(2));

                // 7. Отчёт
                _context.PrintRequest(Module, "optimizer_get_report", new { });
                string reportResponse = _context.Client.ToolsCall("optimizer_get_report", new { });
                _context.PrintResponse(reportResponse);

                if (!TryParseConfig(reportResponse, "optimizer_get_report", out JsonElement reportConfig))
                {
                    return;
                }

                int reportsCount = reportConfig.GetProperty("reports_count").GetInt32();

                if (reportsCount == 0)
                {
                    _context.RecordFail(Module, method, "report is empty after finished optimization");
                    return;
                }

                List<string> events = collector.GetEvents();
                bool finished = false;

                for (int i = 0; i < events.Count; i++)
                {
                    if (events[i] == "optimizer.test.finished")
                    {
                        finished = true;
                        break;
                    }
                }

                if (!finished)
                {
                    _context.RecordFail(Module, method, "optimizer.test.finished event was not received");
                    return;
                }

                // сводка по первой фазе для отчёта в лог
                JsonElement firstFaze = reportConfig.GetProperty("fazes")[0];
                JsonElement firstReport = firstFaze.GetProperty("reports")[0];
                string botName = firstReport.GetProperty("bot_name").GetString() ?? string.Empty;
                decimal profit = firstReport.GetProperty("total_profit").GetDecimal();
                int positions = firstReport.GetProperty("positions_count").GetInt32();

                _context.RecordPass(Module, method,
                    $"reports={reportsCount}, events={events.Count}, faze0: {botName}, profit={profit}, positions={positions}");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, $"TestOptimizerRun failed: {error.Message}");
            }
            finally
            {
                collector?.Stop(TimeSpan.Zero);

                try
                {
                    // возвращаем вкладку и Regime в исходное состояние
                    _context.Client.ToolsCall("optimizer_params_set", new
                    {
                        parameters = new object[]
                        {
                            new { name = "Regime", value = "Off" }
                        }
                    });
                }
                catch
                {
                    // ignore restore errors
                }
            }
        }

        private void TestFixedParamsPreservedInReport()
        {
            const string method = "optimizer_fixed_params_e2e";

            if (_context.Client.StreamableHttp)
            {
                // зависит от настройки данных/вкладок, которую делает TestOptimizerRun (на v2 пропущен)
                _context.RecordPass(Module, method, "data-coupled run — skipped on v2 transport");
                return;
            }

            try
            {
                // перебираем только "PC length", а "Sma length" фиксируем на значении 33
                // (дефолт 30, start 0). Если баг из тикета 43 реален, в отчёте окажется
                // 30 (дефолт) или 0 (start) вместо настроенных 33
                object setRequest = new
                {
                    parameters = new object[]
                    {
                        new { name = "PC length", value = 20, start = 20, stop = 21, step = 1, on = true },
                        new { name = "Sma length", value = 33, on = false },
                        new { name = "Regime", value = "On" }
                    }
                };

                _context.PrintRequest(Module, "optimizer_params_set", setRequest);
                string setResponse = _context.Client.ToolsCall("optimizer_params_set", setRequest);
                _context.PrintResponse(setResponse);

                if (!TryParseConfig(setResponse, "optimizer_params_set", out _))
                {
                    _context.RecordFail(Module, method, "failed to set parameters");
                    return;
                }

                // get после set: value зафиксированного параметра должен совпадать с тем,
                // что видит пользователь в колонке "По умолчанию" грида оптимизатора
                string getResponse = _context.Client.ToolsCall("optimizer_params_get", new { });

                if (!TryParseConfig(getResponse, "optimizer_params_get", out JsonElement getConfig)
                    || !FindParam(getConfig, "Sma length", out JsonElement smaParam)
                    || smaParam.GetProperty("value").GetInt32() != 33)
                {
                    _context.RecordFail(Module, method,
                        "optimizer_params_get does not return the configured value for 'Sma length'");
                    return;
                }

                // вызов подсчёта прогонов: по репорту именно он портит зафиксированные
                // значения (BotCountOneFaze мутирует общий список параметров по ссылке)
                _context.Client.ToolsCall("optimizer_get_pass_count", new { });

                // фазы настраиваем заново, чтобы тест не зависел от предыдущих
                _context.Client.ToolsCall("optimizer_phases_set", new
                {
                    time_start = "2024-01-01T00:00:00",
                    time_end = "2024-03-31T00:00:00",
                    iteration_count = 1,
                    last_in_sample = false
                });

                _context.PrintRequest(Module, "optimizer_start", new { });
                string startResponse = _context.Client.ToolsCall("optimizer_start", new { });
                _context.PrintResponse(startResponse);

                if (!TryParseConfig(startResponse, "optimizer_start", out JsonElement startConfig)
                    || startConfig.GetProperty("started").GetBoolean() != true)
                {
                    _context.RecordFail(Module, method, "optimization was not started");
                    return;
                }

                if (!WaitForOptimizationEnd())
                {
                    _context.RecordFail(Module, method, "optimization did not finish in time");
                    return;
                }

                _context.PrintRequest(Module, "optimizer_get_report", new { });
                string reportResponse = _context.Client.ToolsCall("optimizer_get_report", new { });
                _context.PrintResponse(reportResponse);

                if (!TryParseConfig(reportResponse, "optimizer_get_report", out JsonElement reportConfig))
                {
                    return;
                }

                if (reportConfig.GetProperty("reports_count").GetInt32() == 0)
                {
                    _context.RecordFail(Module, method, "report is empty after finished optimization");
                    return;
                }

                int checkedReports = 0;

                foreach (JsonElement faze in reportConfig.GetProperty("fazes").EnumerateArray())
                {
                    foreach (JsonElement report in faze.GetProperty("reports").EnumerateArray())
                    {
                        checkedReports++;
                        bool smaFound = false;
                        bool pcFound = false;

                        foreach (JsonElement param in report.GetProperty("parameters").EnumerateArray())
                        {
                            string paramName = param.GetProperty("name").GetString() ?? string.Empty;

                            if (paramName == "Sma length")
                            {
                                smaFound = true;
                                int smaValue = param.GetProperty("value").GetInt32();

                                if (smaValue != 33)
                                {
                                    _context.RecordFail(Module, method,
                                        $"fixed param 'Sma length' = {smaValue}, expected 33 (configured value lost)");
                                    return;
                                }
                            }

                            if (paramName == "PC length")
                            {
                                pcFound = true;
                                int pcValue = param.GetProperty("value").GetInt32();

                                if (pcValue < 20 || pcValue > 21)
                                {
                                    _context.RecordFail(Module, method,
                                        $"iterated param 'PC length' = {pcValue}, expected 20..21 (iteration reset broken)");
                                    return;
                                }
                            }
                        }

                        if (!smaFound || !pcFound)
                        {
                            _context.RecordFail(Module, method, "expected parameters not found in report");
                            return;
                        }
                    }
                }

                _context.RecordPass(Module, method,
                    $"fixed 'Sma length'=33 and iterated 'PC length' in 20..21 across {checkedReports} reports");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, $"TestFixedParamsPreservedInReport failed: {error.Message}");
            }
            finally
            {
                try
                {
                    // возвращаем параметры к стандартным и Regime в Off
                    _context.Client.ToolsCall("optimizer_params_reset", new { });
                    _context.Client.ToolsCall("optimizer_params_set", new
                    {
                        parameters = new object[]
                        {
                            new { name = "Regime", value = "Off" }
                        }
                    });
                }
                catch
                {
                    // ignore restore errors
                }
            }
        }

        private void TestOptimizerRunScreener()
        {
            const string method = "optimizer_run_screener_e2e";
            const string setName = DataSetName;
            SseCollector? collector = null;

            if (_context.Client.StreamableHttp)
            {
                _context.RecordPass(Module, method, "event-driven run — skipped on v2 transport (v1 SSE channel)");
                return;
            }

            JsonElement originalPcAdx = default;
            string originalRegime = string.Empty;
            List<JsonElement> allParams = new List<JsonElement>();

            try
            {
                // 1. данные: тот же сет, что и в простом E2E
                object dataRequest = new
                {
                    source_type = "Set",
                    set_name = setName,
                    date_from = "2024-01-01T00:00:00",
                    date_to = "2024-03-31T00:00:00"
                };

                if (!ApplyDataConfigUntilStable(dataRequest, setName, "2024-01-01", "2024-03-31"))
                {
                    _context.RecordFail(Module, method, "data config was not applied");
                    return;
                }

                if (!WaitForStorageLoaded(DataSetSecurities.Length))
                {
                    _context.RecordFail(Module, method, "optimizer storage was not loaded in time");
                    return;
                }

                // фильтры гасим явно: конфиг-тесты выше включали свои
                _context.Client.ToolsCall("optimizer_filters_set", new
                {
                    filter_profit_is_on = false,
                    filter_max_draw_down_is_on = false,
                    filter_middle_profit_is_on = false,
                    filter_profit_factor_is_on = false,
                    filter_deals_count_is_on = false
                });

                // 2. робот со скринер-вкладкой
                string botResponse = _context.Client.ToolsCall("optimizer_bot_set", new { strategy_name = "AlgoStart3PriceChannel" });

                if (!TryParseConfig(botResponse, "optimizer_bot_set", out JsonElement botConfig)
                    || botConfig.GetProperty("is_loaded").GetBoolean() != true)
                {
                    _context.RecordFail(Module, method, "failed to select screener robot");
                    return;
                }

                // 3. скринер: три бумаги одним источником
                _context.PrintRequest(Module, "optimizer_bot_tab_get_config", new { });
                string tabsResponse = _context.Client.ToolsCall("optimizer_bot_tab_get_config", new { });
                _context.PrintResponse(tabsResponse);

                if (!TryParseConfig(tabsResponse, "optimizer_bot_tab_get_config", out JsonElement tabsConfig)
                    || tabsConfig.GetProperty("count").GetInt32() == 0)
                {
                    _context.RecordFail(Module, method, "no tabs in screener robot");
                    return;
                }

                string screenerTabName = string.Empty;

                foreach (JsonElement tab in tabsConfig.GetProperty("tabs").EnumerateArray())
                {
                    if (tab.GetProperty("tab_type").GetString() == "Screener")
                    {
                        screenerTabName = tab.GetProperty("tab_name").GetString() ?? string.Empty;
                        break;
                    }
                }

                if (string.IsNullOrEmpty(screenerTabName))
                {
                    _context.RecordFail(Module, method, "no Screener tab in AlgoStart3PriceChannel");
                    return;
                }

                object tabSetRequest = new
                {
                    tab_name = screenerTabName,
                    time_frame = "Min30",
                    securities = new object[]
                    {
                        new { name = "SBER.txt" },
                        new { name = "VTBR.txt" },
                        new { name = "GAZP.txt" }
                    }
                };

                _context.PrintRequest(Module, "optimizer_bot_tab_set_config", tabSetRequest);
                string tabSetResponse = _context.Client.ToolsCall("optimizer_bot_tab_set_config", tabSetRequest);
                _context.PrintResponse(tabSetResponse);

                if (!TryParseConfig(tabSetResponse, "optimizer_bot_tab_set_config", out JsonElement tabSetConfig)
                    || tabSetConfig.GetProperty("securities_count").GetInt32() != 3
                    || tabSetConfig.GetProperty("tabs_count").GetInt32() != 3)
                {
                    _context.RecordFail(Module, method, "screener tab was not configured with 3 securities");
                    return;
                }

                // 4. параметры: запоминаем исходные, включаем перебор одного
                string paramsResponse = _context.Client.ToolsCall("optimizer_params_get", new { });

                if (!TryParseConfig(paramsResponse, "optimizer_params_get", out JsonElement paramsConfig))
                {
                    return;
                }

                if (!FindParam(paramsConfig, "Pc adx length", out JsonElement pcAdx))
                {
                    _context.RecordFail(Module, method, "parameter 'Pc adx length' not found in AlgoStart3PriceChannel");
                    return;
                }

                originalPcAdx = pcAdx.Clone();

                if (FindParam(paramsConfig, "Regime", out JsonElement regime))
                {
                    originalRegime = regime.GetProperty("value").GetString() ?? string.Empty;
                }

                // все остальные параметры гасим: иначе проходы перемножаются
                // с тем, что пользователь оставил включённым у этого робота
                foreach (JsonElement parameter in paramsConfig.GetProperty("parameters").EnumerateArray())
                {
                    allParams.Add(parameter.Clone());
                }

                List<object> setList = new List<object>();

                for (int i = 0; i < allParams.Count; i++)
                {
                    string paramName = allParams[i].GetProperty("name").GetString() ?? string.Empty;

                    if (paramName == "Pc adx length")
                    {
                        setList.Add(new { name = paramName, value = 50, start = 50, stop = 51, step = 1, on = true });
                    }
                    else if (paramName == "Regime")
                    {
                        setList.Add(new { name = paramName, value = "On" });
                    }
                    else
                    {
                        setList.Add(new { name = paramName, on = false });
                    }
                }

                _context.Client.ToolsCall("optimizer_params_set", new { parameters = setList.ToArray() });

                // 5. фазы
                _context.Client.ToolsCall("optimizer_phases_set", new
                {
                    time_start = "2024-01-01T00:00:00",
                    time_end = "2024-03-31T00:00:00",
                    iteration_count = 1,
                    last_in_sample = false
                });

                string passResponse = _context.Client.ToolsCall("optimizer_get_pass_count", new { });

                if (!TryParseConfig(passResponse, "optimizer_get_pass_count", out JsonElement passConfig)
                    || passConfig.GetProperty("pass_count").GetInt32() == 0)
                {
                    _context.RecordFail(Module, method, "pass count is zero");
                    return;
                }

                // 6. запуск с сбором SSE
                collector = new SseCollector(_context.Client, eventName => eventName.StartsWith("optimizer.test."));
                collector.OnEvent = ValidateSseEventWithContext;
                collector.Start();

                _context.PrintRequest(Module, "optimizer_start", new { });
                string startResponse = _context.Client.ToolsCall("optimizer_start", new { });
                _context.PrintResponse(startResponse);

                if (!TryParseConfig(startResponse, "optimizer_start", out JsonElement startConfig)
                    || startConfig.GetProperty("started").GetBoolean() != true)
                {
                    _context.RecordFail(Module, method, "screener optimization was not started");
                    return;
                }

                if (!WaitForOptimizationEnd())
                {
                    _context.RecordFail(Module, method, "screener optimization did not finish in time");
                    return;
                }

                collector.Stop(TimeSpan.FromSeconds(2));

                // 7. отчёт
                _context.PrintRequest(Module, "optimizer_get_report", new { });
                string reportResponse = _context.Client.ToolsCall("optimizer_get_report", new { });
                _context.PrintResponse(reportResponse);

                if (!TryParseConfig(reportResponse, "optimizer_get_report", out JsonElement reportConfig))
                {
                    return;
                }

                int reportsCount = reportConfig.GetProperty("reports_count").GetInt32();

                if (reportsCount == 0)
                {
                    _context.RecordFail(Module, method, "report is empty after finished screener optimization");
                    return;
                }

                List<string> events = collector.GetEvents();
                bool finished = false;

                for (int i = 0; i < events.Count; i++)
                {
                    if (events[i] == "optimizer.test.finished")
                    {
                        finished = true;
                        break;
                    }
                }

                if (!finished)
                {
                    _context.RecordFail(Module, method, "optimizer.test.finished event was not received");
                    return;
                }

                JsonElement firstFaze = reportConfig.GetProperty("fazes")[0];
                JsonElement firstReport = firstFaze.GetProperty("reports")[0];
                string botName = firstReport.GetProperty("bot_name").GetString() ?? string.Empty;
                decimal profit = firstReport.GetProperty("total_profit").GetDecimal();
                int positions = firstReport.GetProperty("positions_count").GetInt32();

                _context.RecordPass(Module, method,
                    $"reports={reportsCount}, events={events.Count}, faze0: {botName}, profit={profit}, positions={positions}");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, $"TestOptimizerRunScreener failed: {error.Message}");
            }
            finally
            {
                collector?.Stop(TimeSpan.Zero);

                try
                {
                    // возвращаем параметры скринер-робота: on-флаги всех,
                    // Pc adx length целиком, Regime — значение
                    if (allParams.Count > 0)
                    {
                        List<object> restoreList = new List<object>();

                        for (int i = 0; i < allParams.Count; i++)
                        {
                            string paramName = allParams[i].GetProperty("name").GetString() ?? string.Empty;

                            if (paramName == "Pc adx length")
                            {
                                restoreList.Add(new
                                {
                                    name = paramName,
                                    value = originalPcAdx.GetProperty("value").GetInt32(),
                                    start = originalPcAdx.GetProperty("start").GetInt32(),
                                    stop = originalPcAdx.GetProperty("stop").GetInt32(),
                                    step = originalPcAdx.GetProperty("step").GetInt32(),
                                    on = originalPcAdx.GetProperty("on").GetBoolean()
                                });
                            }
                            else if (paramName == "Regime")
                            {
                                restoreList.Add(new
                                {
                                    name = paramName,
                                    value = string.IsNullOrEmpty(originalRegime) ? "Off" : originalRegime,
                                    on = allParams[i].GetProperty("on").GetBoolean()
                                });
                            }
                            else
                            {
                                restoreList.Add(new
                                {
                                    name = paramName,
                                    on = allParams[i].GetProperty("on").GetBoolean()
                                });
                            }
                        }

                        _context.Client.ToolsCall("optimizer_params_set", new { parameters = restoreList.ToArray() });
                    }

                    // возвращаем TwoTimeFramesBot, чтобы восстановление параметров модуля не споткнулось
                    _context.Client.ToolsCall("optimizer_bot_set", new { strategy_name = "TwoTimeFramesBot" });
                }
                catch
                {
                    // ignore restore errors
                }
            }
        }


        private bool EnsureOptimizerDataSet()
        {
            const string method = "data_ensure_set";

            try
            {
                // быстрый путь: сет уже на диске с данными по всем бумагам — ничего не качаем
                if (IsOptimizerDataSetOnDisk())
                {
                    _context.RecordPass(Module, method, $"set '{DataSetName}' found on disk, download skipped");
                    return true;
                }

                _context.PrintResponse($"set '{DataSetName}' is missing or incomplete, downloading via Os.Data");

                // в режиме оптимизатора Os.Data недоступен — перезапускаем процесс в главное окно
                _context.RestartOsEngine(string.Empty);

                try
                {
                    return DownloadOptimizerDataSet(method);
                }
                finally
                {
                    // возвращаем процесс в режим оптимизатора
                    _context.RestartOsEngine("-optimizer");
                }
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, $"EnsureOptimizerDataSet failed: {error.Message}");
                return false;
            }
        }

        private bool IsOptimizerDataSetOnDisk()
        {
            try
            {
                string dataDirectory = Path.Combine(
                    Path.GetDirectoryName(_context.OsEnginePath) ?? string.Empty, "Data");

                string setFolder = Path.Combine(dataDirectory, "Set_" + DataSetName);

                if (!Directory.Exists(setFolder))
                {
                    return false;
                }

                for (int i = 0; i < DataSetSecurities.Length; i++)
                {
                    string securityFile = Path.Combine(setFolder,
                        DataSetSecurities[i], DataSetTimeFrame, DataSetSecurities[i] + ".txt");

                    if (!File.Exists(securityFile)
                        || new FileInfo(securityFile).Length == 0)
                    {
                        return false;
                    }
                }

                return true;
            }
            catch
            {
                return false;
            }
        }

        private bool DownloadOptimizerDataSet(string method)
        {
            // открываем Os.Data и ждём, пока он поднимется
            _context.Client.ToolsCall("terminal_open_mode", new { mode = "data" });

            if (!WaitForOsDataMode())
            {
                _context.RecordFail(Module, method, "Os.Data mode did not open in time");
                return false;
            }

            // рецепт один в один из модуля Data (TestDownloadFlow):
            // сначала активация сервера данных, иначе CreateSet упадёт с "Active server not found"
            _context.Client.ToolsCall("server_management_activate", new { type = DataServerType });
            _context.Client.ToolsCall("server_instance_connect", new { type = DataServerType });

            bool securitiesReady = false;
            DateTime waitStart = DateTime.Now;

            while ((DateTime.Now - waitStart).TotalSeconds < 120)
            {
                string response = _context.Client.ToolsCall("server_instance_get_securities", new { type = DataServerType });

                if (IsSuccessResponse(response, out string text) && !string.IsNullOrEmpty(text))
                {
                    using (JsonDocument document = JsonDocument.Parse(text))
                    {
                        if (document.RootElement.TryGetProperty("count", out JsonElement countElement)
                            && countElement.GetInt32() > 0)
                        {
                            securitiesReady = true;
                            break;
                        }
                    }
                }

                Thread.Sleep(2000);
            }

            if (!securitiesReady)
            {
                _context.RecordFail(Module, method, $"server '{DataServerType}' did not provide securities within 120 seconds");
                return false;
            }

            // сносим недокачанный сет от прошлого неудачного прогона
            try { _context.Client.ToolsCall("data_set_off", new { name = DataSetName }); } catch { }
            try { _context.Client.ToolsCall("data_delete_set", new { name = DataSetName }); } catch { }

            object createRequest = new
            {
                name = DataSetName,
                source = DataServerType,
                source_name = DataServerType,
                timeframes = new[] { DataSetTimeFrame },
                date_from = "2024-01-01T00:00:00",
                date_to = "2024-06-30T00:00:00"
            };

            _context.PrintRequest(Module, "data_create_set", createRequest);
            string createResponse = _context.Client.ToolsCall("data_create_set", createRequest);
            _context.PrintResponse(createResponse);

            if (!IsSuccessResponse(createResponse, out _))
            {
                _context.RecordFail(Module, method, "failed to create data set");
                return false;
            }

            object[] securitiesArray = new object[DataSetSecurities.Length];

            for (int i = 0; i < DataSetSecurities.Length; i++)
            {
                securitiesArray[i] = new { name = DataSetSecurities[i] };
            }

            object addRequest = new { name = DataSetName, securities = securitiesArray };
            _context.PrintRequest(Module, "data_set_securities_add", addRequest);
            string addResponse = _context.Client.ToolsCall("data_set_securities_add", addRequest);
            _context.PrintResponse(addResponse);

            if (!IsSuccessResponse(addResponse, out string addText) || string.IsNullOrEmpty(addText))
            {
                _context.RecordFail(Module, method, "failed to add securities to set");
                return false;
            }

            using (JsonDocument addDocument = JsonDocument.Parse(addText))
            {
                if (!addDocument.RootElement.TryGetProperty("added_count", out JsonElement addedCountElement)
                    || addedCountElement.GetInt32() != DataSetSecurities.Length)
                {
                    _context.RecordFail(Module, method, "added_count does not match securities count");
                    return false;
                }
            }

            object onRequest = new { name = DataSetName };
            _context.PrintRequest(Module, "data_set_on", onRequest);
            string onResponse = _context.Client.ToolsCall("data_set_on", onRequest);
            _context.PrintResponse(onResponse);

            if (!IsSuccessResponse(onResponse, out _))
            {
                _context.RecordFail(Module, method, "failed to turn set on");
                return false;
            }

            // ждём полной закачки по всем бумагам
            DateTime deadline = DateTime.Now.AddSeconds(900);

            while (DateTime.Now < deadline)
            {
                if (IsOptimizerDataSetLoaded())
                {
                    _context.RecordPass(Module, method,
                        $"set '{DataSetName}' downloaded: {string.Join(", ", DataSetSecurities)}");
                    return true;
                }

                Thread.Sleep(5000);
            }

            _context.RecordFail(Module, method, "data set did not finish loading within 900 seconds");
            return false;
        }

        private bool WaitForOsDataMode()
        {
            DateTime deadline = DateTime.Now.AddSeconds(60);

            while (DateTime.Now < deadline)
            {
                try
                {
                    string response = _context.Client.ToolsCall("data_get_sets", new { });

                    if (IsSuccessResponse(response, out string text) && !string.IsNullOrEmpty(text))
                    {
                        using (JsonDocument document = JsonDocument.Parse(text))
                        {
                            // пока режим не открыт, вместо массива сетов приходит объект-заглушка
                            if (document.RootElement.ValueKind == JsonValueKind.Array)
                            {
                                return true;
                            }
                        }
                    }
                }
                catch
                {
                    // Os.Data ещё поднимается
                }

                Thread.Sleep(1000);
            }

            return false;
        }

        private bool IsOptimizerDataSetLoaded()
        {
            for (int i = 0; i < DataSetSecurities.Length; i++)
            {
                string response = _context.Client.ToolsCall("data_get_security_status", new
                {
                    name = DataSetName,
                    security = DataSetSecurities[i],
                    timeframe = DataSetTimeFrame
                });

                if (!IsSuccessResponse(response, out string text) || string.IsNullOrEmpty(text))
                {
                    return false;
                }

                try
                {
                    using (JsonDocument document = JsonDocument.Parse(text))
                    {
                        string status = document.RootElement.TryGetProperty("status", out JsonElement statusElement)
                            ? statusElement.GetString() ?? string.Empty
                            : string.Empty;

                        int objectsCount = document.RootElement.TryGetProperty("objects_count", out JsonElement objectsElement)
                            ? objectsElement.GetInt32()
                            : 0;

                        if (status != "Load" || objectsCount <= 0)
                        {
                            return false;
                        }
                    }
                }
                catch
                {
                    return false;
                }
            }

            return true;
        }

        private bool IsSuccessResponse(string response, out string text)
        {
            text = string.Empty;

            try
            {
                using (JsonDocument document = JsonDocument.Parse(response))
                {
                    JsonElement result = document.RootElement;

                    if (!result.TryGetProperty("IsError", out JsonElement isError) || isError.GetBoolean())
                    {
                        return false;
                    }

                    if (!result.TryGetProperty("Content", out JsonElement content) || content.GetArrayLength() == 0)
                    {
                        return false;
                    }

                    text = content[0].GetProperty("Text").GetString() ?? string.Empty;
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        private bool WaitForStorageLoaded(int expectedSecuritiesCount)
        {
            DateTime deadline = DateTime.Now.AddSeconds(180);

            while (DateTime.Now < deadline)
            {
                try
                {
                    string response = _context.Client.ToolsCall("optimizer_data_get_status", new { });

                    using (JsonDocument document = JsonDocument.Parse(response))
                    {
                        string text = document.RootElement.GetProperty("Content")[0].GetProperty("Text").GetString() ?? string.Empty;

                        using (JsonDocument inner = JsonDocument.Parse(text))
                        {
                            // кол-во бумаг тоже проверяем: до конца перезагрузки
                            // хранилище может отдавать бумаги прошлого сета
                            if (inner.RootElement.TryGetProperty("is_loaded", out JsonElement isLoaded)
                                && isLoaded.GetBoolean()
                                && inner.RootElement.TryGetProperty("securities_count", out JsonElement securitiesCount)
                                && securitiesCount.GetInt32() == expectedSecuritiesCount)
                            {
                                return true;
                            }
                        }
                    }
                }
                catch
                {
                    // хранилище ещё не готово
                }

                Thread.Sleep(1000);
            }

            return false;
        }

        private void ValidateSseEventWithContext(string eventName, string data)
        {
            try
            {
                foreach (string issue in ProtocolValidator.ValidateSseEvent(eventName, data))
                {
                    _context.RecordProtocolViolation($"SSE {eventName}", "sse", issue);
                }
            }
            catch
            {
                // валидатор не имеет права ломать сбор событий
            }
        }

        private bool WaitForOptimizationEnd()
        {
            DateTime deadline = DateTime.Now.AddMinutes(5);

            while (DateTime.Now < deadline)
            {
                try
                {
                    string response = _context.Client.ToolsCall("optimizer_get_status", new { });

                    using (JsonDocument document = JsonDocument.Parse(response))
                    {
                        string text = document.RootElement.GetProperty("Content")[0].GetProperty("Text").GetString() ?? string.Empty;

                        using (JsonDocument inner = JsonDocument.Parse(text))
                        {
                            if (inner.RootElement.TryGetProperty("is_running", out JsonElement isRunning)
                                && !isRunning.GetBoolean())
                            {
                                return true;
                            }
                        }
                    }
                }
                catch
                {
                    // статус ещё не доступен
                }

                Thread.Sleep(2000);
            }

            return false;
        }

        private class SseCollector
        {
            private readonly McpApiClient _client;
            private readonly Predicate<string> _filter;
            private readonly List<string> _events = new List<string>();
            private readonly object _locker = new object();
            private HttpResponseMessage? _response;
            private Stream? _stream;
            private StreamReader? _reader;
            private Thread? _thread;
            private bool _stopRequested;

            /// <summary>
            /// Optional hook fired for every completed SSE frame: (eventName, dataJson).
            /// </summary>
            public Action<string, string>? OnEvent;

            public SseCollector(McpApiClient client, Predicate<string> filter)
            {
                _client = client;
                _filter = filter;
            }

            public void Start()
            {
                _stopRequested = false;
                _thread = new Thread(ReadLoop);
                _thread.IsBackground = true;
                _thread.Start();
            }

            public void Stop(TimeSpan waitForRemaining)
            {
                if (waitForRemaining > TimeSpan.Zero)
                {
                    Thread.Sleep(waitForRemaining);
                }

                _stopRequested = true;

                try
                {
                    _response?.Dispose();
                }
                catch
                {
                    // ignore
                }

                if (_thread != null && _thread.IsAlive)
                {
                    _thread.Join(TimeSpan.FromSeconds(1));
                }
            }

            public List<string> GetEvents()
            {
                lock (_locker)
                {
                    return new List<string>(_events);
                }
            }

            private void ReadLoop()
            {
                try
                {
                    _response = _client.GetSseResponse();
                    _stream = _response.Content.ReadAsStreamAsync().GetAwaiter().GetResult();
                    _reader = new StreamReader(_stream, Encoding.UTF8);

                    string eventName = string.Empty;
                    string data = string.Empty;

                    while (!_stopRequested)
                    {
                        if (_reader.EndOfStream)
                        {
                            Thread.Sleep(50);
                            continue;
                        }

                        string? line = _reader.ReadLine();

                        if (line == null)
                        {
                            break;
                        }

                        if (line.StartsWith("event: "))
                        {
                            eventName = line.Substring("event: ".Length).Trim();
                        }
                        else if (line.StartsWith("data: "))
                        {
                            data = line.Substring("data: ".Length).Trim();
                        }
                        else if (string.IsNullOrEmpty(line))
                        {
                            if (!string.IsNullOrEmpty(eventName))
                            {
                                OnEvent?.Invoke(eventName, data);

                                if (_filter(eventName))
                                {
                                    lock (_locker)
                                    {
                                        _events.Add(eventName);
                                    }
                                }
                            }

                            eventName = string.Empty;
                            data = string.Empty;
                        }
                    }
                }
                catch
                {
                    // ignore read errors
                }
            }
        }

        private void TestBotSetUnknown()
        {
            const string method = "optimizer_bot_set";
            object request = new { strategy_name = "McpNoSuchStrategy" };

            try
            {
                _context.PrintRequest(Module, $"{method}(unknown)", request);
                string response = _context.Client.ToolsCall(method, request);
                _context.PrintResponse(response);

                using (JsonDocument document = JsonDocument.Parse(response))
                {
                    JsonElement result = document.RootElement;

                    if (!result.TryGetProperty("IsError", out JsonElement isError) || !isError.GetBoolean())
                    {
                        _context.RecordFail(Module, method, "expected IsError for unknown strategy");
                        return;
                    }
                }

                _context.RecordPass(Module, method, "unknown strategy rejected");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private void RestoreOriginalFundingConfig()
        {
            RestoreCall("funding", "optimizer_funding_set_config", new
            {
                moex_is_on = _originalFundingMoexIsOn,
                bybit_is_on = _originalFundingBybitIsOn,
                binance_is_on = _originalFundingBinanceIsOn,
                moex_time_zone = _originalFundingMoexTimeZone,
                bybit_time_zone = _originalFundingBybitTimeZone,
                binance_time_zone = _originalFundingBinanceTimeZone
            });
        }

        private void RestoreFundingConfig(JsonElement config, string name)
        {
            RestoreCall(name, "optimizer_funding_set_config", new
            {
                moex_is_on = config.GetProperty("moex_is_on").GetBoolean(),
                bybit_is_on = config.GetProperty("bybit_is_on").GetBoolean(),
                binance_is_on = config.GetProperty("binance_is_on").GetBoolean(),
                moex_time_zone = config.GetProperty("moex_time_zone").GetString(),
                bybit_time_zone = config.GetProperty("bybit_time_zone").GetString(),
                binance_time_zone = config.GetProperty("binance_time_zone").GetString()
            });
        }

        private void RestoreSettings()
        {
            // каждый шаг восстанавливаем независимо и проверяем ответ:
            // молчаливый откат настроек пользователя недопустим
            Dictionary<string, object> dataRestore = new Dictionary<string, object>();

            if (!string.IsNullOrWhiteSpace(_originalSourceType))
            {
                dataRestore["source_type"] = _originalSourceType;
            }

            if (!string.IsNullOrWhiteSpace(_originalSetName))
            {
                dataRestore["set_name"] = _originalSetName;
            }

            if (!string.IsNullOrWhiteSpace(_originalFolderPath))
            {
                dataRestore["folder_path"] = _originalFolderPath;
            }

            if (!string.IsNullOrWhiteSpace(_originalDateFrom))
            {
                dataRestore["date_from"] = _originalDateFrom;
                dataRestore["date_to"] = _originalDateTo;
            }

            if (dataRestore.Count > 0)
            {
                RestoreCall("data", "optimizer_data_set_config", dataRestore);
            }

            RestoreCall("dividends", "optimizer_dividends_set_config", new
            {
                taxes_is_on = _originalTaxesIsOn,
                margin_regime = _originalMarginRegime
            });

            if (_fundingConfigCaptured)
            {
                RestoreOriginalFundingConfig();
            }

            if (_originalTradeSettings.ValueKind == JsonValueKind.Object)
            {
                JsonElement trade = _originalTradeSettings;

                RestoreCall("trade settings", "optimizer_trade_settings_set", new
                {
                    commission_type = trade.GetProperty("commission_type").GetString(),
                    commission_value = trade.GetProperty("commission_value").GetDecimal(),
                    order_execution_type = trade.GetProperty("order_execution_type").GetString(),
                    market_slippage_steps = trade.GetProperty("market_slippage_steps").GetInt32(),
                    slippage_to_simple_order = trade.GetProperty("slippage_to_simple_order").GetInt32(),
                    slippage_to_stop_order = trade.GetProperty("slippage_to_stop_order").GetInt32(),
                    start_deposit = trade.GetProperty("start_deposit").GetDecimal()
                });
            }

            if (_originalPhases.ValueKind == JsonValueKind.Object)
            {
                JsonElement phases = _originalPhases;

                // диапазон фаз — это даты мастера; берём исходные из data config,
                // а не захваченные в TestPhases (там уже стояли тестовые)
                RestoreCall("phases", "optimizer_phases_set", new
                {
                    time_start = string.IsNullOrWhiteSpace(_originalDateFrom)
                        ? phases.GetProperty("time_start").GetString()
                        : _originalDateFrom,
                    time_end = string.IsNullOrWhiteSpace(_originalDateTo)
                        ? phases.GetProperty("time_end").GetString()
                        : _originalDateTo,
                    iteration_count = phases.GetProperty("iteration_count").GetInt32(),
                    percent_on_filtration = phases.GetProperty("percent_on_filtration").GetDecimal(),
                    last_in_sample = phases.GetProperty("last_in_sample").GetBoolean()
                });
            }

            if (_originalFilters.ValueKind == JsonValueKind.Object)
            {
                JsonElement filters = _originalFilters;

                RestoreCall("filters", "optimizer_filters_set", new
                {
                    filter_profit_value = filters.GetProperty("filter_profit_value").GetDecimal(),
                    filter_profit_is_on = filters.GetProperty("filter_profit_is_on").GetBoolean(),
                    filter_max_draw_down_value = filters.GetProperty("filter_max_draw_down_value").GetDecimal(),
                    filter_max_draw_down_is_on = filters.GetProperty("filter_max_draw_down_is_on").GetBoolean(),
                    filter_middle_profit_value = filters.GetProperty("filter_middle_profit_value").GetDecimal(),
                    filter_middle_profit_is_on = filters.GetProperty("filter_middle_profit_is_on").GetBoolean(),
                    filter_profit_factor_value = filters.GetProperty("filter_profit_factor_value").GetDecimal(),
                    filter_profit_factor_is_on = filters.GetProperty("filter_profit_factor_is_on").GetBoolean(),
                    filter_deals_count_value = filters.GetProperty("filter_deals_count_value").GetInt32(),
                    filter_deals_count_is_on = filters.GetProperty("filter_deals_count_is_on").GetBoolean()
                });
            }

            if (_originalPositionSupport.ValueKind == JsonValueKind.Object)
            {
                JsonElement support = _originalPositionSupport;

                RestoreCall("position support", "optimizer_position_support_set", new
                {
                    stop_is_on = support.GetProperty("stop_is_on").GetBoolean(),
                    stop_distance = support.GetProperty("stop_distance").GetDecimal(),
                    stop_slippage = support.GetProperty("stop_slippage").GetDecimal(),
                    profit_is_on = support.GetProperty("profit_is_on").GetBoolean(),
                    profit_distance = support.GetProperty("profit_distance").GetDecimal(),
                    profit_slippage = support.GetProperty("profit_slippage").GetDecimal(),
                    second_to_open_is_on = support.GetProperty("second_to_open_is_on").GetBoolean(),
                    second_to_open = support.GetProperty("second_to_open").GetDouble(),
                    second_to_close_is_on = support.GetProperty("second_to_close_is_on").GetBoolean(),
                    second_to_close = support.GetProperty("second_to_close").GetDouble(),
                    setback_to_open_is_on = support.GetProperty("setback_to_open_is_on").GetBoolean(),
                    setback_to_open_position = support.GetProperty("setback_to_open_position").GetDecimal(),
                    setback_to_close_is_on = support.GetProperty("setback_to_close_is_on").GetBoolean(),
                    setback_to_close_position = support.GetProperty("setback_to_close_position").GetDecimal(),
                    double_exit_is_on = support.GetProperty("double_exit_is_on").GetBoolean(),
                    type_double_exit_order = support.GetProperty("type_double_exit_order").GetString(),
                    double_exit_slippage = support.GetProperty("double_exit_slippage").GetDecimal(),
                    values_type = support.GetProperty("values_type").GetString(),
                    order_type_time = support.GetProperty("order_type_time").GetString(),
                    limits_maker_only = support.GetProperty("limits_maker_only").GetBoolean()
                });
            }

            // параметры восстанавливаем ДО робота: optimizer_params_set применяется
            // к выбранному роботу, а это пока ещё TwoTimeFramesBot
            if (_originalPcLength.ValueKind == JsonValueKind.Object)
            {
                RestoreCall("params", "optimizer_params_set", new
                {
                    parameters = new object[]
                    {
                        new
                        {
                            name = "PC length",
                            value = _originalPcLength.GetProperty("value").GetInt32(),
                            start = _originalPcLength.GetProperty("start").GetInt32(),
                            stop = _originalPcLength.GetProperty("stop").GetInt32(),
                            step = _originalPcLength.GetProperty("step").GetInt32(),
                            on = _originalPcLength.GetProperty("on").GetBoolean()
                        }
                    }
                });
            }

            if (!string.IsNullOrWhiteSpace(_originalStrategy))
            {
                RestoreCall("strategy", "optimizer_bot_set", new
                {
                    strategy_name = _originalStrategy,
                    is_script = _originalIsScript
                });
            }

            if (_originalThreads > 0)
            {
                RestoreCall("threads", "optimizer_set_threads", new { threads_count = _originalThreads });
            }
        }

        private void RestoreCall(string name, string method, object request)
        {
            try
            {
                string response = _context.Client.ToolsCall(method, request);

                using (JsonDocument document = JsonDocument.Parse(response))
                {
                    if (document.RootElement.TryGetProperty("IsError", out JsonElement isError)
                        && isError.GetBoolean())
                    {
                        Console.WriteLine($"  [OPTIMIZER] WARNING: restore '{name}' returned IsError: {response}");
                    }
                }
            }
            catch (Exception error)
            {
                Console.WriteLine($"  [OPTIMIZER] WARNING: restore '{name}' failed: {error.Message}");
            }
        }

        private bool WaitForOptimizer()
        {
            const string method = "optimizer_data_get_status";
            DateTime deadline = DateTime.Now.AddSeconds(30);

            while (DateTime.Now < deadline)
            {
                try
                {
                    string response = _context.Client.ToolsCall(method, new { });

                    using (JsonDocument document = JsonDocument.Parse(response))
                    {
                        JsonElement result = document.RootElement;

                        if (result.TryGetProperty("IsError", out JsonElement isError) && !isError.GetBoolean())
                        {
                            return true;
                        }
                    }
                }
                catch
                {
                    // мастер ещё не готов, ждём
                }

                System.Threading.Thread.Sleep(500);
            }

            return false;
        }

        private void TestStrictSpecsContract()
        {
            TestStrictSpecsSchema();
            TestStrictSpecsInvalidType();
            TestStrictSpecsAllowed();
        }

        private void TestStrictSpecsSchema()
        {
            const string method = "optimizer_start_strict_specs_schema";

            try
            {
                JsonElement tools = GetToolsArray(_context.Client.ToolsList());
                JsonElement tool = FindToolNamed(tools, "optimizer_start");

                if (tool.ValueKind == JsonValueKind.Undefined)
                {
                    _context.RecordFail(Module, method, "optimizer_start not found in tools/list");
                    return;
                }

                JsonElement schema = default;

                if (!TryProp(tool, "inputSchema", out schema) && !TryProp(tool, "InputSchema", out schema))
                {
                    _context.RecordFail(Module, method, "optimizer_start has no inputSchema");
                    return;
                }

                bool strictFound = false;
                bool typeOk = false;

                if (TryProp(schema, "properties", out JsonElement properties)
                    && properties.ValueKind == JsonValueKind.Object
                    && TryProp(properties, "strict_specs", out JsonElement strict))
                {
                    strictFound = true;
                    typeOk = TryProp(strict, "type", out JsonElement typeElement)
                        && typeElement.ValueKind == JsonValueKind.String
                        && typeElement.GetString() == "boolean";
                }

                bool notRequired = true;

                if (TryProp(schema, "required", out JsonElement required)
                    && required.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement item in required.EnumerateArray())
                    {
                        if (item.GetString() == "strict_specs")
                        {
                            notRequired = false;
                        }
                    }
                }

                if (strictFound && typeOk && notRequired)
                {
                    _context.RecordPass(Module, method, "optimizer_start schema has optional boolean strict_specs");
                }
                else
                {
                    _context.RecordFail(Module, method,
                        $"strict_specs: found={strictFound}, typeOk={typeOk}, optional={notRequired}");
                }
            }
            catch (Exception error)
            {
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private void TestStrictSpecsInvalidType()
        {
            const string method = "optimizer_start_strict_specs_invalid_type";

            try
            {
                object request = new { strict_specs = "yes" };
                _context.PrintRequest(Module, method, request);
                string response = _context.Client.ToolsCall("optimizer_start", request);
                _context.PrintResponse(response);

                if (ExpectErrorTextContains(response, method, "strict_specs must be a boolean"))
                {
                    _context.RecordPass(Module, method, "non-boolean strict_specs rejected");
                }
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private void TestStrictSpecsAllowed()
        {
            const string method = "optimizer_start_strict_specs_allowed";
            const string stopMethod = "optimizer_stop";

            try
            {
                object request = new { strict_specs = true };
                _context.PrintRequest(Module, method, request);
                string response = _context.Client.ToolsCall("optimizer_start", request);
                _context.PrintResponse(response);

                if (!TryParseConfig(response, method, out JsonElement config)
                    || !config.TryGetProperty("started", out JsonElement startedElement))
                {
                    return;
                }

                if (startedElement.GetBoolean())
                {
                    _context.Client.ToolsCall(stopMethod, new { });
                    _context.RecordPass(Module, method, "strict_specs=true accepted and start stopped");
                    return;
                }

                if (!config.TryGetProperty("errors", out JsonElement errors)
                    || errors.ValueKind != JsonValueKind.Array
                    || errors.GetArrayLength() == 0)
                {
                    _context.RecordFail(Module, method, "strict_specs=true returned started=false without errors");
                    return;
                }

                _context.RecordPass(Module, method, $"strict_specs=true accepted, rejected by {errors.GetArrayLength()} errors");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private bool ExpectErrorTextContains(string response, string method, string expectedText)
        {
            try
            {
                using (JsonDocument document = JsonDocument.Parse(response))
                {
                    JsonElement result = document.RootElement;

                    if (!result.TryGetProperty("IsError", out JsonElement isError) || !isError.GetBoolean())
                    {
                        _context.RecordFail(Module, method, "expected IsError, got success");
                        return false;
                    }

                    string text = result.GetProperty("Content")[0].GetProperty("Text").GetString() ?? string.Empty;

                    if (!text.Contains(expectedText))
                    {
                        _context.RecordFail(Module, method, $"error text does not contain '{expectedText}': {text}");
                        return false;
                    }
                }

                return true;
            }
            catch (Exception error)
            {
                _context.RecordFail(Module, method, $"ExpectErrorTextContains failed: {error.Message}");
                return false;
            }
        }

        private JsonElement GetToolsArray(string toolsListResponse)
        {
            using (JsonDocument document = JsonDocument.Parse(toolsListResponse))
            {
                JsonElement tools;

                if (!TryProp(document.RootElement, "Tools", out tools)
                    && !TryProp(document.RootElement, "tools", out tools))
                {
                    throw new InvalidOperationException("tools/list has no Tools array");
                }

                return tools.Clone();
            }
        }

        private static bool TryProp(JsonElement element, string name, out JsonElement value)
        {
            if (element.ValueKind == JsonValueKind.Object)
            {
                if (element.TryGetProperty(name, out value))
                {
                    return true;
                }

                foreach (JsonProperty property in element.EnumerateObject())
                {
                    if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                    {
                        value = property.Value;
                        return true;
                    }
                }
            }

            value = default;
            return false;
        }

        private static JsonElement FindToolNamed(JsonElement tools, string name)
        {
            foreach (JsonElement tool in tools.EnumerateArray())
            {
                string toolName = TryProp(tool, "name", out JsonElement nameElement)
                    && nameElement.ValueKind == JsonValueKind.String
                    ? nameElement.GetString() ?? string.Empty
                    : string.Empty;

                if (toolName == name)
                {
                    return tool;
                }
            }

            return default;
        }

        private bool ExpectIsError(string response, string method)
        {
            try
            {
                using (JsonDocument document = JsonDocument.Parse(response))
                {
                    JsonElement result = document.RootElement;

                    if (!result.TryGetProperty("IsError", out JsonElement isError) || !isError.GetBoolean())
                    {
                        _context.RecordFail(Module, method, "expected IsError, got success");
                        return false;
                    }
                }

                return true;
            }
            catch (Exception error)
            {
                _context.RecordFail(Module, method, $"ExpectIsError failed: {error.Message}");
                return false;
            }
        }

        private bool TryParseConfig(string response, string method, out JsonElement config)
        {
            config = default;

            using (var document = JsonDocument.Parse(response))
            {
                JsonElement result = document.RootElement;

                if (!result.TryGetProperty("IsError", out JsonElement isError) || isError.GetBoolean())
                {
                    _context.RecordFail(Module, method, "IsError is true");
                    return false;
                }

                if (!result.TryGetProperty("Content", out JsonElement content) || content.GetArrayLength() == 0)
                {
                    _context.RecordFail(Module, method, "Content is empty");
                    return false;
                }

                string text = content[0].GetProperty("Text").GetString() ?? string.Empty;

                if (string.IsNullOrWhiteSpace(text))
                {
                    _context.RecordFail(Module, method, "Content text is empty");
                    return false;
                }

                using (var innerDocument = JsonDocument.Parse(text))
                {
                    config = innerDocument.RootElement.Clone();
                    return true;
                }
            }
        }
    }
}
