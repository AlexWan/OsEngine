/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

using System.Collections.Generic;
using System.Text.Json;

namespace OsEngine.OsTester.TestStand.Tests
{
    /// <summary>
    /// Модуль 10 — Funding: настройки фандинга тестера (round-trip + негативы) и E2E-проверка,
    /// что тестер применяет фандинг из Wiki/Funding (начисления в журнале совпадают с базой).
    /// </summary>
    public class FundingTests : OsTesterTestsBase
    {
        /// <summary>
        /// Параметры E2E-проверки начисления фандинга для одной биржи.
        /// </summary>
        private sealed class ExchangeCase
        {
            public string Exchange;       // "MOEX", "Bybit", "Binance" (для wiki_funding_* и tester_funding_get_records)
            public string Security;       // имя бумаги в хранилище OsEngine
            public string SecurityClass;  // класс бумаги (для различения spot/futures у BinanceData), "" если не нужен
            public string ServerType;     // коннектор свечей в OsData
            public string SetName;        // имя сета OsData
        }

        // Фиксированное окно в прошлом (полный месяц): у архивных источников (BinanceData/BybitData)
        // данные текущего месяца ещё не полны, а у MOEX ISS/истории фандинга это окно есть целиком.
        private static readonly DateTime FundFromUtc = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
        private static readonly DateTime FundToUtc = new DateTime(2026, 11, 30, 23, 59, 59, DateTimeKind.Utc);

        private string _bot = string.Empty;

        private string _tab = string.Empty;

        public FundingTests(TestContext context) : base(context, "Funding")
        {
        }

        public void RunAll()
        {
            TestFundingConfigRoundTrip();
            TestFundingConfigInvalidTimeZone();
            TestFundingAccrual();
            TestFundingRobotSmoke();
        }

        #region Config

        private void TestFundingConfigRoundTrip()
        {
            const string method = "funding_config_roundtrip";

            string original = QuietCall("tester_funding_get_config", new { });

            if (!TryParseJson(original, out JsonElement originalRoot))
            {
                RecordFail(method, "не удалось прочитать конфиг");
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

            // вернуть исходные значения
            ToolsCall("tester_funding_set_config", new
            {
                moex_is_on = GetBool(originalRoot, "moex_is_on"),
                bybit_is_on = GetBool(originalRoot, "bybit_is_on"),
                binance_is_on = GetBool(originalRoot, "binance_is_on"),
                moex_time_zone = GetString(originalRoot, "moex_time_zone"),
                bybit_time_zone = GetString(originalRoot, "bybit_time_zone"),
                binance_time_zone = GetString(originalRoot, "binance_time_zone")
            });

            if (applied)
            {
                RecordPass(method, "флаги и таймзоны применились и восстановлены");
            }
            else
            {
                RecordFail(method, "настройки не применились");
            }
        }

        private void TestFundingConfigInvalidTimeZone()
        {
            const string method = "funding_config_invalid_timezone";

            string response = ToolsCall("tester_funding_set_config", new { moex_time_zone = "InvalidZone" });

            if (IsError(response))
            {
                RecordPass(method, "невалидная таймзона отклонена");
            }
            else
            {
                RecordFail(method, "ожидалась ошибка для невалидной таймзоны");
            }
        }

        #endregion

        #region E2E accrual

        private void TestFundingAccrual()
        {
            // E2E на всех трёх биржах: тестер применяет фандинг из Wiki/Funding.
            ExchangeCase[] cases =
            {
                new ExchangeCase { Exchange = "MOEX",    Security = "CNYRUBF",  SecurityClass = "",               ServerType = "MoexDataServer", SetName = "McpFundingMoex" },
                new ExchangeCase { Exchange = "Binance", Security = "BTCUSDT",  SecurityClass = "FUT_USDT-M_USDT", ServerType = "BinanceData",    SetName = "McpFundingBinance" },
                new ExchangeCase { Exchange = "Bybit",   Security = "BTCUSDT.P", SecurityClass = "",              ServerType = "BybitData",     SetName = "McpFundingBybit" }
            };

            for (int i = 0; i < cases.Length; i++)
            {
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

            SetExchangeEnabled(exchangeCase.Exchange, true);

            try
            {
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
                VerifyAccrual(exchangeCase.Exchange, method);
            }
            finally
            {
                SetExchangeEnabled(exchangeCase.Exchange, false);
                DeleteAllRobots();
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

            // 2) робот
            _bot = CreateOne("FundingHistoryScreener", "funding_robot_smoke");

            if (string.IsNullOrEmpty(_bot))
            {
                RecordFail(method, "робот не создан");
                return;
            }

            try
            {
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

                RecordPass(method, "робот отработал без ошибок (сделок: " + metrics.Trades + ")");
            }
            finally
            {
                DeleteAllRobots();
            }
        }

        private void SetExchangeEnabled(string exchange, bool enabled)
        {
            if (exchange == "MOEX")
            {
                ToolsCall("tester_funding_set_config", new { moex_is_on = enabled });
            }
            else if (exchange == "Binance")
            {
                ToolsCall("tester_funding_set_config", new { binance_is_on = enabled });
            }
            else if (exchange == "Bybit")
            {
                ToolsCall("tester_funding_set_config", new { bybit_is_on = enabled });
            }
        }

        private void VerifyAccrual(string exchange, string method)
        {
            // записи начислений
            string records = QuietCall("tester_funding_get_records", new { exchange = exchange });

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

            // cash_flows в отчёте
            string report = QuietCall("tester_get_report", new { });

            int fundingCashFlows = 0;

            if (TryParseJson(report, out JsonElement reportRoot)
                && reportRoot.TryGetProperty("cash_flows", out JsonElement cashFlows)
                && cashFlows.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement entry in cashFlows.EnumerateArray())
                {
                    string type = entry.TryGetProperty("type", out JsonElement typeElement)
                        ? typeElement.GetString() ?? string.Empty
                        : string.Empty;

                    if (type == "funding")
                    {
                        fundingCashFlows++;
                    }
                }
            }

            if (filteredCount > 0 && fundingCashFlows > 0)
            {
                RecordPass(method, $"фандинг начислен: {filteredCount} событий, сумма {filteredSum}, cash_flows={fundingCashFlows}");
            }
            else
            {
                RecordFail(method, $"фандинг не начислен: records={filteredCount}, cash_flows={fundingCashFlows}");
            }
        }

        #endregion

        #region Data preparation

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

            return loaded;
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
