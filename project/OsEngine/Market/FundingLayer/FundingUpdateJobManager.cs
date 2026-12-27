/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using OsEngine.Logging;

namespace OsEngine.Market.FundingLayer
{
    /// <summary>
    /// One security to download.
    /// Один инструмент для скачивания.
    /// </summary>
    public class FundingUpdateRequest
    {
        public FundingExchange Exchange;

        public string SecurityName;

        public string SecurityClass;

        public FundingUpdateMode Mode;

        public DateTime? From;

        public DateTime? To;

        public bool IncludeCurrent;
    }

    /// <summary>
    /// Runs a list of funding download requests on a background thread with progress and cancel.
    /// Выполняет список запросов скачивания фандинга в фоновом потоке с прогрессом и отменой.
    /// </summary>
    public class FundingUpdateJobManager
    {
        private readonly FundingUpdateService _service;

        private Thread _thread;

        private volatile bool _cancelRequested;

        private CancellationTokenSource _cts = new CancellationTokenSource();

        public event Action<int, int> ProgressChangedEvent;

        public event Action<FundingUpdateResult> FinishedEvent;

        public event Action<string, LogMessageType> LogMessageEvent;

        public FundingUpdateJobManager(FundingUpdateService service)
        {
            _service = service;
        }

        public bool IsRunning
        {
            get { return _thread != null && _thread.IsAlive; }
        }

        public void Start(List<FundingUpdateRequest> requests)
        {
            if (IsRunning || requests == null || requests.Count == 0)
            {
                return;
            }

            _cancelRequested = false;
            _cts = new CancellationTokenSource();

            _thread = new Thread(delegate () { Run(requests, _cts.Token); });
            _thread.IsBackground = true;
            _thread.Name = "FundingUpdateJob";
            _thread.Start();
        }

        public void Cancel()
        {
            _cancelRequested = true;
            _cts.Cancel();
        }

        private void Run(List<FundingUpdateRequest> requests, CancellationToken token)
        {
            FundingUpdateResult summary = new FundingUpdateResult();

            int total = requests.Count;
            int done = 0;

            for (int i = 0; i < requests.Count; i++)
            {
                if (_cancelRequested)
                {
                    break;
                }

                FundingUpdateResult result = UpdateSecurityWithRetry(requests[i], token);

                if (result == null)
                {
                    break; // отмена
                }

                summary.Inserted += result.Inserted;
                summary.Updated += result.Updated;
                summary.NoData.AddRange(result.NoData);

                done++;

                if (ProgressChangedEvent != null)
                {
                    ProgressChangedEvent(done, total);
                }

                // пауза между бумагами, чтобы не упираться в rate-limit
                if (i < requests.Count - 1 && token.WaitHandle.WaitOne(TimeSpan.FromMilliseconds(300)))
                {
                    break; // отмена во время паузы
                }
            }

            summary.Success = true;

            if (FinishedEvent != null)
            {
                FinishedEvent(summary);
            }
        }

        private FundingUpdateResult UpdateSecurityWithRetry(FundingUpdateRequest request, CancellationToken token)
        {
            for (int attempt = 1; attempt <= 3; attempt++)
            {
                try
                {
                    FundingUpdateResult result = _service.UpdateSecurity(
                        request.Exchange, request.SecurityName, request.SecurityClass,
                        request.Mode, request.From, request.To, token, request.IncludeCurrent);

                    if (result.NoData.Count > 0)
                    {
                        SendLog(request.SecurityName + ": no funding data", LogMessageType.System);
                    }
                    else
                    {
                        SendLog(request.SecurityName + ": inserted " + result.Inserted + ", updated " + result.Updated, LogMessageType.System);
                    }

                    return result;
                }
                catch (OperationCanceledException)
                {
                    if (_cancelRequested)
                    {
                        return null; // отмена пользователем
                    }

                    if (attempt < 3)
                    {
                        SendLog(request.SecurityName + ": timeout, retry " + attempt + "/3", LogMessageType.System);
                    }
                    else
                    {
                        SendLog(request.SecurityName + ": timeout after 3 attempts", LogMessageType.Error);
                        return new FundingUpdateResult();
                    }
                }
                catch (HttpRequestException error)
                {
                    if (attempt < 3)
                    {
                        SendLog(request.SecurityName + ": HTTP error, retry " + attempt + "/3 (" + error.Message + ")", LogMessageType.System);
                    }
                    else
                    {
                        SendLog(request.SecurityName + ": HTTP error after 3 attempts: " + error.Message, LogMessageType.Error);
                        return new FundingUpdateResult();
                    }
                }
                catch (Exception error)
                {
                    SendLog(request.SecurityName + ": failed " + error, LogMessageType.Error);
                    return new FundingUpdateResult();
                }

                // пауза 10 сек перед повтором (прерывается отменой)
                if (token.WaitHandle.WaitOne(TimeSpan.FromSeconds(10)))
                {
                    return null; // отмена во время паузы
                }
            }

            return new FundingUpdateResult();
        }

        private void SendLog(string message, LogMessageType type)
        {
            if (LogMessageEvent != null)
            {
                LogMessageEvent(message, type);
            }
        }
    }
}
