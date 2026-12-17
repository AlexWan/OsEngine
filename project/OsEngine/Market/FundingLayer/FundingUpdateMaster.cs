/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

using System;
using System.Collections.Generic;
using System.IO;
using OsEngine.Logging;
using OsEngine.Market.FundingLayer.Sources;

namespace OsEngine.Market.FundingLayer
{
    /// <summary>
    /// Process-wide owner of the funding download job (like WikiMaster for dividends).
    /// Shared by Tester UI, Optimizer UI and MCP: prevents parallel writes to the same funding files
    /// and exposes a single progress/result state to every caller.
    /// Единый владелец фоновой закачки фандинга на процесс (по образцу WikiMaster для дивидендов).
    /// Общий для UI Тестера, UI Оптимизатора и MCP: исключает параллельную запись одних и тех же файлов
    /// и предоставляет всем вызывающим единое состояние прогресса и результата.
    /// </summary>
    public static class FundingUpdateMaster
    {
        private static readonly object _updateLock = new object();

        private static FundingUpdateJobManager _jobManager;

        private static string _configuredRoot;

        private static IFundingHttpTransport _configuredTransport;

        private static bool _cancelRequested;

        private static int _done;

        private static int _total;

        private static FundingExchange _currentExchange;

        private static FundingUpdateResult _lastResult;

        public static event Action<int, int> ProgressChangedEvent;

        public static event Action<FundingUpdateResult> FinishedEvent;

        public static event Action<string, LogMessageType> LogMessageEvent;

        #region Public properties

        public static bool IsRunning
        {
            get
            {
                lock (_updateLock)
                {
                    return _jobManager != null && _jobManager.IsRunning;
                }
            }
        }

        public static int Done
        {
            get
            {
                lock (_updateLock)
                {
                    return _done;
                }
            }
        }

        public static int Total
        {
            get
            {
                lock (_updateLock)
                {
                    return _total;
                }
            }
        }

        public static FundingExchange CurrentExchange
        {
            get
            {
                lock (_updateLock)
                {
                    return _currentExchange;
                }
            }
        }

        public static FundingUpdateResult LastResult
        {
            get
            {
                lock (_updateLock)
                {
                    return _lastResult;
                }
            }
        }

        public static bool CancelRequested
        {
            get
            {
                lock (_updateLock)
                {
                    return _cancelRequested;
                }
            }
        }

        #endregion

        #region Public methods

        /// <summary>
        /// Optional override of the storage root and HTTP transport (for offline tests).
        /// Cannot be called while a download is running.
        /// Необязательная настройка корня базы и HTTP-транспорта (для офлайн-тестов).
        /// Нельзя вызывать во время активной закачки.
        /// </summary>
        public static void Configure(string fundingRoot, IFundingHttpTransport transport)
        {
            lock (_updateLock)
            {
                if (_jobManager != null && _jobManager.IsRunning)
                {
                    throw new InvalidOperationException("Cannot configure FundingUpdateMaster while a download is running");
                }

                _configuredRoot = fundingRoot;
                _configuredTransport = transport;
                _jobManager = null;
            }
        }

        /// <summary>
        /// Starts a background download. Returns false when requests are empty or a download is already running.
        /// Запускает фоновую закачку. Возвращает false, если список пуст или другая закачка уже идёт.
        /// </summary>
        public static bool Start(List<FundingUpdateRequest> requests)
        {
            lock (_updateLock)
            {
                if (requests == null || requests.Count == 0)
                {
                    return false;
                }

                EnsureJobManager();

                if (_jobManager.IsRunning)
                {
                    return false;
                }

                _done = 0;
                _total = requests.Count;
                _currentExchange = requests[0].Exchange;
                _cancelRequested = false;
                _lastResult = null;

                _jobManager.Start(requests);
                return true;
            }
        }

        /// <summary>
        /// Requests cancellation of the running download.
        /// Запрашивает отмену текущей закачки.
        /// </summary>
        public static void Cancel()
        {
            lock (_updateLock)
            {
                _cancelRequested = true;

                if (_jobManager != null)
                {
                    _jobManager.Cancel();
                }
            }
        }

        #endregion

        #region Private methods

        private static void EnsureJobManager()
        {
            if (_jobManager != null)
            {
                return;
            }

            string root = string.IsNullOrWhiteSpace(_configuredRoot)
                ? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Wiki", "Funding")
                : _configuredRoot;

            IFundingHttpTransport transport = _configuredTransport ?? new FundingHttpTransport();

            _jobManager = new FundingUpdateJobManager(new FundingUpdateService(root, transport));
            _jobManager.ProgressChangedEvent += FundingUpdateMaster_ProgressChangedEvent;
            _jobManager.FinishedEvent += FundingUpdateMaster_FinishedEvent;
            _jobManager.LogMessageEvent += FundingUpdateMaster_LogMessageEvent;
        }

        // внешние обработчики вызываем вне lock: UI-подписчик маршалирует через Dispatcher.Invoke
        // и может читать свойства мастера из UI-потока
        private static void FundingUpdateMaster_ProgressChangedEvent(int done, int total)
        {
            try
            {
                Action<int, int> handler;

                lock (_updateLock)
                {
                    _done = done;
                    _total = total;
                    handler = ProgressChangedEvent;
                }

                if (handler != null)
                {
                    handler(done, total);
                }
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private static void FundingUpdateMaster_FinishedEvent(FundingUpdateResult result)
        {
            try
            {
                Action<FundingUpdateResult> handler;

                lock (_updateLock)
                {
                    _lastResult = result;
                    handler = FinishedEvent;
                }

                if (handler != null)
                {
                    handler(result);
                }
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private static void FundingUpdateMaster_LogMessageEvent(string message, LogMessageType type)
        {
            try
            {
                Action<string, LogMessageType> handler;

                lock (_updateLock)
                {
                    handler = LogMessageEvent;
                }

                if (handler != null)
                {
                    handler(message, type);
                }
                else if (type == LogMessageType.Error)
                {
                    ServerMaster.SendNewLogMessage(message, type);
                }
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        #endregion
    }
}
