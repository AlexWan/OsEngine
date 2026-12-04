/*
 * Your rights to use code governed by this license http://o-s-a.net/doc/license_simple_engine.pdf
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using OsEngine.Logging;
using OsEngine.Market;
using OsEngine.Market.Servers;
using OsEngine.Market.Servers.Tester;
using OsEngine.Market.Servers.InteractiveBrokers;
using OsEngine.Candles;

namespace OsEngine.Entity
{
    /// <summary>
    /// keeper of a series of candles. It is created in the server and participates in the process of subscribing to candles.
    /// Stores a series of candles, is responsible for their loading with ticks so that candles are formed in them
    /// </summary>
    public class CandleManager
    {
        #region Service

        /// <summary>
        /// constructor
        /// </summary>
        /// <param name="server">the server from which the candlestick data will go/сервер из которого будут идти данные для создания свечек</param>
        /// <param name="startProgram">the program that created the class object/программа которая создала объект класса</param>
        public CandleManager(IServer server, StartProgram startProgram)
        {
            _server = server;
            _server.NewTradeEvent += server_NewTradeEvent;
            _server.TimeServerChangeEvent += _server_TimeServerChangeEvent;
            _server.NewMarketDepthEvent += _server_NewMarketDepthEvent;
            _server.NeedToReconnectEvent += _server_NeedToReconnectEvent;
            _server.ConnectStatusChangeEvent += _server_ConnectStatusChangeEvent;
            _candleSeriesNeedToStart = new Queue<CandleSeries>();

            _startProgram = startProgram;

            if (startProgram != StartProgram.IsOsOptimizer)
            {
                Task task = new Task(CandleSeriesStarterThread);
                task.Start();
            }

            TypeTesterData = TesterDataType.Unknown;

            if(startProgram == StartProgram.IsOsTrader)
            {
                IServerPermission permissions = ServerMaster.GetServerPermission(_server.ServerType);

                if(permissions != null
                    && permissions.IsSupports_AsyncCandlesStarter)
                {
                    _asyncStarter = new CandleSeriesAsyncStarter(permissions.AsyncCandlesStarter_RateGateLimitMls);
                    _asyncStarter.StartSeriesEvent += StandardStarter;
                }
            }
        }

        private CandleSeriesAsyncStarter _asyncStarter;

        /// <summary>
        /// exchange connection server
        /// </summary>
        private IServer _server;

        /// <summary>
        /// program to which the object CandleManager belongs
        /// </summary>
        StartProgram _startProgram;

        /// <summary>
        /// clear data from the object
        /// </summary>
        public void Dispose()
        {
            _isDisposed = true;

            try
            {
                if (_server != null)
                {
                    _server.NewTradeEvent -= server_NewTradeEvent;
                    _server.TimeServerChangeEvent -= _server_TimeServerChangeEvent;
                    _server.NewMarketDepthEvent -= _server_NewMarketDepthEvent;
                    _server.NeedToReconnectEvent -= _server_NeedToReconnectEvent;
                    _server.ConnectStatusChangeEvent -= _server_ConnectStatusChangeEvent;
                }
            }
            catch
            {
                // ignore
            }

            _server = null;

            try
            {
                for (int i = 0; _activeSeriesBasedOnTrades != null && i < _activeSeriesBasedOnTrades.Count; i++)
                {
                    _activeSeriesBasedOnTrades[i].CandleUpdateEvent -= series_CandleUpdateEvent;
                    _activeSeriesBasedOnTrades[i].CandleFinishedEvent -= series_CandleFinishedEvent;
                    _activeSeriesBasedOnTrades[i].Stop();
                    _activeSeriesBasedOnTrades[i].Clear();
                }
            }
            catch
            {
                // ignore
            }

            _activeSeriesBasedOnTrades = null;

            try
            {
                for (int i = 0; _activeSeriesBasedOnMd != null && i < _activeSeriesBasedOnMd.Count; i++)
                {
                    _activeSeriesBasedOnMd[i].CandleUpdateEvent -= series_CandleUpdateEvent;
                    _activeSeriesBasedOnMd[i].CandleFinishedEvent -= series_CandleFinishedEvent;
                    _activeSeriesBasedOnMd[i].Stop();
                    _activeSeriesBasedOnMd[i].Clear();
                }
            }
            catch
            {
                // ignore
            }

            _activeSeriesBasedOnMd = null;

            try
            {
                // one lock with the starter's Count+Dequeue and StartSeries Enqueue. Queue<T> is not thread safe (bug-0082)
                lock (_seriesListLock)
                {
                    if (_candleSeriesNeedToStart != null
                        && _candleSeriesNeedToStart.Count != 0)
                    {
                        _candleSeriesNeedToStart.Clear();
                    }
                }
            }
            catch
            {
                // ignore
            }
        }

        private bool _isDisposed;

        #endregion

        #region Candle series storing and activation

        /// <summary>
        /// method for operating the thread triggering candle series
        /// </summary>
        private async void CandleSeriesStarterThread()
        {
            try
            {
                while (true)
                {
                    if (_isDisposed == true)
                    {
                        return;
                    }

                    if (MainWindow.ProccesIsWorked == false)
                    {
                        return;
                    }

                    CandleSeries series = null;
                    bool hasSeriesInQueue = false;

                    // one lock over the Count+Dequeue pair. Queue<T> is not thread safe (bug-0077)
                    lock (_seriesListLock)
                    {
                        if (_candleSeriesNeedToStart.Count > 0)
                        {
                            series = _candleSeriesNeedToStart.Dequeue();
                            hasSeriesInQueue = true;
                        }
                    }

                    if (hasSeriesInQueue == false)
                    {
                        await Task.Delay(20);
                    }
                    else
                    {
                        // per-series isolation. One broken series must not kill the starter for the whole server (bug-0077).
                        // Same pattern as StandardStarter
                        try
                        {
                            StartOneSeries(series);
                        }
                        catch (Exception error)
                        {
                            string secName = "?";
                            string tfName = "?";

                            if (series != null)
                            {
                                if (series.Security != null)
                                {
                                    secName = series.Security.Name;
                                }

                                try { tfName = series.TimeFrame.ToString(); }
                                catch { }
                            }

                            SendLogMessage("Candle series start failed. Security: " + secName + ", TimeFrame: " + tfName + ". " + error, LogMessageType.Error);
                        }
                    }
                }
            }
            catch (Exception error)
            {
                SendLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// starting one candle series taken from the queue. Called from CandleSeriesStarterThread inside a per-series try/catch
        /// </summary>
        private void StartOneSeries(CandleSeries series)
        {
            if (series == null
                || (series.IsStarted && series.HistoryPending == false)
                || series.IsSendInStandardStarter
                || series.IsStopped)
            {
                return;
            }

            // Unreachable while the guard above rejects started series without pending history.
            if (series.IsStarted && series.HistoryPending == false)
            {
                if (series.CandleMarketDataType == CandleMarketDataType.MarketDepth)
                {
                    if (_activeSeriesBasedOnMd != null)
                    {
                        _activeSeriesBasedOnMd.Add(series);
                    }
                }
                else if (series.CandleMarketDataType == CandleMarketDataType.Tick)
                {
                    if (_activeSeriesBasedOnTrades != null)
                    {
                        _activeSeriesBasedOnTrades.Add(series);
                    }
                }

                return;
            }

            ServerType serverType = _server.ServerType;

            if (serverType == ServerType.Tester)
            {
                series.IsStarted = true;
            }

            IServerPermission permission = ServerMaster.GetServerPermission(serverType);

            if (permission != null &&
               permission.UseStandardCandlesStarter == true)
            {
                series.IsSendInStandardStarter = true;

                if (_asyncStarter != null)
                {
                    _asyncStarter.StartAsync(series);
                }
                else
                {
                    StandardStarter(series);
                }
            }
            else if (serverType == ServerType.Plaza ||
                     serverType == ServerType.AstsBridge ||
                     serverType == ServerType.NinjaTrader ||
                     serverType == ServerType.MoexFixFastSpot)
            {
                series.CandlesAll = null;
                // further, we try to load candles with ticks
                // далее, пытаемся пробуем прогрузить свечи при помощи тиков
                List<Trade> allTrades = _server.GetAllTradesToSecurity(series.Security);

                series.PreLoad(allTrades);

                // the realization could be destroyed during the preload: the series must not be started or activated (bug-0077)
                if (series.TimeFrameBuilder.CandleSeriesRealization == null)
                {
                    SendLogMessage(AbortedSeriesMessage(series), LogMessageType.Error);
                    return;
                }

                // if there is a preloading of candles on the server and something is downloaded
                // если на сервере есть предзагрузка свечек и что-то скачалось 
                series.UpdateAllCandles();

                series.IsStarted = true;
            }
            else if (serverType == ServerType.Tester ||
                     serverType == ServerType.Optimizer)
            {
                series.IsStarted = true;
            }
            else if (serverType == ServerType.InteractiveBrokers)
            {
                InteractiveBrokersServer server = (InteractiveBrokersServer)_server;
                if (series.CandleCreateMethodType != "Simple" ||
                    series.TimeFrameSpan.TotalMinutes < 1)
                {
                    List<Trade> allTrades = _server.GetAllTradesToSecurity(series.Security);
                    series.PreLoad(allTrades);
                }
                else
                {
                    List<Candle> candles = server.GetCandleHistory(series.Security.Name,
                        series.TimeFrame);
                    if (candles != null)
                    {
                        series.CandlesAll = candles;
                    }
                }

                if (series.TimeFrameBuilder.CandleSeriesRealization == null)
                {
                    SendLogMessage(AbortedSeriesMessage(series), LogMessageType.Error);
                    return;
                }

                series.UpdateAllCandles();
                series.IsStarted = true;
            }

            if (series.TimeFrameBuilder.CandleSeriesRealization == null)
            {
                // belt and braces: never activate a series whose builder died while starting (bug-0077)
                SendLogMessage(AbortedSeriesMessage(series), LogMessageType.Error);
                return;
            }

            // sync starter result is known here. The async starter runs off-thread, its series may be unstarted
            if (series.IsStarted || _asyncStarter != null)
            {
                AddSeriesToActiveLists(series);
            }
        }

        private static string AbortedSeriesMessage(CandleSeries series)
        {
            string secName = "?";
            string tfName = "?";

            if (series.Security != null)
            {
                secName = series.Security.Name;
            }

            try { tfName = series.TimeFrame.ToString(); }
            catch { }

            return "Candle series start aborted. Candle builder realization was destroyed during preload. Security: "
                + secName + ", TimeFrame: " + tfName;
        }

        private void StandardStarter(CandleSeries series)
        {
            try
            {
                AServer aServer = (AServer)_server;

                TryMergeWithFileSysData(series, aServer);

                if ((series.CandleCreateMethodType != "Simple" && series.CandleCreateMethodType != "TimeShiftCandle")
                    ||
                    series.TimeFrameSpan.TotalMinutes < 1)
                {
                    if(series.TimeFrameBuilder.CandleMarketDataType == CandleMarketDataType.Tick)
                    {
                        List<Trade> allTrades = _server.GetAllTradesToSecurity(series.Security);
                        series.PreLoad(allTrades);
                    }
                }
                else
                {
                    int candlesToRequestCount =
                        ((OsEngine.Market.Servers.Entity.ServerParameterInt)aServer.GetStandardServerParameter(3)).Value;

                    if (candlesToRequestCount < 50)
                    {
                        candlesToRequestCount = 50;
                    }

                    if (aServer.IsSaveCandlesInFileSys == true
                        && series.CandlesAll != null
                        && series.CandlesAll.Count > 0)
                    {
                        // данные из файлов уже подгружены. Запрашиваем с сервера только недостающие свечи
                        DateTime lastCandleTime = series.CandlesAll[series.CandlesAll.Count - 1].TimeStart;

                        int missingCount = (int)((DateTime.Now - lastCandleTime).TotalMinutes
                            / series.TimeFrameSpan.TotalMinutes);

                        if (missingCount < 0)
                        {
                            // время последней свечи впереди времени ПК. Грузим минимум
                            missingCount = 0;
                        }

                        // перекрытие 100 свечек на случай дыр в файловых данных
                        int requestCount = missingCount + 100;

                        if (requestCount < 500)
                        {
                            requestCount = 500;
                        }

                        if (requestCount < candlesToRequestCount)
                        {
                            // обрезаем до хвоста только если файловая история покрывает >= 95% запрошенной глубины.
                            // иначе грузим полную глубину — докачается и недостающий префикс
                            DateTime firstCandleTime = series.CandlesAll[0].TimeStart;

                            DateTime neededStart = DateTime.Now.AddMinutes(
                                -series.TimeFrameSpan.TotalMinutes * candlesToRequestCount * 0.85);

                            if (firstCandleTime <= neededStart)
                            {
                                candlesToRequestCount = requestCount;
                            }
                        }
                    }

                    List<Candle> candles =
                        _server.GetLastCandleHistory(series.Security, series.TimeFrameBuilder, candlesToRequestCount);

                    bool historyOk = candles != null && candles.Count > 0;

                    if (historyOk)
                    {
                        if (series.CandlesAll != null
                            && series.CandlesAll.Count > 0)
                        {
                            series.CandlesAll = series.CandlesAll.Merge(candles);
                        }
                        else
                        {
                            series.CandlesAll = candles;
                        }
                    }

                    bool hasDataInSeries = series.CandlesAll != null && series.CandlesAll.Count > 0;

                    // an empty non-null answer over a live link is a valid start. Only null rolls the attempt back
                    if (candles == null)
                    {
                        series.IsSendInStandardStarter = false;
                        MarkHistoryPending(series);

                        if (hasDataInSeries == false)
                        {
                            // the series stays unstarted and retryable. Reconnect re-enqueues it from the pending registry
                            return;
                        }
                    }
                    else
                    {
                        ClearHistoryPending(series);
                    }
                }

                // same abort check: builder may have been destroyed during preload (bug-0077)
                if (series.TimeFrameBuilder.CandleSeriesRealization == null)
                {
                    SendLogMessage(AbortedSeriesMessage(series), LogMessageType.Error);
                    return;
                }

                series.UpdateAllCandles();
                series.IsStarted = true;
            }
            catch(Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);

                // a failed start must leave the series retryable, as the null-request rollback does
                series.IsSendInStandardStarter = false;
                MarkHistoryPending(series);
            }
        }

        private void MarkHistoryPending(CandleSeries series)
        {
            try
            {
                series.HistoryPending = true;

                bool isNewEntry = false;

                lock (_seriesListLock)
                {
                    bool alreadyInList = false;

                    for (int i = 0; i < _historyPendingSeries.Count; i++)
                    {
                        if (_historyPendingSeries[i] != null && _historyPendingSeries[i].UID == series.UID)
                        {
                            alreadyInList = true;
                            break;
                        }
                    }

                    if (alreadyInList == false)
                    {
                        _historyPendingSeries.Add(series);
                        isNewEntry = true;
                    }
                }

                if (isNewEntry)
                {
                    SendLogMessage(HistoryPendingMessage(series), LogMessageType.System);
                }
            }
            catch (Exception error)
            {
                SendLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void ClearHistoryPending(CandleSeries series)
        {
            series.HistoryPending = false;

            lock (_seriesListLock)
            {
                _historyPendingSeries.RemoveAll(pendingSeries => pendingSeries != null && pendingSeries.UID == series.UID);
            }
        }

        private static string HistoryPendingMessage(CandleSeries series)
        {
            string secName = "?";
            string tfName = "?";

            if (series.Security != null)
            {
                secName = series.Security.Name;
            }

            try { tfName = series.TimeFrame.ToString(); }
            catch { }

            return "Candle history is incomplete for series. Security: " + secName + ", TimeFrame: " + tfName
                + ". The series is kept retryable, its history will be re-requested on reconnect.";
        }

        // raised on the server thread. Retry becomes possible once the link is back
        private void _server_ConnectStatusChangeEvent(string status)
        {
            if (_isDisposed)
            {
                return;
            }

            if (status != ServerConnectStatus.Connect.ToString())
            {
                return;
            }

            RetryPendingHistory();
        }

        // raised on the server thread. One retry enqueue per pending series
        private void _server_NeedToReconnectEvent()
        {
            if (_isDisposed)
            {
                return;
            }

            RetryPendingHistory();
        }

        private void RetryPendingHistory()
        {
            try
            {
                // one lock over the registry walk and the Enqueue pair. Queue<T> is not thread safe
                lock (_seriesListLock)
                {
                    for (int i = 0; i < _historyPendingSeries.Count; i++)
                    {
                        CandleSeries series = _historyPendingSeries[i];

                        if (series == null || series.IsStopped)
                        {
                            continue;
                        }

                        // queue residency gates a duplicate. An in-flight attempt is rejected later by the StartOneSeries guard
                        if (_candleSeriesNeedToStart.Contains(series))
                        {
                            continue;
                        }

                        _candleSeriesNeedToStart.Enqueue(series);
                    }
                }
            }
            catch (Exception error)
            {
                SendLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void AddSeriesToActiveLists(CandleSeries series)
        {
            // one lock with StartSeries and the starter queue. A repeated start must not duplicate the entry
            lock (_seriesListLock)
            {
                List<CandleSeries> targetList = series.CandleMarketDataType == CandleMarketDataType.MarketDepth
                    ? _activeSeriesBasedOnMd
                    : _activeSeriesBasedOnTrades;

                for (int i = 0; targetList != null && i < targetList.Count; i++)
                {
                    if (targetList[i] != null && targetList[i].UID == series.UID)
                    {
                        return;
                    }
                }

                if (series.CandleMarketDataType == CandleMarketDataType.MarketDepth)
                {
                    if (_activeSeriesBasedOnMd != null)
                        _activeSeriesBasedOnMd.Add(series);
                }
                else if (series.CandleMarketDataType == CandleMarketDataType.Tick)
                {
                    if (_activeSeriesBasedOnTrades != null)
                        _activeSeriesBasedOnTrades.Add(series);
                }
            }
        }

        private void TryMergeWithFileSysData(CandleSeries series, AServer server)
        {
            if(_startProgram != StartProgram.IsOsTrader)
            {
                return;
            }

            if (series.IsMergedByCandlesFromFile == false
             && series.CandleCreateMethodType == "TimeShiftCandle")
            {
                series.IsMergedByCandlesFromFile = true;
            }

            if (series.IsMergedByCandlesFromFile == false)
            {
                series.IsMergedByCandlesFromFile = true;

                if (server.IsSaveCandlesInFileSys == true)
                {
                    List<Candle> candlesStorage = server._candleStorage.GetCandles(series.Specification, server.CountCandlesInFileSys);

                    if (series.TimeFrameBuilder.CandleMarketDataType == CandleMarketDataType.MarketDepth)
                    {
                        // нужно вставками прогружать каждую свечу по отдельности. 
                        series.CandlesAll = series.CandlesAll.Merge(candlesStorage);

                        for (int i = 0; candlesStorage != null && i < candlesStorage.Count; i++)
                        {
                            Candle candle = candlesStorage[i];

                            bool isInArray = false;

                            for (int j = 0; j < series.CandlesAll.Count; j++)
                            {
                                if (series.CandlesAll[j].TimeStart == candle.TimeStart)
                                {
                                    series.CandlesAll[j] = candle;
                                    isInArray = true;
                                    break;
                                }
                                else if (j == 0
                                   && candle.TimeStart < series.CandlesAll[j].TimeStart)
                                {
                                    series.CandlesAll.Insert(j, candle);
                                    isInArray = true;
                                    break;
                                }
                                else if (j != 0
                                    && candle.TimeStart > series.CandlesAll[j - 1].TimeStart
                                    && candle.TimeStart < series.CandlesAll[j].TimeStart)
                                {
                                    series.CandlesAll.Insert(j, candle);
                                    isInArray = true;
                                    break;
                                }
                            }

                            if (isInArray == false)
                            {
                                series.CandlesAll.Add(candle);
                            }
                        }

                        if (series.CandlesAll.Count > server.CountCandlesInFileSys)
                        {
                            series.CandlesAll =
                                series.CandlesAll.GetRange(
                                    series.CandlesAll.Count - server.CountCandlesInFileSys,
                                    server.CountCandlesInFileSys);
                        }

                    }
                    else
                    {
                        series.CandlesAll = series.CandlesAll.Merge(candlesStorage);
                    }

                    List<Candle> candlesAll = series.CandlesAll;

                    if (candlesStorage != null
                        && candlesStorage.Count > 0
                        && candlesAll != null)
                    {
                        // копируем в новый массив данные по открытому интересу
                        for (int i = 0, j = 0; i < candlesStorage.Count && j < candlesAll.Count; i++, j++)
                        {
                            Candle candleStorage = candlesStorage[i];
                            Candle candleAll = candlesAll[j];

                            if (candleStorage.TimeStart == candleAll.TimeStart)
                            {
                                if (candleStorage.OpenInterest > candleAll.OpenInterest)
                                {
                                    candleAll.OpenInterest = candleStorage.OpenInterest;
                                }
                            }
                            else if (candleStorage.TimeStart > candleAll.TimeStart)
                            {
                                i--;
                            }
                            else if (candleStorage.TimeStart < candleAll.TimeStart)
                            {
                                j--;
                            }
                        }
                    }
                }
            }

            if (series.IsMergedByTradesFromFile == false)
            {
                series.IsMergedByTradesFromFile = true;

                if (server.IsSaveTradesInFileSys == true
                    && series.TimeFrameBuilder.SaveTradesInCandles
                    && series.CandlesAll.Count > 0)
                {
                    List<Trade> trades = server.GetAllTradesToSecurity(series.Security);

                    if (trades != null && trades.Count > 0)
                    {
                        series.LoadTradesInCandles(trades);
                    }
                }
            }
        }

        /// <summary>
        /// start creating candles in a new series of candles
        /// </summary>
        public void StartSeries(CandleSeries series)
        {
            try
            {
                if (_server.ServerType != ServerType.Tester &&
                    _server.ServerType != ServerType.Optimizer &&
                    _server.ServerType != ServerType.Miner)
                {
                    series.CandleUpdateEvent += series_CandleUpdateEvent;
                }

                series.TypeTesterData = _typeTesterData;
                series.CandleFinishedEvent += series_CandleFinishedEvent;

                lock (_seriesListLock)
                {
                    if (_activeSeriesBasedOnTrades == null)
                    {
                        _activeSeriesBasedOnTrades = new List<CandleSeries>();
                    }

                    if (_activeSeriesBasedOnMd == null)
                    {
                        _activeSeriesBasedOnMd = new List<CandleSeries>();
                    }

                    List<CandleSeries> targetList = series.CandleMarketDataType == CandleMarketDataType.MarketDepth
                        ? _activeSeriesBasedOnMd
                        : _activeSeriesBasedOnTrades;

                    bool alreadyInList = false;

                    for (int i = 0; targetList != null && i < targetList.Count; i++)
                    {
                        if (targetList[i] != null && targetList[i].UID == series.UID)
                        {
                            alreadyInList = true;
                            break;
                        }
                    }

                    if (alreadyInList)
                    {
                        return;
                    }

                    if (_startProgram == StartProgram.IsOsTrader)
                    {
                        _candleSeriesNeedToStart.Enqueue(series);
                    }
                    else
                    {
                        if (series.CandleMarketDataType == CandleMarketDataType.MarketDepth)
                        {
                            _activeSeriesBasedOnMd.Add(series);
                        }
                        else if (series.CandleMarketDataType == CandleMarketDataType.Tick)
                        {
                            _activeSeriesBasedOnTrades.Add(series);
                        }
                        series.IsStarted = true;
                    }
                }
            }
            catch (Exception error)
            {
                SendLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// stop loading candles by series
        /// </summary>
        public void StopSeries(CandleSeries series)
        {
            try
            {
                if (series == null
                    || series.UID == Guid.Empty)
                {
                    return;
                }

                // a stopped series must not be started anymore, even if it still sits in the start queue (bug-0077)
                series.Stop();

                series.CandleUpdateEvent -= series_CandleUpdateEvent;
                series.CandleFinishedEvent -= series_CandleFinishedEvent;

                lock (_seriesListLock)
                {
                    _historyPendingSeries.RemoveAll(pendingSeries => pendingSeries != null && pendingSeries.UID == series.UID);

                    for (int i = 0; _activeSeriesBasedOnTrades != null && i < _activeSeriesBasedOnTrades.Count; i++)
                    {
                        CandleSeries curSeries = _activeSeriesBasedOnTrades[i];

                        if (curSeries == null ||
                            curSeries.UID == Guid.Empty)
                        {
                            continue;
                        }

                        if (curSeries.UID == series.UID)
                        {
                            _activeSeriesBasedOnTrades.RemoveAt(i);
                            i--;
                        }
                    }

                    for (int i = 0; _activeSeriesBasedOnMd != null && i < _activeSeriesBasedOnMd.Count; i++)
                    {
                        CandleSeries curSeries = _activeSeriesBasedOnMd[i];

                        if (curSeries == null ||
                            curSeries.UID == Guid.Empty)
                        {
                            continue;
                        }

                        if (curSeries.UID == series.UID)
                        {
                            _activeSeriesBasedOnMd.RemoveAt(i);
                            i--;
                        }
                    }
                }
            }
            catch
            {
                //SendLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// the turn of the series of candles to be loaded
        /// </summary>
        private Queue<CandleSeries> _candleSeriesNeedToStart;

        /// <summary>
        /// active series collecting candlesticks from the trade tape
        /// </summary>
        private List<CandleSeries> _activeSeriesBasedOnTrades;

        /// <summary>
        /// active series collecting candlesticks from the market depth
        /// </summary>
        private List<CandleSeries> _activeSeriesBasedOnMd;

        /// <summary>
        /// locker for concurrent access to the active series lists
        /// </summary>
        private readonly object _seriesListLock = new object();

        private readonly List<CandleSeries> _historyPendingSeries = new List<CandleSeries>();

        /// <summary>
        /// Number of active candleSeries
        /// </summary>
        public int ActiveSeriesCount
        {
            get
            {
                int result = 0;

                if (_activeSeriesBasedOnTrades != null)
                {
                    result += _activeSeriesBasedOnTrades.Count;
                }

                if (_activeSeriesBasedOnMd != null)
                {
                    result += _activeSeriesBasedOnMd.Count;
                }

                return result;
            }
        }

        /// <summary>
        /// returns whether marketdata updates for the specified security are no longer needed
        /// </summary>
        public bool IsSafeToUnsubscribeFromSecurityUpdates(Security security)
        {
            for (int i = 0; _activeSeriesBasedOnTrades != null && i < _activeSeriesBasedOnTrades.Count; i++)
            {
                Security curSeriesSecurity = _activeSeriesBasedOnTrades[i].Security;

                if (curSeriesSecurity.Name != security.Name ||
                    curSeriesSecurity.NameClass != security.NameClass)
                {
                    continue;
                }

                return false;
            }

            for (int i = 0; _activeSeriesBasedOnMd != null && i < _activeSeriesBasedOnMd.Count; i++)
            {
                Security curSeriesSecurity = _activeSeriesBasedOnMd[i].Security;

                if (curSeriesSecurity.Name != security.Name ||
                    curSeriesSecurity.NameClass != security.NameClass)
                {
                    continue;
                }

                return false;
            }

            return true;
        }   

        /// <summary>
        /// request a series of candlesticks for an instrument with certain settings
        /// </summary>
        public List<CandleSeries> GetSeries(TimeFrameBuilder timeFrameBuilder, Security security)
        {
            List<CandleSeries> resultSeries = new List<CandleSeries>();

            for (int i = 0; _activeSeriesBasedOnTrades != null && i < _activeSeriesBasedOnTrades.Count; i++)
            {
                CandleSeries curSeries = _activeSeriesBasedOnTrades[i];

                if (curSeries.Security.Name != security.Name ||
                    curSeries.Security.NameClass != security.NameClass)
                {
                    continue;
                }

                if (curSeries.TimeFrameBuilder.Specification.Equals(timeFrameBuilder.Specification) == false)
                {
                    continue;
                }

                resultSeries.Add(_activeSeriesBasedOnTrades[i]);
            }

            for (int i = 0; _activeSeriesBasedOnMd != null && i < _activeSeriesBasedOnMd.Count; i++)
            {
                CandleSeries curSeries = _activeSeriesBasedOnMd[i];

                if (curSeries.Security.Name != security.Name ||
                    curSeries.Security.NameClass != security.NameClass)
                {
                    continue;
                }

                if (curSeries.TimeFrameBuilder.Specification.Equals(timeFrameBuilder.Specification) == false)
                {
                    continue;
                }
                resultSeries.Add(_activeSeriesBasedOnMd[i]);
            }

            return resultSeries;
        }

        #endregion

        #region Events from server

        /// <summary>
        /// server time has changed. Inbound event
        /// </summary>
        private void _server_TimeServerChangeEvent(DateTime dateTime)
        {
            if (_isDisposed)
            {
                return;
            }

            if (_lastTimeFromServer != DateTime.MinValue
                && _lastTimeFromServer.Minute == dateTime.Minute
                && _lastTimeFromServer.Second == dateTime.Second)
            {
                return;
            }

            _lastTimeFromServer = dateTime;

            try
            {
                for (int i = 0; _activeSeriesBasedOnTrades != null && i < _activeSeriesBasedOnTrades.Count; i++)
                {
                    if (_activeSeriesBasedOnTrades[i] == null)
                    {
                        continue;
                    }

                    _activeSeriesBasedOnTrades[i].SetNewTime(dateTime);
                }

                for (int i = 0; _activeSeriesBasedOnMd != null && i < _activeSeriesBasedOnMd.Count; i++)
                {
                    if (_activeSeriesBasedOnMd[i] == null)
                    {
                        continue;
                    }
                    _activeSeriesBasedOnMd[i].SetNewTime(dateTime);
                }

            }
            catch (Exception error)
            {
                SendLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private DateTime _lastTimeFromServer;

        /// <summary>
        /// A new tick appeared in the server. Inbound event
        /// </summary>
        private void server_NewTradeEvent(Trade trade)
        {
            try
            {
                if (_isDisposed)
                {
                    return;
                }

                if ((_server.ServerType == ServerType.Tester 
                    || _server.ServerType == ServerType.Optimizer)
                    &&
                    TypeTesterData == TesterDataType.Candle)
                {
                    return;
                }

                if (trade == null)
                {
                    return;
                }

                if (_activeSeriesBasedOnTrades == null)
                {
                    return;
                }

                string secCode = trade.SecurityNameCode;

                try
                {
                    for (int i = 0; _activeSeriesBasedOnTrades != null &&
                        i < _activeSeriesBasedOnTrades.Count; i++)
                    {
                        CandleSeries series = _activeSeriesBasedOnTrades[i];

                        if (series == null ||
                            series.Security == null ||
                            series.TimeFrameBuilder.CandleSeriesRealization == null)
                        {
                            continue;
                        }
                        if (series.Security.Name == secCode)
                        {
                            series.SetNewTicks(trade);
                        }
                    }
                }
                catch
                {
                    // ignore
                }
            }
            catch (Exception error)
            {
                SendLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// from the server came a new market depth
        /// </summary>
        private void _server_NewMarketDepthEvent(MarketDepth marketDepth)
        {
            if (_isDisposed)
            {
                return;
            }

            if (_server == null)
            {
                return;
            }

            try
            {
                if (_server.ServerType == ServerType.Tester &&
                     TypeTesterData == TesterDataType.Candle)
                {
                    return;
                }

                if (_activeSeriesBasedOnMd == null)
                {
                    return;
                }

                for (int i = 0; i < _activeSeriesBasedOnMd.Count; i++)
                {
                    CandleSeries series = _activeSeriesBasedOnMd[i];

                    if (series == null ||
                        series.Security == null)
                    {
                        continue;
                    }

                    if (series.Security.Name == marketDepth.SecurityNameCode)
                    {
                        series.SetNewMarketDepth(marketDepth);
                    }
                }
            }
            catch (Exception error)
            {
                SendLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        #endregion

        #region Events from candleSeries

        /// <summary>
        /// candles were updated in one of the series. Inbound event
        /// </summary>
        void series_CandleUpdateEvent(CandleSeries series)
        {
            if (_isDisposed)
            {
                return;
            }

            if (CandleUpdateEvent != null)
            {
                CandleUpdateEvent(series);
            }
        }

        void series_CandleFinishedEvent(CandleSeries series)
        {
            if (_isDisposed)
            {
                return;
            }

            if (CandleUpdateEvent != null)
            {
                CandleUpdateEvent(series);
            }
        }

        /// <summary>
        /// candle refreshed
        /// обновилась свечка
        /// </summary>
        public event Action<CandleSeries> CandleUpdateEvent;

        #endregion

        #region Tester

        /// <summary>
        /// loading a new candle in the series in the tester 
        /// </summary>
        public void SetNewCandleInSeries(Candle candle, string nameSecurity, TimeSpan timeFrame)
        {

            for (int i = 0; _activeSeriesBasedOnTrades != null && i < _activeSeriesBasedOnTrades.Count; i++)
            {
                if (_activeSeriesBasedOnTrades[i] == null ||
                    _activeSeriesBasedOnTrades[i].Security == null)
                {
                    continue;
                }

                if (_activeSeriesBasedOnTrades[i].Security.Name == nameSecurity && _activeSeriesBasedOnTrades[i].TimeFrameSpan == timeFrame)
                {
                    _activeSeriesBasedOnTrades[i].SetNewCandleInArray(candle);
                }
            }

            for (int i = 0; _activeSeriesBasedOnMd != null && i < _activeSeriesBasedOnMd.Count; i++)
            {
                if (_activeSeriesBasedOnMd[i] == null ||
                    _activeSeriesBasedOnMd[i].Security == null)
                {
                    continue;
                }
                if (_activeSeriesBasedOnMd[i].Security.Name == nameSecurity && _activeSeriesBasedOnMd[i].TimeFrameSpan == timeFrame)
                {
                    _activeSeriesBasedOnMd[i].SetNewCandleInArray(candle);
                }
            }
        }

        /// <summary>
        /// clear series from old data
        /// </summary>
        public void Clear()
        {
            try
            {
                if (_activeSeriesBasedOnTrades != null)
                {
                    for (int i = 0; i < _activeSeriesBasedOnTrades.Count; i++)
                    {
                        if (_activeSeriesBasedOnTrades[i] == null)
                        {
                            continue;
                        }
                        _activeSeriesBasedOnTrades[i].Clear();
                    }
                }
            }
            catch
            {
                // ignore
            }

            try
            {
                if (_activeSeriesBasedOnMd != null)
                {
                    for (int i = 0; i < _activeSeriesBasedOnMd.Count; i++)
                    {
                        _activeSeriesBasedOnMd[i].Clear();
                    }
                }
            }
            catch
            {
                // ignore
            }

            try
            {
                // one lock with the starter's Count+Dequeue and StartSeries Enqueue. Queue<T> is not thread safe (bug-0082)
                lock (_seriesListLock)
                {
                    if (_candleSeriesNeedToStart != null
                        && _candleSeriesNeedToStart.Count != 0)
                    {
                        _candleSeriesNeedToStart.Clear();
                    }
                }
            }
            catch
            {
                // ignore
            }
        }

        /// <summary>
        /// sync received data
        /// </summary>
        public void SynhSeries(List<string> nameSecurities)
        {
            if (nameSecurities == null || nameSecurities.Count == 0)
            {
                return;
            }

            List<CandleSeries> mySeries = new List<CandleSeries>();

            for (int i = 0; _activeSeriesBasedOnTrades != null && i < _activeSeriesBasedOnTrades.Count; i++)
            {
                if (_activeSeriesBasedOnTrades[i] == null)
                {
                    continue;
                }

                if (nameSecurities.Find(nameSec => nameSec == _activeSeriesBasedOnTrades[i].Security.Name) != null)
                {
                    mySeries.Add(_activeSeriesBasedOnTrades[i]);
                }
            }
            _activeSeriesBasedOnTrades = mySeries;

        }

        /// <summary>
        /// data type that tester ordered
        /// </summary>
        public TesterDataType TypeTesterData
        {
            get { return _typeTesterData; }
            set
            {
                _typeTesterData = value;
                for (int i = 0; _activeSeriesBasedOnTrades != null && i < _activeSeriesBasedOnTrades.Count; i++)
                {
                    _activeSeriesBasedOnTrades[i].TypeTesterData = value;
                }

                for (int i = 0; _activeSeriesBasedOnMd != null && i < _activeSeriesBasedOnMd.Count; i++)
                {
                    _activeSeriesBasedOnMd[i].TypeTesterData = value;
                }
            }

        }
        private TesterDataType _typeTesterData;

        #endregion

        #region Log

        private void SendLogMessage(string message, LogMessageType type)
        {
            if (LogMessageEvent != null)
            {
                LogMessageEvent(message, type);
            }
            else if (type == LogMessageType.Error
                && _isDisposed != true)
            {
                ServerMaster.SendNewLogMessage(message, LogMessageType.Error);
            }
        }

        public event Action<string, LogMessageType> LogMessageEvent;

        #endregion
    }
}