/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

using System.Collections.Generic;
using System.Text.Json;

namespace OsEngine.OsTester.TestStand.Tests
{
    public partial class FundingTests
    {
        #region Tester / Optimizer parity

        private static readonly string[] ParityDataFields =
        {
            "source_type", "set_name", "folder_path", "type_tester_data", "date_from", "date_to"
        };

        private static readonly string[] ParityFundingFields =
        {
            "moex_is_on", "bybit_is_on", "binance_is_on",
            "moex_time_zone", "bybit_time_zone", "binance_time_zone"
        };

        private static readonly string[] ParityChargesFields =
        {
            "dividends_is_on", "taxes_is_on", "margin_regime"
        };

        private static readonly string[] ParityPortfolioFields =
        {
            "start_portfolio", "portfolio_calculation_enabled"
        };

        private static readonly string[] ParityExecutionFields =
        {
            "slippage_to_simple_order", "slippage_to_stop_order", "order_execution_type", "non_trade_periods"
        };

        private static readonly string[] ParityTradeFields =
        {
            "commission_type", "commission_value", "order_execution_type",
            "slippage_to_simple_order", "slippage_to_stop_order", "start_deposit",
            "clearing", "non_trade_periods"
        };

        private static readonly string[] ParityPhaseFields =
        {
            "time_start", "time_end", "iteration_count", "percent_on_filtration", "last_in_sample"
        };

        private static readonly string[] ParityFilterFields =
        {
            "filter_profit_is_on", "filter_profit_value",
            "filter_max_draw_down_is_on", "filter_max_draw_down_value",
            "filter_middle_profit_is_on", "filter_middle_profit_value",
            "filter_profit_factor_is_on", "filter_profit_factor_value",
            "filter_deals_count_is_on", "filter_deals_count_value"
        };

        private sealed class ParityTesterResult
        {
            public decimal ProfitOff;
            public decimal ProfitOn;
            public decimal BaseProfitOff;
            public decimal BaseProfitOn;
            public decimal FundingPositionSum;
            public decimal FundingSum;
            public int FundingCount;
            public int FundingPositionCount;
            public int BasePositionCountOff;
            public int BasePositionCountOn;
        }

        private sealed class ParityTesterPass
        {
            public TestMetrics Metrics = new TestMetrics();
            public decimal BaseProfit;
            public decimal FundingPositionSum;
            public int BasePositionCount;
            public int FundingPositionCount;
        }

        private sealed class ParityOptimizerSnapshot
        {
            public string PreviousStrategy = string.Empty;
            public bool PreviousIsScript;
            public readonly Dictionary<string, JsonElement> Configs = new Dictionary<string, JsonElement>();
            public readonly List<ParityFileSnapshot> Files = new List<ParityFileSnapshot>();
        }

        private sealed class ParityFileSnapshot
        {
            public string Path = string.Empty;
            public bool Existed;
            public byte[] Content = Array.Empty<byte>();
        }

        public void RunParityAll()
        {
            _context.PrintModuleHeader(Module);
            string exchangeFilter = Environment.GetEnvironmentVariable("OSENGINE_FUNDING_TEST_EXCHANGE") ?? string.Empty;
            ExchangeCase[] cases =
            {
                new ExchangeCase { Exchange = "MOEX", Security = "CNYRUBF", SecurityClass = "", ServerType = "MoexDataServer", SetName = "McpFundingMoex", TimeZoneId = "Russian Standard Time" },
                new ExchangeCase { Exchange = "Binance", Security = "BTCUSDT", SecurityClass = "FUT_USDT-M_USDT", ServerType = "BinanceData", SetName = "McpFundingBinance", TimeZoneId = "UTC" },
                new ExchangeCase { Exchange = "Bybit", Security = "BTCUSDT.P", SecurityClass = "", ServerType = "BybitData", SetName = "McpFundingBybit", TimeZoneId = "UTC" }
            };

            for (int i = 0; i < cases.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(exchangeFilter) == false
                    && string.Equals(cases[i].Exchange, exchangeFilter, StringComparison.OrdinalIgnoreCase) == false)
                {
                    continue;
                }

                RunParityCase(cases[i]);
            }
        }

        public void RunSpreadCaptureOptimizerAll()
        {
            ExchangeCase exchangeCase = new ExchangeCase
            {
                Exchange = "Bybit",
                Security = "BTCUSDT.P",
                SecurityClass = "",
                ServerType = "BybitData",
                SetName = "McpFundingSpreadBybit",
                TimeZoneId = "UTC"
            };
            RunSpreadCaptureOptimizerCase(exchangeCase, "funding_spread_capture_optimizer", false);
        }

        public void RunMoexSourcesOptimizerAll()
        {
            string sourceFilter = Environment.GetEnvironmentVariable("OSENGINE_FUNDING_SOURCE") ?? string.Empty;
            ExchangeCase[] cases =
            {
                new ExchangeCase { Exchange = "MOEX", Security = "SBERF202409", FundingSecurity = "SBERF", SecurityClass = "", ServerType = "Finam", SetName = "McpFundingMoexFinam", TimeZoneId = "Russian Standard Time" },
                new ExchangeCase { Exchange = "MOEX", Security = "CNYRUBF", SecurityClass = "", ServerType = "TDataHistory", SetName = "McpFundingMoexTData", TimeZoneId = "Russian Standard Time" }
            };

            for (int i = 0; i < cases.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(sourceFilter) == false
                    && string.Equals(cases[i].ServerType, sourceFilter, StringComparison.OrdinalIgnoreCase) == false)
                {
                    continue;
                }

                RunSpreadCaptureOptimizerCase(cases[i], "funding_moex_" + cases[i].ServerType.ToLowerInvariant() + "_optimizer", true);
            }
        }

        private void RunSpreadCaptureOptimizerCase(ExchangeCase exchangeCase, string method, bool verifyFunding)
        {
            int expectedFundingCount = 0;
            decimal expectedFundingSum = 0m;

            try
            {
                if (verifyFunding)
                {
                    if (!EnsureCachedOrDownloadedFunding(exchangeCase, out List<SettledFundingEvent> settledEvents, out string historyError))
                    {
                        RecordFail(method, historyError);
                        return;
                    }

                    expectedFundingCount = settledEvents.Count;

                    for (int i = 0; i < settledEvents.Count; i++)
                    {
                        expectedFundingSum -= settledEvents[i].SwapRate;
                    }
                }
                else if (!DownloadFunding(exchangeCase.Exchange, exchangeCase.Security))
                {
                    RecordFail(method, "не удалось скачать фандинг " + exchangeCase.Security);
                    return;
                }

                if (!DownloadCandles(exchangeCase))
                {
                    RecordFail(method, "не удалось подготовить свечной сет " + exchangeCase.SetName);
                    return;
                }

                _context.RestartOsEngine("-optimizer");

                if (!WaitForOptimizerParity())
                {
                    RecordFail(method, "Оптимизатор не стал доступен после перезапуска");
                    return;
                }

                ParityOptimizerSnapshot snapshot = CaptureOptimizerParitySnapshot();

                try
                {
                    object dataRequest = new
                    {
                        source_type = "Set",
                        set_name = exchangeCase.SetName,
                        type_tester_data = "Candle",
                        date_from = FundFromUtc.ToString("yyyy-MM-dd'T'HH:mm:ss"),
                        date_to = FundToUtc.ToString("yyyy-MM-dd'T'HH:mm:ss")
                    };

                    if (!ApplyOptimizerParityDataConfig(dataRequest, exchangeCase.SetName)
                        || !WaitForOptimizerParityStorage())
                    {
                        throw new InvalidOperationException("хранилище Оптимизатора не загрузило сет " + exchangeCase.SetName);
                    }

                    CallParityRequired("optimizer_dividends_set_config", new
                    {
                        dividends_is_on = false,
                        taxes_is_on = false,
                        margin_regime = "Off"
                    });
                    CallParityRequired("optimizer_trade_settings_set", new
                    {
                        commission_type = "None",
                        commission_value = 0m,
                        order_execution_type = "Touch",
                        slippage_to_simple_order = 0,
                        slippage_to_stop_order = 0,
                        start_deposit = 1000000m,
                        clearing = new object[0],
                        non_trade_periods = new object[0]
                    });
                    CallParityRequired("optimizer_filters_set", new
                    {
                        filter_profit_is_on = false,
                        filter_max_draw_down_is_on = false,
                        filter_middle_profit_is_on = false,
                        filter_profit_factor_is_on = false,
                        filter_deals_count_is_on = false
                    });
                    CallParityRequired("optimizer_phases_set", new
                    {
                        time_start = FundFromUtc.ToString("yyyy-MM-dd'T'HH:mm:ss"),
                        time_end = FundToUtc.ToString("yyyy-MM-dd'T'HH:mm:ss"),
                        iteration_count = 1,
                        last_in_sample = true
                    });
                    CallParityRequired("optimizer_bot_set", new { strategy_name = "FundingSpreadCapture" });

                    JsonElement tabs = CallParityRequired("optimizer_bot_tab_get_config", new { });
                    CaptureOptimizerParityTabFiles(snapshot, tabs);

                    foreach (JsonElement tab in tabs.GetProperty("tabs").EnumerateArray())
                    {
                        CallParityRequired("optimizer_bot_tab_set_config", new
                        {
                            tab_name = tab.GetProperty("tab_name").GetString(),
                            security_name = exchangeCase.Security + ".txt",
                            security_class = exchangeCase.SecurityClass,
                            time_frame = "Min30"
                        });
                    }

                    CallParityRequired("optimizer_params_set", new
                    {
                        parameters = new object[]
                        {
                            new { name = "Regime", value = "On" },
                            new { name = "Volume type", value = "Contracts" },
                            new { name = "Volume", value = 1m },
                            new { name = "Futures price coefficient", value = 1m },
                            new { name = "Hedge ratio", value = 1m },
                            new { name = "Max hedge deviation percent", value = 100m },
                            new { name = "Futures mode", value = "Off" },
                            new { name = "Spot mode", value = "OnlyLong" },
                            new { name = "Min abs spread percent", value = 0m, start = 0m, stop = 0m, step = 1m, on = true },
                            new { name = "Entry window seconds", value = 3600 },
                            new { name = "Min seconds before funding", value = 0 },
                            new { name = "Exit candles after funding", value = verifyFunding ? 2 : 1 },
                            new { name = "Max holding minutes", value = 10080 },
                            new { name = "Close on data loss", value = false },
                            new { name = "Close on shutdown", value = false },
                            new { name = "Check second leg", value = "Off" },
                            new { name = "Use current funding filter", value = "Off" },
                            new { name = "Funding exchange", value = "Auto" }
                        }
                    });

                    SetOptimizerParityFunding(exchangeCase, false);
                    int positionsOff = RunOptimizerSpreadCapturePass(out decimal profitOff);

                    if (positionsOff <= 0)
                    {
                        RecordFail(method, "Оптимизатор не открыл ни одной позиции");
                        return;
                    }

                    if (verifyFunding == false)
                    {
                        RecordPass(method, "Оптимизатор открыл и закрыл spot-ногу через после-событийную свечу; positions=" + positionsOff);
                        return;
                    }

                    SetOptimizerParityFunding(exchangeCase, true);
                    int positionsOn = RunOptimizerSpreadCapturePass(out decimal profitOn);

                    int actualFundingCount = positionsOn - positionsOff;

                    if (actualFundingCount != expectedFundingCount)
                    {
                        RecordFail(method, $"synthetic funding positions={actualFundingCount}, expected={expectedFundingCount}; "
                            + $"positions OFF/ON={positionsOff}/{positionsOn}");
                        return;
                    }

                    decimal actualFundingSum = profitOn - profitOff;

                    if (actualFundingSum != expectedFundingSum)
                    {
                        RecordFail(method, $"funding delta={actualFundingSum}, expected={expectedFundingSum}; "
                            + $"profit OFF={profitOff}, ON={profitOn}");
                        return;
                    }

                    RecordPass(method, $"source={exchangeCase.ServerType}, positions={positionsOff}+{actualFundingCount} funding, "
                        + $"profit OFF={profitOff}, ON={profitOn}, delta={actualFundingSum}");
                }
                finally
                {
                    RestoreOptimizerParitySnapshot(snapshot);
                }
            }
            catch (Exception error)
            {
                RecordFail(method, "spread capture optimizer exception: " + error.Message);
            }
        }

        private int RunOptimizerSpreadCapturePass(out decimal profit)
        {
            profit = 0m;
            JsonElement started = CallParityRequired("optimizer_start", new { });

            if (!started.GetProperty("started").GetBoolean() || !WaitForOptimizerParityEnd())
            {
                throw new InvalidOperationException("прогон Оптимизатора не завершился");
            }

            JsonElement report = CallParityRequired("optimizer_get_report", new { });
            int positions = 0;
            int reportCount = 0;

            foreach (JsonElement phase in report.GetProperty("fazes").EnumerateArray())
            {
                foreach (JsonElement item in phase.GetProperty("reports").EnumerateArray())
                {
                    positions += item.GetProperty("positions_count").GetInt32();
                    profit += item.GetProperty("total_profit").GetDecimal();
                    reportCount++;
                }
            }

            if (reportCount != 1)
            {
                throw new InvalidOperationException("ожидался один отчёт Оптимизатора, получено: " + reportCount);
            }

            return positions;
        }

        private void RunParityCase(ExchangeCase exchangeCase)
        {
            string method = "funding_parity_" + exchangeCase.Exchange.ToLowerInvariant();

            try
            {
                if (!DownloadFunding(exchangeCase.Exchange, exchangeCase.Security))
                {
                    RecordFail(method, "не удалось скачать фандинг " + exchangeCase.Security);
                    return;
                }

                if (!DownloadCandles(exchangeCase))
                {
                    RecordFail(method, "не удалось подготовить свечной сет " + exchangeCase.SetName);
                    return;
                }

                ParityTesterResult tester = RunTesterParity(exchangeCase);
                _context.RestartOsEngine("-optimizer");

                if (!WaitForOptimizerParity())
                {
                    RecordFail(method, "Оптимизатор не стал доступен после перезапуска");
                    return;
                }

                decimal optimizerProfitOff;
                decimal optimizerProfitOn;
                RunOptimizerParity(exchangeCase, out optimizerProfitOff, out optimizerProfitOn);

                decimal testerDelta = tester.ProfitOn - tester.ProfitOff;
                decimal optimizerDelta = optimizerProfitOn - optimizerProfitOff;
                decimal expectedProfitOff = Math.Round(tester.BaseProfitOff, 6);
                decimal expectedProfitOn = Math.Round(tester.BaseProfitOff + tester.FundingSum, 6);
                decimal expectedOptimizerDelta = expectedProfitOn - expectedProfitOff;
                List<string> errors = new List<string>();

                if (tester.FundingCount <= 0)
                {
                    errors.Add("Тестер не вернул записей фандинга");
                }

                if (tester.FundingPositionCount != tester.FundingCount
                    || tester.FundingPositionSum != tester.FundingSum)
                {
                    errors.Add($"синтетические позиции != records: positions={tester.FundingPositionCount}, "
                        + $"records={tester.FundingCount}, positions_sum={tester.FundingPositionSum}, filtered_sum={tester.FundingSum}");
                }

                if (tester.BasePositionCountOff != tester.BasePositionCountOn
                    || tester.BaseProfitOff != tester.BaseProfitOn)
                {
                    errors.Add($"база Тестера изменилась между OFF/ON: positions={tester.BasePositionCountOff}/{tester.BasePositionCountOn}, "
                        + $"profit={tester.BaseProfitOff}/{tester.BaseProfitOn}");
                }

                if (tester.ProfitOff != expectedProfitOff || tester.ProfitOn != expectedProfitOn)
                {
                    errors.Add($"отчёт Тестера не совпал с точной суммой позиций: expected OFF={expectedProfitOff}, ON={expectedProfitOn}");
                }

                if (optimizerProfitOff != expectedProfitOff)
                {
                    errors.Add($"базовая прибыль OFF различается: expected={expectedProfitOff}, Optimizer={optimizerProfitOff}");
                }

                if (optimizerDelta != expectedOptimizerDelta)
                {
                    errors.Add($"дельта Оптимизатора != ожидаемому эффекту funding: actual={optimizerDelta}, expected={expectedOptimizerDelta}");
                }

                if (optimizerProfitOn != expectedProfitOn)
                {
                    errors.Add($"прибыль ON различается: expected={expectedProfitOn}, Optimizer={optimizerProfitOn}");
                }

                string metrics = $"Tester OFF={tester.ProfitOff}, ON={tester.ProfitOn}, delta={testerDelta}, "
                    + $"base_exact={tester.BaseProfitOff}, Optimizer OFF={optimizerProfitOff}, ON={optimizerProfitOn}, "
                    + $"delta={optimizerDelta}, expected_delta={expectedOptimizerDelta}, "
                    + $"filtered_sum={tester.FundingSum}, records={tester.FundingCount}";

                if (errors.Count > 0)
                {
                    RecordFail(method, string.Join(" | ", errors) + " | " + metrics);
                    return;
                }

                RecordPass(method, metrics);
            }
            catch (Exception error)
            {
                RecordFail(method, "parity exception: " + error.Message);
            }
        }

        private ParityTesterResult RunTesterParity(ExchangeCase exchangeCase)
        {
            Dictionary<string, JsonElement> snapshot = CaptureTesterParityConfigs();

            try
            {
                _context.DataSetName = exchangeCase.SetName;

                if (!SelectDataSet())
                {
                    throw new InvalidOperationException("не удалось выбрать сет " + exchangeCase.SetName);
                }

                CallParityRequired("tester_portfolio_set_config", new
                {
                    start_portfolio = 1000000m,
                    portfolio_calculation_enabled = false
                });
                CallParityRequired("tester_execution_set_config", new
                {
                    slippage_to_simple_order = 0,
                    slippage_to_stop_order = 0,
                    order_execution_type = "Touch",
                    non_trade_periods = new object[0]
                });
                CallParityRequired("tester_charges_set_config", new
                {
                    dividends_is_on = false,
                    taxes_is_on = false,
                    margin_regime = "Off"
                });

                _bot = CreateOne("SmaTrendSample", "funding_parity_" + exchangeCase.Exchange.ToLowerInvariant());

                if (string.IsNullOrEmpty(_bot))
                {
                    throw new InvalidOperationException("робот Тестера не создан");
                }

                SetParityTesterBotParams();
                _tab = GetTabName(_bot, "Simple");

                if (string.IsNullOrEmpty(_tab))
                {
                    throw new InvalidOperationException("вкладка Simple не найдена");
                }

                string security = GetFirstSecurityName();

                if (string.IsNullOrEmpty(security) || !ConfigureSimple(_bot, _tab, security))
                {
                    throw new InvalidOperationException("не удалось настроить вкладку Тестера");
                }

                CallParityRequired("bot_set_config_tab_simple", new
                {
                    bot_id = _bot,
                    tab_name = _tab,
                    commission_type = "None",
                    commission_value = 0m
                });
                WaitForReconnect();

                SetFundingCaseConfig(exchangeCase, false);
                TestMetrics offMetrics = RunAndGetMetrics();

                if (offMetrics == null)
                {
                    throw new InvalidOperationException("прогон Тестера OFF не завершился");
                }

                ParityTesterPass off = ReadParityTesterPass(offMetrics);
                SetFundingCaseConfig(exchangeCase, true);
                TestMetrics onMetrics = RunAndGetMetrics();

                if (onMetrics == null)
                {
                    throw new InvalidOperationException("прогон Тестера ON не завершился");
                }

                ParityTesterPass on = ReadParityTesterPass(onMetrics);
                int fundingCount;
                decimal fundingSum;
                ReadParityFundingSummary(exchangeCase.Exchange, out fundingCount, out fundingSum);

                return new ParityTesterResult
                {
                    ProfitOff = off.Metrics.ProfitAbs,
                    ProfitOn = on.Metrics.ProfitAbs,
                    BaseProfitOff = off.BaseProfit,
                    BaseProfitOn = on.BaseProfit,
                    BasePositionCountOff = off.BasePositionCount,
                    BasePositionCountOn = on.BasePositionCount,
                    FundingPositionCount = on.FundingPositionCount,
                    FundingPositionSum = on.FundingPositionSum,
                    FundingCount = fundingCount,
                    FundingSum = fundingSum
                };
            }
            finally
            {
                CallParityRequired("tester_stop", new { });
                DeleteAllRobots();
                RestoreTesterParityConfigs(snapshot);
            }
        }

        private ParityTesterPass ReadParityTesterPass(TestMetrics metrics)
        {
            string response = QuietCall("tester_get_report", new { });

            if (!TryParseJson(response, out JsonElement report))
            {
                throw new InvalidOperationException("не удалось прочитать позиции отчёта Тестера");
            }

            ParityTesterPass result = new ParityTesterPass();
            result.Metrics = metrics;

            foreach (JsonElement position in report.GetProperty("positions").EnumerateArray())
            {
                decimal profit = GetDecimal(position, "profit_abs");

                if (GetString(position, "security_name").EndsWith("_funding", StringComparison.Ordinal))
                {
                    result.FundingPositionCount++;
                    result.FundingPositionSum += profit;
                }
                else
                {
                    result.BasePositionCount++;
                    result.BaseProfit += profit;
                }
            }

            return result;
        }

        private void SetParityTesterBotParams()
        {
            Dictionary<string, object> parameters = new Dictionary<string, object>
            {
                ["Regime"] = "On",
                ["Volume type"] = "Contracts",
                ["Volume"] = 1m,
                ["Sma length"] = 20,
                ["Base Stop Percent"] = 50m
            };
            JsonElement response = CallParityRequired("bot_set_params", new { bot_id = _bot, parameters = parameters });
            List<string> missing = GetParamsNotUpdated(response, parameters.Keys);

            if (missing != null)
            {
                throw new InvalidOperationException("параметры Тестера не применены: " + string.Join(", ", missing));
            }
        }

        private void ReadParityFundingSummary(string exchange, out int count, out decimal sum)
        {
            JsonElement root = CallParityRequired("tester_funding_get_records", new { exchange = exchange, limit = 1000 });
            count = root.GetProperty("filtered_count").GetInt32();
            sum = root.GetProperty("filtered_sum").GetDecimal();
            int returned = root.GetProperty("records").GetArrayLength();

            if (returned != count)
            {
                throw new InvalidOperationException($"funding records truncated: filtered_count={count}, returned={returned}");
            }
        }

        private Dictionary<string, JsonElement> CaptureTesterParityConfigs()
        {
            Dictionary<string, JsonElement> result = new Dictionary<string, JsonElement>();
            result["tester_data_get_config"] = CallParityRequired("tester_data_get_config", new { });
            result["tester_portfolio_get_config"] = CallParityRequired("tester_portfolio_get_config", new { });
            result["tester_execution_get_config"] = CallParityRequired("tester_execution_get_config", new { });
            result["tester_charges_get_config"] = CallParityRequired("tester_charges_get_config", new { });
            result["tester_funding_get_config"] = CallParityRequired("tester_funding_get_config", new { });
            return result;
        }

        private void RestoreTesterParityConfigs(Dictionary<string, JsonElement> snapshot)
        {
            RestoreParityConfig("tester_funding_set_config", snapshot["tester_funding_get_config"], ParityFundingFields);
            RestoreParityConfig("tester_charges_set_config", snapshot["tester_charges_get_config"], ParityChargesFields);
            RestoreParityConfig("tester_execution_set_config", snapshot["tester_execution_get_config"], ParityExecutionFields);
            RestoreParityConfig("tester_portfolio_set_config", snapshot["tester_portfolio_get_config"], ParityPortfolioFields);
            RestoreParityConfig("tester_data_set_config", snapshot["tester_data_get_config"], ParityDataFields);
        }

        private void RunOptimizerParity(ExchangeCase exchangeCase,
            out decimal profitOff, out decimal profitOn)
        {
            ParityOptimizerSnapshot snapshot = CaptureOptimizerParitySnapshot();

            try
            {
                object dataRequest = new
                {
                    source_type = "Set",
                    set_name = exchangeCase.SetName,
                    type_tester_data = "Candle",
                    date_from = FundFromUtc.ToString("yyyy-MM-dd'T'HH:mm:ss"),
                    date_to = FundToUtc.ToString("yyyy-MM-dd'T'HH:mm:ss")
                };

                if (!ApplyOptimizerParityDataConfig(dataRequest, exchangeCase.SetName)
                    || !WaitForOptimizerParityStorage())
                {
                    throw new InvalidOperationException("хранилище Оптимизатора не загрузило сет " + exchangeCase.SetName);
                }

                CallParityRequired("optimizer_dividends_set_config", new
                {
                    dividends_is_on = false,
                    taxes_is_on = false,
                    margin_regime = "Off"
                });
                CallParityRequired("optimizer_trade_settings_set", new
                {
                    commission_type = "None",
                    commission_value = 0m,
                    order_execution_type = "Touch",
                    slippage_to_simple_order = 0,
                    slippage_to_stop_order = 0,
                    start_deposit = 1000000m,
                    clearing = new object[0],
                    non_trade_periods = new object[0]
                });
                CallParityRequired("optimizer_filters_set", new
                {
                    filter_profit_is_on = false,
                    filter_max_draw_down_is_on = false,
                    filter_middle_profit_is_on = false,
                    filter_profit_factor_is_on = false,
                    filter_deals_count_is_on = false
                });
                CallParityRequired("optimizer_phases_set", new
                {
                    time_start = FundFromUtc.ToString("yyyy-MM-dd'T'HH:mm:ss"),
                    time_end = FundToUtc.ToString("yyyy-MM-dd'T'HH:mm:ss"),
                    iteration_count = 1,
                    last_in_sample = true
                });
                CallParityRequired("optimizer_bot_set", new { strategy_name = "SmaTrendSample" });

                JsonElement tabs = CallParityRequired("optimizer_bot_tab_get_config", new { });
                CaptureOptimizerParityTabFiles(snapshot, tabs);

                foreach (JsonElement tab in tabs.GetProperty("tabs").EnumerateArray())
                {
                    CallParityRequired("optimizer_bot_tab_set_config", new
                    {
                        tab_name = tab.GetProperty("tab_name").GetString(),
                        security_name = exchangeCase.Security + ".txt",
                        security_class = exchangeCase.SecurityClass,
                        time_frame = "Min30"
                    });
                }

                CallParityRequired("optimizer_params_set", new
                {
                    parameters = new object[]
                    {
                        new { name = "Regime", value = "On" },
                        new { name = "Volume type", value = "Contracts" },
                        new { name = "Volume", value = 1m },
                        new { name = "Sma length", value = 20, start = 20, stop = 20, step = 1, on = true },
                        new { name = "Base Stop Percent", value = 50m }
                    }
                });

                SetOptimizerParityFunding(exchangeCase, false);
                profitOff = RunOptimizerParityPass();
                SetOptimizerParityFunding(exchangeCase, true);
                profitOn = RunOptimizerParityPass();
            }
            finally
            {
                RestoreOptimizerParitySnapshot(snapshot);
            }
        }

        private void SetOptimizerParityFunding(ExchangeCase exchangeCase, bool enabled)
        {
            CallParityRequired("optimizer_funding_set_config", new
            {
                moex_is_on = enabled && exchangeCase.Exchange == "MOEX",
                bybit_is_on = enabled && exchangeCase.Exchange == "Bybit",
                binance_is_on = enabled && exchangeCase.Exchange == "Binance",
                moex_time_zone = "Russian Standard Time",
                bybit_time_zone = "UTC",
                binance_time_zone = "UTC"
            });
        }

        private decimal RunOptimizerParityPass()
        {
            JsonElement started = CallParityRequired("optimizer_start", new { });

            if (!started.GetProperty("started").GetBoolean() || !WaitForOptimizerParityEnd())
            {
                throw new InvalidOperationException("прогон Оптимизатора не завершился");
            }

            JsonElement report = CallParityRequired("optimizer_get_report", new { });
            decimal profit = 0m;
            int reportCount = 0;

            foreach (JsonElement phase in report.GetProperty("fazes").EnumerateArray())
            {
                foreach (JsonElement item in phase.GetProperty("reports").EnumerateArray())
                {
                    profit += item.GetProperty("total_profit").GetDecimal();
                    reportCount++;
                }
            }

            if (reportCount != 1)
            {
                throw new InvalidOperationException("ожидался один отчёт Оптимизатора, получено: " + reportCount);
            }

            return profit;
        }

        private bool WaitForOptimizerParity()
        {
            DateTime deadline = DateTime.Now.AddSeconds(120);

            while (DateTime.Now < deadline)
            {
                string response = QuietCall("optimizer_data_get_config", new { });

                if (TryParseJson(response, out JsonElement _))
                {
                    return true;
                }

                Thread.Sleep(1000);
            }

            return false;
        }

        private bool ApplyOptimizerParityDataConfig(object request, string expectedSetName)
        {
            DateTime deadline = DateTime.Now.AddSeconds(180);
            int stableReads = 0;
            QuietCall("optimizer_data_set_config", request);

            while (DateTime.Now < deadline)
            {
                Thread.Sleep(1500);
                string response = QuietCall("optimizer_data_get_config", new { });

                if (TryParseJson(response, out JsonElement config))
                {
                    bool matches = GetString(config, "set_name") == expectedSetName
                        && GetString(config, "date_from").StartsWith(FundFromUtc.ToString("yyyy-MM-dd"))
                        && GetString(config, "date_to").StartsWith(FundToUtc.ToString("yyyy-MM-dd"));

                    if (matches)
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
                        QuietCall("optimizer_data_set_config", request);
                    }
                }
            }

            return false;
        }

        private bool WaitForOptimizerParityStorage()
        {
            DateTime deadline = DateTime.Now.AddSeconds(180);

            while (DateTime.Now < deadline)
            {
                string response = QuietCall("optimizer_data_get_status", new { });

                if (TryParseJson(response, out JsonElement status)
                    && GetBool(status, "is_loaded")
                    && status.TryGetProperty("securities_count", out JsonElement count)
                    && count.ValueKind == JsonValueKind.Number
                    && count.GetInt32() == 1)
                {
                    return true;
                }

                Thread.Sleep(1000);
            }

            return false;
        }

        private bool WaitForOptimizerParityEnd()
        {
            DateTime deadline = DateTime.Now.AddMinutes(10);

            while (DateTime.Now < deadline)
            {
                string response = QuietCall("optimizer_get_status", new { });

                if (TryParseJson(response, out JsonElement status)
                    && status.TryGetProperty("is_running", out JsonElement running)
                    && running.ValueKind == JsonValueKind.False)
                {
                    return true;
                }

                Thread.Sleep(2000);
            }

            return false;
        }

        private ParityOptimizerSnapshot CaptureOptimizerParitySnapshot()
        {
            ParityOptimizerSnapshot snapshot = new ParityOptimizerSnapshot();
            snapshot.Configs["optimizer_data_get_config"] = CallParityRequired("optimizer_data_get_config", new { });
            snapshot.Configs["optimizer_dividends_get_config"] = CallParityRequired("optimizer_dividends_get_config", new { });
            snapshot.Configs["optimizer_funding_get_config"] = CallParityRequired("optimizer_funding_get_config", new { });
            snapshot.Configs["optimizer_trade_settings_get"] = CallParityRequired("optimizer_trade_settings_get", new { });
            snapshot.Configs["optimizer_phases_get"] = CallParityRequired("optimizer_phases_get", new { });
            snapshot.Configs["optimizer_filters_get"] = CallParityRequired("optimizer_filters_get", new { });

            JsonElement bot = CallParityRequired("optimizer_bot_get", new { });
            snapshot.PreviousStrategy = GetString(bot, "strategy_name");
            snapshot.PreviousIsScript = GetBool(bot, "is_script");

            string engineDirectory = GetParityEngineDirectory();
            snapshot.Files.Add(CaptureParityFile(Path.Combine(engineDirectory, "SmaTrendSample_StandartOptimizerParameters.txt")));
            snapshot.Files.Add(CaptureParityFile(Path.Combine(engineDirectory, "SmaTrendSample_StandartOptimizerParametersOnOff.txt")));
            snapshot.Files.Add(CaptureParityFile(Path.Combine(engineDirectory, "FundingSpreadCapture_StandartOptimizerParameters.txt")));
            snapshot.Files.Add(CaptureParityFile(Path.Combine(engineDirectory, "FundingSpreadCapture_StandartOptimizerParametersOnOff.txt")));
            return snapshot;
        }

        private void CaptureOptimizerParityTabFiles(ParityOptimizerSnapshot snapshot, JsonElement tabs)
        {
            string engineDirectory = GetParityEngineDirectory();

            foreach (JsonElement tab in tabs.GetProperty("tabs").EnumerateArray())
            {
                string tabName = GetString(tab, "tab_name");
                snapshot.Files.Add(CaptureParityFile(Path.Combine(engineDirectory, tabName + "ConnectorCandles.txt")));
                snapshot.Files.Add(CaptureParityFile(Path.Combine(engineDirectory, tabName + "TimeFrameBuilder.txt")));
            }
        }

        private string GetParityEngineDirectory()
        {
            string binDirectory = Path.GetDirectoryName(_context.OsEnginePath) ?? string.Empty;
            return Path.Combine(binDirectory, "Engine");
        }

        private static ParityFileSnapshot CaptureParityFile(string path)
        {
            ParityFileSnapshot snapshot = new ParityFileSnapshot();
            snapshot.Path = path;
            snapshot.Existed = File.Exists(path);

            if (snapshot.Existed)
            {
                snapshot.Content = File.ReadAllBytes(path);
            }

            return snapshot;
        }

        private void RestoreOptimizerParitySnapshot(ParityOptimizerSnapshot snapshot)
        {
            RestoreParityConfig("optimizer_data_set_config", snapshot.Configs["optimizer_data_get_config"], ParityDataFields);
            RestoreParityConfig("optimizer_dividends_set_config", snapshot.Configs["optimizer_dividends_get_config"], ParityChargesFields);
            RestoreParityConfig("optimizer_funding_set_config", snapshot.Configs["optimizer_funding_get_config"], ParityFundingFields);
            RestoreParityConfig("optimizer_trade_settings_set", snapshot.Configs["optimizer_trade_settings_get"], ParityTradeFields);
            RestoreParityConfig("optimizer_phases_set", snapshot.Configs["optimizer_phases_get"], ParityPhaseFields);
            RestoreParityConfig("optimizer_filters_set", snapshot.Configs["optimizer_filters_get"], ParityFilterFields);

            if (string.IsNullOrWhiteSpace(snapshot.PreviousStrategy) == false)
            {
                CallParityRequired("optimizer_bot_set", new { strategy_name = "TwoTimeFramesBot" });
            }

            for (int i = 0; i < snapshot.Files.Count; i++)
            {
                RestoreParityFile(snapshot.Files[i]);
            }

            if (string.IsNullOrWhiteSpace(snapshot.PreviousStrategy) == false
                && snapshot.PreviousStrategy != "TwoTimeFramesBot")
            {
                CallParityRequired("optimizer_bot_set", new
                {
                    strategy_name = snapshot.PreviousStrategy,
                    is_script = snapshot.PreviousIsScript
                });
            }
        }

        private static void RestoreParityFile(ParityFileSnapshot snapshot)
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

        private JsonElement CallParityRequired(string method, object arguments)
        {
            string response = ToolsCall(method, arguments);

            if (!TryParseJson(response, out JsonElement root))
            {
                throw new InvalidOperationException(method + " failed: " + GetErrorText(response));
            }

            return root;
        }

        private void RestoreParityConfig(string method, JsonElement snapshot, string[] fields)
        {
            Dictionary<string, object> payload = new Dictionary<string, object>();

            for (int i = 0; i < fields.Length; i++)
            {
                if (snapshot.TryGetProperty(fields[i], out JsonElement value)
                    && value.ValueKind != JsonValueKind.Null
                    && value.ValueKind != JsonValueKind.Undefined)
                {
                    payload[fields[i]] = value.Clone();
                }
            }

            string response = _context.Client.ToolsCall(method, payload);

            if (IsError(response))
            {
                throw new InvalidOperationException("не удалось восстановить " + method + ": " + GetErrorText(response));
            }
        }

        #endregion
    }
}
