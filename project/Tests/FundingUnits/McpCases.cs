// FundingLayer шаг 4 — offline-юниты вики-провайдера WikiFundingApi (wiki_funding_*).
// Проверяют схемы инструментов, статус базы, историю, список инструментов и закачку через
// FakeTransport и FundingUpdateMaster. Без сети и без пользовательской базы.
using System;
using System.IO;
using System.Text.Json;
using OsEngine.MCP.Json;
using OsEngine.MCP.Modules;
using OsEngine.Market.FundingLayer;
using OsEngine.Market.FundingLayer.Moex;
using OsEngine.Market.FundingLayer.Bybit;
using OsEngine.Wiki;

namespace OsEngine.Tests.FundingUnits
{
    internal static partial class Program
    {
        private const string BybitInstrumentsFixture =
            "{\"result\":{\"category\":\"linear\",\"list\":[" +
            "{\"symbol\":\"BTCUSDT\",\"contractType\":\"LinearPerpetual\",\"quoteCoin\":\"USDT\",\"status\":\"Trading\"}," +
            "{\"symbol\":\"ETHUSDT\",\"contractType\":\"LinearPerpetual\",\"quoteCoin\":\"USDT\",\"status\":\"Trading\"}," +
            "{\"symbol\":\"BTCUSDT\",\"contractType\":\"InversePerpetual\",\"quoteCoin\":\"USD\",\"status\":\"Trading\"}" +
            "],\"nextPageCursor\":\"\"}}";

        private static void CaseWikiFundingApi()
        {
            Console.WriteLine("-- вики-провайдер WikiFundingApi (wiki_funding_*)");

            string root = NewDownloadRoot("wiki-funding-api");
            FakeTransport transport = new FakeTransport();
            transport.Register("instruments-info", BybitInstrumentsFixture);

            WikiFundingApi api = new WikiFundingApi(root, transport);

            TestWikiToolsList(api);
            TestWikiDatabaseStatus(api, root);
            TestWikiHistory(api, root);
            TestWikiInstruments(api);
            TestWikiDownload(api, root, transport);
            TestWikiMasterFunding();
        }

        private static void TestWikiToolsList(WikiFundingApi api)
        {
            Console.WriteLine("-- tools/list wiki_funding_*");

            System.Collections.Generic.List<McpTool> tools = api.GetTools();

            string[] expected =
            {
                "wiki_funding_get_database_status",
                "wiki_funding_get_history",
                "wiki_funding_get_available_instruments",
                "wiki_funding_download_start",
                "wiki_funding_download_status",
                "wiki_funding_download_cancel",
                "wiki_funding_autoupdate_get_config",
                "wiki_funding_autoupdate_set_config"
            };

            bool allPresent = tools != null && tools.Count == expected.Length;
            if (allPresent)
            {
                for (int i = 0; i < expected.Length; i++)
                {
                    bool found = false;
                    for (int t = 0; t < tools.Count; t++)
                    {
                        if (tools[t].Name == expected[i])
                        {
                            found = true;
                            break;
                        }
                    }
                    if (found == false)
                    {
                        allPresent = false;
                        break;
                    }
                }
            }

            Check("W1 восемь инструментов wiki_funding_*", allPresent, tools == null ? "null" : "count=" + tools.Count);
        }

        private static void TestWikiDatabaseStatus(WikiFundingApi api, string root)
        {
            Console.WriteLine("-- wiki_funding_get_database_status");

            MoexFundingStore moex = new MoexFundingStore(root);
            MoexFundingFile moexFile = new MoexFundingFile();
            moexFile.SecurityName = "GAZPF";
            moexFile.Events.Add(new MoexFundingEvent { SwapRate = 0.01m, SettlePrice = 88m });
            moex.Save(moexFile);

            // старый файл без SettlePrice — дозаполнение FundingRate невозможно
            File.WriteAllText(moex.GetFilePath("CNYRUBF"),
                "{\"Connector\":\"MoexDataServer\",\"SecurityName\":\"CNYRUBF\",\"Currency\":\"RUB\",\"Events\":[" +
                "{\"EventTimeUtc\":\"2026-09-01T16:00:00+00:00\",\"SwapRate\":0.02}]}");

            BybitFundingStore bybit = new BybitFundingStore(root);
            BybitFundingFile bybitFile = new BybitFundingFile();
            bybitFile.SecurityName = "BTCUSDT.P";
            bybitFile.Events.Add(new BybitFundingEvent { FundingRate = 0.0001m });
            bybit.Save(bybitFile);

            McpJsonRpcResponse response = WikiCall(api, "wiki_funding_get_database_status", new { });
            Check("W2a нет ошибки", response.Error == null, response.Error == null ? "ok" : response.Error.Message);

            JsonElement rootEl = ResultJson(response);
            JsonElement exchanges = rootEl.GetProperty("exchanges");

            Check("W2b три биржи", exchanges.GetArrayLength() == 3, "count=" + exchanges.GetArrayLength());

            int moexCount = -1;
            int moexMissing = -1;
            for (int i = 0; i < exchanges.GetArrayLength(); i++)
            {
                JsonElement entry = exchanges[i];
                if (entry.GetProperty("exchange").GetString() == "MOEX")
                {
                    moexCount = entry.GetProperty("security_count").GetInt32();
                    moexMissing = entry.GetProperty("missing_rate_count").GetInt32();
                }
            }

            Check("W2c MOEX 2 бумаги", moexCount == 2, "count=" + moexCount);
            Check("W2d MOEX missing_rate=1", moexMissing == 1, "missing=" + moexMissing);
        }

        private static void TestWikiHistory(WikiFundingApi api, string root)
        {
            Console.WriteLine("-- wiki_funding_get_history");

            MoexFundingStore moex = new MoexFundingStore(root);
            moex.Save(new MoexFundingFile
            {
                SecurityName = "USDRUBF",
                Events = new System.Collections.Generic.List<MoexFundingEvent>
                {
                    new MoexFundingEvent { EventTimeUtc = new DateTimeOffset(2026, 11, 16, 16, 0, 0, TimeSpan.Zero), TradeDate = "2026-11-16", SwapRate = 0.0144m, SettlePrice = 87m },
                    new MoexFundingEvent { EventTimeUtc = new DateTimeOffset(2026, 11, 17, 16, 0, 0, TimeSpan.Zero), TradeDate = "2026-11-17", SwapRate = -0.02m, SettlePrice = 86.89m }
                }
            });

            McpJsonRpcResponse response = WikiCall(api, "wiki_funding_get_history",
                new { security_name = "USDRUBF", exchange = "MOEX", limit = 1 });

            Check("W3a нет ошибки", response.Error == null, response.Error == null ? "ok" : response.Error.Message);

            JsonElement rootEl = ResultJson(response);
            JsonElement events = rootEl.GetProperty("events");

            Check("W3b limit=1 отдаёт последнее событие", events.GetArrayLength() == 1, "count=" + events.GetArrayLength());

            JsonElement first = events[0];
            Check("W3c snake_case и funding_rate", first.GetProperty("funding_rate").GetDecimal() == -0.02m / 86.89m,
                "rate=" + first.GetProperty("funding_rate").GetDecimal());

            // неизвестная бумага — пустой результат, не ошибка
            McpJsonRpcResponse empty = WikiCall(api, "wiki_funding_get_history",
                new { security_name = "NO_SUCH", exchange = "MOEX" });
            JsonElement emptyRoot = ResultJson(empty);
            Check("W3d неизвестная бумага -> count 0",
                empty.Error == null && emptyRoot.GetProperty("count").GetInt32() == 0,
                "count=" + emptyRoot.GetProperty("count").GetInt32());

            // пустой обязательный параметр — ошибка
            McpJsonRpcResponse bad = WikiCall(api, "wiki_funding_get_history", new { exchange = "MOEX" });
            Check("W3e пустой security_name -> ошибка",
                bad.Error != null && bad.Error.Code == -32603,
                bad.Error == null ? "no-error" : "code=" + bad.Error.Code);
        }

        private static void TestWikiInstruments(WikiFundingApi api)
        {
            Console.WriteLine("-- wiki_funding_get_available_instruments");

            McpJsonRpcResponse response = WikiCall(api, "wiki_funding_get_available_instruments",
                new { exchange = "Bybit", filter = "btc" });

            Check("W4a нет ошибки", response.Error == null, response.Error == null ? "ok" : response.Error.Message);

            JsonElement rootEl = ResultJson(response);
            JsonElement instruments = rootEl.GetProperty("instruments");

            Check("W4b фильтр btc -> 1 инструмент BTCUSDT.P",
                instruments.GetArrayLength() == 1 && instruments[0].GetString() == "BTCUSDT.P",
                "count=" + instruments.GetArrayLength());
        }

        private static void TestWikiDownload(WikiFundingApi api, string root, FakeTransport transport)
        {
            Console.WriteLine("-- wiki_funding_download_start/status/cancel");

            transport.Register("USDRUBF", MoexFixture);
            FundingUpdateMaster.Configure(root, transport);

            McpJsonRpcResponse started = WikiCall(api, "wiki_funding_download_start",
                new
                {
                    exchange = "MOEX",
                    securities = new[] { "USDRUBF" },
                    mode = "range",
                    date_from = "2026-11-01T00:00:00Z",
                    date_to = "2026-11-18T00:00:00Z"
                });

            Check("W5a start accepted", started.Error == null, started.Error == null ? "ok" : started.Error.Message);

            // дождаться завершения через status
            bool finished = false;
            int inserted = -1;
            for (int i = 0; i < 100; i++)
            {
                McpJsonRpcResponse status = WikiCall(api, "wiki_funding_download_status", new { });
                JsonElement statusRoot = ResultJson(status);
                if (statusRoot.GetProperty("is_running").GetBoolean() == false)
                {
                    finished = true;
                    inserted = statusRoot.GetProperty("inserted").GetInt32();
                    break;
                }
                System.Threading.Thread.Sleep(50);
            }

            Check("W5b download завершился, inserted=2", finished && inserted == 2, "finished=" + finished + ", inserted=" + inserted);

            MoexFundingFile cached = new MoexFundingStore(root).Load("USDRUBF");
            Check("W5c файл в базе после закачки", cached != null && cached.Events.Count == 2,
                cached == null ? "null" : "count=" + cached.Events.Count);

            // повторный старт при активной закачке и cancel в простое
            McpJsonRpcResponse cancel = WikiCall(api, "wiki_funding_download_cancel", new { });
            JsonElement cancelRoot = ResultJson(cancel);
            Check("W5d cancel в простое -> was_running=false",
                cancel.Error == null && cancelRoot.GetProperty("was_running").GetBoolean() == false,
                "was_running=" + cancelRoot.GetProperty("was_running").GetBoolean());

            // Range без дат — ошибка
            McpJsonRpcResponse badRange = WikiCall(api, "wiki_funding_download_start",
                new { exchange = "MOEX", securities = new[] { "USDRUBF" }, mode = "Range" });
            Check("W5e Range без дат -> ошибка",
                badRange.Error != null && badRange.Error.Code == -32603,
                badRange.Error == null ? "no-error" : "code=" + badRange.Error.Code);

            McpJsonRpcResponse badMode = WikiCall(api, "wiki_funding_download_start",
                new { exchange = "MOEX", securities = new[] { "USDRUBF" }, mode = "UnknownMode" });
            Check("W5f неизвестный mode -> ошибка",
                badMode.Error != null && badMode.Error.Code == -32603,
                badMode.Error == null ? "no-error" : "code=" + badMode.Error.Code);

            McpJsonRpcResponse reversedRange = WikiCall(api, "wiki_funding_download_start",
                new
                {
                    exchange = "MOEX",
                    securities = new[] { "USDRUBF" },
                    mode = "Range",
                    date_from = "2026-11-18T00:00:00Z",
                    date_to = "2026-11-01T00:00:00Z"
                });
            Check("W5g date_from > date_to -> ошибка",
                reversedRange.Error != null && reversedRange.Error.Code == -32603,
                reversedRange.Error == null ? "no-error" : "code=" + reversedRange.Error.Code);

            McpJsonRpcResponse badModeType = WikiCall(api, "wiki_funding_download_start",
                new { exchange = "MOEX", securities = new[] { "USDRUBF" }, mode = 1 });
            Check("W5h mode не string -> ошибка",
                badModeType.Error != null && badModeType.Error.Code == -32603,
                badModeType.Error == null ? "no-error" : "code=" + badModeType.Error.Code);

            McpJsonRpcResponse badAllType = WikiCall(api, "wiki_funding_download_start",
                new { exchange = "MOEX", securities = new[] { "USDRUBF" }, all = "true" });
            Check("W5i all не boolean -> ошибка",
                badAllType.Error != null && badAllType.Error.Code == -32603,
                badAllType.Error == null ? "no-error" : "code=" + badAllType.Error.Code);

            McpJsonRpcResponse badSecurityType = WikiCall(api, "wiki_funding_download_start",
                new { exchange = "MOEX", securities = new object[] { "USDRUBF", 1 } });
            Check("W5j securities содержит не string -> ошибка",
                badSecurityType.Error != null && badSecurityType.Error.Code == -32603,
                badSecurityType.Error == null ? "no-error" : "code=" + badSecurityType.Error.Code);
        }

        private static void TestWikiMasterFunding()
        {
            Console.WriteLine("-- WikiMaster.GetFundingHistory (фасад для роботов)");

            string root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Wiki", "Funding");
            MoexFundingStore store = new MoexFundingStore(root);
            Directory.CreateDirectory(store.DirectoryPath);

            string securityName = "WIKI_MASTER_" + Guid.NewGuid().ToString("N");
            MoexFundingFile file = new MoexFundingFile();
            file.SecurityName = securityName;
            file.Events.Add(new MoexFundingEvent
            {
                EventTimeUtc = new DateTimeOffset(2026, 11, 16, 16, 0, 0, TimeSpan.Zero),
                TradeDate = "2026-11-16",
                SwapRate = 0.04494m,
                SettlePrice = 88.59m
            });
            file.Events.Add(new MoexFundingEvent
            {
                EventTimeUtc = new DateTimeOffset(2026, 11, 17, 16, 0, 0, TimeSpan.Zero),
                TradeDate = "2026-11-17",
                SwapRate = -0.02m,
                SettlePrice = 87m
            });
            try
            {
                store.Save(file);
                WikiFundingHistory history = WikiMaster.GetFundingHistory(securityName, "MOEX");

                Check("W6a история получена",
                    history != null && history.count == 2 && history.events.Count == 2,
                    history == null ? "null" : "count=" + history.count);

                Check("W6b события десериализованы (funding_rate)",
                    history != null && history.events.Count == 2 && history.events[0].funding_rate != null,
                    history == null || history.events.Count == 0 ? "no-events" : "rate=" + (history.events[0].funding_rate?.ToString() ?? "null"));

                WikiFundingHistory empty = WikiMaster.GetFundingHistory("NO_SUCH", "MOEX");
                Check("W6c неизвестная бумага -> пустой результат",
                    empty != null && empty.count == 0 && empty.events.Count == 0,
                    "count=" + (empty == null ? "null" : empty.count.ToString()));
            }
            finally
            {
                store.ClearCache();
                try { File.Delete(store.GetFilePath(securityName)); } catch { }
            }
        }

        private static McpJsonRpcResponse WikiCall(WikiFundingApi api, string method, object parameters)
        {
            JsonElement paramsElement;
            using (JsonDocument document = JsonDocument.Parse(JsonSerializer.Serialize(parameters)))
            {
                paramsElement = document.RootElement.Clone();
            }

            McpJsonRpcRequest request = new McpJsonRpcRequest
            {
                JsonRpc = "2.0",
                Method = method,
                Params = paramsElement,
                Id = 1
            };

            return api.Handle(request);
        }

        private static JsonElement ResultJson(McpJsonRpcResponse response)
        {
            string json = JsonSerializer.Serialize(response.Result);
            using (JsonDocument document = JsonDocument.Parse(json))
            {
                return document.RootElement.Clone();
            }
        }
    }
}
