// FundingLayer — offline-юниты автообновления и средней ставки WikiMaster.
// FundingAutoUpdateMaster: BuildRequests (union скачанных), конфиг + персистенция, RunOnce.
// WikiMaster.GetFundingAverageRate: фильтры null/Special, среднее по последним событиям, недостаток данных.
using System;
using System.Collections.Generic;
using System.IO;
using OsEngine.Market.FundingLayer;
using OsEngine.Market.FundingLayer.Binance;
using OsEngine.Market.FundingLayer.Bybit;
using OsEngine.Market.FundingLayer.Moex;
using OsEngine.Wiki;

namespace OsEngine.Tests.FundingUnits
{
    internal static partial class Program
    {
        private static void CaseFundingAutoUpdate()
        {
            Console.WriteLine("-- FundingAutoUpdateMaster (BuildRequests / конфиг / RunOnce, по биржам)");

            // Phase 1: BuildRequests по каждой бирже отдельно
            string rootBuild = NewDownloadRoot("auto-build");
            FundingAutoUpdateMaster.Configure(rootBuild);

            MoexFundingStore moex = new MoexFundingStore(rootBuild);
            MoexFundingFile moexFile = new MoexFundingFile();
            moexFile.SecurityName = "USDRUBF";
            moexFile.Events.Add(new MoexFundingEvent
            {
                EventTimeUtc = new DateTimeOffset(2026, 11, 1, 16, 0, 0, TimeSpan.Zero),
                TradeDate = "2026-11-01",
                SwapRate = 0.01m,
                SettlePrice = 88m
            });
            moex.Save(moexFile);

            BybitFundingStore bybit = new BybitFundingStore(rootBuild);
            BybitFundingFile bybitFile = new BybitFundingFile();
            bybitFile.SecurityName = "ADAUSDT.P";
            bybitFile.Events.Add(new BybitFundingEvent { FundingRate = 0.0001m });
            bybit.Save(bybitFile);

            BinanceFundingStore binance = new BinanceFundingStore(rootBuild);
            BinanceFundingFile binanceFile = new BinanceFundingFile();
            binanceFile.SecurityName = "ADAUSDT";
            binanceFile.Events.Add(new BinanceFundingEvent { FundingRate = 0.0001m });
            binance.Save(binanceFile);

            List<FundingUpdateRequest> moexRequests = FundingAutoUpdateMaster.BuildRequests(FundingExchange.Moex);
            List<FundingUpdateRequest> bybitRequests = FundingAutoUpdateMaster.BuildRequests(FundingExchange.Bybit);
            List<FundingUpdateRequest> binanceRequests = FundingAutoUpdateMaster.BuildRequests(FundingExchange.Binance);

            Check("U1 MOEX — только MOEX-запрос", moexRequests.Count == 1
                && moexRequests[0].Exchange == FundingExchange.Moex && moexRequests[0].SecurityName == "USDRUBF",
                "count=" + moexRequests.Count);
            Check("U2 Bybit — только Bybit-запрос", bybitRequests.Count == 1
                && bybitRequests[0].Exchange == FundingExchange.Bybit && bybitRequests[0].SecurityName == "ADAUSDT.P",
                "count=" + bybitRequests.Count);
            Check("U3 Binance — только Binance-запрос", binanceRequests.Count == 1
                && binanceRequests[0].Exchange == FundingExchange.Binance && binanceRequests[0].SecurityName == "ADAUSDT",
                "count=" + binanceRequests.Count);
            Check("U4 все Incremental", moexRequests.Count == 1 && bybitRequests.Count == 1 && binanceRequests.Count == 1
                && moexRequests[0].Mode == FundingUpdateMode.Incremental
                && bybitRequests[0].Mode == FundingUpdateMode.Incremental
                && binanceRequests[0].Mode == FundingUpdateMode.Incremental, "ok");

            // Phase 2: конфиг + персистенция + RunOnce (инкрементальная докачка seeded USDRUBF)
            string rootRun = NewDownloadRoot("auto-run");
            FakeTransport transport = new FakeTransport();
            transport.Register("USDRUBF", MoexFixture);

            FundingUpdateMaster.Configure(rootRun, transport);
            FundingAutoUpdateMaster.Configure(rootRun);

            MoexFundingStore runStore = new MoexFundingStore(rootRun);
            MoexFundingFile runFile = new MoexFundingFile();
            runFile.SecurityName = "USDRUBF";
            runFile.Events.Add(new MoexFundingEvent
            {
                EventTimeUtc = new DateTimeOffset(2026, 11, 1, 16, 0, 0, TimeSpan.Zero),
                TradeDate = "2026-11-01",
                SwapRate = 0.01m,
                SettlePrice = 88m
            });
            runStore.Save(runFile);

            try
            {
                FundingAutoUpdateMaster.SetConfig(FundingExchange.Moex, true, 30);
                Check("U5 enabled=true только у MOEX", FundingAutoUpdateMaster.IsEnabled(FundingExchange.Moex)
                    && FundingAutoUpdateMaster.IsEnabled(FundingExchange.Bybit) == false
                    && FundingAutoUpdateMaster.IsEnabled(FundingExchange.Binance) == false,
                    "moex=" + FundingAutoUpdateMaster.IsEnabled(FundingExchange.Moex));
                Check("U6 interval=30", FundingAutoUpdateMaster.GetIntervalMinutes(FundingExchange.Moex) == 30,
                    "interval=" + FundingAutoUpdateMaster.GetIntervalMinutes(FundingExchange.Moex));
                Check("U7 конфиг-файл создан", File.Exists(Path.Combine(rootRun, "autoupdate.json")), "exists");

                FundingAutoUpdateMaster.RunOnce(FundingExchange.Moex);
                Check("U8 lastRunUtc выставлен", FundingAutoUpdateMaster.GetLastRunUtc(FundingExchange.Moex) != null,
                    "lastRun=" + (FundingAutoUpdateMaster.GetLastRunUtc(FundingExchange.Moex)?.ToString() ?? "null"));
                Check("U9 lastResult.Success", FundingAutoUpdateMaster.GetLastResult(FundingExchange.Moex) != null
                    && FundingAutoUpdateMaster.GetLastResult(FundingExchange.Moex).Success,
                    "success=" + (FundingAutoUpdateMaster.GetLastResult(FundingExchange.Moex)?.Success.ToString() ?? "null"));
            }
            finally
            {
                FundingAutoUpdateMaster.SetConfig(FundingExchange.Moex, false, 30);
            }
        }

        private static void TestWikiMasterAverageRate()
        {
            Console.WriteLine("-- WikiMaster.GetFundingAverageRate");

            string root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Wiki", "Funding");
            MoexFundingStore store = new MoexFundingStore(root);
            Directory.CreateDirectory(store.DirectoryPath);

            string securityName = "AVGF_" + Guid.NewGuid().ToString("N");
            MoexFundingFile file = new MoexFundingFile();
            file.SecurityName = securityName;
            file.Events.Add(new MoexFundingEvent { EventTimeUtc = new DateTimeOffset(2026, 11, 16, 16, 0, 0, TimeSpan.Zero), TradeDate = "2026-11-16", SwapRate = 0.10m, SettlePrice = 100m });
            file.Events.Add(new MoexFundingEvent { EventTimeUtc = new DateTimeOffset(2026, 11, 17, 16, 0, 0, TimeSpan.Zero), TradeDate = "2026-11-17", SwapRate = 0.20m, SettlePrice = 100m });
            file.Events.Add(new MoexFundingEvent { EventTimeUtc = new DateTimeOffset(2026, 11, 18, 16, 0, 0, TimeSpan.Zero), TradeDate = "2026-11-18", SwapRate = 0.30m, SettlePrice = 100m });
            try
            {
                store.Save(file);
                WikiFundingAverage avg = WikiMaster.GetFundingAverageRate(securityName, "MOEX", 2, 2);

                Check("A1 средняя есть", avg != null && avg.has_value, avg == null ? "null" : "has_value=" + avg.has_value);
                Check("A2 средняя = 0.0025", avg != null && avg.has_value && avg.average_rate == 0.0025m, avg == null ? "null" : "rate=" + avg.average_rate);
                Check("A2b средняя в процентах = 0.25", avg != null && avg.has_value && avg.average_rate_percent == 0.25m, avg == null ? "null" : "percent=" + avg.average_rate_percent);
                Check("A3 count = 2", avg != null && avg.count == 2, avg == null ? "null" : "count=" + avg.count);
                Check("A4 последнее событие 2026-11-18", avg != null && avg.last_event_time_utc != null && avg.last_event_time_utc.Contains("2026-11-18"), avg == null ? "null" : avg.last_event_time_utc);

                WikiFundingAverage few = WikiMaster.GetFundingAverageRate(securityName, "MOEX", 5, 5);
                Check("A5 мало событий -> false", few != null && few.has_value == false, few == null ? "null" : "has_value=" + few.has_value);

                WikiFundingAverage none = WikiMaster.GetFundingAverageRate("NO_AVG_SECURITY", "MOEX", 2, 2);
                Check("A6 нет бумаги -> false", none != null && none.has_value == false, none == null ? "null" : "has_value=" + none.has_value);
            }
            finally
            {
                store.ClearCache();
                try { File.Delete(store.GetFilePath(securityName)); } catch { }
            }

            TestWikiMasterAverageRateNullTail(root);
            TestWikiMasterAverageRateSpecialTail(root);
        }

        private static void TestWikiMasterAverageRateNullTail(string root)
        {
            MoexFundingStore store = new MoexFundingStore(root);
            string securityName = "AVGN_" + Guid.NewGuid().ToString("N");
            MoexFundingFile file = new MoexFundingFile();
            file.SecurityName = securityName;
            file.Events.Add(new MoexFundingEvent { EventTimeUtc = new DateTimeOffset(2026, 11, 16, 16, 0, 0, TimeSpan.Zero), SwapRate = 0.10m, SettlePrice = 100m });
            file.Events.Add(new MoexFundingEvent { EventTimeUtc = new DateTimeOffset(2026, 11, 17, 16, 0, 0, TimeSpan.Zero), SwapRate = 0.20m, SettlePrice = 100m });
            file.Events.Add(new MoexFundingEvent { EventTimeUtc = new DateTimeOffset(2026, 11, 18, 16, 0, 0, TimeSpan.Zero), SwapRate = 0.30m, SettlePrice = null });
            file.Events.Add(new MoexFundingEvent { EventTimeUtc = new DateTimeOffset(2026, 11, 19, 16, 0, 0, TimeSpan.Zero), SwapRate = 0.40m, SettlePrice = null });

            try
            {
                store.Save(file);
                WikiFundingAverage average = WikiMaster.GetFundingAverageRate(securityName, "MOEX", 2, 2);
                Check("A7 хвост null расширяет окно до валидных ставок",
                    average != null && average.has_value && average.count == 2
                    && average.average_rate == 0.0015m
                    && average.last_event_time_utc.Contains("2026-11-17"),
                    average == null ? "null" : "has_value=" + average.has_value + ", rate=" + average.average_rate);
            }
            finally
            {
                store.ClearCache();
                try { File.Delete(store.GetFilePath(securityName)); } catch { }
            }
        }

        private static void TestWikiMasterAverageRateSpecialTail(string root)
        {
            BinanceFundingStore store = new BinanceFundingStore(root);
            Directory.CreateDirectory(store.DirectoryPath);
            string securityName = "AVGS_" + Guid.NewGuid().ToString("N");
            BinanceFundingFile file = new BinanceFundingFile();
            file.SecurityName = securityName;
            file.Events.Add(new BinanceFundingEvent { EventTimeUtc = new DateTimeOffset(2026, 11, 16, 8, 0, 0, TimeSpan.Zero), FundingRate = 0.001m, MarkPrice = 100m, RateType = "Regular" });
            file.Events.Add(new BinanceFundingEvent { EventTimeUtc = new DateTimeOffset(2026, 11, 17, 8, 0, 0, TimeSpan.Zero), FundingRate = 0.003m, MarkPrice = 100m, RateType = "Regular" });
            file.Events.Add(new BinanceFundingEvent { EventTimeUtc = new DateTimeOffset(2026, 11, 18, 8, 0, 0, TimeSpan.Zero), FundingRate = 0.010m, MarkPrice = 100m, RateType = "Special" });
            file.Events.Add(new BinanceFundingEvent { EventTimeUtc = new DateTimeOffset(2026, 11, 19, 8, 0, 0, TimeSpan.Zero), FundingRate = 0.020m, MarkPrice = 100m, RateType = "Special" });

            try
            {
                store.Save(file);
                WikiFundingAverage average = WikiMaster.GetFundingAverageRate(securityName, "Binance", 2, 2);
                Check("A8 хвост Special расширяет окно до валидных ставок",
                    average != null && average.has_value && average.count == 2
                    && average.average_rate == 0.002m
                    && average.last_event_time_utc.Contains("2026-11-17"),
                    average == null ? "null" : "has_value=" + average.has_value + ", rate=" + average.average_rate);
            }
            finally
            {
                store.ClearCache();
                try { File.Delete(store.GetFilePath(securityName)); } catch { }
            }
        }
    }
}
