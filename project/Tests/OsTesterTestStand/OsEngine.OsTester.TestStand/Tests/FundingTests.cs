/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;

namespace OsEngine.OsTester.TestStand.Tests
{
    /// <summary>
    /// Модуль 10 — Funding: настройки фандинга тестера (round-trip + негативы), smoke/интеграционные E2E
    /// со сверкой каждой выданной записи с settled-базой и robot smoke с обязательными сделками.
    /// </summary>
    public partial class FundingTests : OsTesterTestsBase
    {
        /// <summary>
        /// Параметры E2E-проверки начисления фандинга для одной биржи.
        /// </summary>
        private sealed class ExchangeCase
        {
            public string Exchange = string.Empty;       // "MOEX", "Bybit", "Binance" (для wiki_funding_* и tester_funding_get_records)
            public string Security = string.Empty;       // имя бумаги в хранилище OsEngine
            public string FundingSecurity = string.Empty; // имя settled-базы; пусто = Security
            public string SecurityClass = string.Empty;  // класс бумаги (для различения spot/futures у BinanceData), "" если не нужен
            public string ServerType = string.Empty;     // коннектор свечей в OsData
            public string SetName = string.Empty;        // имя сета OsData
            public string TimeZoneId = string.Empty;     // таймзона начисления и преобразования EventTime в UTC
        }

        private sealed class SettledFundingEvent
        {
            public DateTimeOffset EventTimeUtc;
            public decimal? FundingRate;
            public decimal SwapRate;
            public decimal? SettlePrice;
            public decimal? MarkPrice;
            public string RateType = string.Empty;
        }

        // Фиксированное окно в прошлом (полный месяц): у архивных источников (BinanceData/BybitData)
        // данные текущего месяца ещё не полны, а у MOEX ISS/истории фандинга это окно есть целиком.
        private static readonly DateTime FundFromUtc = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
        private static readonly DateTime FundToUtc = new DateTime(2026, 11, 30, 23, 59, 59, DateTimeKind.Utc);

        private string _bot = string.Empty;

        private string _tab = string.Empty;

        public FundingTests(TestContext context, string module = "Funding") : base(context, module)
        {
        }

        public void RunAll()
        {
            WaitForTesterReady(60);
            TestFundingConfigRoundTrip();
            TestFundingConfigInvalidTimeZone();
            TestFundingAccrual();
            TestFundingRobotSmoke();
            TestFundingSpreadCaptureSmoke();
        }

        public void RunSpreadCaptureAll()
        {
            TestFundingSpreadCaptureSmoke();
        }

        #region Config

        private void TestFundingConfigRoundTrip()
        {
            const string method = "funding_config_roundtrip";
            JsonElement originalRoot = default;

            try
            {
                if (!TryCaptureFundingConfig(out originalRoot))
                {
                    RecordFail(method, "не удалось прочитать исходный конфиг");
                    return;
                }

                string set = ToolsCall("tester_funding_set_config", new
                {
                    moex_is_on = true,
                    bybit_is_on = true,
                    binance_is_on = true,
                    moex_time_zone = "UTC",
                    bybit_time_zone = "UTC",
                    binance_time_zone = "UTC"
                });

                if (IsError(set))
                {
                    RecordFail(method, "set_config вернул ошибку: " + GetErrorText(set));
                    return;
                }

                string got = QuietCall("tester_funding_get_config", new { });

                if (!TryParseJson(got, out JsonElement gotRoot))
                {
                    RecordFail(method, "не удалось прочитать конфиг после set");
                    return;
                }

                bool applied =
                    GetBool(gotRoot, "moex_is_on") == true
                    && GetBool(gotRoot, "bybit_is_on") == true
                    && GetBool(gotRoot, "binance_is_on") == true
                    && GetString(gotRoot, "moex_time_zone") == "UTC"
                    && GetString(gotRoot, "bybit_time_zone") == "UTC"
                    && GetString(gotRoot, "binance_time_zone") == "UTC";

                if (applied)
                {
                    RecordPass(method, "флаги и таймзоны применились");
                }
                else
                {
                    RecordFail(method, "настройки не применились");
                }
            }
            catch (Exception error)
            {
                RecordFail(method, "round-trip exception: " + error.Message);
            }
            finally
            {
                if (originalRoot.ValueKind == JsonValueKind.Object)
                {
                    RestoreFundingConfig(originalRoot, method);
                }
            }
        }

        private void TestFundingConfigInvalidTimeZone()
        {
            const string method = "funding_config_invalid_timezone";
            JsonElement originalRoot = default;

            try
            {
                if (!TryCaptureFundingConfig(out originalRoot))
                {
                    RecordFail(method, "не удалось сохранить исходный funding-конфиг");
                    return;
                }

                string mixedResponse = ToolsCall("tester_funding_set_config", new
                {
                    moex_is_on = !GetBool(originalRoot, "moex_is_on"),
                    moex_time_zone = "InvalidZone"
                });

                if (!IsError(mixedResponse))
                {
                    RecordFail(method, "невалидная таймзона не отклонена");
                    return;
                }

                string wrongTypeResponse = ToolsCall("tester_funding_set_config", new { moex_is_on = "true" });

                if (!IsError(wrongTypeResponse))
                {
                    RecordFail(method, "неправильный тип moex_is_on не отклонён");
                    return;
                }

                string unknownFieldResponse = ToolsCall("tester_funding_set_config", new { unknown_field = true });

                if (!IsError(unknownFieldResponse))
                {
                    RecordFail(method, "неизвестное поле не отклонено");
                    return;
                }

                string got = QuietCall("tester_funding_get_config", new { });

                if (!TryParseJson(got, out JsonElement current)
                    || !FundingConfigsEqual(originalRoot, current))
                {
                    RecordFail(method, "ошибочные payload частично изменили funding-конфиг");
                    return;
                }

                RecordPass(method, "таймзона, типы и неизвестные поля отклонены без частичных изменений");
            }
            catch (Exception error)
            {
                RecordFail(method, "config validation exception: " + error.Message);
            }
            finally
            {
                if (originalRoot.ValueKind == JsonValueKind.Object)
                {
                    RestoreFundingConfig(originalRoot, method);
                }
            }
        }

        #endregion

        #region E2E accrual

        private void TestFundingAccrual()
        {
            // Smoke/интеграционные E2E: каждая выданная запись сверяется с базой,
            // но полнота начисления всех возможных событий прогона отдельно не доказывается.
            string exchangeFilter = Environment.GetEnvironmentVariable("OSENGINE_FUNDING_TEST_EXCHANGE") ?? string.Empty;
            ExchangeCase[] cases =
            {
                new ExchangeCase { Exchange = "MOEX",    Security = "CNYRUBF",  SecurityClass = "",               ServerType = "MoexDataServer", SetName = "McpFundingMoex",   TimeZoneId = "Russian Standard Time" },
                new ExchangeCase { Exchange = "Binance", Security = "BTCUSDT",  SecurityClass = "FUT_USDT-M_USDT", ServerType = "BinanceData",    SetName = "McpFundingBinance", TimeZoneId = "UTC" },
                new ExchangeCase { Exchange = "Bybit",   Security = "BTCUSDT.P", SecurityClass = "",              ServerType = "BybitData",     SetName = "McpFundingBybit",   TimeZoneId = "UTC" }
            };

            for (int i = 0; i < cases.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(exchangeFilter) == false
                    && string.Equals(cases[i].Exchange, exchangeFilter, StringComparison.OrdinalIgnoreCase) == false)
                {
                    continue;
                }

                RunAccrualCase(cases[i]);
            }
        }

        private void RunAccrualCase(ExchangeCase exchangeCase)
        {
            string method = "funding_accrual_" + exchangeCase.Exchange.ToLowerInvariant();

            // 1) фандинг в Wiki/Funding (работает в любом режиме)
            if (!DownloadFunding(exchangeCase.Exchange, exchangeCase.Security))
            {
                RecordFail(method, "не удалось скачать фандинг " + exchangeCase.Security);
                return;
            }

            if (!TryGetSettledFundingEvents(exchangeCase, out List<SettledFundingEvent> settledEvents, out string historyError))
            {
                RecordFail(method, historyError);
                return;
            }

            // 2) свечи перпа через OsData (нужен режим data)
            if (!DownloadCandles(exchangeCase))
            {
                RecordFail(method, "не удалось скачать свечи " + exchangeCase.Security);
                return;
            }

            // 3) выбрать сет и включить фандинг биржи
            _context.DataSetName = exchangeCase.SetName;

            if (!SelectDataSet())
            {
                RecordFail(method, "не удалось выбрать сет " + exchangeCase.SetName);
                return;
            }

            JsonElement originalConfig = default;

            try
            {
                if (!TryCaptureFundingConfig(out originalConfig))
                {
                    RecordFail(method, "не удалось сохранить исходный funding-конфиг");
                    return;
                }

                SetFundingCaseConfig(exchangeCase, true);

                // 4) робот: медленный SMA + широкий стоп, чтобы позиция держалась несколько
                //    часов/дней и гарантированно пересекала время начисления фандинга
                _bot = CreateOne("SmaTrendSample", "funding_e2e_" + exchangeCase.Exchange.ToLowerInvariant());

                if (string.IsNullOrEmpty(_bot))
                {
                    RecordFail(method, "робот не создан");
                    return;
                }

                if (!SetBotParamsStrict(_bot, new Dictionary<string, object>
                {
                    ["Regime"] = "On",
                    ["Sma length"] = 20,
                    ["Base Stop Percent"] = 50m
                }, method))
                {
                    return;
                }

                _tab = GetTabName(_bot, "Simple");

                if (string.IsNullOrEmpty(_tab))
                {
                    RecordFail(method, "вкладка Simple не найдена");
                    return;
                }

                string security = GetFirstSecurityName();

                if (string.IsNullOrEmpty(security))
                {
                    RecordFail(method, "нет бумаги в сете");
                    return;
                }

                if (!ConfigureSimple(_bot, _tab, security))
                {
                    RecordFail(method, "не удалось настроить вкладку");
                    return;
                }

                WaitForReconnect();

                bool finished = StartTestAndWait(600);

                if (!finished)
                {
                    RecordFail(method, "прогон не завершился");
                    return;
                }

                // 5) проверить начисления
                VerifyAccrual(exchangeCase, settledEvents, method);
            }
            catch (Exception error)
            {
                RecordFail(method, "funding E2E exception: " + error.Message);
            }
            finally
            {
                DeleteAllRobots();

                if (originalConfig.ValueKind == JsonValueKind.Object)
                {
                    RestoreFundingConfig(originalConfig, method);
                }
            }
        }

        private void TestFundingRobotSmoke()
        {
            const string method = "funding_robot_smoke";

            // Bybit BTCUSDT.P — больше данных фандинга, VPN не нужен
            ExchangeCase exchangeCase = new ExchangeCase
            {
                Exchange = "Bybit",
                Security = "BTCUSDT.P",
                SecurityClass = "",
                ServerType = "BybitData",
                SetName = "McpFundingRobotBybit"
            };

            // 1) фандинг + свечи
            if (!DownloadFunding(exchangeCase.Exchange, exchangeCase.Security))
            {
                RecordFail(method, "не удалось скачать фандинг " + exchangeCase.Security);
                return;
            }

            if (!DownloadCandles(exchangeCase))
            {
                RecordFail(method, "не удалось скачать свечи " + exchangeCase.Security);
                return;
            }

            _context.DataSetName = exchangeCase.SetName;

            if (!SelectDataSet())
            {
                RecordFail(method, "не удалось выбрать сет " + exchangeCase.SetName);
                return;
            }

            JsonElement originalConfig = default;

            try
            {
                if (!TryCaptureFundingConfig(out originalConfig))
                {
                    RecordFail(method, "не удалось сохранить funding-конфиг перед robot smoke");
                    return;
                }

                SetFundingDisabledForRobotSmoke();

                // 2) робот
                _bot = CreateOne("FundingHistoryScreener", "funding_robot_smoke");

                if (string.IsNullOrEmpty(_bot))
                {
                    RecordFail(method, "робот не создан");
                    return;
                }

                // 3) параметры: вкл. торговлю и ослабляем фильтр фандинга, чтобы он мог входить
                if (!SetBotParamsStrict(_bot, new Dictionary<string, object>
                {
                    ["Regime"] = "On",
                    ["Funding exchange"] = "Bybit",
                    ["Min history count"] = 1,
                    ["Min average abs funding"] = 0m,
                    ["Max settled age days"] = 500
                }, method))
                {
                    return;
                }

                _tab = GetTabName(_bot, "Screener");

                if (string.IsNullOrEmpty(_tab))
                {
                    RecordFail(method, "вкладка Screener не найдена");
                    return;
                }

                string security = GetFirstSecurityName();

                if (string.IsNullOrEmpty(security))
                {
                    RecordFail(method, "нет бумаги в сете");
                    return;
                }

                List<object> securities = new List<object>();
                securities.Add(new { name = security, class_name = "", is_on = true });

                if (!ConfigureScreener(_bot, _tab, securities))
                {
                    RecordFail(method, "не удалось настроить скринер");
                    return;
                }

                WaitForReconnect();

                // 4) прогон + метрики
                TestMetrics metrics = RunAndGetMetrics();

                if (metrics == null)
                {
                    RecordFail(method, "прогон не завершился или отчёт не прочитан");
                    return;
                }

                if (metrics.Trades <= 0)
                {
                    RecordFail(method, "прогон завершился, но робот не совершил ни одной сделки");
                    return;
                }

                RecordPass(method, "прогон завершён, робот совершил сделок: " + metrics.Trades);
            }
            catch (Exception error)
            {
                RecordFail(method, "robot smoke exception: " + error.Message);
            }
            finally
            {
                DeleteAllRobots();

                if (originalConfig.ValueKind == JsonValueKind.Object)
                {
                    RestoreFundingConfig(originalConfig, method);
                }
            }
        }

        private void TestFundingSpreadCaptureSmoke()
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
            RunSpreadCaptureCase(exchangeCase, "funding_spread_capture_smoke", false);
        }

        public void RunMoexSourcesTesterAll()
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

                RunSpreadCaptureCase(cases[i], "funding_moex_" + cases[i].ServerType.ToLowerInvariant() + "_tester", true);
            }
        }

        private void RunSpreadCaptureCase(ExchangeCase exchangeCase, string method, bool verifyAccrual)
        {
            List<SettledFundingEvent> settledEvents = new List<SettledFundingEvent>();

            if (verifyAccrual)
            {
                if (!EnsureCachedOrDownloadedFunding(exchangeCase, out settledEvents, out string historyError))
                {
                    RecordFail(method, historyError);
                    return;
                }
            }
            else if (!DownloadFunding(exchangeCase.Exchange, exchangeCase.Security))
            {
                RecordFail(method, "не удалось скачать фандинг " + exchangeCase.Security);
                return;
            }

            if (!DownloadCandles(exchangeCase))
            {
                RecordFail(method, "не удалось скачать свечи " + exchangeCase.Security);
                return;
            }

            _context.DataSetName = exchangeCase.SetName;

            if (!SelectDataSet())
            {
                RecordFail(method, "не удалось выбрать сет " + exchangeCase.SetName);
                return;
            }

            JsonElement originalConfig = default;

            try
            {
                if (!TryCaptureFundingConfig(out originalConfig))
                {
                    RecordFail(method, "не удалось сохранить funding-конфиг перед spread capture smoke");
                    return;
                }

                if (verifyAccrual)
                {
                    SetFundingCaseConfig(exchangeCase, true);
                }
                else
                {
                    SetFundingDisabledForRobotSmoke();
                }

                _bot = CreateOne("FundingSpreadCapture", "funding_spread_capture_smoke");

                if (string.IsNullOrEmpty(_bot))
                {
                    RecordFail(method, "робот FundingSpreadCapture не создан");
                    return;
                }

                if (!SetBotParamsStrict(_bot, new Dictionary<string, object>
                {
                    ["Regime"] = "On",
                    ["Volume type"] = "Contracts",
                    ["Volume"] = 1m,
                    ["Futures price coefficient"] = 1m,
                    ["Hedge ratio"] = 1m,
                    ["Max hedge deviation percent"] = 100m,
                    ["Futures mode"] = "Off",
                    ["Spot mode"] = "OnlyLong",
                    ["Min abs spread percent"] = 0m,
                    ["Entry window seconds"] = 3600,
                    ["Min seconds before funding"] = 0,
                    ["Exit candles after funding"] = verifyAccrual ? 2 : 1,
                    ["Max holding minutes"] = 10080,
                    ["Close on data loss"] = false,
                    ["Close on shutdown"] = false,
                    ["Check second leg"] = "Off",
                    ["Use current funding filter"] = "Off",
                    ["Funding exchange"] = "Auto"
                }, method))
                {
                    return;
                }

                List<string> tabs = GetSimpleTabNames(_bot);

                if (tabs.Count != 2)
                {
                    RecordFail(method, "ожидалось две Simple-вкладки, получено: " + tabs.Count);
                    return;
                }

                string security = GetFirstSecurityName();

                if (string.IsNullOrEmpty(security))
                {
                    RecordFail(method, "нет бумаги в сете");
                    return;
                }

                for (int i = 0; i < tabs.Count; i++)
                {
                    if (!ConfigureSimple(_bot, tabs[i], security))
                    {
                        RecordFail(method, "не удалось настроить вкладку " + tabs[i]);
                        return;
                    }
                }

                WaitForReconnect();
                TestMetrics metrics = RunAndGetMetrics();

                if (metrics == null)
                {
                    RecordFail(method, "прогон не завершился или отчёт не прочитан");
                    return;
                }

                if (metrics.Trades <= 0)
                {
                    RecordFail(method, "робот не совершил ни одной сделки");
                    return;
                }

                if (verifyAccrual)
                {
                    VerifyAccrual(exchangeCase, settledEvents, method);
                    return;
                }

                RecordPass(method, "одиночная spot-нога открылась и закрылась через после-событийную свечу; trades=" + metrics.Trades);
            }
            catch (Exception error)
            {
                RecordFail(method, "spread capture smoke exception: " + error.Message);
            }
            finally
            {
                DeleteAllRobots();

                if (originalConfig.ValueKind == JsonValueKind.Object)
                {
                    RestoreFundingConfig(originalConfig, method);
                }
            }
        }

        private void SetFundingCaseConfig(ExchangeCase exchangeCase, bool enabled)
        {
            string response = ToolsCall("tester_funding_set_config", new
            {
                moex_is_on = enabled && exchangeCase.Exchange == "MOEX",
                bybit_is_on = enabled && exchangeCase.Exchange == "Bybit",
                binance_is_on = enabled && exchangeCase.Exchange == "Binance",
                moex_time_zone = "Russian Standard Time",
                bybit_time_zone = "UTC",
                binance_time_zone = "UTC"
            });

            if (IsError(response))
            {
                throw new InvalidOperationException("tester_funding_set_config failed: " + GetErrorText(response));
            }
        }

        private void SetFundingDisabledForRobotSmoke()
        {
            string response = ToolsCall("tester_funding_set_config", new
            {
                moex_is_on = false,
                bybit_is_on = false,
                binance_is_on = false
            });

            if (IsError(response))
            {
                throw new InvalidOperationException("failed to disable funding for robot smoke: " + GetErrorText(response));
            }
        }

        private void VerifyAccrual(ExchangeCase exchangeCase, List<SettledFundingEvent> settledEvents, string method)
        {
            List<string> errors = new List<string>();
            string unknownExchange = QuietCall("tester_funding_get_records", new { exchange = "Unknown" });

            if (!IsError(unknownExchange))
            {
                RecordFail(method, "unknown exchange в tester_funding_get_records не отклонена");
                return;
            }

            string wrongExchangeType = QuietCall("tester_funding_get_records", new { exchange = 1 });

            if (!IsError(wrongExchangeType))
            {
                RecordFail(method, "неправильный тип exchange в tester_funding_get_records не отклонён");
                return;
            }

            string records = QuietCall("tester_funding_get_records", new
            {
                exchange = exchangeCase.Exchange,
                limit = 1000
            });

            if (!TryParseJson(records, out JsonElement recordsRoot))
            {
                RecordFail(method, "не удалось прочитать tester_funding_get_records");
                return;
            }

            int filteredCount = recordsRoot.TryGetProperty("filtered_count", out JsonElement filteredElement)
                && filteredElement.ValueKind == JsonValueKind.Number
                ? filteredElement.GetInt32()
                : 0;

            decimal filteredSum = recordsRoot.TryGetProperty("filtered_sum", out JsonElement sumElement)
                && sumElement.ValueKind == JsonValueKind.Number
                ? sumElement.GetDecimal()
                : 0m;

            if (filteredCount <= 0)
            {
                errors.Add("tester_funding_get_records не содержит начислений");
            }

            if (!recordsRoot.TryGetProperty("records", out JsonElement recordItems)
                || recordItems.ValueKind != JsonValueKind.Array)
            {
                RecordFail(method, "в tester_funding_get_records отсутствует массив records");
                return;
            }

            if (recordItems.GetArrayLength() != filteredCount)
            {
                errors.Add($"filtered_count={filteredCount}, но получено записей={recordItems.GetArrayLength()}");
            }

            string report = QuietCall("tester_get_report", new { });
            int fundingCashFlows = 0;
            decimal cashFlowSum = 0m;

            if (TryParseJson(report, out JsonElement reportRoot)
                && reportRoot.TryGetProperty("cash_flows", out JsonElement cashFlows)
                && cashFlows.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement entry in cashFlows.EnumerateArray())
                {
                    if (GetString(entry, "type") == "funding"
                        && GetString(entry, "exchange") == exchangeCase.Exchange)
                    {
                        fundingCashFlows++;
                        cashFlowSum += GetDecimal(entry, "amount");
                    }
                }
            }
            else
            {
                errors.Add("не удалось прочитать cash_flows из tester_get_report");
            }

            if (fundingCashFlows != filteredCount)
            {
                errors.Add($"records={filteredCount}, cash_flows={fundingCashFlows}");
            }

            if (cashFlowSum != filteredSum)
            {
                errors.Add($"filtered_sum={filteredSum}, cash_flows_sum={cashFlowSum}");
            }

            foreach (JsonElement record in recordItems.EnumerateArray())
            {
                string validationError = ValidateFundingRecord(exchangeCase, settledEvents, record);

                if (validationError != null)
                {
                    errors.Add(validationError);
                }
            }

            if (errors.Count == 0)
            {
                RecordPass(method, $"smoke: {filteredCount} записей сверены с settled-базой, "
                    + $"сумма={filteredSum}, cash_flows={fundingCashFlows}");
                return;
            }

            int shownCount = Math.Min(errors.Count, 5);
            string details = string.Join(" | ", errors.GetRange(0, shownCount));

            if (errors.Count > shownCount)
            {
                details += $" | ещё ошибок={errors.Count - shownCount}";
            }

            RecordFail(method, details);
        }

        private string? ValidateFundingRecord(ExchangeCase exchangeCase,
            List<SettledFundingEvent> settledEvents, JsonElement record)
        {
            string eventTimeText = GetString(record, "event_time");

            if (!DateTime.TryParse(eventTimeText, CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out DateTime eventLocal))
            {
                return "некорректное event_time в записи: " + eventTimeText;
            }

            TimeZoneInfo timeZone = TimeZoneInfo.FindSystemTimeZoneById(exchangeCase.TimeZoneId);
            DateTime eventUtc = TimeZoneInfo.ConvertTimeToUtc(
                DateTime.SpecifyKind(eventLocal, DateTimeKind.Unspecified), timeZone);
            SettledFundingEvent? settled = null;

            for (int i = 0; i < settledEvents.Count; i++)
            {
                if (settledEvents[i].EventTimeUtc.UtcDateTime == eventUtc)
                {
                    settled = settledEvents[i];
                    break;
                }
            }

            if (settled == null)
            {
                return $"для записи не найдено settled-событие: {eventTimeText}";
            }

            if (settled.RateType == "Special")
            {
                return $"начислено Binance Special-событие: {eventTimeText}";
            }

            if (GetString(record, "security_name") != GetFundingSecurity(exchangeCase))
            {
                return $"security_name не совпадает: {GetString(record, "security_name")}";
            }

            decimal? recordRate = GetNullableDecimal(record, "rate");

            if (recordRate != settled.FundingRate)
            {
                return $"ставка не совпадает на {eventTimeText}: record={recordRate}, base={settled.FundingRate}";
            }

            decimal price = GetDecimal(record, "price");
            decimal volume = GetDecimal(record, "volume");
            decimal amount = GetDecimal(record, "amount");
            string direction = GetString(record, "direction");
            decimal sign;

            if (direction == "Sell")
            {
                sign = -1m;
            }
            else if (direction == "Buy")
            {
                sign = 1m;
            }
            else
            {
                return $"неизвестное direction={direction}";
            }

            decimal expectedAmount;

            if (exchangeCase.Exchange == "MOEX")
            {
                decimal recordSwapRate = GetDecimal(record, "swap_rate");

                if (recordSwapRate != settled.SwapRate)
                {
                    return $"swap_rate не совпадает на {eventTimeText}";
                }

                if (settled.SettlePrice.HasValue && price != settled.SettlePrice.Value)
                {
                    return $"settle_price не совпадает на {eventTimeText}";
                }

                expectedAmount = -sign * volume * settled.SwapRate;
            }
            else
            {
                if (settled.MarkPrice.HasValue && price != settled.MarkPrice.Value)
                {
                    return $"mark_price не совпадает на {eventTimeText}";
                }

                if (!settled.FundingRate.HasValue)
                {
                    return $"в базе нет funding_rate на {eventTimeText}";
                }

                expectedAmount = -sign * volume * price * settled.FundingRate.Value;
            }

            if (amount != expectedAmount)
            {
                return $"сумма не совпадает на {eventTimeText}: record={amount}, expected={expectedAmount}";
            }

            return null;
        }

        #endregion

        #region Data preparation

        private static string GetFundingSecurity(ExchangeCase exchangeCase)
        {
            return string.IsNullOrWhiteSpace(exchangeCase.FundingSecurity)
                ? exchangeCase.Security
                : exchangeCase.FundingSecurity;
        }

        private bool TryGetSettledFundingEvents(ExchangeCase exchangeCase,
            out List<SettledFundingEvent> settledEvents, out string error)
        {
            settledEvents = new List<SettledFundingEvent>();
            error = string.Empty;

            try
            {
                string response = QuietCall("wiki_funding_get_history", new
                {
                    security_name = GetFundingSecurity(exchangeCase),
                    exchange = exchangeCase.Exchange,
                    date_from = FundFromUtc.ToString("o"),
                    date_to = FundToUtc.ToString("o"),
                    limit = 1000,
                    refresh = true
                });

                if (!TryParseJson(response, out JsonElement root))
                {
                    error = "не удалось прочитать settled-историю " + exchangeCase.Security;
                    return false;
                }

                if (!root.TryGetProperty("events", out JsonElement events)
                    || events.ValueKind != JsonValueKind.Array)
                {
                    error = "в settled-истории нет events для " + exchangeCase.Security;
                    return false;
                }

                foreach (JsonElement fundingEvent in events.EnumerateArray())
                {
                    string timeText = GetString(fundingEvent, "event_time_utc");

                    if (!DateTimeOffset.TryParse(timeText, CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out DateTimeOffset eventTimeUtc))
                    {
                        error = "некорректное event_time_utc в базе: " + timeText;
                        return false;
                    }

                    settledEvents.Add(new SettledFundingEvent
                    {
                        EventTimeUtc = eventTimeUtc,
                        FundingRate = GetNullableDecimal(fundingEvent, "funding_rate"),
                        SwapRate = GetDecimal(fundingEvent, "swap_rate"),
                        SettlePrice = GetNullableDecimal(fundingEvent, "settle_price"),
                        MarkPrice = GetNullableDecimal(fundingEvent, "mark_price"),
                        RateType = GetString(fundingEvent, "rate_type")
                    });
                }

                if (settledEvents.Count == 0)
                {
                    error = "settled-история пуста для " + exchangeCase.Security;
                    return false;
                }

                return true;
            }
            catch (Exception exception)
            {
                error = "ошибка чтения settled-истории: " + exception.Message;
                return false;
            }
        }

        private bool EnsureCachedOrDownloadedFunding(ExchangeCase exchangeCase,
            out List<SettledFundingEvent> settledEvents, out string error)
        {
            if (TryGetSettledFundingEvents(exchangeCase, out settledEvents, out error))
            {
                return true;
            }

            if (!DownloadFunding(exchangeCase.Exchange, GetFundingSecurity(exchangeCase)))
            {
                error = "локальная settled-история отсутствует, а скачать funding не удалось: " + error;
                return false;
            }

            return TryGetSettledFundingEvents(exchangeCase, out settledEvents, out error);
        }

        private bool DownloadFunding(string exchange, string securityName)
        {
            string start = ToolsCall("wiki_funding_download_start", new
            {
                exchange = exchange,
                securities = new[] { securityName },
                mode = "Range",
                date_from = FundFromUtc.ToString("o"),
                date_to = FundToUtc.ToString("o")
            });

            if (IsError(start))
            {
                return false;
            }

            for (int i = 0; i < 120; i++)
            {
                string status = QuietCall("wiki_funding_download_status", new { });

                if (TryParseJson(status, out JsonElement root)
                    && root.TryGetProperty("is_running", out JsonElement isRunning)
                    && isRunning.ValueKind == JsonValueKind.False)
                {
                    return true;
                }

                System.Threading.Thread.Sleep(1000);
            }

            return false;
        }

        private bool DownloadCandles(ExchangeCase exchangeCase)
        {
            // свечи качаются в режиме data; после скачивания возвращаемся в testerlight
            _context.RestartOsEngine(string.Empty);
            ToolsCall("terminal_open_mode", new { mode = "data" });

            bool ready = WaitForDataMode();

            bool ok = false;

            if (ready)
            {
                ok = EnsureFundingSet(exchangeCase);
            }

            _context.RestartOsEngine("-testerlight");

            if (!WaitForTesterReady(60))
            {
                return false;
            }

            return ok;
        }

        private bool WaitForDataMode()
        {
            DateTime deadline = DateTime.Now.AddSeconds(120);

            while (DateTime.Now < deadline)
            {
                string response = QuietCall("data_get_sets", new { });

                if (TryParseJson(response, out JsonElement root) && root.ValueKind == JsonValueKind.Array)
                {
                    return true;
                }

                System.Threading.Thread.Sleep(1000);
            }

            return false;
        }

        private bool EnsureFundingSet(ExchangeCase exchangeCase)
        {
            // убрать возможный пустой/неполный сет от прошлых прогонов и качать заново
            ToolsCall("data_delete_set", new { name = exchangeCase.SetName });

            ToolsCall("server_management_activate", new { type = exchangeCase.ServerType });
            System.Threading.Thread.Sleep(2000);
            ToolsCall("server_instance_connect", new { type = exchangeCase.ServerType, number = 0 });

            if (!WaitForServerSecurities(exchangeCase.ServerType))
            {
                return false;
            }

            string create = ToolsCall("data_create_set", new
            {
                name = exchangeCase.SetName,
                source = exchangeCase.ServerType,
                source_name = exchangeCase.ServerType,
                timeframes = new[] { "Min30" },
                date_from = FundFromUtc.ToString("yyyy-MM-dd'T'HH:mm:ss"),
                date_to = FundToUtc.ToString("yyyy-MM-dd'T'HH:mm:ss")
            });

            if (IsError(create))
            {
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

            string add = ToolsCall("data_set_securities_add", new
            {
                name = exchangeCase.SetName,
                securities = new object[] { securityInput }
            });

            if (IsError(add))
            {
                return false;
            }

            ToolsCall("data_set_on", new { name = exchangeCase.SetName });

            bool loaded = WaitForLoad(exchangeCase.SetName);

            ToolsCall("data_set_off", new { name = exchangeCase.SetName });

            return loaded && HasExpectedFundingSetSource(exchangeCase);
        }

        private bool HasExpectedFundingSetSource(ExchangeCase exchangeCase)
        {
            string response = ToolsCall("data_set_settings_get", new { name = exchangeCase.SetName });

            if (!TryParseJson(response, out JsonElement settings))
            {
                return false;
            }

            return GetString(settings, "source") == exchangeCase.ServerType
                && GetString(settings, "source_name") == exchangeCase.ServerType;
        }

        private bool WaitForServerSecurities(string source)
        {
            DateTime deadline = DateTime.Now.AddSeconds(120);

            while (DateTime.Now < deadline)
            {
                string response = QuietCall("server_instance_get_securities", new { type = source });

                if (TryParseJson(response, out JsonElement root)
                    && root.TryGetProperty("securities", out JsonElement list)
                    && list.ValueKind == JsonValueKind.Array
                    && list.GetArrayLength() > 0)
                {
                    return true;
                }

                System.Threading.Thread.Sleep(2000);
            }

            return false;
        }

        private bool WaitForLoad(string setName)
        {
            DateTime deadline = DateTime.Now.AddSeconds(600);
            int zeroSeconds = 0;

            while (DateTime.Now < deadline)
            {
                string response = QuietCall("data_get_set_status", new { name = setName });

                if (TryParseJson(response, out JsonElement root)
                    && root.TryGetProperty("percent_load", out JsonElement percentElement)
                    && percentElement.ValueKind == JsonValueKind.Number)
                {
                    decimal percent = percentElement.GetDecimal();

                    if (percent >= 100m)
                    {
                        return true;
                    }

                    zeroSeconds = percent > 0m ? 0 : zeroSeconds + 3;
                }

                // архивные источники (BinanceData/BybitData) листируют S3 + качают месячный zip —
                // первая свеча может появиться заметно позже 45с
                if (zeroSeconds >= 180)
                {
                    return false;
                }

                System.Threading.Thread.Sleep(3000);
            }

            return false;
        }

        #endregion

        #region Helpers

        private bool TryCaptureFundingConfig(out JsonElement snapshot)
        {
            snapshot = default;
            string response = QuietCall("tester_funding_get_config", new { });

            if (!TryParseJson(response, out JsonElement root))
            {
                return false;
            }

            snapshot = root.Clone();
            return true;
        }

        private bool RestoreFundingConfig(JsonElement snapshot, string method)
        {
            string response = ToolsCall("tester_funding_set_config", new
            {
                moex_is_on = GetBool(snapshot, "moex_is_on"),
                bybit_is_on = GetBool(snapshot, "bybit_is_on"),
                binance_is_on = GetBool(snapshot, "binance_is_on"),
                moex_time_zone = GetString(snapshot, "moex_time_zone"),
                bybit_time_zone = GetString(snapshot, "bybit_time_zone"),
                binance_time_zone = GetString(snapshot, "binance_time_zone")
            });

            if (IsError(response))
            {
                RecordFail(method, "не удалось восстановить funding-конфиг: " + GetErrorText(response));
                return false;
            }

            string got = QuietCall("tester_funding_get_config", new { });

            if (!TryParseJson(got, out JsonElement current)
                || FundingConfigsEqual(snapshot, current) == false)
            {
                RecordFail(method, "funding-конфиг после восстановления не совпадает с исходным");
                return false;
            }

            return true;
        }

        private static bool FundingConfigsEqual(JsonElement expected, JsonElement actual)
        {
            return GetBool(expected, "moex_is_on") == GetBool(actual, "moex_is_on")
                && GetBool(expected, "bybit_is_on") == GetBool(actual, "bybit_is_on")
                && GetBool(expected, "binance_is_on") == GetBool(actual, "binance_is_on")
                && GetString(expected, "moex_time_zone") == GetString(actual, "moex_time_zone")
                && GetString(expected, "bybit_time_zone") == GetString(actual, "bybit_time_zone")
                && GetString(expected, "binance_time_zone") == GetString(actual, "binance_time_zone");
        }

        private List<string> GetSimpleTabNames(string botId)
        {
            List<string> result = new List<string>();
            string response = QuietCall("bot_get_sources", new { bot_id = botId });

            if (!TryParseJson(response, out JsonElement root)
                || !root.TryGetProperty("sources", out JsonElement list)
                || list.ValueKind != JsonValueKind.Array)
            {
                return result;
            }

            foreach (JsonElement source in list.EnumerateArray())
            {
                if (GetString(source, "type") == "Simple")
                {
                    result.Add(GetString(source, "name"));
                }
            }

            return result;
        }

        private string CreateOne(string strategyName, string desiredName)
        {
            string response = ToolsCall("bot_create", new { strategy_name = strategyName, name = desiredName });

            if (!TryParseJson(response, out JsonElement root))
            {
                return string.Empty;
            }

            return root.TryGetProperty("name", out JsonElement nameElement)
                ? nameElement.GetString() ?? string.Empty
                : string.Empty;
        }

        private bool ConfigureScreener(string botId, string tabName, List<object> securities)
        {
            string response = ToolsCall("bot_set_config_tab_screener", new
            {
                bot_id = botId,
                tab_name = tabName,
                server_type = "Tester",
                server_name = "Tester",
                portfolio_name = "GodMode",
                emulator_is_on = true,
                time_frame = "Min30",
                securities = securities
            });

            return !IsError(response);
        }

        private bool ConfigureSimple(string botId, string tabName, string security)
        {
            string response = ToolsCall("bot_set_config_tab_simple", new
            {
                bot_id = botId,
                tab_name = tabName,
                server_type = "Tester",
                server_full_name = "Tester",
                portfolio_name = "GodMode",
                emulator_is_on = true,
                security_name = security,
                time_frame = "Min30"
            });

            return !IsError(response);
        }

        private static decimal GetDecimal(JsonElement root, string name)
        {
            return root.TryGetProperty(name, out JsonElement element) && element.ValueKind == JsonValueKind.Number
                ? element.GetDecimal()
                : 0m;
        }

        private static decimal? GetNullableDecimal(JsonElement root, string name)
        {
            return root.TryGetProperty(name, out JsonElement element) && element.ValueKind == JsonValueKind.Number
                ? element.GetDecimal()
                : (decimal?)null;
        }

        private static bool GetBool(JsonElement root, string name)
        {
            return root.TryGetProperty(name, out JsonElement element)
                && (element.ValueKind == JsonValueKind.True || element.ValueKind == JsonValueKind.False)
                && element.GetBoolean();
        }

        private static string GetString(JsonElement root, string name)
        {
            return root.TryGetProperty(name, out JsonElement element) && element.ValueKind == JsonValueKind.String
                ? element.GetString() ?? string.Empty
                : string.Empty;
        }

        #endregion
    }
}
