/*
 *Your rights to use the code are governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 *Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using OsEngine.Entity;
using OsEngine.Language;
using OsEngine.Logging;
using OsEngine.Journal;
using OsEngine.Market.FundingLayer;
using OsEngine.Market.Servers.Tester;
using OsEngine.OsTrader.Panels;
using OsEngine.OsTrader.Panels.Tab;
using OsEngine.OsTrader.Panels.Tab.Internal;
using OsEngine.Wiki;
using System.Threading.Tasks;
using System.Linq;

namespace OsEngine.Market.Servers.Optimizer
{
    public class OptimizerServer : IServer
    {
        private static readonly CultureInfo CultureInfo = CultureInfo.InvariantCulture;

        #region Service and base settings

        public OptimizerServer(OptimizerDataStorage dataStorage, int num, decimal portfolioStratValue)
        {
            _storagePrime = dataStorage;
            _logMaster = new Log("OptimizerServer", StartProgram.IsOsOptimizer);
            _logMaster.Listen(this);
            _serverConnectStatus = ServerConnectStatus.Disconnect;
            ServerStatus = ServerConnectStatus.Disconnect;
            _testerRegime = TesterRegime.Pause;
            TypeTesterData = dataStorage.TypeTesterData;
            _dividendsIsOn = dataStorage.DividendsIsOn;
            _marginRegime = dataStorage.MarginRegime;
            _taxesIsOn = dataStorage.TaxesIsOn;

            _fundingSettings = new FundingSettings();
            _fundingSettings.MoexIsOn = dataStorage.FundingMoexIsOn;
            _fundingSettings.BybitIsOn = dataStorage.FundingBybitIsOn;
            _fundingSettings.BinanceIsOn = dataStorage.FundingBinanceIsOn;
            _fundingSettings.MoexTimeZoneId = dataStorage.FundingMoexTimeZoneId;
            _fundingSettings.BybitTimeZoneId = dataStorage.FundingBybitTimeZoneId;
            _fundingSettings.BinanceTimeZoneId = dataStorage.FundingBinanceTimeZoneId;

            _fundingAccrual = new FundingAccrual(
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Wiki", "Funding"),
                _fundingSettings, StartProgram.IsOsOptimizer,
                () => _storagePrime.SourceDataType == TesterSourceDataType.Set ? _storagePrime.ActiveSet : null);
            _fundingAccrual.LogMessageEvent += SendLogMessage;
            _fundingAccrual.RecordsChangedEvent += _fundingAccrual_RecordsChangedEvent;

            DividendPayments = new List<DividendInfo>();
            _processedDividendKeys = new HashSet<string>();
            _pendingDividendPayments = new List<PendingDividendPayment>();

            CreatePortfolio(portfolioStratValue);
            NumberServer = num;

            // BUG-0478: the list must exist before the worker thread can reach CheckOrders
            OrdersActive = new List<Order>();

            Task.Run(WorkThreadArea);

            _candleManager = new CandleManager(this, StartProgram.IsOsOptimizer);
            _candleManager.CandleUpdateEvent += _candleManager_CandleUpdateEvent;
            _candleManager.LogMessageEvent += SendLogMessage;
            _candleManager.TypeTesterData = dataStorage.TypeTesterData;

            _candleSeriesTesterActivate = new List<SecurityOptimizer>();
        }

        private bool _dividendsIsOn;

        private FundingSettings _fundingSettings;

        private FundingAccrual _fundingAccrual;

        public int NumberServer;

        public ServerType ServerType
        {
            get { return ServerType.Optimizer; }
        }

        public string ServerNameAndPrefix
        {
            get
            {
                return ServerType.ToString();
            }
        }

        public TesterSourceDataType SourceDataType
        {
            get { return _storagePrime.SourceDataType; }
        }

        public string ActiveSet
        {
            get { return _storagePrime.ActiveSet; }
        }

        public void ShowDialog(int num = 0)
        {

        }

        public TesterDataType TypeTesterData
        {
            get { return _typeTesterData; }
            set
            {
                if (_typeTesterData == value)
                {
                    return;
                }

                if (_candleManager != null)
                {
                    _candleManager.Clear();
                    _candleManager.TypeTesterData = value;
                }
                _typeTesterData = value;
            }
        }
        private TesterDataType _typeTesterData;

        public void ClearDelete()
        {
            // обозначаем рабочему потоку что надо за собой почистить
            _cleared = true;

            // FEATURE-0089: разбудить припаркованный на паузе поток, чтобы он увидел
            // _cleared и завершился штатно, а не простоял в WaitOne до конца процесса.
            // После штатного cleanup поля уже null — будить некого, это не ошибка.
            try
            {
                _manualReset?.Set();
            }
            catch (ObjectDisposedException)
            {
                // поток уже вышел — будить некого
            }

            // Watchdog снятого сервера больше не нужен; Dispose не ждёт колбэки и не бросает
            try
            {
                Timer timer = Interlocked.Exchange(ref _watchdogTimer, null);

                if (timer != null)
                {
                    timer.Dispose();
                }
            }
            catch (Exception error)
            {
                SendLogMessage("TestingWatchdog: " + error, LogMessageType.Error);
            }
        }
        private bool _cleared;

        #endregion

        #region Server status

        public ServerConnectStatus ServerStatus
        {
            get { return _serverConnectStatus; }
            private set
            {
                if (value != _serverConnectStatus)
                {
                    _serverConnectStatus = value;
                    SendLogMessage(_serverConnectStatus + OsLocalization.Market.Message7, LogMessageType.Connect);
                    if (ConnectStatusChangeEvent != null)
                    {
                        ConnectStatusChangeEvent(_serverConnectStatus.ToString());
                    }
                }
            }
        }
        private ServerConnectStatus _serverConnectStatus;

        public event Action<string> ConnectStatusChangeEvent;

        public int CountDaysTickNeedToSave { get; set; }

        public bool NeedToSaveTicks { get; set; }

        #endregion

        #region Server time

        public DateTime ServerTime
        {
            get { return _serverTime; }

            private set
            {
                if (value > _serverTime)
                {
                    _serverTime = value;
                    TimeServerChangeEvent?.Invoke(_serverTime);
                }
            }
        }
        private DateTime _serverTime;

        public event Action<DateTime> TimeServerChangeEvent;

        #endregion

        #region Additional part from standard servers

        public void StartServer() { }

        public void StopServer() { }

        public DateTime LastStartServerTime { get; set; }

        #endregion

        #region Management

        public void TestingStart()
        {
            // per-run state must not leak into a restarted run; strictly under the lock added by 0478,
            // otherwise the Add-vs-iterate race returns. Silent: no NewOrderIncomeEvent for dropped orders.
            lock (_ordersActiveLocker)
            {
                OrdersActive.Clear();
            }

            _serverTime = DateTime.MinValue;

            _lastCheckSessionOrdersTime = DateTime.MinValue;

            _lastCheckDayOrdersTime = DateTime.MinValue;

            _lastCheckDividendDay = DateTime.MinValue;

            _lastCheckMarginDay = DateTime.MinValue;

            _lastTaxYear = 0;

            if (DividendPayments != null)
            {
                DividendPayments.Clear();
            }

            if (_processedDividendKeys != null)
            {
                _processedDividendKeys.Clear();
            }

            if (_pendingDividendPayments != null)
            {
                _pendingDividendPayments.Clear();
            }

            if (_fundingAccrual != null)
            {
                _fundingAccrual.Reset();
            }

            TimeNow = _storages[0].TimeStart;

            TimeNow = new DateTime(TimeNow.Year, TimeNow.Month, TimeNow.Day, 0, 0, 0);

            if (TypeTesterData == TesterDataType.TickAllCandleState ||
    TypeTesterData == TesterDataType.TickOnlyReadyCandle)
            {
                _timeAddType = TimeAddInTestType.Second;
            }
            else if (TypeTesterData == TesterDataType.MarketDepthAllCandleState ||
                     TypeTesterData == TesterDataType.MarketDepthOnlyReadyCandle)
            {
                _timeAddType = TimeAddInTestType.Millisecond;
            }
            else if (TypeTesterData == TesterDataType.Candle)
            {

                if (_candleSeriesTesterActivate.Count != 0 &&
                    _candleSeriesTesterActivate[0].TimeFrameSpan.TotalMinutes % 5 == 0)
                {
                    _timeAddType = TimeAddInTestType.FiveMinute;
                }
                else if (_candleSeriesTesterActivate.Find(name => name.TimeFrameSpan < new TimeSpan(0, 0, 1, 0)) == null)
                {
                    _timeAddType = TimeAddInTestType.Minute;
                }
                else
                {
                    _timeAddType = TimeAddInTestType.Second;
                }
            }

            SendLogMessage(OsLocalization.Market.Message35, LogMessageType.System);

            if (TestingStartEvent != null)
            {
                TestingStartEvent();
            }

            _dataIsActive = false;

            // mirror of TesterServer: reset the minute-boundary gate so a repeat run on this reused server is not suppressed
            _timeLastEventNextMinute = DateTime.MinValue;

            _lastTimeStartTest = DateTime.Now;

            // FEATURE-0089: новый прогон — сброс guard'ов, heartbeat и watchdog-таймер
            ResetTestingEndGuard();
            TouchTestProgress();
            StartWatchdogTimer();

            _testerRegime = TesterRegime.Play;
            _manualReset.Set();
        }

        public DateTime _lastTimeStartTest = DateTime.MinValue;

        public event Action TestingStartEvent;

        public event Action<int, TimeSpan> TestingEndEvent;

        #region Hanged test watchdog (FEATURE-0089)

        /// <summary>
        /// Таймаут зависшего прогона, секунд (30/60/120 из настроек оптимизатора).
        /// &lt;=0 — watchdog служебно выключен; OptimizerMaster пробрасывает настройку
        /// в каждый сервер, поэтому не в конструкторе: N принадлежит оптимизатору.
        /// </summary>
        public int WatchdogTimeoutSeconds = 60;

        private Timer _watchdogTimer;

        private long _lastTestProgressUtcTicks;

        private int _playIterations;

        private int _testingEndRaised;

        private int _hangedPhaseDone;

        private int _hangedPhaseFailedAttempts;

        private long _testEpoch;

        // Internal: epoch advances only in TestingStart; false means no test thread and no armed watchdog.
        internal bool TestStarted
        {
            get { return Volatile.Read(ref _testEpoch) > 0; }
        }

        // Internal: a raised end is terminal; TestingStart clears it together with the fresh epoch.
        internal bool TestingEndRaised
        {
            get { return Volatile.Read(ref _testingEndRaised) != 0; }
        }

        /// <summary>
        /// Точка прогресса прогона для watchdog. Virtual — чтобы тест-стенд считал
        /// фактические точки; public — чтобы тест читал heartbeat без ожидания N секунд.
        /// </summary>
        public virtual void TouchTestProgress()
        {
            Interlocked.Exchange(ref _lastTestProgressUtcTicks, TestingWatchdog.UtcNowProvider().Ticks);
        }

        public DateTime LastTestProgressUtc
        {
            get { return new DateTime(Interlocked.Read(ref _lastTestProgressUtcTicks), DateTimeKind.Utc); }
        }

        public TesterRegime CurrentTesterRegime
        {
            get { return _testerRegime; }
        }

        /// <summary>
        /// Завершение прогона ровно один раз за TestingStart: один Interlocked-guard на
        /// подъём TestingEndEvent. Поздний естественный подъём после watchdog подавляется (AC5).
        /// Public как тестовый seam; штатные пути вызывают только через этот метод.
        /// </summary>
        public void RaiseTestingEnd()
        {
            if (Interlocked.CompareExchange(ref _testingEndRaised, 1, 0) != 0)
            {
                return;
            }

            if (TestingEndEvent != null)
            {
                TestingEndEvent(NumberServer, DateTime.Now - _lastTimeStartTest);
            }
        }

        /// <summary>
        /// Сброс guard'ов однократности перед новым прогоном; вызывается из TestingStart.
        /// </summary>
        public void ResetTestingEndGuard()
        {
            Interlocked.Increment(ref _testEpoch);
            Volatile.Write(ref _testingEndRaised, 0);
            Volatile.Write(ref _hangedPhaseDone, 0);
            Volatile.Write(ref _playIterations, 0);
            Volatile.Write(ref _hangedPhaseFailedAttempts, 0);
        }

        /// <summary>
        /// Принудительное завершение зависшего прогона: «Error-лог -&gt; Pause -&gt;
        /// TestingEndEvent -&gt; минидамп» под одним Interlocked-guard (R2, R5).
        /// Дамп — detached-задача после снятия: MiniDumpWriteDump суспендирует все
        /// потоки и при зависшем локе сам может не завершиться (R5). true — фазу
        /// выполнил этот вызов. Дальнейшее освобождение делает обработчик
        /// TestingEndEvent (bot.Delete, ServerMaster.RemoveOptimizerServer -&gt; ClearDelete).
        /// </summary>
        public bool TryCompleteHangedTest()
        {
            return TryCompleteHangedTest(Volatile.Read(ref _testEpoch));
        }

        /// <summary>
        /// То же для колбэка таймера: epoch — эпоха прогона на входе в колбэк.
        /// Epoch разошёлся (в фазе стартовал новый прогон), event уже поднят или сервер
        /// снят — фаза откатывается и старый колбэк не снимает чужой прогон (R4).
        /// Сбой диагностики откатывает гейт для retry на следующем тике; после двух
        /// сбоев фазы завершение идёт без диагностического лога (R3).
        /// </summary>
        public bool TryCompleteHangedTest(long epoch)
        {
            if (Interlocked.CompareExchange(ref _hangedPhaseDone, 1, 0) != 0)
            {
                return false;
            }

            if (Volatile.Read(ref _testEpoch) != epoch
                || Volatile.Read(ref _testingEndRaised) != 0
                || _cleared)
            {
                Volatile.Write(ref _hangedPhaseDone, 0);
                return false;
            }

            if (Volatile.Read(ref _hangedPhaseFailedAttempts) < 2)
            {
                try
                {
                    int fired = TestingWatchdog.RegisterFire();

                    DateTime timeEnd = DateTime.MinValue;

                    if (_storages != null && _storages.Count > 0)
                    {
                        timeEnd = _storages[0].TimeEndAddDay;
                    }

                    using (Process process = Process.GetCurrentProcess())
                    {
                        SendLogMessage(TestingWatchdogDump.BuildDiagnostic(
                                NumberServer,
                                _testerRegime,
                                TimeNow,
                                timeEnd,
                                (TestingWatchdog.UtcNowProvider() - LastTestProgressUtc).TotalSeconds,
                                DateTime.Now - _lastTimeStartTest,
                                process.Threads.Count,
                                ThreadPool.ThreadCount,
                                fired),
                            LogMessageType.Error);
                    }
                }
                catch (Exception error)
                {
                    // R3: фаза не «сгорает»: гейт откатан, следующий тик повторит;
                    // после двух сбоев диагностика пропускается и завершение идёт безусловно
                    Interlocked.Increment(ref _hangedPhaseFailedAttempts);
                    Volatile.Write(ref _hangedPhaseDone, 0);
                    // канал лога мог сломаться сам — повторная запись только in-proc, без броска
                    try
                    {
                        SendLogMessage("TestingWatchdog: diagnostics failed, retry next tick: " + error,
                            LogMessageType.Error);
                    }
                    catch (Exception)
                    {
                        // лог-подписчик бросает и здесь — watchdog живёт дальше, повторная запись бессмысленна
                    }

                    return false;
                }
            }

            // Страховка (ОдФ): epoch мог разойтись во время диагностики — старый колбэк
            // не имеет права снимать уже новый прогон
            if (Volatile.Read(ref _testEpoch) != epoch)
            {
                Volatile.Write(ref _hangedPhaseDone, 0);
                return false;
            }

            // Pause, а не NotActive: цикл WorkThreadArea при NotActive крутит busy-spin (AC9)
            _testerRegime = TesterRegime.Pause;

            RaiseTestingEnd();

            // R5: дамп после снятия и вне фазы — сбой или подвисание дампа не задерживает
            // снятие и освобождение робота; лог записи дампа тоже под guard'ом: бросок
            // лог-подписчика не должен вывалиться неукроченным исключением на ThreadPool
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string path = TestingWatchdogDump.TryWriteDump(NumberServer);

                    try
                    {
                        if (path != null)
                        {
                            SendLogMessage("TestingWatchdog: dump written " + path, LogMessageType.System);
                        }
                        else
                        {
                            SendLogMessage("TestingWatchdog: dump failed, win32="
                                + TestingWatchdogDump.LastWin32Error, LogMessageType.Error);
                        }
                    }
                    catch (Exception)
                    {
                        // результат дампа уже на диске; канал лога сломан — за борт колбэка не бросаем
                    }
                }
                catch (Exception error)
                {
                    try
                    {
                        SendLogMessage("TestingWatchdog: " + error, LogMessageType.Error);
                    }
                    catch (Exception)
                    {
                        // лог-канал сломан и здесь — колбэк пула не обязан ронять процесс
                    }
                }
            });

            return true;
        }

        private void StartWatchdogTimer()
        {
            Timer old = Interlocked.Exchange(ref _watchdogTimer, null);

            if (old != null)
            {
                old.Dispose();
            }

            _watchdogTimer = new Timer(WatchdogTimerCallback, null,
                TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5));
        }

        private void WatchdogTimerCallback(object state)
        {
            try
            {
                // epoch читаем до предиката: фаза сверит её с текущей (R4)
                long epoch = Volatile.Read(ref _testEpoch);

                if (TestingWatchdog.ShouldFire(_testerRegime,
                        LastTestProgressUtc,
                        TestingWatchdog.UtcNowProvider(),
                        WatchdogTimeoutSeconds,
                        Volatile.Read(ref _testingEndRaised) != 0,
                        _cleared))
                {
                    TryCompleteHangedTest(epoch);
                }
            }
            catch (Exception error)
            {
                // Фоновый entry point: ошибка watchdog идёт в лог, не глотаем
                try
                {
                    SendLogMessage("TestingWatchdog: " + error, LogMessageType.Error);
                }
                catch (Exception)
                {
                    // лог-канал сломан — таймер не должен ронять процесс повторным броском
                }
            }
        }

        #endregion

        public event Action<int, int, int> TestingProgressChangeEvent;

        #endregion

        #region Main thread work place

        private TimeAddInTestType _timeAddType;

        private bool _dataIsActive;

        private TesterRegime _testerRegime;

        public AutoResetEvent _manualReset = new AutoResetEvent(true);

        private void WorkThreadArea()
        {
            while (true)
            {
                try
                {
                    if (_cleared)
                    {

                        _storagePrime = null;


                        if (_candleManager != null)
                        {
                            _candleManager.CandleUpdateEvent -= _candleManager_CandleUpdateEvent;
                            _candleManager.LogMessageEvent -= SendLogMessage;
                            _candleManager.Clear();
                            _candleManager.Dispose();
                            _candleManager = null;
                        }

                        if (_manualReset != null)
                        {
                            _manualReset.Set();
                            _manualReset.Dispose();
                            _manualReset = null;
                        }

                        if (_logMaster != null)
                        {
                            _logMaster.Clear();
                            _logMaster.Delete();
                            _logMaster = null;
                        }

                        if (_securities != null)
                        {
                            _securities.Clear();
                            _securities = null;
                        }

                        if (_storages != null)
                        {
                            _storages.Clear();
                            _storages = null;
                        }

                        if (_candleSeriesTesterActivate != null)
                        {
                            for (int i = 0; i < _candleSeriesTesterActivate.Count; i++)
                            {
                                SecurityOptimizer securityOpt = _candleSeriesTesterActivate[i];
                                securityOpt.NewCandleEvent -= TesterServer_NewCandleEvent;
                                securityOpt.NewTradesEvent -= TesterServer_NewTradesEvent;
                                securityOpt.NeedToCheckOrders -= TesterServer_NeedToCheckOrders;
                                securityOpt.NewMarketDepthEvent -= TesterServer_NewMarketDepthEvent;
                                securityOpt.LogMessageEvent -= SendLogMessage;
                                securityOpt.Clear();
                                _candleSeriesTesterActivate[i] = null;
                            }
                            _candleSeriesTesterActivate = null;
                        }

                        if (_myTrades != null)
                        {
                            _myTrades.Clear();
                            _myTrades = null;
                        }

                        NonTradePeriods = null;
                        ClearingTimes = null;

                        if (ProfitArray != null)
                        {
                            ProfitArray.Clear();
                            ProfitArray = null;
                        }
                        
                        if(Portfolios != null)
                        {
                            Portfolios.Clear();
                            Portfolios = null;
                        }

                        MyRobot = null;

                        if (DividendPayments != null)
                        {
                            DividendPayments.Clear();
                            DividendPayments = null;
                        }

                        if (_processedDividendKeys != null)
                        {
                            _processedDividendKeys.Clear();
                            _processedDividendKeys = null;
                        }

                        if (_pendingDividendPayments != null)
                        {
                            _pendingDividendPayments.Clear();
                            _pendingDividendPayments = null;
                        }

                        return;
                    }

                    if (_serverConnectStatus != ServerConnectStatus.Connect)
                    {
                        if (Securities != null && Securities.Count != 0)
                        {
                            ServerStatus = ServerConnectStatus.Connect;
                        }
                    }

                    if (_testerRegime == TesterRegime.Pause)
                    {
                        _manualReset.WaitOne();
                        // R4: после реальной паузы heartbeat не должен выглядеть зависанием.
                        // Только если прогон уже шёл: на старте поток проходит WaitOne
                        // по сигналу конструктора и не должен затирать heartbeat тестовых часов
                        if (Volatile.Read(ref _playIterations) > 0)
                        {
                            TouchTestProgress();
                        }
                        continue;
                    }


                    if (_testerRegime == TesterRegime.Play)
                    {
                        LoadNextData();
                        CheckOrders();
                        CheckDividends(_serverTime);
                        CheckFunding(TimeNow);
                        CheckMarginAndTaxes(_serverTime);
                        // Полная точка прогресса итерации для watchdog (P4)
                        Interlocked.Increment(ref _playIterations);
                        TouchTestProgress();
                    }
                }
                catch (Exception error)
                {
                    SendLogMessage(error.ToString(), LogMessageType.Error);
                    // Crash in test thread: report end once, otherwise OptimizerExecutor keeps the bot forever. Never while _cleared: the server is being torn down (phantom end).
                    try
                    {
                        if (_testerRegime == TesterRegime.Play && !_cleared)
                        {
                            _testerRegime = TesterRegime.Pause;
                            SendLogMessage(OsLocalization.ConvertToLocString("Eng:Test stopped. Critical error in test thread_Ru:Тест остановлен. Критическая ошибка в потоке теста_"), LogMessageType.Error);
                            RaiseTestingEnd();
                        }
                    }
                    catch (Exception ex)
                    {
                        SendLogMessage(ex.ToString(), LogMessageType.Error);
                    }
                    Thread.Sleep(1000);
                }
            }
        }

        private OptimizerDataStorage _storagePrime;

        public List<SecurityTester> SecuritiesTester
        {
            get
            {
                return _storagePrime.SecuritiesTester;
            }
        }

        public List<Security> SecuritiesFromStorage
        {
            get
            {
                return _storagePrime.Securities;
            }
        }

        private List<DataStorage> _storages = new List<DataStorage>();

        public void GetDataToSecurity(Security security, TimeFrame timeFrame, DateTime timeStart, DateTime timeEnd)
        {
            if(security == null)
            {
                return;
            }

            // FEATURE-0107: windowed tick storage is created fresh on every call (it holds its own file cursor),
            // so repeated requests for the same key (security + timeframe + period) are dropped by key
            // before the file is opened and counted

            if (_storagePrime.RemoveTradesFromMemory == true)
            {
                DataStorage already = _storages.Find(s => s.TradeAccess != null &&
                                                          s.Security.Name == security.Name &&
                                                          s.TimeFrame == timeFrame &&
                                                          s.TimeStart == timeStart &&
                                                          s.TimeEnd == timeEnd);

                if (already != null)
                {
                    return;
                }
            }
            
            DataStorage newStorage = null;

            try
            {
                newStorage = _storagePrime.GetStorageToSecurity(security, timeFrame, timeStart, timeEnd);

                if (newStorage == null)
                {
                    newStorage = _storagePrime.GetStorageToSecurity(security, timeFrame, timeStart, timeEnd);

                    if (newStorage == null)
                    {
                        RegisterNoDataSecurity(security.Name, timeFrame);
                        if (_storagePrime.ShouldWarnEmptySource(security.Name, "NoData"))
                        {
                            SendLogMessage(OsLocalization.Market.Message36 + ". " +
                                OsLocalization.Market.Message14 + security.Name, LogMessageType.System);
                        }
                        return;
                    }
                }

                // FEATURE-0107: windowed storages carry no lists, so the reference match below would falsely
                // unite them across different periods and leak the just-created file cursor on return.
                // Windowed duplicates are caught by the key guard above, so they never reach this legacy match

                if (newStorage.TradeAccess == null &&
                    _storages.Find(s => s.Security.Name == newStorage.Security.Name &&
                                        s.Candles == newStorage.Candles &&
                                        s.TimeFrame == newStorage.TimeFrame &&
                                        s.Trades == newStorage.Trades &&
                                        s.MarketDepths == newStorage.MarketDepths) != null)
                {
                    return;
                }

                _storages.Add(newStorage);

                // A successful load overrides an earlier no-data verdict for this security and time frame
                lock (_noDataLocker)
                {
                    _noDataSecurities.Remove(security.Name + "|" + timeFrame);
                }

                if (_securities.Find(s => s.Name == _storages[_storages.Count - 1].Security.Name) == null)
                {
                    _securities.Add(_storages[_storages.Count - 1].Security);
                }

                SecurityOptimizer securityOpt = new SecurityOptimizer();
                securityOpt.Security = security;
                securityOpt.TimeFrame = timeFrame;
                securityOpt.TimeFrameSpan = GetTimeFremeInSpan(timeFrame);
                securityOpt.TimeStart = timeStart;
                securityOpt.TimeEnd = timeEnd;
                securityOpt.RealEndTime = timeEnd.AddDays(1);
                securityOpt.NewCandleEvent += TesterServer_NewCandleEvent;
                securityOpt.NewTradesEvent += TesterServer_NewTradesEvent;
                securityOpt.NeedToCheckOrders += TesterServer_NeedToCheckOrders;
                securityOpt.NewMarketDepthEvent += TesterServer_NewMarketDepthEvent;
                securityOpt.LogMessageEvent += SendLogMessage;

                if (_storages[_storages.Count - 1].StorageType == TesterDataType.Candle)
                {
                    securityOpt.DataType = SecurityTesterDataType.Candle;
                    securityOpt.Candles = _storages[_storages.Count - 1].Candles;
                }
                else if (_storages[_storages.Count - 1].StorageType == TesterDataType.TickOnlyReadyCandle)
                {
                    securityOpt.DataType = SecurityTesterDataType.Tick;
                    securityOpt.Trades = _storages[_storages.Count - 1].Trades;
                    securityOpt.TradeAccess = _storages[_storages.Count - 1].TradeAccess;
                }
                else if (_storages[_storages.Count - 1].StorageType == TesterDataType.TickAllCandleState)
                {
                    securityOpt.DataType = SecurityTesterDataType.Tick;
                    securityOpt.Trades = _storages[_storages.Count - 1].Trades;
                    securityOpt.TradeAccess = _storages[_storages.Count - 1].TradeAccess;
                }
                else if (_storages[_storages.Count - 1].StorageType == TesterDataType.MarketDepthOnlyReadyCandle
                    || _storages[_storages.Count - 1].StorageType == TesterDataType.MarketDepthAllCandleState)
                {
                    securityOpt.DataType = SecurityTesterDataType.MarketDepth;
                    securityOpt.MarketDepths = _storages[_storages.Count - 1].MarketDepths;
                }

                _candleSeriesTesterActivate.Add(securityOpt);

                if (_candleSeriesTesterActivate.Count > 1)
                {
                    _candleSeriesTesterActivate = _candleSeriesTesterActivate.OrderBy(x => x.Security.Name).ToList();
                }

                ServerStatus = ServerConnectStatus.Connect;
            }
            catch(Exception error)
            {
                SendLogMessage(error.ToString(),LogMessageType.Error);

                // FEATURE-0107: never leave a half-initialized storage with a disposed access in the list,
                // the key guard would hand it out as healthy; then release the file if no SecurityOptimizer took it over

                if (newStorage != null)
                {
                    _storages.Remove(newStorage);

                    if (newStorage.TradeAccess != null &&
                        _candleSeriesTesterActivate.Find(s => s.TradeAccess == newStorage.TradeAccess) == null)
                    {
                        newStorage.TradeAccess.Dispose();
                    }
                }
            }
        }

        public DateTime TimeNow;

        /// <summary>
        /// Загрузка следующего шага данных. Public как тестовый seam (юниты H03/P7);
        /// штатно вызывается только из WorkThreadArea.
        /// </summary>
        public void LoadNextData()
        {
            for (int i = 0; i < _storages.Count; i++)
            {
                if (TimeNow > _storages[i].TimeEndAddDay)
                {
                    _testerRegime = TesterRegime.Pause;

                    SendLogMessage(OsLocalization.Market.Message37, LogMessageType.System);
                    RaiseTestingEnd();
                    return;
                }
            }

            if (_candleSeriesTesterActivate == null ||
                _candleSeriesTesterActivate.Count == 0)
            {
                _testerRegime = TesterRegime.Pause;

                SendLogMessage(OsLocalization.Market.Message38,
                    LogMessageType.System);
                RaiseTestingEnd();
                return;
            }

            if (_timeAddType == TimeAddInTestType.FiveMinute)
            {
                TimeNow = TimeNow.AddMinutes(5);
            }
            if (_timeAddType == TimeAddInTestType.Minute)
            {
                TimeNow = TimeNow.AddMinutes(1);
            }
            else if (_timeAddType == TimeAddInTestType.Millisecond)
            {
                TimeNow = TimeNow.AddMilliseconds(1);
            }
            else if (_timeAddType == TimeAddInTestType.Second)
            {
                TimeNow = TimeNow.AddSeconds(1);
            }

            for (int i = 0; _candleSeriesTesterActivate != null && i < _candleSeriesTesterActivate.Count; i++)
            {
                if (TimeNow > _candleSeriesTesterActivate[i].RealEndTime)
                {
                    continue;
                }
                _candleSeriesTesterActivate[i].Load(TimeNow);
                // Heartbeat на каждом инструменте: легитимно долгая итерация
                // из нескольких инструментов не накапливает бездействие (P7)
                TouchTestProgress();
            }

            if (EndNextMinuteWithCandlesEvent != null
                 && (_timeAddType == TimeAddInTestType.Minute || _timeAddType == TimeAddInTestType.FiveMinute)
                && _timeLastCandle == TimeNow)
            {
                EndNextMinuteWithCandlesEvent();
            }

            // Sub-minute regimes (ticks, market depth, sub-minute candles): the old candle gate never fires there — no candle pipeline (ticks, depth) or candles built sub-minute so _timeLastCandle never matches the minute boundary. Raise the event once at each minute boundary; readiness criterion is delivered data. FiveMinute is excluded — it goes through the candle gate above.
            if (EndNextMinuteWithCandlesEvent != null
                && _timeAddType != TimeAddInTestType.Minute
                && _timeAddType != TimeAddInTestType.FiveMinute
                && _dataIsActive)
            {
                DateTime minuteNow = new DateTime(TimeNow.Year, TimeNow.Month, TimeNow.Day, TimeNow.Hour, TimeNow.Minute, 0);
                if (minuteNow > _timeLastEventNextMinute)
                {
                    _timeLastEventNextMinute = minuteNow;
                    EndNextMinuteWithCandlesEvent();
                }
            }
        }

        public event Action EndNextMinuteWithCandlesEvent;

        private DateTime _timeLastCandle;

        private DateTime _timeLastEventNextMinute;

        #endregion

        #region Orders 1. Check order execution

        private void CheckOrders()
        {
            // BUG-0478: worker-thread side of the OrdersActive contract. Re-entrancy is required:
            // on day rollover CheckRejectOrdersOnClearing calls CancelOnBoardOrder, which takes
            // the same locker.
            lock (_ordersActiveLocker)
            {
                CheckOrdersLocked();
            }
        }

        private void CheckOrdersLocked()
        {
            if (OrdersActive.Count == 0)
            {
                return;
            }

            CheckRejectOrdersOnClearing(OrdersActive, ServerTime);

            for (int i = 0; i < OrdersActive.Count; i++)
            {

                Order order = OrdersActive[i];
                // check instrument availability on the market / проверяем наличие инструмента на рынке
                SecurityOptimizer security = GetMySecurity(order);

                if (security == null)
                {
                    continue;
                }

                if (security.DataType == SecurityTesterDataType.Tick)
                { // running on ticks / прогон на тиках
                    List<Trade> trades = security.LastTradeSeries;

                    for (int indexTrades = 0; trades != null && indexTrades < trades.Count; indexTrades++)
                    {
                        if (CheckOrdersInTickTest(order, trades[indexTrades], false, security.IsNewDayTrade))
                        {
                            i--;
                            break;
                        }
                    }
                }
                else if (security.DataType == SecurityTesterDataType.Candle)
                { // running on candles / прогон на свечках
                    Candle lastCandle = security.LastCandle;

                    // no candle of this series arrived yet: leave price unfilled, execution takes it from the first candle
                    if (order.Price == 0 && lastCandle != null)
                    {
                        order.Price = lastCandle.Open;
                    }

                    if (CheckOrdersInCandleTest(order, lastCandle))
                    {
                        i--;
                    }
                }
                else if (security.DataType == SecurityTesterDataType.MarketDepth)
                {
                    // here / ЗДЕСЬ!!!!!!!!!!!!!!!!!!!!
                    MarketDepth depth = security.LastMarketDepth;

                    if (CheckOrdersInMarketDepthTest(order, depth))
                    {
                        i--;
                    }
                }
            }
        }

        // BUG-0478: mutates OrdersActive. Every call path (CheckOrders, worker loop and the
        // submission stop-fire) holds _ordersActiveLocker. New callers must lock around this call.
        private bool CheckOrdersInCandleTest(Order order, Candle lastCandle)
        {
            decimal minPrice = decimal.MaxValue;
            decimal maxPrice = 0;
            decimal openPrice = 0;
            DateTime time = DateTime.MinValue;

            if (lastCandle != null)
            {
                minPrice = lastCandle.Low;
                maxPrice = lastCandle.High;
                openPrice = lastCandle.Open;
                time = lastCandle.TimeStart;
            }

            if (time <= order.TimeCallBack
                && order.IsStopOrProfit != true)
            {
                //CanselOnBoardOrder(order);
                return false;
            }

            if (order.IsStopOrProfit)
            {
                if (lastCandle == null)
                {
                    // stop cannot trigger on a series without a single candle: silently wait for the first one
                    return false;
                }

                int slippage = 0;

                if (_slippageToStopOrder > 0)
                {
                    slippage = _slippageToStopOrder;
                }

                decimal realPrice = order.Price;

                if (order.Side == Side.Buy)
                {
                    if (minPrice > realPrice)
                    {
                        realPrice = lastCandle.Open;
                    }
                }
                if (order.Side == Side.Sell)
                {
                    if (maxPrice < realPrice)
                    {
                        realPrice = lastCandle.Open;
                    }
                }

                ExecuteOnBoardOrder(order, realPrice, time, slippage);

                for (int i = 0; i < OrdersActive.Count; i++)
                {
                    if (OrdersActive[i].NumberUser == order.NumberUser)
                    {
                        OrdersActive.RemoveAt(i);
                        break;
                    }
                }

                return true;
            }

            if (order.TypeOrder == OrderPriceType.Market)
            {
                if (order.TimeCreate >= lastCandle.TimeStart)
                {
                    return false;
                }

                decimal realPrice = lastCandle.Open;

                ExecuteOnBoardOrder(order, realPrice, time, MarketSlippageSteps);

                for (int i = 0; i < OrdersActive.Count; i++)
                {
                    if (OrdersActive[i].NumberUser == order.NumberUser)
                    {
                        OrdersActive.RemoveAt(i);
                        break;
                    }
                }

                return true;
            }


            // check whether the order passed / проверяем, прошёл ли ордер
            if (order.Side == Side.Buy)
            {
                if ((OrderExecutionType == OrderExecutionType.Intersection && order.Price > minPrice)
                    ||
                    (OrderExecutionType == OrderExecutionType.Touch && order.Price >= minPrice)
                    ||
                    (OrderExecutionType == OrderExecutionType.FiftyFifty &&
                    _lastOrderExecutionTypeInFiftyFiftyType == OrderExecutionType.Intersection &&
                    order.Price > minPrice)
                    ||
                    (OrderExecutionType == OrderExecutionType.FiftyFifty &&
                    _lastOrderExecutionTypeInFiftyFiftyType == OrderExecutionType.Touch &&
                    order.Price >= minPrice)
                    )
                {// execute / исполняем

                    decimal realPrice = order.Price;

                    if (realPrice > openPrice && order.IsStopOrProfit == false)
                    {
                        // if order is not quotation and put into the market / если заявка не котировачная и выставлена в рынок
                        realPrice = openPrice;
                    }
                    else if (order.IsStopOrProfit && order.Price > maxPrice)
                    {
                        realPrice = maxPrice;
                    }

                    int slippage = 0;

                    if (order.IsStopOrProfit && _slippageToStopOrder > 0)
                    {
                        slippage = _slippageToStopOrder;
                    }
                    else if (order.IsStopOrProfit == false && _slippageToSimpleOrder > 0)
                    {
                        slippage = _slippageToSimpleOrder;
                    }

                    if (realPrice > maxPrice)
                    {
                        realPrice = maxPrice;
                    }

                    ExecuteOnBoardOrder(order, realPrice, time, slippage);

                    for (int i = 0; i < OrdersActive.Count; i++)
                    {
                        if (OrdersActive[i].NumberUser == order.NumberUser)
                        {
                            OrdersActive.RemoveAt(i);
                            break;
                        }
                    }

                    if (OrderExecutionType == OrderExecutionType.FiftyFifty)
                    {
                        if (_lastOrderExecutionTypeInFiftyFiftyType == OrderExecutionType.Touch)
                        { _lastOrderExecutionTypeInFiftyFiftyType = OrderExecutionType.Intersection; }
                        else
                        { _lastOrderExecutionTypeInFiftyFiftyType = OrderExecutionType.Touch; }
                    }

                    return true;
                }
            }
            else if (order.Side == Side.Sell)
            {
                if ((OrderExecutionType == OrderExecutionType.Intersection && order.Price < maxPrice)
                    ||
                    (OrderExecutionType == OrderExecutionType.Touch && order.Price <= maxPrice)
                    ||
                    (OrderExecutionType == OrderExecutionType.FiftyFifty &&
                     _lastOrderExecutionTypeInFiftyFiftyType == OrderExecutionType.Intersection &&
                     order.Price < maxPrice)
                    ||
                    (OrderExecutionType == OrderExecutionType.FiftyFifty &&
                     _lastOrderExecutionTypeInFiftyFiftyType == OrderExecutionType.Touch &&
                     order.Price <= maxPrice)
                    )
                {
                    // execute / исполняем
                    decimal realPrice = order.Price;

                    if (realPrice < openPrice && order.IsStopOrProfit == false)
                    {
                        // if order is not quotation and put into the market / если заявка не котировачная и выставлена в рынок
                        realPrice = openPrice;
                    }
                    else if (order.IsStopOrProfit && order.Price < minPrice)
                    {
                        realPrice = minPrice;
                    }

                    int slippage = 0;
                    if (order.IsStopOrProfit && _slippageToStopOrder > 0)
                    {
                        slippage = _slippageToStopOrder;
                    }
                    else if (order.IsStopOrProfit == false && _slippageToSimpleOrder > 0)
                    {
                        slippage = _slippageToSimpleOrder;
                    }

                    if (realPrice < minPrice)
                    {
                        realPrice = minPrice;
                    }

                    ExecuteOnBoardOrder(order, realPrice, time, slippage);

                    for (int i = 0; i < OrdersActive.Count; i++)
                    {
                        if (OrdersActive[i].NumberUser == order.NumberUser)
                        {
                            OrdersActive.RemoveAt(i);
                            break;
                        }
                    }

                    if (OrderExecutionType == OrderExecutionType.FiftyFifty)
                    {
                        if (_lastOrderExecutionTypeInFiftyFiftyType == OrderExecutionType.Touch)
                        { _lastOrderExecutionTypeInFiftyFiftyType = OrderExecutionType.Intersection; }
                        else
                        { _lastOrderExecutionTypeInFiftyFiftyType = OrderExecutionType.Touch; }
                    }

                    return true;
                }
            }

            // order not filled. check if it's time to recall / ордер не `исполнился. проверяем, не пора ли отзывать


            if (order.OrderTypeTime == OrderTypeTime.Specified)
            {
                if (order.TimeCallBack.Add(order.LifeTime) <= ServerTime)
                {
                    CancelOnBoardOrder(order);
                    return true;
                }
            }
            return false;
        }

        // BUG-0478: mutates OrdersActive. Every call path (CheckOrders, worker loop and the
        // submission stop-fire) holds _ordersActiveLocker. New callers must lock around this call.
        private bool CheckOrdersInTickTest(Order order, Trade lastTrade, bool firstTime, bool isNewDay)
        {
            SecurityOptimizer security = _candleSeriesTesterActivate.Find(s => s.Security.Name == order.SecurityNameCode);

            if (security == null)
            {
                return false;
            }

            if (order.IsStopOrProfit)
            {
                if (lastTrade == null)
                {
                    // stop cannot trigger on a series without a single tick: silently wait for the first one
                    return false;
                }

                int slippage = 0;
                if (_slippageToStopOrder > 0)
                {
                    slippage = _slippageToStopOrder;
                }

                decimal realPrice = order.Price;

                if (isNewDay == true)
                {
                    realPrice = lastTrade.Price;
                }

                ExecuteOnBoardOrder(order, realPrice, lastTrade.Time, slippage);

                for (int i = 0; i < OrdersActive.Count; i++)
                {
                    if (OrdersActive[i].NumberUser == order.NumberUser)
                    {
                        OrdersActive.RemoveAt(i);
                        break;
                    }
                }

                return true;
            }

            if (order.TypeOrder == OrderPriceType.Market)
            {
                if (order.TimeCreate > lastTrade.Time)
                {
                    return false;
                }

                int slippage = 0;
                if (_slippageToSimpleOrder > 0)
                {
                    slippage = _slippageToSimpleOrder;
                }

                decimal realPrice = lastTrade.Price;

                ExecuteOnBoardOrder(order, realPrice, lastTrade.Time, slippage);

                for (int i = 0; i < OrdersActive.Count; i++)
                {
                    if (OrdersActive[i].NumberUser == order.NumberUser)
                    {
                        OrdersActive.RemoveAt(i);
                        break;
                    }
                }

                return true;
            }

            // check the order / проверяем, прошёл ли ордер
            if (order.Side == Side.Buy)
            {
                if ((OrderExecutionType == OrderExecutionType.Intersection && order.Price > lastTrade.Price)
                   ||
                   (OrderExecutionType == OrderExecutionType.Touch && order.Price >= lastTrade.Price)
                   ||
                   (OrderExecutionType == OrderExecutionType.FiftyFifty &&
                   _lastOrderExecutionTypeInFiftyFiftyType == OrderExecutionType.Intersection &&
                   order.Price > lastTrade.Price)
                   ||
                   (OrderExecutionType == OrderExecutionType.FiftyFifty &&
                   _lastOrderExecutionTypeInFiftyFiftyType == OrderExecutionType.Touch &&
                   order.Price >= lastTrade.Price)
                   )
                {// execute / исполняем
                    int slippage = 0;

                    if (order.IsStopOrProfit && _slippageToStopOrder > 0)
                    {
                        slippage = _slippageToStopOrder;
                    }
                    else if (order.IsStopOrProfit == false && _slippageToSimpleOrder > 0)
                    {
                        slippage = _slippageToSimpleOrder;
                    }

                    decimal realPrice = order.Price;

                    if (isNewDay == true)
                    {
                        realPrice = lastTrade.Price;
                    }

                    ExecuteOnBoardOrder(order, realPrice, lastTrade.Time, slippage);

                    for (int i = 0; i < OrdersActive.Count; i++)
                    {
                        if (OrdersActive[i].NumberUser == order.NumberUser)
                        {
                            OrdersActive.RemoveAt(i);
                            break;
                        }
                    }

                    if (OrderExecutionType == OrderExecutionType.FiftyFifty)
                    {
                        if (_lastOrderExecutionTypeInFiftyFiftyType == OrderExecutionType.Touch)
                        { _lastOrderExecutionTypeInFiftyFiftyType = OrderExecutionType.Intersection; }
                        else
                        { _lastOrderExecutionTypeInFiftyFiftyType = OrderExecutionType.Touch; }
                    }

                    return true;
                }
            }

            if (order.Side == Side.Sell)
            {
                if ((OrderExecutionType == OrderExecutionType.Intersection && order.Price < lastTrade.Price)
                   ||
                   (OrderExecutionType == OrderExecutionType.Touch && order.Price <= lastTrade.Price)
                   ||
                   (OrderExecutionType == OrderExecutionType.FiftyFifty &&
                   _lastOrderExecutionTypeInFiftyFiftyType == OrderExecutionType.Intersection &&
                   order.Price < lastTrade.Price)
                   ||
                   (OrderExecutionType == OrderExecutionType.FiftyFifty &&
                   _lastOrderExecutionTypeInFiftyFiftyType == OrderExecutionType.Touch &&
                   order.Price <= lastTrade.Price)
                   )
                {// execute / исполняем
                    int slippage = 0;

                    if (order.IsStopOrProfit && _slippageToStopOrder > 0)
                    {
                        slippage = _slippageToStopOrder;
                    }
                    else if (order.IsStopOrProfit == false && _slippageToSimpleOrder > 0)
                    {
                        slippage = _slippageToSimpleOrder;
                    }

                    decimal realPrice = order.Price;

                    if (isNewDay == true)
                    {
                        realPrice = lastTrade.Price;
                    }

                    ExecuteOnBoardOrder(order, realPrice, lastTrade.Time, slippage);

                    for (int i = 0; i < OrdersActive.Count; i++)
                    {
                        if (OrdersActive[i].NumberUser == order.NumberUser)
                        {
                            OrdersActive.RemoveAt(i);
                            break;
                        }
                    }

                    if (OrderExecutionType == OrderExecutionType.FiftyFifty)
                    {
                        if (_lastOrderExecutionTypeInFiftyFiftyType == OrderExecutionType.Touch)
                        { _lastOrderExecutionTypeInFiftyFiftyType = OrderExecutionType.Intersection; }
                        else
                        { _lastOrderExecutionTypeInFiftyFiftyType = OrderExecutionType.Touch; }
                    }

                    return true;
                }
            }

            // order is not executed. check if it's time to recall
            // ордер не исполнился. проверяем, не пора ли отзывать


            if (order.OrderTypeTime == OrderTypeTime.Specified)
            {
                if (order.TimeCallBack.Add(order.LifeTime) <= ServerTime)
                {
                    CancelOnBoardOrder(order);
                    return true;
                }
            }
            return false;
        }

        // BUG-0478: mutates OrdersActive. Every call path (CheckOrders, worker loop and the
        // submission stop-fire) holds _ordersActiveLocker. New callers must lock around this call.
        private bool CheckOrdersInMarketDepthTest(Order order, MarketDepth lastMarketDepth)
        {
            if (lastMarketDepth == null)
            {
                return false;
            }
            if ((lastMarketDepth.Asks == null || (lastMarketDepth.Asks != null && lastMarketDepth.Asks.Count == 0)) ||
                 (lastMarketDepth.Bids == null || (lastMarketDepth.Bids != null && lastMarketDepth.Bids.Count == 0)))
            {
                // BUG-0479: empty book side (limit up/down, auction) — silent wait, port of TesterServer.cs:1946 gate
                return false;
            }
            decimal sellBestPrice = lastMarketDepth.Asks[0].Price.ToDecimal();
            decimal buyBestPrice = lastMarketDepth.Bids[0].Price.ToDecimal();

            DateTime time = lastMarketDepth.Time;

            if (time <= order.TimeCallBack && !order.IsStopOrProfit)
            {
                // CanselOnBoardOrder(order);
                return false;
            }

            if (order.IsStopOrProfit)
            {
                int slippage = 0;
                if (_slippageToStopOrder > 0)
                {
                    slippage = _slippageToStopOrder;
                }

                decimal realPrice = order.Price;
                ExecuteOnBoardOrder(order, realPrice, time, slippage);

                for (int i = 0; i < OrdersActive.Count; i++)
                {
                    if (OrdersActive[i].NumberUser == order.NumberUser)
                    {
                        OrdersActive.RemoveAt(i);
                        break;
                    }
                }

                return true;
            }

            if (order.TypeOrder == OrderPriceType.Market)
            {
                if (order.TimeCreate >= lastMarketDepth.Time)
                {
                    return false;
                }

                decimal realPrice = 0;

                if (order.Side == Side.Buy)
                {
                    realPrice = sellBestPrice;
                }
                else //if(order.Side == Side.Sell)
                {
                    realPrice = buyBestPrice;
                }

                int slippage = 0;
                if (_slippageToSimpleOrder > 0)
                {
                    slippage = _slippageToSimpleOrder;
                }

                ExecuteOnBoardOrder(order, realPrice, lastMarketDepth.Time, slippage);

                for (int i = 0; i < OrdersActive.Count; i++)
                {
                    if (OrdersActive[i].NumberUser == order.NumberUser)
                    {
                        OrdersActive.RemoveAt(i);
                        break;
                    }
                }

                return true;
            }

            // check the order / проверяем, прошёл ли ордер
            if (order.Side == Side.Buy)
            {
                if ((OrderExecutionType == OrderExecutionType.Intersection && order.Price > buyBestPrice)
                   ||
                   (OrderExecutionType == OrderExecutionType.Touch && order.Price >= buyBestPrice)
                   ||
                   (OrderExecutionType == OrderExecutionType.FiftyFifty &&
                   _lastOrderExecutionTypeInFiftyFiftyType == OrderExecutionType.Intersection &&
                   order.Price > buyBestPrice)
                   ||
                   (OrderExecutionType == OrderExecutionType.FiftyFifty &&
                   _lastOrderExecutionTypeInFiftyFiftyType == OrderExecutionType.Touch &&
                   order.Price >= buyBestPrice)
                   )
                {
                    decimal realPrice = order.Price;

                    if (realPrice > sellBestPrice)
                    {
                        realPrice = sellBestPrice;
                    }

                    int slippage = 0;

                    if (order.IsStopOrProfit && _slippageToStopOrder > 0)
                    {
                        slippage = _slippageToStopOrder;
                    }
                    else if (order.IsStopOrProfit == false && _slippageToSimpleOrder > 0)
                    {
                        slippage = _slippageToSimpleOrder;
                    }

                    ExecuteOnBoardOrder(order, realPrice, time, slippage);

                    for (int i = 0; i < OrdersActive.Count; i++)
                    {
                        if (OrdersActive[i].NumberUser == order.NumberUser)
                        {
                            OrdersActive.RemoveAt(i);
                            break;
                        }
                    }

                    if (OrderExecutionType == OrderExecutionType.FiftyFifty)
                    {
                        if (_lastOrderExecutionTypeInFiftyFiftyType == OrderExecutionType.Touch)
                        { _lastOrderExecutionTypeInFiftyFiftyType = OrderExecutionType.Intersection; }
                        else
                        { _lastOrderExecutionTypeInFiftyFiftyType = OrderExecutionType.Touch; }
                    }
                    return true;
                }
            }

            if (order.Side == Side.Sell)
            {
                if ((OrderExecutionType == OrderExecutionType.Intersection && order.Price < sellBestPrice)
                    ||
                    (OrderExecutionType == OrderExecutionType.Touch && order.Price <= sellBestPrice)
                    ||
                    (OrderExecutionType == OrderExecutionType.FiftyFifty &&
                     _lastOrderExecutionTypeInFiftyFiftyType == OrderExecutionType.Intersection &&
                     order.Price < sellBestPrice)
                    ||
                    (OrderExecutionType == OrderExecutionType.FiftyFifty &&
                     _lastOrderExecutionTypeInFiftyFiftyType == OrderExecutionType.Touch &&
                     order.Price <= sellBestPrice)
                    )
                {
                    // execute
                    // исполняем
                    decimal realPrice = order.Price;

                    if (realPrice < buyBestPrice)
                    {
                        realPrice = buyBestPrice;
                    }

                    int slippage = 0;

                    if (order.IsStopOrProfit && _slippageToStopOrder > 0)
                    {
                        slippage = _slippageToStopOrder;
                    }
                    else if (order.IsStopOrProfit == false && _slippageToSimpleOrder > 0)
                    {
                        slippage = _slippageToSimpleOrder;
                    }

                    ExecuteOnBoardOrder(order, realPrice, time, slippage);

                    for (int i = 0; i < OrdersActive.Count; i++)
                    {
                        if (OrdersActive[i].NumberUser == order.NumberUser)
                        {
                            OrdersActive.RemoveAt(i);
                            break;
                        }
                    }

                    if (OrderExecutionType == OrderExecutionType.FiftyFifty)
                    {
                        if (_lastOrderExecutionTypeInFiftyFiftyType == OrderExecutionType.Touch)
                        { _lastOrderExecutionTypeInFiftyFiftyType = OrderExecutionType.Intersection; }
                        else
                        { _lastOrderExecutionTypeInFiftyFiftyType = OrderExecutionType.Touch; }
                    }
                    return true;
                }
            }
            // order didn't execute. check if it's time to recall
            // ордер не `исполнился. проверяем, не пора ли отзывать


            if (order.OrderTypeTime == OrderTypeTime.Specified)
            {
                if (order.TimeCallBack.Add(order.LifeTime) <= ServerTime)
                {
                    CancelOnBoardOrder(order);
                    return true;
                }
            }
            return false;
        }

        public OrderExecutionType OrderExecutionType
        {
            get { return _orderExecutionType; }
            set
            {
                _orderExecutionType = value;
            }
        }
        private OrderExecutionType _orderExecutionType;

        private OrderExecutionType _lastOrderExecutionTypeInFiftyFiftyType;

        private int _marketSlippageSteps;

        public int MarketSlippageSteps
        {
            get { return _marketSlippageSteps; }
            set
            {
                if (value < 0 || value == _marketSlippageSteps)
                {
                    return;
                }

                _marketSlippageSteps = value;
            }
        }

        public int SlippageToSimpleOrder
        {
            get { return _slippageToSimpleOrder; }
            set
            {
                _slippageToSimpleOrder = value;
            }
        }
        private int _slippageToSimpleOrder;

        public int SlippageToStopOrder
        {
            get { return _slippageToStopOrder; }
            set
            {
                _slippageToStopOrder = value;
            }
        }
        private int _slippageToStopOrder;

        #endregion

        #region Orders 2. Work with placing and cancellation of my orders

        private List<Order> OrdersActive;

        // BUG-0478: OrdersActive is shared between the test worker thread (CheckOrders, day-rollover
        // cancel storm) and foreign caller threads (ExecuteOrder / CancelOrder from non-gated user
        // strategy threads). Every access must hold this locker; Monitor is re-entrant by design.
        private object _ordersActiveLocker = new object();

        private int _iteratorNumbersOrders;

        private int _iteratorNumbersMyTrades;

        public void ExecuteOrder(Order order)
        {
            order.TimeCreate = ServerTime;

            if (order.PositionConditionType == OrderPositionConditionType.Open
                && OrderCanExecuteByNonTradePeriods(order) == false)
            {
                SendLogMessage("No trading period. Open order cancel", LogMessageType.System);
                FailedOperationOrder(order);
                return;
            }

            Order orderOnBoard;

            // BUG-0478: single lock region from the duplicate check through OrdersActive.Add, so
            // that the check -> Add window cannot be entered by a foreign thread with same NumberUser
            lock (_ordersActiveLocker)
            {
                if (OrdersActive.Count != 0)
                {
                    for (int i = 0; i < OrdersActive.Count; i++)
                    {
                        if (OrdersActive[i].NumberUser == order.NumberUser)
                        {
                            SendLogMessage(OsLocalization.Market.Message39, LogMessageType.Error);
                            FailedOperationOrder(order);
                            return;
                        }
                    }
                }

                if (ServerStatus == ServerConnectStatus.Disconnect)
                {
                    SendLogMessage(OsLocalization.Market.Message40, LogMessageType.Error);
                    FailedOperationOrder(order);
                    return;
                }

                if (order.Volume <= 0)
                {
                    SendLogMessage(OsLocalization.Market.Message42 + order.Volume, LogMessageType.Error);
                    FailedOperationOrder(order);
                    return;
                }

                if (string.IsNullOrWhiteSpace(order.PortfolioNumber))
                {
                    SendLogMessage(OsLocalization.Market.Message43, LogMessageType.Error);
                    FailedOperationOrder(order);
                    return;
                }

                if (string.IsNullOrWhiteSpace(order.SecurityNameCode))
                {
                    SendLogMessage(OsLocalization.Market.Message44, LogMessageType.Error);
                    FailedOperationOrder(order);
                    return;
                }

                orderOnBoard = new Order();
                orderOnBoard.NumberMarket = _iteratorNumbersOrders++.ToString();
                orderOnBoard.NumberUser = order.NumberUser;
                orderOnBoard.PortfolioNumber = order.PortfolioNumber;
                orderOnBoard.Price = order.Price;
                orderOnBoard.SecurityNameCode = order.SecurityNameCode;
                orderOnBoard.Side = order.Side;
                orderOnBoard.State = OrderStateType.Active;
                orderOnBoard.TimeCallBack = ServerTime;
                orderOnBoard.TimeCreate = ServerTime;
                orderOnBoard.TypeOrder = order.TypeOrder;
                orderOnBoard.Volume = order.Volume;
                orderOnBoard.Comment = order.Comment;
                orderOnBoard.LifeTime = order.LifeTime;
                orderOnBoard.IsStopOrProfit = order.IsStopOrProfit;
                orderOnBoard.TimeFrameInTester = order.TimeFrameInTester;
                orderOnBoard.PositionConditionType = order.PositionConditionType;
                orderOnBoard.OrderTypeTime = order.OrderTypeTime;

                OrdersActive.Add(orderOnBoard);
            }

            if (NewOrderIncomeEvent != null)
            {
                NewOrderIncomeEvent(orderOnBoard);
            }

            if (orderOnBoard.IsStopOrProfit)
            {
                if (_candleSeriesTesterActivate == null)
                {
                    return;
                }

                SecurityOptimizer security = GetMySecurity(order);

                // BUG-0475: no data series for this stop. CheckOrders skips null security forever
                // (:981), so the stop would stay a phantom Active on the board. Veto here: Fail is
                // terminal for the bot, same rejection path as the ExecuteOrder preamble (:1705-:1752).
                if (security == null)
                {
                    SendLogMessage("Stop order rejected. No test data series for security " + order.SecurityNameCode, LogMessageType.Error);
                    lock (_ordersActiveLocker)
                    {
                        OrdersActive.Remove(orderOnBoard);
                    }
                    FailedOperationOrder(order);
                    return;
                }
                if (security.DataType == SecurityTesterDataType.Candle)
                { // testing with using candles / прогон на свечках
                    // BUG-0478: the candle-test scans and mutates OrdersActive. Keep test + removal
                    // atomic against foreign-thread Execute/Cancel
                    bool executedOnSubmission;
                    lock (_ordersActiveLocker)
                    {
                        executedOnSubmission = CheckOrdersInCandleTest(orderOnBoard, security.LastCandle);

                        if (executedOnSubmission)
                        {
                            OrdersActive.Remove(orderOnBoard);
                        }
                    }
                }
                else if (security.DataType == SecurityTesterDataType.Tick)
                {
                    // the tick-test scans and mutates OrdersActive. Keep test + removal atomic under the lock
                    bool executedOnSubmission;
                    lock (_ordersActiveLocker)
                    {
                        executedOnSubmission = CheckOrdersInTickTest(orderOnBoard, security.LastTrade, true, security.IsNewDayTrade);

                        if (executedOnSubmission)
                        {
                            OrdersActive.Remove(orderOnBoard);
                        }
                    }
                }
            }
        }

        private SecurityOptimizer GetMySecurity(Order order)
        {
            SecurityOptimizer security = null;

            if (TypeTesterData == TesterDataType.Candle)
            {
                for (int i = 0; i < _candleSeriesTesterActivate.Count; i++)
                {
                    if (_candleSeriesTesterActivate[i].Security.Name == order.SecurityNameCode
                        && _candleSeriesTesterActivate[i].TimeFrame == order.TimeFrameInTester)
                    {
                        security = _candleSeriesTesterActivate[i];
                        break;
                    }
                }

                if (security == null)
                {
                    security =
                         _candleSeriesTesterActivate.Find(
                             tester =>
                                 tester.Security.Name == order.SecurityNameCode
                                 &&
                                 (tester.LastCandle != null
                                 || tester.LastTradeSeries != null
                                 || tester.LastMarketDepth != null));
                }
            }
            else
            {
                security =
                     _candleSeriesTesterActivate.Find(
                         tester =>
                             tester.Security.Name == order.SecurityNameCode
                             &&
                             (tester.LastCandle != null
                             || tester.LastTradeSeries != null
                             || tester.LastMarketDepth != null));
            }

            return security;
        }

        public void ChangeOrderPrice(Order order, decimal newPrice)
        {

        }

        public void CancelOrder(Order order)
        {
            if (ServerStatus == ServerConnectStatus.Disconnect)
            {
                SendLogMessage(OsLocalization.Market.Message45, LogMessageType.Error);
                FailedOperationOrder(order);
                return;
            }

            CancelOnBoardOrder(order);
        }

        public void CancelAllOrders()
        {

        }

        public event Action<Order> NewOrderIncomeEvent;

        public event Action<Order> CancelOrderFailEvent { add { } remove { } }

        #endregion

        #region Orders 3. Internal operations of the "exchange" on orders

        private void CancelOnBoardOrder(Order order)
        {
            Order orderToClose = null;

            // BUG-0478: lookup + removal atomic against the worker thread (see _ordersActiveLocker)
            lock (_ordersActiveLocker)
            {
                if (OrdersActive.Count != 0)
                {
                    for (int i = 0; i < OrdersActive.Count; i++)
                    {
                        if (OrdersActive[i].NumberUser == order.NumberUser)
                        {
                            orderToClose = OrdersActive[i];
                            // BUG-0478: first match wins, same idiom as the remove loop below
                            break;
                        }
                    }
                }

                if (orderToClose == null)
                {
                    SendLogMessage(OsLocalization.Market.Message46, LogMessageType.Error);
                    FailedOperationOrder(order);
                    return;
                }

                for (int i = 0; i < OrdersActive.Count; i++)
                {
                    if (OrdersActive[i].NumberUser == order.NumberUser)
                    {
                        OrdersActive.RemoveAt(i);
                        break;
                    }
                }
            }

            orderToClose.State = OrderStateType.Cancel;

            if (NewOrderIncomeEvent != null)
            {
                NewOrderIncomeEvent(orderToClose);
            }
        }

        private void FailedOperationOrder(Order order)
        {
            Order orderOnBoard = new Order();
            orderOnBoard.NumberMarket = _iteratorNumbersOrders++.ToString();
            orderOnBoard.NumberUser = order.NumberUser;
            orderOnBoard.PortfolioNumber = order.PortfolioNumber;
            orderOnBoard.Price = order.Price;
            orderOnBoard.SecurityNameCode = order.SecurityNameCode;
            orderOnBoard.Side = order.Side;
            orderOnBoard.State = OrderStateType.Fail;
            orderOnBoard.TimeCallBack = ServerTime;
            orderOnBoard.TimeCreate = order.TimeCreate;
            orderOnBoard.TypeOrder = order.TypeOrder;
            orderOnBoard.Volume = order.Volume;
            orderOnBoard.Comment = order.Comment;

            if (NewOrderIncomeEvent != null)
            {
                NewOrderIncomeEvent(orderOnBoard);
            }
        }

        private void ExecuteOnBoardOrder(Order order, decimal price, DateTime time, int slippage)
        {
            decimal realPrice = price;

            if (order.Volume == order.VolumeExecute ||
                order.State == OrderStateType.Done)
            {
                return;
            }


            if (slippage != 0)
            {
                if (order.Side == Side.Buy)
                {
                    Security mySecurity = GetSecurityForName(order.SecurityNameCode, "");

                    if (mySecurity != null && mySecurity.PriceStep != 0)
                    {
                        realPrice += mySecurity.PriceStep * slippage;
                    }
                }

                if (order.Side == Side.Sell)
                {
                    Security mySecurity = GetSecurityForName(order.SecurityNameCode, "");

                    if (mySecurity != null && mySecurity.PriceStep != 0)
                    {
                        realPrice -= mySecurity.PriceStep * slippage;
                    }
                }
            }

            if (order.PositionConditionType == OrderPositionConditionType.Open)
            {
                Security minNotionalSecurity = GetSecurityForName(order.SecurityNameCode, "");
                if (minNotionalSecurity != null && !minNotionalSecurity.MeetsMinNotional(realPrice, order.Volume))
                {
                    CancelOnBoardOrder(order);
                    return;
                }
            }

            MyTrade trade = new MyTrade();
            trade.NumberOrderParent = order.NumberMarket;
            trade.NumberTrade = _iteratorNumbersMyTrades++.ToString();
            trade.SecurityNameCode = order.SecurityNameCode;
            trade.Volume = order.Volume;
            trade.Time = time;
            trade.Price = realPrice;
            trade.Side = order.Side;

            MyTradesIncome(trade);

            order.State = OrderStateType.Done;
            order.Price = realPrice;

            if (NewOrderIncomeEvent != null)
            {
                NewOrderIncomeEvent(order);
            }
        }

        #endregion

        #region My trades

        private void MyTradesIncome(MyTrade trade)
        {
            if (_myTrades == null)
            {
                _myTrades = new List<MyTrade>();
            }

            _myTrades.Add(trade);

            if (NewMyTradeEvent != null)
            {
                NewMyTradeEvent(trade);
            }
        }

        public List<MyTrade> MyTrades
        {
            get { return _myTrades; }
        }
        private List<MyTrade> _myTrades;

        public event Action<MyTrade> NewMyTradeEvent;

        #endregion

        #region Clearing system 

        public List<OrderClearing> ClearingTimes = new List<OrderClearing>();

        private DateTime _lastCheckSessionOrdersTime;

        private DateTime _lastCheckDayOrdersTime;

        private void CheckRejectOrdersOnClearing(List<Order> orders, DateTime timeOnMarket)
        {
            if (orders.Count == 0)
            {
                return;
            }

            List<Order> dayLifeOrders = new List<Order>();

            for (int i = 0; i < orders.Count; i++)
            {
                if (orders[i].OrderTypeTime == OrderTypeTime.Day)
                {
                    dayLifeOrders.Add(orders[i]);
                }
            }

            if (ClearingTimes != null
                && ClearingTimes.Count != 0)
            {
                CheckOrderBySessionLife(dayLifeOrders, timeOnMarket);
            }
            else
            {
                CheckOrderByDayLife(dayLifeOrders, timeOnMarket);
            }
        }

        private void CheckOrderBySessionLife(List<Order> orders, DateTime timeOnMarket)
        {
            if (ClearingTimes.Count == 0
                || orders.Count == 0)
            {
                _lastCheckSessionOrdersTime = timeOnMarket;
                return;
            }

            for (int i = 0; i < ClearingTimes.Count; i++)
            {
                if (ClearingTimes[i].IsOn == false)
                {
                    continue;
                }

                if (_lastCheckSessionOrdersTime.TimeOfDay < ClearingTimes[i].Time.TimeOfDay
                    &&
                    timeOnMarket.TimeOfDay >= ClearingTimes[i].Time.TimeOfDay)
                {
                    Order[] ordersToCancel = orders.ToArray();

                    for (int j = 0; j < ordersToCancel.Length; j++)
                    {
                        CancelOnBoardOrder(ordersToCancel[j]);
                    }

                    _lastCheckSessionOrdersTime = timeOnMarket;
                    return;
                }
            }

            _lastCheckSessionOrdersTime = timeOnMarket;
        }

        private void CheckOrderByDayLife(List<Order> orders, DateTime timeOnMarket)
        {
            if (orders.Count == 0)
            {
                _lastCheckDayOrdersTime = timeOnMarket;
                return;
            }

            if (_lastCheckDayOrdersTime == DateTime.MinValue)
            {
                _lastCheckDayOrdersTime = timeOnMarket;
                return;
            }

            if (_lastCheckDayOrdersTime.Date != timeOnMarket.Date)
            {
                Order[] ordersToCancel = orders.ToArray();

                for (int j = 0; j < ordersToCancel.Length; j++)
                {
                    CancelOnBoardOrder(ordersToCancel[j]);
                }

                _lastCheckDayOrdersTime = timeOnMarket;
                return;
            }

            _lastCheckDayOrdersTime = timeOnMarket;
        }

        #endregion

        #region Non-trade periods

        public List<NonTradePeriod> NonTradePeriods = new List<NonTradePeriod>();

        public bool OrderCanExecuteByNonTradePeriods(Order order)
        {
            if (NonTradePeriods == null
                || NonTradePeriods.Count == 0)
            {
                return true;
            }

            for (int i = 0; i < NonTradePeriods.Count; i++)
            {
                if (NonTradePeriods[i].IsOn == false)
                {
                    continue;
                }

                DateTime timeStart = NonTradePeriods[i].DateStart;
                DateTime timeEnd = NonTradePeriods[i].DateEnd;

                if (order.TimeCreate > timeStart
                    && order.TimeCreate < timeEnd)
                {
                    return false;
                }
            }

            return true;
        }

        #endregion

        #region Profits and losses of exchange

        public List<decimal> ProfitArray = new List<decimal>();

        public void AddProfit(decimal profit)
        {
            Portfolios[0].ValueCurrent += profit;
            ProfitArray.Add(Portfolios[0].ValueCurrent);

            if (NewCurrentValue != null)
            {
                NewCurrentValue(Portfolios[0].ValueCurrent);
            }
        }

        public event Action<decimal> NewCurrentValue;

        #endregion

        #region Portfolios and positions on the exchange

        public List<Portfolio> Portfolios { get; set; }

        private void CreatePortfolio(decimal startValue)
        {
            Portfolio portfolio = new Portfolio();
            portfolio.Number = "GodMode";
            portfolio.ValueBegin = startValue;
            portfolio.ValueBlocked = 0;
            portfolio.ValueCurrent = startValue;
            portfolio.ServerUniqueName = ServerNameAndPrefix;

            if (Portfolios == null)
            {
                Portfolios = new List<Portfolio>();
            }
            Portfolios.Add(portfolio);
        }

        public Portfolio GetPortfolioForName(string name)
        {
            return Portfolios[0];
        }

        public event Action<List<Portfolio>> PortfoliosChangeEvent { add { } remove { } }

        #endregion

        #region Securities

        public List<Security> Securities
        {
            get
            {
                return _securities;
            }
        }

        private List<Security> _securities = new List<Security>();

        // Key is security plus time frame so a failure on one time frame cannot release another one
        private readonly HashSet<string> _noDataSecurities = new HashSet<string>();

        private readonly object _noDataLocker = new object();

        public void RegisterNoDataSecurity(string securityName, TimeFrame timeFrame)
        {
            if (string.IsNullOrEmpty(securityName))
            {
                return;
            }

            lock (_noDataLocker)
            {
                _noDataSecurities.Add(securityName + "|" + timeFrame);
            }
        }

        public bool IsNoDataSecurity(string securityName, TimeFrame timeFrame)
        {
            if (string.IsNullOrEmpty(securityName))
            {
                return false;
            }

            lock (_noDataLocker)
            {
                return _noDataSecurities.Contains(securityName + "|" + timeFrame);
            }
        }

        // Pre-build screener sub-tabs carry no time frame, so their configured names match the registry by name
        public bool IsNoDataSecurityAnyTimeFrame(string securityName)
        {
            if (string.IsNullOrEmpty(securityName))
            {
                return false;
            }

            string prefix = securityName + "|";

            lock (_noDataLocker)
            {
                foreach (string key in _noDataSecurities)
                {
                    if (key.StartsWith(prefix, StringComparison.Ordinal))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public int NoDataSecuritiesCount
        {
            get
            {
                lock (_noDataLocker)
                {
                    return _noDataSecurities.Count;
                }
            }
        }

        public int RegisteredSecuritiesCount
        {
            // No locker covers all _securities writers; the List.Count read is atomic and best-effort by design
            get { return _securities == null ? 0 : _securities.Count; }
        }

        public Security GetSecurityForName(string securityName, string securityClass)
        {
            if (_securities == null)
            {
                return null;
            }

            for (int i = 0; i < _securities.Count; i++)
            {
                if (_securities[i].Name == securityName)
                {
                    return _securities[i];
                }
            }

            return null;

            //return _securities.Find(security => security.Name == name);
        }

        private void _candleManager_CandleUpdateEvent(CandleSeries series)
        {
            // write last tick time in the server time / перегружаем последним временем тика время сервера
            ServerTime = series.CandlesAll[series.CandlesAll.Count - 1].TimeStart;

            if (NewCandleIncomeEvent != null)
            {
                NewCandleIncomeEvent(series);
            }
        }

        public event Action<List<Security>> SecuritiesChangeEvent { add { } remove { } }

        public void ShowSecuritiesDialog()
        {
            SecuritiesUi ui = new SecuritiesUi(this);
            ui.ShowDialog();
        }

        #endregion

        #region Subscribe securities to robots

        private List<SecurityOptimizer> _candleSeriesTesterActivate;

        /// <summary>
        /// Активные серии прогона. Getter как тестовый seam (юнит H03 добавляет серии);
        /// свойства не вводит — список мутируется штатными путями этого класса.
        /// </summary>
        public List<SecurityOptimizer> CandleSeriesTesterActivate
        {
            get { return _candleSeriesTesterActivate; }
        }

        private CandleManager _candleManager;

        private object _starterLocker = new object();

        public CandleSeries StartThisSecurity(string securityName, TimeFrameBuilder timeFrameBuilder, string securityClass)
        {
            lock (_starterLocker)
            {
                if (_cleared)
                {
                    return null;
                }

                if (securityName == "")
                {
                    return null;
                }
                // need to start the server if it is still disabled / надо запустить сервер если он ещё отключен
                if (ServerStatus != ServerConnectStatus.Connect)
                {
                    return null;
                }

                if (_securities == null)
                {
                    return null;
                }

                Security security = null;

                for (int i = 0; i < _securities.Count; i++)
                {
                    if (_securities[i].Name == securityName)
                    {
                        security = _securities[i];
                        break;
                    }
                }

                if (security == null)
                {
                    for (int i = 0; i < _securities.Count; i++)
                    {
                        if (TesterServer.SecurityNamesMatch(securityName, _securities[i].Name))
                        {
                            security = _securities[i];
                            break;
                        }
                    }
                }

                if (security == null)
                {
                    return null;
                }

                // find security / находим бумагу

                if (TypeTesterData == TesterDataType.MarketDepthAllCandleState ||
                    TypeTesterData == TesterDataType.MarketDepthOnlyReadyCandle)
                {
                    timeFrameBuilder.CandleMarketDataType = CandleMarketDataType.MarketDepth;
                }

                if (TypeTesterData == TesterDataType.TickAllCandleState ||
                    TypeTesterData == TesterDataType.TickOnlyReadyCandle)
                {
                    timeFrameBuilder.CandleMarketDataType = CandleMarketDataType.Tick;
                }

                CandleSeries series = new CandleSeries(timeFrameBuilder, security, StartProgram.IsOsOptimizer);

                if (_candleManager != null)
                {
                    _candleManager.StartSeries(series);
                }

                SendLogMessage(OsLocalization.Market.Message14 + series.Security.Name +
                               OsLocalization.Market.Message15 + series.TimeFrame +
                               OsLocalization.Market.Message16, LogMessageType.System);

                return series;
            }
        }

        public List<Candle> GetCandleDataToSecurity(string securityName, string securityClass, TimeFrameBuilder timeFrameBuilder,
            DateTime startTime, DateTime endTime, DateTime actualTime, bool needToUpdate)
        {
            return null;
        }

        public List<Trade> GetTickDataToSecurity(string securityName, string securityClass,
            DateTime startTime, DateTime endTime, DateTime actualTime, bool needToUpdete)
        {
            return null;
        }

        private TimeSpan GetTimeFremeInSpan(TimeFrame frame)
        {
            TimeSpan result = new TimeSpan(0, 0, 1, 0);

            if (frame == TimeFrame.Day)
            {
                result = new TimeSpan(1, 0, 0, 0);
            }
            if (frame == TimeFrame.Hour1)
            {
                result = new TimeSpan(0, 1, 0, 0);
            }
            if (frame == TimeFrame.Hour2)
            {
                result = new TimeSpan(0, 2, 0, 0);
            }
            if (frame == TimeFrame.Hour4)
            {
                result = new TimeSpan(0, 4, 0, 0);
            }
            if (frame == TimeFrame.Min1)
            {
                result = new TimeSpan(0, 0, 1, 0);
            }
            if (frame == TimeFrame.Min10)
            {
                result = new TimeSpan(0, 0, 10, 0);
            }
            if (frame == TimeFrame.Min15)
            {
                result = new TimeSpan(0, 0, 15, 0);
            }
            if (frame == TimeFrame.Min2)
            {
                result = new TimeSpan(0, 0, 2, 0);
            }
            if (frame == TimeFrame.Min20)
            {
                result = new TimeSpan(0, 0, 20, 0);
            }
            if (frame == TimeFrame.Min30)
            {
                result = new TimeSpan(0, 0, 30, 0);
            }
            if (frame == TimeFrame.Min5)
            {
                result = new TimeSpan(0, 0, 5, 0);
            }
            if (frame == TimeFrame.Sec1)
            {
                result = new TimeSpan(0, 0, 0, 1);
            }
            if (frame == TimeFrame.Sec10)
            {
                result = new TimeSpan(0, 0, 0, 10);
            }
            if (frame == TimeFrame.Sec15)
            {
                result = new TimeSpan(0, 0, 0, 15);
            }
            if (frame == TimeFrame.Sec2)
            {
                result = new TimeSpan(0, 0, 0, 2);
            }
            if (frame == TimeFrame.Sec20)
            {
                result = new TimeSpan(0, 0, 0, 20);
            }
            if (frame == TimeFrame.Sec30)
            {
                result = new TimeSpan(0, 0, 0, 30);
            }
            if (frame == TimeFrame.Sec5)
            {
                result = new TimeSpan(0, 0, 0, 5);
            }

            return result;
        }

        public void StopThisSecurity(CandleSeries series)
        {
            if (series != null && _candleManager != null)
            {
                _candleManager.StopSeries(series);
            }
        }

        public bool SubscribeNews()
        {
            return false;
        }

        public event Action<OptionMarketData> NewAdditionalMarketDataEvent { add { } remove { } }

        public event Action<News> NewsEvent { add { } remove { } }

        public event Action NeedToReconnectEvent { add { } remove { } }

        #endregion

        #region Candles

        private void TesterServer_NewCandleEvent(Candle candle, string nameSecurity, TimeSpan timeFrame, int currentCandleCount, int allCandleCount)
        {
            ServerTime = candle.TimeStart;

            _timeLastCandle = candle.TimeStart;

            if (_dataIsActive == false)
            {
                _dataIsActive = true;
            }

            if (NewBidAskIncomeEvent != null)
            {
                NewBidAskIncomeEvent((decimal)candle.Close, (decimal)candle.Close, GetSecurityForName(nameSecurity, ""));
            }

            _candleManager.SetNewCandleInSeries(candle, nameSecurity, timeFrame);

            if (TestingProgressChangeEvent != null && _lastTimeCountChange.AddMilliseconds(300) < DateTime.Now)
            {
                _lastTimeCountChange = DateTime.Now;
                TestingProgressChangeEvent(currentCandleCount, allCandleCount, NumberServer);
            }
        }

        public List<Candle> GetLastCandleHistory(Security security, TimeFrameBuilder timeFrameBuilder, int candleCount)
        {
            return null;
        }

        private DateTime _lastTimeCountChange;

        public event Action<CandleSeries> NewCandleIncomeEvent;

        #endregion

        #region Market depth 

        private void TesterServer_NewMarketDepthEvent(MarketDepth marketDepth, int lastCount, int maxCount)
        {
            if (_dataIsActive == false)
            {
                _dataIsActive = true;
            }

            if (NewMarketDepthEvent != null)
            {
                NewMarketDepthEvent(marketDepth);
            }

            if (TestingProgressChangeEvent != null && _lastTimeCountChange.AddMilliseconds(300) < DateTime.Now)
            {
                _lastTimeCountChange = DateTime.Now;
                TestingProgressChangeEvent(lastCount, maxCount, NumberServer);
            }
        }

        public event Action<decimal, decimal, Security> NewBidAskIncomeEvent;

        public event Action<MarketDepth> NewMarketDepthEvent;

        #endregion

        #region All trades table

        private void TesterServer_NewTradesEvent(List<Trade> tradesNew, int lastCount, int maxCount)
        {
            if (_dataIsActive == false)
            {
                _dataIsActive = true;
            }

            if (tradesNew.Count == 0)
            {
                return;
            }

            if (tradesNew.Count == 0)
            {
                return;
            }

            ServerTime = tradesNew[tradesNew.Count - 1].Time;

            if (NewTradeEvent != null)
            {
                for (int i = 0; i < tradesNew.Count; i++)
                {
                    Trade trade = tradesNew[i];

                    if(trade == null)
                    {
                        continue;
                    }

                    NewTradeEvent?.Invoke(trade);
                }
            }

            if (maxCount != 0 && TestingProgressChangeEvent != null && _lastTimeCountChange.AddMilliseconds(300) < DateTime.Now)
            {
                _lastTimeCountChange = DateTime.Now;
                TestingProgressChangeEvent(lastCount, maxCount, NumberServer);
            }

            if (NewBidAskIncomeEvent != null)
            {
                NewBidAskIncomeEvent((decimal)tradesNew[tradesNew.Count - 1].Price, (decimal)tradesNew[tradesNew.Count - 1].Price, GetSecurityForName(tradesNew[tradesNew.Count - 1].SecurityNameCode, ""));
            }
        }

        private void TesterServer_NeedToCheckOrders()
        {
            CheckOrders();
        }

        public List<Trade> GetAllTradesToSecurity(Security security)
        {
            return null;
        }

        public List<Trade>[] AllTrades
        {
            get
            {
                return null;
            }
        }

        public event Action<Trade> NewTradeEvent;

        #endregion

        #region Dividends

        public BotPanel MyRobot;

        public List<DividendInfo> DividendPayments { get; private set; }

        public event Action DividendPaymentsChangedEvent;

        private HashSet<string> _processedDividendKeys;

        private List<PendingDividendPayment> _pendingDividendPayments;

        private const int DividendsPaymentDelayDays = 7;

        private DateTime _lastCheckDividendDay;

        private void CheckDividends(DateTime currentServerTime)
        {
            try
            {
                if (_dividendsIsOn == false)
                {
                    return;
                }

                if (MyRobot == null)
                {
                    return;
                }

                if (_lastCheckDividendDay.Date == currentServerTime.Date)
                {
                    return;
                }

                _lastCheckDividendDay = currentServerTime;

                ProcessPendingDividendPayments(currentServerTime);

                List<BotTabSimple> tabs = GetAllBotTabs(MyRobot);
                Dictionary<string, WikiDividendRecord> tickerDividendRecordCache = new Dictionary<string, WikiDividendRecord>();

                for (int i = 0; tabs != null && i < tabs.Count; i++)
                {
                    BotTabSimple tab = tabs[i];

                    if (tab == null
                        || tab.Security == null
                        || tab.Portfolio == null
                        || tab.GetJournal() == null)
                    {
                        continue;
                    }

                    List<Position> positions = tab.PositionsOpenAll;

                    for (int i2 = 0; positions != null && i2 < positions.Count; i2++)
                    {
                        Position position = positions[i2];

                        if (position == null
                            || position.State != PositionStateType.Open
                            || string.IsNullOrWhiteSpace(position.SecurityName))
                        {
                            continue;
                        }

                        string ticker = position.SecurityName;

                        if (!tickerDividendRecordCache.TryGetValue(ticker, out WikiDividendRecord dividendRecord))
                        {
                            WikiDividendPast dividendPast = WikiMaster.GetDividendsPast(ticker, currentServerTime);
                            dividendRecord = dividendPast?.past;
                            tickerDividendRecordCache[ticker] = dividendRecord;
                        }

                        if (dividendRecord == null
                            || string.IsNullOrWhiteSpace(dividendRecord.registry_close_date))
                        {
                            continue;
                        }

                        if (!DateTime.TryParseExact(dividendRecord.registry_close_date, "dd.MM.yyyy",
                            CultureInfo, DateTimeStyles.None, out DateTime registryDate))
                        {
                            continue;
                        }

                        DateTime exDivDate = registryDate;

                        if (currentServerTime.Date <= exDivDate)
                        {
                            continue;
                        }

                        if (position.TimeOpen.Date > exDivDate)
                        {
                            continue;
                        }

                        string key = $"{MyRobot.NameStrategyUniq}_{tab.TabName}_{position.Number}_{ticker}_{registryDate:dd.MM.yyyy}";

                        if (_processedDividendKeys.Contains(key))
                        {
                            continue;
                        }

                        decimal dividendSum = ProcessDividendForPosition(MyRobot, tab, position, dividendRecord, currentServerTime);
                        _processedDividendKeys.Add(key);

                        if (dividendSum != 0)
                        {
                            _pendingDividendPayments.Add(new PendingDividendPayment
                            {
                                Ticker = ticker,
                                BotName = MyRobot.NameStrategyUniq,
                                RegistryCloseDate = exDivDate,
                                PositionCreateDate = currentServerTime,
                                ExpectedPaymentDate = exDivDate.AddDays(DividendsPaymentDelayDays),
                                Volume = position.OpenVolume,
                                Sum = dividendSum,
                                DividendRecord = dividendRecord
                            });
                        }
                    }
                }
            }
            catch (Exception error)
            {
                SendLogMessage($"CheckDividends error: {error}", LogMessageType.Error);
            }
        }

        private List<BotTabSimple> GetAllBotTabs(BotPanel bot)
        {
            List<BotTabSimple> result = new List<BotTabSimple>();

            try
            {
                if (bot.TabsSimple != null)
                {
                    result.AddRange(bot.TabsSimple);
                }

                if (bot.TabsScreener != null)
                {
                    for (int i = 0; i < bot.TabsScreener.Count; i++)
                    {
                        BotTabScreener screener = bot.TabsScreener[i];

                        if (screener != null && screener.Tabs != null)
                        {
                            result.AddRange(screener.Tabs);
                        }
                    }
                }

                if (bot.TabsPair != null)
                {
                    for (int i = 0; i < bot.TabsPair.Count; i++)
                    {
                        BotTabPair pairTab = bot.TabsPair[i];

                        if (pairTab?.Pairs == null)
                        {
                            continue;
                        }

                        for (int i2 = 0; i2 < pairTab.Pairs.Count; i2++)
                        {
                            PairToTrade pair = pairTab.Pairs[i2];

                            if (pair?.Tab1 != null)
                            {
                                result.Add(pair.Tab1);
                            }

                            if (pair?.Tab2 != null)
                            {
                                result.Add(pair.Tab2);
                            }
                        }
                    }
                }
            }
            catch (Exception error)
            {
                SendLogMessage($"GetAllBotTabs error: {error}", LogMessageType.Error);
            }

            return result;
        }

        private decimal ProcessDividendForPosition(BotPanel bot, BotTabSimple tab, Position position,
            WikiDividendRecord dividendRecord, DateTime currentServerTime)
        {
            try
            {
                string ticker = position.SecurityName;

                if (string.IsNullOrWhiteSpace(ticker)
                    || dividendRecord == null)
                {
                    return 0m;
                }

                decimal currentPrice = tab.PriceBestAsk;

                if (currentPrice == 0)
                {
                    List<Candle> candles = tab.CandlesAll;

                    if (candles != null && candles.Count > 0)
                    {
                        currentPrice = candles[candles.Count - 1].Close;
                    }
                }

                if (currentPrice == 0)
                {
                    return 0m;
                }

                decimal baseVolume = position.OpenVolume;

                if (baseVolume == 0)
                {
                    return 0m;
                }

                decimal yield = dividendRecord.dividend_yield;

                if (yield == 0)
                {
                    return 0m;
                }

                decimal yieldAfterTax = Math.Round(yield * 0.87m, 6);

                decimal syntheticVolume = baseVolume;

                if (syntheticVolume == 0)
                {
                    return 0m;
                }

                CreateDividendPosition(bot, tab, position, currentPrice, syntheticVolume, yieldAfterTax, currentServerTime);

                decimal dividendSum = Math.Round(baseVolume * currentPrice * yieldAfterTax / 100, 2);

                if (position.Direction == Side.Sell)
                {// short pays the dividend: the sum goes to the cash leg with a minus
                    dividendSum = -dividendSum;
                }

                return dividendSum;
            }
            catch (Exception error)
            {
                SendLogMessage($"ProcessDividendForPosition error for {position.SecurityName}: {error}", LogMessageType.Error);
                return 0m;
            }
        }

        private void ProcessPendingDividendPayments(DateTime currentServerTime)
        {
            try
            {
                for (int i = _pendingDividendPayments.Count - 1; i >= 0; i--)
                {
                    PendingDividendPayment pending = _pendingDividendPayments[i];

                    if (currentServerTime.Date >= pending.ExpectedPaymentDate)
                    {
                        AddDividendToPortfolio(pending, currentServerTime);
                        _pendingDividendPayments.RemoveAt(i);
                    }
                }
            }
            catch (Exception error)
            {
                SendLogMessage($"ProcessPendingDividendPayments error: {error}", LogMessageType.Error);
            }
        }

        private void AddDividendToPortfolio(PendingDividendPayment pending, DateTime currentServerTime)
        {
            try
            {
                this.AddProfit(pending.Sum);

                lock (DividendPayments)
                {
                    DividendPayments.Add(new DividendInfo
                    {
                        PaymentDate = currentServerTime,
                        PositionCreateDate = pending.PositionCreateDate,
                        SecurityName = pending.Ticker,
                        BotName = pending.BotName,
                        Volume = pending.Volume,
                        Sum = pending.Sum
                    });
                }

                DividendPaymentsChangedEvent?.Invoke();
            }
            catch (Exception error)
            {
                SendLogMessage($"AddDividendToPortfolio error for {pending.Ticker}: {error}", LogMessageType.Error);
            }
        }

        private void CreateDividendPosition(BotPanel bot, BotTabSimple tab, Position position,
            decimal currentPrice, decimal syntheticVolume, decimal yield, DateTime currentServerTime)
        {
            try
            {
                string ticker = position.SecurityName;
                string syntheticSecurityName = ticker + "_divs";

                Security syntheticSecurity = new Security();
                syntheticSecurity.Name = syntheticSecurityName;
                syntheticSecurity.NameClass = tab.Security.NameClass;
                syntheticSecurity.Lot = tab.Security.Lot;
                syntheticSecurity.PriceStep = tab.Security.PriceStep;
                syntheticSecurity.PriceStepCost = tab.Security.PriceStepCost;
                syntheticSecurity.MarginBuy = tab.Security.MarginBuy;
                syntheticSecurity.MarginSell = tab.Security.MarginSell;

                Portfolio portfolio = tab.Portfolio;
                BotManualControl manualPositionSupport = tab.ManualPositionSupport;
                Journal.Journal journal = tab.GetJournal();
                // Tab deleted in parallel: the gate stands above CreatePosition to leave no half-made dividend position
                if (journal == null)
                {
                    SendLogMessage($"CreateDividendPosition for {position.SecurityName}: journal is deleted. Dividend skipped", LogMessageType.Error);
                    return;
                }

                PositionCreator dealCreator = new PositionCreator();
                OrderTypeTime orderTypeTime = manualPositionSupport.OrderTypeTime;
                bool makerOnly = manualPositionSupport.LimitsMakerOnly;
                TimeSpan timeLife = manualPositionSupport.SecondToOpen;

                decimal openPrice = currentPrice;
                decimal closePrice = Math.Round(currentPrice * (1 + yield / 100), 6);
                Side side = position.Direction;

                Position newDeal = dealCreator.CreatePosition(
                    bot.NameStrategyUniq, side, openPrice, syntheticVolume,
                    OrderPriceType.Limit, timeLife,
                    syntheticSecurity, portfolio, StartProgram.IsOsOptimizer,
                    orderTypeTime, makerOnly);

                Order closeOrder;

                newDeal.NameBotClass = bot.GetNameStrategyType();
                newDeal.SecurityName = syntheticSecurityName;

                journal.SetNewDeal(newDeal);

                tab.OrderFakeExecute(newDeal.OpenOrders[0], currentServerTime);

                Position dividendPosition = tab.PositionsLast;

                if (dividendPosition == null)
                {
                    return;
                }

                closeOrder = dealCreator.CreateCloseOrderForDeal(
                    syntheticSecurity, dividendPosition, closePrice,
                    OrderPriceType.Limit, timeLife,
                    StartProgram.IsOsOptimizer, orderTypeTime,
                    portfolio.ServerUniqueName, makerOnly);

                if (closeOrder == null)
                {
                    return;
                }

                closeOrder.PortfolioNumber = portfolio.Number;
                dividendPosition.AddNewCloseOrder(closeOrder);

                tab.OrderFakeExecute(closeOrder, currentServerTime);
            }
            catch (Exception error)
            {
                SendLogMessage($"CreateDividendPosition error for {position.SecurityName}: {error}", LogMessageType.Error);
            }
        }

        #endregion

        #region Funding

        public event Action FundingRecordsChangedEvent;

        public List<OsEngine.Market.FundingLayer.Shared.FundingAccrualRecord> GetFundingRecordsSnapshot()
        {
            if (_fundingAccrual == null)
            {
                return new List<OsEngine.Market.FundingLayer.Shared.FundingAccrualRecord>();
            }

            return _fundingAccrual.GetRecordsSnapshot();
        }

        private void _fundingAccrual_RecordsChangedEvent()
        {
            if (FundingRecordsChangedEvent != null)
            {
                FundingRecordsChangedEvent();
            }
        }

        private void CheckFunding(DateTime currentServerTime)
        {
            try
            {
                if (_fundingAccrual == null)
                {
                    return;
                }

                if (MyRobot == null)
                {
                    return;
                }

                _fundingAccrual.Process(currentServerTime, new List<BotPanel> { MyRobot }, AddProfit);
            }
            catch (Exception error)
            {
                SendLogMessage("CheckFunding error: " + error, LogMessageType.Error);
            }
        }

        #endregion

        #region Margin and taxes

        private string _marginRegime;

        private bool _taxesIsOn;

        private DateTime _lastCheckMarginDay;

        private int _lastTaxYear;

        private const string _commodityFuturesPrefixes = "GD,SV,BR,NG,PT,PD";

        private void CheckMarginAndTaxes(DateTime currentServerTime)
        {
            try
            {
                if (_lastCheckMarginDay.Date != currentServerTime.Date)
                {
                    DateTime dayToProcess = _lastCheckMarginDay;
                    _lastCheckMarginDay = currentServerTime;

                    if (dayToProcess != DateTime.MinValue)
                    {
                        CheckMargin(dayToProcess);
                    }
                }

                if (_lastTaxYear == 0)
                {
                    _lastTaxYear = currentServerTime.Year;
                }
                else if (currentServerTime.Year > _lastTaxYear)
                {
                    int yearToProcess = _lastTaxYear;
                    _lastTaxYear = currentServerTime.Year;

                    CheckTaxes(yearToProcess);
                }
            }
            catch (Exception error)
            {
                SendLogMessage($"CheckMarginAndTaxes error: {error}", LogMessageType.Error);
            }
        }

        private void CheckMargin(DateTime dayToProcess)
        {
            try
            {
                if (_marginRegime == "Off")
                {
                    return;
                }

                if (MyRobot == null
                    || MyRobot.OnOffEventsInTabs == false)
                {
                    return;
                }

                List<Journal.Journal> journals = MyRobot.GetJournals();

                if (journals == null)
                {
                    return;
                }

                decimal volumeLong = 0;
                decimal volumeShort = 0;
                decimal deposit = 0;
                DateTime timeDeposit = DateTime.MinValue;

                for (int j = 0; j < journals.Count; j++)
                {
                    List<Position> openPositions = journals[j].OpenPositions;

                    for (int p = 0; p < openPositions.Count; p++)
                    {
                        Position position = openPositions[p];

                        Security security = null;

                        if (Securities != null)
                        {
                            security = Securities.Find(s => s.Name == position.SecurityName);
                        }

                        bool isFutures = security != null && security.SecurityType == SecurityType.Futures;
                        decimal marginRate = isFutures ? 0.2m : 1m;

                        if (position.Direction == Side.Buy)
                        {
                            if (position.Lots != 0)
                            {
                                volumeLong += position.EntryPrice * position.OpenVolume * position.Lots * marginRate;
                            }
                            else
                            {
                                volumeLong += position.EntryPrice * position.OpenVolume * marginRate;
                            }
                        }
                        else if (position.Direction == Side.Sell)
                        {
                            if (position.Lots != 0)
                            {
                                volumeShort += position.EntryPrice * position.OpenVolume * position.Lots * marginRate;
                            }
                            else
                            {
                                volumeShort += position.EntryPrice * position.OpenVolume * marginRate;
                            }
                        }

                        if (timeDeposit < position.TimeOpen)
                        {
                            deposit = position.PortfolioValueOnOpenPosition;
                            timeDeposit = position.TimeOpen;
                        }
                    }
                }

                decimal margin = volumeShort;

                if (volumeLong > deposit)
                {
                    margin += Math.Round(volumeLong - deposit, 2);
                }

                if (margin <= 0)
                {
                    return;
                }

                decimal commission = GetMarginCommission(margin, dayToProcess);

                if (commission <= 0)
                {
                    return;
                }

                CreateChargePosition(MyRobot, "Margin", commission,
                    new DateTime(dayToProcess.Year, dayToProcess.Month, dayToProcess.Day, 23, 59, 58));

                AddProfit(-commission);
            }
            catch (Exception error)
            {
                SendLogMessage($"CheckMargin error: {error}", LogMessageType.Error);
            }
        }

        private decimal GetMarginCommission(decimal margin, DateTime time)
        {
            try
            {
                if (_marginRegime == "Summ")
                {
                    List<ListTableSumm> list = null;

                    if (_storagePrime.GetMarginTableSumm().TryGetValue(time.Year, out list) == false
                        || list == null
                        || list.Count == 0)
                    {
                        return 0;
                    }

                    decimal rate = 0;
                    TypeValueTableSumm typeValue = TypeValueTableSumm.Absolute;

                    for (int i = 0; i < list.Count; i++)
                    {
                        if (list[i].Summ > margin && i == 0)
                        {
                            rate = list[i].Rate;
                            typeValue = list[i].TypeValue;
                            break;
                        }

                        if (i > 0 && list[i - 1].Summ <= margin && list[i].Summ > margin)
                        {
                            rate = list[i].Rate;
                            typeValue = list[i].TypeValue;
                            break;
                        }

                        if (i == list.Count - 1)
                        {
                            rate = list[list.Count - 1].Rate;
                            typeValue = list[list.Count - 1].TypeValue;
                            break;
                        }
                    }

                    if (rate <= 0)
                    {
                        return 0;
                    }

                    decimal commission = rate;

                    if (typeValue == TypeValueTableSumm.Percent)
                    {
                        commission = Math.Round(margin * rate / 100, 2);
                    }

                    return commission;
                }
                else // Percent
                {
                    decimal rate = 0;

                    List<ListTablePeriods> table = _storagePrime.GetMarginTablePercent();

                    for (int i = 0; i < table.Count; i++)
                    {
                        if (table[i].Year == time.Year)
                        {
                            rate = table[i].Rate / 100;
                        }
                    }

                    int daysInYear = 365;

                    if (time.Year % 4 == 0)
                    {
                        daysInYear = 366;
                    }

                    return Math.Round(rate / daysInYear * margin, 2);
                }
            }
            catch (Exception error)
            {
                SendLogMessage($"GetMarginCommission error: {error}", LogMessageType.Error);
                return 0;
            }
        }

        private void CheckTaxes(int year)
        {
            try
            {
                if (_taxesIsOn == false)
                {
                    return;
                }

                if (MyRobot == null
                    || MyRobot.OnOffEventsInTabs == false)
                {
                    return;
                }

                decimal rate = 0;

                List<ListTablePeriods> table = _storagePrime.GetTaxTable();

                for (int i = 0; i < table.Count; i++)
                {
                    if (table[i].Year == year)
                    {
                        rate = table[i].Rate;
                    }
                }

                if (rate <= 0)
                {
                    return;
                }

                List<Journal.Journal> journals = MyRobot.GetJournals();

                if (journals == null)
                {
                    return;
                }

                bool botTraded = false;
                decimal profit = 0;
                decimal profitCommodity = 0;

                for (int j = 0; j < journals.Count; j++)
                {
                    List<Position> closedPositions = journals[j].CloseAllPositions;

                    for (int p = 0; p < closedPositions.Count; p++)
                    {
                        Position position = closedPositions[p];

                        if (position.TimeClose.Year != year)
                        {
                            continue;
                        }

                        // дивиденды обложены при начислении, уплаченный налог базу не уменьшает
                        if (IsExcludedFromTaxBase(position))
                        {
                            continue;
                        }

                        botTraded = true;

                        if (IsCommodityFuture(position))
                        {
                            profitCommodity += position.ProfitPortfolioAbs;
                        }
                        else
                        {
                            profit += position.ProfitPortfolioAbs;
                        }
                    }
                }

                if (botTraded == false)
                {
                    return;
                }

                decimal tax = 0;

                if (profit > 0)
                {
                    tax += Math.Round(profit * rate / 100, 2);
                }

                if (profitCommodity > 0)
                {
                    tax += Math.Round(profitCommodity * rate / 100, 2);
                }

                if (tax <= 0)
                {
                    return;
                }

                CreateChargePosition(MyRobot, "Taxes", tax, new DateTime(year, 12, 31, 23, 59, 58));

                AddProfit(-tax);
            }
            catch (Exception error)
            {
                SendLogMessage($"CheckTaxes error: {error}", LogMessageType.Error);
            }
        }

        private bool IsExcludedFromTaxBase(Position position)
        {
            if (position == null
                || string.IsNullOrWhiteSpace(position.SecurityName))
            {
                return true;
            }

            if (position.SecurityName.EndsWith("_divs"))
            {
                return true;
            }

            if (position.SecurityName == "Taxes")
            {
                return true;
            }

            return false;
        }

        private bool IsCommodityFuture(Position position)
        {
            if (position == null
                || string.IsNullOrWhiteSpace(position.SecurityName))
            {
                return false;
            }

            Security security = null;

            if (Securities != null)
            {
                security = Securities.Find(s => s.Name == position.SecurityName);
            }

            if (security != null
                && security.SecurityType != SecurityType.Futures)
            {
                return false;
            }

            string[] prefixes = _commodityFuturesPrefixes.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);

            for (int i = 0; i < prefixes.Length; i++)
            {
                string prefix = prefixes[i].Trim();

                if (prefix.Length == 0)
                {
                    continue;
                }

                if (position.SecurityName.StartsWith(prefix, StringComparison.InvariantCultureIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private void CreateChargePosition(BotPanel bot, string securityName, decimal sum, DateTime chargeTime)
        {
            try
            {
                List<BotTabSimple> tabs = GetAllBotTabs(bot);

                if (tabs == null
                    || tabs.Count == 0)
                {
                    return;
                }

                BotTabSimple tab = tabs[0];

                Security security = new Security();
                security.Name = securityName;
                security.NameClass = "TestClass";

                Portfolio portfolio = tab.Portfolio;
                BotManualControl manualPositionSupport = tab.ManualPositionSupport;
                Journal.Journal journal = tab.GetJournal();
                // Tab deleted in parallel: the gate stands above CreatePosition to leave no half-made charge position
                if (journal == null)
                {
                    SendLogMessage("CreateChargePosition: journal is deleted. Charge skipped", LogMessageType.Error);
                    return;
                }

                PositionCreator dealCreator = new PositionCreator();

                // убыточная позиция: открытие дороже закрытия на величину списания
                Position newDeal = dealCreator.CreatePosition(
                    bot.NameStrategyUniq, Side.Buy, 2, sum,
                    OrderPriceType.Limit, manualPositionSupport.SecondToOpen,
                    security, portfolio, StartProgram.IsOsOptimizer,
                    manualPositionSupport.OrderTypeTime,
                    manualPositionSupport.LimitsMakerOnly);

                newDeal.NameBotClass = bot.GetNameStrategyType();
                newDeal.SecurityName = securityName;

                journal.SetNewDeal(newDeal);

                tab.OrderFakeExecute(newDeal.OpenOrders[0], chargeTime);

                Position position = tab.PositionsLast;

                if (position == null)
                {
                    return;
                }

                Order closeOrder = dealCreator.CreateCloseOrderForDeal(
                    security, position, 1,
                    OrderPriceType.Limit, new TimeSpan(1, 1, 1, 1),
                    StartProgram.IsOsOptimizer, manualPositionSupport.OrderTypeTime,
                    portfolio.ServerUniqueName, manualPositionSupport.LimitsMakerOnly);

                if (closeOrder == null)
                {
                    return;
                }

                closeOrder.PortfolioNumber = portfolio.Number;
                closeOrder.Volume = sum;

                position.AddNewCloseOrder(closeOrder);

                tab.OrderFakeExecute(closeOrder, chargeTime.AddSeconds(1));
            }
            catch (Exception error)
            {
                SendLogMessage($"CreateChargePosition error: {error}", LogMessageType.Error);
            }
        }

        #endregion

        #region Log

        private void SendLogMessage(string message, LogMessageType type)
        {
            LogMessageEvent?.Invoke(message, type);
        }

        private Log _logMaster;

        public event Action<string, LogMessageType> LogMessageEvent;

        public event Action<Funding> FundingUpdateEvent { add { } remove { } }

        public event Action<SecurityVolumes> Volume24hUpdateEvent { add { } remove { } }
        public event Action<Funding> NewFundingEvent { add { } remove { } }
        public event Action<SecurityVolumes> NewVolume24hUpdateEvent { add { } remove { } }

        #endregion

        public decimal GetLeverage(Security security)
        {
            return 0;
        }

        public void SetLeverage(Security security, decimal leverage)
        {

        }

        public List<string> GetQshHistoryFileToSecurity(string securityName, string securityClass, DateTime startTime, DateTime endTime, DateTime actualTime, bool needToUpdete)
        {
            return null;
        }

        List<SecurityLeverageData> IServer.ListLeverageData => null;
    }

    /// <summary>
	/// security in Optimizer. Encapsulate test data and data upload methods.
    /// бумага в оптимизаторе
    /// Инкапсулирует данные для тестирования и методы прогрузки данных
    /// </summary>
    public class SecurityOptimizer
    {
        public SecurityOptimizer()
        {
            /*if (ServerMaster.GetServers() != null &&
                ServerMaster.GetServers()[0] != null)
            {
                ServerMaster.GetServers()[0].NewCandleIncomeEvent += SecurityTester_NewCandleIncomeEvent;
            }*/
        }

        public Security Security;

        public DateTime TimeStart;

        public DateTime TimeEnd;

        public DateTime RealEndTime;

        public SecurityTesterDataType DataType;

        public TimeSpan TimeFrameSpan;

        public TimeFrame TimeFrame;

        // data upload management

        public bool IsActive;

        public void Clear()
        {
            try
            {
                LastCandle = null;
                LastTrade = null;
                LastMarketDepth = null;
                _lastTradeIndexInArray = 0;
                _lastCandleIndex = 0;
                _lastMarketDepthIndex = 0;
                Candles = null;

                if (TradeAccess != null)
                {
                    TradeAccess.Dispose();
                    TradeAccess = null;
                }

                Trades = null;
                LastTradeSeries = null;
                MarketDepths = null;
                _tradesId = 0;

                Security = null;
            }
            catch (Exception errror)
            {
                SendLogMessage(errror.ToString(), LogMessageType.Error);
            }
        }

        public void Load(DateTime now)
        {
            try
            {

                if (DataType == SecurityTesterDataType.Tick)
                {
                    CheckTrades(now);
                }
                else if (DataType == SecurityTesterDataType.Candle)
                {
                    CheckCandles(now);
                }
                else if (DataType == SecurityTesterDataType.MarketDepth)
                {
                    CheckMarketDepth(now);
                }
            }
            catch (Exception error)
            {
                SendLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        // parsing candle files

        public List<Candle> Candles;

        public Candle LastCandle
        {
            get { return _lastCandle; }
            set { _lastCandle = value; }
        }
        private Candle _lastCandle;

        private int _lastCandleIndex;

        private void CheckCandles(DateTime now)
        {
            if (now > RealEndTime ||
                now < TimeStart)
            {
                return;
            }

            if (Candles == null)
            {
                return;
            }

            if (_lastCandleIndex >= Candles.Count)
            {
                return;
            }

            if (_lastCandleIndex == 0)
            {
                _lastCandle = null;
            }

            if (LastCandle != null &&
                LastCandle.TimeStart > now)
            {
                return;
            }

            if (LastCandle != null &&
                LastCandle.TimeStart == now)
            {
                Trade[] array = new Trade[4];

                array[0] = (new Trade()
                {
                    Price = LastCandle.Open,
                    Volume = 1,
                    Side = Side.Sell,
                    Time = LastCandle.TimeStart,
                    TimeFrameInTester = TimeFrame,
                    SecurityNameCode = Security.Name,
                    IdInTester = _tradesId++
                });

                array[1] = (new Trade()
                {
                    Price = LastCandle.High,
                    Volume = 1,
                    Side = Side.Buy,
                    Time = LastCandle.TimeStart,
                    TimeFrameInTester = TimeFrame,
                    SecurityNameCode = Security.Name,
                    IdInTester = _tradesId++
                });

                array[2] = (new Trade()
                {
                    Price = LastCandle.Low,
                    Volume = 1,
                    Side = Side.Sell,
                    Time = LastCandle.TimeStart,
                    TimeFrameInTester = TimeFrame,
                    SecurityNameCode = Security.Name,
                    IdInTester = _tradesId++
                });

                array[3] = (new Trade()
                {
                    Price = LastCandle.Close,
                    Volume = 1,
                    Side = Side.Sell,
                    Time = LastCandle.TimeStart,
                    TimeFrameInTester = TimeFrame,
                    SecurityNameCode = Security.Name,
                    IdInTester = _tradesId++
                });

                List<Trade> lastTradesSeries = new List<Trade>(array);

                if (NewTradesEvent != null)
                {
                    NewTradesEvent(lastTradesSeries, 0, 0);
                }

                LastCandle.State = CandleState.Finished;

                if (NewCandleEvent != null)
                {
                    NewCandleEvent(LastCandle, Security.Name, TimeFrameSpan, _lastCandleIndex, Candles.Count);
                }
                return;
            }

            while (LastCandle == null ||
                LastCandle.TimeStart < now)
            {
                if (_lastCandleIndex >= Candles.Count)
                {
                    _lastCandleIndex = Candles.Count - 1;
                    LastCandle = Candles[_lastCandleIndex];
                    LastCandle.State = CandleState.Finished;
                    break;
                }

                LastCandle = Candles[_lastCandleIndex];
                LastCandle.State = CandleState.Finished;
                _lastCandleIndex++;
            }

            if (LastCandle.TimeStart == now)
            {
                Trade[] array = new Trade[4];

                array[0] = (new Trade()
                {
                    Price = LastCandle.Open,
                    Volume = 1,
                    Side = Side.Sell,
                    Time = LastCandle.TimeStart,
                    TimeFrameInTester = TimeFrame,
                    SecurityNameCode = Security.Name,
                    IdInTester = _tradesId++
                });

                array[1] = (new Trade()
                {
                    Price = LastCandle.High,
                    Volume = 1,
                    Side = Side.Buy,
                    Time = LastCandle.TimeStart,
                    TimeFrameInTester = TimeFrame,
                    SecurityNameCode = Security.Name,
                    IdInTester = _tradesId++
                });

                array[2] = (new Trade()
                {
                    Price = LastCandle.Low,
                    Volume = 1,
                    Side = Side.Sell,
                    Time = LastCandle.TimeStart,
                    TimeFrameInTester = TimeFrame,
                    SecurityNameCode = Security.Name,
                    IdInTester = _tradesId++
                });

                array[3] = (new Trade()
                {
                    Price = LastCandle.Close,
                    Volume = 1,
                    Side = Side.Sell,
                    Time = LastCandle.TimeStart,
                    TimeFrameInTester = TimeFrame,
                    SecurityNameCode = Security.Name,
                    IdInTester = _tradesId++
                });

                List<Trade> lastTradesSeries = new List<Trade>(array);

                if (NewTradesEvent != null)
                {
                    NewTradesEvent(lastTradesSeries, 0, 0);
                }

                LastCandle.State = CandleState.Finished;

                if (NewCandleEvent != null)
                {
                    NewCandleEvent(LastCandle, Security.Name, TimeFrameSpan, _lastCandleIndex, Candles.Count);
                }

            }
        }

        public event Action<Candle, string, TimeSpan, int, int> NewCandleEvent;

        public event Action<MarketDepth, int, int> NewMarketDepthEvent;

        // parsing ticks files

        public List<Trade> Trades;

        /// <summary>FEATURE-0107. Windowed tick access when RemoveTradesFromMemory is on; Trades is used otherwise.</summary>
        public ITradeAccess TradeAccess;

        private int TickCount
        {
            get
            {
                if (TradeAccess != null)
                {
                    return TradeAccess.Count;
                }
                if (Trades != null)
                {
                    return Trades.Count;
                }
                return 0;
            }
        }

        private Trade TickAt(int index)
        {
            if (TradeAccess != null)
            {
                TradeAccess.EnsureLoaded(index);
                return TradeAccess.At(index);
            }
            return Trades[index];
        }

        public Trade LastTrade;

        private int _lastTradeIndexInArray;

        private long _tradesId;

        public List<Trade> LastTradeSeries;

        public bool IsNewDayTrade;

        public DateTime LastTradeTime;

        private void CheckTrades(DateTime now)
        {
            if (now > RealEndTime ||
                now < TimeStart)
            {
                return;
            }

            // срез миллисекунд и выдача <= now — формула тестера (SecurityTester.CheckTrades):
            // тик с ms и out-of-order иначе молча теряется, now всегда целая секунда
            if (LastTrade != null &&
                LastTrade.Time.AddMilliseconds(-LastTrade.Time.Millisecond) > now)
            {
                return;
            }

            if (_lastTradeIndexInArray >= TickCount)
            {
                return;
            }

            // upload new trades / качаем новый трейд

            if (LastTrade == null)
            {
                LastTrade = TickAt(_lastTradeIndexInArray);
                _lastTradeIndexInArray++;
            }

            if (LastTrade.Time.AddMilliseconds(-LastTrade.Time.Millisecond) > now)
            {
                return;
            }

            // here we have the first trade in the current second / здесь имеем первый трейд в текущей секунде

            List<Trade> lastTradesSeries = new List<Trade>();

            if(LastTrade != null 
                && LastTrade.Time.AddMilliseconds(-LastTrade.Time.Millisecond) <= now)
            {
                lastTradesSeries.Add(LastTrade);
            }

            while (_lastTradeIndexInArray < TickCount)
            {
                Trade tradeN = TickAt(_lastTradeIndexInArray);
                _lastTradeIndexInArray++;

                if (tradeN.Time.AddMilliseconds(-tradeN.Time.Millisecond) <= now)
                {
                    lastTradesSeries.Add(tradeN);
                }
                else
                {
                    LastTrade = tradeN;
                    break;
                }
            }

            if (LastTradeTime != DateTime.MinValue
                && lastTradesSeries.Count > 0
                && LastTradeTime.Date < lastTradesSeries[0].Time.Date)
            {
                IsNewDayTrade = true;
            }
            else
            {
                IsNewDayTrade = false;
            }

            LastTradeSeries = lastTradesSeries;

            for (int i = 0; i < lastTradesSeries.Count; i++)
            {
                List<Trade> trades = new List<Trade>() { lastTradesSeries[i] };
                LastTradeSeries = trades;
                NeedToCheckOrders();
                NewTradesEvent(trades, _lastTradeIndexInArray, TickCount);
            }

            if (lastTradesSeries.Count > 0)
            {
                LastTradeTime = lastTradesSeries[^1].Time;
            }

            // FEATURE-0107: everything before the next unread tick is already dispatched, release it

            if (TradeAccess != null)
            {
                TradeAccess.TrimBefore(_lastTradeIndexInArray);
            }
        }

        public event Action<List<Trade>, int, int> NewTradesEvent;

        public event Action NeedToCheckOrders;

        // parsing market depths

        public List<MarketDepth> MarketDepths;

        public MarketDepth LastMarketDepth;

        private int _lastMarketDepthIndex;

        private void CheckMarketDepth(DateTime now)
        {
            if (now > RealEndTime ||
                now < TimeStart)
            {
                return;
            }

            if (LastMarketDepth != null &&
                LastMarketDepth.Time > now)
            {
                return;
            }

            if (_lastMarketDepthIndex >= MarketDepths.Count)
            {
                return;
            }

            // if download the first second / качаем первую секунду если 

            if (LastMarketDepth == null)
            {
                LastMarketDepth = MarketDepths[_lastMarketDepthIndex];
                _lastMarketDepthIndex++;

            }

            while (MarketDepths.Count > _lastMarketDepthIndex &&
                   LastMarketDepth.Time < now)
            {
                LastMarketDepth = MarketDepths[_lastMarketDepthIndex];
                _lastMarketDepthIndex++;
            }

            if (LastMarketDepth.Time > now)
            {
                return;
            }

            if (NewMarketDepthEvent != null)
            {
                NewMarketDepthEvent(LastMarketDepth, _lastMarketDepthIndex, MarketDepths.Count);
            }
        }

        // logging

        private void SendLogMessage(string message, LogMessageType type)
        {
            LogMessageEvent?.Invoke(message, type);
        }

        public event Action<string, LogMessageType> LogMessageEvent;

    }

    internal class PendingDividendPayment
    {
        public string Ticker;
        public string BotName;
        public DateTime RegistryCloseDate;
        public DateTime PositionCreateDate;
        public DateTime ExpectedPaymentDate;
        public decimal Volume;
        public decimal Sum;
        public WikiDividendRecord DividendRecord;
    }
}