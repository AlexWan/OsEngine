/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using Newtonsoft.Json;
using OsEngine.Entity;
using OsEngine.Logging;
using OsEngine.Market.Servers.Entity;
using OsEngine.Market.Servers.HTX.Futures.Entity;
using RestSharp;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Threading;
using OsEngine.Entity.WebSocketOsEngine;
using OsEngine.Language;
using System.Security.Cryptography;
using System.Linq;


namespace OsEngine.Market.Servers.HTX.Futures
{
    public class HTXFuturesServer : AServer
    {
        public HTXFuturesServer(int uniqueNumber)
        {
            ServerNum = uniqueNumber;
            HTXFuturesServerRealization realization = new HTXFuturesServerRealization();
            ServerRealization = realization;

            CreateParameterString(OsLocalization.Market.ServerParamPublicKey, "");
            CreateParameterPassword(OsLocalization.Market.ServerParameterSecretKey, "");

            ServerParameters[0].Comment = OsLocalization.Market.Label246;
            ServerParameters[1].Comment = OsLocalization.Market.Label247;
        }
    }

    public class HTXFuturesServerRealization : IServerRealization
    {
        #region 1 Constructor, Status, Connection

        public HTXFuturesServerRealization()
        {
            ServerStatus = ServerConnectStatus.Disconnect;

            Thread threadMessageReaderPublic = new Thread(MessageReaderPublic);
            threadMessageReaderPublic.Name = "MessageReaderPublic";
            threadMessageReaderPublic.IsBackground = true;
            threadMessageReaderPublic.Start();

            Thread threadMessageReaderPrivate = new Thread(MessageReaderPrivate);
            threadMessageReaderPrivate.Name = "MessageReaderPrivate";
            threadMessageReaderPrivate.IsBackground = true;
            threadMessageReaderPrivate.Start();

            Thread threadCheckAliveWebSocket = new Thread(CheckAliveWebSocket);
            threadCheckAliveWebSocket.Name = "CheckAliveWebSocketHTXFutures";
            threadCheckAliveWebSocket.IsBackground = true;
            threadCheckAliveWebSocket.Start();

            Thread threadMessageReaderMarketDepth = new Thread(ThreadMessageReaderMarketDepth);
            threadMessageReaderMarketDepth.Name = "ThreadHtxFuturesMessageReaderMarketDepth";
            threadMessageReaderMarketDepth.IsBackground = true;
            threadMessageReaderMarketDepth.Start();

            Thread threadMessageReaderTrades = new Thread(ThreadMessageReaderTrades);
            threadMessageReaderTrades.Name = "ThreadHtxFuturesMessageReaderTrades";
            threadMessageReaderTrades.IsBackground = true;
            threadMessageReaderTrades.Start();
        }

        public DateTime ServerTime { get; set; }

        private WebProxy _myProxy;

        public void Connect(WebProxy proxy)
        {
            _myProxy = proxy;
            _accessKey = ((ServerParameterString)ServerParameters[0]).Value;
            _secretKey = ((ServerParameterPassword)ServerParameters[1]).Value;

            if (string.IsNullOrEmpty(_accessKey) ||
                string.IsNullOrEmpty(_secretKey))
            {
                SendLogMessage("Connection can be open. No keys", LogMessageType.Error);
                Disconnect();
                return;
            }
            try
            {
                string url = $"https://{_baseUrl}/api/v1/timestamp";
                RestClient client = new RestClient(url);

                if (_myProxy != null)
                {
                    client.Proxy = _myProxy;
                }

                RestRequest request = new RestRequest(Method.GET);
                IRestResponse responseMessage = client.Execute(request);

                // bug-0749: RestSharp не бросает сетевые/TLS-ошибки, они в ответе; без этой ветки отказ молча проглатывается
                if (responseMessage.ResponseStatus != ResponseStatus.Completed || responseMessage.ErrorException != null)
                {
                    SendLogMessage("Connect error. Url: " + "https://" + _baseUrl + "/api/v1/timestamp" + ". ResponseStatus: "
                        + responseMessage.ResponseStatus + ". StatusCode: " + responseMessage.StatusCode + ". Error: "
                        + (responseMessage.ErrorException != null ? responseMessage.ErrorException.ToString() : responseMessage.ErrorMessage),
                        LogMessageType.Error);
                }

                if (responseMessage.StatusCode == HttpStatusCode.OK)
                {
                    CreatePublicWebSocketConnect();
                    CreatePrivateWebSocketConnect();
                }
                else
                {
                    SendLogMessage("Connection can be open. HTXFutures. Error request", LogMessageType.Error);
                    Disconnect();
                }
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
                SendLogMessage("Connection can be open. HTXFutures. Error request", LogMessageType.Error);
                Disconnect();
            }
        }

        public void Dispose()
        {
            try
            {
                UnsubscribeFromAllWebSockets();
                DeleteWebSocketConnection();
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }

            _subscribedSecurities.Clear();

            _FIFOListWebSocketPublicMessage = new ConcurrentQueue<string>();
            _FIFOListWebSocketPrivateMessage = new ConcurrentQueue<string>();
            _queueMessageMarketDepth = new ConcurrentQueue<string>();
            _queueMessageTrades = new ConcurrentQueue<string>();

            Disconnect();
        }

        public void Disconnect()
        {
            if (ServerStatus != ServerConnectStatus.Disconnect)
            {
                ServerStatus = ServerConnectStatus.Disconnect;

                if (DisconnectEvent != null)
                {
                    DisconnectEvent();
                }
            }
        }

        public ServerType ServerType
        {
            get { return ServerType.HTXFutures; }
        }

        public ServerConnectStatus ServerStatus { get; set; }

        public event Action ConnectEvent;

        public event Action DisconnectEvent;

        public event Action ForceCheckOrdersAfterReconnectEvent { add { } remove { } }

        public bool IsCompletelyDeleted { get; set; }

        #endregion

        #region 2 Properties

        public List<IServerParameter> ServerParameters { get; set; }

        private string _accessKey;

        private string _secretKey;

        private string _baseUrl = "api.hbdm.com";

        private string _webSocketPathPublic = "/ws";

        private string _webSocketPathPrivate = "/notification";

        private int _limitCandles = 1990;

        #endregion

        #region 3 Securities

        public void GetSecurities()
        {
            try
            {
                string url = $"https://{_baseUrl}/api/v1/contract_contract_info";
                RestClient client = new RestClient(url);

                if (_myProxy != null)
                {
                    client.Proxy = _myProxy;
                }

                RestRequest request = new RestRequest(Method.GET);
                IRestResponse responseMessage = client.Execute(request);

                // bug-0749: RestSharp не бросает сетевые/TLS-ошибки, они в ответе; без этой ветки отказ молча проглатывается
                if (responseMessage.ResponseStatus != ResponseStatus.Completed || responseMessage.ErrorException != null)
                {
                    SendLogMessage("GetSecurities error. Url: " + "https://" + _baseUrl + "/api/v1/contract_contract_info" + ". ResponseStatus: "
                        + responseMessage.ResponseStatus + ". StatusCode: " + responseMessage.StatusCode + ". Error: "
                        + (responseMessage.ErrorException != null ? responseMessage.ErrorException.ToString() : responseMessage.ErrorMessage),
                        LogMessageType.Error);
                }

                if (responseMessage.StatusCode == HttpStatusCode.OK)
                {
                    ResponseMessageSecurities response = JsonConvert.DeserializeObject<ResponseMessageSecurities>(responseMessage.Content); ;

                    List<Security> securities = new List<Security>();

                    for (int i = 0; i < response.data.Count; i++)
                    {
                        ResponseMessageSecurities.Data item = response.data[i];

                        if (item.contract_status == "1")
                        {
                            Security newSecurity = new Security();

                            newSecurity.Exchange = ServerType.HTXFutures.ToString();
                            newSecurity.Name = JoinSecurityName(item.symbol, item.contract_type);
                            newSecurity.NameFull = item.contract_code;
                            newSecurity.NameClass = "Futures";
                            newSecurity.NameId = item.contract_code;
                            newSecurity.SecurityType = SecurityType.Futures;
                            decimal contractSize = GetContractSize(item.symbol);

                            newSecurity.DecimalsVolume = contractSize.ToString().DecimalsCount();
                            newSecurity.Lot = 1;
                            newSecurity.PriceStep = item.price_tick.Replace(',', '.').TrimEnd('0').TrimEnd('.').ToDecimal();
                            newSecurity.Decimals = item.price_tick.DecimalsCount();
                            newSecurity.PriceStepCost = newSecurity.PriceStep;
                            newSecurity.State = SecurityStateType.Activ;
                            newSecurity.MinTradeAmount = contractSize;
                            newSecurity.MinTradeAmountType = MinTradeAmountType.Contract;

                            if (newSecurity.DecimalsVolume == 0)
                            {
                                newSecurity.VolumeStep = 1;
                            }
                            else
                            {
                                newSecurity.VolumeStep = contractSize;
                            }

                            securities.Add(newSecurity);
                        }
                    }

                    if (securities.Count > 0)
                    {
                        securities = securities.OrderBy(s => s.Name).ToList();
                    }

                    SecurityEvent?.Invoke(securities);
                }
                else
                {
                    SendLogMessage($"Securities error. Code: {responseMessage.StatusCode}, {responseMessage.Content}", LogMessageType.Error);
                }
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }
        }

        private decimal GetContractSize(string symbol)
        {
            try
            {
                string name = symbol + "-USDT";
                string _baseUrl = "api.hbdm.com";

                string url = $"https://{_baseUrl}/linear-swap-api/v1/swap_contract_info?contract_code={name}";
                RestClient client = new RestClient(url);

                if (_myProxy != null)
                {
                    client.Proxy = _myProxy;
                }

                RestRequest request = new RestRequest(Method.GET);
                IRestResponse responseMessage = client.Execute(request);

                // bug-0749: RestSharp не бросает сетевые/TLS-ошибки, они в ответе; без этой ветки отказ молча проглатывается
                if (responseMessage.ResponseStatus != ResponseStatus.Completed || responseMessage.ErrorException != null)
                {
                    SendLogMessage("GetContractSize error. Url: " + "https://" + _baseUrl + "/linear-swap-api/v1/swap_contract_info" + ". ResponseStatus: "
                        + responseMessage.ResponseStatus + ". StatusCode: " + responseMessage.StatusCode + ". Error: "
                        + (responseMessage.ErrorException != null ? responseMessage.ErrorException.ToString() : responseMessage.ErrorMessage),
                        LogMessageType.Error);
                }

                if (!responseMessage.Content.Contains("error"))
                {
                    ResponseMessageSecurities response = JsonConvert.DeserializeObject<ResponseMessageSecurities>(responseMessage.Content);
                    decimal contractSize = response.data[0].contract_size.Replace(',', '.').TrimEnd('0').TrimEnd('.').ToDecimal();

                    return contractSize;
                }
                else
                {
                    SendLogMessage($"GetContractSize> Http State Code: {responseMessage.StatusCode}, {responseMessage.Content}", LogMessageType.Error);
                }
                return 0;
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
                return 0;
            }
        }

        private string JoinSecurityName(string symbol, string contractType)
        {
            string postfix = "_CQ";

            if (contractType == "this_week")
            {
                postfix = "_CW";
            }
            else if (contractType == "next_week")
            {
                postfix = "_NW";
            }
            return symbol + postfix;
        }

        public event Action<List<Security>> SecurityEvent;

        #endregion

        #region 4 Portfolios

        private RateGate _rateGatePortfolio = new RateGate(1, TimeSpan.FromMilliseconds(200));

        public void GetPortfolios()
        {
            CreateQueryPortfolio(true);
        }

        private void CreateQueryPortfolio(bool IsUpdateValueBegin)
        {
            _rateGatePortfolio.WaitToProceed();

            try
            {
                IRestResponse responseMessage = CreatePrivateQuery("/api/v1/contract_account_info", Method.POST);

                if (responseMessage.StatusCode == HttpStatusCode.OK)
                {
                    UpdatePorfolio(responseMessage.Content, IsUpdateValueBegin);
                }
                else
                {
                    SendLogMessage($"Http State Code: {responseMessage.StatusCode}, {responseMessage.Content}", LogMessageType.Error);
                }
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }
        }

        private void UpdatePorfolio(string json, bool IsUpdateValueBegin)
        {
            ResponseMessagePortfolios response = JsonConvert.DeserializeObject<ResponseMessagePortfolios>(json);
            List<ResponseMessagePortfolios.Data> item = response.data;

            Portfolio portfolio = new Portfolio();
            portfolio.Number = "HTXFuturesPortfolio";
            portfolio.ValueBegin = 1;
            portfolio.ValueCurrent = 1;

            for (int i = 0; item != null && i < item.Count; i++)
            {
                if (item[i].margin_balance == "0")
                {
                    continue;
                }
                PositionOnBoard pos = new PositionOnBoard();
                pos.PortfolioName = "HTXFuturesPortfolio";
                pos.SecurityNameCode = item[i].symbol.ToString();
                pos.ValueBlocked = item[i].margin_frozen.ToDecimal();
                pos.ValueCurrent = item[i].margin_balance.ToDecimal();

                portfolio.SetNewPosition(pos);
            }

            IRestResponse responseMessage = CreatePrivateQuery("/api/v1/contract_position_info", Method.POST);

            if (responseMessage.Content.Contains("\"status\":\"ok\""))
            {
                ResponseMessagePositions responsePosition = JsonConvert.DeserializeObject<ResponseMessagePositions>(responseMessage.Content);

                List<ResponseMessagePositions.Data> itemPosition = responsePosition.data;

                for (int j = 0; j < itemPosition.Count; j++)
                {
                    PositionOnBoard pos = new PositionOnBoard();

                    pos.PortfolioName = "HTXFuturesPortfolio";
                    pos.SecurityNameCode = itemPosition[j].symbol;
                    pos.ValueBlocked = itemPosition[j].frozen.ToDecimal();
                    pos.ValueCurrent = itemPosition[j].volume.ToDecimal();

                    if (IsUpdateValueBegin)
                    {
                        pos.ValueBegin = itemPosition[j].volume.ToDecimal();
                    }
                    portfolio.SetNewPosition(pos);
                }

                PortfolioEvent?.Invoke(new List<Portfolio> { portfolio });
            }
        }

        public event Action<List<Portfolio>> PortfolioEvent;

        #endregion

        #region 5 Data

        public List<Candle> GetLastCandleHistory(Security security, TimeFrameBuilder timeFrameBuilder, int candleCount)
        {
            int tfTotalMinutes = (int)timeFrameBuilder.TimeFrameTimeSpan.TotalMinutes;
            DateTime endTime = DateTime.Now;
            DateTime startTime = endTime.AddMinutes(-tfTotalMinutes * candleCount);

            return GetCandleDataToSecurity(security, timeFrameBuilder, startTime, endTime, endTime);
        }

        public List<Candle> GetCandleDataToSecurity(Security security, TimeFrameBuilder timeFrameBuilder,
            DateTime startTime, DateTime endTime, DateTime actualTime)
        {
            if (!CheckTime(startTime, endTime, actualTime))
            {
                return null;
            }

            int tfTotalMinutes = (int)timeFrameBuilder.TimeFrameTimeSpan.TotalMinutes;

            if (!CheckTf(tfTotalMinutes))
            {
                return null;
            }

            List<Candle> allCandles = new List<Candle>();

            DateTime startTimeData = startTime;
            DateTime endTimeData = startTimeData.AddMinutes(tfTotalMinutes * _limitCandles);
            if (endTimeData > DateTime.Now)
            {
                endTimeData = DateTime.Now;
            }

            do
            {
                long from = TimeManager.GetTimeStampSecondsToDateTime(startTimeData);
                long to = TimeManager.GetTimeStampSecondsToDateTime(endTimeData);

                string interval = GetInterval(timeFrameBuilder.TimeFrameTimeSpan);

                List<Candle> candles = RequestCandleHistory(security.Name, interval, from, to);

                if (candles == null || candles.Count == 0)
                {
                    break;
                }

                if (allCandles.Count > 0 && allCandles[allCandles.Count - 1].TimeStart == candles[0].TimeStart)
                {
                    candles.RemoveAt(0);
                }

                if (candles.Count == 0)
                {
                    break;
                }

                Candle last = candles[candles.Count - 1];

                if (last.TimeStart >= endTime)

                {
                    for (int i = 0; i < candles.Count; i++)
                    {
                        if (candles[i].TimeStart <= endTime)
                        {
                            allCandles.Add(candles[i]);
                        }
                    }
                    break;
                }

                allCandles.AddRange(candles);

                startTimeData = endTimeData;
                endTimeData = startTimeData.AddMinutes(tfTotalMinutes * _limitCandles);

                if (startTimeData >= DateTime.Now)
                {
                    break;
                }

                if (endTimeData > DateTime.Now)
                {
                    endTimeData = DateTime.Now;
                }

            } while (true);

            return allCandles;
        }

        private bool CheckTime(DateTime startTime, DateTime endTime, DateTime actualTime)
        {
            if (startTime >= endTime ||
                startTime >= DateTime.Now ||
                actualTime > endTime ||
                actualTime > DateTime.Now ||
                endTime < DateTime.UtcNow.AddYears(-20))
            {
                return false;
            }
            return true;
        }

        private bool CheckTf(int timeFrameMinutes)
        {
            if (timeFrameMinutes == 1 ||
                timeFrameMinutes == 5 ||
                timeFrameMinutes == 15 ||
                timeFrameMinutes == 30 ||
                timeFrameMinutes == 60 ||
                timeFrameMinutes == 240 ||
                timeFrameMinutes == 1440)
            {
                return true;
            }
            return false;
        }

        private string GetInterval(TimeSpan timeFrame)
        {
            switch (timeFrame.TotalMinutes)
            {
                case 1:
                    return "1min";
                case 5:
                    return "5min";
                case 15:
                    return "15min";
                case 30:
                    return "30min";
                case 60:
                    return "60min";
                case 240:
                    return "4hour";
                case 1440:
                    return "1day";
                default:
                    return null;
            }
        }

        private readonly RateGate _rgCandleData = new RateGate(1, TimeSpan.FromMilliseconds(100));

        private List<Candle> RequestCandleHistory(string security, string interval, long fromTimeStamp, long toTimeStamp)
        {
            _rgCandleData.WaitToProceed();

            try
            {
                string queryParam = $"symbol={security}&";
                queryParam += $"period={interval}&";
                queryParam += $"from={fromTimeStamp}&";
                queryParam += $"to={toTimeStamp}";

                string url = $"https://{_baseUrl}/market/history/kline?{queryParam}";
                RestClient client = new RestClient(url);

                if (_myProxy != null)
                {
                    client.Proxy = _myProxy;
                }

                RestRequest request = new RestRequest(Method.GET);
                IRestResponse responseMessage = client.Execute(request);

                // bug-0749: RestSharp не бросает сетевые/TLS-ошибки, они в ответе; без этой ветки отказ молча проглатывается
                if (responseMessage.ResponseStatus != ResponseStatus.Completed || responseMessage.ErrorException != null)
                {
                    SendLogMessage("RequestCandleHistory error. Url: " + "https://" + _baseUrl + "/market/history/kline" + ". ResponseStatus: "
                        + responseMessage.ResponseStatus + ". StatusCode: " + responseMessage.StatusCode + ". Error: "
                        + (responseMessage.ErrorException != null ? responseMessage.ErrorException.ToString() : responseMessage.ErrorMessage),
                        LogMessageType.Error);
                }

                if (!responseMessage.Content.Contains("error"))
                {
                    return ConvertCandles(responseMessage.Content);
                }
                else
                {
                    SendLogMessage($"Http State Code: {responseMessage.StatusCode} - {responseMessage.Content}", LogMessageType.Error);
                }
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }
            return null;
        }

        private List<Candle> ConvertCandles(string json)
        {
            ResponseMessageCandles response = JsonConvert.DeserializeObject<ResponseMessageCandles>(json);

            List<Candle> candles = new List<Candle>();

            List<ResponseMessageCandles.Data> item = response.data;

            if (item == null)
            {
                return null;
            }

            if (item.Count == 0)
            {
                return null;
            }

            for (int i = 0; i < item.Count; i++)
            {
                if (CheckCandlesToZeroData(item[i]))
                {
                    continue;
                }

                Candle candle = new Candle();

                candle.State = CandleState.Finished;
                candle.TimeStart = TimeManager.GetDateTimeFromTimeStampSeconds(long.Parse(item[i].id));
                candle.Volume = item[i].vol.ToDecimal();
                candle.Close = item[i].close.ToDecimal();
                candle.High = item[i].high.ToDecimal();
                candle.Low = item[i].low.ToDecimal();
                candle.Open = item[i].open.ToDecimal();

                candles.Add(candle);
            }
            return candles;
        }

        private bool CheckCandlesToZeroData(ResponseMessageCandles.Data item)
        {
            if (item.close.ToDecimal() == 0 ||
                item.open.ToDecimal() == 0 ||
                item.high.ToDecimal() == 0 ||
                item.low.ToDecimal() == 0)
            {
                return true;
            }
            return false;
        }

        public List<Trade> GetTickDataToSecurity(Security security, DateTime startTime, DateTime endTime, DateTime actualTime)
        {
            return null;
        }

        #endregion

        #region 6 WebSocket creation

        private List<WebSocket> _webSocketPublic = new List<WebSocket>();

        private WebSocket _webSocketPrivate;

        private void CreatePublicWebSocketConnect()
        {
            WebSocket newSocket = null;

            try
            {
                if (_FIFOListWebSocketPublicMessage == null)
                {
                    _FIFOListWebSocketPublicMessage = new ConcurrentQueue<string>();
                }

                newSocket = CreateNewPublicSocket();
            }
            catch (Exception ex)
            {
                SendLogMessage($"{ex.Message} {ex.StackTrace}", LogMessageType.Error);
            }

            // The local catch swallows factory failure. The throw outside it rejects the session.
            if (newSocket == null)
            {
                throw new InvalidOperationException("HTXFutures public socket creation failed.");
            }

            _webSocketPublic.Add(newSocket);
        }

        private WebSocket CreateNewPublicSocket()
        {
            try
            {
                WebSocket webSocketPublicNew = new WebSocket($"wss://{_baseUrl}{_webSocketPathPublic}");

                if (_myProxy != null)
                {
                    webSocketPublicNew.SetProxy(_myProxy);
                }

                webSocketPublicNew.EmitOnPing = true;
                webSocketPublicNew.OnOpen += webSocketPublic_OnOpen;
                webSocketPublicNew.OnMessage += webSocketPublic_OnMessage;
                webSocketPublicNew.OnError += webSocketPublic_OnError;
                webSocketPublicNew.OnClose += webSocketPublic_OnClose;
                webSocketPublicNew.ConnectAsync();

                return webSocketPublicNew;
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
                return null;
            }
        }

        private void CreatePrivateWebSocketConnect()
        {
            try
            {
                if (_webSocketPrivate != null)
                {
                    return;
                }

                _webSocketPrivate = new WebSocket($"wss://{_baseUrl}{_webSocketPathPrivate}");

                if (_myProxy != null)
                {
                    _webSocketPrivate.SetProxy(_myProxy);
                }

                _webSocketPrivate.OnOpen += webSocketPrivate_OnOpen;
                _webSocketPrivate.OnMessage += webSocketPrivate_OnMessage;
                _webSocketPrivate.OnError += webSocketPrivate_OnError;
                _webSocketPrivate.OnClose += webSocketPrivate_OnClose;
                _webSocketPrivate.ConnectAsync();

            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }
        }

        private void DeleteWebSocketConnection()
        {
            if (_webSocketPublic != null)
            {
                try
                {
                    for (int i = 0; i < _webSocketPublic.Count; i++)
                    {
                        WebSocket webSocketPublic = _webSocketPublic[i];

                        // A null must not abort unsubscribe of the remaining sockets.
                        if (webSocketPublic == null)
                        {
                            continue;
                        }

                        webSocketPublic.OnOpen -= webSocketPublic_OnOpen;
                        webSocketPublic.OnClose -= webSocketPublic_OnClose;
                        webSocketPublic.OnMessage -= webSocketPublic_OnMessage;
                        webSocketPublic.OnError -= webSocketPublic_OnError;

                        if (webSocketPublic.ReadyState == WebSocketState.Open)
                        {
                            webSocketPublic.CloseAsync();
                        }

                        webSocketPublic = null;
                    }
                }
                catch
                {
                    // ignore
                }

                _webSocketPublic.Clear();
            }

            if (_webSocketPrivate != null)
            {
                try
                {
                    _webSocketPrivate.OnOpen -= webSocketPrivate_OnOpen;
                    _webSocketPrivate.OnMessage -= webSocketPrivate_OnMessage;
                    _webSocketPrivate.OnError -= webSocketPrivate_OnError;
                    _webSocketPrivate.OnClose -= webSocketPrivate_OnClose;
                    _webSocketPrivate.CloseAsync();
                }
                catch
                {
                    // ignore
                }

                _webSocketPrivate = null;
            }
        }

        private readonly object _lockerCheckActivateionSockets = new object();

        private void CheckActivationSockets()
        {
            lock (_lockerCheckActivateionSockets)
            {
                if (_webSocketPrivate == null
                    || _webSocketPrivate.ReadyState != WebSocketState.Open)
                {
                    Disconnect();
                    return;
                }

                if (_webSocketPublic.Count == 0)
                {
                    Disconnect();
                    return;
                }

                WebSocket webSocketPublic = _webSocketPublic[0];

                if (webSocketPublic == null
                    || webSocketPublic?.ReadyState != WebSocketState.Open)
                {
                    Disconnect();
                    return;
                }

                if (ServerStatus == ServerConnectStatus.Disconnect)
                {
                    ServerStatus = ServerConnectStatus.Connect;

                    if (ConnectEvent != null)
                    {
                        ConnectEvent();
                    }
                }
            }
        }

        #endregion

        #region 7 WebSocket events

        private void webSocketPublic_OnError(object sender, ErrorEventArgs e)
        {
            try
            {
                if (ServerStatus == ServerConnectStatus.Disconnect)
                {
                    return;
                }

                if (e.Exception != null)
                {
                    string message = e.Exception.ToString();

                    if (message.Contains("The remote party closed the WebSocket connection"))
                    {
                        // ignore
                    }
                    else
                    {
                        SendLogMessage(e.Exception.ToString(), LogMessageType.Error);
                    }
                }
            }
            catch (Exception ex)
            {
                SendLogMessage("Data socket error" + ex.ToString(), LogMessageType.Error);
            }
        }

        private void webSocketPublic_OnMessage(object sender, MessageEventArgs e)
        {
            try
            {
                if (ServerStatus == ServerConnectStatus.Disconnect)
                {
                    return;
                }

                if (e == null)
                {
                    return;
                }
                if (_FIFOListWebSocketPublicMessage == null)
                {
                    return;
                }

                if (e.IsBinary)
                {
                    _FIFOListWebSocketPublicMessage.Enqueue(Decompress(e.RawData));
                }
                else if (e.IsText)
                {
                    _FIFOListWebSocketPublicMessage.Enqueue(e.Data);
                }

            }
            catch (Exception error)
            {
                SendLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void webSocketPublic_OnClose(object sender, CloseEventArgs e)
        {
            try
            {
                if (ServerStatus != ServerConnectStatus.Disconnect)
                {
                    string message = this.GetType().Name + OsLocalization.Market.Message101 + "\n";
                    message += OsLocalization.Market.Message102;

                    SendLogMessage(message, LogMessageType.Error);
                    ServerStatus = ServerConnectStatus.Disconnect;
                    DisconnectEvent?.Invoke();
                }
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void webSocketPublic_OnOpen(object sender, EventArgs e)
        {
            try
            {
                if (ServerStatus == ServerConnectStatus.Disconnect)
                {
                    SendLogMessage("HTXFutures connection websocket public open", LogMessageType.System);
                    CheckActivationSockets();
                }
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void webSocketPrivate_OnError(object sender, ErrorEventArgs e)
        {
            try
            {
                if (ServerStatus == ServerConnectStatus.Disconnect)
                {
                    return;
                }

                if (e.Exception != null)
                {
                    string message = e.Exception.ToString();

                    if (message.Contains("The remote party closed the WebSocket connection"))
                    {
                        // ignore
                    }
                    else
                    {
                        SendLogMessage(e.Exception.ToString(), LogMessageType.Error);
                    }
                }
            }
            catch (Exception ex)
            {
                SendLogMessage("Data socket error" + ex.ToString(), LogMessageType.Error);
            }
        }

        private void webSocketPrivate_OnMessage(object sender, MessageEventArgs e)
        {
            try
            {
                if (ServerStatus == ServerConnectStatus.Disconnect)
                {
                    return;
                }

                if (e == null)
                {
                    return;
                }

                if (_FIFOListWebSocketPrivateMessage == null)
                {
                    return;
                }

                if (e.IsBinary)
                {
                    _FIFOListWebSocketPrivateMessage.Enqueue(Decompress(e.RawData));
                }
                else if (e.IsText)
                {
                    _FIFOListWebSocketPrivateMessage.Enqueue(e.Data);
                }
            }
            catch (Exception error)
            {
                SendLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void webSocketPrivate_OnClose(object sender, CloseEventArgs e)
        {
            try
            {
                if (ServerStatus != ServerConnectStatus.Disconnect)
                {
                    string message = this.GetType().Name + OsLocalization.Market.Message101 + "\n";
                    message += OsLocalization.Market.Message102;

                    SendLogMessage(message, LogMessageType.Error);
                    ServerStatus = ServerConnectStatus.Disconnect;
                    DisconnectEvent?.Invoke();
                }
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void webSocketPrivate_OnOpen(object sender, EventArgs e)
        {
            try
            {
                string authRequest = BuildSign();
                _webSocketPrivate.SendAsync(authRequest);
                SendLogMessage("HTXFutures connection websocket private open", LogMessageType.System);
                CheckActivationSockets();
            }
            catch (Exception error)
            {
                SendLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        #endregion

        #region 8 WebSocket check alive

        private void CheckAliveWebSocket()
        {
            while (true)
            {
                try
                {
                    Thread.Sleep(10000);

                    if (IsCompletelyDeleted == true)
                    {
                        return;
                    }

                    if (ServerStatus == ServerConnectStatus.Disconnect)
                    {
                        continue;
                    }

                    if (_webSocketPrivate != null && _webSocketPrivate.ReadyState == WebSocketState.Open ||
                        _webSocketPrivate.ReadyState == WebSocketState.Connecting)
                    {
                        // Supports one-way heartbeat.
                        string timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
                        //_webSocketPrivate.Send($"{{\"op\": \"ping\",\"ts\": \"{timestamp}\"}}");
                    }
                    else
                    {
                        Disconnect();
                    }

                    for (int i = 0; i < _webSocketPublic.Count; i++)
                    {
                        WebSocket webSocketPublic = _webSocketPublic[i];

                        if (webSocketPublic != null
                            && webSocketPublic?.ReadyState == WebSocketState.Open)
                        {
                            // Supports two-way heartbeat
                            string timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
                            webSocketPublic.SendAsync($"{{\"ping\": \"{timestamp}\"}}");
                        }
                        else
                        {
                            Disconnect();
                        }
                    }
                }
                catch (Exception ex)
                {
                    SendLogMessage($"{ex.Message} {ex.StackTrace}", LogMessageType.Error);
                    Thread.Sleep(5000);
                }
            }
        }

        #endregion

        #region 9 Security subscribe

        private RateGate _rateGateSubscribe = new RateGate(1, TimeSpan.FromMilliseconds(200));

        public void Subscribe(Security security)
        {
            try
            {
                _rateGateSubscribe.WaitToProceed();
                CreateSubscribeSecurityMessageWebSocket(security);
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }
        }

        private List<string> _subscribedSecurities = new List<string>();

        private void CreateSubscribeSecurityMessageWebSocket(Security security)
        {
            if (ServerStatus == ServerConnectStatus.Disconnect)
            {
                return;
            }

            if (_webSocketPublic == null)
            {
                return;
            }

            for (int i = 0; i < _subscribedSecurities.Count; i++)
            {
                if (_subscribedSecurities[i].Equals(security.Name))
                {
                    return;
                }
            }

            _subscribedSecurities.Add(security.Name);

            if (_webSocketPublic.Count == 0)
            {
                return;
            }

            WebSocket webSocketPublic = _webSocketPublic[_webSocketPublic.Count - 1];

            if (webSocketPublic.ReadyState == WebSocketState.Open
                && _subscribedSecurities.Count != 0
                && _subscribedSecurities.Count % 50 == 0)
            {
                // creating a new socket
                WebSocket newSocket = CreateNewPublicSocket();

                if (newSocket == null)
                {
                    SendLogMessage($"{this.GetType().Name} Public socket creation failed during subscription split. Rotation aborted.", LogMessageType.Error);
                }
                else
                {
                    DateTime timeEnd = DateTime.Now.AddSeconds(10);

                    while (newSocket.ReadyState != WebSocketState.Open)
                    {
                        Thread.Sleep(1000);

                        if (timeEnd < DateTime.Now)
                        {
                            break;
                        }
                    }

                    if (newSocket.ReadyState == WebSocketState.Open)
                    {
                        _webSocketPublic.Add(newSocket);
                        webSocketPublic = newSocket;
                    }
                    // Abandoned on timeout. Helper detaches handlers first: no false DisconnectEvent.
                    else { AbandonPublicSocket(newSocket); }
                }
            }

            string clientId = "";

            if (webSocketPublic != null)
            {
                string topic = $"market.{security.Name}.depth.step0";
                webSocketPublic.SendAsync($"{{ \"sub\": \"{topic}\",\"id\": \"{clientId}\" }}");

                topic = $"market.{security.Name}.trade.detail";
                webSocketPublic.SendAsync($"{{ \"sub\": \"{topic}\",\"id\": \"{clientId}\" }}");
            }
        }

        private void AbandonPublicSocket(WebSocket socket)
        {
            try
            {
                if (socket == null)
                {
                    return;
                }

                socket.OnOpen -= webSocketPublic_OnOpen;
                socket.OnClose -= webSocketPublic_OnClose;
                socket.OnMessage -= webSocketPublic_OnMessage;
                socket.OnError -= webSocketPublic_OnError;

                if (socket.ReadyState == WebSocketState.Open)
                {
                    socket.CloseAsync();
                }

                socket.Dispose();
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void SendSubscribePrivate()
        {
            string clientId = "";
            string channelOrders = "orders.*";
            string channelAccounts = "accounts.*";
            string channelPositions = "positions.*";

            _webSocketPrivate.SendAsync($"{{\"op\":\"sub\", \"topic\":\"{channelOrders}\", \"cid\": \"{clientId}\" }}");
            _webSocketPrivate.SendAsync($"{{\"op\":\"sub\", \"topic\":\"{channelAccounts}\", \"cid\": \"{clientId}\" }}");
            _webSocketPrivate.SendAsync($"{{\"op\":\"sub\", \"topic\":\"{channelPositions}\", \"cid\": \"{clientId}\" }}");
        }

        private void CreatePingMessageWebSocketPublic(string message)
        {
            if (_webSocketPublic == null)
            {
                return;
            }
            else
            {
                for (int i = 0; i < _webSocketPublic.Count; i++)
                {
                    WebSocket webSocketPublic = _webSocketPublic[i];

                    try
                    {
                        if (webSocketPublic != null
                        && webSocketPublic?.ReadyState == WebSocketState.Open)
                        {
                            ResponsePingPublic response = JsonConvert.DeserializeObject<ResponsePingPublic>(message);
                            webSocketPublic.SendAsync($"{{\"pong\": \"{response.ping}\"}}");
                        }
                    }
                    catch (Exception ex)
                    {
                        SendLogMessage($"{ex.Message} {ex.StackTrace}", LogMessageType.Error);
                    }
                }
            }
        }

        private void CreatePingMessageWebSocketPrivate(string message)
        {
            if (_webSocketPrivate == null)
            {
                return;
            }
            else
            {
                try
                {
                    ResponsePingPrivate response = JsonConvert.DeserializeObject<ResponsePingPrivate>(message);
                    _webSocketPrivate.SendAsync($"{{\"op\": \"pong\",\"ts\": \"{response.ts}\"}}");
                }
                catch (Exception ex)
                {
                    SendLogMessage($"{ex.Message} {ex.StackTrace}", LogMessageType.Error);
                }
            }
        }

        private void UnsubscribeFromAllWebSockets()
        {
            if (_webSocketPublic != null
                && _webSocketPublic.Count != 0)
            {

                for (int i = 0; i < _webSocketPublic.Count; i++)
                {
                    WebSocket webSocketPublic = _webSocketPublic[i];

                    try
                    {
                        if (webSocketPublic != null && webSocketPublic?.ReadyState == WebSocketState.Open)
                        {
                            if (_subscribedSecurities != null)
                            {
                                for (int j = 0; j < _subscribedSecurities.Count; j++)
                                {
                                    string securityName = _subscribedSecurities[j];

                                    string topic = $"market.{securityName}.depth.step0";
                                    webSocketPublic.SendAsync($"{{\"action\": \"unsub\",\"ch\": \"{topic}\"}}");

                                    topic = $"market.{securityName}.trade.detail";
                                    webSocketPublic.SendAsync($"{{\"action\": \"unsub\",\"ch\": \"{topic}\"}}");
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        SendLogMessage($"{ex.Message} {ex.StackTrace}", LogMessageType.Error);
                    }
                }
            }

            if (_webSocketPrivate != null
                && _webSocketPrivate.ReadyState == WebSocketState.Open)
            {
                try
                {
                    string channelOrders = "orders.*";
                    string channelAccounts = "accounts.*";
                    string channelPositions = "positions.*";

                    _webSocketPrivate.SendAsync($"{{\"action\": \"unsub\",\"ch\": \"{channelOrders}\"}}");
                    _webSocketPrivate.SendAsync($"{{\"action\": \"unsub\",\"ch\": \"{channelAccounts}\"}}");
                    _webSocketPrivate.SendAsync($"{{\"action\": \"unsub\",\"ch\": \"{channelPositions}\"}}");

                }
                catch
                {
                    // ignore
                }
            }
        }

        public bool SubscribeNews()
        {
            return false;
        }

        public event Action<News> NewsEvent { add { } remove { } }

        #endregion

        #region 10 WebSocket parsing the messages

        private ConcurrentQueue<string> _FIFOListWebSocketPublicMessage = new ConcurrentQueue<string>();

        private ConcurrentQueue<string> _FIFOListWebSocketPrivateMessage = new ConcurrentQueue<string>();

        private ConcurrentQueue<string> _queueMessageMarketDepth = new ConcurrentQueue<string>();

        private ConcurrentQueue<string> _queueMessageTrades = new ConcurrentQueue<string>();

        private void MessageReaderPublic()
        {
            while (true)
            {
                try
                {
                    if (_FIFOListWebSocketPublicMessage.IsEmpty)
                    {
                        if (IsCompletelyDeleted == true)
                        {
                            return;
                        }

                        Thread.Sleep(1);
                    }
                    else
                    {
                        string message;

                        _FIFOListWebSocketPublicMessage.TryDequeue(out message);

                        if (message == null)
                        {
                            continue;
                        }

                        if (message.Contains("ping"))
                        {
                            CreatePingMessageWebSocketPublic(message);
                            continue;
                        }

                        if (message.Contains("pong"))
                        {
                            continue;
                        }

                        if (message.Contains("depth"))
                        {
                            _queueMessageMarketDepth.Enqueue(message);
                            continue;
                        }

                        if (message.Contains("trade.detail"))
                        {
                            _queueMessageTrades.Enqueue(message);
                            continue;
                        }

                        if (message.Contains("error"))
                        {
                            SendLogMessage("Message public str: \n" + message, LogMessageType.Error);
                            continue;
                        }
                    }
                }
                catch (Exception exception)
                {
                    SendLogMessage(exception.ToString(), LogMessageType.Error);
                    Thread.Sleep(5000);
                }
            }
        }

        private void MessageReaderPrivate()
        {
            while (true)
            {
                try
                {
                    if (_FIFOListWebSocketPrivateMessage.IsEmpty)
                    {
                        if (IsCompletelyDeleted == true)
                        {
                            return;
                        }

                        Thread.Sleep(1);
                    }
                    else
                    {
                        string message;

                        _FIFOListWebSocketPrivateMessage.TryDequeue(out message);

                        if (message == null)
                        {
                            continue;
                        }

                        if (message.Contains("ping"))
                        {
                            CreatePingMessageWebSocketPrivate(message);
                            continue;
                        }

                        if (message.Contains("auth"))
                        {
                            SendSubscribePrivate();
                            continue;
                        }

                        if (message.Contains("orders."))
                        {
                            UpdateOrder(message);
                            continue;
                        }

                        if (message.Contains("accounts."))
                        {
                            UpdatePortfolioFromSubscribe(message);
                            continue;
                        }

                        if (message.Contains("positions."))
                        {
                            UpdatePositionFromSubscribe(message);
                            continue;
                        }

                        if (message.Contains("error"))
                        {
                            SendLogMessage("Message private str: \n" + message, LogMessageType.Error);
                            continue;
                        }
                    }
                }
                catch (Exception exception)
                {
                    SendLogMessage(exception.ToString(), LogMessageType.Error);
                    Thread.Sleep(5000);
                }
            }
        }

        private void ThreadMessageReaderTrades()
        {
            while (true)
            {
                try
                {
                    if (_queueMessageTrades.IsEmpty)
                    {
                        if (IsCompletelyDeleted == true)
                        {
                            return;
                        }

                        Thread.Sleep(1);
                    }
                    else
                    {
                        string message;

                        if (_queueMessageTrades.TryDequeue(out message))
                        {
                            UpdateTrade(message);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Thread.Sleep(5000);
                    SendLogMessage(ex.Message, LogMessageType.Error);
                }
            }
        }

        private void ThreadMessageReaderMarketDepth()
        {
            while (true)
            {
                try
                {
                    if (_queueMessageMarketDepth.IsEmpty)
                    {
                        if (IsCompletelyDeleted == true)
                        {
                            return;
                        }

                        Thread.Sleep(1);
                    }
                    else
                    {
                        string message;

                        if (_queueMessageMarketDepth.TryDequeue(out message))
                        {
                            UpdateDepth(message);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Thread.Sleep(5000);
                    SendLogMessage(ex.Message, LogMessageType.Error);
                }
            }
        }

        private void UpdateTrade(string message)
        {
            try
            {
                ResponseChannelTrades responseTrade = JsonConvert.DeserializeObject<ResponseChannelTrades>(message);

                if (responseTrade == null)
                {
                    return;
                }

                if (responseTrade.tick == null)
                {
                    return;
                }

                List<ResponseChannelTrades.Data> item = responseTrade.tick.data;

                for (int i = 0; i < item.Count; i++)
                {
                    Trade trade = new Trade();
                    trade.SecurityNameCode = GetSecurityName(responseTrade.ch);
                    trade.Price = item[i].price.ToDecimal();
                    trade.Id = item[i].id;
                    trade.Time = TimeManager.GetDateTimeFromTimeStamp(Convert.ToInt64(item[i].ts));
                    trade.Volume = item[i].amount.ToDecimal();
                    trade.Side = item[i].direction.Equals("buy") ? Side.Buy : Side.Sell;

                    NewTradesEvent?.Invoke(trade);
                }
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.Message, LogMessageType.Error);
            }
        }

        private void UpdateDepth(string message)
        {
            try
            {
                ResponseChannelBook responseDepth = JsonConvert.DeserializeObject<ResponseChannelBook>(message);

                ResponseChannelBook.Tick item = responseDepth.tick;

                if (item == null)
                {
                    return;
                }

                if (item.asks.Count == 0 && item.bids.Count == 0)
                {
                    return;
                }

                MarketDepth marketDepth = new MarketDepth();

                List<MarketDepthLevel> ascs = new List<MarketDepthLevel>();
                List<MarketDepthLevel> bids = new List<MarketDepthLevel>();

                marketDepth.SecurityNameCode = responseDepth.ch.Split('.')[1];

                if (item.asks.Count > 0)
                {
                    for (int i = 0; i < 25 && i < item.asks.Count; i++)
                    {
                        if (item.asks[i].Count < 2)
                        {
                            continue;
                        }

                        double ask = item.asks[i][1].ToString().ToDouble();
                        double price = item.asks[i][0].ToString().ToDouble();

                        if (ask == 0 ||
                            price == 0)
                        {
                            continue;
                        }

                        MarketDepthLevel level = new MarketDepthLevel();
                        level.Ask = ask;
                        level.Price = price;
                        ascs.Add(level);
                    }
                }

                if (item.bids.Count > 0)
                {
                    for (int i = 0; i < 25 && i < item.bids.Count; i++)
                    {
                        if (item.bids[i].Count < 2)
                        {
                            continue;
                        }

                        double bid = item.bids[i][1].ToString().ToDouble();
                        double price = item.bids[i][0].ToString().ToDouble();

                        if (bid == 0 ||
                            price == 0)
                        {
                            continue;
                        }

                        MarketDepthLevel level = new MarketDepthLevel();
                        level.Bid = bid;
                        level.Price = price;
                        bids.Add(level);
                    }
                }

                if (ascs.Count == 0 ||
                    bids.Count == 0)
                {
                    return;
                }

                marketDepth.Asks = ascs;
                marketDepth.Bids = bids;
                marketDepth.Time
                    = TimeManager.GetDateTimeFromTimeStamp(Convert.ToInt64(responseDepth.ts));

                if (marketDepth.Time < _lastTimeMd)
                {
                    marketDepth.Time = _lastTimeMd;
                }
                else if (marketDepth.Time == _lastTimeMd)
                {
                    _lastTimeMd = DateTime.FromBinary(_lastTimeMd.Ticks + 1);
                    marketDepth.Time = _lastTimeMd;
                }

                _lastTimeMd = marketDepth.Time;

                MarketDepthEvent?.Invoke(marketDepth);
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.Message, LogMessageType.Error);
            }
        }

        private DateTime _lastTimeMd;

        private string GetSecurityName(string ch)
        {
            string[] strings = ch.Split('.');
            return strings[1];
        }

        private void UpdateMyTrade(ResponseChannelUpdateOrder response)
        {
            for (int i = 0; i < response.trade.Count; i++)
            {
                MyTrade myTrade = new MyTrade();

                myTrade.Time = TimeManager.GetDateTimeFromTimeStamp(Convert.ToInt64(response.trade[i].created_at));
                myTrade.NumberOrderParent = response.order_id;
                myTrade.NumberTrade = response.trade[i].id;
                myTrade.Price = response.trade[i].trade_price.ToDecimal();
                myTrade.SecurityNameCode = JoinSecurityName(response.symbol, response.contract_type);
                myTrade.Side = response.direction.Equals("buy") ? Side.Buy : Side.Sell;
                myTrade.Volume = response.trade[i].trade_volume.ToDecimal();

                MyTradeEvent?.Invoke(myTrade);
            }
        }

        private void UpdateOrder(string message)
        {
            try
            {
                ResponseChannelUpdateOrder response = JsonConvert.DeserializeObject<ResponseChannelUpdateOrder>(message);

                if (response == null)
                {
                    return;
                }

                if (string.IsNullOrEmpty(response.order_id))
                {
                    return;
                }

                Order newOrder = new Order();
                newOrder.TimeCallBack = TimeManager.GetDateTimeFromTimeStamp(long.Parse(response.ts));
                newOrder.TimeCreate = TimeManager.GetDateTimeFromTimeStamp(long.Parse(response.created_at));
                newOrder.ServerType = ServerType.HTXFutures;
                newOrder.SecurityNameCode = JoinSecurityName(response.symbol, response.contract_type);

                try
                {
                    newOrder.NumberUser = Convert.ToInt32(response.client_order_id);
                }
                catch
                {
                    // ignore
                }

                newOrder.NumberMarket = response.order_id.ToString();

                newOrder.Side = response.direction.Equals("buy") ? Side.Buy : Side.Sell;
                newOrder.State = GetOrderState(response.status);
                newOrder.Volume = response.volume.ToDecimal();
                newOrder.Price = response.price.ToDecimal();
                newOrder.PortfolioNumber = $"HTXFuturesPortfolio";
                newOrder.PositionConditionType = response.offset == "open" ? OrderPositionConditionType.Open : OrderPositionConditionType.Close;

                MyOrderEvent?.Invoke(newOrder);

                if (response.trade != null)
                {
                    UpdateMyTrade(response);
                }
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.Message, LogMessageType.Error);
            }
        }

        private OrderStateType GetOrderState(string orderStateResponse)
        {
            OrderStateType stateType;

            switch (orderStateResponse)
            {
                case ("1"):
                    stateType = OrderStateType.Pending;
                    break;
                case ("2"):
                    stateType = OrderStateType.Pending;
                    break;
                case ("3"):
                    stateType = OrderStateType.Active;
                    break;
                case ("4"):
                    stateType = OrderStateType.Partial;
                    break;
                case ("5"):
                    stateType = OrderStateType.Cancel;
                    break;
                case ("6"):
                    stateType = OrderStateType.Done;
                    break;
                case ("7"):
                    stateType = OrderStateType.Cancel;
                    break;
                default:
                    stateType = OrderStateType.None;
                    break;
            }
            return stateType;
        }

        private void UpdatePortfolioFromSubscribe(string message)
        {
            try
            {
                ResponseChannelPortfolio response = JsonConvert.DeserializeObject<ResponseChannelPortfolio>(message);

                List<ResponseChannelPortfolio.Data> item = response.data;

                if (item == null)
                {
                    return;
                }

                Portfolio portfolio = new Portfolio();
                portfolio.Number = "HTXFuturesPortfolio";
                portfolio.ValueBegin = 1;
                portfolio.ValueCurrent = 1;

                if (item.Count != 0)
                {
                    for (int i = 0; i < item.Count; i++)
                    {
                        PositionOnBoard pos = new PositionOnBoard();

                        pos.PortfolioName = "HTXFuturesPortfolio";
                        pos.SecurityNameCode = item[i].symbol;
                        pos.ValueBlocked = item[i].margin_frozen.ToDecimal();
                        pos.ValueCurrent = item[i].margin_balance.ToDecimal();

                        portfolio.SetNewPosition(pos);
                    }
                }

                PortfolioEvent?.Invoke(new List<Portfolio> { portfolio });
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.Message, LogMessageType.Error);
            }
        }

        private void UpdatePositionFromSubscribe(string message)
        {
            try
            {
                ResponseChannelUpdatePositions response = JsonConvert.DeserializeObject<ResponseChannelUpdatePositions>(message);

                List<ResponseChannelUpdatePositions.Data> item = response.data;

                if (item == null)
                {
                    return;
                }

                Portfolio portfolio = new Portfolio();
                portfolio.Number = "HTXFuturesPortfolio";
                portfolio.ValueBegin = 1;
                portfolio.ValueCurrent = 1;

                if (item.Count != 0)
                {
                    for (int i = 0; i < item.Count; i++)
                    {
                        PositionOnBoard pos = new PositionOnBoard();

                        pos.PortfolioName = "HTXFuturesPortfolio";
                        pos.SecurityNameCode = JoinSecurityName(item[i].symbol, item[i].contract_type);
                        pos.ValueBlocked = item[i].frozen.ToDecimal();
                        pos.ValueCurrent = item[i].volume.ToDecimal();

                        portfolio.SetNewPosition(pos);
                    }
                }

                PortfolioEvent?.Invoke(new List<Portfolio> { portfolio });
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.Message, LogMessageType.Error);
            }
        }

        public event Action<Order> MyOrderEvent;

        public event Action<MyTrade> MyTradeEvent;

        public event Action<MarketDepth> MarketDepthEvent;

        public event Action<Trade> NewTradesEvent;

        public event Action<OptionMarketDataForConnector> AdditionalMarketDataEvent { add { } remove { } }

        public event Action<Funding> FundingUpdateEvent { add { } remove { } }

        public event Action<SecurityVolumes> Volume24hUpdateEvent { add { } remove { } }

        #endregion

        #region 11 Trade

        private RateGate _rateGateSendOrder = new RateGate(1, TimeSpan.FromMilliseconds(200));

        private RateGate _rateGateCancelOrder = new RateGate(1, TimeSpan.FromMilliseconds(200));

        public void SendOrder(Order order)
        {
            _rateGateSendOrder.WaitToProceed();

            try
            {
                string contractData = order.SecurityNameCode.Split('_')[1];

                string contractType = "quarter";

                if (contractData == "CW")
                {
                    contractType = "this_week";
                }
                else if (contractData == "NW")
                {
                    contractType = "next_week";
                }

                Dictionary<string, string> jsonContent = new Dictionary<string, string>();

                jsonContent.Add("symbol", order.SecurityNameCode.Split('_')[0]);
                jsonContent.Add("contract_type", contractType);
                jsonContent.Add("client_order_id", order.NumberUser.ToString());
                jsonContent.Add("price", order.Price.ToString().Replace(",", "."));
                jsonContent.Add("volume", order.Volume.ToString().Replace(",", "."));
                jsonContent.Add("direction", order.Side == Side.Buy ? "buy" : "sell");

                if (order.PositionConditionType == OrderPositionConditionType.Close)
                {
                    jsonContent.Add("offset", "close");
                }
                else
                {
                    jsonContent.Add("offset", "open");
                }

                jsonContent.Add("lever_rate", "10");
                jsonContent.Add("order_price_type", "limit");
                jsonContent.Add("channel_code", "AAe2ccbd47");

                string jsonRequest = JsonConvert.SerializeObject(jsonContent);

                IRestResponse responseMessage = CreatePrivateQuery("/api/v1/contract_order", Method.POST, jsonRequest);

                if (responseMessage.StatusCode == HttpStatusCode.OK)
                {
                    PlaceOrderResponse orderResponse = JsonConvert.DeserializeObject<PlaceOrderResponse>(responseMessage.Content);

                    if (orderResponse.status == "ok")
                    {
                        //order.NumberMarket = orderResponse.data.order_id;
                        //order.State = OrderStateType.Pending;
                        //MyOrderEvent(order);
                    }
                    else
                    {
                        SendLogMessage($"Order Fail.  {responseMessage.StatusCode} || msg: {responseMessage.Content}", LogMessageType.Error);
                        CreateOrderFail(order);
                    }
                }
                else
                {
                    SendLogMessage("Order Fail. Status: " + responseMessage.StatusCode + "  " + order.SecurityNameCode + ", " + responseMessage.Content, LogMessageType.Error);
                    CreateOrderFail(order);
                }
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }
        }

        private void CreateOrderFail(Order order)
        {
            order.State = OrderStateType.Fail;

            MyOrderEvent?.Invoke(order);
        }

        public void ChangeOrderPrice(Order order, decimal newPrice)
        {
        }

        public bool CancelOrder(Order order)
        {
            _rateGateCancelOrder.WaitToProceed();

            if (order.State == OrderStateType.Cancel)
            {
                return true;
            }

            try
            {
                Dictionary<string, string> jsonContent = new Dictionary<string, string>();

                jsonContent.Add("order_id", order.NumberMarket);
                jsonContent.Add("symbol", order.SecurityNameCode.Split('_')[0]);

                string jsonRequest = JsonConvert.SerializeObject(jsonContent);

                IRestResponse responseMessage = CreatePrivateQuery("/api/v1/contract_cancel", Method.POST, jsonRequest);

                if (responseMessage.StatusCode == HttpStatusCode.OK)
                {
                    PlaceOrderResponse response = JsonConvert.DeserializeObject<PlaceOrderResponse>(responseMessage.Content);

                    if (response.status == "ok")
                    {
                        //order.State = OrderStateType.Cancel;
                        //MyOrderEvent(order);
                        return true;
                    }
                    else
                    {
                        OrderStateType state = GetOrderStatus(order);

                        if (state == OrderStateType.None)
                        {
                            SendLogMessage($"Cancel order failed: {responseMessage.StatusCode} || msg: {responseMessage.Content}", LogMessageType.Error);
                            return false;
                        }
                        else
                        {
                            return true;
                        }
                    }
                }
                else
                {
                    OrderStateType state = GetOrderStatus(order);

                    if (state == OrderStateType.None)
                    {
                        SendLogMessage("Cancel order failed. Status: " + responseMessage.StatusCode + "  " + order.SecurityNameCode + ", " + responseMessage.Content, LogMessageType.Error);
                        return false;
                    }
                    else
                    {
                        return true;
                    }
                }
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }
            return false;
        }

        public void CancelAllOrders()
        {
        }

        public void CancelAllOrdersToSecurity(Security security)
        {
        }

        public void GetAllActivOrders()
        {
            List<Order> orders = GetAllOpenOrders();

            for (int i = 0; orders != null && i < orders.Count; i++)
            {
                if (orders[i] == null)
                {
                    continue;
                }

                if (orders[i].State != OrderStateType.Active
                    && orders[i].State != OrderStateType.Partial
                    && orders[i].State != OrderStateType.Pending)
                {
                    continue;
                }

                orders[i].TimeCreate = orders[i].TimeCallBack;

                MyOrderEvent?.Invoke(orders[i]);
            }
        }

        private List<Order> GetAllOpenOrders()
        {
            List<Order> orders = new List<Order>();

            try
            {
                IRestResponse responseMessage = CreatePrivateQuery("/api/v1/contract_openorders", Method.POST);

                if (responseMessage.StatusCode == HttpStatusCode.OK)
                {
                    ResponseMessageAllOrders response = JsonConvert.DeserializeObject<ResponseMessageAllOrders>(responseMessage.Content);

                    List<ResponseMessageAllOrders.Orders> item = response.data.orders;

                    if (responseMessage.Content.Contains("error"))
                    {
                        SendLogMessage($"GetAllOrder. Http State Code: {responseMessage.Content}", LogMessageType.Error);
                    }
                    else
                    {
                        if (item != null && item.Count > 0)
                        {
                            for (int i = 0; i < item.Count; i++)
                            {
                                Order newOrder = new Order();

                                newOrder.TimeCallBack = TimeManager.GetDateTimeFromTimeStamp(long.Parse(item[i].update_time));
                                newOrder.TimeCreate = TimeManager.GetDateTimeFromTimeStamp(long.Parse(item[i].created_at));
                                newOrder.ServerType = ServerType.HTXFutures;
                                newOrder.SecurityNameCode = JoinSecurityName(item[i].symbol, item[i].contract_type);

                                try
                                {
                                    newOrder.NumberUser = Convert.ToInt32(item[i].client_order_id);
                                }
                                catch
                                {
                                    // ignore
                                }

                                newOrder.NumberMarket = item[i].order_id.ToString();
                                newOrder.Side = item[i].direction.Equals("buy") ? Side.Buy : Side.Sell;
                                newOrder.State = GetOrderState(item[i].status);
                                newOrder.Volume = item[i].volume.ToDecimal();
                                newOrder.Price = item[i].price.ToDecimal();
                                newOrder.PortfolioNumber = $"HTXFuturesPortfolio";
                                newOrder.PositionConditionType = item[i].offset == "open" ? OrderPositionConditionType.Open : OrderPositionConditionType.Close;

                                orders.Add(newOrder);
                            }
                        }
                    }
                }
                else
                {
                    SendLogMessage("Get all open orders request error " + responseMessage.StatusCode + "  " + responseMessage.Content, LogMessageType.Error);
                }

            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }
            return orders;
        }

        public OrderStateType GetOrderStatus(Order order)
        {
            Order orderFromExchange = GetOrderFromExchange(order.SecurityNameCode, order.NumberMarket);

            if (orderFromExchange == null)
            {
                return OrderStateType.None;
            }

            Order orderOnMarket = null;

            if (order.NumberUser != 0
                && orderFromExchange.NumberUser != 0
                && orderFromExchange.NumberUser == order.NumberUser)
            {
                orderOnMarket = orderFromExchange;
            }

            if (string.IsNullOrEmpty(order.NumberMarket) == false
                && order.NumberMarket == orderFromExchange.NumberMarket)
            {
                orderOnMarket = orderFromExchange;
            }

            if (orderOnMarket == null)
            {
                return OrderStateType.None;
            }

            if (orderOnMarket != null &&
                MyOrderEvent != null)
            {
                MyOrderEvent?.Invoke(orderOnMarket);
            }

            if (orderOnMarket.State == OrderStateType.Done
                || orderOnMarket.State == OrderStateType.Partial)
            {
                List<MyTrade> tradesBySecurity
                    = GetMyTradesBySecurity(order.SecurityNameCode, order.NumberMarket, order.TimeCreate);

                if (tradesBySecurity == null)
                {
                    return orderOnMarket.State;
                }

                List<MyTrade> tradesByMyOrder = new List<MyTrade>();

                for (int i = 0; i < tradesBySecurity.Count; i++)
                {
                    if (tradesBySecurity[i].NumberOrderParent == orderOnMarket.NumberMarket)
                    {
                        tradesByMyOrder.Add(tradesBySecurity[i]);
                    }
                }

                for (int i = 0; i < tradesByMyOrder.Count; i++)
                {
                    MyTradeEvent?.Invoke(tradesByMyOrder[i]);
                }
            }

            return orderOnMarket.State;
        }

        private Order GetOrderFromExchange(string securityNameCode, string numberMarket)
        {
            Order newOrder = new Order();

            if (string.IsNullOrEmpty(numberMarket))
            {
                return null;
            }

            try
            {
                Dictionary<string, string> jsonContent = new Dictionary<string, string>();

                jsonContent.Add("order_id", numberMarket);
                jsonContent.Add("symbol", securityNameCode.Split('_')[0]);

                string jsonRequest = JsonConvert.SerializeObject(jsonContent);

                IRestResponse responseMessage = CreatePrivateQuery("/api/v1/contract_order_info", Method.POST, jsonRequest);

                if (responseMessage.StatusCode == HttpStatusCode.OK)
                {
                    ResponseMessageGetOrder response = JsonConvert.DeserializeObject<ResponseMessageGetOrder>(responseMessage.Content);

                    List<ResponseMessageGetOrder.Data> item = response.data;

                    if (responseMessage.Content.Contains("error"))
                    {
                        SendLogMessage($"GetAllOrder. Http State Code: {responseMessage.Content}", LogMessageType.Error);
                    }
                    else
                    {
                        if (item != null && item.Count > 0)
                        {
                            newOrder.TimeCallBack = TimeManager.GetDateTimeFromTimeStamp(long.Parse(item[0].created_at));
                            newOrder.TimeCreate = TimeManager.GetDateTimeFromTimeStamp(long.Parse(item[0].created_at));
                            newOrder.ServerType = ServerType.HTXFutures;
                            newOrder.SecurityNameCode = JoinSecurityName(item[0].symbol, item[0].contract_type);

                            try
                            {
                                newOrder.NumberUser = Convert.ToInt32(item[0].client_order_id);
                            }
                            catch
                            {
                                // ignore
                            }

                            newOrder.NumberMarket = item[0].order_id.ToString();
                            newOrder.Side = item[0].direction.Equals("buy") ? Side.Buy : Side.Sell;
                            newOrder.State = GetOrderState(item[0].status);

                            if (newOrder.State == OrderStateType.Done)
                            {
                                newOrder.TimeDone = newOrder.TimeCreate;
                            }
                            else if (newOrder.State == OrderStateType.Done)
                            {
                                newOrder.TimeCancel = newOrder.TimeCreate;
                            }

                            newOrder.Volume = item[0].volume.ToDecimal();
                            newOrder.Price = item[0].price.ToDecimal();
                            newOrder.PortfolioNumber = $"HTXFuturesPortfolio";
                            newOrder.PositionConditionType = item[0].offset == "open" ? OrderPositionConditionType.Open : OrderPositionConditionType.Close;
                        }
                    }
                }
                else
                {
                    SendLogMessage("Get order from exchange request error " + responseMessage.StatusCode + "  " + responseMessage.Content, LogMessageType.Error);
                }
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }
            return newOrder;
        }

        private List<MyTrade> GetMyTradesBySecurity(string security, string orderId, DateTime createdOrderTime)
        {
            try
            {
                Dictionary<string, dynamic> jsonContent = new Dictionary<string, dynamic>();

                jsonContent.Add("symbol", security.Split('_')[0]);
                jsonContent.Add("order_id", Convert.ToInt64(orderId));
                jsonContent.Add("created_at", TimeManager.GetTimeStampMilliSecondsToDateTime(createdOrderTime));
                jsonContent.Add("order_type", 1);

                string jsonRequest = JsonConvert.SerializeObject(jsonContent);

                IRestResponse responseMessage = CreatePrivateQuery("/api/v1/contract_order_detail", Method.POST, jsonRequest);

                if (!responseMessage.Content.Contains("error"))
                {
                    ResponseMessageGetMyTradesBySecurity orderResponse = JsonConvert.DeserializeObject<ResponseMessageGetMyTradesBySecurity>(responseMessage.Content);

                    List<MyTrade> osEngineOrders = new List<MyTrade>();

                    if (orderResponse.data.trades != null && orderResponse.data.trades.Count > 0)
                    {
                        for (int i = 0; i < orderResponse.data.trades.Count; i++)
                        {
                            MyTrade newTrade = new MyTrade();
                            newTrade.SecurityNameCode = orderResponse.data.symbol;
                            newTrade.NumberTrade = orderResponse.data.trades[i].id;
                            newTrade.NumberOrderParent = orderResponse.data.order_id;
                            newTrade.Volume = orderResponse.data.trades[i].trade_volume.ToDecimal();
                            newTrade.Price = orderResponse.data.trades[i].trade_price.ToDecimal();
                            newTrade.Time = TimeManager.GetDateTimeFromTimeStamp(Convert.ToInt64(orderResponse.data.trades[i].created_at));

                            if (orderResponse.data.direction == "buy")
                            {
                                newTrade.Side = Side.Buy;
                            }
                            else
                            {
                                newTrade.Side = Side.Sell;
                            }
                            osEngineOrders.Add(newTrade);
                        }
                    }
                    return osEngineOrders;
                }
                else if (responseMessage.StatusCode == HttpStatusCode.NotFound)
                {
                    return null;
                }
                else
                {
                    SendLogMessage("Get all orders request error. ", LogMessageType.Error);

                    if (responseMessage.Content != null)
                    {
                        SendLogMessage("Fail reasons: "
                      + responseMessage.Content, LogMessageType.Error);
                    }
                }
            }
            catch (Exception exception)
            {
                SendLogMessage("Get all orders request error." + exception.ToString(), LogMessageType.Error);
            }
            return null;
        }

        public List<Order> GetActiveOrders(int startIndex, int count)
        {
            return null;
        }

        public List<Order> GetHistoricalOrders(int startIndex, int count)
        {
            return null;
        }

        #endregion

        #region 12 Queries

        private IRestResponse CreatePrivateQuery(string path, Method method, string body = null)
        {
            string strDateTime = DateTime.UtcNow.ToString("s");

            Dictionary<string, string> parameters = new Dictionary<string, string>
            {
                { "AccessKeyId", Uri.EscapeDataString(_accessKey) },
                { "SignatureMethod", Uri.EscapeDataString("HmacSHA256") },
                { "SignatureVersion", Uri.EscapeDataString("2") },
                { "Timestamp", Uri.EscapeDataString(strDateTime) }
            };

            StringBuilder sb = new StringBuilder();

            foreach (var kvp in parameters)
            {
                sb.Append('&').Append(kvp.Key).Append('=').Append(kvp.Value);
            }

            string param = sb.ToString().Substring(1);

            string stringToSign = $"{method.ToString().ToUpper()}\n{_baseUrl}\n{path}\n{param}";

            string signature = GenerateSignature(stringToSign);

            string url = $"https://{_baseUrl}{path}?{param}&Signature={Uri.EscapeDataString(signature)}";


            RestClient client = new RestClient(url);

            if (_myProxy != null)
            {
                client.Proxy = _myProxy;
            }

            RestRequest request = new RestRequest(method);
            request.AddParameter("application/json", body, ParameterType.RequestBody);

            IRestResponse response = client.Execute(request);

            // bug-0749: RestSharp не бросает сетевые/TLS-ошибки, они в ответе; без этой ветки отказ молча проглатывается
            if (response.ResponseStatus != ResponseStatus.Completed || response.ErrorException != null)
            {
                SendLogMessage("CreatePrivateQuery error. Url: " + "https://" + _baseUrl + path + ". ResponseStatus: "
                    + response.ResponseStatus + ". StatusCode: " + response.StatusCode + ". Error: "
                    + (response.ErrorException != null ? response.ErrorException.ToString() : response.ErrorMessage),
                    LogMessageType.Error);
            }

            return response;
        }

        public string BuildSign()
        {
            string strDateTime = DateTime.UtcNow.ToString("s");

            Dictionary<string, string> parameters = new Dictionary<string, string>
            {
                { "AccessKeyId", Uri.EscapeDataString(_accessKey) },
                { "SignatureMethod", Uri.EscapeDataString("HmacSHA256") },
                { "SignatureVersion", Uri.EscapeDataString("2") },
                { "Timestamp", Uri.EscapeDataString(strDateTime) }
            };

            StringBuilder sb = new StringBuilder();

            foreach (var kvp in parameters)
            {
                sb.Append('&').Append(kvp.Key).Append('=').Append(kvp.Value);
            }

            string param = sb.ToString().Substring(1);

            string stringToSign = $"GET\n{_baseUrl}\n{_webSocketPathPrivate}\n{param}";

            string signature = GenerateSignature(stringToSign);

            WebSocketAuthenticationRequestFutures auth = new WebSocketAuthenticationRequestFutures();
            auth.AccessKeyId = _accessKey;
            auth.Signature = signature;
            auth.Timestamp = strDateTime;

            return JsonConvert.SerializeObject(auth);
        }

        private string GenerateSignature(string input)
        {
            if (string.IsNullOrEmpty(input))
            {
                return string.Empty;
            }

            byte[] inputBuffer = Encoding.UTF8.GetBytes(input);
            byte[] keyBuffer = Encoding.UTF8.GetBytes(_secretKey);
            byte[] hashedBuffer = new HMACSHA256(keyBuffer).ComputeHash(inputBuffer);

            return Convert.ToBase64String(hashedBuffer);
        }

        public static string Decompress(byte[] input)
        {
            using (GZipStream stream = new GZipStream(new System.IO.MemoryStream(input), CompressionMode.Decompress))
            {
                const int size = 4096;
                byte[] buffer = new byte[size];

                using (System.IO.MemoryStream memory = new System.IO.MemoryStream())
                {
                    int count = 0;
                    do
                    {
                        count = stream.Read(buffer, 0, size);
                        if (count > 0)
                        {
                            memory.Write(buffer, 0, count);
                        }
                    } while (count > 0);

                    return Encoding.UTF8.GetString(memory.ToArray());
                }
            }
        }

        public void SetLeverage(Security security, decimal leverage) { }

        #endregion

        #region 13 Log

        private void SendLogMessage(string message, LogMessageType messageType)
        {
            Action<string, LogMessageType> handler = LogMessageEvent;
            if (handler == null)
            {
                return;
            }

            try
            {
                handler(message, messageType);
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage(BuildLogParkLine(message, messageType, error), LogMessageType.Error);
            }
        }

        private const string LogParkConnectorName = "HTXFutures";

        private static string BuildLogParkLine(string message, LogMessageType type, Exception error)
        {
            string line = "[LogPark] " + LogParkConnectorName + " | " + type + " | " + message + " | subscriber failure: " + error;
            return line.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ');
        }

        public event Action<string, LogMessageType> LogMessageEvent;

        #endregion
    }
}
