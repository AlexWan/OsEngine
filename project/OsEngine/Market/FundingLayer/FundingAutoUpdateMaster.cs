/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using OsEngine.Logging;
using OsEngine.Market.FundingLayer.Binance;
using OsEngine.Market.FundingLayer.Bybit;
using OsEngine.Market.FundingLayer.Moex;

namespace OsEngine.Market.FundingLayer
{
    /// <summary>
    /// Process-wide owner of the funding auto-update loops, one independent loop per exchange (MOEX, Bybit, Binance).
    /// Each loop periodically runs an incremental download of every security of its exchange already present
    /// in the local base (Wiki/Funding), so the base stays fresh without re-downloading full history.
    /// Shared by the Tester/Optimizer funding tabs and MCP.
    /// Владелец фоновых циклов автообновления фандинга на процесс — по независимому циклу на биржу (MOEX, Bybit, Binance).
    /// Каждый цикл периодически докачивает (Incremental) все инструменты своей биржи, уже лежащие в локальной базе
    /// Wiki/Funding, не перекачивая историю целиком. Общий для вкладок фандинга Тестера/Оптимизатора и MCP.
    /// </summary>
    public static class FundingAutoUpdateMaster
    {
        private static readonly object _locker = new object();

        // per-exchange state: index 0=Moex, 1=Bybit, 2=Binance
        private static readonly bool[] _enabled = new bool[3];

        private static readonly int[] _intervalMinutes = new int[3] { 60, 60, 60 };

        private static readonly Thread[] _threads = new Thread[3];

        private static readonly DateTime?[] _lastRunUtc = new DateTime?[3];

        private static readonly FundingUpdateResult[] _lastResult = new FundingUpdateResult[3];

        private static readonly Dictionary<string, RobotAutoUpdateRequest> _robotRequests =
            new Dictionary<string, RobotAutoUpdateRequest>(StringComparer.OrdinalIgnoreCase);

        private static string _configuredRoot;

        #region Public properties

        public static bool IsEnabled(FundingExchange exchange)
        {
            int index = IndexOf(exchange);

            if (index < 0)
            {
                return false;
            }

            lock (_locker)
            {
                return _enabled[index];
            }
        }

        public static int GetIntervalMinutes(FundingExchange exchange)
        {
            int index = IndexOf(exchange);

            if (index < 0)
            {
                return 60;
            }

            lock (_locker)
            {
                return _intervalMinutes[index];
            }
        }

        public static bool IsActive(FundingExchange exchange)
        {
            int index = IndexOf(exchange);

            if (index < 0)
            {
                return false;
            }

            lock (_locker)
            {
                return IsActiveUnlocked(index);
            }
        }

        public static int GetActiveIntervalMinutes(FundingExchange exchange)
        {
            int index = IndexOf(exchange);

            if (index < 0)
            {
                return 60;
            }

            lock (_locker)
            {
                return GetActiveIntervalUnlocked(index);
            }
        }

        public static bool IsRunning(FundingExchange exchange)
        {
            int index = IndexOf(exchange);

            if (index < 0)
            {
                return false;
            }

            lock (_locker)
            {
                return _threads[index] != null && _threads[index].IsAlive;
            }
        }

        public static DateTime? GetLastRunUtc(FundingExchange exchange)
        {
            int index = IndexOf(exchange);

            if (index < 0)
            {
                return null;
            }

            lock (_locker)
            {
                return _lastRunUtc[index];
            }
        }

        public static FundingUpdateResult GetLastResult(FundingExchange exchange)
        {
            int index = IndexOf(exchange);

            if (index < 0)
            {
                return null;
            }

            lock (_locker)
            {
                return _lastResult[index];
            }
        }

        #endregion

        #region Public methods

        /// <summary>
        /// Optional override of the funding root (for offline tests). Cannot be called while any loop is running.
        /// Необязательная настройка корня базы фандинга (для офлайн-тестов). Нельзя вызывать во время работы циклов.
        /// </summary>
        public static void Configure(string fundingRoot)
        {
            lock (_locker)
            {
                for (int i = 0; i < 3; i++)
                {
                    if (_threads[i] != null && _threads[i].IsAlive)
                    {
                        throw new InvalidOperationException("Cannot configure FundingAutoUpdateMaster while auto-update is running");
                    }
                }

                _configuredRoot = fundingRoot;
                _robotRequests.Clear();
            }
        }

        /// <summary>
        /// Loads the persisted config and starts the loops of the enabled exchanges. Called on app start.
        /// Загружает сохранённый конфиг и запускает циклы включённых бирж. Вызывается при старте.
        /// </summary>
        public static void Initialize()
        {
            try
            {
                Load();

                if (IsEnabled(FundingExchange.Moex))
                {
                    Start(FundingExchange.Moex);
                }

                if (IsEnabled(FundingExchange.Bybit))
                {
                    Start(FundingExchange.Bybit);
                }

                if (IsEnabled(FundingExchange.Binance))
                {
                    Start(FundingExchange.Binance);
                }
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Sets enabled state and interval for one exchange, persists them and starts/stops that exchange's loop.
        /// Задаёт флаг и интервал для одной биржи, сохраняет их и запускает/останавливает цикл этой биржи.
        /// </summary>
        public static void SetConfig(FundingExchange exchange, bool enabled, int intervalMinutes)
        {
            int index = IndexOf(exchange);

            if (index < 0)
            {
                throw new ArgumentException("Unknown exchange");
            }

            if (intervalMinutes < 1)
            {
                throw new ArgumentException("Interval must be at least 1 minute");
            }

            lock (_locker)
            {
                _enabled[index] = enabled;
                _intervalMinutes[index] = intervalMinutes;
            }

            Save();

            if (enabled)
            {
                Start(exchange);
            }
            else
            {
                Stop(exchange);
            }
        }

        public static void SetRobotConfig(string robotId, FundingExchange exchange, bool enabled, int intervalMinutes)
        {
            SetRobotConfigs(robotId, new List<FundingExchange> { exchange }, enabled, intervalMinutes);
        }

        /// <summary>
        /// Synchronizes all auto-update exchanges requested by one robot. Missing exchanges are removed only for this robot.
        /// Синхронизирует все биржи автообновления одного робота. Отсутствующие биржи удаляются только у этого робота.
        /// </summary>
        public static void SetRobotConfigs(string robotId, List<FundingExchange> exchanges, bool enabled, int intervalMinutes)
        {
            if (string.IsNullOrWhiteSpace(robotId))
            {
                throw new ArgumentException("Robot id is empty");
            }

            if (intervalMinutes < 1)
            {
                throw new ArgumentException("Interval must be at least 1 minute");
            }

            HashSet<FundingExchange> requested = new HashSet<FundingExchange>();

            if (exchanges != null)
            {
                for (int i = 0; i < exchanges.Count; i++)
                {
                    if (IndexOf(exchanges[i]) < 0)
                    {
                        throw new ArgumentException("Unknown exchange");
                    }

                    requested.Add(exchanges[i]);
                }
            }

            lock (_locker)
            {
                List<string> keysToRemove = new List<string>();

                foreach (KeyValuePair<string, RobotAutoUpdateRequest> pair in _robotRequests)
                {
                    if (pair.Value.RobotId == robotId
                        && (enabled == false || requested.Contains(pair.Value.Exchange) == false))
                    {
                        keysToRemove.Add(pair.Key);
                    }
                }

                for (int i = 0; i < keysToRemove.Count; i++)
                {
                    _robotRequests.Remove(keysToRemove[i]);
                }

                if (enabled)
                {
                    foreach (FundingExchange exchange in requested)
                    {
                        _robotRequests[RobotRequestKey(robotId, exchange)] = new RobotAutoUpdateRequest
                        {
                            RobotId = robotId,
                            Exchange = exchange,
                            IntervalMinutes = intervalMinutes
                        };
                    }
                }
            }

            RefreshExchange(FundingExchange.Moex);
            RefreshExchange(FundingExchange.Bybit);
            RefreshExchange(FundingExchange.Binance);
        }

        public static void RemoveRobotConfig(string robotId)
        {
            if (string.IsNullOrWhiteSpace(robotId))
            {
                return;
            }

            HashSet<FundingExchange> previousExchanges = new HashSet<FundingExchange>();

            lock (_locker)
            {
                List<string> keysToRemove = new List<string>();

                foreach (KeyValuePair<string, RobotAutoUpdateRequest> pair in _robotRequests)
                {
                    if (pair.Value.RobotId == robotId)
                    {
                        keysToRemove.Add(pair.Key);
                        previousExchanges.Add(pair.Value.Exchange);
                    }
                }

                for (int i = 0; i < keysToRemove.Count; i++)
                {
                    _robotRequests.Remove(keysToRemove[i]);
                }
            }

            foreach (FundingExchange exchange in previousExchanges)
            {
                StopThreadIfInactive(exchange);
            }
        }

        /// <summary>
        /// Starts the background loop of one exchange if enabled and not already running.
        /// Запускает фоновый цикл одной биржи, если автообновление включено и ещё не запущено.
        /// </summary>
        public static void Start(FundingExchange exchange)
        {
            int index = IndexOf(exchange);

            if (index < 0)
            {
                return;
            }

            lock (_locker)
            {
                if (IsActiveUnlocked(index) == false)
                {
                    return;
                }

                if (_threads[index] != null && _threads[index].IsAlive)
                {
                    return;
                }

                _threads[index] = new Thread(() => RunLoop(exchange));
                _threads[index].IsBackground = true;
                _threads[index].Name = "FundingAutoUpdate_" + exchange;
                _threads[index].Start();
            }
        }

        /// <summary>
        /// Disables auto-update of one exchange and waits briefly for its loop thread to exit.
        /// Выключает автообновление одной биржи и кратко ждёт завершения потока её цикла.
        /// </summary>
        public static void Stop(FundingExchange exchange)
        {
            int index = IndexOf(exchange);

            if (index < 0)
            {
                return;
            }

            lock (_locker)
            {
                _enabled[index] = false;
            }

            StopThreadIfInactive(exchange);
        }

        /// <summary>
        /// Builds incremental download requests for every security of one exchange present in the local base.
        /// Строит Incremental-запросы для всех инструментов одной биржи, уже лежащих в локальной базе.
        /// </summary>
        public static List<FundingUpdateRequest> BuildRequests(FundingExchange exchange)
        {
            string root = ResolveRoot();
            List<FundingUpdateRequest> requests = new List<FundingUpdateRequest>();

            if (exchange == FundingExchange.Moex)
            {
                List<string> names = new MoexFundingStore(root).GetSecurityNames();

                for (int i = 0; i < names.Count; i++)
                {
                    requests.Add(new FundingUpdateRequest
                    {
                        Exchange = FundingExchange.Moex,
                        SecurityName = names[i],
                        SecurityClass = "",
                        Mode = FundingUpdateMode.Incremental,
                        IncludeCurrent = true,
                        From = null,
                        To = null
                    });
                }
            }
            else if (exchange == FundingExchange.Bybit)
            {
                List<string> names = new BybitFundingStore(root).GetSecurityNames();

                for (int i = 0; i < names.Count; i++)
                {
                    requests.Add(new FundingUpdateRequest
                    {
                        Exchange = FundingExchange.Bybit,
                        SecurityName = names[i],
                        SecurityClass = "",
                        Mode = FundingUpdateMode.Incremental,
                        IncludeCurrent = true,
                        From = null,
                        To = null
                    });
                }
            }
            else if (exchange == FundingExchange.Binance)
            {
                List<string> names = new BinanceFundingStore(root).GetSecurityNames();

                for (int i = 0; i < names.Count; i++)
                {
                    requests.Add(new FundingUpdateRequest
                    {
                        Exchange = FundingExchange.Binance,
                        SecurityName = names[i],
                        SecurityClass = "",
                        Mode = FundingUpdateMode.Incremental,
                        IncludeCurrent = true,
                        From = null,
                        To = null
                    });
                }
            }

            return requests;
        }

        /// <summary>
        /// Runs one auto-update cycle of one exchange: builds requests and starts a download, waiting for it to finish.
        /// Runs one tick of the loop and is also the testable entry point.
        /// Выполняет один цикл одной биржи: строит запросы и запускает закачку, дожидаясь её завершения.
        /// Один тик цикла; используется и как точка входа для офлайн-тестов.
        /// </summary>
        public static void RunOnce(FundingExchange exchange)
        {
            int index = IndexOf(exchange);

            if (index < 0)
            {
                return;
            }

            try
            {
                if (FundingUpdateMaster.IsRunning)
                {
                    return;
                }

                List<FundingUpdateRequest> requests = BuildRequests(exchange);

                if (requests.Count == 0)
                {
                    return;
                }

                bool started = FundingUpdateMaster.Start(requests);

                if (started == false)
                {
                    return;
                }

                while (FundingUpdateMaster.IsRunning && IsActive(exchange))
                {
                    Thread.Sleep(1000);
                }

                lock (_locker)
                {
                    _lastRunUtc[index] = DateTime.UtcNow;
                    _lastResult[index] = FundingUpdateMaster.LastResult;
                }

                ServerMaster.SendNewLogMessage("Funding auto-update " + exchange + " finished: " + FormatResult(FundingUpdateMaster.LastResult), LogMessageType.System);
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        #endregion

        #region Private methods

        private static bool IsActiveUnlocked(int index)
        {
            if (_enabled[index])
            {
                return true;
            }

            foreach (KeyValuePair<string, RobotAutoUpdateRequest> pair in _robotRequests)
            {
                if (IndexOf(pair.Value.Exchange) == index)
                {
                    return true;
                }
            }

            return false;
        }

        private static int GetActiveIntervalUnlocked(int index)
        {
            int interval = _enabled[index] ? _intervalMinutes[index] : int.MaxValue;

            foreach (KeyValuePair<string, RobotAutoUpdateRequest> pair in _robotRequests)
            {
                if (IndexOf(pair.Value.Exchange) == index
                    && pair.Value.IntervalMinutes < interval)
                {
                    interval = pair.Value.IntervalMinutes;
                }
            }

            if (interval == int.MaxValue)
            {
                return _intervalMinutes[index];
            }

            return interval;
        }

        private static void RefreshExchange(FundingExchange exchange)
        {
            if (IsActive(exchange))
            {
                Start(exchange);
            }
            else
            {
                StopThreadIfInactive(exchange);
            }
        }

        private static string RobotRequestKey(string robotId, FundingExchange exchange)
        {
            return robotId.Length + ":" + robotId + ":" + exchange;
        }

        private static void StopThreadIfInactive(FundingExchange exchange)
        {
            int index = IndexOf(exchange);

            if (index < 0 || IsActive(exchange))
            {
                return;
            }

            Thread thread;

            lock (_locker)
            {
                thread = _threads[index];
            }

            if (thread != null && thread != Thread.CurrentThread)
            {
                thread.Join(2000);
            }
        }

        private static int IndexOf(FundingExchange exchange)
        {
            if (exchange == FundingExchange.Moex)
            {
                return 0;
            }

            if (exchange == FundingExchange.Bybit)
            {
                return 1;
            }

            if (exchange == FundingExchange.Binance)
            {
                return 2;
            }

            return -1;
        }

        private static string ResolveRoot()
        {
            if (string.IsNullOrWhiteSpace(_configuredRoot))
            {
                return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Wiki", "Funding");
            }

            return _configuredRoot;
        }

        private static string ConfigPath()
        {
            return Path.Combine(ResolveRoot(), "autoupdate.json");
        }

        private static void RunLoop(FundingExchange exchange)
        {
            int index = IndexOf(exchange);

            try
            {
                while (IsActive(exchange))
                {
                    WaitInterval(exchange);

                    if (IsActive(exchange) == false)
                    {
                        break;
                    }

                    RunOnce(exchange);
                }
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
            finally
            {
                lock (_locker)
                {
                    if (index >= 0)
                    {
                        _threads[index] = null;
                    }
                }
            }
        }

        private static void WaitInterval(FundingExchange exchange)
        {
            int intervalMs = GetActiveIntervalMinutes(exchange) * 60 * 1000;
            int waited = 0;

            while (waited < intervalMs && IsActive(exchange))
            {
                Thread.Sleep(1000);
                waited += 1000;
            }
        }

        private static void Load()
        {
            try
            {
                string path = ConfigPath();

                if (File.Exists(path) == false)
                {
                    return;
                }

                string json = File.ReadAllText(path);
                AutoUpdateConfig config = JsonSerializer.Deserialize<AutoUpdateConfig>(json);

                if (config == null)
                {
                    return;
                }

                lock (_locker)
                {
                    ApplyExchange(config.moex, 0);
                    ApplyExchange(config.bybit, 1);
                    ApplyExchange(config.binance, 2);
                }
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private static void ApplyExchange(AutoUpdateExchangeConfig config, int index)
        {
            if (config == null)
            {
                return;
            }

            _enabled[index] = config.enabled;
            _intervalMinutes[index] = config.interval_minutes >= 1 ? config.interval_minutes : 60;
        }

        private static void Save()
        {
            try
            {
                string path = ConfigPath();
                string directory = Path.GetDirectoryName(path);

                if (Directory.Exists(directory) == false)
                {
                    Directory.CreateDirectory(directory);
                }

                AutoUpdateConfig config = new AutoUpdateConfig
                {
                    moex = new AutoUpdateExchangeConfig(),
                    bybit = new AutoUpdateExchangeConfig(),
                    binance = new AutoUpdateExchangeConfig()
                };

                lock (_locker)
                {
                    config.moex.enabled = _enabled[0];
                    config.moex.interval_minutes = _intervalMinutes[0];
                    config.bybit.enabled = _enabled[1];
                    config.bybit.interval_minutes = _intervalMinutes[1];
                    config.binance.enabled = _enabled[2];
                    config.binance.interval_minutes = _intervalMinutes[2];
                }

                string json = JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(path, json);
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private static string FormatResult(FundingUpdateResult result)
        {
            if (result == null)
            {
                return "no result";
            }

            return "inserted " + result.Inserted + ", updated " + result.Updated + ", no data " + result.NoData.Count;
        }

        #endregion

        private class RobotAutoUpdateRequest
        {
            public string RobotId;

            public FundingExchange Exchange;

            public int IntervalMinutes;
        }

        private class AutoUpdateExchangeConfig
        {
            public bool enabled { get; set; }

            public int interval_minutes { get; set; }
        }

        private class AutoUpdateConfig
        {
            public AutoUpdateExchangeConfig moex { get; set; }

            public AutoUpdateExchangeConfig bybit { get; set; }

            public AutoUpdateExchangeConfig binance { get; set; }
        }
    }
}
