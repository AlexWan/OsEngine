/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using Newtonsoft.Json;
using OsEngine.Entity;
using OsEngine.Language;
using OsEngine.Logging;
using OsEngine.Market.Servers.Entity;
using RestSharp;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Threading;
using System.Security.Cryptography;
using OsEngine.Market.Servers.BingX.BingXFutures.Entity;
using System.Globalization;
using OsEngine.Entity.WebSocketOsEngine;



namespace OsEngine.Market.Servers.BingX.BingXFutures
{
    public class BingXServerFutures : AServer
    {
        public BingXServerFutures(int uniqueNumber)
        {
            ServerNum = uniqueNumber;
            BingXServerFuturesRealization realization = new BingXServerFuturesRealization();
            ServerRealization = realization;

            CreateParameterString(OsLocalization.Market.ServerParamPublicKey, "");
            CreateParameterPassword(OsLocalization.Market.ServerParameterSecretKey, "");
            CreateParameterBoolean("HedgeMode", true);
            ServerParameters[2].ValueChange += BingXServerFutures_ValueChange;
            CreateParameterBoolean("Extended Data", false);

            ServerParameters[0].Comment = OsLocalization.Market.Label246;
            ServerParameters[1].Comment = OsLocalization.Market.Label247;
            ServerParameters[2].Comment = OsLocalization.Market.Label250;
            ServerParameters[3].Comment = OsLocalization.Market.Label270;
        }

        private void BingXServerFutures_ValueChange()
        {
            ((BingXServerFuturesRealization)ServerRealization).HedgeMode = ((ServerParameterBool)ServerParameters[2]).Value;
        }
    }

    public class BingXServerFuturesRealization : IServerRealization
    {
        #region 1 Constructor, Status, Connection

        public BingXServerFuturesRealization()
        {
            ServerStatus = ServerConnectStatus.Disconnect;

            Thread keepalive = new Thread(RequestListenKey);
            keepalive.CurrentCulture = new CultureInfo("ru-RU");
            keepalive.IsBackground = true;
            keepalive.Start();

            Thread messageReaderPrivate = new Thread(MessageReaderPrivate);
            messageReaderPrivate.IsBackground = true;
            messageReaderPrivate.Name = "MessageReaderPrivateBingXFutures";
            messageReaderPrivate.Start();

            Thread messageReaderPublic = new Thread(MessageReaderPublic);
            messageReaderPublic.IsBackground = true;
            messageReaderPublic.Name = "MessageReaderBingXFutures";
            messageReaderPublic.Start();

            Thread threadGetPortfolios = new Thread(ThreadGetPortfolios);
            threadGetPortfolios.IsBackground = true;
            threadGetPortfolios.Name = "ThreadBingXFuturesPortfolios";
            threadGetPortfolios.Start();

            Thread threadExtendedData = new Thread(ThreadExtendedData);
            threadExtendedData.IsBackground = true;
            threadExtendedData.Name = "ThreadBigXFuturesExtendedData";
            threadExtendedData.Start();
        }

        public DateTime ServerTime { get; set; }

        private WebProxy _myProxy;

        public void Connect(WebProxy proxy = null)
        {
            _myProxy = proxy;
            _publicKey = ((ServerParameterString)ServerParameters[0]).Value;
            _secretKey = ((ServerParameterPassword)ServerParameters[1]).Value;
            HedgeMode = ((ServerParameterBool)ServerParameters[2]).Value;

            if (string.IsNullOrEmpty(_publicKey) ||
            string.IsNullOrEmpty(_secretKey))
            {
                SendLogMessage("Can`t run BingX Futures connector. No keys", LogMessageType.Error);
                return;
            }

            try
            {
                RestRequest requestRest = new RestRequest("/openApi/swap/v2/server/time", Method.GET);
                RestClient client = new RestClient(_baseUrl);

                if (_myProxy != null)
                {
                    client.Proxy = _myProxy;
                }

                if (((ServerParameterBool)ServerParameters[3]).Value == true)
                {
                    _extendedMarketData = true;
                }
                else
                {
                    _extendedMarketData = false;
                }

                IRestResponse responseMessage = client.Execute(requestRest);

                // bug-0749: RestSharp не бросает сетевые/TLS-ошибки, они в ответе; без этой ветки отказ молча проглатывается
                if (responseMessage.ResponseStatus != ResponseStatus.Completed || responseMessage.ErrorException != null)
                {
                    SendLogMessage("Connect error. Url: " + requestRest.Resource + ". ResponseStatus: "
                        + responseMessage.ResponseStatus + ". StatusCode: " + responseMessage.StatusCode + ". Error: "
                        + (responseMessage.ErrorException != null ? responseMessage.ErrorException.ToString() : responseMessage.ErrorMessage),
                        LogMessageType.Error);
                }

                if (responseMessage.StatusCode != HttpStatusCode.OK)
                {
                    SendLogMessage($"The server is not available. No internet", LogMessageType.Error);
                    ServerStatus = ServerConnectStatus.Disconnect;
                    DisconnectEvent?.Invoke();
                }
                else
                {
                    try
                    {
                        CreatePrivateWebSocketConnect();
                        CheckSocketsActivate();
                        //SetPositionMode();
                    }
                    catch (Exception exception)
                    {
                        SendLogMessage(exception.ToString(), LogMessageType.Error);
                        SendLogMessage("The connection cannot be opened. BingXFutures. Error Request", LogMessageType.Error);
                        ServerStatus = ServerConnectStatus.Disconnect;
                        DisconnectEvent?.Invoke();
                    }
                }
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
                SendLogMessage("The connection cannot be opened. BingXFutures. Error Request", LogMessageType.Error);
            }
        }

        public void Dispose()
        {
            try
            {
                UnsubscribeFromAllWebSockets();
                _subscribedSecutiries.Clear();
                DeleteWebSocketConnection();
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }

            FIFOListWebSocketPublicMessage = new ConcurrentQueue<string>();
            FIFOListWebSocketPrivateMessage = new ConcurrentQueue<string>();

            Disconnect();
        }

        public void Disconnect()
        {

            if (ServerStatus != ServerConnectStatus.Disconnect)
            {
                ServerStatus = ServerConnectStatus.Disconnect;
                DisconnectEvent?.Invoke();
            }
        }

        private RateGate _positionModeRateGate = new RateGate(1, TimeSpan.FromMilliseconds(510)); // individual IP speed limit is 2 requests per 1 second 

        private void SetPositionMode()
        {
            _generalRateGate2.WaitToProceed();
            _positionModeRateGate.WaitToProceed();

            try
            {
                RestClient client = new RestClient(_baseUrl);

                if (_myProxy != null)
                {
                    client.Proxy = _myProxy;
                }

                RestRequest request = new RestRequest("/openApi/swap/v1/positionSide/dual", Method.POST);

                string timeStamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
                string parameters = $"dualSidePosition={HedgeMode}&timestamp={timeStamp}";
                string sign = CalculateHmacSha256(parameters);

                request.AddParameter("dualSidePosition", HedgeMode);
                request.AddParameter("timestamp", timeStamp);
                request.AddParameter("signature", sign);
                request.AddHeader("X-BX-APIKEY", _publicKey);

                IRestResponse json = client.Execute(request);

                // bug-0749: RestSharp не бросает сетевые/TLS-ошибки, они в ответе; без этой ветки отказ молча проглатывается
                if (json.ResponseStatus != ResponseStatus.Completed || json.ErrorException != null)
                {
                    SendLogMessage("SetPositionMode error. Url: " + request.Resource + ". ResponseStatus: "
                        + json.ResponseStatus + ". StatusCode: " + json.StatusCode + ". Error: "
                        + (json.ErrorException != null ? json.ErrorException.ToString() : json.ErrorMessage),
                        LogMessageType.Error);
                }

                if (json.StatusCode == HttpStatusCode.OK)
                {
                    ResponseFuturesBingXMessage<PositionMode> response = JsonConvert.DeserializeObject<ResponseFuturesBingXMessage<PositionMode>>(json.Content);

                    if (response.code == "0")
                    {
                        // ignore
                    }
                    else
                    {
                        SendLogMessage($"SetPositionMode> Http State Code: {response.code} - message: {response.msg}", LogMessageType.Error);
                    }
                }
                else
                {
                    SendLogMessage($"SetPositionMode> Http State Code: {json.StatusCode} | msg: {json.Content}", LogMessageType.Error);
                }
            }
            catch (Exception ex)
            {
                SendLogMessage($"SetPositionMode: {ex.Message} {ex.StackTrace}", LogMessageType.Error);
            }
        }

        public ServerType ServerType
        {
            get { return ServerType.BingXFutures; }
        }

        public ServerConnectStatus ServerStatus { get; set; }

        public event Action ConnectEvent;

        public event Action DisconnectEvent;

        public event Action ForceCheckOrdersAfterReconnectEvent { add { } remove { } }

        public bool IsCompletelyDeleted { get; set; }

        #endregion

        #region 2 Properties

        public List<IServerParameter> ServerParameters { get; set; }

        //private RateGate _generalRateGate1 = new RateGate(1, TimeSpan.FromMilliseconds(110));

        //private RateGate _generalRateGate2 = new RateGate(1, TimeSpan.FromMilliseconds(110));

        //private RateGate _generalRateGate3 = new RateGate(2, TimeSpan.FromMilliseconds(110));

        // Candle HTTP and retry-delay seams for unit tests; null keeps the production path.
        private Func<string, string, string, IRestResponse> _candleHttpGetOverride;

        private Action<int> _candleRetryDelayOverride;

        private RateGate _generalRateGate1 = new RateGate(10, TimeSpan.FromSeconds(1));

        private RateGate _generalRateGate2 = new RateGate(100, TimeSpan.FromSeconds(1));

        private RateGate _generalRateGate3 = new RateGate(100, TimeSpan.FromSeconds(1));

        private string _publicKey;

        private string _secretKey;

        public bool HedgeMode
        {
            get { return _hedgeMode; }
            set
            {
                if (value == _hedgeMode)
                {
                    return;
                }
                _hedgeMode = value;

                SetPositionMode();
            }
        }

        private bool _hedgeMode;

        private bool _extendedMarketData;

        #endregion

        #region 3 Securities

        public void GetSecurities()
        {
            _generalRateGate1.WaitToProceed();

            try
            {
                RestClient client = new RestClient(_baseUrl);

                if (_myProxy != null)
                {
                    client.Proxy = _myProxy;
                }

                RestRequest request = new RestRequest("/openApi/swap/v2/quote/contracts", Method.GET);

                string timeStamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
                string parameters = $"timestamp={timeStamp}";
                string sign = CalculateHmacSha256(parameters);

                request.AddParameter("timestamp", timeStamp);
                request.AddParameter("signature", sign);
                request.AddHeader("X-BX-APIKEY", _publicKey);

                IRestResponse json = client.Execute(request);

                // bug-0749: RestSharp не бросает сетевые/TLS-ошибки, они в ответе; без этой ветки отказ молча проглатывается
                if (json.ResponseStatus != ResponseStatus.Completed || json.ErrorException != null)
                {
                    SendLogMessage("GetSecurities error. Url: " + request.Resource + ". ResponseStatus: "
                        + json.ResponseStatus + ". StatusCode: " + json.StatusCode + ". Error: "
                        + (json.ErrorException != null ? json.ErrorException.ToString() : json.ErrorMessage),
                        LogMessageType.Error);
                }

                if (json.StatusCode == HttpStatusCode.OK)
                {
                    ResponseFuturesBingX<BingXFuturesSymbols> response = JsonConvert.DeserializeAnonymousType(json.Content, new ResponseFuturesBingX<BingXFuturesSymbols>());
                    List<BingXFuturesSymbols> currencyPairs = new List<BingXFuturesSymbols>();

                    if (response.code == "0")
                    {
                        for (int i = 0; i < response.data.Count; i++)
                        {
                            currencyPairs.Add(response.data[i]);
                        }
                        UpdateSecurity(currencyPairs);
                    }
                    else
                    {
                        SendLogMessage($"GetSecurities> Error Code: {response.code} | msg: {response.msg}", LogMessageType.Error);
                    }
                }
                else
                {
                    SendLogMessage($"GetSecurities> Http State Code: {json.StatusCode} | msg: {json.Content}", LogMessageType.Error);
                }
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }
        }

        private void UpdateSecurity(List<BingXFuturesSymbols> currencyPairs)
        {
            List<Security> securities = new List<Security>();

            for (int i = 0; i < currencyPairs.Count; i++)
            {
                BingXFuturesSymbols current = currencyPairs[i];

                if (current.status == "1")
                {
                    Security security = new Security();

                    if (current.symbol.EndsWith("USDC"))
                    {
                        continue;
                    }

                    security.Lot = 1;
                    security.MinTradeAmount = current.size.ToDecimal();
                    security.Name = current.symbol;
                    security.NameFull = current.symbol;
                    security.NameClass = current.currency;
                    security.NameId = current.contractId;
                    security.Exchange = nameof(ServerType.BingXFutures);
                    security.State = SecurityStateType.Activ;
                    security.Decimals = Convert.ToInt32(current.pricePrecision);
                    security.PriceStep = security.Decimals.GetValueByDecimals();
                    security.PriceStepCost = security.PriceStep;
                    security.SecurityType = SecurityType.CurrencyPair;
                    security.DecimalsVolume = Convert.ToInt32(current.quantityPrecision);
                    security.MinTradeAmount = current.tradeMinUSDT.ToDecimal();
                    security.MinTradeAmountType = MinTradeAmountType.C_Currency;
                    security.VolumeStep = current.size.ToDecimal();

                    securities.Add(security);
                }
            }

            SecurityEvent?.Invoke(securities);
        }

        public event Action<List<Security>> SecurityEvent;

        #endregion

        #region 4 Portfolios

        public List<Portfolio> Portfolios;

        public void GetPortfolios()
        {
            if (Portfolios == null)
            {
                GetNewPortfolio();
            }

            CreateQueryPortfolio(true);
            CreateQueryPositions();
        }

        private void ThreadGetPortfolios()
        {
            while (true)
            {
                if (ServerStatus != ServerConnectStatus.Connect)
                {
                    Thread.Sleep(3000);
                    continue;
                }

                try
                {
                    Thread.Sleep(20000);

                    if (Portfolios == null)
                    {
                        GetNewPortfolio();
                    }

                    CreateQueryPortfolio(false);
                    CreateQueryPositions();
                }
                catch (Exception ex)
                {
                    SendLogMessage($"{ex.Message} {ex.StackTrace}", LogMessageType.Error);
                }
            }
        }

        private void GetNewPortfolio()
        {
            Portfolios = new List<Portfolio>();

            Portfolio portfolioInitial = new Portfolio();
            portfolioInitial.Number = "BingXFutures";
            portfolioInitial.ValueBegin = 1;
            portfolioInitial.ValueCurrent = 1;
            portfolioInitial.ValueBlocked = 0;

            Portfolios.Add(portfolioInitial);

            PortfolioEvent?.Invoke(Portfolios);
        }

        private RateGate _positionsRateGate = new RateGate(1, TimeSpan.FromMilliseconds(250));

        private void CreateQueryPositions()
        {
            _positionsRateGate.WaitToProceed();

            try
            {
                RestClient client = new RestClient(_baseUrl);

                if (_myProxy != null)
                {
                    client.Proxy = _myProxy;
                }

                RestRequest request = new RestRequest("/openApi/swap/v2/user/positions", Method.GET);

                string timeStamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
                string parameters = $"timestamp={timeStamp}";
                string sign = CalculateHmacSha256(parameters);

                request.AddParameter("timestamp", timeStamp);
                request.AddParameter("signature", sign);
                request.AddHeader("X-BX-APIKEY", _publicKey);

                IRestResponse json = client.Execute(request);

                // bug-0749: RestSharp не бросает сетевые/TLS-ошибки, они в ответе; без этой ветки отказ молча проглатывается
                if (json.ResponseStatus != ResponseStatus.Completed || json.ErrorException != null)
                {
                    SendLogMessage("CreateQueryPositions error. Url: " + request.Resource + ". ResponseStatus: "
                        + json.ResponseStatus + ". StatusCode: " + json.StatusCode + ". Error: "
                        + (json.ErrorException != null ? json.ErrorException.ToString() : json.ErrorMessage),
                        LogMessageType.Error);
                }

                if (json.StatusCode == HttpStatusCode.OK)
                {
                    ResponseFuturesBingX<PositionData> response = JsonConvert.DeserializeObject<ResponseFuturesBingX<PositionData>>(json.Content);

                    if (response.code == "0")
                    {
                        Portfolio portfolio = Portfolios[0];

                        List<PositionData> positionData = response.data;

                        for (int i = 0; i < positionData.Count; i++)
                        {
                            PositionOnBoard position = new PositionOnBoard();

                            position.PortfolioName = "BingXFutures";

                            if (positionData[i].onlyOnePosition == "true")
                            {
                                position.SecurityNameCode = positionData[i].symbol + "_BOTH";

                                if (positionData[i].positionSide == "LONG")
                                {
                                    position.ValueCurrent = positionData[i].positionAmt.ToDecimal();
                                    position.ValueBegin = positionData[i].positionAmt.ToDecimal();
                                }
                                else if (positionData[i].positionSide == "SHORT")
                                {
                                    position.ValueCurrent = -(positionData[i].positionAmt.ToDecimal());
                                    position.ValueBegin = -(positionData[i].positionAmt.ToDecimal());
                                }

                                position.UnrealizedPnl = positionData[i].unrealizedProfit.ToDecimal();
                                portfolio.SetNewPosition(position);
                                continue;
                            }
                            else
                            {
                                if (positionData[i].positionSide == "LONG")
                                {
                                    position.SecurityNameCode = positionData[i].symbol + "_LONG";
                                    position.ValueCurrent = positionData[i].positionAmt.ToDecimal();
                                    position.ValueBegin = positionData[i].positionAmt.ToDecimal();
                                    position.UnrealizedPnl = positionData[i].unrealizedProfit.ToDecimal();
                                    portfolio.SetNewPosition(position);
                                    continue;
                                }
                                else if (positionData[i].positionSide == "SHORT")
                                {
                                    position.SecurityNameCode = positionData[i].symbol + "_SHORT";
                                    position.ValueCurrent = -(positionData[i].positionAmt.ToDecimal());
                                    position.ValueBegin = -(positionData[i].positionAmt.ToDecimal());
                                    position.UnrealizedPnl = positionData[i].unrealizedProfit.ToDecimal();
                                    portfolio.SetNewPosition(position);
                                    continue;
                                }
                            }
                        }

                        PortfolioEvent?.Invoke(Portfolios);
                    }
                    else
                    {
                        SendLogMessage($"CreateQueryPositions> Http State Code: {response.code} - message: {response.msg}", LogMessageType.Error);
                    }
                }
                else
                {
                    if (json.Content.StartsWith("<!DOCTYPE"))
                    {
                        // ignore
                    }
                    else
                    {
                        SendLogMessage($"CreateQueryPositions> Http State Code: {json.StatusCode} | msg: {json.Content}", LogMessageType.Error);
                    }
                }
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }
        }

        private RateGate _portfolioRateGate = new RateGate(1, TimeSpan.FromMilliseconds(250));

        private void CreateQueryPortfolio(bool IsUpdateValueBegin)
        {
            _portfolioRateGate.WaitToProceed();

            try
            {
                RestClient client = new RestClient(_baseUrl);

                if (_myProxy != null)
                {
                    client.Proxy = _myProxy;
                }

                RestRequest request = new RestRequest("/openApi/swap/v2/user/balance", Method.GET);

                string timeStamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
                string parameters = $"timestamp={timeStamp}&recvWindow=20000";
                string sign = CalculateHmacSha256(parameters);

                request.AddParameter("timestamp", timeStamp);
                request.AddParameter("recvWindow", 20000);
                request.AddParameter("signature", sign);
                request.AddHeader("X-BX-APIKEY", _publicKey);

                IRestResponse json = client.Execute(request);

                // bug-0749: RestSharp не бросает сетевые/TLS-ошибки, они в ответе; без этой ветки отказ молча проглатывается
                if (json.ResponseStatus != ResponseStatus.Completed || json.ErrorException != null)
                {
                    SendLogMessage("CreateQueryPortfolio error. Url: " + request.Resource + ". ResponseStatus: "
                        + json.ResponseStatus + ". StatusCode: " + json.StatusCode + ". Error: "
                        + (json.ErrorException != null ? json.ErrorException.ToString() : json.ErrorMessage),
                        LogMessageType.Error);
                }

                if (json.StatusCode == HttpStatusCode.OK)
                {
                    ResponseFuturesBingXMessage<Balance> response = JsonConvert.DeserializeObject<ResponseFuturesBingXMessage<Balance>>(json.Content);

                    if (response.code == "0")
                    {
                        Portfolio portfolio = Portfolios[0];

                        BalanceInfoBingXFutures asset = response.data.balance;

                        PositionOnBoard newPortf = new PositionOnBoard();
                        newPortf.SecurityNameCode = asset.asset;

                        if (IsUpdateValueBegin)
                        {
                            newPortf.ValueBegin = asset.balance.ToDecimal();
                        }

                        newPortf.ValueCurrent = asset.equity.ToDecimal();
                        newPortf.ValueBlocked = asset.freezedMargin.ToDecimal() + asset.usedMargin.ToDecimal();
                        newPortf.UnrealizedPnl = asset.unrealizedProfit.ToDecimal();
                        newPortf.PortfolioName = "BingXFutures";
                        portfolio.SetNewPosition(newPortf);


                        if (IsUpdateValueBegin)
                        {
                            portfolio.ValueBegin = newPortf.ValueBegin;
                        }

                        portfolio.ValueCurrent = newPortf.ValueCurrent;
                        portfolio.ValueBlocked = newPortf.ValueBlocked;
                        portfolio.UnrealizedPnl = newPortf.UnrealizedPnl;

                        if (newPortf.ValueCurrent == 0)
                        {
                            portfolio.ValueBegin = 1;
                            portfolio.ValueCurrent = 1;
                        }

                        PortfolioEvent?.Invoke(Portfolios);
                    }
                    else
                    {
                        SendLogMessage($"CreateQueryPortfolio> Http State Code: {response.code} - message: {response.msg}", LogMessageType.Error);
                    }
                }
                else
                {
                    if (json.Content.StartsWith("<!DOCTYPE"))
                    {
                        // ignore
                    }
                    else
                    {
                        SendLogMessage($"CreateQueryPortfolio> Http State Code: {json.StatusCode} | msg: {json.Content}", LogMessageType.Error);
                    }
                }
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }
        }

        public event Action<List<Portfolio>> PortfolioEvent;

        #endregion

        #region 5 Data

        public List<Candle> GetLastCandleHistory(Security security, TimeFrameBuilder timeFrameBuilder, int candleCount)
        {
            int tfTotalMinutes = (int)timeFrameBuilder.TimeFrameTimeSpan.TotalMinutes;
            DateTime endTime = DateTime.UtcNow;
            DateTime startTime = endTime.AddMinutes(-tfTotalMinutes * candleCount);

            return GetCandleDataToSecurity(security, timeFrameBuilder, startTime, endTime, endTime);
        }

        private List<Candle> RequestCandleHistory(string nameSec, string tameFrame, long limit = 500, long fromTimeStamp = 0, long toTimeStamp = 0)
        {
            _generalRateGate2.WaitToProceed();

            try
            {
                string endPoint = "/openApi/swap/v3/quote/klines";

                // BingX returns body code 100410 sporadically, not as a deterministic rate verdict.
                int[] retryDelaysMs = new int[] { 15000, 45000 };
                Random jitter = new Random();

                for (int attempt = 0; ; attempt++)
                {
                    string timeStamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();

                    string parameters = "";
                    if (fromTimeStamp != 0 && toTimeStamp != 0)
                    {
                        parameters = $"symbol={nameSec}&interval={tameFrame}&startTime={fromTimeStamp}&endTime={toTimeStamp}&limit={limit}&timestamp={timeStamp}";
                    }
                    else
                    {
                        parameters = $"symbol={nameSec}&interval={tameFrame}&limit={limit}&timestamp={timeStamp}";
                    }

                    string sign = CalculateHmacSha256(parameters);
                    string requestUri = $"{endPoint}?{parameters}"; // &signature={sign}

                    IRestResponse responseMessage;
                    if (_candleHttpGetOverride != null)
                    {
                        responseMessage = _candleHttpGetOverride(requestUri, timeStamp, sign);
                    }
                    else
                    {
                        RestClient client = new RestClient(_baseUrl);

                        if (_myProxy != null)
                        {
                            client.Proxy = _myProxy;
                        }

                        RestRequest request = new RestRequest(requestUri, Method.GET);

                        request.AddParameter("timestamp", timeStamp);
                        request.AddParameter("signature", sign);
                        request.AddHeader("X-BX-APIKEY", _publicKey);

                        responseMessage = client.Execute(request);
                    }

                    // bug-0749: RestSharp не бросает сетевые/TLS-ошибки, они в ответе; без этой ветки отказ молча проглатывается
                    if (responseMessage.ResponseStatus != ResponseStatus.Completed || responseMessage.ErrorException != null)
                    {
                        SendLogMessage("RequestCandleHistory error. Url: " + requestUri + ". ResponseStatus: "
                            + responseMessage.ResponseStatus + ". StatusCode: " + responseMessage.StatusCode + ". Error: "
                            + (responseMessage.ErrorException != null ? responseMessage.ErrorException.ToString() : responseMessage.ErrorMessage),
                            LogMessageType.Error);
                        return null;
                    }

                    // A 100410 body can arrive without data, so the code check runs before any parsing.
                    // BingX sends the code unquoted on quote/klines and quoted elsewhere: accept both forms.
                    if (responseMessage.StatusCode == HttpStatusCode.OK && responseMessage.Content != null
                        && (responseMessage.Content.Contains("\"code\":100410,") || responseMessage.Content.Contains("\"code\":100410}")
                            || responseMessage.Content.Contains("\"code\":\"100410\"")))
                    {
                        if (attempt < retryDelaysMs.Length)
                        {
                            int delayMs = retryDelaysMs[attempt] + jitter.Next(-5000, 5001);
                            SendLogMessage($"Eng:RequestCandleHistory FREQUENCY_LIMIT, retry {attempt + 1} after {delayMs / 1000}s" +
                                $"_Ru:RequestCandleHistory FREQUENCY_LIMIT 100410, повтор {attempt + 1} через {delayMs / 1000} сек_", LogMessageType.System);
                            if (_candleRetryDelayOverride != null)
                            {
                                _candleRetryDelayOverride(delayMs);
                            }
                            else
                            {
                                Thread.Sleep(delayMs);
                            }
                            continue;
                        }
                    }

                    if (responseMessage.StatusCode == HttpStatusCode.OK)
                    {
                        try
                        {
                            ResponseFuturesBingX<CandlestickChartDataFutures> response =
                                JsonConvert.DeserializeAnonymousType(responseMessage.Content, new ResponseFuturesBingX<CandlestickChartDataFutures>());

                            // Code "0" is data at any count: a narrow window legitimately holds one candle
                            if (response.code == "0")
                            {
                                return ConvertCandles(response.data);
                            }
                            else
                            {
                                SendLogMessage($"RequestCandleHistory> Error: code {response.code}", LogMessageType.Error);
                            }
                        }
                        catch
                        {
                            JsonErrorResponse responseError = JsonConvert.DeserializeAnonymousType(responseMessage.Content, new JsonErrorResponse());
                            SendLogMessage($"RequestCandleHistory> Http State Code: {responseError.code} - message: {responseError.msg}", LogMessageType.Error);
                        }
                    }
                    else
                    {
                        // Numeric status is logged because enum names hide 429 and 418 from the measurement.
                        SendLogMessage($"RequestCandleHistory> Http State Code: {responseMessage.StatusCode} ({(int)responseMessage.StatusCode}) - {responseMessage.Content}", LogMessageType.Error);
                    }

                    break;
                }
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }

            return null;
        }

        private List<Candle> ConvertCandles(List<CandlestickChartDataFutures> rawList)
        {
            try
            {
                List<Candle> candles = new List<Candle>();

                for (int i = 0; i < rawList.Count; i++)
                {
                    CandlestickChartDataFutures current = rawList[i];

                    Candle candle = new Candle();

                    candle.State = CandleState.Finished;
                    candle.TimeStart = TimeManager.GetDateTimeFromTimeStamp(Convert.ToInt64(current.time));
                    candle.Volume = current.volume.ToDecimal();
                    candle.Close = current.close.ToDecimal();
                    candle.High = current.high.ToDecimal();
                    candle.Low = current.low.ToDecimal();
                    candle.Open = current.open.ToDecimal();

                    // We check that the list is not empty and the current candle does not duplicate the last one
                    if (candles.Count > 0 && candle.TimeStart == candles[candles.Count - 1].TimeStart)
                    {
                        continue;
                    }

                    candles.Add(candle);
                }

                candles.Reverse();
                return candles;
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
                return null;
            }
        }

        private string GetInterval(TimeSpan timeFrame)
        {
            if (timeFrame.Minutes != 0)
            {
                return $"{timeFrame.Minutes}m";
            }
            else if (timeFrame.Hours != 0)
            {
                return $"{timeFrame.Hours}h";
            }
            else
            {
                return $"{timeFrame.Days}d";
            }
        }

        // BingX quote/klines doc cap: 1000 newest candles per request for 3m..1M, 1440 for 1m
        private const int MaxCandlesPerRequest = 1000;

        public List<Candle> GetCandleDataToSecurity(Security security, TimeFrameBuilder timeFrameBuilder,
            DateTime startTime, DateTime endTime, DateTime actualTime)
        {
            startTime = DateTime.SpecifyKind(startTime, DateTimeKind.Utc);
            endTime = DateTime.SpecifyKind(endTime, DateTimeKind.Utc);
            actualTime = DateTime.SpecifyKind(actualTime, DateTimeKind.Utc);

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
            string interval = GetInterval(timeFrameBuilder.TimeFrameTimeSpan);
            TimeSpan tf = timeFrameBuilder.TimeFrameTimeSpan;

            DateTime startTimeData = startTime;
            // The loop clock is pinned per iteration; a moving UtcNow spins forever on a future endTime
            DateTime utcNowBound = DateTime.UtcNow;
            DateTime partEndTime = GetPartEndTime(startTimeData, timeFrameBuilder, endTime, utcNowBound);
            bool caughtUpWithNow = false;

            do
            {
                List<Candle> candles = new List<Candle>();

                long from = TimeManager.GetTimeStampMilliSecondsToDateTime(startTimeData);
                long to = TimeManager.GetTimeStampMilliSecondsToDateTime(partEndTime);

                candles = RequestCandleHistory(security.Name, interval, MaxCandlesPerRequest, from, to);

                // A failed request must reach the caller as null; a legit empty BingX window is code 0 with an empty data array.
                if (candles == null)
                {
                    if (allCandles.Count == 0)
                    {
                        return null;
                    }
                    break;
                }

                if (candles.Count == 0)
                {
                    break;
                }

                Candle last = candles[candles.Count - 1];
                Candle first = candles[0];

                // Server caps each answer to newest candles; the lost head is re-queried as a sub-window
                int headAttempts = 0;
                bool headBarsSeen = false;
                while (first.TimeStart - startTimeData > tf.Add(tf) && headAttempts < 2)
                {
                    headAttempts++;
                    long headTo = TimeManager.GetTimeStampMilliSecondsToDateTime(first.TimeStart);
                    List<Candle> head = RequestCandleHistory(security.Name, interval, MaxCandlesPerRequest, from, headTo);
                    if (head == null || head.Count == 0)
                    {
                        break;
                    }
                    headBarsSeen = true;
                    head.RemoveAll(c => c.TimeStart >= first.TimeStart);
                    if (head.Count == 0)
                    {
                        break;
                    }
                    candles.InsertRange(0, head);
                    first = candles[0];
                }

                if (first.TimeStart - startTimeData > tf.Add(tf))
                {
                    if (headBarsSeen)
                    {
                        SendLogMessage($"RequestCandleHistory> Head truncation kept after {headAttempts} re-queries: window {from}-{to}, first candle {first.TimeStart:O}", LogMessageType.Error);
                    }
                    else
                    {
                        // An empty re-query marks a legitimate gap (weekend, pre-listing), not truncation
                        SendLogMessage($"RequestCandleHistory> Head gap kept, re-query returned no candles: window {from}-{to}, first candle {first.TimeStart:O}", LogMessageType.System);
                    }
                }

                // We check that the list is not empty and the current candle does not duplicate the last one
                if (allCandles.Count > 0 && first.TimeStart == allCandles[allCandles.Count - 1].TimeStart)
                {
                    candles.RemoveAt(0);
                }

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

                caughtUpWithNow = partEndTime >= utcNowBound;

                // Step by real data so a truncated answer cannot skip bars; window boundary is fallback
                DateTime nextStart = last.TimeStart + tf;
                if (nextStart <= startTimeData)
                {
                    nextStart = partEndTime;
                }
                if (nextStart <= startTimeData)
                {
                    break;
                }

                startTimeData = nextStart;
                utcNowBound = DateTime.UtcNow;
                partEndTime = GetPartEndTime(startTimeData, timeFrameBuilder, endTime, utcNowBound);

                // The window reached now or endTime; further requests fetch only the not-yet-formed tail
                if (startTimeData >= endTime || caughtUpWithNow)
                {
                    break;
                }
            }
            while (true);

            return allCandles;
        }

        private DateTime GetPartEndTime(DateTime startTimeData, TimeFrameBuilder timeFrameBuilder, DateTime endTime, DateTime utcNow)
        {
            // Out-of-range windows draw undocumented exchange answers, indistinguishable from real data
            // A TF-aligned window holds at most MaxCandlesPerRequest-1 grid bars under either endTime boundary semantics
            DateTime partEndTime = startTimeData.AddMinutes(timeFrameBuilder.TimeFrameTimeSpan.TotalMinutes * (MaxCandlesPerRequest - 1));

            if (partEndTime > endTime)
            {
                partEndTime = endTime;
            }

            if (partEndTime > utcNow)
            {
                partEndTime = utcNow;
            }

            return partEndTime;
        }

        private bool CheckTime(DateTime startTime, DateTime endTime, DateTime actualTime)
        {
            if (startTime >= endTime ||
                startTime >= DateTime.UtcNow ||
                actualTime > endTime ||
                actualTime > DateTime.UtcNow)
            {
                return false;
            }
            return true;
        }

        private bool CheckTf(int timeFrameMinutes)
        {
            // 3m and 1d match the API kline enum; longer API intervals have no permission bit.
            if (timeFrameMinutes == 1 ||
                timeFrameMinutes == 3 ||
                timeFrameMinutes == 5 ||
                timeFrameMinutes == 15 ||
                timeFrameMinutes == 30 ||
                timeFrameMinutes == 60 ||
                timeFrameMinutes == 120 ||
                timeFrameMinutes == 240 ||
                timeFrameMinutes == 1440)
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

        private const string _webSocketUrl = "wss://open-api-swap.bingx.com/swap-market";

        private string _listenKey = "";

        private WebSocket CreateNewPublicSocket()
        {
            try
            {
                _listenKey = CreateListenKey();

                if (_listenKey == null)
                {
                    SendLogMessage("Authorization error. Listen key is note created", LogMessageType.Error);
                    return null;
                }

                string urlStr = $"{_webSocketUrl}?listenKey={_listenKey}";

                WebSocket webSocketPublicNew = new WebSocket(urlStr);

                if (_myProxy != null)
                {
                    webSocketPublicNew.SetProxy(_myProxy);
                }

                webSocketPublicNew.EmitOnPing = true;
                webSocketPublicNew.OnOpen += WebSocketPublicNew_OnOpen;
                webSocketPublicNew.OnClose += WebSocketPublicNew_OnClose;
                webSocketPublicNew.OnMessage += WebSocketPublicNew_OnMessage;
                webSocketPublicNew.OnError += WebSocketPublicNew_OnError;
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
            if (_webSocketPrivate != null)
            {
                return;
            }

            _listenKey = CreateListenKey();

            if (_listenKey == null)
            {
                SendLogMessage("Authorization error. Listen key is note created", LogMessageType.Error);
                return;
            }

            string urlStr = $"{_webSocketUrl}?listenKey={_listenKey}";

            _webSocketPrivate = new WebSocket(urlStr);

            if (_myProxy != null)
            {
                _webSocketPrivate.SetProxy(_myProxy);
            }

            _webSocketPrivate.EmitOnPing = true;
            _webSocketPrivate.OnOpen += _webSocketPrivate_OnOpen;
            _webSocketPrivate.OnClose += _webSocketPrivate_OnClose;
            _webSocketPrivate.OnMessage += _webSocketPrivate_OnMessage;
            _webSocketPrivate.OnError += _webSocketPrivate_OnError;

            _webSocketPrivate.ConnectAsync();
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

                        webSocketPublic.OnOpen -= WebSocketPublicNew_OnOpen;
                        webSocketPublic.OnClose -= WebSocketPublicNew_OnClose;
                        webSocketPublic.OnMessage -= WebSocketPublicNew_OnMessage;
                        webSocketPublic.OnError -= WebSocketPublicNew_OnError;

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
                    _webSocketPrivate.OnOpen -= _webSocketPrivate_OnOpen;
                    _webSocketPrivate.OnClose -= _webSocketPrivate_OnClose;
                    _webSocketPrivate.OnMessage -= _webSocketPrivate_OnMessage;
                    _webSocketPrivate.OnError -= _webSocketPrivate_OnError;
                    _webSocketPrivate.CloseAsync();
                }
                catch
                {
                    // ignore
                }

                _webSocketPrivate = null;
            }
        }

        private readonly object _socketActivateLocker = new object();

        private void CheckSocketsActivate()
        {
            try
            {
                lock (_socketActivateLocker)
                {
                    if (_webSocketPrivate == null
                       || _webSocketPrivate?.ReadyState != WebSocketState.Open)
                    {
                        Disconnect();
                        return;
                    }

                    if (_subscribedSecutiries.Count > 0)
                    {
                        if (_webSocketPublic.Count == 0
                            || _webSocketPublic == null)
                        {
                            //Disconnect();
                            return;
                        }

                        WebSocket webSocketPublic = _webSocketPublic[0];

                        if (webSocketPublic == null
                            || webSocketPublic?.ReadyState != WebSocketState.Open)
                        {
                            Disconnect();
                            return;
                        }
                    }

                    if (ServerStatus != ServerConnectStatus.Connect)
                    {
                        ServerStatus = ServerConnectStatus.Connect;
                        ConnectEvent?.Invoke();

                        SetPositionMode();
                    }
                }
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.Message, LogMessageType.Error);
            }
        }

        #endregion

        #region 7 WebSocket events

        private void WebSocketPublicNew_OnError(object sender, ErrorEventArgs e)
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

        private void WebSocketPublicNew_OnMessage(object sender, MessageEventArgs e)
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

                if (e.RawData == null
                    || e.RawData.Length == 0)
                {
                    return;
                }

                if (FIFOListWebSocketPublicMessage == null)
                {
                    return;
                }

                string item = Decompress(e.RawData);

                if (item.Contains("Ping")) // send immediately upon receipt.
                {
                    for (int i = 0; i < _webSocketPublic.Count; i++)
                    {
                        _webSocketPublic[i].SendAsync("Pong");
                    }

                    return;
                }

                FIFOListWebSocketPublicMessage.Enqueue(item);
            }
            catch (Exception error)
            {
                SendLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void WebSocketPublicNew_OnClose(object sender, CloseEventArgs e)
        {
            try
            {
                if (DisconnectEvent != null
                    & ServerStatus != ServerConnectStatus.Disconnect)
                {
                    string message = this.GetType().Name + OsLocalization.Market.Message101 + "\n";
                    message += OsLocalization.Market.Message102;

                    SendLogMessage(message, LogMessageType.Error);
                    ServerStatus = ServerConnectStatus.Disconnect;
                    DisconnectEvent();
                }
            }
            catch (Exception ex)
            {
                SendLogMessage($"{ex.Message} {ex.StackTrace}", LogMessageType.Error);
            }
        }

        private void WebSocketPublicNew_OnOpen(object sender, EventArgs e)
        {
            try
            {
                if (ServerStatus == ServerConnectStatus.Disconnect)
                {
                    SendLogMessage("BingXFutures WebSocket Public connection open", LogMessageType.System);
                    CheckSocketsActivate();
                }
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void _webSocketPrivate_OnError(object sender, ErrorEventArgs e)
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

        private void _webSocketPrivate_OnMessage(object sender, MessageEventArgs e)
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

                if (e.RawData == null
                    || e.RawData.Length == 0)
                {
                    return;
                }

                if (FIFOListWebSocketPrivateMessage == null)
                {
                    return;
                }

                string item = Decompress(e.RawData);

                if (item.Contains("Ping")) // send immediately upon receipt. 
                {
                    _webSocketPrivate.SendAsync("Pong");
                    return;
                }

                FIFOListWebSocketPrivateMessage.Enqueue(item);
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
                SendLogMessage($"Error message read. Error: {exception}", LogMessageType.Error);
            }
        }

        private void _webSocketPrivate_OnClose(object sender, CloseEventArgs e)
        {
            try
            {
                if (DisconnectEvent != null
                    & ServerStatus != ServerConnectStatus.Disconnect)
                {
                    string message = this.GetType().Name + OsLocalization.Market.Message101 + "\n";
                    message += OsLocalization.Market.Message102;

                    SendLogMessage(message, LogMessageType.Error);
                    ServerStatus = ServerConnectStatus.Disconnect;
                    DisconnectEvent();
                }
            }
            catch (Exception ex)
            {
                SendLogMessage($"{ex.Message} {ex.StackTrace}", LogMessageType.Error);
            }
        }

        private void _webSocketPrivate_OnOpen(object sender, EventArgs e)
        {
            try
            {
                if (ServerStatus == ServerConnectStatus.Disconnect)
                {
                    SendLogMessage("BingXFutures WebSocket Private connection open", LogMessageType.System);
                    CheckSocketsActivate();
                }
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        #endregion

        #region 8 Security subscribe

        private List<string> _subscribedSecutiries = new List<string>();

        public void Subscribe(Security security)
        {
            try
            {
                CreateSubscribeSecurityMessageWebSocket(security);
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }
        }

        private void CreateSubscribeSecurityMessageWebSocket(Security security)
        {
            try
            {
                if (ServerStatus == ServerConnectStatus.Disconnect)
                {
                    return;
                }

                for (int i = 0; i < _subscribedSecutiries.Count; i++)
                {
                    if (_subscribedSecutiries[i].Equals(security.Name))
                    {
                        return;
                    }
                }

                if (_webSocketPublic.Count == 0)
                {
                    WebSocket socket = CreateNewPublicSocket();

                    if (socket == null)
                    {
                        return;
                    }

                    DateTime timeEnd = DateTime.Now.AddSeconds(10);
                    while (socket.ReadyState != WebSocketState.Open)
                    {
                        Thread.Sleep(1000);

                        if (timeEnd < DateTime.Now)
                        {
                            break;
                        }
                    }

                    if (socket.ReadyState == WebSocketState.Open)
                    {
                        _webSocketPublic.Add(socket);
                    }
                    // Abandoned on timeout. Helper detaches handlers first: no false DisconnectEvent.
                    else { AbandonPublicSocket(socket); }
                }

                if (_webSocketPublic.Count == 0)
                {
                    return;
                }

                _subscribedSecutiries.Add(security.Name);

                WebSocket webSocketPublic = _webSocketPublic[_webSocketPublic.Count - 1];

                if (webSocketPublic.ReadyState == WebSocketState.Open
                    && _subscribedSecutiries.Count != 0
                    && _subscribedSecutiries.Count % 40 == 0)
                {
                    // creating a new socket
                    WebSocket newSocket = CreateNewPublicSocket();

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

                if (webSocketPublic != null)
                {
                    webSocketPublic.SendAsync($"{{\"id\": \"{GenerateNewId()}\", \"reqType\": \"sub\", \"dataType\": \"{security.Name}@trade\"}}");
                    webSocketPublic.SendAsync($"{{ \"id\":\"{GenerateNewId()}\", \"reqType\": \"sub\", \"dataType\": \"{security.Name}@depth20@500ms\"}}");

                    if (_extendedMarketData)
                    {
                        webSocketPublic.SendAsync($"{{\"id\": \"{GenerateNewId()}\", \"reqType\": \"sub\", \"dataType\": \"{security.Name}@ticker\"}}");
                        GetFundingHistory(security.Name);
                    }
                }
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.Message, LogMessageType.Error);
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

                socket.OnOpen -= WebSocketPublicNew_OnOpen;
                socket.OnClose -= WebSocketPublicNew_OnClose;
                socket.OnMessage -= WebSocketPublicNew_OnMessage;
                socket.OnError -= WebSocketPublicNew_OnError;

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

        private void GetFundingHistory(string name)
        {
            _generalRateGate1.WaitToProceed();

            try
            {
                for (int i = 0; i < _subscribedSecutiries.Count; i++)
                {

                    RestClient client = new RestClient(_baseUrl);

                    if (_myProxy != null)
                    {
                        client.Proxy = _myProxy;
                    }

                    string timeStamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
                    string parameters = $"symbol={_subscribedSecutiries[i]}&timestamp={timeStamp}";
                    string sign = CalculateHmacSha256(parameters);
                    string requestUri = $"/openApi/swap/v2/quote/fundingRate?{parameters}";

                    RestRequest request = new RestRequest(requestUri, Method.GET);

                    request.AddParameter("timestamp", timeStamp);
                    request.AddParameter("signature", sign);
                    request.AddHeader("X-BX-APIKEY", _publicKey);

                    IRestResponse json = client.Execute(request);

                    // bug-0749: RestSharp не бросает сетевые/TLS-ошибки, они в ответе; без этой ветки отказ молча проглатывается
                    if (json.ResponseStatus != ResponseStatus.Completed || json.ErrorException != null)
                    {
                        SendLogMessage("GetFundingHistory error. Url: " + request.Resource + ". ResponseStatus: "
                            + json.ResponseStatus + ". StatusCode: " + json.StatusCode + ". Error: "
                            + (json.ErrorException != null ? json.ErrorException.ToString() : json.ErrorMessage),
                            LogMessageType.Error);
                    }

                    if (json.StatusCode == HttpStatusCode.OK)
                    {
                        ResponseFuturesBingXMessage<List<FundingItemHistory>> response = JsonConvert.DeserializeAnonymousType(json.Content, new ResponseFuturesBingXMessage<List<FundingItemHistory>>());

                        if (response.code == "0")
                        {
                            FundingItemHistory item = response.data[0];

                            Funding funding = new Funding();
                            funding.SecurityNameCode = item.symbol;
                            funding.PreviousFundingTime = TimeManager.GetDateTimeFromTimeStamp((long)item.fundingTime.ToDecimal());
                            TimeSpan data = TimeManager.GetDateTimeFromTimeStamp((long)item.fundingTime.ToDecimal()) - TimeManager.GetDateTimeFromTimeStamp((long)response.data[1].fundingTime.ToDecimal());
                            funding.FundingIntervalHours = int.Parse(data.Hours.ToString());

                            FundingUpdateEvent?.Invoke(funding);
                        }
                        else
                        {
                            SendLogMessage($"GetFundingRate> - Code: {response.code} - {response.msg}", LogMessageType.Error);
                        }
                    }
                    else
                    {
                        SendLogMessage($"GetFundingRate> - Code: {json.StatusCode} - {json.Content}", LogMessageType.Error);
                    }
                }
            }
            catch (Exception e)
            {
                SendLogMessage(e.Message, LogMessageType.Error);
            }
        }

        private void UnsubscribeFromAllWebSockets()
        {
            try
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
                                if (_subscribedSecutiries != null)
                                {
                                    for (int i2 = 0; i2 < _subscribedSecutiries.Count; i2++)
                                    {
                                        string name = _subscribedSecutiries[i2];

                                        webSocketPublic.SendAsync($"{{\"id\": \"{GenerateNewId()}\", \"reqType\": \"unsub\", \"dataType\": \"{name}@trade\"}}");
                                        webSocketPublic.SendAsync($"{{ \"id\":\"{GenerateNewId()}\", \"reqType\": \"unsub\", \"dataType\": \"{name}@depth20@500ms\"}}");

                                        if (_extendedMarketData)
                                        {
                                            webSocketPublic.SendAsync($"{{\"id\": \"{GenerateNewId()}\", \"reqType\": \"sub\", \"dataType\": \"{name}@ticker\"}}");
                                        }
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
            }
            catch
            {
                // ignore
            }
        }

        private List<OpenInterestData> _openInterest = new List<OpenInterestData>();

        // Guards _openInterest: written by ThreadExtendedData, read per trade by UpdateTrade
        private readonly object _openInterestLocker = new object();

        private DateTime _timeLastUpdateExtendedData = DateTime.Now;

        private void ThreadExtendedData()
        {
            while (true)
            {
                if (ServerStatus == ServerConnectStatus.Disconnect)
                {
                    Thread.Sleep(3000);
                    continue;
                }

                try
                {
                    if (_subscribedSecutiries != null
                    && _subscribedSecutiries.Count > 0
                    && _extendedMarketData)
                    {
                        if (_timeLastUpdateExtendedData.AddSeconds(20) < DateTime.Now)
                        {
                            GetOpenInterest();
                            GetFundingRate();
                            _timeLastUpdateExtendedData = DateTime.Now;
                        }
                        else
                        {
                            Thread.Sleep(1000);
                        }
                    }
                    else
                    {
                        Thread.Sleep(1000);
                    }
                }
                catch (Exception ex)
                {
                    Thread.Sleep(5000);
                    SendLogMessage(ex.Message, LogMessageType.Error);
                }
            }
        }

        private void GetFundingRate()
        {
            _generalRateGate1.WaitToProceed();

            try
            {
                for (int i = 0; i < _subscribedSecutiries.Count; i++)
                {

                    RestClient client = new RestClient(_baseUrl);

                    if (_myProxy != null)
                    {
                        client.Proxy = _myProxy;
                    }

                    string timeStamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
                    string parameters = $"symbol={_subscribedSecutiries[i]}&timestamp={timeStamp}";
                    string sign = CalculateHmacSha256(parameters);
                    string requestUri = $"/openApi/swap/v2/quote/premiumIndex?{parameters}";

                    RestRequest request = new RestRequest(requestUri, Method.GET);

                    request.AddParameter("timestamp", timeStamp);
                    request.AddParameter("signature", sign);
                    request.AddHeader("X-BX-APIKEY", _publicKey);

                    IRestResponse json = client.Execute(request);

                    // bug-0749: RestSharp не бросает сетевые/TLS-ошибки, они в ответе; без этой ветки отказ молча проглатывается
                    if (json.ResponseStatus != ResponseStatus.Completed || json.ErrorException != null)
                    {
                        SendLogMessage("GetFundingRate error. Url: " + request.Resource + ". ResponseStatus: "
                            + json.ResponseStatus + ". StatusCode: " + json.StatusCode + ". Error: "
                            + (json.ErrorException != null ? json.ErrorException.ToString() : json.ErrorMessage),
                            LogMessageType.Error);
                    }

                    if (json.StatusCode == HttpStatusCode.OK)
                    {
                        ResponseFuturesBingXMessage<FundingInfo> response = JsonConvert.DeserializeAnonymousType(json.Content, new ResponseFuturesBingXMessage<FundingInfo>());

                        if (response.code == "0")
                        {
                            FundingInfo item = response.data;

                            Funding funding = new Funding();

                            funding.SecurityNameCode = item.symbol;
                            funding.CurrentValue = item.lastFundingRate.ToDecimal() * 100;
                            funding.NextFundingTime = TimeManager.GetDateTimeFromTimeStamp((long)item.nextFundingTime.ToDecimal());
                            funding.TimeUpdate = DateTime.UtcNow;
                            //funding.MinFundingRate = item.minFundingRate.ToDecimal();
                            //funding.MaxFundingRate = item.maxFundingRate.ToDecimal();

                            FundingUpdateEvent?.Invoke(funding);
                        }
                        else
                        {
                            SendLogMessage($"GetFundingRate> - Code: {response.code} - {response.msg}", LogMessageType.Error);
                        }
                    }
                    else
                    {
                        SendLogMessage($"GetFundingRate> - Code: {json.StatusCode} - {json.Content}", LogMessageType.Error);
                    }
                }
            }
            catch (Exception e)
            {
                SendLogMessage(e.Message, LogMessageType.Error);
            }
        }

        private void GetOpenInterest()
        {
            _generalRateGate1.WaitToProceed();

            try
            {
                for (int i = 0; i < _subscribedSecutiries.Count; i++)
                {

                    RestClient client = new RestClient(_baseUrl);

                    if (_myProxy != null)
                    {
                        client.Proxy = _myProxy;
                    }

                    string timeStamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
                    string parameters = $"symbol={_subscribedSecutiries[i]}&timestamp={timeStamp}";
                    string sign = CalculateHmacSha256(parameters);
                    string requestUri = $"/openApi/swap/v2/quote/openInterest?{parameters}";

                    RestRequest request = new RestRequest(requestUri, Method.GET);

                    request.AddParameter("timestamp", timeStamp);
                    request.AddParameter("signature", sign);
                    request.AddHeader("X-BX-APIKEY", _publicKey);

                    IRestResponse json = client.Execute(request);

                    // bug-0749: RestSharp не бросает сетевые/TLS-ошибки, они в ответе; без этой ветки отказ молча проглатывается
                    if (json.ResponseStatus != ResponseStatus.Completed || json.ErrorException != null)
                    {
                        SendLogMessage("GetOpenInterest error. Url: " + request.Resource + ". ResponseStatus: "
                            + json.ResponseStatus + ". StatusCode: " + json.StatusCode + ". Error: "
                            + (json.ErrorException != null ? json.ErrorException.ToString() : json.ErrorMessage),
                            LogMessageType.Error);
                    }

                    if (json.StatusCode == HttpStatusCode.OK)
                    {
                        ResponseFuturesBingXMessage<OpenInterestInfo> response = JsonConvert.DeserializeAnonymousType(json.Content, new ResponseFuturesBingXMessage<OpenInterestInfo>());

                        if (response.code == "0")
                        {
                            OpenInterestData openInterestData = new OpenInterestData();

                            openInterestData.SecutityName = response.data.symbol;

                            if (response.data.openInterest != null)
                            {
                                openInterestData.OpenInterestValue = response.data.openInterest;

                                bool isInArray = false;

                                lock (_openInterestLocker)
                                {
                                    for (int j = 0; j < _openInterest.Count; j++)
                                    {
                                        if (_openInterest[j].SecutityName == openInterestData.SecutityName)
                                        {
                                            _openInterest[j].OpenInterestValue = openInterestData.OpenInterestValue;
                                            isInArray = true;
                                            break;
                                        }
                                    }

                                    if (isInArray == false)
                                    {
                                        _openInterest.Add(openInterestData);
                                    }
                                }
                            }
                        }
                        else
                        {
                            SendLogMessage($"GetOpenInterest> - Code: {response.code} - {response.msg}", LogMessageType.Error);
                        }
                    }
                    else
                    {
                        SendLogMessage($"GetOpenInterest> - Code: {json.StatusCode} - {json.Content}", LogMessageType.Error);
                    }
                }
            }
            catch (Exception e)
            {
                SendLogMessage(e.Message, LogMessageType.Error);
            }
        }

        public bool SubscribeNews()
        {
            return false;
        }

        public event Action<News> NewsEvent { add { } remove { } }

        #endregion

        #region 9 WebSocket parsing the messages

        private ConcurrentQueue<string> FIFOListWebSocketPublicMessage = new ConcurrentQueue<string>();

        private ConcurrentQueue<string> FIFOListWebSocketPrivateMessage = new ConcurrentQueue<string>();

        private void MessageReaderPublic()
        {
            Thread.Sleep(5000);

            while (true)
            {
                try
                {
                    if (ServerStatus == ServerConnectStatus.Disconnect)
                    {
                        Thread.Sleep(1000);
                        continue;
                    }

                    if (FIFOListWebSocketPublicMessage.IsEmpty)
                    {
                        Thread.Sleep(1);
                        continue;
                    }

                    if (FIFOListWebSocketPublicMessage.TryDequeue(out string message))
                    {
                        if (message.Contains("@trade"))
                        {
                            UpdateTrade(message);
                            continue;
                        }
                        else if (message.Contains("@depth20"))
                        {
                            UpdateDepth(message);
                            continue;
                        }
                        else if (message.Contains("@ticker"))
                        {
                            UpdateTicker(message);
                            continue;
                        }
                    }
                }
                catch (Exception exception)
                {
                    Thread.Sleep(2000);
                    SendLogMessage(exception.ToString(), LogMessageType.Error);
                }
            }
        }

        private void MessageReaderPrivate()
        {
            while (true)
            {
                try
                {
                    if (ServerStatus == ServerConnectStatus.Disconnect)
                    {
                        Thread.Sleep(1000);
                        continue;
                    }

                    if (FIFOListWebSocketPrivateMessage.IsEmpty)
                    {
                        Thread.Sleep(1);
                        continue;
                    }

                    if (FIFOListWebSocketPrivateMessage.TryDequeue(out string message))
                    {
                        if (message.Contains("ORDER_TRADE_UPDATE"))
                        {
                            UpdateOrder(message);
                            continue;
                        }
                        else if (message.Contains("ACCOUNT_UPDATE"))
                        {
                            UpdatePortfolio(message);
                            UpdatePosition(message);
                            continue;
                        }
                    }
                }
                catch (Exception exception)
                {
                    Thread.Sleep(2000);
                    SendLogMessage(exception.ToString(), LogMessageType.Error);
                }
            }
        }

        private void UpdateTicker(string message)
        {
            try
            {
                ResponseWSBingXFuturesMessage<TickerItem> response = JsonConvert.DeserializeObject<ResponseWSBingXFuturesMessage<TickerItem>>(message);

                if (response.code == "0")
                {
                    SecurityVolumes volume = new SecurityVolumes();

                    volume.SecurityNameCode = response.data.s;
                    volume.Volume24h = response.data.v.ToDecimal();
                    volume.Volume24hUSDT = response.data.q.ToDecimal();
                    volume.TimeUpdate = TimeManager.GetDateTimeFromTimeStamp((long)response.data.E.ToDecimal());

                    Volume24hUpdateEvent?.Invoke(volume);
                }
                else
                {
                    SendLogMessage($"UpdateTicker> WebSocketPublic Code: {response.code} - message: {response.dataType}", LogMessageType.Error);
                }
            }
            catch (Exception exception)
            {
                SendLogMessage($"{exception.Message} {exception.StackTrace}", LogMessageType.Error);
            }
        }

        private void UpdateTrade(string message)
        {
            try
            {
                SubscribeLatestTradeDetail<TradeDetails> response = JsonConvert.DeserializeObject<SubscribeLatestTradeDetail<TradeDetails>>(message);

                Trade trade = new Trade();

                for (int i = 0; i < response.data.Count; i++)
                {
                    trade.SecurityNameCode = response.data[i].s;

                    trade.Price = response.data[i].p.Replace('.', ',').ToDecimal();
                    // trade.Id = // the exchange does not send trade id
                    trade.Time = TimeManager.GetDateTimeFromTimeStamp(Convert.ToInt64(response.data[i].T));
                    trade.Volume = response.data[i].q.Replace('.', ',').ToDecimal();

                    if (response.data[i].m == "true")
                    {
                        trade.Side = Side.Sell;
                    }
                    else
                    {
                        trade.Side = Side.Buy;
                    }

                    if (_extendedMarketData)
                    {
                        trade.OpenInterest = GetOpenInterestValue(trade.SecurityNameCode);
                    }

                    NewTradesEvent?.Invoke(trade);
                }
            }
            catch (Exception exception)
            {
                SendLogMessage($"{exception.Message} {exception.StackTrace}", LogMessageType.Error);
            }
        }

        private decimal GetOpenInterestValue(string securityNameCode)
        {
            lock (_openInterestLocker)
            {
                if (_openInterest == null
                    || _openInterest.Count == 0)
                {
                    return 0;
                }

                for (int i = 0; i < _openInterest.Count; i++)
                {
                    if (_openInterest[i].SecutityName == securityNameCode)
                    {
                        return _openInterest[i].OpenInterestValue.ToDecimal();
                    }
                }

                return 0;
            }
        }

        private void UpdatePortfolio(string message)
        {
            try
            {
                AccountUpdateEvent accountUpdate = JsonConvert.DeserializeObject<AccountUpdateEvent>(message);

                Portfolio portfolio = Portfolios[0];

                for (int i = 0; i < accountUpdate.a.B.Count; i++)
                {
                    PositionOnBoard pos = new PositionOnBoard();

                    pos.PortfolioName = "BingXFutures";
                    pos.SecurityNameCode = accountUpdate.a.B[i].a;
                    pos.ValueCurrent = accountUpdate.a.B[i].wb.ToDecimal();

                    portfolio.SetNewPosition(pos);

                    PortfolioEvent?.Invoke(Portfolios);
                }
            }
            catch (Exception exception)
            {
                SendLogMessage($"{exception.Message} {exception.StackTrace}", LogMessageType.Error);
            }
        }

        private void UpdatePosition(string message)
        {
            try
            {
                AccountUpdateEvent accountUpdate = JsonConvert.DeserializeObject<AccountUpdateEvent>(message);

                Portfolio portfolio = Portfolios[0];

                PositionOnBoard position = new PositionOnBoard();

                for (int i = 0; i < accountUpdate.a.P.Count; i++)
                {
                    position.PortfolioName = "BingXFutures";

                    if (!HedgeMode)
                    {
                        position.SecurityNameCode = accountUpdate.a.P[i].s + "_BOTH";

                        if (accountUpdate.a.P[i].ps.Equals("LONG"))
                        {
                            position.ValueCurrent = accountUpdate.a.P[i].pa.ToDecimal();
                        }
                        else if (accountUpdate.a.P[i].ps.Equals("SHORT"))
                        {
                            position.ValueCurrent = -(accountUpdate.a.P[i].pa.ToDecimal());
                        }

                        portfolio.SetNewPosition(position);

                        PortfolioEvent?.Invoke(new List<Portfolio> { portfolio });

                        continue;
                    }

                    if (accountUpdate.a.P[i].ps.Equals("LONG"))
                    {
                        position.ValueCurrent = accountUpdate.a.P[i].pa.ToDecimal();
                        position.SecurityNameCode = accountUpdate.a.P[i].s + "_LONG";

                        portfolio.SetNewPosition(position);
                    }
                    else if (accountUpdate.a.P[i].ps.Equals("SHORT"))
                    {
                        position.ValueCurrent = -(accountUpdate.a.P[i].pa.ToDecimal());
                        position.SecurityNameCode = accountUpdate.a.P[i].s + "_SHORT";

                        portfolio.SetNewPosition(position);
                    }

                    position.UnrealizedPnl = accountUpdate.a.P[i].up.ToDecimal();

                    PortfolioEvent?.Invoke(Portfolios);
                }
            }
            catch (Exception exception)
            {
                SendLogMessage($"{exception.Message} {exception.StackTrace}", LogMessageType.Error);
            }
        }

        private void UpdateOrder(string message)
        {
            try
            {
                TradeUpdateEvent responseOrder = JsonConvert.DeserializeObject<TradeUpdateEvent>(message);

                Order newOrder = new Order();

                OrderStateType orderState = OrderStateType.None;

                switch (responseOrder.o.X)
                {
                    case "FILLED":
                        orderState = OrderStateType.Done;
                        break;
                    case "PARTIALLY_FILLED":
                        orderState = OrderStateType.Partial;
                        break;
                    case "CANCELED":
                        orderState = OrderStateType.Cancel;
                        break;
                    case "NEW":
                        orderState = OrderStateType.Active;
                        break;
                    case "EXPIRED":
                        orderState = OrderStateType.Fail;
                        break;
                    default:
                        orderState = OrderStateType.None;
                        break;
                }

                try
                {
                    newOrder.NumberUser = Convert.ToInt32(responseOrder.o.c);
                }
                catch
                {
                    // ignore
                }

                newOrder.NumberMarket = responseOrder.o.i.ToString();
                newOrder.SecurityNameCode = responseOrder.o.s;
                newOrder.SecurityClassCode = responseOrder.o.N;
                newOrder.PortfolioNumber = "BingXFutures";
                newOrder.Side = responseOrder.o.S.Equals("BUY") ? Side.Buy : Side.Sell;
                newOrder.Price = responseOrder.o.p.Replace('.', ',').ToDecimal();
                newOrder.Volume = responseOrder.o.q.Replace('.', ',').ToDecimal();
                newOrder.State = orderState;
                newOrder.TimeCallBack = TimeManager.GetDateTimeFromTimeStamp(Convert.ToInt64(responseOrder.E));
                newOrder.TypeOrder = responseOrder.o.o.Equals("MARKET") ? OrderPriceType.Market : OrderPriceType.Limit;
                newOrder.ServerType = ServerType.BingXFutures;

                MyOrderEvent?.Invoke(newOrder);

                if (orderState == OrderStateType.Done
                    || orderState == OrderStateType.Partial)
                {
                    UpdateMyTrade(message);
                }
            }
            catch (Exception exception)
            {
                SendLogMessage($"{exception.Message} {exception.StackTrace}", LogMessageType.Error);
            }
        }

        private void UpdateMyTrade(string message)
        {
            try
            {
                TradeUpdateEvent responseOrder = JsonConvert.DeserializeObject<TradeUpdateEvent>(message);
                MyTrade newTrade = new MyTrade();

                newTrade.Time = TimeManager.GetDateTimeFromTimeStamp(Convert.ToInt64(responseOrder.E));
                newTrade.SecurityNameCode = responseOrder.o.s;
                newTrade.NumberOrderParent = responseOrder.o.i;
                newTrade.Price = responseOrder.o.ap.ToDecimal();
                newTrade.NumberTrade = TimeManager.GetTimeStampMilliSecondsToDateTime(DateTime.Now).ToString();
                newTrade.Side = responseOrder.o.S.Contains("BUY") ? Side.Buy : Side.Sell;

                decimal previousVolume = GetExecuteVolumeInOrder(newTrade.NumberOrderParent);

                newTrade.Volume = responseOrder.o.z.ToDecimal() - previousVolume;

                MyTradeEvent?.Invoke(newTrade);

                _myTrades.Add(newTrade);

                while (_myTrades.Count > 1000)
                {
                    _myTrades.RemoveAt(0);
                }
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }
        }

        private decimal GetExecuteVolumeInOrder(string orderNum)
        {
            decimal result = 0;

            for (int i = 0; i < _myTrades.Count; i++)
            {
                if (_myTrades[i].NumberOrderParent == orderNum)
                {
                    result += _myTrades[i].Volume;
                }
            }

            return result;
        }

        private List<MyTrade> _myTrades = new List<MyTrade>();

        private DateTime _lastTimeMd;

        private void UpdateDepth(string message)
        {
            try
            {
                ResponseWSBingXFuturesMessage<MarketDepthDataMessage> responceDepths =
                    JsonConvert.DeserializeAnonymousType(message, new ResponseWSBingXFuturesMessage<MarketDepthDataMessage>());

                MarketDepth depth = new MarketDepth();

                List<MarketDepthLevel> ascs = new List<MarketDepthLevel>();
                List<MarketDepthLevel> bids = new List<MarketDepthLevel>();

                depth.SecurityNameCode = responceDepths.dataType.Split('@')[0]; // from BTC-USDT@depth20@500ms we get BTC-USDT

                for (int i = 0; i < responceDepths.data.asks.Count; i++)
                {
                    MarketDepthLevel level = new MarketDepthLevel()
                    {
                        Price = responceDepths.data.asks[i][0].ToDouble(),
                        Ask = responceDepths.data.asks[i][1].ToDouble()
                    };

                    ascs.Add(level);
                }

                for (int i = 0; i < responceDepths.data.bids.Count; i++)
                {
                    bids.Add(new MarketDepthLevel()
                    {
                        Price = responceDepths.data.bids[i][0].ToDouble(),
                        Bid = responceDepths.data.bids[i][1].ToDouble()
                    });
                }

                // BingX does not guarantee the arrays order in depth frames; sorting by the MarketDepth contract (best level at index 0)
                ascs.Sort((a, b) => a.Price.CompareTo(b.Price));
                bids.Sort((a, b) => b.Price.CompareTo(a.Price));

                depth.Asks = ascs;
                depth.Bids = bids;

                depth.Time = TimeManager.GetDateTimeFromTimeStamp(Convert.ToInt64(responceDepths.ts));

                if (depth.Time <= _lastTimeMd)
                {
                    depth.Time = _lastTimeMd.AddTicks(1);
                }

                _lastTimeMd = depth.Time;

                MarketDepthEvent?.Invoke(depth);
            }
            catch (Exception exception)
            {
                SendLogMessage($"{exception.Message} {exception.StackTrace}", LogMessageType.Error);
            }
        }

        public event Action<Order> MyOrderEvent;

        public event Action<MyTrade> MyTradeEvent;

        public event Action<Trade> NewTradesEvent;

        public event Action<MarketDepth> MarketDepthEvent;

        public event Action<OptionMarketDataForConnector> AdditionalMarketDataEvent { add { } remove { } }

        public event Action<Funding> FundingUpdateEvent;

        public event Action<SecurityVolumes> Volume24hUpdateEvent;

        #endregion

        #region 10 Trade

        private RateGate _sendOrderRateGate = new RateGate(1, TimeSpan.FromMilliseconds(210)); // individual IP speed limit is 5 requests per 1 second

        public void SendOrder(Order order)
        {
            _generalRateGate3.WaitToProceed();
            _sendOrderRateGate.WaitToProceed();

            try
            {
                RestClient client = new RestClient(_baseUrl);

                if (_myProxy != null)
                {
                    client.Proxy = _myProxy;
                }

                RestRequest request = new RestRequest("/openApi/swap/v2/trade/order", Method.POST);

                string symbol = order.SecurityNameCode;
                string side = order.Side == Side.Buy ? "BUY" : "SELL";

                string positionSide = CheckPositionSide(order);

                string timeStamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
                string quantity = order.Volume.ToString().Replace(",", ".");
                string typeOrder = "";
                string parameters = "";
                string price = "";

                if (order.TypeOrder == OrderPriceType.Market)
                {
                    typeOrder = "MARKET";
                    parameters = $"timestamp={timeStamp}&symbol={symbol}&side={side}&positionSide={positionSide}" +
                        $"&type={typeOrder}&quantity={quantity}&clientOrderID={order.NumberUser}";
                }
                else if (order.TypeOrder == OrderPriceType.Limit)
                {
                    typeOrder = "LIMIT";
                    price = order.Price.ToString().Replace(",", ".");
                    parameters = $"timestamp={timeStamp}&symbol={symbol}&side={side}&positionSide={positionSide}" +
                        $"&type={typeOrder}&quantity={quantity}&price={price}&clientOrderID={order.NumberUser}";
                }
                string sign = CalculateHmacSha256(parameters);

                request.AddParameter("timestamp", timeStamp);
                request.AddParameter("symbol", symbol);
                request.AddParameter("side", side);
                request.AddParameter("positionSide", positionSide);
                request.AddParameter("type", typeOrder);
                request.AddParameter("quantity", quantity);

                if (typeOrder == "LIMIT")
                    request.AddParameter("price", price);

                request.AddParameter("clientOrderID", order.NumberUser);
                request.AddParameter("signature", sign);
                request.AddHeader("X-BX-APIKEY", _publicKey);

                IRestResponse json = client.Execute(request);

                // bug-0749: RestSharp не бросает сетевые/TLS-ошибки, они в ответе; без этой ветки отказ молча проглатывается
                if (json.ResponseStatus != ResponseStatus.Completed || json.ErrorException != null)
                {
                    SendLogMessage("SendOrder error. Url: " + request.Resource + ". ResponseStatus: "
                        + json.ResponseStatus + ". StatusCode: " + json.StatusCode + ". Error: "
                        + (json.ErrorException != null ? json.ErrorException.ToString() : json.ErrorMessage),
                        LogMessageType.Error);
                }

                if (json.StatusCode == HttpStatusCode.OK)
                {
                    ResponseFuturesBingXMessage<OrderData> response = JsonConvert.DeserializeObject<ResponseFuturesBingXMessage<OrderData>>(json.Content);
                    if (response.code == "0")
                    {
                        order.State = OrderStateType.Active;
                        order.NumberMarket = response.data.order.orderId;
                    }
                    else
                    {
                        CreateOrderFail(order);
                        SendLogMessage($"Order execution error: code - {response.code} | message - {response.msg}", LogMessageType.Error);
                    }
                }
                else
                {
                    CreateOrderFail(order);
                    SendLogMessage($"Http State Code: {json.StatusCode} - {json.Content}", LogMessageType.Error);
                }

                MyOrderEvent?.Invoke(order);
            }
            catch (Exception exception)
            {
                SendLogMessage($"{exception.Message} {exception.StackTrace}", LogMessageType.Error);
            }
        }

        private string CheckPositionSide(Order order)
        {
            try
            {
                string positionSide = "";

                if (!HedgeMode)
                {
                    positionSide = "BOTH";
                    return positionSide;
                }

                if (order.PositionConditionType == OrderPositionConditionType.Close)
                {
                    // Combinations of opening/closing trades
                    // open / buy LONG: side = BUY & positionSide = LONG
                    // close / sell LONG: side = SELL & positionSide = LONG
                    // open / sell SHORT: side = SELL & positionSide = SHORT
                    // close / buy SHORT: side = BUY & positionSide = SHORT

                    if (order.Side == Side.Sell)
                    {
                        positionSide = "LONG";
                    }
                    else if (order.Side == Side.Buy)
                    {
                        positionSide = "SHORT";
                    }
                }
                else if (order.PositionConditionType == OrderPositionConditionType.Open || order.PositionConditionType == OrderPositionConditionType.None)
                {
                    positionSide = order.Side == Side.Buy ? "LONG" : "SHORT";
                }

                return positionSide;
            }
            catch (Exception exception)
            {
                SendLogMessage($"{exception.Message} {exception.StackTrace}", LogMessageType.Error);
                return null;
            }
        }

        public void CancelAllOrders()
        {

        }

        public void CancelAllOrdersToSecurity(Security security)
        {

        }

        private RateGate _cancelOrderRateGate = new RateGate(1, TimeSpan.FromMilliseconds(210)); // individual IP speed limit is 5 requests per 1 second

        public bool CancelOrder(Order order)
        {
            _generalRateGate3.WaitToProceed();
            _cancelOrderRateGate.WaitToProceed();

            try
            {
                RestClient client = new RestClient(_baseUrl);

                if (_myProxy != null)
                {
                    client.Proxy = _myProxy;
                }

                RestRequest request = new RestRequest("/openApi/swap/v2/trade/order", Method.DELETE);

                string timeStamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
                string parameters = $"timestamp={timeStamp}&symbol={order.SecurityNameCode}&orderId={order.NumberMarket}&clientOrderID={order.NumberUser}";
                string sign = CalculateHmacSha256(parameters);

                request.AddParameter("timestamp", timeStamp);
                request.AddParameter("symbol", order.SecurityNameCode);
                request.AddParameter("orderId", order.NumberMarket);
                request.AddParameter("clientOrderID", order.NumberUser);
                request.AddParameter("signature", sign);
                request.AddHeader("X-BX-APIKEY", _publicKey);

                IRestResponse json = client.Execute(request);

                // bug-0749: RestSharp не бросает сетевые/TLS-ошибки, они в ответе; без этой ветки отказ молча проглатывается
                if (json.ResponseStatus != ResponseStatus.Completed || json.ErrorException != null)
                {
                    SendLogMessage("CancelOrder error. Url: " + request.Resource + ". ResponseStatus: "
                        + json.ResponseStatus + ". StatusCode: " + json.StatusCode + ". Error: "
                        + (json.ErrorException != null ? json.ErrorException.ToString() : json.ErrorMessage),
                        LogMessageType.Error);
                }

                if (json.StatusCode == HttpStatusCode.OK)
                {
                    ResponseFuturesBingXMessage<OrderData> response = JsonConvert.DeserializeObject<ResponseFuturesBingXMessage<OrderData>>(json.Content);
                    if (response.code == "0")
                    {
                        return true;
                    }
                    else
                    {
                        OrderStateType state = GetOrderStatus(order);

                        if (state == OrderStateType.None)
                        {
                            SendLogMessage($"Order cancel error: code - {response.code} | message - {response.msg}", LogMessageType.Error);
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
                        SendLogMessage($"Http State Code: {json.StatusCode} - {json.Content}", LogMessageType.Error);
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
                SendLogMessage($"{exception.Message} {exception.StackTrace}", LogMessageType.Error);
            }
            return false;
        }

        public void ChangeOrderPrice(Order order, decimal newPrice)
        {

        }

        private void CreateOrderFail(Order order)
        {
            order.State = OrderStateType.Fail;

            MyOrderEvent?.Invoke(order);
        }

        private RateGate _getOpenOrdersRateGate = new RateGate(1, TimeSpan.FromMilliseconds(210)); // individual IP speed limit is 5 requests per 1 second

        public void GetAllActivOrders()
        {
            _generalRateGate3.WaitToProceed();
            _getOpenOrdersRateGate.WaitToProceed();

            try
            {
                RestClient client = new RestClient(_baseUrl);

                if (_myProxy != null)
                {
                    client.Proxy = _myProxy;
                }

                RestRequest request = new RestRequest("/openApi/swap/v2/trade/openOrders", Method.GET);

                string timeStamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
                string parameters = $"timestamp={timeStamp}";
                string sign = CalculateHmacSha256(parameters);

                request.AddParameter("timestamp", timeStamp);
                request.AddParameter("signature", sign);
                request.AddHeader("X-BX-APIKEY", _publicKey);

                IRestResponse json = client.Execute(request);

                // bug-0749: RestSharp не бросает сетевые/TLS-ошибки, они в ответе; без этой ветки отказ молча проглатывается
                if (json.ResponseStatus != ResponseStatus.Completed || json.ErrorException != null)
                {
                    SendLogMessage("GetAllActivOrders error. Url: " + request.Resource + ". ResponseStatus: "
                        + json.ResponseStatus + ". StatusCode: " + json.StatusCode + ". Error: "
                        + (json.ErrorException != null ? json.ErrorException.ToString() : json.ErrorMessage),
                        LogMessageType.Error);
                }

                if (json.StatusCode == HttpStatusCode.OK)
                {
                    ResponseFuturesBingXMessage<OpenOrdersData> response = JsonConvert.DeserializeObject<ResponseFuturesBingXMessage<OpenOrdersData>>(json.Content);
                    if (response.code == "0")
                    {
                        for (int i = 0; i < response.data.orders.Count; i++)
                        {
                            Order openOrder = new Order();

                            switch (response.data.orders[i].status)
                            {
                                case "FILLED":
                                    openOrder.State = OrderStateType.Done;
                                    break;
                                case "PARTIALLY_FILLED":
                                    openOrder.State = OrderStateType.Partial;
                                    break;
                                case "CANCELED":
                                    openOrder.State = OrderStateType.Cancel;
                                    break;
                                case "NEW":
                                    openOrder.State = OrderStateType.Active;
                                    break;
                                case "EXPIRED":
                                    openOrder.State = OrderStateType.Fail;
                                    break;
                                case "PENDING":
                                    openOrder.State = OrderStateType.Active;
                                    break;
                                default:
                                    openOrder.State = OrderStateType.None;
                                    break;
                            }

                            string numberUser = response.data.orders[i].clientOrderId;

                            if (numberUser != "")
                            {
                                openOrder.NumberUser = Convert.ToInt32(response.data.orders[i].clientOrderId);
                            }
                            openOrder.NumberMarket = response.data.orders[i].orderId.ToString();
                            openOrder.SecurityNameCode = response.data.orders[i].symbol;
                            openOrder.SecurityClassCode = response.data.orders[i].symbol.Split('-')[1];
                            openOrder.PortfolioNumber = "BingXFutures";
                            openOrder.Side = response.data.orders[i].side.Equals("BUY") ? Side.Buy : Side.Sell;
                            openOrder.Price = response.data.orders[i].price.Replace('.', ',').ToDecimal();
                            openOrder.Volume = response.data.orders[i].origQty.Replace('.', ',').ToDecimal();
                            openOrder.TimeCallBack = TimeManager.GetDateTimeFromTimeStamp(Convert.ToInt64(response.data.orders[i].time));
                            openOrder.TypeOrder = response.data.orders[i].type.Equals("MARKET") ? OrderPriceType.Market : OrderPriceType.Limit;
                            openOrder.ServerType = ServerType.BingXFutures;

                            MyOrderEvent?.Invoke(openOrder);
                        }
                    }
                    else
                    {
                        SendLogMessage($"Get open orders error: code - {response.code} | message - {response.msg}", LogMessageType.Error);
                    }
                }
                else
                {
                    SendLogMessage($"Http State Code: {json.StatusCode} - {json.Content}", LogMessageType.Error);
                }
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }
        }

        public OrderStateType GetOrderStatus(Order order)
        {
            OrderStateType state = GetOrderStatusBySecurity(order);

            GetMyTradesBySecurity(order);

            return state;
        }

        private RateGate _getMyTradesRateGate = new RateGate(1, TimeSpan.FromMilliseconds(210)); // individual IP speed limit is 5 requests per 1 second

        private void GetMyTradesBySecurity(Order order)
        {
            _generalRateGate2.WaitToProceed();
            _getMyTradesRateGate.WaitToProceed();

            try
            {
                RestClient client = new RestClient(_baseUrl);

                if (_myProxy != null)
                {
                    client.Proxy = _myProxy;
                }

                RestRequest request = new RestRequest("/openApi/swap/v2/trade/allFillOrders", Method.GET);

                string startTs = TimeManager.GetTimeStampMilliSecondsToDateTime(DateTime.Now.AddDays(-1)).ToString();
                string endTs = TimeManager.GetTimeStampMilliSecondsToDateTime(DateTime.Now.AddDays(1)).ToString();

                string timeStamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
                string parameters = $"timestamp={timeStamp}&orderId={order.NumberMarket}&tradingUnit=COIN&startTs={startTs}&endTs={endTs}";
                string sign = CalculateHmacSha256(parameters);

                request.AddParameter("timestamp", timeStamp);
                request.AddParameter("orderId", order.NumberMarket);
                request.AddParameter("tradingUnit", "COIN");
                request.AddParameter("startTs", startTs);
                request.AddParameter("endTs", endTs);
                request.AddParameter("signature", sign);
                request.AddHeader("X-BX-APIKEY", _publicKey);

                IRestResponse json = client.Execute(request);

                // bug-0749: RestSharp не бросает сетевые/TLS-ошибки, они в ответе; без этой ветки отказ молча проглатывается
                if (json.ResponseStatus != ResponseStatus.Completed || json.ErrorException != null)
                {
                    SendLogMessage("GetMyTradesBySecurity error. Url: " + request.Resource + ". ResponseStatus: "
                        + json.ResponseStatus + ". StatusCode: " + json.StatusCode + ". Error: "
                        + (json.ErrorException != null ? json.ErrorException.ToString() : json.ErrorMessage),
                        LogMessageType.Error);
                }

                if (json.StatusCode == HttpStatusCode.OK)
                {
                    ResponseFuturesBingXMessage<FillOrdersData> response = JsonConvert.DeserializeObject<ResponseFuturesBingXMessage<FillOrdersData>>(json.Content);

                    if (response.code == "0")
                    {
                        for (int i = 0; i < response.data.fill_orders.Count; i++)
                        {
                            if (response.data.fill_orders[i].orderId != order.NumberMarket)
                            {
                                continue;
                            }

                            MyTrade newTrade = new MyTrade();

                            newTrade.Time = Convert.ToDateTime(response.data.fill_orders[i].filledTime);
                            newTrade.SecurityNameCode = response.data.fill_orders[i].symbol;
                            newTrade.NumberOrderParent = response.data.fill_orders[i].orderId;
                            newTrade.Price = response.data.fill_orders[i].price.ToDecimal();
                            newTrade.NumberTrade = TimeManager.GetTimeStampMilliSecondsToDateTime(DateTime.Now).ToString();
                            newTrade.Side = response.data.fill_orders[i].side.Contains("BUY") ? Side.Buy : Side.Sell;
                            newTrade.Volume = response.data.fill_orders[i].volume.ToDecimal();

                            MyTradeEvent?.Invoke(newTrade);
                        }
                    }
                }
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }
        }

        private RateGate _getOrderStatusRateGate = new RateGate(1, TimeSpan.FromMilliseconds(210)); // individual IP speed limit is 5 requests per 1 second

        private OrderStateType GetOrderStatusBySecurity(Order order)
        {
            _generalRateGate2.WaitToProceed();
            _getOrderStatusRateGate.WaitToProceed();

            try
            {
                RestClient client = new RestClient(_baseUrl);

                if (_myProxy != null)
                {
                    client.Proxy = _myProxy;
                }

                RestRequest request = new RestRequest("/openApi/swap/v2/trade/order", Method.GET);

                string timeStamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
                string parameters = $"timestamp={timeStamp}&symbol={order.SecurityNameCode}&orderId={order.NumberMarket}&clientOrderID={order.NumberUser}";
                string sign = CalculateHmacSha256(parameters);

                request.AddParameter("timestamp", timeStamp);
                request.AddParameter("symbol", order.SecurityNameCode);
                request.AddParameter("orderId", order.NumberMarket);
                request.AddParameter("clientOrderID", order.NumberUser);
                request.AddParameter("signature", sign);
                request.AddHeader("X-BX-APIKEY", _publicKey);

                IRestResponse json = client.Execute(request);

                // bug-0749: RestSharp не бросает сетевые/TLS-ошибки, они в ответе; без этой ветки отказ молча проглатывается
                if (json.ResponseStatus != ResponseStatus.Completed || json.ErrorException != null)
                {
                    SendLogMessage("GetOrderStatusBySecurity error. Url: " + request.Resource + ". ResponseStatus: "
                        + json.ResponseStatus + ". StatusCode: " + json.StatusCode + ". Error: "
                        + (json.ErrorException != null ? json.ErrorException.ToString() : json.ErrorMessage),
                        LogMessageType.Error);
                }

                if (json.StatusCode == HttpStatusCode.OK)
                {
                    ResponseFuturesBingXMessage<OrderData> response = JsonConvert.DeserializeObject<ResponseFuturesBingXMessage<OrderData>>(json.Content);
                    if (response.code == "0")
                    {
                        Order openOrder = new Order();

                        switch (response.data.order.status)
                        {
                            case "FILLED":
                                openOrder.State = OrderStateType.Done;
                                break;
                            case "PARTIALLY_FILLED":
                                openOrder.State = OrderStateType.Partial;
                                break;
                            case "CANCELLED":
                                openOrder.State = OrderStateType.Cancel;
                                break;
                            case "NEW":
                                openOrder.State = OrderStateType.Active;
                                break;
                            case "EXPIRED":
                                openOrder.State = OrderStateType.Fail;
                                break;
                            case "PENDING":
                                openOrder.State = OrderStateType.Active;
                                break;
                            default:
                                openOrder.State = OrderStateType.None;
                                break;
                        }

                        string numberUser = response.data.order.clientOrderId;

                        if (numberUser != "")
                        {
                            openOrder.NumberUser = Convert.ToInt32(response.data.order.clientOrderId);
                        }
                        openOrder.NumberMarket = response.data.order.orderId.ToString();
                        openOrder.SecurityNameCode = response.data.order.symbol;
                        openOrder.SecurityClassCode = response.data.order.symbol.Split('-')[1];
                        openOrder.PortfolioNumber = "BingXFutures";
                        openOrder.Side = response.data.order.side.Equals("BUY") ? Side.Buy : Side.Sell;
                        openOrder.Price = response.data.order.price.Replace('.', ',').ToDecimal();
                        openOrder.Volume = response.data.order.origQty.Replace('.', ',').ToDecimal();
                        openOrder.TimeCallBack = TimeManager.GetDateTimeFromTimeStamp(Convert.ToInt64(response.data.order.time));
                        openOrder.TypeOrder = response.data.order.type.Equals("MARKET") ? OrderPriceType.Market : OrderPriceType.Limit;
                        openOrder.ServerType = ServerType.BingXFutures;

                        MyOrderEvent?.Invoke(openOrder);

                        return openOrder.State;
                    }
                    else
                    {
                        SendLogMessage($"Get order status error: code - {response.code} | message - {response.msg}", LogMessageType.Error);
                    }
                }
                else
                {
                    SendLogMessage($"Http State Code: {json.StatusCode} - {json.Content}", LogMessageType.Error);
                }
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }

            return OrderStateType.None;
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

        #region 11 Queries

        private const string _baseUrl = "https://open-api.bingx.com";

        private string CreateListenKey()
        {
            _generalRateGate2.WaitToProceed();

            try
            {
                string endpoint = "/openApi/user/auth/userDataStream";

                RestRequest request = new RestRequest(endpoint, Method.POST);
                request.AddHeader("X-BX-APIKEY", _publicKey);

                RestClient client = new RestClient(_baseUrl);

                if (_myProxy != null)
                {
                    client.Proxy = _myProxy;
                }

                IRestResponse response = client.Execute(request);

                // bug-0749: RestSharp не бросает сетевые/TLS-ошибки, они в ответе; без этой ветки отказ молча проглатывается
                if (response.ResponseStatus != ResponseStatus.Completed || response.ErrorException != null)
                {
                    SendLogMessage("CreateListenKey error. Url: " + request.Resource + ". ResponseStatus: "
                        + response.ResponseStatus + ". StatusCode: " + response.StatusCode + ". Error: "
                        + (response.ErrorException != null ? response.ErrorException.ToString() : response.ErrorMessage),
                        LogMessageType.Error);
                }

                ListenKeyBingXFutures responseStr = JsonConvert.DeserializeObject<ListenKeyBingXFutures>(response.Content);

                if (responseStr == null || string.IsNullOrEmpty(responseStr.listenKey))
                {
                    // Биржа вернула отказ либо пустое тело: пишем HTTP-причину, а не даём NRE на разыменовании (bug-0420)
                    string body = response.Content ?? "";
                    if (body.Length > 500) body = body.Substring(0, 500);
                    SendLogMessage($"CreateListenKey> Listen key not created. Http State Code: {response.StatusCode} | {body}", LogMessageType.Error);
                    return null;
                }

                _timeLastUpdateListenKey = DateTime.Now;

                return responseStr.listenKey;
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
                return null;
            }
        }

        private DateTime _timeLastUpdateListenKey = DateTime.MinValue;

        private RateGate _requestListenKeyRateGate = new RateGate(10, TimeSpan.FromSeconds(1)); // индивидуальный лимит скорости IP составляет 100 запросов в 10 секунд

        private void RequestListenKey()
        {
            _timeLastUpdateListenKey = DateTime.Now;

            while (true)
            {
                if (ServerStatus != ServerConnectStatus.Connect)
                {
                    Thread.Sleep(5000);
                    continue;
                }

                if (_timeLastUpdateListenKey.AddMinutes(30) > DateTime.Now)
                {   // sleep for 30 minutes
                    Thread.Sleep(10000);
                    continue;
                }

                try
                {
                    if (string.IsNullOrEmpty(_listenKey))
                    {
                        Thread.Sleep(5000);
                        continue;
                    }

                    _generalRateGate2.WaitToProceed();
                    _requestListenKeyRateGate.WaitToProceed();

                    string endpoint = "/openApi/user/auth/userDataStream";

                    RestClient client = new RestClient(_baseUrl);

                    if (_myProxy != null)
                    {
                        client.Proxy = _myProxy;
                    }

                    RestRequest request = new RestRequest(endpoint, Method.PUT);

                    request.AddQueryParameter("listenKey", _listenKey);

                    IRestResponse response = client.Execute(request);

                    // bug-0749: RestSharp не бросает сетевые/TLS-ошибки, они в ответе; без этой ветки отказ молча проглатывается
                    if (response.ResponseStatus != ResponseStatus.Completed || response.ErrorException != null)
                    {
                        SendLogMessage("RequestListenKey error. Url: " + request.Resource + ". ResponseStatus: "
                            + response.ResponseStatus + ". StatusCode: " + response.StatusCode + ". Error: "
                            + (response.ErrorException != null ? response.ErrorException.ToString() : response.ErrorMessage),
                            LogMessageType.Error);
                    }

                    _timeLastUpdateListenKey = DateTime.Now;
                }
                catch (Exception error)
                {
                    SendLogMessage("Request Listen Key Error: " + error.Message, LogMessageType.Error);
                }
            }
        }

        public void SetLeverage(Security security, decimal leverage) { }

        #endregion

        #region 12 Log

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

        private const string LogParkConnectorName = "BingXFutures";

        private static string BuildLogParkLine(string message, LogMessageType type, Exception error)
        {
            string line = "[LogPark] " + LogParkConnectorName + " | " + type + " | " + message + " | subscriber failure: " + error;
            return line.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ');
        }

        public event Action<string, LogMessageType> LogMessageEvent;

        #endregion

        #region 13 Helpers

        private string Decompress(byte[] data)
        {
            try
            {
                using (System.IO.MemoryStream compressedStream = new System.IO.MemoryStream(data))
                {
                    using (GZipStream decompressor = new GZipStream(compressedStream, CompressionMode.Decompress))
                    {
                        using (System.IO.MemoryStream resultStream = new System.IO.MemoryStream())
                        {
                            decompressor.CopyTo(resultStream);

                            return Encoding.UTF8.GetString(resultStream.ToArray());
                        }
                    }
                }
            }
            catch
            {
                SendLogMessage("Decompress error", LogMessageType.Error);
                return null;
            }
        }

        private string CalculateHmacSha256(string parametrs)
        {
            byte[] keyBytes = Encoding.UTF8.GetBytes(_secretKey);
            byte[] inputBytes = Encoding.UTF8.GetBytes(parametrs);
            using (HMACSHA256 hmac = new HMACSHA256(keyBytes))
            {
                byte[] hashBytes = hmac.ComputeHash(inputBytes);
                return BitConverter.ToString(hashBytes).Replace("-", "").ToLower();
            }
        }

        private string GenerateNewId()
        {
            return Guid.NewGuid().ToString();
        }

        #endregion
    }

    public class OpenInterestData
    {
        public string SecutityName { get; set; }
        public string OpenInterestValue { get; set; }
    }
}
