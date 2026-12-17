// FundingLayer шаг 3 — offline-юниты общего кэша сторов и единого менеджера закачки.
// Кэш общий на биржу в пределах одного корня базы (как WikiDividendsApi), разные корни изолированы.
// Менеджер закачки — единая точка Start/Cancel/Progress для UI и MCP. Без сети и пользовательской базы.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using OsEngine.Logging;
using OsEngine.Market.FundingLayer;
using OsEngine.Market.FundingLayer.Binance;
using OsEngine.Market.FundingLayer.Bybit;
using OsEngine.Market.FundingLayer.Moex;
using OsEngine.Market.FundingLayer.Sources;

namespace OsEngine.Tests.FundingUnits
{
    internal static partial class Program
    {
        private static void CaseSharedStoreCache()
        {
            Console.WriteLine("-- общий кэш сторов между экземплярами (UI / акруэл / робот / MCP)");

            string root = NewDownloadRoot("shared-cache");

            MoexFundingStore moexA = new MoexFundingStore(root);
            MoexFundingStore moexB = new MoexFundingStore(root);

            MoexFundingFile moexV1 = new MoexFundingFile();
            moexV1.SecurityName = "SHARED";
            moexV1.Events.Add(new MoexFundingEvent { SwapRate = 1m });
            moexA.Save(moexV1);
            moexA.Load("SHARED");

            MoexFundingFile moexV2 = new MoexFundingFile();
            moexV2.SecurityName = "SHARED";
            moexV2.Events.Add(new MoexFundingEvent { SwapRate = 2m });
            moexB.Save(moexV2);

            MoexFundingFile moexSeenByA = moexA.Load("SHARED");
            Check("SC1 MOEX Save через второй экземпляр виден первому без ClearCache",
                moexSeenByA != null && moexSeenByA.Events[0].SwapRate == 2m,
                "swapRate=" + (moexSeenByA == null ? "null" : moexSeenByA.Events[0].SwapRate.ToString()));

            BybitFundingStore bybitA = new BybitFundingStore(root);
            BybitFundingStore bybitB = new BybitFundingStore(root);

            BybitFundingFile bybitV1 = new BybitFundingFile();
            bybitV1.SecurityName = "BTCUSDT.P";
            bybitV1.Events.Add(new BybitFundingEvent { FundingRate = 0.0001m });
            bybitA.Save(bybitV1);
            bybitA.Load("BTCUSDT.P");

            BybitFundingFile bybitV2 = new BybitFundingFile();
            bybitV2.SecurityName = "BTCUSDT.P";
            bybitV2.Events.Add(new BybitFundingEvent { FundingRate = 0.0002m });
            bybitB.Save(bybitV2);

            BybitFundingFile bybitSeenByA = bybitA.Load("BTCUSDT.P");
            Check("SC2 Bybit Save через второй экземпляр виден первому без ClearCache",
                bybitSeenByA != null && bybitSeenByA.Events[0].FundingRate == 0.0002m,
                "rate=" + (bybitSeenByA == null ? "null" : bybitSeenByA.Events[0].FundingRate.ToString()));

            BinanceFundingStore binanceA = new BinanceFundingStore(root);
            BinanceFundingStore binanceB = new BinanceFundingStore(root);

            BinanceFundingFile binanceV1 = new BinanceFundingFile();
            binanceV1.SecurityName = "ETHUSDT";
            binanceV1.Events.Add(new BinanceFundingEvent { FundingRate = 0.0001m });
            binanceA.Save(binanceV1);
            binanceA.Load("ETHUSDT");

            BinanceFundingFile binanceV2 = new BinanceFundingFile();
            binanceV2.SecurityName = "ETHUSDT";
            binanceV2.Events.Add(new BinanceFundingEvent { FundingRate = 0.0003m });
            binanceB.Save(binanceV2);

            BinanceFundingFile binanceSeenByA = binanceA.Load("ETHUSDT");
            Check("SC3 Binance Save через второй экземпляр виден первому без ClearCache",
                binanceSeenByA != null && binanceSeenByA.Events[0].FundingRate == 0.0003m,
                "rate=" + (binanceSeenByA == null ? "null" : binanceSeenByA.Events[0].FundingRate.ToString()));

            // внешняя правка диска в обход Save остаётся невидимой до ClearCache любого экземпляра биржи
            string rawJson = "{\"Connector\":\"MoexDataServer\",\"SecurityName\":\"SHARED\",\"Currency\":\"RUB\"," +
                "\"Events\":[{\"EventTimeUtc\":\"2026-01-01T00:00:00+00:00\",\"SwapRate\":99.0}]}";
            File.WriteAllText(moexA.GetFilePath("SHARED"), rawJson);

            MoexFundingFile beforeClear = moexB.Load("SHARED");
            Check("SC4 до ClearCache внешняя правка диска не перечитывается",
                beforeClear != null && beforeClear.Events[0].SwapRate == 2m,
                "swapRate=" + (beforeClear == null ? "null" : beforeClear.Events[0].SwapRate.ToString()));

            moexB.ClearCache();

            MoexFundingFile afterClear = moexA.Load("SHARED");
            Check("SC5 ClearCache через второй экземпляр сбрасывает общий кэш биржи",
                afterClear != null && afterClear.Events[0].SwapRate == 99m,
                "swapRate=" + (afterClear == null ? "null" : afterClear.Events[0].SwapRate.ToString()));

            // одинаковый тикер в разных корнях базы не должен смешиваться в статическом кэше
            string otherRoot = NewDownloadRoot("shared-cache-other");
            MoexFundingStore otherStore = new MoexFundingStore(otherRoot);

            MoexFundingFile otherFile = new MoexFundingFile();
            otherFile.SecurityName = "SHARED";
            otherFile.Events.Add(new MoexFundingEvent { SwapRate = 7m });
            otherStore.Save(otherFile);

            MoexFundingFile fromOtherRoot = otherStore.Load("SHARED");
            MoexFundingFile fromMainRoot = moexA.Load("SHARED");

            Check("SC6 разные корни базы изолированы при одинаковом имени бумаги",
                fromOtherRoot != null && fromOtherRoot.Events[0].SwapRate == 7m
                && fromMainRoot != null && fromMainRoot.Events[0].SwapRate == 99m,
                "other=" + (fromOtherRoot == null ? "null" : fromOtherRoot.Events[0].SwapRate.ToString())
                + ", main=" + (fromMainRoot == null ? "null" : fromMainRoot.Events[0].SwapRate.ToString()));
        }

        private static void CaseFundingUpdateMaster()
        {
            Console.WriteLine("-- единый менеджер закачки FundingUpdateMaster (старт / повтор / отмена / завершение)");

            string root = NewDownloadRoot("update-master");
            GatedTransport transport = new GatedTransport(MoexFixture);
            ManualResetEventSlim finishedSignal = new ManualResetEventSlim(false);
            int finishedCount = 0;

            FundingUpdateMaster.FinishedEvent += OnMasterFinished;
            FundingUpdateMaster.LogMessageEvent += OnMasterLog;

            try
            {
                FundingUpdateMaster.Configure(root, transport);

                Check("UM1 пустой список не стартует",
                    FundingUpdateMaster.Start(null) == false
                    && FundingUpdateMaster.Start(new List<FundingUpdateRequest>()) == false,
                    "Start(null/empty)=false");

                List<FundingUpdateRequest> requests = new List<FundingUpdateRequest>
                {
                    new FundingUpdateRequest
                    {
                        Exchange = FundingExchange.Moex,
                        SecurityName = "USDRUBF",
                        Mode = FundingUpdateMode.Range,
                        From = new DateTime(2026, 11, 1),
                        To = new DateTime(2026, 11, 18)
                    },
                    new FundingUpdateRequest
                    {
                        Exchange = FundingExchange.Moex,
                        SecurityName = "GAZPF",
                        Mode = FundingUpdateMode.Range,
                        From = new DateTime(2026, 11, 1),
                        To = new DateTime(2026, 11, 18)
                    }
                };

                bool started = FundingUpdateMaster.Start(requests);
                bool entered = transport.FirstCallEntered.Wait(3000);

                Check("UM2 старт из двух бумаг принят, менеджер занят",
                    started && entered && FundingUpdateMaster.IsRunning
                    && FundingUpdateMaster.Total == 2
                    && FundingUpdateMaster.CurrentExchange == FundingExchange.Moex,
                    "started=" + started + ", entered=" + entered + ", running=" + FundingUpdateMaster.IsRunning);

                bool secondStart = FundingUpdateMaster.Start(requests);
                Check("UM3 повторный Start во время работы отклонён",
                    secondStart == false && FundingUpdateMaster.Total == 2,
                    "secondStart=" + secondStart + ", total=" + FundingUpdateMaster.Total);

                FundingUpdateMaster.Cancel();
                bool cancelled = finishedSignal.Wait(5000);

                Check("UM4 Cancel останавливает очередь до второй бумаги",
                    cancelled && FundingUpdateMaster.IsRunning == false
                    && FundingUpdateMaster.CancelRequested
                    && FundingUpdateMaster.Done == 0
                    && transport.RequestedUrls.Count == 1,
                    "cancelled=" + cancelled + ", done=" + FundingUpdateMaster.Done
                    + ", urls=" + transport.RequestedUrls.Count);

                // штатное завершение одной бумаги через быстрый FakeTransport
                GatedTransport fastTransport = new GatedTransport(MoexFixture);
                fastTransport.ReleaseFirstCall.Set();
                finishedSignal.Reset();
                finishedCount = 0;

                FundingUpdateMaster.Configure(root, fastTransport);
                bool startedSingle = FundingUpdateMaster.Start(new List<FundingUpdateRequest> { requests[0] });
                bool finishedSingle = finishedSignal.Wait(5000);
                FundingUpdateResult last = FundingUpdateMaster.LastResult;

                Check("UM5 штатное завершение: прогресс 1/1 и результат inserted=2",
                    startedSingle && finishedSingle && FundingUpdateMaster.IsRunning == false
                    && FundingUpdateMaster.Done == 1 && FundingUpdateMaster.Total == 1
                    && last != null && last.Success && last.Inserted == 2,
                    "finished=" + finishedSingle + ", done=" + FundingUpdateMaster.Done
                    + ", inserted=" + (last == null ? "null" : last.Inserted.ToString()));

                MoexFundingFile cached = new MoexFundingStore(root).Load("USDRUBF");
                Check("UM6 после завершения общий кэш сразу содержит скачанные события",
                    cached != null && cached.Events.Count == 2,
                    "events=" + (cached == null ? "null" : cached.Events.Count.ToString()));

                Check("UM7 событие FinishedEvent дошло подписчику ровно один раз за задание",
                    finishedCount == 1, "finishedCount=" + finishedCount);
            }
            finally
            {
                FundingUpdateMaster.Cancel();
                FundingUpdateMaster.FinishedEvent -= OnMasterFinished;
                FundingUpdateMaster.LogMessageEvent -= OnMasterLog;
                transport.ReleaseFirstCall.Set();
                finishedSignal.Dispose();
                transport.FirstCallEntered.Dispose();
                transport.ReleaseFirstCall.Dispose();
            }

            void OnMasterFinished(FundingUpdateResult result)
            {
                finishedCount++;
                finishedSignal.Set();
            }

            void OnMasterLog(string message, LogMessageType type)
            {
                OnLogMessage(message, type);
            }
        }

        /// <summary>Транспорт с блокировкой первого вызова, чтобы детерминированно проверить повторный Start и Cancel.</summary>
        private sealed class GatedTransport : IFundingHttpTransport
        {
            private readonly string _json;

            private int _calls;

            public readonly List<string> RequestedUrls = new List<string>();

            public readonly ManualResetEventSlim FirstCallEntered = new ManualResetEventSlim(false);

            public readonly ManualResetEventSlim ReleaseFirstCall = new ManualResetEventSlim(false);

            public GatedTransport(string json)
            {
                _json = json;
            }

            public string Get(string url, CancellationToken token)
            {
                RequestedUrls.Add(url);

                if (Interlocked.Increment(ref _calls) == 1)
                {
                    FirstCallEntered.Set();

                    if (ReleaseFirstCall.Wait(5000, token) == false)
                    {
                        token.ThrowIfCancellationRequested();
                    }
                }

                return _json;
            }
        }
    }
}
