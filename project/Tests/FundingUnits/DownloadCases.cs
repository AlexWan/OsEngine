// FundingLayer шаг 2 — offline download-юниты через FakeTransport (без сети, без пользовательской базы).
// Источники: MOEX (SWAPRATE + TRADEDATE, MSK→UTC), Bybit (fundingRate + timestamp, без mark),
// Binance (fundingRate + markPrice + rateType). Сервис: Full/Range/Incremental, водяной знак + overlap,
// идемпотентный повтор. Всё в изолированных под-каталогах temp.
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using OsEngine.Market.FundingLayer;
using OsEngine.Market.FundingLayer.Binance;
using OsEngine.Market.FundingLayer.Bybit;
using OsEngine.Market.FundingLayer.Moex;
using OsEngine.Market.FundingLayer.Sources;

namespace OsEngine.Tests.FundingUnits
{
    internal static partial class Program
    {
        private const string MoexFixture =
            "{\"history\":{\"columns\":[\"BOARDID\",\"TRADEDATE\",\"SECID\",\"SWAPRATE\",\"SWAPRATE_CURR\",\"SETTLEPRICE\"]," +
            "\"data\":[[\"RFUD\",\"2026-11-16\",\"USDRUBF\",0.0144,null,87.00],[\"RFUD\",\"2026-11-17\",\"USDRUBF\",-0.02,null,86.89]]}," +
            "\"history.cursor\":{\"INDEX\":0,\"TOTAL\":2,\"PAGESIZE\":500}}";

        private const string EmptyHistoryFixture =
            "{\"history\":{\"columns\":[\"BOARDID\",\"TRADEDATE\",\"SECID\",\"SWAPRATE\",\"SETTLEPRICE\"],\"data\":[]}}";

        private const string BybitFixture =
            "{\"retCode\":0,\"result\":{\"category\":\"linear\",\"list\":[" +
            "{\"symbol\":\"ADAUSDT\",\"fundingRate\":\"0.0001\",\"fundingRateTimestamp\":\"1781679600000\"}," +
            "{\"symbol\":\"ADAUSDT\",\"fundingRate\":\"-0.00005\",\"fundingRateTimestamp\":\"1781650800000\"}]}}";

        private const string BinanceFixture =
            "[{\"symbol\":\"ADAUSDT\",\"fundingTime\":1781679600000,\"fundingRate\":\"0.0001\",\"markPrice\":\"0.42\"}," +
            "{\"symbol\":\"ADAUSDT\",\"fundingTime\":1781650800000,\"fundingRate\":\"-0.00005\",\"markPrice\":\"\",\"rateType\":\"Special\"}]";

        private static string NewDownloadRoot(string name)
        {
            string root = System.IO.Path.Combine(_tempRoot, "download-" + name);
            System.IO.Directory.CreateDirectory(root);
            return root;
        }

        private static void CaseMoexSource()
        {
            Console.WriteLine("-- MOEX источник (SWAPRATE + TRADEDATE, MSK→UTC)");

            FakeTransport transport = new FakeTransport();
            transport.Register("USDRUBF", MoexFixture);

            MoexFundingSource source = new MoexFundingSource(transport);
            List<MoexFundingEvent> events = source.GetSettled("USDRUBF", new DateTime(2026, 11, 1), new DateTime(2026, 11, 18), CancellationToken.None);

            Check("M1 два события", events.Count == 2, "count=" + events.Count);
            Check("M2 swapRate 0.0144", events.Count == 2 && events[0].SwapRate == 0.0144m,
                "swapRate=" + (events.Count > 0 ? events[0].SwapRate.ToString() : "?"));
            Check("M3 swapRate -0.02", events.Count == 2 && events[1].SwapRate == -0.02m,
                "swapRate=" + (events.Count > 1 ? events[1].SwapRate.ToString() : "?"));
            Check("M4 tradeDate", events.Count == 2 && events[0].TradeDate == "2026-11-16",
                "tradeDate=" + (events.Count > 0 ? events[0].TradeDate : "?"));
            // 19:00 MSK = 16:00 UTC
            Check("M5 MSK→UTC (16:00 UTC)", events.Count == 2 && events[0].EventTimeUtc == new DateTimeOffset(2026, 11, 16, 16, 0, 0, TimeSpan.Zero),
                "time=" + (events.Count > 0 ? events[0].EventTimeUtc.ToString() : "?"));
            Check("M6 SettlePrice из ISS", events.Count == 2 && events[0].SettlePrice == 87.00m && events[1].SettlePrice == 86.89m,
                "settle=" + (events.Count > 0 && events[0].SettlePrice != null ? events[0].SettlePrice.ToString() : "null"));
            Check("M7 FundingRate = SwapRate / SettlePrice",
                events.Count == 2 && events[0].FundingRate != null && events[0].FundingRate.Value == 0.0144m / 87.00m,
                "rate=" + (events.Count > 0 && events[0].FundingRate != null ? events[0].FundingRate.Value.ToString() : "null"));

            MoexFundingEvent oldEvent = new MoexFundingEvent { SwapRate = 0.01m };
            Check("M8 старое событие без SettlePrice → FundingRate null", oldEvent.FundingRate == null, "null");

            string backfillRoot = NewDownloadRoot("moex-backfill");
            MoexFundingStore backfillStore = new MoexFundingStore(backfillRoot);
            System.IO.Directory.CreateDirectory(backfillStore.DirectoryPath);
            System.IO.File.WriteAllText(backfillStore.GetFilePath("GAZPF"),
                "{\"SecurityName\":\"GAZPF\",\"Events\":[{\"EventTimeUtc\":\"2026-09-01T16:00:00+00:00\",\"TradeDate\":\"2026-09-01\",\"SwapRate\":0.04494,\"SettlePrice\":88.59}]}");
            MoexFundingFile backfilled = backfillStore.Load("GAZPF");
            Check("M9 дозаполнение FundingRate при чтении старого JSON",
                backfilled != null && backfilled.Events[0].FundingRate == 0.04494m / 88.59m,
                "rate=" + (backfilled != null && backfilled.Events[0].FundingRate != null ? backfilled.Events[0].FundingRate.ToString() : "null"));

            FakeTransport currentTransport = new FakeTransport();
            currentTransport.Register("swaprates", "{\"marketdata\":{\"columns\":[\"SECID\",\"BOARDID\",\"TRADEDATE\",\"TRADETIME\",\"LAST\"],\"data\":[[\"CNYRUBF\",\"FUSR\",\"2026-12-21\",\"15:54:00\",0.0031]]}}");
            currentTransport.Register("forts/boards/RFUD", "{\"marketdata\":{\"columns\":[\"SECID\",\"LAST\",\"SETTLEPRICE\"],\"data\":[[\"CNYRUBF\",12.40,12.39]]}}");
            FundingCurrentData current = new MoexFundingSource(currentTransport).GetCurrent("CNYRUBF", CancellationToken.None);
            Check("M10 MOEX current percent", current != null && current.CurrentFundingRatePercent == 0.025m,
                "percent=" + (current == null ? "null" : current.CurrentFundingRatePercent.ToString()));
            Check("M11 MOEX next funding UTC", current != null && current.NextFundingTimeUtc == new DateTimeOffset(2026, 12, 21, 16, 0, 0, TimeSpan.Zero),
                "next=" + (current == null ? "null" : current.NextFundingTimeUtc.ToString()));

            CaseMoexPagination();
        }

        private static void CaseMoexPagination()
        {
            Console.WriteLine("-- MOEX пагинация истории (100 строк на страницу)");

            const int totalRows = 168;
            FakeTransport transport = new FakeTransport();
            transport.RegisterDynamic("SBERF", delegate (string url)
            {
                int start = 0;
                int startIndex = url.IndexOf("start=", StringComparison.Ordinal);

                if (startIndex >= 0)
                {
                    int.TryParse(url.Substring(startIndex + 6), out start);
                }

                int rows = Math.Min(100, Math.Max(0, totalRows - start));
                StringBuilder data = new StringBuilder();

                for (int i = 0; i < rows; i++)
                {
                    if (i > 0)
                    {
                        data.Append(",");
                    }

                    string tradeDate = new DateTime(2024, 1, 1).AddDays(start + i).ToString("yyyy-MM-dd");
                    data.Append("[\"RFUD\",\"" + tradeDate + "\",\"SBERF\",0.01,null,100.0]");
                }

                return "{\"history\":{\"columns\":[\"BOARDID\",\"TRADEDATE\",\"SECID\",\"SWAPRATE\",\"SWAPRATE_CURR\",\"SETTLEPRICE\"],\"data\":[" + data + "]}," +
                    "\"history.cursor\":{\"metadata\":{\"INDEX\":{\"type\":\"int64\"},\"TOTAL\":{\"type\":\"int64\"},\"PAGESIZE\":{\"type\":\"int64\"}}," +
                    "\"columns\":[\"INDEX\",\"TOTAL\",\"PAGESIZE\"],\"data\":[[" + start + "," + totalRows + ",100]]}}";
            });

            List<MoexFundingEvent> events = new MoexFundingSource(transport).GetSettled("SBERF",
                new DateTime(2019, 1, 1), new DateTime(2026, 1, 1), CancellationToken.None);

            string lastExpected = new DateTime(2024, 1, 1).AddDays(totalRows - 1).ToString("yyyy-MM-dd");

            Check("M12 MOEX пагинация: 168 событий за 2 запроса, без дублей",
                events.Count == totalRows
                && transport.RequestedUrls.Count == 2
                && events[0].TradeDate == "2024-01-01"
                && events[totalRows - 1].TradeDate == lastExpected,
                "count=" + events.Count + " requests=" + transport.RequestedUrls.Count);
        }

        private static void CaseBybitSource()
        {
            Console.WriteLine("-- Bybit источник (fundingRate + timestamp, без mark)");

            FakeTransport transport = new FakeTransport();
            transport.Register("ADAUSDT", BybitFixture);

            BybitFundingSource source = new BybitFundingSource(transport);
            List<BybitFundingEvent> events = source.GetSettled("ADAUSDT", new DateTime(2026, 11, 1), new DateTime(2026, 11, 18), CancellationToken.None);

            Check("B1 два события", events.Count == 2, "count=" + events.Count);
            Check("B2 fundingRate 0.0001", events.Count == 2 && events[0].FundingRate == 0.0001m,
                "rate=" + (events.Count > 0 ? events[0].FundingRate.ToString() : "?"));
            Check("B3 fundingRate -0.00005", events.Count == 2 && events[1].FundingRate == -0.00005m,
                "rate=" + (events.Count > 1 ? events[1].FundingRate.ToString() : "?"));
            Check("B4 markPrice null", events.Count == 2 && events[0].MarkPrice == null && events[1].MarkPrice == null,
                "markPrice=" + (events.Count > 0 ? (events[0].MarkPrice?.ToString() ?? "null") : "?"));
            Check("B5 timestamp → UTC (не default)", events.Count == 2 && events[0].EventTimeUtc != default(DateTimeOffset),
                "time=" + (events.Count > 0 ? events[0].EventTimeUtc.ToString() : "?"));

            FakeTransport currentTransport = new FakeTransport();
            currentTransport.Register("tickers", "{\"retCode\":0,\"result\":{\"list\":[{\"symbol\":\"ADAUSDT\",\"fundingRate\":\"0.0001\",\"nextFundingTime\":\"1781679600000\",\"fundingIntervalHour\":\"8\"}]}}");
            FundingCurrentData current = new BybitFundingSource(currentTransport).GetCurrent("ADAUSDT", CancellationToken.None);
            Check("B6 Bybit current converted to percent", current != null && current.CurrentFundingRatePercent == 0.01m,
                "percent=" + (current == null ? "null" : current.CurrentFundingRatePercent.ToString()));
            Check("B7 Bybit next funding", current != null && current.NextFundingTimeUtc == DateTimeOffset.FromUnixTimeMilliseconds(1781679600000),
                "next=" + (current == null ? "null" : current.NextFundingTimeUtc.ToString()));
            Check("B8 Bybit interval minutes", current != null && current.FundingIntervalMinutes == 480,
                "interval=" + (current == null ? "null" : current.FundingIntervalMinutes.ToString()));
        }

        private static void CaseBinanceSource()
        {
            Console.WriteLine("-- Binance источник (fundingRate + markPrice + rateType)");

            FakeTransport transport = new FakeTransport();
            transport.Register("ADAUSDT", BinanceFixture);

            BinanceFundingSource source = new BinanceFundingSource(transport);
            List<BinanceFundingEvent> events = source.GetSettled("ADAUSDT", new DateTime(2026, 11, 1), new DateTime(2026, 11, 18), CancellationToken.None);

            Check("N1 два события", events.Count == 2, "count=" + events.Count);
            Check("N2 markPrice 0.42", events.Count == 2 && events[0].MarkPrice == 0.42m,
                "markPrice=" + (events.Count > 0 ? (events[0].MarkPrice?.ToString() ?? "null") : "?"));
            Check("N3 пустой markPrice → null", events.Count == 2 && events[1].MarkPrice == null,
                "markPrice=" + (events.Count > 1 ? (events[1].MarkPrice?.ToString() ?? "null") : "?"));
            Check("N4 rateType по умолчанию Regular", events.Count == 2 && events[0].RateType == "Regular",
                "rateType=" + (events.Count > 0 ? events[0].RateType : "?"));
            Check("N5 rateType Special сохраняется", events.Count == 2 && events[1].RateType == "Special",
                "rateType=" + (events.Count > 1 ? events[1].RateType : "?"));

            FakeTransport currentTransport = new FakeTransport();
            currentTransport.Register("premiumIndex", "{\"symbol\":\"ADAUSDT\",\"lastFundingRate\":\"0.0001\",\"nextFundingTime\":1781679600000,\"time\":1781679539000}");
            FundingCurrentData current = new BinanceFundingSource(currentTransport).GetCurrent("ADAUSDT", CancellationToken.None);
            Check("N6 Binance current converted to percent", current != null && current.CurrentFundingRatePercent == 0.01m,
                "percent=" + (current == null ? "null" : current.CurrentFundingRatePercent.ToString()));
            Check("N7 Binance next funding", current != null && current.NextFundingTimeUtc == DateTimeOffset.FromUnixTimeMilliseconds(1781679600000),
                "next=" + (current == null ? "null" : current.NextFundingTimeUtc.ToString()));
        }

        private static void CaseUpdateFullAndIdempotent()
        {
            Console.WriteLine("-- сервис: Full (перезапись) + идемпотентный повтор");

            string root = NewDownloadRoot("full");
            FakeTransport transport = new FakeTransport();
            transport.Register("history", MoexFixture);

            MoexFundingStore store = new MoexFundingStore(root);
            MoexFundingFile seed = new MoexFundingFile();
            seed.SecurityName = "USDRUBF";
            seed.Events.Add(new MoexFundingEvent
            {
                EventTimeUtc = new DateTimeOffset(2020, 1, 10, 16, 0, 0, TimeSpan.Zero),
                TradeDate = "2020-01-10",
                SwapRate = 0.05m
            });
            store.Save(seed);

            FundingUpdateService service = new FundingUpdateService(root, transport);

            FundingUpdateResult first = service.UpdateSecurity(FundingExchange.Moex, "USDRUBF",
                "Фьючерсы бессрочные#RFUD", FundingUpdateMode.Full, null, null, CancellationToken.None);
            Check("F1 full перезаписывает файл (inserted=2, updated=0)", first.Success && first.Inserted == 2 && first.Updated == 0,
                "inserted=" + first.Inserted + " updated=" + first.Updated);

            store.ClearCache();
            MoexFundingFile file = store.Load("USDRUBF");
            Check("F2 старое событие вне диапазона удалено", file != null && file.Events.Count == 2,
                "count=" + (file != null ? file.Events.Count.ToString() : "null"));
            Check("F3 FundingRate сохранён в JSON", file != null && file.Events[0].FundingRate == 0.0144m / 87.00m,
                "rate=" + (file != null && file.Events[0].FundingRate != null ? file.Events[0].FundingRate.ToString() : "null"));

            string rawJson = System.IO.File.ReadAllText(store.GetFilePath("USDRUBF"));
            Check("F4 LotVolume отсутствует в JSON", rawJson.Contains("LotVolume") == false, "no LotVolume");

            FundingUpdateResult second = service.UpdateSecurity(FundingExchange.Moex, "USDRUBF",
                "Фьючерсы бессрочные#RFUD", FundingUpdateMode.Full, null, null, CancellationToken.None);
            Check("F5 повторный Full идемпотентен (inserted=2)", second.Success && second.Inserted == 2,
                "inserted=" + second.Inserted + " updated=" + second.Updated);
        }

        private static void CaseUpdateRange()
        {
            Console.WriteLine("-- сервис: Range (перезапись выбранным диапазоном, защита при 0 событий)");

            string root = NewDownloadRoot("range");
            FakeTransport transport = new FakeTransport();
            transport.Register("history", MoexFixture);

            MoexFundingStore store = new MoexFundingStore(root);
            MoexFundingFile seed = new MoexFundingFile();
            seed.SecurityName = "USDRUBF";
            seed.Events.Add(new MoexFundingEvent
            {
                EventTimeUtc = new DateTimeOffset(2026, 1, 10, 16, 0, 0, TimeSpan.Zero),
                TradeDate = "2026-01-10",
                SwapRate = 0.05m
            });
            store.Save(seed);

            FundingUpdateService service = new FundingUpdateService(root, transport);

            FundingUpdateResult result = service.UpdateSecurity(FundingExchange.Moex, "USDRUBF",
                "Фьючерсы бессрочные#RFUD", FundingUpdateMode.Range,
                new DateTime(2026, 11, 1), new DateTime(2026, 11, 30), CancellationToken.None);

            Check("G1 from/till попали в запрос",
                transport.RequestedUrls.Exists(u => u.Contains("history") && u.Contains("from=2026-11-01") && u.Contains("till=2026-11-30")),
                "url=" + (transport.RequestedUrls.Count > 0 ? transport.RequestedUrls[transport.RequestedUrls.Count - 1] : "?"));
            store.ClearCache();
            Check("G2 Range перезаписал файл (count=2, старое удалено)",
                result.Success && store.Load("USDRUBF").Events.Count == 2,
                "count=" + store.Load("USDRUBF").Events.Count);

            FakeTransport emptyTransport = new FakeTransport();
            emptyTransport.Register("history", EmptyHistoryFixture);
            FundingUpdateService emptyService = new FundingUpdateService(root, emptyTransport);
            emptyService.UpdateSecurity(FundingExchange.Moex, "USDRUBF",
                "Фьючерсы бессрочные#RFUD", FundingUpdateMode.Range,
                new DateTime(2026, 12, 5), new DateTime(2026, 12, 6), CancellationToken.None);
            store.ClearCache();
            Check("G3 пустой ответ при Range не стирает существующий файл",
                store.Load("USDRUBF").Events.Count == 2, "count=" + store.Load("USDRUBF").Events.Count);
        }

        private static void CaseUpdateIncrementalWatermark()
        {
            Console.WriteLine("-- сервис: Incremental от водяного знака − 7 дней (объединение)");

            string root = NewDownloadRoot("incr");

            // предзаполняем store событием на 10.11
            MoexFundingStore store = new MoexFundingStore(root);
            MoexFundingFile seed = new MoexFundingFile();
            seed.SecurityName = "USDRUBF";
            seed.SecurityClass = "Фьючерсы бессрочные#RFUD";
            seed.Events.Add(new MoexFundingEvent
            {
                EventTimeUtc = new DateTimeOffset(2026, 11, 10, 16, 0, 0, TimeSpan.Zero),
                TradeDate = "2026-11-10",
                SwapRate = 0.01m
            });
            store.Save(seed);

            FakeTransport transport = new FakeTransport();
            transport.Register("history", MoexFixture);

            FundingUpdateService service = new FundingUpdateService(root, transport);

            FundingUpdateResult result = service.UpdateSecurity(FundingExchange.Moex, "USDRUBF",
                "Фьючерсы бессрочные#RFUD", FundingUpdateMode.Incremental, null, null, CancellationToken.None);

            Check("W1 from = водяной знак (10.11) − 7 дней = 03.11",
                transport.RequestedUrls.Exists(u => u.Contains("history") && u.Contains("from=2026-11-03")),
                "url=" + (transport.RequestedUrls.Count > 0 ? transport.RequestedUrls[transport.RequestedUrls.Count - 1] : "?"));
            store.ClearCache();
            Check("W2 Incremental объединяет (inserted=2, всего 3 события)",
                result.Success && result.Inserted == 2 && store.Load("USDRUBF").Events.Count == 3,
                "inserted=" + result.Inserted + " count=" + store.Load("USDRUBF").Events.Count);
        }

        private static void CaseInstrumentSourcesAndTimeZones()
        {
            Console.WriteLine("-- список инструментов (MOEX/Bybit/Binance) и таймзоны");

            FakeTransport transport = new FakeTransport();
            transport.Register("boards/RFUD",
                "{\"securities\":{\"columns\":[\"SECID\"],\"data\":[[\"USDRUBF\"],[\"SBERF\"],[\"SiH7\"],[\"CRU6\"]]}}");
            transport.Register("bybit.com",
                "{\"retCode\":0,\"result\":{\"list\":[" +
                "{\"symbol\":\"BTCUSDT\",\"contractType\":\"LinearPerpetual\",\"quoteCoin\":\"USDT\",\"status\":\"Trading\"}," +
                "{\"symbol\":\"ETHUSDT\",\"contractType\":\"LinearPerpetual\",\"quoteCoin\":\"USDT\",\"status\":\"Closed\"}," +
                "{\"symbol\":\"BTCUSD\",\"contractType\":\"InversePerpetual\",\"quoteCoin\":\"USD\",\"status\":\"Trading\"}" +
                "],\"nextPageCursor\":\"\"}}");
            transport.Register("binance.com",
                "{\"symbols\":[" +
                "{\"symbol\":\"BTCUSDT\",\"contractType\":\"PERPETUAL\",\"quoteAsset\":\"USDT\",\"status\":\"TRADING\"}," +
                "{\"symbol\":\"ETHUSDT\",\"contractType\":\"PERPETUAL\",\"quoteAsset\":\"USDT\",\"status\":\"BREAK\"}," +
                "{\"symbol\":\"BTCUSDC\",\"contractType\":\"PERPETUAL\",\"quoteAsset\":\"USDC\",\"status\":\"TRADING\"}" +
                "]}");

            FundingInstrumentSource source = new FundingInstrumentSource(transport);

            List<FundingInstrumentInfo> moex = source.GetPerpetuals(FundingExchange.Moex, CancellationToken.None);
            Check("I1 MOEX только бессрочные", moex.Count == 2 && moex[0].Name == "USDRUBF" && moex[1].Name == "SBERF",
                "count=" + moex.Count);

            // Регрессия: ISS доска RFUD игнорирует start и возвращает >500 строк — не должно быть повторных страниц и дублей
            System.Text.StringBuilder bigBoard = new System.Text.StringBuilder();
            bigBoard.Append("{\"securities\":{\"columns\":[\"SECID\"],\"data\":[");
            for (int i = 0; i < 600; i++)
            {
                if (i > 0) bigBoard.Append(",");
                bigBoard.Append(i % 2 == 0 ? "[\"USDRUBF\"]" : "[\"SiH7\"]");
            }
            bigBoard.Append("]}}");

            FakeTransport bigTransport = new FakeTransport();
            bigTransport.Register("boards/RFUD", bigBoard.ToString());
            List<FundingInstrumentInfo> bigMoex = new FundingInstrumentSource(bigTransport).GetPerpetuals(FundingExchange.Moex, CancellationToken.None);
            Check("I1b MOEX >500 строк: один запрос, без дублей",
                bigTransport.RequestedUrls.Count == 1 && bigMoex.Count == 1 && bigMoex[0].Name == "USDRUBF",
                "requests=" + bigTransport.RequestedUrls.Count + " count=" + bigMoex.Count);

            List<FundingInstrumentInfo> bybit = source.GetPerpetuals(FundingExchange.Bybit, CancellationToken.None);
            Check("I2 Bybit LinearPerpetual USDT Trading → .P", bybit.Count == 1 && bybit[0].Name == "BTCUSDT.P",
                "count=" + bybit.Count);

            List<FundingInstrumentInfo> binance = source.GetPerpetuals(FundingExchange.Binance, CancellationToken.None);
            Check("I3 Binance PERPETUAL USDT TRADING", binance.Count == 1 && binance[0].Name == "BTCUSDT",
                "count=" + binance.Count);

            string mskLabel = FundingTimeZoneHelper.GetDisplayName(FundingTimeZoneHelper.MskTimeZoneId);
            Check("TZ1 отображение МСК (UTC+3) / MSK (UTC+3)", mskLabel.Contains("UTC+3"), "label=" + mskLabel);
            Check("TZ2 обратное сопоставление в Russian Standard Time",
                FundingTimeZoneHelper.GetTimeZoneId(mskLabel) == "Russian Standard Time",
                FundingTimeZoneHelper.GetTimeZoneId(mskLabel));
            Check("TZ3 UTC round-trip",
                FundingTimeZoneHelper.GetTimeZoneId(FundingTimeZoneHelper.GetDisplayName("UTC")) == "UTC", "UTC");
        }

        /// <summary>Фейковый HTTP: регистрирует ответы по подстроке URL и пишет все запрошенные URL.</summary>
        private sealed class FakeTransport : IFundingHttpTransport
        {
            private readonly Dictionary<string, string> _responses = new Dictionary<string, string>();

            private readonly Dictionary<string, Func<string, string>> _dynamicResponses = new Dictionary<string, Func<string, string>>();

            public readonly List<string> RequestedUrls = new List<string>();

            public void Register(string urlSubstring, string json)
            {
                _responses[urlSubstring] = json;
            }

            public void RegisterDynamic(string urlSubstring, Func<string, string> factory)
            {
                _dynamicResponses[urlSubstring] = factory;
            }

            public string Get(string url, CancellationToken token)
            {
                RequestedUrls.Add(url);

                foreach (KeyValuePair<string, Func<string, string>> dynamicPair in _dynamicResponses)
                {
                    if (url.Contains(dynamicPair.Key))
                    {
                        return dynamicPair.Value(url);
                    }
                }

                foreach (KeyValuePair<string, string> pair in _responses)
                {
                    if (url.Contains(pair.Key))
                    {
                        return pair.Value;
                    }
                }

                throw new Exception("No fake response for url: " + url);
            }
        }
    }
}
