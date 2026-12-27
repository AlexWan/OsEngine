// FundingLayer шаг 1 — offline storage-юниты (без сети, без пользовательской базы).
// Хранилище: round-trip, изоляция трёх папок, атомарная запись, ноль vs отсутствие,
// повреждённый файл не ломает другие биржи, кэш и сброс кэша, санитизация имени файла.
// Выход: 0 — все кейсы зелёные; 1 — расхождение; 2 — fatal/preflight.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using OsEngine.Logging;
using OsEngine.Market;
using OsEngine.Market.FundingLayer;
using OsEngine.Market.FundingLayer.Binance;
using OsEngine.Market.FundingLayer.Bybit;
using OsEngine.Market.FundingLayer.Moex;

namespace OsEngine.Tests.FundingUnits
{
    internal static partial class Program
    {
        private static readonly object Sync = new object();

        private static readonly List<string> LogMessages = new List<string>();

        private static string _tempRoot;

        private static int _checks;

        private static int _failures;

        private static int Main(string[] args)
        {
            try
            {
                Console.OutputEncoding = Encoding.UTF8;
            }
            catch (Exception)
            {
                // консоль может не принять кодировку
            }

            try
            {
                ResolveEngineBin();

                _tempRoot = Path.Combine(Path.GetTempPath(),
                    "osengine-funding-units-" + Guid.NewGuid().ToString("N").Substring(0, 12));
                Directory.CreateDirectory(_tempRoot);
                Console.WriteLine("root=" + _tempRoot);

                CaseRoundTrip();
                CaseFolderIsolation();
                CaseAtomicWrite();
                CaseZeroVsAbsent();
                CaseCorruptIsolation();
                CaseCacheBehaviour();
                CaseFileNameSanitization();

                CaseMoexSource();
                CaseBybitSource();
                CaseBinanceSource();
                CaseUpdateFullAndIdempotent();
                CaseUpdateRange();
                CaseUpdateIncrementalWatermark();
                CaseInstrumentSourcesAndTimeZones();

                CaseCalculators();
                CaseSecurityResolver();
                CaseSharedStoreCache();
                CaseFundingUpdateMaster();
                CaseWikiFundingApi();
                CaseFundingAutoUpdate();
                CaseFundingRobotAutoUpdateRequests();
                TestWikiMasterAverageRate();
                TestWikiMasterTimes();
                CaseFundingWikiMonitorTheme();
                CaseFundingWikiMonitorPercentFormat();
                CaseFundingWikiMonitorBufferedRows();
                CaseFundingSpreadCaptureSkeleton();
                CaseFundingSpreadCaptureEntryRules();
                CaseFundingSpreadCaptureCurrentFilter();
                CaseFundingSpreadCaptureExitRules();
            }
            catch (Exception error)
            {
                Console.WriteLine("FATAL: " + error);
                Cleanup();
                return 2;
            }

            Cleanup();

            Console.WriteLine("checks=" + _checks + " failures=" + _failures);
            return _failures == 0 ? 0 : 1;
        }

        #region Cases

        private static void CaseRoundTrip()
        {
            Console.WriteLine("-- round-trip трёх бирж");

            MoexFundingStore moex = new MoexFundingStore(_tempRoot);
            MoexFundingFile moexFile = new MoexFundingFile();
            moexFile.SecurityName = "USDRUBF";
            moexFile.SecurityClass = "Фьючерсы бессрочные#RFUD";
            moexFile.Events.Add(new MoexFundingEvent
            {
                EventTimeUtc = new DateTimeOffset(2026, 11, 16, 16, 0, 0, TimeSpan.Zero),
                TradeDate = "2026-11-16",
                SwapRate = 0.30331m
            });
            moex.Save(moexFile);
            MoexFundingFile moexLoaded = moex.Load("USDRUBF");

            Check("R1 moex load not null", moexLoaded != null, moexLoaded == null ? "null" : "ok");
            Check("R2 moex connector", moexLoaded.Connector == "MoexDataServer", "connector=" + moexLoaded.Connector);
            Check("R3 moex class", moexLoaded.SecurityClass == "Фьючерсы бессрочные#RFUD", "class=" + moexLoaded.SecurityClass);
            Check("R4 moex currency", moexLoaded.Currency == "RUB", "currency=" + moexLoaded.Currency);
            Check("R5 moex events count", moexLoaded.Events.Count == 1, "count=" + moexLoaded.Events.Count);
            Check("R6 moex swapRate", moexLoaded.Events[0].SwapRate == 0.30331m, "swapRate=" + moexLoaded.Events[0].SwapRate);
            Check("R8 moex eventTimeUtc", moexLoaded.Events[0].EventTimeUtc == new DateTimeOffset(2026, 11, 16, 16, 0, 0, TimeSpan.Zero),
                "time=" + moexLoaded.Events[0].EventTimeUtc);
            Check("R9 moex tradeDate", moexLoaded.Events[0].TradeDate == "2026-11-16", "tradeDate=" + moexLoaded.Events[0].TradeDate);

            BybitFundingStore bybit = new BybitFundingStore(_tempRoot);
            BybitFundingFile bybitFile = new BybitFundingFile();
            bybitFile.SecurityName = "ADAUSDT.P";
            bybitFile.SecurityClass = "LinearPerpetual";
            bybitFile.PreviousFundingTimeUtc = new DateTimeOffset(2026, 7, 17, 0, 0, 0, TimeSpan.Zero);
            bybitFile.NextFundingTimeUtc = new DateTimeOffset(2026, 7, 17, 16, 0, 0, TimeSpan.Zero);
            bybitFile.FundingIntervalMinutes = 480;
            bybitFile.CurrentFundingRatePercent = 0.038m;
            bybitFile.Events.Add(new BybitFundingEvent
            {
                EventTimeUtc = new DateTimeOffset(2026, 7, 17, 8, 0, 0, TimeSpan.Zero),
                FundingRate = 0.0001m,
                MarkPrice = null
            });
            bybit.Save(bybitFile);
            BybitFundingFile bybitLoaded = bybit.Load("ADAUSDT.P");

            Check("R10 bybit load not null", bybitLoaded != null, bybitLoaded == null ? "null" : "ok");
            Check("R11 bybit connector", bybitLoaded.Connector == "Bybit", "connector=" + bybitLoaded.Connector);
            Check("R12 bybit fundingRate", bybitLoaded.Events[0].FundingRate == 0.0001m, "rate=" + bybitLoaded.Events[0].FundingRate);
            Check("R13 bybit markPrice null", bybitLoaded.Events[0].MarkPrice == null, "markPrice=" + (bybitLoaded.Events[0].MarkPrice?.ToString() ?? "null"));
            Check("R13a bybit previous funding round-trip", bybitLoaded.PreviousFundingTimeUtc == bybitFile.PreviousFundingTimeUtc,
                "previous=" + bybitLoaded.PreviousFundingTimeUtc);
            Check("R13b bybit next funding round-trip", bybitLoaded.NextFundingTimeUtc == bybitFile.NextFundingTimeUtc,
                "next=" + bybitLoaded.NextFundingTimeUtc);
            Check("R13c bybit interval round-trip", bybitLoaded.FundingIntervalMinutes == 480,
                "interval=" + bybitLoaded.FundingIntervalMinutes);
            Check("R13d bybit current percent round-trip", bybitLoaded.CurrentFundingRatePercent == 0.038m,
                "current=" + bybitLoaded.CurrentFundingRatePercent);
            Check("R13e current does not add settled events", bybitLoaded.Events.Count == 1, "count=" + bybitLoaded.Events.Count);

            BinanceFundingStore binance = new BinanceFundingStore(_tempRoot);
            BinanceFundingFile binanceFile = new BinanceFundingFile();
            binanceFile.SecurityName = "ADAUSDT";
            binanceFile.SecurityClass = "USDT";
            binanceFile.Events.Add(new BinanceFundingEvent
            {
                EventTimeUtc = new DateTimeOffset(2026, 7, 17, 8, 0, 0, TimeSpan.Zero),
                FundingRate = 0.0001m,
                MarkPrice = 0.42m,
                RateType = "Regular"
            });
            binance.Save(binanceFile);
            BinanceFundingFile binanceLoaded = binance.Load("ADAUSDT");

            Check("R14 binance load not null", binanceLoaded != null, binanceLoaded == null ? "null" : "ok");
            Check("R15 binance connector", binanceLoaded.Connector == "BinanceFutures", "connector=" + binanceLoaded.Connector);
            Check("R16 binance fundingRate", binanceLoaded.Events[0].FundingRate == 0.0001m, "rate=" + binanceLoaded.Events[0].FundingRate);
            Check("R17 binance markPrice", binanceLoaded.Events[0].MarkPrice == 0.42m, "markPrice=" + binanceLoaded.Events[0].MarkPrice);
            Check("R18 binance rateType", binanceLoaded.Events[0].RateType == "Regular", "rateType=" + binanceLoaded.Events[0].RateType);
        }

        private static void CaseFolderIsolation()
        {
            Console.WriteLine("-- изоляция трёх папок");

            // отдельный под-root: предыдущие кейсы кладут файлы в общий temp-root
            string isoRoot = Path.Combine(_tempRoot, "isolation");
            Directory.CreateDirectory(isoRoot);

            MoexFundingStore moex = new MoexFundingStore(isoRoot);
            BybitFundingStore bybit = new BybitFundingStore(isoRoot);
            BinanceFundingStore binance = new BinanceFundingStore(isoRoot);

            MoexFundingFile moexFile = new MoexFundingFile();
            moexFile.SecurityName = "TEST";
            moex.Save(moexFile);

            BybitFundingFile bybitFile = new BybitFundingFile();
            bybitFile.SecurityName = "TEST";
            bybit.Save(bybitFile);

            BinanceFundingFile binanceFile = new BinanceFundingFile();
            binanceFile.SecurityName = "TEST";
            binance.Save(binanceFile);

            Check("I1 moex dir ends with MoexDataServer",
                moex.DirectoryPath.EndsWith("MoexDataServer", StringComparison.Ordinal), "dir=" + moex.DirectoryPath);
            Check("I2 bybit dir ends with Bybit",
                bybit.DirectoryPath.EndsWith("Bybit", StringComparison.Ordinal), "dir=" + bybit.DirectoryPath);
            Check("I3 binance dir ends with BinanceFutures",
                binance.DirectoryPath.EndsWith("BinanceFutures", StringComparison.Ordinal), "dir=" + binance.DirectoryPath);

            Check("I4 moex sees only its own file",
                moex.GetSecurityNames().Count == 1 && moex.GetSecurityNames()[0] == "TEST",
                "names=" + string.Join(",", moex.GetSecurityNames()));
            Check("I5 bybit sees only its own file",
                bybit.GetSecurityNames().Count == 1 && bybit.GetSecurityNames()[0] == "TEST",
                "names=" + string.Join(",", bybit.GetSecurityNames()));
            Check("I6 binance sees only its own file",
                binance.GetSecurityNames().Count == 1 && binance.GetSecurityNames()[0] == "TEST",
                "names=" + string.Join(",", binance.GetSecurityNames()));

            Check("I7 moex load connector is MoexDataServer", moex.Load("TEST").Connector == "MoexDataServer",
                "connector=" + moex.Load("TEST").Connector);
            Check("I8 bybit load connector is Bybit", bybit.Load("TEST").Connector == "Bybit",
                "connector=" + bybit.Load("TEST").Connector);
            Check("I9 binance load connector is BinanceFutures", binance.Load("TEST").Connector == "BinanceFutures",
                "connector=" + binance.Load("TEST").Connector);
        }

        private static void CaseAtomicWrite()
        {
            Console.WriteLine("-- атомарная запись");

            MoexFundingStore moex = new MoexFundingStore(_tempRoot);

            MoexFundingFile file1 = new MoexFundingFile();
            file1.SecurityName = "ATOMIC";
            file1.Events.Add(new MoexFundingEvent { SwapRate = 1m });
            moex.Save(file1);

            string path = moex.GetFilePath("ATOMIC");

            Check("A1 файл существует", File.Exists(path), "path=" + path);
            Check("A2 нет временного .tmp", File.Exists(path + ".tmp") == false, "tmp=" + path + ".tmp");

            MoexFundingFile loaded = moex.Load("ATOMIC");
            Check("A3 файл — валидный JSON (round-trip)", loaded != null && loaded.Events.Count == 1,
                loaded == null ? "null" : "count=" + loaded.Events.Count);

            // перезапись: второй Save затирает первый, в кэше и на диске — новая версия
            MoexFundingFile file2 = new MoexFundingFile();
            file2.SecurityName = "ATOMIC";
            file2.Events.Add(new MoexFundingEvent { SwapRate = 2m });
            moex.Save(file2);
            moex.ClearCache();

            MoexFundingFile reloaded = moex.Load("ATOMIC");
            Check("A4 перезапись (новая версия на диске)", reloaded.Events.Count == 1 && reloaded.Events[0].SwapRate == 2m,
                "swapRate=" + (reloaded.Events.Count > 0 ? reloaded.Events[0].SwapRate.ToString() : "?"));
        }

        private static void CaseZeroVsAbsent()
        {
            Console.WriteLine("-- ноль vs отсутствие");

            MoexFundingStore moex = new MoexFundingStore(_tempRoot);

            MoexFundingFile zeroFile = new MoexFundingFile();
            zeroFile.SecurityName = "ZERO";
            zeroFile.Events.Add(new MoexFundingEvent { SwapRate = 0m });
            moex.Save(zeroFile);

            MoexFundingFile zeroLoaded = moex.Load("ZERO");
            Check("Z1 ноль сохраняется как ноль (не отсутствие)", zeroLoaded != null && zeroLoaded.Events[0].SwapRate == 0m,
                zeroLoaded == null ? "null" : "swapRate=" + zeroLoaded.Events[0].SwapRate);

            Check("Z2 отсутствующий файл -> null", moex.Load("NO_SUCH_SECURITY") == null,
                moex.Load("NO_SUCH_SECURITY") == null ? "load=null (как ожидалось)" : "load=not-null");
        }

        private static void CaseCorruptIsolation()
        {
            Console.WriteLine("-- повреждённый файл не ломает другие биржи");

            MoexFundingStore moex = new MoexFundingStore(_tempRoot);
            moex.LogMessageEvent += OnLogMessage;
            BybitFundingStore bybit = new BybitFundingStore(_tempRoot);

            int moexErrorsBefore = LogMessages.Count;

            MoexFundingFile good = new MoexFundingFile();
            good.SecurityName = "GOOD";
            good.Events.Add(new MoexFundingEvent { SwapRate = 0.1m });
            moex.Save(good);

            // битый JSON прямо в файл «BAD»
            File.WriteAllText(moex.GetFilePath("BAD"), "{ this is not valid json");

            MoexFundingFile badLoaded = moex.Load("BAD");
            Check("C1 битый файл -> null (не исключение)", badLoaded == null, badLoaded == null ? "null" : "not-null");

            // десериализация упала — ошибка должна быть залогирована, а не проглочена молча
            Check("C2 битый файл залогирован", LogMessages.Count > moexErrorsBefore,
                "logs=" + (LogMessages.Count - moexErrorsBefore));

            MoexFundingFile goodLoaded = moex.Load("GOOD");
            Check("C3 валидный файл той же биржи читается", goodLoaded != null && goodLoaded.Events[0].SwapRate == 0.1m,
                goodLoaded == null ? "null" : "swapRate=" + goodLoaded.Events[0].SwapRate);

            // битая MOEX не мешает Bybit
            BybitFundingFile bybitFile = new BybitFundingFile();
            bybitFile.SecurityName = "BTCUSDT.P";
            bybitFile.Events.Add(new BybitFundingEvent { FundingRate = 0.0001m });
            bybit.Save(bybitFile);

            Check("C4 другая биржа не задета", bybit.Load("BTCUSDT.P") != null,
                bybit.Load("BTCUSDT.P") == null ? "bybit load=null" : "bybit loaded ok");
        }

        private static void CaseCacheBehaviour()
        {
            Console.WriteLine("-- кэш и сброс кэша");

            MoexFundingStore moex = new MoexFundingStore(_tempRoot);

            MoexFundingFile file = new MoexFundingFile();
            file.SecurityName = "CACHE";
            file.Events.Add(new MoexFundingEvent { SwapRate = 1m });
            moex.Save(file);

            MoexFundingFile loaded1 = moex.Load("CACHE");
            Check("K1 первое чтение из кэша (после Save)", loaded1 != null && loaded1.Events[0].SwapRate == 1m, "ok");

            // меняем файл НА ДИСКЕ в обход кэша (сырой JSON, без прямой зависимости теста от Newtonsoft)
            string rawJson = "{\"Connector\":\"MoexDataServer\",\"SecurityName\":\"CACHE\",\"SecurityClass\":null," +
                "\"Currency\":\"RUB\",\"Events\":[{\"EventTimeUtc\":\"2026-01-01T00:00:00+00:00\"," +
                "\"TradeDate\":null,\"SwapRate\":99.0}]}";
            File.WriteAllText(moex.GetFilePath("CACHE"), rawJson);

            MoexFundingFile loaded2 = moex.Load("CACHE");
            Check("K2 кэш отдаёт старую версию (диск не перечитан)", loaded2.Events[0].SwapRate == 1m,
                "swapRate=" + loaded2.Events[0].SwapRate);

            moex.ClearCache();

            MoexFundingFile loaded3 = moex.Load("CACHE");
            Check("K3 после ClearCache читается новая версия с диска", loaded3.Events[0].SwapRate == 99m,
                "swapRate=" + loaded3.Events[0].SwapRate);
        }

        private static void CaseFileNameSanitization()
        {
            Console.WriteLine("-- санитизация имени файла");

            MoexFundingStore moex = new MoexFundingStore(_tempRoot);

            string dirty = "BTC/USDT:1";
            string path = moex.GetFilePath(dirty);
            string fileName = Path.GetFileNameWithoutExtension(path);

            Check("S1 в имени нет запрещённых символов",
                fileName.IndexOfAny(Path.GetInvalidFileNameChars()) < 0, "fileName=" + fileName);

            // имя с точкой (Bybit .P/.I) не ломает файл
            BybitFundingStore bybit = new BybitFundingStore(_tempRoot);
            BybitFundingFile file = new BybitFundingFile();
            file.SecurityName = "ADAUSDT.P";
            file.Events.Add(new BybitFundingEvent { FundingRate = 0.0001m });
            bybit.Save(file);

            Check("S2 имя с точкой round-trip", bybit.Load("ADAUSDT.P") != null,
                bybit.Load("ADAUSDT.P") == null ? "load=null" : "loaded ok");
        }

        #endregion

        #region Infrastructure

        private static string _engineBin;

        private static void ResolveEngineBin()
        {
            _engineBin = FindEngineBin();

            if (_engineBin == null)
            {
                Console.WriteLine("WARN: OsEngine\\bin\\Debug не найден — зависимости (Newtonsoft.Json) могут не загрузиться");
                return;
            }

            Console.WriteLine("enginebin=" + _engineBin);

            AssemblyLoadContext.Default.Resolving += delegate (AssemblyLoadContext context, AssemblyName name)
            {
                string path = Path.Combine(_engineBin, name.Name + ".dll");
                return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
            };
        }

        // каталог bin движка: вверх от каталога юнитов до project\, где OsEngine\bin\Debug
        private static string FindEngineBin()
        {
            DirectoryInfo dir = new DirectoryInfo(AppContext.BaseDirectory);

            for (int i = 0; i < 8 && dir != null; i++)
            {
                string candidate = Path.Combine(dir.FullName, "OsEngine", "bin", "Debug");

                if (File.Exists(Path.Combine(candidate, "OsEngine.dll")))
                {
                    return candidate;
                }

                dir = dir.Parent;
            }

            return null;
        }

        private static void OnLogMessage(string message, LogMessageType type)
        {
            lock (Sync)
            {
                LogMessages.Add(message);
            }
        }

        private static void CaseSecurityResolver()
        {
            Console.WriteLine("-- резолвер биржи (NameClass / Settings.txt / hint / .txt)");

            Check("N1 strip .txt", FundingSecurityResolver.NormalizeSecurityName("CNYRUBF.txt") == "CNYRUBF",
                FundingSecurityResolver.NormalizeSecurityName("CNYRUBF.txt"));
            Check("N2 strip .txt keep .P", FundingSecurityResolver.NormalizeSecurityName("BTCUSDT.P.txt") == "BTCUSDT.P",
                FundingSecurityResolver.NormalizeSecurityName("BTCUSDT.P.txt"));
            Check("N3 plain name", FundingSecurityResolver.NormalizeSecurityName("USDRUBF") == "USDRUBF",
                FundingSecurityResolver.NormalizeSecurityName("USDRUBF"));
            Check("N4 Finam MOEX perpetual alias", FundingSecurityResolver.NormalizeSecurityName("SBERF202409.txt") == "SBERF",
                FundingSecurityResolver.NormalizeSecurityName("SBERF202409.txt"));

            string setDir = Path.Combine(_tempRoot, "Set_ResolverTest");
            Directory.CreateDirectory(setDir);

            string baseSettings = "Off%False%False%False%False%False%False%False%False%False%False%False%False%False%False%False%False%False%False%False%False%False%False%False%MoexDataServer%01/01/2020 00:00:00%12/08/2026 00:00:00%5%False%False%MoexDataServer%False%";
            string[] lines =
            {
                baseSettings,
                "CNYRUBF~CNYRUBF#futures#forts#RFUD~Фьючерсы бессрочные#RFUD~False~MOEX~Set_ResolverTest~0,001~1~" + baseSettings + "~CNYRUBF",
                "CRU6~CRU6#futures#forts#RFUD~Фьючерсы активные#RFUD~False~MOEX~Set_ResolverTest~0,001~1~" + baseSettings + "~CNY-9.26",
                MakeSetLine("USDRUBF", "МосБиржа фьючерсы", "", "Finam"),
                MakeSetLine("IMOEXF", "SPBFUT", "MOEX", "TData"),
                MakeSetLine("SBER", "TQBR", "MOEX", "TData"),
                MakeSetLine("BTCUSDT.P", "LinearPerpetual", "Bybit", "BybitData"),
                MakeSetLine("BTCUSDT", "SPOT_USDT", "", "BinanceData"),
                MakeSetLine("BTCUSDT", "FUT_USDT-M_USDT", "", "BinanceData")
            };
            File.WriteAllLines(Path.Combine(setDir, "Settings.txt"), lines);

            FundingSecurityResolver resolver = new FundingSecurityResolver();
            resolver.EnsureSetLoaded(setDir);

            Check("RS1 HasSetMetadata", resolver.HasSetMetadata, "count>0");
            Check("RS2 MoexDataServer perp",
                resolver.ResolveExchange("TestClass", "CNYRUBF", "Auto") == FundingExchange.Moex, "Moex");
            Check("RS3 MoexDataServer dated future",
                resolver.ResolveExchange("TestClass", "CRU6", "Auto") == FundingExchange.Moex, "Moex");
            Check("RS4 Finam MOEX futures",
                resolver.ResolveExchange("TestClass", "USDRUBF", "Auto") == FundingExchange.Moex, "Moex");
            Check("RS5 TData MOEX futures",
                resolver.ResolveExchange("TestClass", "IMOEXF", "Auto") == FundingExchange.Moex, "Moex");
            Check("RS6 TData stock is None",
                resolver.ResolveExchange("TestClass", "SBER", "Auto") == FundingExchange.None, "None");
            Check("RS7 Bybit perp",
                resolver.ResolveExchange("TestClass", "BTCUSDT.P", "Auto") == FundingExchange.Bybit, "Bybit");
            Check("RS8 Binance futures preferred over spot",
                resolver.ResolveExchange("TestClass", "BTCUSDT", "Auto") == FundingExchange.Binance, "Binance");
            Check("RS9 live NameClass without set",
                resolver.ResolveExchange("LinearPerpetual", "ETHUSDT.P", "Auto") == FundingExchange.Bybit, "Bybit");
            Check("RS10 unknown without metadata is None",
                resolver.ResolveExchange("TestClass", "UNKNOWN", "Auto") == FundingExchange.None, "None");
            Check("RS11 explicit hint wins",
                resolver.ResolveExchange("TestClass", "BTCUSDT", "Bybit") == FundingExchange.Bybit, "Bybit");
            Check("RS12 generic Futures class stays unknown", FundingSecurityResolver.DetectByClass("Futures") == FundingExchange.None,
                FundingSecurityResolver.DetectByClass("Futures").ToString());
            Check("RS13 TInvest Neo SPB futures are not MOEX", FundingSecurityResolver.DetectByClass("FuturesNeoSpb") == FundingExchange.None,
                FundingSecurityResolver.DetectByClass("FuturesNeoSpb").ToString());
            Check("RS14 TInvest Futures resolves through trading connector",
                resolver.ResolveExchange("Futures", "TINVEST_FUTURE", "Auto", ServerType.TInvest) == FundingExchange.Moex, "Moex");
            Check("RS15 Russian broker Futures connectors resolve to MOEX",
                FundingSecurityResolver.DetectByServer(ServerType.TInvestAutoFollow, "Futures") == FundingExchange.Moex
                && FundingSecurityResolver.DetectByServer(ServerType.Transaq, "Futures") == FundingExchange.Moex
                && FundingSecurityResolver.DetectByServer(ServerType.QuikLua, "Futures") == FundingExchange.Moex
                && FundingSecurityResolver.DetectByServer(ServerType.Plaza, "Futures") == FundingExchange.Moex
                && FundingSecurityResolver.DetectByServer(ServerType.Finam, "Futures") == FundingExchange.Moex
                && FundingSecurityResolver.DetectByServer(ServerType.FinamGrpc, "Futures") == FundingExchange.Moex
                && FundingSecurityResolver.DetectByServer(ServerType.AstsBridge, "Futures") == FundingExchange.Moex
                && FundingSecurityResolver.DetectByServer(ServerType.Alor, "Futures") == FundingExchange.Moex
                && FundingSecurityResolver.DetectByServer(ServerType.MoexFixFastTwimeFutures, "Futures") == FundingExchange.Moex
                && FundingSecurityResolver.DetectByServer(ServerType.BCS, "Futures") == FundingExchange.Moex, "Moex");
            Check("RS16 HTX Futures is not MOEX",
                resolver.ResolveExchange("Futures", "HTX_FUTURE", "Auto", ServerType.HTXFutures) == FundingExchange.None, "None");
            Check("RS17 Finam MOEX futures class works without set metadata",
                resolver.ResolveExchange("МосБиржа фьючерсы", "FINAM_FUTURE", "Auto", ServerType.Finam) == FundingExchange.Moex, "Moex");
            Check("RS18 explicit hint overrides trading connector",
                resolver.ResolveExchange("Futures", "TINVEST_FUTURE", "Bybit", ServerType.TInvest) == FundingExchange.Bybit, "Bybit");

            // cache check: editing Settings.txt on disk must not affect the loaded set until Reset()
            File.WriteAllText(Path.Combine(setDir, "Settings.txt"), baseSettings);
            resolver.EnsureSetLoaded(setDir);
            Check("RS19 cached until Reset",
                resolver.ResolveExchange("TestClass", "CNYRUBF", "Auto") == FundingExchange.Moex, "Moex");
            resolver.Reset();
            resolver.EnsureSetLoaded(setDir);
            Check("RS20 cleared after Reset",
                resolver.ResolveExchange("TestClass", "CNYRUBF", "Auto") == FundingExchange.None, "None");
        }

        private static string MakeSetLine(string secName, string secClass, string exchange, string source)
        {
            string settings = "On%False%False%False%False%False%False%False%False%False%False%False%False%False%False%False%False%False%False%False%False%False%False%False%"
                + source + "%01/01/2020 00:00:00%12/08/2026 00:00:00%5%False%False%" + source + "%False%";
            return secName + "~" + secName + "~" + secClass + "~False~" + exchange + "~Set_ResolverTest~0,01~1~" + settings + "~" + secName;
        }

        private static void Check(string name, bool ok, string detail)
        {
            _checks++;

            if (ok == false)
            {
                _failures++;
            }

            Console.WriteLine((ok ? "PASS " : "FAIL ") + name + " | " + detail);
        }

        private static void Cleanup()
        {
            try
            {
                if (_tempRoot != null && Directory.Exists(_tempRoot))
                {
                    Directory.Delete(_tempRoot, true);
                }
            }
            catch (Exception error)
            {
                Console.WriteLine("cleanup failed: " + error.GetType().Name + ": " + error.Message);
            }
        }

        #endregion
    }
}
