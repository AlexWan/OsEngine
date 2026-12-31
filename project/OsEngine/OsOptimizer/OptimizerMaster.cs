/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms.Integration;
using OsEngine.Entity;
using OsEngine.Language;
using OsEngine.Logging;
using OsEngine.Market.Servers.Optimizer;
using OsEngine.Market.Servers.Tester;
using OsEngine.OsTrader.Panels;
using OsEngine.Robots;
using OsEngine.OsTrader.Panels.Tab.Internal;
using System.Threading.Tasks;
using System.Threading;
using System.Globalization;
using OsEngine.OsTrader.Panels.Tab;
using OsEngine.Market;
using OsEngine.Indicators;

namespace OsEngine.OsOptimizer
{
    public class OptimizerMaster
    {
        #region Service

        public static OptimizerMaster Master;

        public OptimizerMaster()
        {
            _log = new Log("OptimizerLog", StartProgram.IsTester);
            _log.Listen(this);

            _threadsCount = 1;
            _startDeposit = 100000;

            Storage = new OptimizerDataStorage("Prime", true);
            Storage.SecuritiesChangeEvent += _storage_SecuritiesChangeEvent;
            Storage.TimeChangeEvent += _storage_TimeChangeEvent;

            _filterProfitValue = 10;
            _filterProfitIsOn = false;
            _filterMaxDrawDownValue = -10;
            _filterMaxDrawDownIsOn = false;
            _filterMiddleProfitValue = 0.001m;
            _filterMiddleProfitIsOn = false;
            _filterProfitFactorValue = 1;
            _filterProfitFactorIsOn = false;

            _percentOnFiltration = 30;

            Load();
            AindicatorCacheServer.IsOn = _cacheIndicatorsIsOn;
            LoadClearingInfo();
            LoadNonTradePeriods();

            ManualControl = new BotManualControl("OptimizerManualControl", null, StartProgram.IsOsTrader);

            CreateBot();

            _optimizerExecutor = new OptimizerExecutor(this);
            _optimizerExecutor.LogMessageEvent += SendLogMessage;
            _optimizerExecutor.TestingProgressChangeEvent += _optimizerExecutor_TestingProgressChangeEvent;
            _optimizerExecutor.PrimeProgressChangeEvent += _optimizerExecutor_PrimeProgressChangeEvent;
            _optimizerExecutor.TestReadyEvent += _optimizerExecutor_TestReadyEvent;
            _optimizerExecutor.NeedToMoveUiToEvent += _optimizerExecutor_NeedToMoveUiToEvent;
            _optimizerExecutor.TimeToEndChangeEvent += _optimizerExecutor_TimeToEndChangeEvent;
            ProgressBarStatuses = new List<ProgressBarStatus>();
            PrimeProgressBarStatus = new ProgressBarStatus();

            // публикуем мастер только после полной инициализации:
            // запросы MCP не должны попадать в полусобранный объект
            Master = this;
        }

        public int GetMaxBotsCount()
        {
            // Пара списков снимается и считается под локом: подсчёт мутирует живые параметры,
            // а геттеры пересобирают поля между двумя проходами (BUG-0341)
            lock (ParametersLock)
            {
                List<IIStrategyParameter> parameters = _parameters;
                List<bool> parametersOn = _parametersOn;

                if (parameters == null ||
                    parametersOn == null)
                {
                    return 0;
                }

                int value = _optimizerExecutor.BotCountOneFaze(parameters, parametersOn) * IterationCount * 2;

                if (LastInSample)
                {
                    value = value - _optimizerExecutor.BotCountOneFaze(parameters, parametersOn);
                }

                return value;
            }
        }

        // Atomic replace: unique temp file per write; a leftover temp file never blocks the next write.
        private void WriteFileAtomic(string path, Action<StreamWriter> writeBody)
        {
            string tempPath = path + "." + Path.GetRandomFileName() + ".tmp";

            try
            {
                using (FileStream stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write))
                using (StreamWriter writer = new StreamWriter(stream))
                {
                    writeBody(writer);

                    writer.Flush();

                    // сброс буферов ОС: на .tmp уже лежат полные данные до замены (BUG-0404)
                    stream.Flush(true);
                }

                if (File.Exists(path))
                {
                    File.Replace(tempPath, path, null);
                }
                else
                {
                    File.Move(tempPath, path);
                }
            }
            catch
            {
                try
                {
                    if (File.Exists(tempPath))
                    {
                        try
                        {
                            File.Delete(tempPath);
                        }
                        catch (IOException)
                        {
                            // one retry: a transient lock on own temp may release within milliseconds
                            Thread.Sleep(100);
                            File.Delete(tempPath);
                        }
                    }
                }
                catch (Exception cleanupError)
                {
                    SendLogMessage(@"Cannot remove " + tempPath + @". " + cleanupError.ToString(), LogMessageType.Error);
                }

                throw;
            }
        }

        private void Save()
        {
            lock (_settingsWriteLock)
            {
                try
                {
                    WriteFileAtomic(@"Engine\OptimizerSettings.txt", writer =>
                    {
                        writer.WriteLine(ThreadsCount);
                        writer.WriteLine(StrategyName);
                        writer.WriteLine(_startDeposit);

                        writer.WriteLine(_filterProfitValue);
                        writer.WriteLine(_filterProfitIsOn);
                        writer.WriteLine(_filterMaxDrawDownValue);
                        writer.WriteLine(_filterMaxDrawDownIsOn);
                        writer.WriteLine(_filterMiddleProfitValue);
                        writer.WriteLine(_filterMiddleProfitIsOn);
                        writer.WriteLine(_filterProfitFactorValue);
                        writer.WriteLine(_filterProfitFactorIsOn);

                        // Both unset sides persist as MinValue so every reader of this file treats the window as unset
                        DateTime startToSave = IsPlaceholderPeriod(_timeStart) ? DateTime.MinValue : _timeStart;
                        DateTime endToSave = IsPlaceholderPeriod(_timeEnd) ? DateTime.MinValue : _timeEnd;
                        writer.WriteLine(startToSave.ToString(CultureInfo.InvariantCulture));
                        writer.WriteLine(endToSave.ToString(CultureInfo.InvariantCulture));
                        writer.WriteLine(_percentOnFiltration);

                        writer.WriteLine(_filterDealsCountValue);
                        writer.WriteLine(_filterDealsCountIsOn);
                        writer.WriteLine(_isScript);
                        writer.WriteLine(_iterationCount);
                        writer.WriteLine(_commissionType);
                        writer.WriteLine(_commissionValue);
                        writer.WriteLine(_lastInSample);
                        writer.WriteLine(_orderExecutionType);
                        writer.WriteLine(_slippageToSimpleOrder);
                        writer.WriteLine(_slippageToStopOrder);
                        writer.WriteLine(_cacheIndicatorsIsOn);

                        // FEATURE-0089: строка 26 — таймаут зависшего прогона; аддитивно в конец
                        writer.WriteLine(_hangingTestTimeoutSeconds);
                        writer.WriteLine(_marketSlippageSteps);
                    });

                    // FEATURE-0139 (AC7): файл перезаписан целиком — строка 1 точно валидна
                    ThreadsCountFileNeedsRepair = false;
                }
                catch (Exception error)
                {
                    SendLogMessage(error.ToString(), LogMessageType.Error);
                }
            }
        }

        private void Load()
        {
            // FEATURE-0089: таймаут зависшего прогона — позиция 26; в поле, а не через
            // сеттер, чтобы загрузка не триггерила Save(). Нет строки/файла/битое — 60.
            _hangingTestTimeoutSeconds = ReadHangingTestTimeout(@"Engine\OptimizerSettings.txt");

            if (!File.Exists(@"Engine\OptimizerSettings.txt"))
            {
                return;
            }
            try
            {
                using (StreamReader reader = new StreamReader(@"Engine\OptimizerSettings.txt"))
                {
                    // FEATURE-0139 (AC7): строка 1 валидируется; побита/нет строки/вне 1..256 —
                    // дефолт 1, флаг починки (первый Save() перепишет строку), сообщение в журнал.
                    // Раньше Convert.ToInt32 давал 0/исключение и ловушку ThreadsCount=0
                    string threadsLine = reader.ReadLine();
                    if (!TryParseThreadsCount(threadsLine, out _threadsCount))
                    {
                        _threadsCount = 1;
                        ThreadsCountFileNeedsRepair = true;
                        SendLogMessage(OsLocalization.ConvertToLocString(
                            @"Eng:OptimizerSettings.txt contains an invalid threads count. Default 1 is used" +
                            @"_Ru:В файле настроек испорчено число потоков (threads). Применён дефолт 1_"),
                            LogMessageType.Error);
                    }
                    _strategyName = reader.ReadLine();
                    _startDeposit = reader.ReadLine().ToDecimal();
                    _filterProfitValue = reader.ReadLine().ToDecimal();
                    _filterProfitIsOn = Convert.ToBoolean(reader.ReadLine());
                    _filterMaxDrawDownValue = reader.ReadLine().ToDecimal();
                    _filterMaxDrawDownIsOn = Convert.ToBoolean(reader.ReadLine());
                    _filterMiddleProfitValue = reader.ReadLine().ToDecimal();
                    _filterMiddleProfitIsOn = Convert.ToBoolean(reader.ReadLine());
                    _filterProfitFactorValue = reader.ReadLine().ToDecimal();
                    _filterProfitFactorIsOn = Convert.ToBoolean(reader.ReadLine());

                    DateTime loadedStart = Convert.ToDateTime(reader.ReadLine(), CultureInfo.InvariantCulture);
                    DateTime loadedEnd = Convert.ToDateTime(reader.ReadLine(), CultureInfo.InvariantCulture);
                    // Placeholder disk dates load as unset; a half-pair keeps its real side
                    _timeStart = IsPlaceholderPeriod(loadedStart) ? DateTime.MinValue : loadedStart;
                    _timeEnd = IsPlaceholderPeriod(loadedEnd) ? DateTime.MinValue : loadedEnd;
                    _percentOnFiltration = reader.ReadLine().ToDecimal();

                    _filterDealsCountValue = Convert.ToInt32(reader.ReadLine());
                    _filterDealsCountIsOn = Convert.ToBoolean(reader.ReadLine());
                    _isScript = Convert.ToBoolean(reader.ReadLine());
                    _iterationCount = Convert.ToInt32(reader.ReadLine());
                    _commissionType = (CommissionType)Enum.Parse(typeof(CommissionType),
                        reader.ReadLine() ?? CommissionType.None.ToString());
                    _commissionValue = reader.ReadLine().ToDecimal();
                    _lastInSample = Convert.ToBoolean(reader.ReadLine());

                    Enum.TryParse(reader.ReadLine(), out _orderExecutionType);
                    _slippageToSimpleOrder = Convert.ToInt32(reader.ReadLine());
                    _slippageToStopOrder = Convert.ToInt32(reader.ReadLine());
                    _cacheIndicatorsIsOn = Convert.ToBoolean(reader.ReadLine());

                    if (reader.EndOfStream == false)
                    {
                        reader.ReadLine(); // line 26: HangingTestTimeoutSeconds, loaded separately
                    }

                    if (reader.EndOfStream == false)
                    {
                        int marketSlippageSteps;
                        string marketSlippageLine = reader.ReadLine();
                        if (marketSlippageLine != null
                            && int.TryParse(marketSlippageLine.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out marketSlippageSteps)
                            && marketSlippageSteps >= 0)
                        {
                            _marketSlippageSteps = marketSlippageSteps;
                        }
                    }

                    reader.Close();
                }
            }
            catch
            {
                // ignore
            }
        }

        #endregion

        #region Progress of the optimization process

        private void _optimizerExecutor_PrimeProgressChangeEvent(int curVal, int maxVal)
        {
            if (PrimeProgressBarStatus.CurrentValue != curVal)
            {
                PrimeProgressBarStatus.CurrentValue = curVal;
            }

            if (PrimeProgressBarStatus.MaxValue != maxVal)
            {
                PrimeProgressBarStatus.MaxValue = maxVal;
            }
        }

        private void _optimizerExecutor_TestReadyEvent(List<OptimizerFazeReport> reports)
        {
            if (PrimeProgressBarStatus.CurrentValue != PrimeProgressBarStatus.MaxValue)
            {
                PrimeProgressBarStatus.CurrentValue = PrimeProgressBarStatus.MaxValue;
            }

            if (TestReadyEvent != null)
            {
                TestReadyEvent(reports);
            }
        }

        private void _optimizerExecutor_TimeToEndChangeEvent(TimeSpan timeToEnd)
        {
            if (TimeToEndChangeEvent != null)
            {
                TimeToEndChangeEvent(timeToEnd);
            }
        }

        public event Action<TimeSpan> TimeToEndChangeEvent;

        public event Action<List<OptimizerFazeReport>> TestReadyEvent;

        private void _optimizerExecutor_TestingProgressChangeEvent(int curVal, int maxVal, int numServer)
        {
            ProgressBarStatus status;
            try
            {
                status = ProgressBarStatuses.Find(st => st != null && st.Num == numServer);
            }
            catch
            {
                return;
            }

            if (status == null)
            {
                status = new ProgressBarStatus();
                status.Num = numServer;
                ProgressBarStatuses.Add(status);
            }

            status.CurrentValue = curVal;
            status.MaxValue = maxVal;
        }

        public List<ProgressBarStatus> ProgressBarStatuses;

        public ProgressBarStatus PrimeProgressBarStatus;

        #endregion

        #region Data store

        public bool ShowDataStorageDialog()
        {
            TesterSourceDataType storageSource = Storage.SourceDataType;
            string folder = Storage.PathToFolder;
            TesterDataType storageDataType = Storage.TypeTesterData;
            string setName = Storage.ActiveSet;

            Storage.ShowDialog(this);

            if (storageSource != Storage.SourceDataType
                || folder != Storage.PathToFolder
                || storageDataType != Storage.TypeTesterData
                || setName != Storage.ActiveSet)
            {
                return true;
            }

            return false;
        }

        public OptimizerDataStorage Storage;

        private void _storage_TimeChangeEvent(DateTime timeStart, DateTime timeEnd)
        {
            if (Storage.IsDeleted)
            {
                return;
            }

            ApplyStorageTimeRange(timeStart, timeEnd);
        }

        private void _storage_SecuritiesChangeEvent(List<Security> securities)
        {
            if (Storage.IsDeleted)
            {
                return;
            }

            if (NewSecurityEvent != null)
            {
                NewSecurityEvent(securities);
            }

            ApplyStorageTimeRange(Storage.TimeStart, Storage.TimeEnd);
        }

        // Year sentinels mark "not set" in memory, on disk and in range events; trading dates can not have these years.
        internal static bool IsPlaceholderPeriod(DateTime value)
            => value.Year <= 1 || value.Year >= 9999;

        // Storage range reports data availability; a user-picked window must survive dataset reloads.
        private void ApplyStorageTimeRange(DateTime rangeStart, DateTime rangeEnd)
        {
            // A placeholder range carries no availability bounds, so it can neither constrain nor replace a window
            if (IsPlaceholderPeriod(rangeStart) || IsPlaceholderPeriod(rangeEnd))
            {
                return;
            }

            DateTime oldStart = TimeStart;
            DateTime oldEnd = TimeEnd;

            bool startUnset = oldStart == DateTime.MinValue;
            bool endUnset = oldEnd == DateTime.MinValue;

            if (startUnset && endUnset)
            {
                TimeStart = rangeStart;
                TimeEnd = rangeEnd;
                return;
            }

            DateTime newStart = startUnset || oldStart < rangeStart ? rangeStart : oldStart;
            DateTime newEnd = endUnset || oldEnd > rangeEnd ? rangeEnd : oldEnd;

            if (newStart > newEnd)
            {
                // A per-side clamp would invert the window, so only the full data range is valid
                SendLogMessage($"Optimizer dates: window {oldStart:yyyy-MM-dd}..{oldEnd:yyyy-MM-dd} is outside data range {rangeStart:yyyy-MM-dd}..{rangeEnd:yyyy-MM-dd}, data range adopted", LogMessageType.System);
                TimeStart = rangeStart;
                TimeEnd = rangeEnd;
                return;
            }

            if (newStart == oldStart && newEnd == oldEnd)
            {
                return;
            }

            if (!startUnset && newStart != oldStart || !endUnset && newEnd != oldEnd)
            {
                SendLogMessage($"Optimizer dates: window {oldStart:yyyy-MM-dd}..{oldEnd:yyyy-MM-dd} clamped to data range {rangeStart:yyyy-MM-dd}..{rangeEnd:yyyy-MM-dd}", LogMessageType.System);
            }
            else
            {
                // Filling an unset side from the data range is expected progress, not a lost user choice
                SendLogMessage($"Optimizer dates: window {oldStart:yyyy-MM-dd}..{oldEnd:yyyy-MM-dd} filled from data range {rangeStart:yyyy-MM-dd}..{rangeEnd:yyyy-MM-dd}", LogMessageType.System);
            }

            TimeStart = newStart;
            TimeEnd = newEnd;
        }

        // MinValue pair is the engine "not set" marker; the next storage reload adopts the real range.
        public void ResetDataPeriods()
        {
            // Guard and phase swap share the master leaf lock with run publication in OptimizerExecutor.Start
            lock (FazesMutationLocker)
            {
                if (_optimizerExecutor != null && _optimizerExecutor.IsRunning)
                {
                    throw new InvalidOperationException("Optimizer data periods cannot be reset while optimization is running; stop the optimization first");
                }

                // Phases are derived from the window; an unset window means no phases
                Fazes = new List<OptimizerFaze>();
            }

            if (TimeStart != DateTime.MinValue || TimeEnd != DateTime.MinValue)
            {
                TimeStart = DateTime.MinValue;
                TimeEnd = DateTime.MinValue;
            }

            // UI handlers raise through Dispatcher.Invoke; keeping these outside the leaf lock avoids a cycle with the MCP writer
            PhasesChangedEvent?.Invoke();
        }

        // Applies the current storage range immediately. Covers the race where a dataset reload
        // finished before ResetDataPeriods was called: the already-raised range event is then lost.
        public void AdoptDataPeriodsFromStorage()
        {
            if (Storage == null)
            {
                return;
            }

            ApplyStorageTimeRange(Storage.TimeStart, Storage.TimeEnd);
        }

        public event Action<List<Security>> NewSecurityEvent;

        #endregion

        #region Management

        /// <summary>
        /// Таймаут зависшего прогона по умолчанию, секунд (FEATURE-0089, AC6).
        /// </summary>
        public const int HangingTestTimeoutDefault = 60;

        /// <summary>
        /// Через сколько секунд бездействия Play-пота принудительно снимать прогон (30/60/120 в UI).
        /// </summary>
        public int HangingTestTimeoutSeconds
        {
            get { return _hangingTestTimeoutSeconds; }
            set
            {
                _hangingTestTimeoutSeconds = value;
                Save();
            }
        }
        private int _hangingTestTimeoutSeconds = HangingTestTimeoutDefault;

        /// <summary>
        /// Прочитать таймаут зависшего прогона из OptimizerSettings.txt (позиция 26).
        /// Старый файл без строки, отсутствие файла, пустое или битое значение —
        /// 60 без исключения (AC7). Лишние строки после значения игнорируются.
        /// </summary>
        public static int ReadHangingTestTimeout(string settingsFilePath)
        {
            try
            {
                if (File.Exists(settingsFilePath) == false)
                {
                    return HangingTestTimeoutDefault;
                }

                using (StreamReader reader = new StreamReader(settingsFilePath))
                {
                    for (int i = 0; i < 25; i++)
                    {
                        if (reader.ReadLine() == null)
                        {
                            return HangingTestTimeoutDefault;
                        }
                    }

                    string line = reader.ReadLine();

                    int value;

                    if (line == null
                        || int.TryParse(line.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value) == false)
                    {
                        return HangingTestTimeoutDefault;
                    }

                    return value;
                }
            }
            catch (Exception)
            {
                return HangingTestTimeoutDefault;
            }
        }

        /// <summary>FEATURE-0139: единая верхняя граница числа потоков для UI, сеттера и MCP</summary>
        public const int MaxThreadsCount = 256;

        public static bool IsValidThreadsCount(int value)
        {
            return value >= 1 && value <= MaxThreadsCount;
        }

        /// <summary>FEATURE-0139 (AC2): разбор ручного ввода — trim, int по InvariantCulture, диапазон 1..256</summary>
        public static bool TryParseThreadsCount(string text, out int value)
        {
            value = 0;
            return int.TryParse((text ?? string.Empty).Trim(), NumberStyles.None,
                CultureInfo.InvariantCulture, out value)
                && IsValidThreadsCount(value);
        }

        /// <summary>FEATURE-0139 (AC7): в существующем OptimizerSettings.txt строка 1 побита или вне
        /// диапазона — применён дефолт 1; первый Save() чинит файл и снимает флаг</summary>
        public bool ThreadsCountFileNeedsRepair { get; private set; }

        public int ThreadsCount
        {
            get { return _threadsCount; }
            set
            {
                // FEATURE-0139 (AC6): вне 1..MaxThreadsCount — отказ без присваивания, Save() и
                // события, чтобы отклонённая запись не испортила файл и не сбросила ввод в UI
                if (!IsValidThreadsCount(value))
                {
                    SendLogMessage(OsLocalization.ConvertToLocString(
                        @"Eng:Invalid threads count. Valid range is 1.." + MaxThreadsCount +
                        @"_Ru:Недопустимое число потоков. Допустимый диапазон 1.." + MaxThreadsCount + @"_"),
                        LogMessageType.Error);
                    return;
                }

                _threadsCount = value;
                Save();

                if (TradeSettingsChangedEvent != null)
                {
                    TradeSettingsChangedEvent();
                }
            }
        }
        private int _threadsCount;

        public string StrategyName
        {
            get { return _strategyName; }
            set
            {
                _strategyName = value;
                Save();
            }
        }
        private string _strategyName;

        public bool IsScript
        {
            get { return _isScript; }
            set
            {
                _isScript = value;
                Save();
            }
        }
        private bool _isScript;

        public bool CacheIndicatorsIsOn
        {
            get { return _cacheIndicatorsIsOn; }
            set
            {
                _cacheIndicatorsIsOn = value;
                AindicatorCacheServer.IsOn = _cacheIndicatorsIsOn;
                Save();
            }
        }
        private bool _cacheIndicatorsIsOn;

        public List<SecurityTester> SecurityTester
        {
            get { return Storage.SecuritiesTester; }
        }

        public BotManualControl ManualControl;

        public BotPanel BotToTest;

        public OptimizerServer ServerToTestBot;

        public void ShowManualControlDialog()
        {
            ManualControl.ShowDialog(StartProgram.IsOsOptimizer);
        }

        public void UpdateBotManualControlSettings()
        {
            if (string.IsNullOrEmpty(_strategyName))
            {
                return;
            }

            if (BotToTest == null)
            {
                string botName = "OptimizerBot" + _strategyName.RemoveExcessFromSecurityName();

                BotToTest = BotFactory.GetStrategyForName(_strategyName, botName, StartProgram.IsTester, _isScript);
            }

            List<IIBotTab> sources = BotToTest.GetTabs();

            for (int i = 0; i < sources.Count; i++)
            {
                IIBotTab curTab = sources[i];

                if (curTab.TabType == BotTabType.Simple)
                {
                    BotTabSimple simpleTab = (BotTabSimple)curTab;
                    simpleTab.Connector.ServerType = Market.ServerType.Optimizer;
                    simpleTab.Connector.ServerUid = -1;
                    simpleTab.CommissionType = CommissionType;
                    simpleTab.CommissionValue = CommissionValue;

                    CopyManualSupportSettings(simpleTab.ManualPositionSupport);
                }
                if (curTab.TabType == BotTabType.Screener)
                {
                    BotTabScreener screenerTab = (BotTabScreener)curTab;
                    screenerTab.ServerType = Market.ServerType.Optimizer;
                    screenerTab.ServerUid = -1;
                    screenerTab.CommissionType = CommissionType;
                    screenerTab.CommissionValue = CommissionValue;
                }
            }

            UpdateServerToSettings();
        }

        public void CreateBot()
        {
            try
            {
                if (string.IsNullOrEmpty(_strategyName))
                {
                    return;
                }

                /* string storageName = "";

                 if(Storage.SourceDataType == TesterSourceDataType.Set)
                 {
                     if (string.IsNullOrEmpty(Storage.ActiveSet) == false)
                     {
                         storageName = Storage.ActiveSet;
                     }
                 }*/

                string botName = "OptimizerBot" + _strategyName.RemoveExcessFromSecurityName();

                if (Storage.SourceDataType == TesterSourceDataType.Set
                    && string.IsNullOrEmpty(Storage.ActiveSet) == false)
                {
                    string[] setNameArray = Storage.ActiveSet.Split('_');

                    botName += setNameArray[setNameArray.Length - 1];
                }

                BotToTest = BotFactory.GetStrategyForName(_strategyName, botName, StartProgram.IsTester, _isScript);

                if(BotToTest == null)
                {
                    return;
                }

                List<IIBotTab> sources = BotToTest.GetTabs();

                for (int i = 0; i < sources.Count; i++)
                {
                    IIBotTab curTab = sources[i];

                    if (curTab.TabType == BotTabType.Simple)
                    {
                        BotTabSimple simpleTab = (BotTabSimple)curTab;
                        simpleTab.Connector.ServerType = Market.ServerType.Optimizer;
                        simpleTab.Connector.ServerUid = -1;
                        simpleTab.CommissionType = CommissionType;
                        simpleTab.CommissionValue = CommissionValue;

                        CopyManualSupportSettings(simpleTab.ManualPositionSupport);
                    }
                    if (curTab.TabType == BotTabType.Screener)
                    {
                        BotTabScreener screenerTab = (BotTabScreener)curTab;
                        screenerTab.ServerType = Market.ServerType.Optimizer;
                        screenerTab.ServerUid = -1;
                        screenerTab.CommissionType = CommissionType;
                        screenerTab.CommissionValue = CommissionValue;
                        screenerTab.ManualPositionSupportFromOptimizer = ManualControl;
                        screenerTab.TryLoadTabs();
                        screenerTab.NeedToReloadTabs = true;
                        screenerTab.TryReLoadTabs();
                    }
                }

                UpdateServerToSettings();

                if (StrategyChangedEvent != null)
                {
                    StrategyChangedEvent();
                }
            }
            catch (Exception ex)
            {
                SendLogMessage("Can`t create bot " + _strategyName + " Exception: " + ex.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// робот для оптимизации создан или пересоздан (нужно для перерисовки UI)
        /// </summary>
        public event Action StrategyChangedEvent;

        /// <summary>
        /// пересчитаны фазы оптимизации (нужно для перерисовки UI)
        /// </summary>
        public event Action PhasesChangedEvent;

        /// <summary>
        /// изменились параметры оптимизации (нужно для перерисовки UI)
        /// </summary>
        public event Action ParametersChangedEvent;

        public void NotifyParametersChanged()
        {
            if (ParametersChangedEvent != null)
            {
                ParametersChangedEvent();
            }
        }

        public void UpdateServerToSettings()
        {
            List<Market.Servers.IServer> servers = ServerMaster.GetServers();

            for (int i = 0; servers != null && i < servers.Count; i++)
            {
                if (servers[i].ServerType != ServerType.Optimizer)
                {
                    continue;
                }
                OptimizerServer curServer = (OptimizerServer)servers[i];

                if (curServer.NumberServer == -1)
                {

                    ServerMaster.RemoveOptimizerServer(curServer);
                    break;
                }
            }

            ServerToTestBot = ServerMaster.CreateNextOptimizerServer(Storage, -1, 10000);
            ServerToTestBot.MyRobot = BotToTest;
        }

        public void CopyManualSupportSettings(BotManualControl manualControlTo)
        {

            manualControlTo.DoubleExitIsOn = ManualControl.DoubleExitIsOn;
            manualControlTo.DoubleExitSlippage = ManualControl.DoubleExitSlippage;
            manualControlTo.OrderTypeTime = ManualControl.OrderTypeTime;
            manualControlTo.ProfitDistance = ManualControl.ProfitDistance;
            manualControlTo.ProfitIsOn = ManualControl.ProfitIsOn;
            manualControlTo.ProfitSlippage = ManualControl.ProfitSlippage;
            manualControlTo.SecondToClose = ManualControl.SecondToClose;
            manualControlTo.SecondToCloseIsOn = ManualControl.SecondToCloseIsOn;
            manualControlTo.SecondToOpen = ManualControl.SecondToOpen;
            manualControlTo.SecondToOpenIsOn = ManualControl.SecondToOpenIsOn;
            manualControlTo.SetbackToCloseIsOn = ManualControl.SetbackToCloseIsOn;
            manualControlTo.SetbackToClosePosition = ManualControl.SetbackToClosePosition;
            manualControlTo.SetbackToOpenIsOn = ManualControl.SetbackToOpenIsOn;
            manualControlTo.SetbackToOpenPosition = ManualControl.SetbackToOpenPosition;
            manualControlTo.StopDistance = ManualControl.StopDistance;
            manualControlTo.StopIsOn = ManualControl.StopIsOn;
            manualControlTo.StopSlippage = ManualControl.StopSlippage;
            manualControlTo.TypeDoubleExitOrder = ManualControl.TypeDoubleExitOrder;
            manualControlTo.ValuesType = ManualControl.ValuesType;

        }

        #endregion

        #region Trade servers settings

        public OrderExecutionType OrderExecutionType
        {
            get { return _orderExecutionType; }
            set
            {
                _orderExecutionType = value;
                Save();
            }
        }
        private OrderExecutionType _orderExecutionType;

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
                Save();
            }
        }

        public int SlippageToSimpleOrder
        {
            get { return _slippageToSimpleOrder; }
            set
            {
                if (_slippageToSimpleOrder == value)
                {
                    return;
                }

                _slippageToSimpleOrder = value;
                Save();
            }
        }
        private int _slippageToSimpleOrder;

        public int SlippageToStopOrder
        {
            get { return _slippageToStopOrder; }
            set
            {
                if (_slippageToStopOrder == value)
                {
                    return;
                }

                _slippageToStopOrder = value;
                Save();
            }
        }
        private int _slippageToStopOrder;

        public decimal StartDeposit
        {
            get { return _startDeposit; }
            set
            {
                _startDeposit = value;
                Save();

                if (TradeSettingsChangedEvent != null)
                {
                    TradeSettingsChangedEvent();
                }
            }
        }
        private decimal _startDeposit;

        public CommissionType CommissionType
        {
            get => _commissionType;
            set
            {
                if (_commissionType == value)
                {
                    return;
                }

                _commissionType = value;
                Save();
                UpdateBotManualControlSettings();

                if (TradeSettingsChangedEvent != null)
                {
                    TradeSettingsChangedEvent();
                }
            }
        }
        private CommissionType _commissionType;

        public decimal CommissionValue
        {
            get => _commissionValue;
            set
            {
                if (_commissionValue == value)
                {
                    return;
                }

                _commissionValue = value;
                Save();
                UpdateBotManualControlSettings();

                if (TradeSettingsChangedEvent != null)
                {
                    TradeSettingsChangedEvent();
                }
            }
        }
        private decimal _commissionValue;

        /// <summary>
        /// изменились настройки исполнения (депозит, комиссия) — нужно для перерисовки UI
        /// </summary>
        public event Action TradeSettingsChangedEvent;

        #endregion

        #region Clearing system 

        public List<OrderClearing> ClearingTimes = new List<OrderClearing>();

        public void SaveClearingInfo()
        {
            lock (_settingsWriteLock)
            {
                try
                {
                    // A local reference keeps the loop atomic against a field reassignment mid-save.
                    List<OrderClearing> clearings = ClearingTimes;
                    using (StreamWriter writer = new StreamWriter(@"Engine\" + @"OptimizerMasterClearings.txt", false))
                    {
                        for (int i = 0; i < clearings.Count; i++)
                        {
                            writer.WriteLine(clearings[i].GetSaveString());
                        }

                        writer.Close();
                    }
                }
                catch (Exception)
                {
                    // ignored
                }
            }
        }

        private void LoadClearingInfo()
        {
            if (!File.Exists(@"Engine\" + @"OptimizerMasterClearings.txt"))
            {
                return;
            }

            try
            {
                using (StreamReader reader = new StreamReader(@"Engine\" + @"OptimizerMasterClearings.txt"))
                {
                    while (reader.EndOfStream == false)
                    {
                        string str = reader.ReadLine();

                        if (str != "")
                        {
                            OrderClearing clearings = new OrderClearing();
                            clearings.SetFromString(str);
                            ClearingTimes.Add(clearings);
                        }
                    }

                    reader.Close();
                }
            }
            catch (Exception)
            {
                // ignored
            }
        }

        public void CreateNewClearing()
        {
            lock (_settingsWriteLock)
            {
                OrderClearing newClearing = new OrderClearing();

                newClearing.Time = new DateTime(2000, 1, 1, 19, 0, 0);
                ClearingTimes.Add(newClearing);
                SaveClearingInfo();
            }
        }

        public void RemoveClearing(int num)
        {
            lock (_settingsWriteLock)
            {
                if (num < 0 || num >= ClearingTimes.Count)
                {
                    return;
                }

                ClearingTimes.RemoveAt(num);
                SaveClearingInfo();
            }
        }

        #endregion

        #region Non-trade periods

        public List<NonTradePeriod> NonTradePeriods = new List<NonTradePeriod>();

        public void SaveNonTradePeriods()
        {
            lock (_settingsWriteLock)
            {
                try
                {
                    // A local reference keeps the loop atomic against a field reassignment mid-save.
                    List<NonTradePeriod> periods = NonTradePeriods;
                    using (StreamWriter writer = new StreamWriter(@"Engine\" + @"OptimizerMasterNonTradePeriods.txt", false))
                    {
                        for (int i = 0; i < periods.Count; i++)
                        {
                            writer.WriteLine(periods[i].GetSaveString());
                        }

                        writer.Close();
                    }
                }
                catch (Exception)
                {
                    // ignored
                }
            }
        }

        private void LoadNonTradePeriods()
        {
            if (!File.Exists(@"Engine\" + @"OptimizerMasterNonTradePeriods.txt"))
            {
                return;
            }

            try
            {
                using (StreamReader reader = new StreamReader(@"Engine\" + @"OptimizerMasterNonTradePeriods.txt"))
                {
                    while (reader.EndOfStream == false)
                    {
                        string str = reader.ReadLine();

                        if (str != "")
                        {
                            NonTradePeriod period = new NonTradePeriod();
                            period.SetFromString(str);
                            NonTradePeriods.Add(period);
                        }
                    }

                    reader.Close();
                }
            }
            catch (Exception)
            {
                // ignored
            }
        }

        public void CreateNewNonTradePeriod()
        {
            lock (_settingsWriteLock)
            {
                NonTradePeriod newClearing = new NonTradePeriod();

                NonTradePeriods.Add(newClearing);
                SaveNonTradePeriods();
            }
        }

        public void RemoveNonTradePeriod(int num)
        {
            lock (_settingsWriteLock)
            {
                if (num < 0 || num >= NonTradePeriods.Count)
                {
                    return;
                }

                NonTradePeriods.RemoveAt(num);
                SaveNonTradePeriods();
            }
        }

        #endregion

        #region Filters

        public decimal FilterProfitValue
        {
            get { return _filterProfitValue; }
            set
            {
                _filterProfitValue = value;
                Save();
            }
        }
        private decimal _filterProfitValue;

        public bool FilterProfitIsOn
        {
            get { return _filterProfitIsOn; }
            set
            {
                _filterProfitIsOn = value;
                Save();
            }
        }
        private bool _filterProfitIsOn;

        public decimal FilterMaxDrawDownValue
        {
            get { return _filterMaxDrawDownValue; }
            set
            {
                _filterMaxDrawDownValue = value;
                Save();
            }
        }
        private decimal _filterMaxDrawDownValue;

        public bool FilterMaxDrawDownIsOn
        {
            get { return _filterMaxDrawDownIsOn; }
            set
            {
                _filterMaxDrawDownIsOn = value;
                Save();
            }
        }
        private bool _filterMaxDrawDownIsOn;

        public decimal FilterMiddleProfitValue
        {
            get { return _filterMiddleProfitValue; }
            set
            {
                _filterMiddleProfitValue = value;
                Save();
            }
        }
        private decimal _filterMiddleProfitValue;

        public bool FilterMiddleProfitIsOn
        {
            get { return _filterMiddleProfitIsOn; }
            set
            {
                _filterMiddleProfitIsOn = value;
                Save();
            }
        }
        private bool _filterMiddleProfitIsOn;

        public decimal FilterProfitFactorValue
        {
            get { return _filterProfitFactorValue; }
            set
            {
                _filterProfitFactorValue = value;
                Save();
            }
        }
        private decimal _filterProfitFactorValue;

        public bool FilterProfitFactorIsOn
        {
            get { return _filterProfitFactorIsOn; }
            set
            {
                _filterProfitFactorIsOn = value;
                Save();
            }
        }
        private bool _filterProfitFactorIsOn;

        public int FilterDealsCountValue
        {
            get { return _filterDealsCountValue; }
            set
            {
                _filterDealsCountValue = value;
                Save();
            }
        }
        private int _filterDealsCountValue;

        public bool FilterDealsCountIsOn
        {
            get { return _filterDealsCountIsOn; }
            set
            {
                _filterDealsCountIsOn = value;
                Save();
            }
        }
        private bool _filterDealsCountIsOn;

        #endregion

        #region Optimization phases

        public bool IsAcceptedByFilter(OptimizerReport report)
        {
            if (report == null)
            {
                return false;
            }

            if (FilterMiddleProfitIsOn && report.AverageProfitPercentOneContract < FilterMiddleProfitValue)
            {
                return false;
            }

            if (FilterProfitIsOn && report.TotalProfit < FilterProfitValue)
            {
                return false;
            }

            if (FilterMaxDrawDownIsOn && report.MaxDrawDawn < FilterMaxDrawDownValue)
            {
                return false;
            }

            if (FilterProfitFactorIsOn && report.ProfitFactor < FilterProfitFactorValue)
            {
                return false;
            }

            if (FilterDealsCountIsOn && report.PositionsCount < FilterDealsCountValue)
            {
                return false;
            }

            return true;
        }

        public List<OptimizerFaze> Fazes;

        // Leaf lock for Fazes mutation and run publication; never acquire another lock inside it
        internal readonly object FazesMutationLocker = new object();

        public DateTime TimeStart
        {
            get { return _timeStart; }
            set
            {
                _timeStart = value;
                Save();

                if (DateTimeStartEndChange != null)
                {
                    DateTimeStartEndChange();
                }
            }
        }
        private DateTime _timeStart;

        public DateTime TimeEnd
        {
            get { return _timeEnd; }
            set
            {
                _timeEnd = value;
                Save();
                if (DateTimeStartEndChange != null)
                {
                    DateTimeStartEndChange();
                }
            }
        }
        private DateTime _timeEnd;

        public decimal PercentOnFiltration
        {
            get { return _percentOnFiltration; }
            set
            {
                _percentOnFiltration = value;
                Save();
            }
        }
        private decimal _percentOnFiltration;

        public int IterationCount
        {
            get { return _iterationCount; }
            set
            {
                _iterationCount = value;
                Save();
            }
        }

        private int _iterationCount = 1;

        public bool LastInSample
        {
            get
            {
                return _lastInSample;
            }
            set
            {
                _lastInSample = value;
                Save();
            }
        }

        private bool _lastInSample;

        private decimal GetInSampleRecurs(decimal curLengthInSample, int fazeCount, bool lastInSample, int allDays)
        {
            // х = Y + Y/P * С;
            // x - общая длинна в днях. Уже известна
            // Y - длинна InSample
            // P - процент OutOfSample от InSample
            // C - количество отрезков

            decimal outOfSampleLength = curLengthInSample * (_percentOnFiltration / 100);

            int count = fazeCount;

            if (lastInSample)
            {
                count--;
            }

            int allLength = Convert.ToInt32(curLengthInSample + outOfSampleLength * count);

            if (allLength > allDays)
            {
                if (Convert.ToDecimal(allLength) / allDays > 1.2m)
                {
                    if (curLengthInSample > 1000)
                    {
                        curLengthInSample -= 10;
                    }
                    else
                    {
                        curLengthInSample -= 5;
                    }
                }

                curLengthInSample--;
                return GetInSampleRecurs(curLengthInSample, fazeCount, lastInSample, allDays);
            }
            else
            {
                return curLengthInSample;
            }
        }

        public void ReloadFazes()
        {
            int fazeCount = IterationCount;

            if (fazeCount < 1)
            {
                fazeCount = 1;
            }

            if (TimeEnd == DateTime.MinValue ||
                TimeStart == DateTime.MinValue)
            {
                SendLogMessage(OsLocalization.Optimizer.Message12, LogMessageType.System);
                return;
            }

            int dayAll = Convert.ToInt32((TimeEnd - TimeStart).TotalDays);

            if (dayAll < 2)
            {
                SendLogMessage(OsLocalization.Optimizer.Message12, LogMessageType.System);
                return;
            }

            int daysOnInSample = (int)GetInSampleRecurs(dayAll, fazeCount, _lastInSample, dayAll);

            int daysOnForward = Convert.ToInt32(daysOnInSample * (_percentOnFiltration / 100));

            Fazes = new List<OptimizerFaze>();

            DateTime time = _timeStart;

            for (int i = 0; i < fazeCount; i++)
            {
                OptimizerFaze newFaze = new OptimizerFaze();
                newFaze.TypeFaze = OptimizerFazeType.InSample;
                newFaze.TimeStart = time;
                newFaze.TimeEnd = time.AddDays(daysOnInSample);
                time = time.AddDays(daysOnForward);
                newFaze.Days = daysOnInSample;
                Fazes.Add(newFaze);

                if (_lastInSample
                    && i + 1 == fazeCount)
                {
                    newFaze.Days = daysOnInSample;
                    break;
                }

                OptimizerFaze newFazeOut = new OptimizerFaze();
                newFazeOut.TypeFaze = OptimizerFazeType.OutOfSample;
                newFazeOut.TimeStart = newFaze.TimeStart.AddDays(daysOnInSample);
                newFazeOut.TimeEnd = newFazeOut.TimeStart.AddDays(daysOnForward);
                newFazeOut.TimeStart = newFazeOut.TimeStart.AddDays(1);
                newFazeOut.Days = daysOnForward;
                Fazes.Add(newFazeOut);
            }

            for (int i = 0; i < Fazes.Count; i++)
            {
                if (Fazes[i].Days <= 0)
                {
                    SendLogMessage(OsLocalization.Optimizer.Label50, LogMessageType.Error);
                    Fazes = new List<OptimizerFaze>();
                    return;
                }
            }

            if (PhasesChangedEvent != null)
            {
                PhasesChangedEvent();
            }


            /*while (DaysInFazes(Fazes) != dayAll)
            {
                int daysGone = DaysInFazes(Fazes) - dayAll;

                for (int i = 0; i < Fazes.Count && daysGone != 0; i++)
                {

                    if (daysGone > 0)
                    {
                        Fazes[i].Days--;
                        if (Fazes[i].TypeFaze == OptimizerFazeType.InSample &&
                            i + 1 != Fazes.Count)
                        {
                            Fazes[i + 1].TimeStart = Fazes[i + 1].TimeStart.AddDays(-1);
                        }
                        else
                        {
                            Fazes[i].TimeStart = Fazes[i].TimeStart.AddDays(-1);
                        }
                        daysGone--;
                    }
                    else if (daysGone < 0)
                    {
                        Fazes[i].Days++;
                        if (Fazes[i].TypeFaze == OptimizerFazeType.InSample && 
                            i + 1 != Fazes.Count)
                        {
                            Fazes[i + 1].TimeStart = Fazes[i + 1].TimeStart.AddDays(+1);
                        }
                        else
                        {
                            Fazes[i].TimeStart = Fazes[i].TimeStart.AddDays(+1);
                        }
                        daysGone++;
                    }
                }
            }*/
        }

        public event Action DateTimeStartEndChange;

        #endregion

        #region Optimization parameters

        public List<IIStrategyParameter> Parameters
        {
            get
            {
                if (string.IsNullOrEmpty(_strategyName))
                {
                    return null;
                }

                BotPanel bot = BotFactory.GetStrategyForName(_strategyName, "", StartProgram.IsOsOptimizer, _isScript);

                if (bot == null)
                {
                    return null;
                }

                if (bot.Parameters == null ||
                    bot.Parameters.Count == 0)
                {
                    return null;
                }

                // Пересборка общего списка под локом: конкурентный пересчёт не должен увидеть
                // частично очищенное или null-состояние (BUG-0341)
                lock (ParametersLock)
                {
                    if (_parameters != null)
                    {
                        _parameters.Clear();
                        _parameters = null;
                    }

                    _parameters = new List<IIStrategyParameter>();

                    for (int i = 0; i < bot.Parameters.Count; i++)
                    {
                        _parameters.Add(bot.Parameters[i]);
                    }

                    for (int i = 0; i < _parameters.Count; i++)
                    {
                        GetValueParameterSaveByUser(_parameters[i]);
                    }
                }

                bot.Delete();

                return _parameters;
            }
        }

        public List<IIStrategyParameter> ParametersStandard
        {
            get
            {
                if (string.IsNullOrEmpty(_strategyName))
                {
                    return null;
                }

                BotPanel bot = BotFactory.GetStrategyForName(_strategyName, "", StartProgram.IsOsOptimizer, _isScript);

                if (bot == null)
                {
                    return null;
                }

                if (bot.Parameters == null ||
                    bot.Parameters.Count == 0)
                {
                    return null;
                }

                // То же, что в Parameters: пересборка общего списка под локом (BUG-0341)
                lock (ParametersLock)
                {
                    if (_parameters != null)
                    {
                        _parameters.Clear();
                        _parameters = null;
                    }

                    _parameters = new List<IIStrategyParameter>();

                    for (int i = 0; i < bot.Parameters.Count; i++)
                    {
                        _parameters.Add(bot.Parameters[i]);
                    }
                }

                return _parameters;
            }
        }

        // Сериализация сетки параметров оптимизатора: пересчёт BotCountOneFaze мутирует живые
        // объекты, а геттеры пересобирают поля; без лока счёт и файлы стандартов рвались на
        // склейке (BUG-0341). UI-вызовов и _locker под ним нет. Вложенность односторонняя: Error-ветка
        // гейта cap(>5 000 000) в BotCountOneFaze идёт через SendLogMessage в Log.ProcessMessage
        // под lock(_lastErrorMessagesLock) (кольцо ошибок, BUG-0321); обратно в ParametersLock кольцо
        // не входит — цикла нет.
        public readonly object ParametersLock = new object();

        // Writers of all settings files take this lock. Lock order: ParametersLock -> _settingsWriteLock.
        private readonly object _settingsWriteLock = new object();

        private List<IIStrategyParameter> _parameters;

        private void GetValueParameterSaveByUser(IIStrategyParameter parameter)
        {
            if (!File.Exists(@"Engine\" + _strategyName + @"_StandartOptimizerParameters.txt"))
            {
                return;
            }
            try
            {
                using (StreamReader reader = new StreamReader(@"Engine\" + _strategyName + @"_StandartOptimizerParameters.txt"))
                {
                    while (!reader.EndOfStream)
                    {
                        string[] save = reader.ReadLine().Split('#');

                        if (save[0] == parameter.Name)
                        {
                            parameter.LoadParamFromString(save);
                        }
                    }
                    reader.Close();
                }
            }
            catch (Exception)
            {
                // ignore
            }
        }

        public void SaveStandardParameters()
        {
            // Снимок живых параметров для файла стандартов под локом: конкурентный пересчёт,
            // сбрасывающий значения в Start, не должен вклиниться в середину записи (BUG-0341)
            lock (ParametersLock)
            {
                lock (_settingsWriteLock)
                {
                    if (_parameters == null ||
                        _parameters.Count == 0)
                    {
                        return;
                    }

                    try
                    {
                        // Сериализация в .tmp под тем же локом: обрыв посреди записи
                        // оставляет предыдущий файл целым (BUG-0404)
                        WriteFileAtomic(@"Engine\" + _strategyName + @"_StandartOptimizerParameters.txt",
                            writer =>
                            {
                                for (int i = 0; i < _parameters.Count; i++)
                                {
                                    writer.WriteLine(_parameters[i].GetStringToSave());
                                }
                            });
                    }
                    catch (Exception error)
                    {
                        SendLogMessage(error.ToString(), LogMessageType.Error);
                    }

                    SaveParametersOnOffByStrategy();
                }
            }
        }

        public List<bool> ParametersOn
        {
            get
            {
                // Публикация нового списка флагов под локом: переходное пустое/all-false
                // состояние не должно попадаться конкурентному пересчёту (BUG-0341)
                List<bool> result;
                lock (ParametersLock)
                {
                    _parametersOn = new List<bool>();
                    for (int i = 0; _parameters != null && i < _parameters.Count; i++)
                    {
                        _parametersOn.Add(false);
                    }

                    List<bool> parametersOnSaveBefore = GetParametersOnOffByStrategy();

                    if (parametersOnSaveBefore != null &&
                        parametersOnSaveBefore.Count == _parametersOn.Count)
                    {
                        _parametersOn = parametersOnSaveBefore;
                    }

                    result = _parametersOn;
                }

                return result;
            }
        }
        private List<bool> _parametersOn;

        private List<bool> GetParametersOnOffByStrategy()
        {
            List<bool> result = new List<bool>();

            if (!File.Exists(@"Engine\" + _strategyName + @"_StandartOptimizerParametersOnOff.txt"))
            {
                return result;
            }
            try
            {
                using (StreamReader reader = new StreamReader(@"Engine\" + _strategyName + @"_StandartOptimizerParametersOnOff.txt"))
                {
                    while (!reader.EndOfStream)
                    {
                        result.Add(Convert.ToBoolean(reader.ReadLine()));
                    }
                    reader.Close();
                }
            }
            catch (Exception)
            {
                // ignore
            }

            return result;
        }

        private void SaveParametersOnOffByStrategy()
        {
            lock (_settingsWriteLock)
            {
                if (_parametersOn == null ||
                   _parametersOn.Count == 0)
                {
                    return;
                }

                try
                {
                    WriteFileAtomic(@"Engine\" + _strategyName + @"_StandartOptimizerParametersOnOff.txt",
                        writer =>
                        {
                            for (int i = 0; i < _parametersOn.Count; i++)
                            {
                                writer.WriteLine(_parametersOn[i].ToString());
                            }
                        });
                }
                catch (Exception error)
                {
                    SendLogMessage(error.ToString(), LogMessageType.Error);
                }
            }
        }

        #endregion

        #region Start optimization algorithm

        public OptimizerExecutor _optimizerExecutor;

        public event Action RunStartedEvent;

        public bool Start()
        {
            if (CheckReadyData() == false)
            {
                return false;
            }

            if (_optimizerExecutor.Start(_parametersOn, _parameters))
            {
                ProgressBarStatuses = new List<ProgressBarStatus>();
                PrimeProgressBarStatus = new ProgressBarStatus();
                return true;
            }

            return false;
        }

        public void Stop()
        {
            _optimizerExecutor.Stop();
        }

        /// <summary>
        /// проверки готовности к оптимизации без модальных окон (для MCP API)
        /// </summary>
        public List<string> CheckReadyDataHeadless()
        {
            List<string> errors = new List<string>();

            // хранилище проверяем первым, чтобы не читать SecuritiesTester из null
            if ((string.IsNullOrEmpty(Storage.ActiveSet)
                && Storage.SourceDataType == TesterSourceDataType.Set)
                || Storage.SecuritiesTester == null
                || Storage.SecuritiesTester.Count == 0)
            {
                errors.Add("Data storage is empty. Configure the data source (optimizer_data_set_config)");
            }

            if (Fazes == null || Fazes.Count == 0)
            {
                errors.Add("Optimization phases are not created. Rebuild phases (optimizer_phases_set)");
            }

            if (BotToTest == null)
            {
                errors.Add("Optimization robot is not loaded (optimizer_bot_set)");
            }
            else if (errors.Count == 0)
            {
                List<IIBotTab> sources = BotToTest.GetTabs();
                bool noDataFull = true;

                for (int i = 0; i < sources.Count; i++)
                {
                    if (sources[i].TabType == BotTabType.Simple)
                    {
                        BotTabSimple simple = (BotTabSimple)sources[i];

                        if (string.IsNullOrEmpty(simple.Connector.SecurityName) == false)
                        {
                            noDataFull = false;

                            if (HaveSecurityAndTfInStorageHeadless(
                                simple.Connector.SecurityName, simple.Connector.TimeFrame) == false)
                            {
                                errors.Add($"No data in storage for {simple.Connector.SecurityName} {simple.Connector.TimeFrame}");
                            }
                            else if (HaveCandlesInPhasesHeadless(
                                simple.Connector.SecurityName, simple.Connector.TimeFrame) == false)
                            {
                                errors.Add($"No data in storage for {simple.Connector.SecurityName} {simple.Connector.TimeFrame} within optimization phases");
                            }
                        }
                    }
                    else if (sources[i].TabType == BotTabType.Index)
                    {
                        BotTabIndex index = (BotTabIndex)sources[i];

                        if (index.Tabs != null && index.Tabs.Count > 0)
                        {
                            noDataFull = false;

                            for (int i2 = 0; i2 < index.Tabs.Count; i2++)
                            {
                                if (HaveSecurityAndTfInStorageHeadless(
                                    index.Tabs[i2].SecurityName, index.Tabs[i2].TimeFrame) == false)
                                {
                                    errors.Add($"No data in storage for {index.Tabs[i2].SecurityName} {index.Tabs[i2].TimeFrame}");
                                }
                                else if (HaveCandlesInPhasesHeadless(
                                    index.Tabs[i2].SecurityName, index.Tabs[i2].TimeFrame) == false)
                                {
                                    errors.Add($"No data in storage for {index.Tabs[i2].SecurityName} {index.Tabs[i2].TimeFrame} within optimization phases");
                                }
                            }
                        }
                    }
                    else if (sources[i].TabType == BotTabType.Screener)
                    {
                        BotTabScreener screener = (BotTabScreener)sources[i];

                        if (screener.Tabs != null && screener.Tabs.Count > 0)
                        {
                            noDataFull = false;

                            for (int i2 = 0; i2 < screener.Tabs.Count; i2++)
                            {
                                if (HaveSecurityAndTfInStorageHeadless(
                                    screener.Tabs[i2].Connector.SecurityName, screener.Tabs[i2].Connector.TimeFrame) == false)
                                {
                                    errors.Add($"No data in storage for {screener.Tabs[i2].Connector.SecurityName} {screener.Tabs[i2].Connector.TimeFrame}");
                                }
                                else if (HaveCandlesInPhasesHeadless(
                                    screener.Tabs[i2].Connector.SecurityName, screener.Tabs[i2].Connector.TimeFrame) == false)
                                {
                                    errors.Add($"No data in storage for {screener.Tabs[i2].Connector.SecurityName} {screener.Tabs[i2].Connector.TimeFrame} within optimization phases");
                                }
                            }
                        }
                    }
                }

                if (noDataFull == true)
                {
                    errors.Add("No securities configured in robot tabs");
                }
            }

            if (string.IsNullOrEmpty(_strategyName))
            {
                errors.Add("No strategy selected (optimizer_bot_set)");
            }

            if (_parametersOn == null || _parameters == null)
            {
                errors.Add("Optimization parameters are not loaded");
            }
            else
            {
                bool onParametersReady = false;

                for (int i = 0; i < _parametersOn.Count; i++)
                {
                    if (_parametersOn[i])
                    {
                        onParametersReady = true;
                        break;
                    }
                }

                if (onParametersReady == false)
                {
                    errors.Add("No parameters enabled for optimization (optimizer_params_set with on=true)");
                }
            }

            if (_parameters != null)
            {
                for (int i = 0; i < _parameters.Count; i++)
                {
                    if (_parameters[i].Name == "Regime" && _parameters[i].Type == StrategyParameterType.String)
                    {
                        if (((StrategyParameterString)_parameters[i]).ValueString == "Off")
                        {
                            errors.Add("Robot regime is Off");
                        }
                    }
                    else if (_parameters[i].Name == "Regime" && _parameters[i].Type == StrategyParameterType.CheckBox)
                    {
                        if (((StrategyParameterCheckBox)_parameters[i]).CheckState == System.Windows.Forms.CheckState.Unchecked)
                        {
                            errors.Add("Robot regime is Off");
                        }
                    }
                }
            }

            return errors;
        }

        private bool HaveSecurityAndTfInStorageHeadless(string secName, TimeFrame timeFrame)
        {
            if (Storage == null || Storage.SecuritiesTester == null)
            {
                return false;
            }

            for (int j = 0; j < Storage.SecuritiesTester.Count; j++)
            {
                if (TesterServer.SecurityNamesMatch(secName, Storage.SecuritiesTester[j].Security.Name)
                    && (Storage.SecuritiesTester[j].TimeFrame == timeFrame
                        || Storage.SecuritiesTester[j].TimeFrame == TimeFrame.Sec1
                        || Storage.SecuritiesTester[j].TimeFrame == TimeFrame.Tick))
                {
                    return true;
                }
            }

            return false;
        }

        private bool HaveCandlesInPhasesHeadless(string secName, TimeFrame timeFrame)
        {
            if (Storage == null || Storage.SecuritiesTester == null || Fazes == null)
            {
                return false;
            }

            // The record interval marks registered data coverage, not density. Border touch counts as covered.
            return Storage.SecuritiesTester.Any(record => record.Security != null
                && TesterServer.SecurityNamesMatch(secName, record.Security.Name)
                && (record.TimeFrame == timeFrame
                    || record.TimeFrame == TimeFrame.Sec1
                    || record.TimeFrame == TimeFrame.Tick)
                && Fazes.Any(faze => record.TimeStart <= faze.TimeEnd && record.TimeEnd >= faze.TimeStart));
        }

        /// <summary>
        /// запуск оптимизации без модальных окон (для MCP API)
        /// </summary>
        public bool StartHeadless()
        {
            if (_optimizerExecutor.Start(_parametersOn, _parameters))
            {
                ProgressBarStatuses = new List<ProgressBarStatus>();
                PrimeProgressBarStatus = new ProgressBarStatus();
                if (RunStartedEvent != null)
                {
                    RunStartedEvent();
                }
                return true;
            }

            return false;
        }

        private bool CheckReadyData()
        {
            if (Fazes == null || Fazes.Count == 0)
            {
                CustomMessageBoxUi ui = new CustomMessageBoxUi(OsLocalization.Optimizer.Message14);
                ui.ShowDialog();
                SendLogMessage(OsLocalization.Optimizer.Message14, LogMessageType.System);
                if (NeedToMoveUiToEvent != null)
                {
                    NeedToMoveUiToEvent(NeedToMoveUiTo.Fazes);
                }
                return false;
            }

            // хранилище проверяем до обращения к Storage.SecuritiesTester
            if ((string.IsNullOrEmpty(Storage.ActiveSet)
                && Storage.SourceDataType == TesterSourceDataType.Set)
                ||
                Storage.SecuritiesTester == null
                ||
                Storage.SecuritiesTester.Count == 0)
            {
                CustomMessageBoxUi ui = new CustomMessageBoxUi(OsLocalization.Optimizer.Message16);
                ui.ShowDialog();
                SendLogMessage(OsLocalization.Optimizer.Message16, LogMessageType.System);

                if (NeedToMoveUiToEvent != null)
                {
                    NeedToMoveUiToEvent(NeedToMoveUiTo.Storage);
                }
                return false;
            }

            if (BotToTest == null)
            {
                CustomMessageBoxUi ui = new CustomMessageBoxUi(OsLocalization.Optimizer.Message17);
                ui.ShowDialog();
                SendLogMessage(OsLocalization.Optimizer.Message17, LogMessageType.System);
                if (NeedToMoveUiToEvent != null)
                {
                    NeedToMoveUiToEvent(NeedToMoveUiTo.NameStrategy);
                }
                return false;
            }

            List<IIBotTab> sources = BotToTest.GetTabs();

            // проверяем наличие данных в источниках

            bool noDataFull = true;
            bool noDataInOneSource = false;

            for (int i = 0; i < sources.Count; i++)
            {
                if (sources[i].TabType == BotTabType.Simple)
                {// BotTabSimple
                    BotTabSimple simple = (BotTabSimple)sources[i];

                    if (string.IsNullOrEmpty(simple.Connector.SecurityName) == false)
                    {
                        noDataFull = false;
                        if (HaveSecurityAndTfInStorage(
                            simple.Connector.SecurityName, simple.Connector.TimeFrame) == false)
                        {
                            return false;
                        }
                    }
                    else
                    {
                        noDataInOneSource = true;
                    }
                }
                else if (sources[i].TabType == BotTabType.Index)
                {// BotTabIndex
                    BotTabIndex index = (BotTabIndex)sources[i];

                    if (index.Tabs == null ||
                        index.Tabs.Count == 0)
                    {
                        noDataInOneSource = true;
                    }
                    else
                    {
                        noDataFull = false;

                        for (int i2 = 0; i2 < index.Tabs.Count; i2++)
                        {
                            if (HaveSecurityAndTfInStorage(
                                index.Tabs[i2].SecurityName, index.Tabs[i2].TimeFrame) == false)
                            {
                                return false;
                            }
                        }
                    }
                }
                else if (sources[i].TabType == BotTabType.Screener)
                {// BotTabScreener
                    BotTabScreener screener = (BotTabScreener)sources[i];

                    if (screener.Tabs == null ||
                        screener.Tabs.Count == 0)
                    {
                        noDataInOneSource = true;
                    }
                    else
                    {
                        noDataFull = false;

                        for (int i2 = 0; i2 < screener.Tabs.Count; i2++)
                        {
                            if (HaveSecurityAndTfInStorage(
                                screener.Tabs[i2].Connector.SecurityName, screener.Tabs[i2].Connector.TimeFrame) == false)
                            {
                                return false;
                            }
                        }
                    }
                }
            }

            if (noDataFull == true)
            { // данные полность не подключены
                CustomMessageBoxUi ui = new CustomMessageBoxUi(OsLocalization.Optimizer.Message15);
                ui.ShowDialog();
                SendLogMessage(OsLocalization.Optimizer.Message15, LogMessageType.System);
                if (NeedToMoveUiToEvent != null)
                {
                    NeedToMoveUiToEvent(NeedToMoveUiTo.TabsAndTimeFrames);
                }
                return false;
            }

            if(noDataInOneSource == true)
            {
                AcceptDialogUi ui = new AcceptDialogUi(OsLocalization.Market.Message103);

                ui.ShowDialog();

                if (ui.UserAcceptAction == false)
                {
                    return false;
                }
            }

            if (string.IsNullOrEmpty(_strategyName))
            {
                CustomMessageBoxUi ui = new CustomMessageBoxUi(OsLocalization.Optimizer.Message17);
                ui.ShowDialog();
                SendLogMessage(OsLocalization.Optimizer.Message17, LogMessageType.System);
                if (NeedToMoveUiToEvent != null)
                {
                    NeedToMoveUiToEvent(NeedToMoveUiTo.NameStrategy);
                }
                return false;
            }

            bool onParametersReady = false;

            if(_parametersOn == null)
            {
                CustomMessageBoxUi ui = new CustomMessageBoxUi(OsLocalization.Optimizer.Message44);
                ui.ShowDialog();
                return false;
            }

            for (int i = 0; i < _parametersOn.Count; i++)
            {
                if (_parametersOn[i])
                {
                    onParametersReady = true;
                    break;
                }
            }

            if (onParametersReady == false)
            {
                CustomMessageBoxUi ui = new CustomMessageBoxUi(OsLocalization.Optimizer.Message18);
                ui.ShowDialog();
                SendLogMessage(OsLocalization.Optimizer.Message18, LogMessageType.System);
                if (NeedToMoveUiToEvent != null)
                {

                    NeedToMoveUiToEvent(NeedToMoveUiTo.Parameters);
                }
                return false;
            }

            if (_parameters == null)
            {
                CustomMessageBoxUi ui = new CustomMessageBoxUi(OsLocalization.Optimizer.Message44);
                ui.ShowDialog();
                SendLogMessage(OsLocalization.Optimizer.Message44, LogMessageType.System);

                if (NeedToMoveUiToEvent != null)
                {
                    NeedToMoveUiToEvent(NeedToMoveUiTo.Parameters);
                }
                return false;
            }

            // проверка наличия и состояния параметра Regime 
            bool onRgimeOff = false;

            for (int i = 0; i < _parameters.Count; i++)
            {
                if (_parameters[i].Name == "Regime" && _parameters[i].Type == StrategyParameterType.String)
                {
                    if (((StrategyParameterString)_parameters[i]).ValueString == "Off")
                    {
                        onRgimeOff = true;
                    }
                }

                else if (_parameters[i].Name == "Regime" && _parameters[i].Type == StrategyParameterType.CheckBox)
                {
                    if (((StrategyParameterCheckBox)_parameters[i]).CheckState == System.Windows.Forms.CheckState.Unchecked)
                    {
                        onRgimeOff = true;
                    }
                }
            }

            if (onRgimeOff == true)
            {
                CustomMessageBoxUi ui = new CustomMessageBoxUi(OsLocalization.Optimizer.Message41);
                ui.ShowDialog();
                SendLogMessage(OsLocalization.Optimizer.Message41, LogMessageType.System);
                if (NeedToMoveUiToEvent != null)
                {
                    NeedToMoveUiToEvent(NeedToMoveUiTo.RegimeRow);
                }
                return false;
            }
            // Regime / конец

            return true;
        }

        private bool HaveSecurityAndTfInStorage(string secName, TimeFrame timeFrame)
        {
            if (Storage == null || Storage.SecuritiesTester == null)
            {
                return false;
            }

            // проверяем наличие тайм-фрейма в обойме

            bool isInArray = false;

            for (int j = 0; j < Storage.SecuritiesTester.Count; j++)
            {
                if (TesterServer.SecurityNamesMatch(secName, Storage.SecuritiesTester[j].Security.Name)
                    &&
                    (Storage.SecuritiesTester[j].TimeFrame == timeFrame
                    || Storage.SecuritiesTester[j].TimeFrame == TimeFrame.Sec1
                    || Storage.SecuritiesTester[j].TimeFrame == TimeFrame.Tick))
                {
                    isInArray = true;
                }
            }

            if (isInArray == false)
            {
                CustomMessageBoxUi ui = new CustomMessageBoxUi(OsLocalization.Optimizer.Message43);
                ui.ShowDialog();
                SendLogMessage(OsLocalization.Optimizer.Message43, LogMessageType.System);

                if (NeedToMoveUiToEvent != null)
                {
                    NeedToMoveUiToEvent(NeedToMoveUiTo.NameStrategy);
                }
                return false;
            }

            return true;
        }

        private void _optimizerExecutor_NeedToMoveUiToEvent(NeedToMoveUiTo moveUiTo)
        {
            if (NeedToMoveUiToEvent != null)
            {
                NeedToMoveUiToEvent(moveUiTo);
            }
        }

        public event Action<NeedToMoveUiTo> NeedToMoveUiToEvent;

        #endregion

        #region One bot test

        // The UI dialog text is chosen from the cause reported when TestBot returned null
        public OptimizerExecutor.TestBotNullReason LastTestBotNullReason
        {
            get { return _optimizerExecutor.LastTestBotNullReason; }
        }

        public BotPanel TestBot(OptimizerFazeReport faze, OptimizerReport report)
        {
            if (_aloneTestIsOver == false)
            {
                _optimizerExecutor.LastTestBotNullReason = OptimizerExecutor.TestBotNullReason.SingleTestRunning;
                return null;
            }

            _resultBotAloneTest = null;

            _aloneTestIsOver = false;

            _fazeToTestAloneTest = faze;
            _reportToTestAloneTest = report;
            _awaitUiMasterAloneTest = new AwaitObject(OsLocalization.Optimizer.Label52, 100, 0, true);

            Task.Run(RunAloneBotTest);

            AwaitUi ui = new AwaitUi(_awaitUiMasterAloneTest);
            ui.ShowDialog();

            Thread.Sleep(500);

            return _resultBotAloneTest;
        }

        private OptimizerFazeReport _fazeToTestAloneTest;

        private OptimizerReport _reportToTestAloneTest;

        private AwaitObject _awaitUiMasterAloneTest;

        private BotPanel _resultBotAloneTest;

        private bool _aloneTestIsOver = true;

        private async void RunAloneBotTest()
        {
            try
            {
                await Task.Delay(2000);
                _resultBotAloneTest =
                    _optimizerExecutor.TestBot(_fazeToTestAloneTest, _reportToTestAloneTest,
                    StartProgram.IsTester, _awaitUiMasterAloneTest);
            }
            catch (Exception error)
            {
                SendLogMessage(error.ToString(), LogMessageType.Error);
            }
            finally
            {
                // Without this the latch and the modal await window survive any worker exception forever
                _aloneTestIsOver = true;

                if (_awaitUiMasterAloneTest != null && _awaitUiMasterAloneTest.IsDisposed == false)
                {
                    _awaitUiMasterAloneTest.Dispose();
                }
            }
        }

        #endregion

        #region Log

        private Log _log;

        public void StartPaintLog(WindowsFormsHost logHost)
        {
            _log.StartPaint(logHost);
        }

        public void SendLogMessage(string message, LogMessageType type)
        {
            if (LogMessageEvent != null)
            {
                LogMessageEvent(message, type);
            }
        }

        public event Action<string, LogMessageType> LogMessageEvent;

        #endregion
    }

    public class ProgressBarStatus
    {
        public int CurrentValue;

        public int MaxValue;

        public int Num;

        public bool IsFinalized;
    }

    public class OptimizerFaze
    {
        public OptimizerFazeType TypeFaze;

        public DateTime TimeStart
        {
            get { return _timeStart; }
            set
            {
                _timeStart = value;
                Days = Convert.ToInt32((TimeEnd - _timeStart).TotalDays);
            }
        }
        private DateTime _timeStart;

        public DateTime TimeEnd
        {
            get { return _timeEnd; }
            set
            {
                _timeEnd = value;
                Days = Convert.ToInt32((value - TimeStart).TotalDays);
            }
        }
        private DateTime _timeEnd;

        public int Days;

        public string GetSaveString()
        {
            string result = "";

            result += TypeFaze.ToString() + "%";

            result += _timeStart.ToString(CultureInfo.InvariantCulture) + "%";

            result += _timeEnd.ToString(CultureInfo.InvariantCulture) + "%";

            result += Days.ToString() + "%";

            return result;
        }

        public void LoadFromString(string saveStr)
        {
            string[] str = saveStr.Split('%');

            Enum.TryParse(str[0], out TypeFaze);

            _timeStart = Convert.ToDateTime(str[1], CultureInfo.InvariantCulture);

            _timeEnd = Convert.ToDateTime(str[2], CultureInfo.InvariantCulture);

            Days = Convert.ToInt32(str[3]);
        }

    }

    public enum OptimizerFazeType
    {
        InSample,

        OutOfSample
    }

    public class TabSimpleEndTimeFrame
    {
        public int NumberOfTab;

        public string NameSecurity;

        public TimeFrame TimeFrame;

        public string GetSaveString()
        {
            string result = "";
            result += NumberOfTab + "%";
            result += NameSecurity + "%";
            result += TimeFrame;

            return result;
        }

        public void SetFromString(string saveStr)
        {
            string[] str = saveStr.Split('%');

            NumberOfTab = Convert.ToInt32(str[0]);
            NameSecurity = str[1];
            Enum.TryParse(str[2], out TimeFrame);
        }
    }

    public class TabIndexEndTimeFrame
    {
        public int NumberOfTab;

        public List<string> NamesSecurity = new List<string>();

        public TimeFrame TimeFrame;

        public string Formula;

        public string GetSaveString()
        {
            string result = "";
            result += NumberOfTab + "%";
            result += TimeFrame + "%";
            result += Formula + "%";

            for (int i = 0; i < NamesSecurity.Count; i++)
            {
                result += NamesSecurity[i];

                if (i + 1 != NamesSecurity.Count)
                {
                    result += "^";
                }
            }

            return result;
        }

        public void SetFromString(string saveStr)
        {
            string[] str = saveStr.Split('%');

            NumberOfTab = Convert.ToInt32(str[0]);
            Enum.TryParse(str[1], out TimeFrame);
            Formula = str[2];

            if (str.Length > 2)
            {
                string[] secs = str[3].Split('^');

                for (int i = 0; i < secs.Length; i++)
                {
                    string sec = secs[i];
                    NamesSecurity.Add(sec);
                }
            }
        }
    }

    public enum NeedToMoveUiTo
    {
        NameStrategy,

        Fazes,

        Storage,

        TabsAndTimeFrames,

        Parameters,

        Filters,

        RegimeRow
    }
}
