/*
 *Your rights to use the code are governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 *Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading;
using OsEngine.Entity;
using OsEngine.Language;
using OsEngine.Logging;
using OsEngine.Market.Servers.Binance.Futures.Entity;
using OsEngine.Market.Servers.Entity;
using RestSharp;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using OsEngine.Entity.WebSocketOsEngine;
using TradeResponse = OsEngine.Market.Servers.Binance.Spot.BinanceSpotEntity.TradeResponse;
using System.Net;
using System.Linq;


namespace OsEngine.Market.Servers.Binance.Futures
{
    public enum FuturesType
    {
        USDT,
        COIN
    }

    public class BinanceServerFutures : AServer
    {
        public BinanceServerFutures(int uniqueNumber)
        {
            ServerNum = uniqueNumber;

            BinanceServerFuturesRealization realization = new BinanceServerFuturesRealization();
            ServerRealization = realization;

            CreateParameterString(OsLocalization.Market.ServerParamPublicKey, "");
            CreateParameterPassword(OsLocalization.Market.ServerParameterSecretKey, "");
            CreateParameterEnum("Futures Type", "USDT-M", new List<string> { "USDT-M", "COIN-M" });
            CreateParameterBoolean("HedgeMode", false);
            ServerParameters[3].ValueChange += BinanceServerFutures_ValueChange;
            CreateParameterBoolean("Demo Account", false);
            CreateParameterBoolean("Extended Data", false);
            CreateParameterBoolean("Use Shared RateGate", false);

            ServerParameters[0].Comment = OsLocalization.Market.Label246;
            ServerParameters[1].Comment = OsLocalization.Market.Label247;
            ServerParameters[2].Comment = OsLocalization.Market.Label254;
            ServerParameters[3].Comment = OsLocalization.Market.Label250;
            ServerParameters[4].Comment = OsLocalization.Market.Label268;
            ServerParameters[5].Comment = OsLocalization.Market.Label270;
            ServerParameters[6].Comment = OsLocalization.Market.Label324;

        }

        private void BinanceServerFutures_ValueChange()
        {
            ((BinanceServerFuturesRealization)ServerRealization).HedgeMode = ((ServerParameterBool)ServerParameters[3]).Value;
        }
    }

    public class BinanceServerFuturesRealization : IServerRealization, IServerMarginInfo
    {
        #region 1 Constructor, Status, Connection

        public BinanceServerFuturesRealization()
        {
            ServerStatus = ServerConnectStatus.Disconnect;

            Thread worker1 = new Thread(PortfolioUpdater);
            worker1.Name = "BinanceFutThread_PortfolioUpdater";
            worker1.IsBackground = true;
            worker1.Start();

            Thread worker2 = new Thread(KeepaliveUserDataStream);
            worker2.Name = "BinanceFutThread_KeepaliveUserDataStream";
            worker2.IsBackground = true;
            worker2.Start();

            Thread worker3 = new Thread(ConverterPublicMessagesAll);
            worker3.Name = "BinanceFutThread_ConverterPublicMessages";
            worker3.IsBackground = true;
            worker3.Start();

            Thread worker4 = new Thread(ConverterUserData);
            worker4.Name = "BinanceFutThread_ConverterUserData";
            worker4.IsBackground = true;
            worker4.Start();

            Thread worker5 = new Thread(ThreadExtendedData);
            worker5.Name = "BinanceFutThread_ExtendedData";
            worker5.IsBackground = true;
            worker5.Start();

            Thread worker6 = new Thread(ConverterPublicMessagesMarketDepths);
            worker6.Name = "BinanceFutThread_MarketDepthParse";
            worker6.IsBackground = true;
            worker6.Start();
        }

        private WebProxy _myProxy;

        public void Connect(WebProxy proxy = null)
        {
            _disposed = false;
            _timeSynced = false;
            _clockDriftWarned = false;
            _syncRetryAfterTickMs = 0;

            _myProxy = proxy;
            ApiKey = ((ServerParameterString)ServerParameters[0]).Value;
            SecretKey = ((ServerParameterPassword)ServerParameters[1]).Value;
            HedgeMode = ((ServerParameterBool)ServerParameters[3]).Value;

            if (string.IsNullOrEmpty(ApiKey) ||
                string.IsNullOrEmpty(SecretKey))
            {
                SendLogMessage("Can`t run Binance Futures connector. No keys", LogMessageType.Error);
                return;
            }

            try
            {
                RestRequest requestRest = new RestRequest("/" + type_str_selector + "/v1/time", Method.GET);
                RestClient client = new RestClient(_baseUrl);

                if (_myProxy != null)
                {
                    client.Proxy = _myProxy;
                }

                IRestResponse response = client.Execute(requestRest);

                if (response.StatusCode != HttpStatusCode.OK)
                {
                    SendLogMessage("Can`t run Binance Futures connector. No internet connection", LogMessageType.Error);

                    if (ServerStatus != ServerConnectStatus.Disconnect)
                    {
                        ServerStatus = ServerConnectStatus.Disconnect;
                        DisconnectEvent?.Invoke();
                        return;
                    }
                }
            }
            catch
            {
                SendLogMessage("Can`t run Binance Futures connector. No internet connection", LogMessageType.Error);
                return;
            }

            if (((ServerParameterEnum)ServerParameters[2]).Value == "USDT-M")
            {
                _baseUrl = "https://fapi.binance.com";
                wss_point = "wss://fstream.binance.com/public";
                wss_point_market = "wss://fstream.binance.com/market";
                wss_point_private = "wss://fstream.binance.com/private";
                type_str_selector = "fapi";
            }
            else if (((ServerParameterEnum)ServerParameters[2]).Value == "COIN-M")
            {
                _baseUrl = "https://dapi.binance.com";
                wss_point = "wss://dstream.binance.com";
                type_str_selector = "dapi";
            }

            if (((ServerParameterBool)ServerParameters[4]).Value == true)
            {
                if (((ServerParameterEnum)ServerParameters[2]).Value == "USDT-M")
                {
                    _baseUrl = "https://testnet.binancefuture.com";
                    wss_point = "wss://stream.binancefuture.com";
                    type_str_selector = "fapi";
                }
                else if (((ServerParameterEnum)ServerParameters[2]).Value == "COIN-M")
                {
                    _baseUrl = "https://testnet.binancefuture.com";
                    wss_point = "wss://dstream.binancefuture.com";
                    type_str_selector = "dapi";
                }
            }

            if (((ServerParameterBool)ServerParameters[5]).Value == true)
            {
                _extendedMarketData = true;
            }
            else
            {
                _extendedMarketData = false;
            }

            // The signed time base is primed against the final base URL, after the parameters block may switch endpoints
            SyncServerTime("connect-probe");

            ActivateSockets();
            SetPositionMode();
        }

        public void Dispose()
        {
            _disposed = true;
            _timeSynced = false;

            if (ServerStatus != ServerConnectStatus.Disconnect)
            {
                ServerStatus = ServerConnectStatus.Disconnect;

                if (DisconnectEvent != null)
                {
                    DisconnectEvent();
                }
            }

            // bug-0792: связка «мутации _socketsArray + _subscribedSecurities» закрывается одним
            // прогоном под _subscriptionLock — писатели Subscribe/ActivateSockets сериализуются
            // с этим прогоном и со своим recheck _disposed. Порядок сохранён: сначала сокеты, потом Clear.
            lock (_subscriptionLock)
            {
                DisposeSockets();

                _subscribedSecurities.Clear();
            }

            lock (_securitiesPublishLock)
            {
                _securities = new List<Security>();
                _queuePrivateMessages = new ConcurrentQueue<BinanceUserMessage>();
                _queuePublicMessagesAll = new ConcurrentQueue<string>();
                _queuePublicMessagesMarketDepths = new ConcurrentQueue<string>();
            }
        }

        public ServerType ServerType
        {
            get { return ServerType.BinanceFutures; }
        }

        public ServerConnectStatus ServerStatus { get; set; }

        public DateTime ServerTime { get; set; }

        public event Action ConnectEvent;

        public event Action DisconnectEvent;

        public event Action ForceCheckOrdersAfterReconnectEvent { add { } remove { } }

        public bool IsCompletelyDeleted { get; set; }

        #endregion

        #region 2 Properties

        public List<IServerParameter> ServerParameters { get; set; }

        public string _baseUrl = "https://fapi.binance.com";

        public string wss_point = "wss://fstream.binance.com/public";

        public string wss_point_market = "wss://fstream.binance.com/market";

        public string wss_point_private = "wss://fstream.binance.com/private";

        public string type_str_selector = "fapi";

        public string ApiKey;

        public string SecretKey;

        private bool _extendedMarketData;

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

        public void SetPositionMode()
        {
            try
            {
                if (ServerStatus == ServerConnectStatus.Disconnect)
                {
                    return;
                }

                var rs = CreateQuery(Method.GET, "/" + type_str_selector + "/v1/positionSide/dual", new Dictionary<string, string>(), true);

                if (rs != null)
                {
                    var modeNow = JsonConvert.DeserializeAnonymousType(rs, new HedgeModeResponse());
                    if (modeNow.dualSidePosition != HedgeMode)
                    {
                        var param = new Dictionary<string, string>();
                        param.Add("dualSidePosition=", HedgeMode.ToString().ToLower());
                        CreateQuery(Method.POST, "/" + type_str_selector + "/v1/positionSide/dual", param, true);
                    }
                }
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);

            }
        }

        #endregion

        #region 3 Securities

        public void GetSecurities()
        {

            try
            {
                if (_disposed)
                {
                    return;
                }

                //Get All Margin Pairs (MARKET_DATA)
                //GET /sapi/v1/margin/allPairs

                string res = CreateQuery(Method.GET, "/" + type_str_selector + "/v1/exchangeInfo", null, false);

                if (string.IsNullOrEmpty(res))
                {
                    return;
                }

                SecurityResponse secResp = JsonConvert.DeserializeAnonymousType(res, new SecurityResponse());
                UpdateRateLimits(secResp);
                UpdatePairs(secResp);
            }
            catch (Exception ex)
            {
                try
                {
                    LogMessageEvent?.Invoke(ex.ToString(), LogMessageType.Error);
                }
                catch (Exception error)
                {
                    ServerMaster.SendNewLogMessage(BuildLogParkLine(ex.ToString(), LogMessageType.Error, error), LogMessageType.Error);
                }
            }
        }

        private List<Security> _securities = new List<Security>();

        // bug-0398: disposal-gate публикации реестра бумаг. Синхронный RestSharp-запрос в GetSecurities
        // не отменяем, поздний колбэк UpdatePairs не должен публиковаться поверх состоявшегося Dispose.
        // _securitiesPublishLock — листовой: под ним только повторный чек _disposed, OrderBy,
        // присваивание и рейз SecurityEvent; методы коннектора из-под него не вызываются.
        // Порядок владения _securitiesLoadLock (AServer) -> _securitiesPublishLock -> мерж-замок AServer
        // обратного ребра не имеет: Dispose и Connect loadLock не берут.
        // bug-0792: _subscriptionLock (подписочная связка) с publishLock не гнездится нигде:
        // в Dispose это последовательные секции (сначала связка, затем ротация реестра/очередей),
        // секции publishLock (_disposed, реестр, очереди, рейз) _subscriptionLock не берут.
        // Единственное ребро: _lockerStarter (AServer) -> _subscriptionLock; из-под
        // _subscriptionLock события коннектора не рейзятся, обратных порядков нет.
        private volatile bool _disposed;

        private readonly object _securitiesPublishLock = new object();

        private int _requestWeightLimitPerMinute = 2400;

        private void UpdateRateLimits(SecurityResponse response)
        {
            // реальный лимит REQUEST_WEIGHT приходит в exchangeInfo, не зашиваем его константой

            if (response == null
                || response.rateLimits == null)
            {
                return;
            }

            for (int i = 0; i < response.rateLimits.Count; i++)
            {
                Spot.BinanceSpotEntity.RateLimit limit = response.rateLimits[i];

                if (limit.rateLimitType == "REQUEST_WEIGHT"
                    && limit.interval == "MINUTE"
                    && limit.intervalNum == "1")
                {
                    int parsedLimit;

                    if (int.TryParse(limit.limit, out parsedLimit)
                        && parsedLimit > 0)
                    {
                        _requestWeightLimitPerMinute = parsedLimit;

                        SendLogMessage("Binance Futures: REQUEST_WEIGHT limit is " + parsedLimit + " per minute", LogMessageType.System);
                    }
                }
            }
        }

        private void UpdatePairs(SecurityResponse pairs)
        {
            // локальный список и переприсваивание при публикации: отказ или частичный разбор REST не обнуляют опубликованный реестр, переприсваивание атомарно для snapshot-читателя (GetSecurityClassCode)
            List<Security> local = new List<Security>();

            foreach (var sec in pairs.symbols)
            {
                string status = sec.status == null ? sec.contractStatus : sec.status.ToString();

                if (status != "TRADING"
                && status != "HALT"
                && status != "BREAK")
                {
                    continue;
                }

                Security security = new Security();
                security.Name = sec.symbol;
                security.NameFull = sec.symbol;
                security.NameClass = sec.quoteAsset;

                if (sec.contractType == "CURRENT_QUARTER"
                    || sec.contractType == "NEXT_QUARTER")
                {
                    security.NameFull = sec.symbol + "_" + sec.contractType;
                    security.NameClass = "DeliverableFutures";
                }

                security.NameId = sec.symbol + sec.quoteAsset;
                security.SecurityType = SecurityType.Futures;
                security.Exchange = ServerType.BinanceFutures.ToString();
                security.Lot = 1;
                security.PriceStep = sec.filters[0].tickSize.ToDecimal();
                security.PriceStepCost = security.PriceStep;

                security.PriceLimitLow = sec.filters[0].minPrice.ToDecimal();
                security.PriceLimitHigh = sec.filters[0].maxPrice.ToDecimal();

                if (security.PriceStep < 1)
                {
                    string prStep = security.PriceStep.ToString(CultureInfo.InvariantCulture);
                    security.Decimals = Convert.ToString(prStep).Split('.')[1].Split('1')[0].Length + 1;
                }
                else
                {
                    security.Decimals = 0;
                }

                if (sec.filters.Count > 1 &&
                    sec.filters[1] != null)
                {
                    if (sec.filters[1].minQty != null)
                    {
                        decimal minQty = sec.filters[1].minQty.ToDecimal();
                        string qtyInStr = minQty.ToStringWithNoEndZero().Replace(",", ".");
                        if (qtyInStr.Replace(",", ".").Split('.').Length > 1)
                        {
                            security.DecimalsVolume = qtyInStr.Replace(",", ".").Split('.')[1].Length;
                        }
                    }

                    if (sec.filters[1].stepSize != null)
                    {
                        security.VolumeStep = sec.filters[1].stepSize.ToDecimal();
                    }
                }

                if (sec.filters.Count > 5 &&
                    sec.filters[5] != null &&
                    sec.filters[5].notional != null)
                {
                    security.MinTradeAmount = sec.filters[5].notional.ToDecimal();
                }

                security.MinTradeAmountType = MinTradeAmountType.C_Currency;

                security.State = SecurityStateType.Activ;
                local.Add(security);
            }

            List<Security> secNonPerp = new List<Security>();

            for (int i = 0; i < local.Count; i++)
            {
                string[] str = local[i].Name.Split('_');

                if (str.Length > 1 &&
                    str[1] != "PERP")
                {
                    secNonPerp.Add(local[i]);
                }
            }

            //List<Security> securitiesHistorical = CreateHistoricalSecurities(secNonPerp);

            //_securities.AddRange(securitiesHistorical);

            // пустой ответ не публикуем: реестр и подписчики остаются на прошлом наборе
            if (local.Count == 0)
            {
                return;
            }

            lock (_securitiesPublishLock)
            {
                // bug-0398: повторный чек именно внутри publishLock — Dispose ставит _disposed
                // до входа в замок. Гейт закрывает публикацию после Dispose; остаток ABA булева
                // флага (in-flight ReloadSecurities + быстрый Dispose->Connect надзирателя) принят
                // как у Woo, закроется epoch-счётчиком сессии отдельной линией
                if (_disposed)
                {
                    return;
                }

                _securities = local.OrderBy(s => s.Name).ToList();

                SecurityEvent?.Invoke(_securities);
            }
        }

        private List<Security> CreateHistoricalSecurities(List<Security> securities)
        {
            List<Security> secHistorical = new List<Security>();

            for (int i = 0; i < securities.Count; i++)
            {
                if (secHistorical.Find(s => s.Name.Split('_')[0] == securities[i].Name.Split('_')[0]) != null)
                {
                    continue;
                }

                secHistorical.AddRange(GetHistoricalSecBySec(securities[i]));
            }

            return secHistorical;
        }

        private List<Security> GetHistoricalSecBySec(Security sec)
        {
            List<Security> secHistorical = new List<Security>();

            string name = sec.Name.Split('_')[0];

            secHistorical.Add(GetHistoryOneSecurity(name + "_201225", sec));
            secHistorical.Add(GetHistoryOneSecurity(name + "_210326", sec));
            secHistorical.Add(GetHistoryOneSecurity(name + "_210625", sec));
            secHistorical.Add(GetHistoryOneSecurity(name + "_210924", sec));
            secHistorical.Add(GetHistoryOneSecurity(name + "_211231", sec));
            secHistorical.Add(GetHistoryOneSecurity(name + "_220325", sec));
            secHistorical.Add(GetHistoryOneSecurity(name + "_220624", sec));

            return secHistorical;
        }

        private Security GetHistoryOneSecurity(string secName, Security sec)
        {
            Security security = new Security();
            security.Name = secName;
            security.NameFull = secName;
            security.NameClass = "FutHistory";
            security.Exchange = ServerType.BinanceFutures.ToString();
            security.NameId = secName;
            security.SecurityType = SecurityType.Futures;
            security.Lot = sec.Lot;
            security.PriceStep = sec.PriceStep;
            security.PriceStepCost = sec.PriceStepCost;

            security.PriceLimitLow = sec.PriceLimitLow;
            security.PriceLimitHigh = sec.PriceLimitHigh;

            security.Decimals = sec.Decimals;
            security.DecimalsVolume = sec.DecimalsVolume;

            security.State = SecurityStateType.Activ;

            return security;
        }

        public event Action<List<Security>> SecurityEvent;

        #endregion

        #region 4 Portfolios

        public void GetPortfolios()
        {
            AccountResponseFutures response = GetAccountInfo();

            if (response != null)
            {
                UpdatePortfolio(response, true);
            }
        }

        private void PortfolioUpdater()
        {
            while (true)
            {
                try
                {
                    Thread.Sleep(30000);

                    if (IsCompletelyDeleted == true)
                    {
                        return;
                    }

                    if (this.ServerStatus == ServerConnectStatus.Disconnect)
                    {
                        continue;
                    }

                    AccountResponseFutures resp = GetAccountInfo();

                    if (resp != null)
                    {
                        UpdatePortfolio(resp, false);
                    }
                }
                catch (Exception ex)
                {
                    SendLogMessage(ex.ToString(), LogMessageType.Error);
                }
            }
        }

        // Monitor is a dedicated object: a string literal is interned, so the
        // monitor would be shared across the whole process (bug-0735).
        private readonly object _getAccountLocker = new object();

        public AccountResponseFutures GetAccountInfo()
        {
            lock (_getAccountLocker)
            {
                try
                {
                    string res = null;

                    if (type_str_selector == "dapi")
                    {
                        res = CreateQuery(Method.GET, "/" + type_str_selector + "/v1/account", null, true);
                    }
                    else if (type_str_selector == "fapi")
                    {
                        res = CreateQuery(Method.GET, "/" + type_str_selector + "/v2/account", null, true);
                    }

                    if (res == null)
                    {
                        return null;
                    }

                    AccountResponseFutures resp = JsonConvert.DeserializeAnonymousType(res, new AccountResponseFutures());
                    return resp;
                }
                catch (Exception ex)
                {
                    SendLogMessage(ex.ToString(), LogMessageType.Error);
                    return null;
                }
            }
        }

        private List<Portfolio> _portfolios = new List<Portfolio>();

        private Dictionary<string, SecurityMarginInfo> _marginInfo = new Dictionary<string, SecurityMarginInfo>();

        public SecurityMarginInfo GetMarginInfo(string securityNameCode)
        {
            // the dictionary is replaced as a whole on every update, so readers need no lock
            Dictionary<string, SecurityMarginInfo> info = _marginInfo;

            if (securityNameCode != null
                && info.TryGetValue(securityNameCode, out SecurityMarginInfo result))
            {
                return result;
            }

            return null;
        }

        private void UpdateMarginInfo(List<PositionFutures> positions)
        {
            // leverage and isolated flag come with every account response, there is no need for an additional request
            if (positions == null)
            {
                return;
            }

            Dictionary<string, SecurityMarginInfo> info = new Dictionary<string, SecurityMarginInfo>();
            DateTime now = DateTime.UtcNow;

            for (int i = 0; i < positions.Count; i++)
            {
                PositionFutures position = positions[i];

                if (string.IsNullOrEmpty(position.symbol)
                    || string.IsNullOrEmpty(position.leverage)
                    || info.ContainsKey(position.symbol))
                {
                    continue;
                }

                // in Hedge mode a symbol has several entries (BOTH, LONG, SHORT) with the same settings
                SecurityMarginInfo item = new SecurityMarginInfo();
                item.SecurityNameCode = position.symbol;
                item.Leverage = position.leverage.ToDecimal();
                item.IsIsolated = string.Equals(position.isolated, "true", StringComparison.OrdinalIgnoreCase);
                item.TimeUpdate = now;
                info[position.symbol] = item;
            }

            if (info.Count > 0)
            {
                _marginInfo = info;
            }
        }

        private void UpdatePortfolio(AccountResponseFutures portfs, bool IsUpdateValueBegin)
        {
            try
            {
                UpdateMarginInfo(portfs.positions);

                Portfolio myPortfolio = _portfolios.Find(p => p.Number == "BinanceFutures");

                if (myPortfolio == null)
                {
                    Portfolio newPortf = new Portfolio();
                    newPortf.Number = "BinanceFutures";
                    newPortf.ValueBegin = 1;
                    newPortf.ValueCurrent = 1;
                    _portfolios.Add(newPortf);
                    myPortfolio = newPortf;
                }

                if (portfs.assets == null)
                {
                    return;
                }

                decimal positionInUSDT = 0;
                decimal sizeUSDT = 0;
                decimal resultPnL = 0;

                foreach (var onePortf in portfs.assets)
                {
                    PositionOnBoard newPortf = new PositionOnBoard();
                    newPortf.SecurityNameCode = onePortf.asset;
                    newPortf.ValueBegin =
                        onePortf.marginBalance.ToDecimal();
                    newPortf.ValueCurrent =
                        onePortf.marginBalance.ToDecimal();
                    newPortf.PortfolioName = "BinanceFutures";
                    newPortf.UnrealizedPnl =
                        onePortf.unrealizedProfit.ToDecimal();

                    newPortf.ValueBlocked = onePortf.initialMargin.ToDecimal() + onePortf.maintMargin.ToDecimal();

                    myPortfolio.SetNewPosition(newPortf);

                    if (((ServerParameterEnum)ServerParameters[2]).Value == "USDT-M")
                    {
                        if (onePortf.asset.Equals("USDT"))
                        {
                            sizeUSDT = onePortf.marginBalance.ToDecimal();
                        }
                        else if ((onePortf.asset.Equals("USDC")
                            || onePortf.asset.Equals("BTC")
                            || onePortf.asset.Equals("BNB")
                            || onePortf.asset.Equals("ETH"))
                            && onePortf.marginBalance.ToDecimal() != 0)
                        {
                            positionInUSDT += GetPriceSecurity(onePortf.asset + "USDT") * onePortf.marginBalance.ToDecimal();
                        }

                        resultPnL += onePortf.unrealizedProfit.ToDecimal();
                    }
                }

                foreach (var onePortf in portfs.positions)
                {
                    if (string.IsNullOrEmpty(onePortf.positionAmt))
                    {
                        continue;
                    }

                    PositionOnBoard newPortf = new PositionOnBoard();

                    string name = onePortf.symbol + "_" + onePortf.positionSide;

                    newPortf.SecurityNameCode = name;
                    newPortf.ValueBegin =
                        onePortf.positionAmt.ToDecimal();

                    newPortf.ValueCurrent =
                        onePortf.positionAmt.ToDecimal();

                    newPortf.PortfolioName = "BinanceFutures";

                    newPortf.UnrealizedPnl =
                        onePortf.unrealizedProfit.ToDecimal();

                    myPortfolio.SetNewPosition(newPortf);
                }

                if (((ServerParameterEnum)ServerParameters[2]).Value == "USDT-M")
                {
                    if (IsUpdateValueBegin)
                    {
                        myPortfolio.ValueBegin = Math.Round(sizeUSDT + positionInUSDT, 4);
                    }

                    myPortfolio.ValueCurrent = Math.Round(sizeUSDT + positionInUSDT, 4);
                    myPortfolio.UnrealizedPnl = resultPnL;

                    if (myPortfolio.ValueCurrent == 0)
                    {
                        myPortfolio.ValueCurrent = 1;
                        myPortfolio.ValueBegin = 1;
                    }
                }

                PortfolioEvent?.Invoke(_portfolios);
            }
            catch (Exception error)
            {
                SendLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private decimal GetPriceSecurity(string security)
        {
            try
            {
                string res = null;
                decimal price = 0;

                Dictionary<string, string> param = new Dictionary<string, string>();
                param.Add("symbol=", security);

                res = CreateQuery(Method.GET, "/fapi/v1/ticker/price", param, true);

                if (res == null
                    || res == "")
                {
                    return 0;
                }

                PriceTicker resp = JsonConvert.DeserializeAnonymousType(res, new PriceTicker());

                if (resp.price == null
                    || resp.symbol == null)
                {
                    return 0;
                }

                price = resp.price.ToDecimal();

                return price;
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);
            }

            return 0;
        }

        public event Action<List<Portfolio>> PortfolioEvent;

        #endregion

        #region 5 Data

        public PremiumIndex GetPremiumIndex(string symbol)
        {
            try
            {
                var res = CreateQuery(
                    Method.GET,
                    "/" + type_str_selector + "/v1/premiumIndex",
                    new Dictionary<string, string>() { { "symbol=", symbol } },
                    true);

                if (string.IsNullOrEmpty(res))
                {
                    return null;
                }

                PremiumIndex resp = JsonConvert.DeserializeAnonymousType(res, new PremiumIndex());
                return resp;
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);
                return null;
            }
        }

        public List<Candle> GetLastCandleHistory(Security security, TimeFrameBuilder timeFrameBuilder, int candleCount)
        {
            int tfTotalMinutes = (int)timeFrameBuilder.TimeFrameTimeSpan.TotalMinutes;
            DateTime endTime = DateTime.UtcNow;
            DateTime startTime = endTime.AddMinutes(-tfTotalMinutes * candleCount);

            return GetCandleDataToSecurityWithCount(security, timeFrameBuilder, startTime, endTime, startTime, candleCount);
        }

        public List<Candle> GetCandleDataToSecurity(Security security, TimeFrameBuilder timeFrameBuilder,
            DateTime startTime, DateTime endTime, DateTime actualTime)
        {
            return GetCandleDataToSecurityWithCount(security, timeFrameBuilder, startTime, endTime, actualTime, 0);
        }

        private List<Candle> GetCandleDataToSecurityWithCount(Security security, TimeFrameBuilder timeFrameBuilder,
            DateTime startTime, DateTime endTime, DateTime actualTime, int candleCount)
        {
            if (actualTime > endTime)
            {
                return null;
            }

            if (endTime > DateTime.Now - new TimeSpan(0, 0, 1, 0))
                endTime = DateTime.Now - new TimeSpan(0, 0, 1, 0);

            int interval = 1000 * (int)timeFrameBuilder.TimeFrameTimeSpan.TotalMinutes;

            int tfMinutes = (int)timeFrameBuilder.TimeFrameTimeSpan.TotalMinutes;

            List<Candle> candles = new List<Candle>();

            var startTimeStep = startTime;
            var endTimeStep = startTime;

            while (endTime > endTimeStep)
            {
                endTimeStep = endTimeStep + new TimeSpan(0, 0, interval, 0);

                DateTime realEndTime = endTimeStep;

                if (realEndTime > DateTime.Now - new TimeSpan(0, 0, (int)timeFrameBuilder.TimeFrameTimeSpan.TotalMinutes, 0))
                    realEndTime = DateTime.Now - new TimeSpan(0, 0, (int)timeFrameBuilder.TimeFrameTimeSpan.TotalMinutes, 0);

                // считаем limit по реальной потребности: вес klines 1-2 при limit < 500, 5 при limit <= 1000 против 10 при limit > 1000

                int chunkLimit = (int)((realEndTime - startTimeStep).TotalMinutes / tfMinutes) + 2;

                if (candleCount > 0)
                {
                    int remaining = candleCount - candles.Count + 2;

                    if (remaining < chunkLimit)
                    {
                        chunkLimit = remaining;
                    }
                }

                if (chunkLimit < 1)
                {
                    chunkLimit = 1;
                }

                if (chunkLimit > 1000)
                {
                    chunkLimit = 1000;
                }

                List<Candle> stepCandles = GetCandlesForTimes(security.Name, timeFrameBuilder.TimeFrameTimeSpan, startTimeStep, realEndTime, chunkLimit);

                if (stepCandles != null)
                {
                    if (stepCandles.Count == 1 &&
                        candles.Count > 1 &&
                        stepCandles[0].TimeStart == candles[candles.Count - 1].TimeStart)
                    {
                        break;
                    }

                    candles.AddRange(stepCandles);
                    endTimeStep = stepCandles[stepCandles.Count - 1].TimeStart;
                }

                startTimeStep = endTimeStep;

                if (endTime < endTimeStep)
                {
                    break;
                }

                if (startTimeStep > endTime)
                {
                    break;
                }

                Thread.Sleep(30);
            }

            if (candles.Count == 0)
            {
                return null;
            }

            for (int i = 0; i < candles.Count; i++)
            {
                if (candles[i].TimeStart > endTime)
                {
                    candles.RemoveAt(i);
                    i--;
                }
            }

            for (int i = 1; i < candles.Count; i++)
            {
                if (candles[i - 1].TimeStart == candles[i].TimeStart)
                {
                    candles.RemoveAt(i);
                    i--;
                }
            }

            return candles;
        }

        private List<Candle> GetCandlesForTimes(string nameSec, TimeSpan tf, DateTime timeStart, DateTime timeEnd, int limit)
        {
            DateTime yearBegin = new DateTime(1970, 1, 1);

            var timeStampStart = timeStart - yearBegin;
            var r = timeStampStart.TotalMilliseconds;
            string startTime = Convert.ToInt64(r).ToString();

            var timeStampEnd = timeEnd - yearBegin;
            var rEnd = timeStampEnd.TotalMilliseconds;
            string endTime = Convert.ToInt64(rEnd).ToString();


            string needTf = "";

            switch ((int)tf.TotalMinutes)
            {
                case 1:
                    needTf = "1m";
                    break;
                case 2:
                    needTf = "2m";
                    break;
                case 3:
                    needTf = "3m";
                    break;
                case 5:
                    needTf = "5m";
                    break;
                case 10:
                    needTf = "10m";
                    break;
                case 15:
                    needTf = "15m";
                    break;
                case 20:
                    needTf = "20m";
                    break;
                case 30:
                    needTf = "30m";
                    break;
                case 45:
                    needTf = "45m";
                    break;
                case 60:
                    needTf = "1h";
                    break;
                case 120:
                    needTf = "2h";
                    break;
                case 240:
                    needTf = "4h";
                    break;
                case 1440:
                    needTf = "1d";
                    break;
            }

            string endPoint = "" + type_str_selector + "/v1/klines";

            if (needTf != "2m" && needTf != "10m" && needTf != "20m" && needTf != "45m")
            {
                var param = new Dictionary<string, string>();
                param.Add("symbol=" + nameSec.ToUpper(), "&interval=" + needTf + "&startTime=" + startTime + "&endTime=" + endTime + "&limit=" + limit);

                string res = CreateQuery(Method.GET, endPoint, param, false);

                if (string.IsNullOrEmpty(res))
                {
                    return null;
                }

                var candles = _deserializeCandles(res);
                return candles;

            }
            else
            {
                // для составных таймфреймов limit умножаем на коэффициент базового ТФ

                int baseLimit2 = Math.Min(limit * 2, 1000);
                int baseLimit4 = Math.Min(limit * 4, 1000);
                int baseLimit3 = Math.Min(limit * 3, 1000);

                if (needTf == "2m")
                {
                    var param = new Dictionary<string, string>();
                    param.Add("symbol=" + nameSec.ToUpper(), "&interval=1m" + "&startTime=" + startTime + "&endTime=" + endTime + "&limit=" + baseLimit2);
                    var res = CreateQuery(Method.GET, endPoint, param, false);

                    if (string.IsNullOrEmpty(res))
                    {
                        return null;
                    }

                    var candles = _deserializeCandles(res);

                    var newCandles = BuildCandles(candles, 2, 1);
                    return newCandles;
                }
                else if (needTf == "10m")
                {
                    var param = new Dictionary<string, string>();
                    param.Add("symbol=" + nameSec.ToUpper(), "&interval=5m" + "&startTime=" + startTime + "&endTime=" + endTime + "&limit=" + baseLimit2);
                    var res = CreateQuery(Method.GET, endPoint, param, false);

                    if (string.IsNullOrEmpty(res))
                    {
                        return null;
                    }

                    var candles = _deserializeCandles(res);
                    var newCandles = BuildCandles(candles, 10, 5);
                    return newCandles;
                }
                else if (needTf == "20m")
                {
                    var param = new Dictionary<string, string>();
                    param.Add("symbol=" + nameSec.ToUpper(), "&interval=5m" + "&startTime=" + startTime + "&endTime=" + endTime + "&limit=" + baseLimit4);
                    var res = CreateQuery(Method.GET, endPoint, param, false);

                    if (string.IsNullOrEmpty(res))
                    {
                        return null;
                    }

                    var candles = _deserializeCandles(res);
                    var newCandles = BuildCandles(candles, 20, 5);
                    return newCandles;
                }
                else if (needTf == "45m")
                {
                    var param = new Dictionary<string, string>();
                    param.Add("symbol=" + nameSec.ToUpper(), "&interval=15m" + "&startTime=" + startTime + "&endTime=" + endTime + "&limit=" + baseLimit3);
                    var res = CreateQuery(Method.GET, endPoint, param, false);

                    if (string.IsNullOrEmpty(res))
                    {
                        return null;
                    }

                    var candles = _deserializeCandles(res);
                    var newCandles = BuildCandles(candles, 45, 15);
                    return newCandles;
                }
            }

            return null;
        }

        private readonly object _candleLocker = new object();

        private List<Candle> GetCandles(string nameSec, TimeSpan tf)
        {
            string needTf = "";

            switch ((int)tf.TotalMinutes)
            {
                case 1:
                    needTf = "1m";
                    break;
                case 2:
                    needTf = "2m";
                    break;
                case 3:
                    needTf = "3m";
                    break;
                case 5:
                    needTf = "5m";
                    break;
                case 10:
                    needTf = "10m";
                    break;
                case 15:
                    needTf = "15m";
                    break;
                case 20:
                    needTf = "20m";
                    break;
                case 30:
                    needTf = "30m";
                    break;
                case 45:
                    needTf = "45m";
                    break;
                case 60:
                    needTf = "1h";
                    break;
                case 120:
                    needTf = "2h";
                    break;
                case 240:
                    needTf = "4h";
                    break;
                case 1440:
                    needTf = "1d";
                    break;
            }

            string endPoint = "/" + type_str_selector + "/v1/klines";

            if (needTf != "2m" && needTf != "10m" && needTf != "20m" && needTf != "45m")
            {
                var param = new Dictionary<string, string>();
                param.Add("symbol=" + nameSec.ToUpper(), "&interval=" + needTf);

                var res = CreateQuery(Method.GET, endPoint, param, false);

                var candles = _deserializeCandles(res);
                return candles;

            }
            else
            {
                if (needTf == "2m")
                {
                    var param = new Dictionary<string, string>();
                    param.Add("symbol=" + nameSec.ToUpper(), "&interval=1m");
                    var res = CreateQuery(Method.GET, endPoint, param, false);
                    var candles = _deserializeCandles(res);

                    var newCandles = BuildCandles(candles, 2, 1);
                    return newCandles;
                }
                else if (needTf == "10m")
                {
                    var param = new Dictionary<string, string>();
                    param.Add("symbol=" + nameSec.ToUpper(), "&interval=5m");
                    var res = CreateQuery(Method.GET, endPoint, param, false);
                    var candles = _deserializeCandles(res);
                    var newCandles = BuildCandles(candles, 10, 5);
                    return newCandles;
                }
                else if (needTf == "20m")
                {
                    var param = new Dictionary<string, string>();
                    param.Add("symbol=" + nameSec.ToUpper(), "&interval=5m");
                    var res = CreateQuery(Method.GET, endPoint, param, false);
                    var candles = _deserializeCandles(res);
                    var newCandles = BuildCandles(candles, 20, 5);
                    return newCandles;
                }
                else if (needTf == "45m")
                {
                    var param = new Dictionary<string, string>();
                    param.Add("symbol=" + nameSec.ToUpper(), "&interval=15m");
                    var res = CreateQuery(Method.GET, endPoint, param, false);
                    var candles = _deserializeCandles(res);
                    var newCandles = BuildCandles(candles, 45, 15);
                    return newCandles;
                }
            }

            return null;
        }

        private List<Candle> _deserializeCandles(string jsonCandles)
        {
            try
            {
                lock (_candleLocker)
                {
                    if (jsonCandles == null ||
                        jsonCandles == "[]")
                        return null;

                    string res = jsonCandles.Trim(new char[] { '[', ']' });

                    if (string.IsNullOrEmpty(res) == true)
                    {
                        return null;
                    }

                    var res2 = res.Split(new char[] { ']' });

                    List<Candle> _candles = new List<Candle>();

                    Candle newCandle;

                    for (int i = 0; i < res2.Length; i++)
                    {
                        if (i != 0)
                        {
                            string upd = res2[i].Substring(2);
                            upd = upd.Replace("\"", "");
                            string[] param = upd.Split(',');

                            newCandle = new Candle();
                            newCandle.TimeStart = new DateTime(1970, 1, 1).AddMilliseconds(Convert.ToDouble(param[0]));
                            newCandle.Low = param[3].ToDecimal();
                            newCandle.High = param[2].ToDecimal();
                            newCandle.Open = param[1].ToDecimal();
                            newCandle.Close = param[4].ToDecimal();
                            newCandle.Volume = param[5].ToDecimal();
                            _candles.Add(newCandle);
                        }
                        else
                        {
                            string[] param = res2[i].Replace("\"", "").Split(',');

                            newCandle = new Candle();
                            newCandle.TimeStart = new DateTime(1970, 1, 1).AddMilliseconds(Convert.ToDouble(param[0]));
                            newCandle.Low = param[3].ToDecimal();
                            newCandle.High = param[2].ToDecimal();
                            newCandle.Open = param[1].ToDecimal();
                            newCandle.Close = param[4].ToDecimal();
                            newCandle.Volume = param[5].ToDecimal();

                            _candles.Add(newCandle);
                        }
                    }

                    return _candles;
                }
            }
            catch (Exception error)
            {
                SendLogMessage(error.ToString(), LogMessageType.Error);
                return null;
            }
        }

        private List<Candle> BuildCandles(List<Candle> oldCandles, int needTf, int oldTf)
        {
            if (oldCandles == null)
            {
                return null;
            }

            List<Candle> newCandles = new List<Candle>();

            int index = oldCandles.FindIndex(can => can.TimeStart.Minute % needTf == 0);

            int count = needTf / oldTf;

            int counter = 0;

            Candle newCandle = new Candle();

            for (int i = index; i < oldCandles.Count; i++)
            {
                counter++;

                if (counter == 1)
                {
                    newCandle = new Candle();
                    newCandle.Open = oldCandles[i].Open;
                    newCandle.TimeStart = oldCandles[i].TimeStart;
                    newCandle.Low = Decimal.MaxValue;
                }

                newCandle.High = oldCandles[i].High > newCandle.High
                    ? oldCandles[i].High
                    : newCandle.High;

                newCandle.Low = oldCandles[i].Low < newCandle.Low
                    ? oldCandles[i].Low
                    : newCandle.Low;

                newCandle.Volume += oldCandles[i].Volume;

                if (counter == count)
                {
                    newCandle.Close = oldCandles[i].Close;
                    newCandle.State = CandleState.Finished;
                    newCandles.Add(newCandle);
                    counter = 0;
                }

                if (i == oldCandles.Count - 1 && counter != count)
                {
                    newCandle.Close = oldCandles[i].Close;
                    newCandle.State = CandleState.None;
                    newCandles.Add(newCandle);
                }
            }

            for (int i = 1; newCandles != null && i < newCandles.Count; i++)
            {
                if (newCandles[i - 1].TimeStart == newCandles[i].TimeStart)
                {
                    newCandles.RemoveAt(i);
                    i--;
                }
            }

            return newCandles;
        }

        public List<Trade> GetTickDataToSecurity(Security security, DateTime startTime, DateTime endTime, DateTime lastDate)
        {
            if (lastDate > startTime ||
                startTime > endTime)
            {
                return null;
            }

            //endTime = endTime.AddDays(1);
            string markerDateTime = "";
            List<Trade> trades = new List<Trade>();
            DateTime startOver = startTime;

            if (endTime > DateTime.Now - new TimeSpan(0, 0, 1, 0))
            {
                endTime = DateTime.Now - new TimeSpan(0, 0, 1, 0);
            }

            while (true)
            {
                if (startOver >= endTime)
                {
                    break;
                }

                List<Trade> newTrades = GetTickHistoryToSecurity(security.Name, startOver);

                if (newTrades != null && newTrades.Count != 0)
                {
                    trades.AddRange(newTrades);
                }
                else
                {
                    startOver.AddDays(1);
                    break;
                }

                startOver = trades[trades.Count - 1].Time.AddMilliseconds(1);

                if (markerDateTime != startOver.ToShortDateString())
                {
                    if (startOver >= endTime)
                    {
                        break;
                    }
                    markerDateTime = startOver.ToShortDateString();
                    SendLogMessage(security.Name + " Binance Futures trades start loading: " + markerDateTime, LogMessageType.System);
                }
            }

            if (trades.Count == 0)
            {
                return null;
            }

            for (int i = 0; i < trades.Count; i++)
            {
                if (trades[i].Time >= endTime)
                {
                    trades.RemoveAt(i);
                    i--;
                }
            }

            for (int i = 1; i < trades.Count; i++)
            {
                if (trades[i - 1].Time == trades[i].Time)
                {
                    trades.RemoveAt(i);
                    i--;
                }
            }

            if (trades.Count == 0)
            {
                return null;
            }

            return trades;
        }

        private readonly object _lockerTrades = new object();

        private List<Trade> GetTickHistoryToSecurity(string security, DateTime startTime)
        {
            lock (_lockerTrades)
            {
                try
                {
                    Thread.Sleep(1000); // не убирать RateGate не помогает в CreateQuery

                    long from = TimeManager.GetTimeStampMilliSecondsToDateTime(startTime);

                    string timeStamp = TimeManager.GetUnixTimeStampMilliseconds().ToString();
                    Dictionary<string, string> param = new Dictionary<string, string>();

                    param.Add("symbol=" + security, "&limit=1000" + "&startTime=" + from);

                    string endPoint = "" + type_str_selector + "/v1/aggTrades";

                    var res2 = CreateQuery(Method.GET, endPoint, param, false);

                    if (string.IsNullOrEmpty(res2))
                    {
                        // null/пустое тело = отказ REST или пауза IP-бана, не «нет данных»: пустое тело Newtonsoft возвращает null без броска, и без гейта отказ молчал бы через null-воронку (BUG-0387)

                        SendLogMessage("Binance Futures: tick history request failed (see prior error or IP ban). Symbol/" + security + ", from: " + startTime, LogMessageType.Error);

                        return null;
                    }

                    AgregatedHistoryTrade[] tradeHistory = JsonConvert.DeserializeObject<AgregatedHistoryTrade[]>(res2);

                    var oldTrades = CreateTradesFromJson(security, tradeHistory);

                    return oldTrades;
                }
                catch (Exception error)
                {
                    SendLogMessage("Binance Futures: tick history parse error. Symbol/" + security + ", from: " + startTime + ". " + error.ToString(), LogMessageType.Error);

                    return null;
                }
            }
        }

        private List<Trade> CreateTradesFromJson(string secName, AgregatedHistoryTrade[] binTrades)
        {
            if (binTrades == null)
            {
                return null;
            }

            List<Trade> trades = new List<Trade>();

            foreach (var jtTrade in binTrades)
            {
                var trade = new Trade();

                trade.Time = new DateTime(1970, 1, 1).AddMilliseconds(Convert.ToDouble(jtTrade.T));
                trade.Price = jtTrade.P.ToDecimal();
                trade.MicroSeconds = 0;
                trade.Id = jtTrade.A.ToString();
                trade.Volume = Math.Abs(jtTrade.Q.ToDecimal());
                trade.SecurityNameCode = secName;

                if (!jtTrade.m)
                {
                    trade.Side = Side.Buy;
                    trade.Ask = 0;
                    trade.AsksVolume = 0;
                    trade.Bid = trade.Price;
                    trade.BidsVolume = trade.Volume;
                }
                else
                {
                    trade.Side = Side.Sell;
                    trade.Ask = trade.Price;
                    trade.AsksVolume = trade.Volume;
                    trade.Bid = 0;
                    trade.BidsVolume = 0;
                }

                trades.Add(trade);
            }

            return trades;
        }

        #endregion

        #region 6 WebSocket creation

        private string _listenKey = "";

        private string _lastRestError = "";

        private WebSocket _socketPrivateData;

        private Dictionary<string, WebSocket> _socketsArray = new Dictionary<string, WebSocket>();

        public void RenewListenKey()
        {
            try
            {
                // BUG-0345: keep the live key if renewal failed (keep-alive worker checks only for empty string)
                string renewedListenKey = CreateListenKey();
                if (!string.IsNullOrEmpty(renewedListenKey))
                {
                    _listenKey = renewedListenKey;
                }
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.Message, LogMessageType.Connect);
            }
        }

        private string CreateListenKey()
        {
            string createListenKeyUrl = String.Format("/{0}/v1/listenKey", type_str_selector);
            var createListenKeyResult = CreateQueryNoLock(Method.POST, createListenKeyUrl, null, false);
            if (string.IsNullOrEmpty(createListenKeyResult))
            {
                // BUG-0345: null here means the request failed and the failure is already logged; deserializing null throws ArgumentNullException
                return null;
            }
            ListenKey responseKey = JsonConvert.DeserializeAnonymousType(createListenKeyResult, new ListenKey());

            if (responseKey == null)
            {
                return null;
            }

            return responseKey.listenKey;
        }

        private void ActivateSockets()
        {
            try
            {
                _lastRestError = "";
                _listenKey = CreateListenKey();

                if (string.IsNullOrEmpty(_listenKey))
                {
                    // BUG-0345: report the real REST failure instead of opening the socket without a listenKey
                    SendLogMessage("Binance Futures: can not get listenKey. "
                        + (_lastRestError == "" ? "Server returned empty response." : _lastRestError),
                        LogMessageType.Connect);
                    return;
                }

                string urlStr = $"{wss_point_private}/ws?listenKey={_listenKey}&events=ORDER_TRADE_UPDATE/ACCOUNT_UPDATE";

                // bug-0792 (rework-20261130-009 стопер-1): порождённый сокет держим в локальной
                // переменной (канон движка «null через local») — DisposeSockets обнуляет
                // _socketPrivateData, и откат по полю в окне Connect->Dispose->recheck дал бы
                // NRE, глоток и сокет-зомби ровно в целевом окне
                WebSocket privateSocket = new WebSocket(urlStr);

                _socketPrivateData = privateSocket;

                if (_myProxy != null)
                {
                    privateSocket.SetProxy(_myProxy);
                }

                privateSocket.EmitOnPing = true;
                privateSocket.OnOpen += _socketClient_Opened;
                privateSocket.OnMessage += _socketClient_PrivateMessage;
                privateSocket.OnError += _socketClient_Error;
                privateSocket.OnClose += _socketClient_Closed;
                privateSocket.ConnectAsync();

                // bug-0792: recheck перед Add в связку — приватный сокет, созданный в окне против
                // Dispose, не должен остаться незакрытым в уже очищенном словаре. Откат по локальной:
                // закрывает именно порождение, независимо от состояния поля
                lock (_subscriptionLock)
                {
                    if (_disposed)
                    {
                        try
                        {
                            privateSocket.CloseAsync();
                        }
                        catch
                        {
                            // ignore
                        }

                        return;
                    }

                    _socketsArray.Add("userDataStream", privateSocket);
                }

            }
            catch (Exception exception)
            {
                SendLogMessage(exception.Message, LogMessageType.Connect);
            }
        }

        private void DisposeSockets()
        {
            try
            {
                if (_socketPrivateData != null)
                {
                    _socketPrivateData.OnOpen -= _socketClient_Opened;
                    _socketPrivateData.OnMessage -= _socketClient_PrivateMessage;
                    _socketPrivateData.OnError -= _socketClient_Error;
                    _socketPrivateData.OnClose -= _socketClient_Closed;
                }
            }
            catch
            {
                // ignore
            }

            _socketPrivateData = null;

            try
            {
                if (_socketsArray != null)
                {
                    foreach (var ws in _socketsArray)
                    {
                        ws.Value.OnMessage -= _socket_PublicMessage;
                        ws.Value.OnError -= _socketClient_Error;
                        ws.Value.OnClose -= _socketClient_Closed;

                        try
                        {
                            ws.Value.CloseAsync();
                        }
                        catch
                        {
                            // ignore
                        }
                    }
                }
            }
            catch
            {
                // ignore
            }

            try
            {
                if (_socketsArray != null)
                {
                    _socketsArray.Clear();
                }
            }
            catch
            {
                // ignore
            }
        }

        #endregion

        #region 7 WebSocket events

        private ConcurrentQueue<BinanceUserMessage> _queuePrivateMessages = new ConcurrentQueue<BinanceUserMessage>();

        private ConcurrentQueue<string> _queuePublicMessagesAll = new ConcurrentQueue<string>();

        private ConcurrentQueue<string> _queuePublicMessagesMarketDepths = new ConcurrentQueue<string>();

        private void _socketClient_Opened(object sender, EventArgs e)
        {
            if (ServerStatus != ServerConnectStatus.Connect)
            {
                SendLogMessage("Websockets activate. Connection status", LogMessageType.System);

                ServerStatus = ServerConnectStatus.Connect;

                if (ConnectEvent != null)
                {
                    ConnectEvent();
                }

                SetPositionMode();
            }
        }

        private void _socketClient_Closed(object sender, CloseEventArgs e)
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

        private void _socketClient_Error(object sender, ErrorEventArgs e)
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

        private void _socketClient_PrivateMessage(object sender, MessageEventArgs e)
        {
            if (ServerStatus == ServerConnectStatus.Disconnect)
            {
                return;
            }
            BinanceUserMessage message = new BinanceUserMessage();
            message.MessageStr = e.Data;
            _queuePrivateMessages.Enqueue(message);
        }

        private void _socket_PublicMessage(object sender, MessageEventArgs e)
        {
            if (ServerStatus == ServerConnectStatus.Disconnect)
            {
                return;
            }
            // BUG-0466: null/binary/пустая рамка — не данные. Тихий пропуск до Contains и enqueue
            // (у обёртки binary-кадры приходят с Data=null); по образцу guard 0448
            if (string.IsNullOrEmpty(e.Data)) { return; }
            if (e.Data.Contains("\"depthUpdate\""))
            {
                _queuePublicMessagesMarketDepths.Enqueue(e.Data);
            }
            else
            {
                _queuePublicMessagesAll.Enqueue(e.Data);
            }
        }

        #endregion

        #region 8 WebSocket check alive

        private void KeepaliveUserDataStream()
        {
            _timeStart = DateTime.Now;

            while (true)
            {
                try
                {
                    Thread.Sleep(10000);

                    if (IsCompletelyDeleted == true)
                    {
                        return;
                    }

                    if (_listenKey == "")
                    {
                        continue;
                    }

                    if (ServerStatus == ServerConnectStatus.Disconnect)
                    {
                        _timeStart = DateTime.Now;
                        continue;
                    }

                    if (_timeStart.AddMinutes(25) < DateTime.Now)
                    {
                        _timeStart = DateTime.Now;

                        CreateQueryNoLock(Method.PUT,
                            "/" + type_str_selector + "/v1/listenKey", new Dictionary<string, string>()
                                { { "listenKey=", _listenKey } }, false);

                    }
                }
                catch (Exception ex)
                {
                    SendLogMessage(ex.ToString(), LogMessageType.Error);
                    Thread.Sleep(5000);
                }
            }
        }

        private DateTime _timeStart;

        #endregion

        #region 9 Security subscribe

        private List<Security> _subscribedSecurities = new List<Security>();

        // bug-0792: гвардит связку подписочного состояния — _subscribedSecurities и мутации
        // _socketsArray — против Dispose (publishLock из PR 2369 закрывал только Clear/публикацию
        // реестра, писателей Subscribe — нет). Под замком только операции со списком/словарём и
        // recheck _disposed; сеть (new WebSocket, ConnectAsync, GetFunding*) вне секций. Исключение —
        // DisposeSockets в Dispose: CloseAsync не ждуший и событий коннектора не рейзит.
        private readonly object _subscriptionLock = new object();

        private RateGate _rateGateSubscribe = new RateGate(1, TimeSpan.FromMilliseconds(50));

        public void Subscribe(Security security)
        {
            _rateGateSubscribe.WaitToProceed();

            try
            {
                // bug-0792: гейт _disposed — Subscribe после состоявшегося Dispose не должен
                // «воскрешать» _subscribedSecurities мёртвыми записями (дедуп после реконнекта
                // тогда молча пропускает повторную подписку)
                if (_disposed
                    || ServerStatus == ServerConnectStatus.Disconnect)
                {
                    return;
                }

                lock (_subscriptionLock)
                {
                    for (int i = 0; i < _subscribedSecurities.Count; i++)
                    {
                        if (_subscribedSecurities[i].NameClass == security.NameClass
                            && _subscribedSecurities[i].Name == security.Name)
                        {
                            return;
                        }
                    }

                    _subscribedSecurities.Add(security);
                }

                string urlStrDepth = null;

                if (((ServerParameterBool)ServerParameters[14]).Value == false)
                {
                    urlStrDepth = wss_point + "/stream?streams="
                                 + security.Name.ToLower() + "@depth5"
                                 + "/" + security.Name.ToLower() + "@trade";

                }
                else
                {
                    urlStrDepth = wss_point + "/stream?streams="
                     + security.Name.ToLower() + "@depth20"
                     + "/" + security.Name.ToLower() + "@trade";
                }

                if (_extendedMarketData)
                {
                    string urlStrMarKet = wss_point_market + "/stream?streams=" + security.Name.ToLower() + "@markPrice" + "/" + security.Name.ToLower() + "@miniTicker";

                    WebSocket wsClientMarket = new WebSocket(urlStrMarKet);

                    if (_myProxy != null)
                    {
                        wsClientMarket.SetProxy(_myProxy);
                    }

                    wsClientMarket.EmitOnPing = true;
                    wsClientMarket.OnMessage += _socket_PublicMessage;
                    wsClientMarket.OnError += _socketClient_Error;
                    wsClientMarket.OnClose += _socketClient_Closed;
                    wsClientMarket.ConnectAsync();

                    // bug-0792: recheck перед Add в связку — если Dispose уже прогнал секцию
                    // сокетов, закрываем свой сокет и откатываем запись в списке
                    lock (_subscriptionLock)
                    {
                        if (_disposed)
                        {
                            _subscribedSecurities.Remove(security);

                            try
                            {
                                wsClientMarket.CloseAsync();
                            }
                            catch
                            {
                                // ignore
                            }

                            return;
                        }

                        _socketsArray.Add(security.Name + "_market", wsClientMarket);
                    }

                    GetFundingRate(security.Name);
                    GetFundingHistory(security.Name.ToLower());
                }

                WebSocket wsClientDepth = new WebSocket(urlStrDepth);

                if (_myProxy != null)
                {
                    wsClientDepth.SetProxy(_myProxy);
                }

                wsClientDepth.EmitOnPing = true;
                wsClientDepth.OnMessage += _socket_PublicMessage;
                wsClientDepth.OnError += _socketClient_Error;
                wsClientDepth.OnClose += _socketClient_Closed;
                wsClientDepth.ConnectAsync();

                // bug-0792: recheck перед Add в связку — сокет, созданный в окне против Dispose,
                // не должен попасть в уже очищенный словарь (иначе его не закроет никто)
                lock (_subscriptionLock)
                {
                    if (_disposed)
                    {
                        _subscribedSecurities.Remove(security);

                        try
                        {
                            wsClientDepth.CloseAsync();
                        }
                        catch
                        {
                            // ignore
                        }

                        return;
                    }

                    _socketsArray.Add(security.Name + "_depth20", wsClientDepth);
                }
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.Message, LogMessageType.Error);
            }
        }

        private void GetFundingRate(string security)
        {
            try
            {
                string res = CreateQuery(Method.GET, "/" + type_str_selector + "/v1/fundingInfo", null, true);

                if (string.IsNullOrEmpty(res))
                {
                    return;
                }

                List<FundingInfo> response = JsonConvert.DeserializeAnonymousType(res, new List<FundingInfo>());

                Funding data = new Funding();

                for (int i = 0; i < response.Count; i++)
                {
                    if (response[i].symbol == security)
                    {
                        data.SecurityNameCode = response[i].symbol;
                        data.MinFundingRate = response[i].adjustedFundingRateFloor.ToDecimal();
                        data.MaxFundingRate = response[i].adjustedFundingRateCap.ToDecimal();
                        int.TryParse(response[i].fundingIntervalHours, out data.FundingIntervalHours);

                        FundingUpdateEvent?.Invoke(data);

                        break;
                    }
                }
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
                Thread.Sleep(5000);
            }
        }

        private void GetFundingHistory(string security)
        {
            try
            {
                string res = CreateQuery(Method.GET, "/" + type_str_selector + "/v1/fundingRate", new Dictionary<string, string>() { { "symbol=", security } }, false);

                if (string.IsNullOrEmpty(res))
                {
                    return;
                }

                List<FundingHistory> response = JsonConvert.DeserializeAnonymousType(res, new List<FundingHistory>());

                if (response == null
                    || response.Count == 0)
                {
                    // пустой ответ = нет истории, [^1] на пустом списке бросал ArgumentOutOfRangeException
                    return;
                }

                Funding data = new Funding();

                data.SecurityNameCode = response[^1].symbol;
                data.PreviousFundingTime = TimeManager.GetDateTimeFromTimeStamp((long)response[^1].fundingTime.ToDecimal());

                FundingUpdateEvent?.Invoke(data);
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
                Thread.Sleep(5000);
            }
        }

        private List<OpenInterestData> _openInterest = new List<OpenInterestData>();

        // Guards _openInterest: written by ThreadExtendedData, read per trade by ConverterPublicMessagesAll
        private readonly object _openInterestLocker = new object();

        private DateTime _timeLastUpdateExtendedData = DateTime.Now;

        private void ThreadExtendedData()
        {
            while (true)
            {
                try
                {
                    if (ServerStatus == ServerConnectStatus.Disconnect)
                    {
                        Thread.Sleep(3000);
                    }

                    if (IsCompletelyDeleted == true)
                    {
                        return;
                    }

                    // bug-0792: Count читается под замком связки — писатель Subscribe и Dispose
                    // крутят список конкурентно с этим воркером
                    int subscribedCount;

                    lock (_subscriptionLock)
                    {
                        subscribedCount = _subscribedSecurities == null ? 0 : _subscribedSecurities.Count;
                    }

                    if (subscribedCount > 0
                    && _extendedMarketData)
                    {
                        if (_timeLastUpdateExtendedData.AddSeconds(20) < DateTime.Now)
                        {
                            GetOpenInterest();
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

        private void GetOpenInterest()
        {
            try
            {
                // bug-0792: снимок подписок под замком связки, сетевые запросы итерировать по
                // снимку без замка — замок над CreateQuery запрещён
                Security[] subscribedSnapshot;

                lock (_subscriptionLock)
                {
                    subscribedSnapshot = _subscribedSecurities.ToArray();
                }

                for (int i = 0; i < subscribedSnapshot.Length; i++)
                {
                    string res = CreateQuery(Method.GET, "/" + type_str_selector + "/v1/openInterest", new Dictionary<string, string>() { { "symbol=", subscribedSnapshot[i].Name } }, false);

                    if (string.IsNullOrEmpty(res))
                    {
                        // отказ по одному инструменту не обрывает батч по остальным подпискам
                        continue;
                    }

                    OpenInterestInfo response = JsonConvert.DeserializeAnonymousType(res, new OpenInterestInfo());

                    OpenInterestData openInterestData = new OpenInterestData();

                    openInterestData.SecutityName = response.symbol;

                    if (response.openInterest != null)
                    {
                        openInterestData.OpenInterestValue = response.openInterest;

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

        #region 10 WebSocket parsing the messages

        public void ConverterPublicMessagesAll()
        {
            while (true)
            {
                try
                {
                    if (_queuePublicMessagesAll.IsEmpty)
                    {
                        if (IsCompletelyDeleted == true)
                        {
                            return;
                        }
                        Thread.Sleep(1);
                    }
                    else
                    {
                        string mes;

                        if (_queuePublicMessagesAll.TryDequeue(out mes))
                        {
                            if (mes.Contains("\"e\":\"trade\""))
                            {
                                var quotes = JsonConvert.DeserializeAnonymousType(mes, new TradeResponse());

                                if (quotes.data.X.ToString() != "MARKET")
                                {//INSURANCE_FUND
                                    continue;
                                }

                                UpdateTrades(quotes);
                            }
                            else if (mes.Contains("\"e\":\"markPriceUpdate\"")) // funding
                            {
                                PublicMarketDataResponse<PublicMarketDataFunding> markPriceUpdate =
                                    JsonConvert.DeserializeAnonymousType(mes, new PublicMarketDataResponse<PublicMarketDataFunding>());
                                UpdateFunding(markPriceUpdate);
                            }
                            else if (mes.Contains("\"e\":\"24hrMiniTicker\"")) // 24hr rolling window mini-ticker statistics
                            {
                                PublicMarketDataResponse<PublicMarketDataVolume24h> markPriceUpdate =
                                    JsonConvert.DeserializeAnonymousType(mes, new PublicMarketDataResponse<PublicMarketDataVolume24h>());
                                UpdateVolume24h(markPriceUpdate);
                            }
                            else if (mes.Contains("error"))
                            {
                                SendLogMessage(mes, LogMessageType.Error);
                            }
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

        public void ConverterPublicMessagesMarketDepths()
        {
            while (true)
            {
                try
                {
                    if (_queuePublicMessagesMarketDepths.IsEmpty)
                    {
                        if (IsCompletelyDeleted == true)
                        {
                            return;
                        }
                        Thread.Sleep(1);
                    }
                    else
                    {
                        string mes;

                        if (_queuePublicMessagesMarketDepths.TryDequeue(out mes))
                        {
                            var quotes = JsonConvert.DeserializeAnonymousType(mes, new DepthResponseFutures());
                            UpdateMarketDepth(quotes);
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

        public void ConverterUserData()
        {
            while (true)
            {
                try
                {
                    if (_queuePrivateMessages.IsEmpty == true)
                    {
                        if (IsCompletelyDeleted == true)
                        {
                            return;
                        }
                        Thread.Sleep(1);
                    }
                    else
                    {
                        BinanceUserMessage messsage;

                        if (_queuePrivateMessages.TryDequeue(out messsage))
                        {
                            string mes = messsage.MessageStr;
                            // BUG-0448: null/пустая рамка — не данные. Тихий пропуск, по образцу guard в Spot (ClassifyUserDataFrame)
                            if (string.IsNullOrEmpty(mes)) { continue; }

                            if (mes.Contains("\"code\":")) // BUG-0422: key position, not bare substring ("c" may contain "code")
                            {
                                // если есть code ошибки, то пытаемся распарсить
                                ErrorMessage _err = new ErrorMessage();

                                try
                                {
                                    _err = JsonConvert.DeserializeAnonymousType(mes, new ErrorMessage());
                                }
                                catch
                                {
                                    // если не смогли распарсить, то просто покажем что пришло
                                    _err.code = 9999;
                                    _err.msg = mes;
                                }
                                SendLogMessage("ConverterUserData ERORR. Code: " + _err.code.ToString() + ", msg: " + _err.msg, LogMessageType.Error);
                            }

                            else if (mes.Contains("\"e\"" + ":" + "\"ORDER_TRADE_UPDATE\""))
                            {
                                UpdateMyOrderAndMyOrders(mes);
                            }
                            else if (mes.Contains("\"e\"" + ":" + "\"ACCOUNT_UPDATE\""))
                            {
                                var portfolios = JsonConvert.DeserializeAnonymousType(mes, new AccountResponseFuturesFromWebSocket());
                                UpdatePortfolio(portfolios);
                            }
                            else if (IsListenKeyExpiredEvent(mes))
                            {
                                RenewListenKey();
                            }
                            else
                            {

                            }

                            //ORDER_TRADE_UPDATE
                            // "{\"e\":\"ORDER_TRADE_UPDATE\",\"T\":1579688850841,\"E\":1579688850846,\"o\":{\"s\":\"BTCUSDT\",\"c\":\"1998\",\"S\":\"BUY\",\"o\":\"LIMIT\",\"f\":\"GTC\",\"q\":\"0.001\",\"p\":\"8671.86\",\"ap\":\"0.00000\",\"sp\":\"0.00\",\"x\":\"NEW\",\"X\":\"NEW\",\"i\":760799835,\"l\":\"0.000\",\"z\":\"0.000\",\"L\":\"0.00\",\"T\":1579688850841,\"t\":0,\"b\":\"0.00000\",\"a\":\"0.00000\",\"m\":false,\"R\":false,\"wt\":\"CONTRACT_PRICE\",\"ot\":\"LIMIT\"}}"

                            //ACCOUNT_UPDATE
                            //"{\"e\":\"ACCOUNT_UPDATE\",\"T\":1579688850841,\"E\":1579688850846,\"a\":{\"B\":[{\"a\":\"USDT\",\"wb\":\"29.88018817\",\"cw\":\"29.88018817\"},{\"a\":\"BNB\",\"wb\":\"0.00000000\",\"cw\":\"0.00000000\"}],\"P\":[{\"s\":\"BTCUSDT\",\"pa\":\"0.000\",\"ep\":\"0.00000\",\"cr\":\"-0.05040000\",\"up\":\"0.00000000\",\"mt\":\"cross\",\"iw\":\"0.00000000\"},{\"s\":\"ETHUSDT\",\"pa\":\"0.000\",\"ep\":\"0.00000\",\"cr\":\"0.00000000\",\"up\":\"0.00000000\",\"mt\":\"cross\",\"iw\":\"0.00000000\"},{\"s\":\"BCHUSDT\",\"pa\":\"0.000\",\"ep\":\"0.00000\",\"cr\":\"0.00000000\",\"up\":\"0.00000000\",\"mt\":\"cross\",\"iw\":\"0.00000000\"},{\"s\":\"XRPUSDT\",\"pa\":\"0.0\",\"ep\":\"0.00000\",\"cr\":\"0.00000000\",\"up\":\"0.000000\",\"mt\":\"cross\",\"iw\":\"0.00000000\"},{\"s\":\"EOSUSDT\",\"pa\":\"0.0\",\"ep\":\"0.0000\",\"cr\":\"0.00000000\",\"up\":\"0.00000\",\"mt\":\"cross\",\"iw\":\"0.00000000\"},{\"s\":\"LTCUSDT\",\"pa\":\"0.000\",\"ep\":\"0.00000\",\"cr\":\"0.00000000\",\"up\":\"0.00000000\",\"mt\":\"cross\",\"iw\":\"0.00000000\"},{\"s\":\"TRXUSDT\",\"pa\":\"0\",\"ep\":\"0.00000\",\"cr\":\"0.00000000\",\"up\":\"0.00000\",\"mt\":\"cross\",\"iw\":\"0.00000000\"},{\"s\":\"ETCUSDT\",\"pa\":\"0.00\",\"ep\":\"0.00000\",\"cr\":\"0.00000000\",\"up\":\"0.0000000\",\"mt\":\"cross\",\"iw\":\"0.00000000\"},{\"s\":\"LINKUSDT\",\"pa\":\"0.00\",\"ep\":\"0.00000\",\"cr\":\"0.00000000\",\"up\":\"0.0000000\",\"mt\":\"cross\",\"iw\":\"0.00000000\"},{\"s\":\"XLMUSDT\",\"pa\":\"0\",\"ep\":\"0.00000\",\"cr\":\"0.00000000\",\"up\":\"0.00000\",\"mt\":\"cross\",\"iw\":\"0.00000000\"}]}}"

                            //LISTEN_KEY_EXPIRED
                            //"{\"e\": \"listenKeyExpired\", \"E\": 1653994245400}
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

        private static bool IsListenKeyExpiredEvent(string userDataMsg)
        {
            const string EVENT_NAME_KEY = "e";
            const string LISTEN_KEY_EXPIRED_EVENT_NAME = "listenKeyExpired";

            try
            {
                JObject userDataMsgJSON = JObject.Parse(userDataMsg);

                if (userDataMsgJSON != null && userDataMsgJSON.Property(EVENT_NAME_KEY) != null)
                {
                    string eventName = userDataMsgJSON.Value<string>(EVENT_NAME_KEY);
                    return String.Equals(eventName, LISTEN_KEY_EXPIRED_EVENT_NAME, StringComparison.OrdinalIgnoreCase);
                }
                return false;
            }
            catch
            {
                return false;
            }
        }

        private void UpdatePortfolio(AccountResponseFuturesFromWebSocket portfs)
        {
            try
            {
                return;

                /*   if (portfs == null)
                   {
                       return;
                   }

                   if (_portfolios == null)
                   {
                       return;
                   }

                   Portfolio portfolio = null;

                   portfolio = _portfolios.Find(p => p.Number == "BinanceFutures");


                   if (portfolio == null)
                   {
                       return;
                   }

                   foreach (var onePortf in portfs.a.B)
                   {
                       if (onePortf == null ||
                           onePortf.a == null ||
                           onePortf.wb == null)
                       {
                           continue;
                       }

                       PositionOnBoard neeedPortf =
                           portfolio.GetPositionOnBoard().Find(p => p.SecurityNameCode == onePortf.a);

                       if (neeedPortf == null)
                       {
                           continue;
                       }

                       neeedPortf.ValueCurrent =
                           onePortf.wb.ToDecimal();
                   }

                   bool allPosesIsNull = true;

                   foreach (var onePortf in portfs.a.P)
                   {
                       if (onePortf == null ||
                           onePortf.s == null ||
                           onePortf.pa == null)
                       {
                           continue;
                       }

                       if (onePortf.ep.ToDecimal() == 0)
                       {
                           continue;
                       }

                       allPosesIsNull = false;

                       string name = onePortf.s;

                       if (onePortf.pa.ToDecimal() > 0)
                       {
                           name += "_LONG";
                       }
                       else
                       {
                           name += "_SHORT";
                       }

                       PositionOnBoard neeedPortf =
                           portfolio.GetPositionOnBoard().Find(p => p.SecurityNameCode == name);

                       if (neeedPortf == null)
                       {
                           PositionOnBoard newPositionOnBoard = new PositionOnBoard();
                           newPositionOnBoard.SecurityNameCode = name;
                           newPositionOnBoard.PortfolioName = portfolio.Number;
                           newPositionOnBoard.ValueBegin =
                               onePortf.pa.ToDecimal();
                           portfolio.SetNewPosition(newPositionOnBoard);
                           neeedPortf = newPositionOnBoard;
                       }

                       neeedPortf.ValueCurrent =
                           onePortf.pa.ToDecimal();
                   }

                   if (allPosesIsNull == true)
                   {
                       foreach (var onePortf in portfs.a.P)
                       {
                           if (onePortf == null ||
                               onePortf.s == null ||
                               onePortf.pa == null)
                           {
                               continue;
                           }

                           PositionOnBoard neeedPortf =
                               portfolio.GetPositionOnBoard().Find(p => p.SecurityNameCode == onePortf.s);

                           if (neeedPortf == null)
                           {
                               PositionOnBoard newPositionOnBoard = new PositionOnBoard();
                               newPositionOnBoard.SecurityNameCode = onePortf.s;
                               newPositionOnBoard.PortfolioName = portfolio.Number;
                               newPositionOnBoard.ValueBegin = 0;
                               portfolio.SetNewPosition(newPositionOnBoard);
                               neeedPortf = newPositionOnBoard;
                           }

                           neeedPortf.ValueCurrent = 0;
                           break;
                       }
                   }

                   if (PortfolioEvent != null)
                   {
                       PortfolioEvent(_portfolios);
                   }*/
            }
            catch (Exception error)
            {
                SendLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        // класс бумаги из реестра по символу. Snapshot + try/catch: UpdatePairs перестраивает реестр на reconnect, исключение отсюда = потеря WS-события
        private string GetSecurityClassCode(string symbol)
        {
            try
            {
                List<Security> list = _securities;

                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i].Name == symbol)
                    {
                        return list[i].NameClass;
                    }
                }
            }
            catch
            {
                // ignore
            }

            return null;
        }

        private void UpdateMyOrderAndMyOrders(string mes)
        {
            // если ошибки в ответе ордера
            OrderUpdResponse ord = new OrderUpdResponse();
            try
            {
                ord = JsonConvert.DeserializeAnonymousType(mes, new OrderUpdResponse());
            }
            catch (Exception)
            {
                SendLogMessage("error in order update:" + mes, LogMessageType.Error);
                return;
            }

            var order = ord.o;

            Int32 orderNumUser;

            try
            {
                orderNumUser = Convert.ToInt32(order.c.ToString().Replace("x-gnrPHWyE", ""));
            }
            catch (Exception)
            {
                orderNumUser = Convert.ToInt32(order.c.GetHashCode());
            }

            if (order.x == "NEW")
            {
                Order newOrder = new Order();
                newOrder.SecurityNameCode = order.s;
                newOrder.SecurityClassCode = GetSecurityClassCode(order.s);
                newOrder.TimeCallBack = new DateTime(1970, 1, 1).AddMilliseconds(Convert.ToDouble(ord.T));
                newOrder.NumberUser = orderNumUser;

                newOrder.NumberMarket = order.i.ToString();
                //newOrder.PortfolioNumber = order.PortfolioNumber; добавить в сервере
                newOrder.Side = order.S == "BUY" ? Side.Buy : Side.Sell;
                newOrder.State = OrderStateType.Active;
                newOrder.Volume = order.q.ToDecimal();
                newOrder.Price = order.p.ToDecimal();
                newOrder.ServerType = ServerType.BinanceFutures;
                newOrder.PortfolioNumber = "BinanceFutures";

                if (order.o == "MARKET")
                {
                    newOrder.TypeOrder = OrderPriceType.Market;
                }
                else
                {
                    newOrder.TypeOrder = OrderPriceType.Limit;
                }

                MyOrderEvent?.Invoke(newOrder);
            }
            else if (order.x == "CANCELED")
            {
                Order newOrder = new Order();
                newOrder.SecurityNameCode = order.s;
                newOrder.SecurityClassCode = GetSecurityClassCode(order.s);
                newOrder.TimeCallBack = new DateTime(1970, 1, 1).AddMilliseconds(Convert.ToDouble(ord.T));
                newOrder.TimeCancel = newOrder.TimeCallBack;
                newOrder.NumberUser = orderNumUser;
                newOrder.NumberMarket = order.i.ToString();
                newOrder.Side = order.S == "BUY" ? Side.Buy : Side.Sell;
                newOrder.State = OrderStateType.Cancel;
                newOrder.Volume = order.q.ToDecimal();
                newOrder.Price = order.p.ToDecimal();
                newOrder.ServerType = ServerType.BinanceFutures;
                newOrder.PortfolioNumber = "BinanceFutures";

                if (order.o == "MARKET")
                {
                    newOrder.TypeOrder = OrderPriceType.Market;
                }
                else
                {
                    newOrder.TypeOrder = OrderPriceType.Limit;
                }

                MyOrderEvent?.Invoke(newOrder);
            }
            else if (order.x == "REJECTED")
            {
                Order newOrder = new Order();
                newOrder.SecurityNameCode = order.s;
                newOrder.SecurityClassCode = GetSecurityClassCode(order.s);
                newOrder.TimeCallBack = new DateTime(1970, 1, 1).AddMilliseconds(Convert.ToDouble(ord.T));
                newOrder.NumberUser = orderNumUser;
                newOrder.NumberMarket = order.i.ToString();
                newOrder.Side = order.S == "BUY" ? Side.Buy : Side.Sell;
                newOrder.State = OrderStateType.Fail;
                newOrder.Volume = order.q.ToDecimal();
                newOrder.Price = order.p.ToDecimal();
                newOrder.ServerType = ServerType.BinanceFutures;
                newOrder.PortfolioNumber = "BinanceFutures";

                if (order.o == "MARKET")
                {
                    newOrder.TypeOrder = OrderPriceType.Market;
                }
                else
                {
                    newOrder.TypeOrder = OrderPriceType.Limit;
                }

                MyOrderEvent?.Invoke(newOrder);
            }
            else if (order.x == "TRADE")
            {

                MyTrade trade = new MyTrade();
                trade.Time = new DateTime(1970, 1, 1).AddMilliseconds(Convert.ToDouble(order.T));
                trade.NumberOrderParent = order.i;
                trade.NumberTrade = order.t;
                trade.Volume = order.l.ToDecimal();
                trade.Price = order.L.ToDecimal();
                trade.SecurityNameCode = order.s;
                trade.Side = order.S == "BUY" ? Side.Buy : Side.Sell;

                MyTradeEvent?.Invoke(trade);

                if (order.X == "FILLED"
                    || order.X == "PARTIALLY_FILLED")
                {
                    Order newOrder = new Order();
                    newOrder.SecurityNameCode = order.s;
                    newOrder.SecurityClassCode = GetSecurityClassCode(order.s);
                    newOrder.TimeCallBack = new DateTime(1970, 1, 1).AddMilliseconds(Convert.ToDouble(ord.T));
                    newOrder.NumberUser = orderNumUser;
                    newOrder.NumberMarket = order.i.ToString();
                    newOrder.Side = order.S == "BUY" ? Side.Buy : Side.Sell;
                    newOrder.State = OrderStateType.Done;
                    newOrder.Volume = order.q.ToDecimal();
                    newOrder.Price = trade.Price;
                    newOrder.ServerType = ServerType.BinanceFutures;
                    newOrder.PortfolioNumber = "BinanceFutures";

                    if (order.o == "MARKET")
                    {
                        newOrder.TypeOrder = OrderPriceType.Market;
                    }
                    else
                    {
                        newOrder.TypeOrder = OrderPriceType.Limit;
                    }

                    MyOrderEvent?.Invoke(newOrder);
                }
            }
            else if (order.x == "EXPIRED")
            {
                Order newOrder = new Order();
                newOrder.SecurityNameCode = order.s;
                newOrder.SecurityClassCode = GetSecurityClassCode(order.s);
                newOrder.TimeCallBack = new DateTime(1970, 1, 1).AddMilliseconds(Convert.ToDouble(ord.T));
                newOrder.TimeCancel = newOrder.TimeCallBack;
                newOrder.NumberUser = orderNumUser;
                newOrder.NumberMarket = order.i.ToString();
                newOrder.Side = order.S == "BUY" ? Side.Buy : Side.Sell;
                newOrder.State = OrderStateType.Cancel;
                newOrder.Volume = order.q.ToDecimal();
                newOrder.Price = order.p.ToDecimal();
                newOrder.ServerType = ServerType.BinanceFutures;
                newOrder.PortfolioNumber = "BinanceFutures";

                if (order.o == "MARKET")
                {
                    newOrder.TypeOrder = OrderPriceType.Market;
                }
                else
                {
                    newOrder.TypeOrder = OrderPriceType.Limit;
                }

                MyOrderEvent?.Invoke(newOrder);
            }
            else
            {
                SendLogMessage(order.x, LogMessageType.Error);
            }
        }

        private void UpdateTrades(TradeResponse trades)
        {
            if (trades.data == null)
            {
                return;
            }
            Trade trade = new Trade();
            trade.SecurityNameCode = trades.stream.ToString().ToUpper().Split('@')[0];

            if (trade.SecurityNameCode != trades.data.s)
            {
                return;
            }

            trade.Price =
                    trades.data.p.ToDecimal();
            trade.Id = trades.data.t.ToString();
            trade.Time = new DateTime(1970, 1, 1).AddMilliseconds(Convert.ToDouble(trades.data.T));
            trade.Volume =
                    trades.data.q.ToDecimal();
            trade.Side = trades.data.m == true ? Side.Sell : Side.Buy;

            if (_extendedMarketData)
            {
                trade.OpenInterest = GetOpenInterestValue(trade.SecurityNameCode);
            }

            NewTradesEvent?.Invoke(trade);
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

        private readonly object _depthLocker = new object();

        private void UpdateMarketDepth(DepthResponseFutures myDepth)
        {
            try
            {

                if (myDepth.data.a == null || myDepth.data.a.Count == 0 ||
                    myDepth.data.b == null || myDepth.data.b.Count == 0)
                {
                    return;
                }

                string secName = myDepth.stream.Split('@')[0].ToUpper();

                MarketDepth needDepth = new MarketDepth();
                needDepth.SecurityNameCode = secName;

                List<MarketDepthLevel> ascs = new List<MarketDepthLevel>();
                List<MarketDepthLevel> bids = new List<MarketDepthLevel>();

                for (int i = 0; i < myDepth.data.a.Count; i++)
                {
                    ascs.Add(new MarketDepthLevel()
                    {
                        Ask = myDepth.data.a[i][1].ToString().ToDouble(),
                        Price = myDepth.data.a[i][0].ToString().ToDouble()
                    });
                }

                for (int i = 0; i < myDepth.data.b.Count; i++)
                {
                    bids.Add(new MarketDepthLevel()
                    {
                        Bid = myDepth.data.b[i][1].ToString().ToDouble(),
                        Price = myDepth.data.b[i][0].ToString().ToDouble()
                    });
                }

                needDepth.Asks = ascs;
                needDepth.Bids = bids;

                needDepth.Time = new DateTime(1970, 1, 1).AddMilliseconds(myDepth.data.T.ToDouble());

                if (needDepth.Time == DateTime.MinValue)
                {
                    return;
                }

                if (needDepth.Time <= _lastTimeMd)
                {
                    needDepth.Time = _lastTimeMd.AddTicks(1);
                }

                _lastTimeMd = needDepth.Time;

                if (MarketDepthEvent != null)
                {
                    MarketDepthEvent(needDepth);
                }
            }
            catch (Exception error)
            {
                SendLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private DateTime _lastTimeMd = DateTime.MinValue;

        private void UpdateFunding(PublicMarketDataResponse<PublicMarketDataFunding> response)
        {
            try
            {
                Funding data = new Funding();

                PublicMarketDataFunding item = response.data;

                data.SecurityNameCode = item.s;
                data.CurrentValue = item.r.ToDecimal() * 100;
                data.NextFundingTime = TimeManager.GetDateTimeFromTimeStamp((long)item.T.ToDecimal());
                data.TimeUpdate = TimeManager.GetDateTimeFromTimeStamp((long)item.E.ToDecimal());

                FundingUpdateEvent?.Invoke(data);
            }
            catch (Exception error)
            {
                SendLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void UpdateVolume24h(PublicMarketDataResponse<PublicMarketDataVolume24h> response)
        {
            try
            {
                SecurityVolumes data = new SecurityVolumes();

                PublicMarketDataVolume24h item = response.data;

                data.SecurityNameCode = item.s;
                data.Volume24h = item.v.ToDecimal();
                data.Volume24hUSDT = item.q.ToDecimal();
                data.TimeUpdate = TimeManager.GetDateTimeFromTimeStamp((long)item.E.ToDecimal());

                Volume24hUpdateEvent?.Invoke(data);
            }
            catch (Exception error)
            {
                SendLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        public event Action<MarketDepth> MarketDepthEvent;

        public event Action<Trade> NewTradesEvent;

        public event Action<Order> MyOrderEvent;

        public event Action<MyTrade> MyTradeEvent;

        public event Action<OptionMarketDataForConnector> AdditionalMarketDataEvent { add { } remove { } }

        #endregion

        #region 11 Trade

        private object _lockOrder = new object();

        public void SendOrder(Order order)
        {
            try
            {
                if (ServerStatus == ServerConnectStatus.Disconnect)
                {
                    return;
                }

                Dictionary<string, string> param = new Dictionary<string, string>();

                param.Add("symbol=", order.SecurityNameCode.ToUpper());
                param.Add("&side=", order.Side == Side.Buy ? "BUY" : "SELL");
                if (HedgeMode)
                {
                    if (order.PositionConditionType == OrderPositionConditionType.Close)
                    {
                        param.Add("&positionSide=", order.Side == Side.Buy ? "SHORT" : "LONG");
                    }
                    else
                    {
                        param.Add("&positionSide=", order.Side == Side.Buy ? "LONG" : "SHORT");
                    }
                }
                param.Add("&type=", order.TypeOrder == OrderPriceType.Limit ? "LIMIT" : "MARKET");
                param.Add("&newClientOrderId=", "x-gnrPHWyE" + order.NumberUser.ToString());
                param.Add("&quantity=",
                    order.Volume.ToString(CultureInfo.InvariantCulture)
                        .Replace(CultureInfo.InvariantCulture.NumberFormat.NumberDecimalSeparator, "."));

                if (!HedgeMode && order.PositionConditionType == OrderPositionConditionType.Close)
                {
                    param.Add("&reduceOnly=", "false");
                    // param.Add("&closePosition=", "false");
                }

                if (order.TypeOrder == OrderPriceType.Limit)
                {
                    if (order.OrderTypeTime == OrderTypeTime.GTC)
                    {
                        param.Add("&timeInForce=", "GTC");
                    }
                    else
                    {
                        param.Add("&timeInForce=", "GTC");
                    }

                    param.Add("&price=", order.Price.ToString(CultureInfo.InvariantCulture)
                            .Replace(CultureInfo.InvariantCulture.NumberFormat.NumberDecimalSeparator, "."));
                }

                // A create POST killed in transit may still be accepted by the exchange; the flag marks that risk for this call
                _createLostAtMs = WallNowMs();
                Interlocked.Exchange(ref _createResponseLost, 1);

                var res = CreateQuery(Method.POST, "/" + type_str_selector + "/v1/order", param, true);

                if (res != null
                    && res.Contains("clientOrderId"))
                {
                    Interlocked.Exchange(ref _createResponseLost, 0);
                    OrderActionResponse orderResponse =
                    JsonConvert.DeserializeAnonymousType(res, new OrderActionResponse());

                    if (orderResponse.status == "NEW"
                        || orderResponse.status == "PARTIALLY_FILLED"
                        || orderResponse.status == "FILLED")
                    {
                        SendLogMessage(res, LogMessageType.Trade);
                    }
                    else
                    {
                        order.State = OrderStateType.Fail;

                        MyOrderEvent?.Invoke(order);
                    }
                }
                else
                {
                    if (Interlocked.Exchange(ref _createResponseLost, 0) == 1)
                    {
                        HandleLostCreateResponse(order, param);
                    }
                    else
                    {
                        order.State = OrderStateType.Fail;

                        MyOrderEvent?.Invoke(order);
                    }
                }
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        // A lost create response may still mean the exchange accepted the order; verify by the client id before failing.
        // The repeat reuses the same client id and runs only when a successful bounded lookup found nothing; a dead lookup fails closed.
        private void HandleLostCreateResponse(Order order, Dictionary<string, string> param)
        {
            Order recovered = null;

            // Margin keeps the lost order inside the window when local clock differs from exchange time.
            long recoveryStartMs = _createLostAtMs == 0 ? 0 : Math.Max(0, _createLostAtMs - 60000);

            try
            {
                bool lookupFailed;
                recovered = GetActualOrderQuery(order, recoveryStartMs, out lookupFailed);

                if (recovered == null && lookupFailed)
                {
                    // A dead lookup proves nothing; repeating POST could double the position, so Fail without guessing
                    SendLogMessage("Binance Futures: lost create recovery aborted, order lookup failed", LogMessageType.Error);
                    order.State = OrderStateType.Fail;
                    MyOrderEvent?.Invoke(order);
                    return;
                }

                if (recovered == null)
                {
                    CreateQuery(Method.POST, "/" + type_str_selector + "/v1/order", param, true);
                    recovered = GetActualOrderQuery(order, recoveryStartMs, out lookupFailed);

                    if (recovered == null && lookupFailed)
                    {
                        SendLogMessage("Binance Futures: lost create recovery repeat sent, verification lookup failed", LogMessageType.Error);
                    }
                }
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);
            }

            if (recovered != null)
            {
                order.NumberMarket = recovered.NumberMarket;
                order.State = recovered.State;
                MyOrderEvent?.Invoke(order);
                return;
            }

            order.State = OrderStateType.Fail;
            MyOrderEvent?.Invoke(order);
        }

        public bool CancelOrder(Order order)
        {
            lock (_lockOrder)
            {
                bool confirmed = false;

                try
                {
                    if (string.IsNullOrEmpty(order.NumberMarket))
                    {
                        Order onBoard = GetActualOrderQuery(order);

                        if (onBoard == null)
                        {
                            order.State = OrderStateType.Cancel;
                            SendLogMessage("When revoking an order, we didn't find it on the exchange. we think it's already been revoked.",
                                LogMessageType.Error);
                            MyOrderEvent?.Invoke(order);
                            return true;
                        }
                        else if (onBoard.State == OrderStateType.Cancel)
                        {
                            order.TimeCancel = onBoard.TimeCallBack;
                            order.State = OrderStateType.Cancel;
                            MyOrderEvent?.Invoke(order);
                            return true;
                        }
                        else if (onBoard.State == OrderStateType.Fail)
                        {
                            order.State = OrderStateType.Fail;

                            MyOrderEvent?.Invoke(order);
                            return true;
                        }

                        order.NumberMarket = onBoard.NumberMarket;
                        order = onBoard;
                    }

                    Dictionary<string, string> param = new Dictionary<string, string>();

                    param.Add("symbol=", order.SecurityNameCode.ToUpper());
                    param.Add("&orderId=", order.NumberMarket);

                    _lastRequestUnknownOrder = false;

                    string res = CreateQuery(Method.DELETE, "/" + type_str_selector + "/v1/order", param, true);

                    confirmed = EvaluateCancelResponse(order, res);

                }
                catch (Exception ex)
                {
                    SendLogMessage(ex.ToString(), LogMessageType.Error);
                }

                return confirmed;
            }
        }

        // Cancellation is confirmed only by an explicit CANCELED status in the DELETE response.
        private bool EvaluateCancelResponse(Order order, string res)
        {
            if (string.IsNullOrEmpty(res))
            {
                if (_lastRequestUnknownOrder)
                {
                    SendLogMessage("Binance Futures: cancel not confirmed, order " + order.NumberUser
                        + " reported unknown by the exchange", LogMessageType.Error);
                    return false;
                }

                SendLogMessage("Binance Futures: cancel response missing, order " + order.NumberUser
                    + " not confirmed", LogMessageType.Error);
                return false;
            }

            try
            {
                OrderActionResponse cancelResponse =
                    JsonConvert.DeserializeAnonymousType(res, new OrderActionResponse());

                if (cancelResponse != null && cancelResponse.status == "CANCELED")
                {
                    return true;
                }

                if (cancelResponse != null
                    && (cancelResponse.status == "FILLED" || cancelResponse.status == "PARTIALLY_FILLED"))
                {
                    order.State = cancelResponse.status == "FILLED" ? OrderStateType.Done : OrderStateType.Partial;
                    MyOrderEvent?.Invoke(order);
                    return false;
                }

                SendLogMessage("Binance Futures: cancel response status="
                    + (cancelResponse == null ? "unparsed" : cancelResponse.status)
                    + ", order " + order.NumberUser + " not confirmed", LogMessageType.Error);
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);
                SendLogMessage("Binance Futures: cancel response not parsed, order " + order.NumberUser
                    + " not confirmed", LogMessageType.Error);
            }

            return false;
        }

        public void ChangeOrderPrice(Order order, decimal newPrice)
        {
            return;
            /* if (string.IsNullOrEmpty(order.NumberMarket))
             {
                 SendLogMessage("Can`t change order price. Market Num order is null. "
                     + " SecName: " + order.SecurityNameCode
                     + " NumberUser: " + order.NumberUser
                     , LogMessageType.Error);
                 return;
             }

             var param = new Dictionary<string, string>();
             param.Add("orderId=", order.NumberMarket);
             param.Add("origClientOrderId=", order.NumberUser.ToString());
             param.Add("symbol=", order.SecurityNameCode.ToUpper());
             param.Add("side=", order.Side.ToString().ToUpper());
             param.Add("quantity=", order.Volume.ToString());
             param.Add("price=", newPrice.ToString());

             var res = CreateQuery(
                        Method.PUT,
                        "/" + type_str_selector + "/v1/order",
                        param,
                        true);

             if (res == null)
             {
                 return;
             }*/
        }

        public void CancelAllOrders()
        {
            try
            {
                List<Order> ordersOnBoard = GetAllActivOrdersArray(100);

                if (ordersOnBoard == null)
                {
                    return;
                }

                for (int i = 0; i < ordersOnBoard.Count; i++)
                {
                    CancelOrder(ordersOnBoard[i]);
                }
            }
            catch (Exception e)
            {
                SendLogMessage(e.ToString(), LogMessageType.Error);
            }
        }

        public void GetAllActivOrders()
        {
            List<Order> ordersOnBoard = GetAllActivOrdersArray(100);

            if (ordersOnBoard == null)
            {
                return;
            }

            for (int i = 0; i < ordersOnBoard.Count; i++)
            {
                MyOrderEvent?.Invoke(ordersOnBoard[i]);
            }
        }

        private List<Order> GetAllActivOrdersArray(int maxCountByCategory)
        {
            List<Order> ordersOpenAll = new List<Order>();

            List<Order> orders = new List<Order>();

            GetAllActivOrdersQuery(orders, 100);

            if (orders != null
                && orders.Count > 0)
            {
                ordersOpenAll.AddRange(orders);
            }

            return ordersOpenAll;
        }

        public void CancelAllOrdersToSecurity(Security security)
        {
            try
            {
                Dictionary<string, string> param = new Dictionary<string, string>();

                param.Add("symbol=", security.Name.ToUpper());

                CreateQuery(Method.DELETE, "/" + type_str_selector + "/v1/allOpenOrders", param, true);
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.Message, LogMessageType.Error);
            }
        }

        public OrderStateType GetOrderStatus(Order order)
        {
            Order myOrder = GetActualOrderQuery(order);

            if (myOrder == null)
            {
                return OrderStateType.None;
            }

            MyOrderEvent?.Invoke(myOrder);

            if (myOrder.State == OrderStateType.Done ||
                myOrder.State == OrderStateType.Partial)
            {
                List<MyTrade> myTrades = GetMyTradesByOrderQuery(myOrder);

                for (int i = 0; myTrades != null && i < myTrades.Count; i++)
                {
                    MyTradeEvent?.Invoke(myTrades[i]);
                }
            }
            return myOrder.State;
        }

        public List<MyTrade> GetMyTradesByOrderQuery(Order order)
        {
            try
            {
                var param = new Dictionary<string, string>();
                param.Add("symbol=", order.SecurityNameCode.ToUpper());

                var res = CreateQuery(
                           Method.GET,
                           "/" + type_str_selector + "/v1/userTrades",
                           param,
                           true);

                if (res == null)
                {
                    return null;
                }

                List<TradesResponseReserches> responseTrades =
                    JsonConvert.DeserializeAnonymousType(res, new List<TradesResponseReserches>());

                List<MyTrade> trades = new List<MyTrade>();

                for (int j = 0; j < responseTrades.Count; j++)
                {
                    if (order.NumberMarket == Convert.ToString(responseTrades[j].orderid))
                    {
                        TradesResponseReserches item = responseTrades[j];

                        MyTrade trade = new MyTrade();
                        trade.Time = new DateTime(1970, 1, 1).AddMilliseconds(Convert.ToDouble(item.time));
                        trade.NumberOrderParent = item.orderid.ToString();
                        trade.NumberTrade = item.id.ToString();
                        trade.Volume = item.qty.ToDecimal();
                        trade.Price = item.price.ToDecimal();
                        trade.SecurityNameCode = item.symbol;
                        trade.Side = item.side == "BUY" ? Side.Buy : Side.Sell;

                        trades.Add(trade);
                    }
                }

                return trades;
            }
            catch (Exception)
            {
                //ignore
            }
            return null;
        }

        private void GetAllActivOrdersQuery(List<Order> array, int maxCount)
        {
            try
            {
                string res = CreateQuery(Method.GET, "/" + type_str_selector + "/v1/openOrders", null, true);

                if (res == null
                    || res == "[]")
                {
                    return;
                }

                List<OrderOpenRestRespFut> respOrders = JsonConvert.DeserializeAnonymousType(res, new List<OrderOpenRestRespFut>());

                if (respOrders == null)
                {
                    return;
                }

                List<Order> orderOnBoard = new List<Order>();

                for (int i = 0; i < respOrders.Count; i++)
                {
                    OrderOpenRestRespFut orderOnBoardResp = respOrders[i];

                    Order newOrder = new Order();

                    newOrder.PortfolioNumber = "BinanceFutures";
                    newOrder.NumberMarket = orderOnBoardResp.orderId;

                    if (string.IsNullOrEmpty(orderOnBoardResp.clientOrderId) == false)
                    {
                        try
                        {
                            newOrder.NumberUser =
                                Convert.ToInt32(orderOnBoardResp.clientOrderId.Replace("x-gnrPHWyE", ""));
                        }
                        catch
                        {
                            // ignore
                        }
                    }

                    newOrder.Price = orderOnBoardResp.price.ToDecimal();
                    newOrder.Volume = orderOnBoardResp.origQty.ToDecimal();
                    newOrder.TypeOrder = OrderPriceType.Limit;
                    newOrder.State = OrderStateType.Active;

                    if (string.IsNullOrEmpty(orderOnBoardResp.executedQty) == false &&
                        orderOnBoardResp.executedQty != "0")
                    {
                        newOrder.VolumeExecute = orderOnBoardResp.executedQty.ToDecimal();
                        newOrder.State = OrderStateType.Partial;
                    }
                    newOrder.ServerType = ServerType.BinanceFutures;
                    newOrder.SecurityNameCode = orderOnBoardResp.symbol;
                    newOrder.SecurityClassCode = GetSecurityClassCode(orderOnBoardResp.symbol);
                    newOrder.TimeCreate = new DateTime(1970, 1, 1).AddMilliseconds(Convert.ToDouble(orderOnBoardResp.time));
                    newOrder.TimeCallBack = new DateTime(1970, 1, 1).AddMilliseconds(Convert.ToDouble(orderOnBoardResp.updateTime));

                    if (orderOnBoardResp.side == "BUY")
                    {
                        newOrder.Side = Side.Buy;
                    }
                    else
                    {
                        newOrder.Side = Side.Sell;
                    }

                    orderOnBoard.Add(newOrder);
                }

                if (orderOnBoard.Count > 0)
                {
                    array.AddRange(orderOnBoard);

                    if (array.Count > maxCount)
                    {
                        while (array.Count > maxCount)
                        {
                            array.RemoveAt(array.Count - 1);
                        }
                        return;
                    }
                    else if (array.Count < 40)
                    {
                        return;
                    }
                }
                else
                {
                    return;
                }

                return;
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.Message, LogMessageType.Error);
                return;
            }
        }

        private Order GetActualOrderQuery(Order oldOrder, long startTimeMs = 0)
        {
            bool lookupFailed;
            return GetActualOrderQuery(oldOrder, startTimeMs, out lookupFailed);
        }

        // lookupFailed separates an explicit "no such order" from a dead lookup; the lost create recovery must not repeat POST on a dead lookup
        private Order GetActualOrderQuery(Order oldOrder, long startTimeMs, out bool lookupFailed)
        {
            lookupFailed = false;

            try
            {
                string endPoint = "/" + type_str_selector + "/v1/allOrders";

                var param = new Dictionary<string, string>();
                param.Add("symbol=", oldOrder.SecurityNameCode.ToUpper());
                //param.Add("&recvWindow=" , "100");
                //param.Add("&limit=", GetNonce());

                if (((ServerParameterEnum)ServerParameters[2]).Value == "USDT-M")
                {
                    param.Add("&limit=", "500");
                }

                if (startTimeMs > 0)
                {
                    param.Add("&startTime=", startTimeMs.ToString());
                }

                //"symbol={symbol.ToUpper()}&recvWindow={recvWindow}"

                string res = CreateQuery(Method.GET, endPoint, param, true);

                if (string.IsNullOrEmpty(res))
                {
                    lookupFailed = true;
                    return null;
                }

                List<HistoryOrderReport> allOrders =
                    JsonConvert.DeserializeAnonymousType(res, new List<HistoryOrderReport>());

                if (allOrders == null)
                {
                    lookupFailed = true;
                    return null;
                }

                HistoryOrderReport orderOnBoard = null;

                for (int i = 0; allOrders != null && i < allOrders.Count; i++)
                {
                    if (allOrders[i] == null)
                    {
                        continue;
                    }

                    if (string.IsNullOrEmpty(allOrders[i].clientOrderId) == false)
                    {
                        try
                        {
                            if (allOrders[i].clientOrderId.Replace("x-gnrPHWyE", "") == oldOrder.NumberUser.ToString())
                            {
                                orderOnBoard = allOrders[i];
                                break;
                            }
                        }
                        catch
                        {
                            // ignore
                        }
                    }
                    else
                    {
                        continue;
                    }
                }

                if (orderOnBoard == null)
                {
                    return null;
                }

                Order newOrder = new Order();
                newOrder.NumberMarket = orderOnBoard.orderId;
                newOrder.NumberUser = oldOrder.NumberUser;
                newOrder.SecurityNameCode = oldOrder.SecurityNameCode;
                newOrder.SecurityClassCode = string.IsNullOrEmpty(oldOrder.SecurityClassCode)
                    ? GetSecurityClassCode(oldOrder.SecurityNameCode)
                    : oldOrder.SecurityClassCode;
                // newOrder.State = OrderStateType.Cancel;

                newOrder.Volume = oldOrder.Volume;
                newOrder.VolumeExecute = oldOrder.VolumeExecute;
                newOrder.Price = oldOrder.Price;
                newOrder.TypeOrder = oldOrder.TypeOrder;

                newOrder.TimeCreate = new DateTime(1970, 1, 1).AddMilliseconds(Convert.ToDouble(orderOnBoard.time));
                newOrder.TimeCallBack = new DateTime(1970, 1, 1).AddMilliseconds(Convert.ToDouble(orderOnBoard.updateTime));

                newOrder.ServerType = ServerType.BinanceFutures;
                newOrder.PortfolioNumber = oldOrder.PortfolioNumber;

                newOrder.Side = oldOrder.Side;

                if (orderOnBoard.status == "NEW" ||
                    orderOnBoard.status == "PARTIALLY_FILLED")
                { // order is active. Do nothing
                    newOrder.State = OrderStateType.Active;
                }
                else if (orderOnBoard.status == "FILLED")
                {
                    newOrder.State = OrderStateType.Done;
                }
                else
                {
                    newOrder.State = OrderStateType.Cancel;
                    newOrder.TimeCancel = newOrder.TimeCallBack;
                }

                return newOrder;
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.Message, LogMessageType.Error);
                lookupFailed = true;
                return null;
            }
        }

        public List<Order> GetActiveOrders(int startIndex, int count)
        {
            int countToMethod = startIndex + count;

            List<Order> result = GetAllActivOrdersArray(countToMethod);

            List<Order> resultExit = new List<Order>();

            if (result != null
                && startIndex < result.Count)
            {
                if (startIndex + count < result.Count)
                {
                    resultExit = result.GetRange(startIndex, count);
                }
                else
                {
                    resultExit = result.GetRange(startIndex, result.Count - startIndex);
                }
            }

            return resultExit;
        }

        public List<Order> GetHistoricalOrders(int startIndex, int count)
        {
            return null;
        }

        #endregion

        #region 12 Queries

        private readonly object _queryHttpLocker = new object();

        RateGate _rateGate = new RateGate(1, TimeSpan.FromMilliseconds(100));

        private static readonly RateGate _sharedRateGate = new RateGate(1, TimeSpan.FromMilliseconds(100));

        private RateGate GetRateGate()
        {
            return ((ServerParameterBool)ServerParameters[6]).Value ? _sharedRateGate : _rateGate;
        }

        private RestClient _restClient;

        private string _restClientBaseUrl;

        private DateTime _ipBannedUntil = DateTime.MinValue;

        private int _lastUsedWeight = 0;

        private DateTime _lastUsedWeightTime = DateTime.MinValue;

        private bool IsIpBanned()
        {
            return DateTime.UtcNow < _ipBannedUntil;
        }

        private void UpdateUsedWeight(IRestResponse response)
        {
            // Binance присылает текущий расход лимита в заголовке X-MBX-USED-WEIGHT-1M

            for (int i = 0; i < response.Headers.Count; i++)
            {
                if (response.Headers[i].Name == "X-MBX-USED-WEIGHT-1M")
                {
                    int weight;

                    if (int.TryParse(Convert.ToString(response.Headers[i].Value), out weight))
                    {
                        _lastUsedWeight = weight;
                        _lastUsedWeightTime = DateTime.UtcNow;
                    }

                    return;
                }
            }
        }

        private void WaitIfWeightNearLimit()
        {
            // жёсткий лимит Binance Futures приходит из exchangeInfo, тормозим заранее от 75%
            // вес в скользящем окне Binance живёт полные 60 секунд: затухание не считаем,
            // иначе недооцениваем окно и долетаем до 429

            if (_lastUsedWeightTime == DateTime.MinValue)
            {
                return;
            }

            double secondsPassed = (DateTime.UtcNow - _lastUsedWeightTime).TotalSeconds;

            if (secondsPassed >= 60)
            {
                return;
            }

            double softLimit = _requestWeightLimitPerMinute * 0.75;

            if (_lastUsedWeight <= softLimit)
            {
                return;
            }

            // ждём до гарантированной очистки окна: запросы под lock'ом, новых ответов не будет

            Thread.Sleep(TimeSpan.FromSeconds(60 - secondsPassed));
        }

        private void TryRegisterIpBan(string response)
        {
            // формат сообщения: "Way too many requests; IP(1.2.3.4) banned until 1786092758447. Please use the websocket..."

            if (string.IsNullOrEmpty(response))
            {
                return;
            }

            int bannedIndex = response.IndexOf("banned until ", StringComparison.Ordinal);

            if (bannedIndex < 0)
            {
                return;
            }

            int start = bannedIndex + "banned until ".Length;
            int end = start;

            while (end < response.Length && char.IsDigit(response[end]))
            {
                end++;
            }

            long banMs;

            if (end == start
                || long.TryParse(response.Substring(start, end - start), out banMs) == false)
            {
                return;
            }

            DateTime banUntil = new DateTime(1970, 1, 1).AddMilliseconds(banMs);

            if (banUntil > _ipBannedUntil)
            {
                _ipBannedUntil = banUntil;

                SendLogMessage("Binance Futures: IP banned until " + _ipBannedUntil.ToString("yyyy.MM.dd HH:mm:ss")
                    + " UTC. REST requests are paused until that time.", LogMessageType.System);
            }
        }

        public string CreateQuery(Method method, string endpoint, Dictionary<string, string> param = null, bool auth = false)
        {
            if (IsIpBanned())
            {
                return null;
            }

            try
            {
                lock (_queryHttpLocker)
                {
                    GetRateGate().WaitToProceed();
                    WaitIfWeightNearLimit();
                    return PerformHttpRequest(method, endpoint, param, auth);
                }
            }
            catch (Exception ex)
            {
                if (ex.Message == "The operation of cancel all open order is done.")
                {
                    return null;
                }

                return HandleHttpRequestException(ex);
            }
        }

        public string CreateQueryNoLock(Method method, string endpoint, Dictionary<string, string> param = null, bool auth = false)
        {
            if (IsIpBanned())
            {
                return null;
            }

            try
            {
                return PerformHttpRequest(method, endpoint, param, auth);
            }
            catch (Exception ex)
            {
                return HandleHttpRequestException(ex);
            }
        }

        private string PerformHttpRequest(Method method, string endpoint, Dictionary<string, string> param = null, bool auth = false)
        {
            string fullUrl = "";

            if (param != null)
            {
                fullUrl += "?";

                foreach (var onePar in param)
                {
                    fullUrl += onePar.Key + onePar.Value;
                }
            }

            if (auth)
            {
                string message = "";

                string timeStamp = GetNonce();

                // Last signed request context feeds the timestamp-rejection classifier
                _lastSignedTimestampMs = long.Parse(timeStamp);
                _lastSignedStampTickMs = Environment.TickCount64;
                _lastSignedEndpoint = endpoint;

                message += "timestamp=" + timeStamp;

                if (fullUrl == "")
                {
                    fullUrl = "?timestamp=" + timeStamp + "&signature=" + CreateSignature(message);
                }
                else
                {
                    message = fullUrl + "&timestamp=" + timeStamp;
                    fullUrl += "&timestamp=" + timeStamp + "&signature=" + CreateSignature(message.Trim('?'));
                }
            }

            var request = new RestRequest(endpoint + fullUrl, method);
            request.AddHeader("X-MBX-APIKEY", ApiKey);

            string baseUrl = _baseUrl;

            // один RestClient на базовый адрес: keep-alive, без нового TLS-handshake на каждый запрос

            if (_restClient == null
                || _restClientBaseUrl != baseUrl
                || _restClient.Proxy != _myProxy)
            {
                _restClient = new RestClient(baseUrl);
                _restClientBaseUrl = baseUrl;

                if (_myProxy != null)
                {
                    _restClient.Proxy = _myProxy;
                }
            }

            _lastExecStartMs = Environment.TickCount64;
            IRestResponse restResponse = _restClient.Execute(request);
            _lastExecRttMs = Environment.TickCount64 - _lastExecStartMs;

            // RestSharp не бросает при сетевом сбое: причина только в ErrorException, Content при этом "" — без проверки отказ уходит коллеру молчаливым пустым успехом

            if (restResponse.ErrorException != null)
            {
                throw new Exception(endpoint + ". Network error: " + restResponse.ErrorException.GetType().Name + ": " + restResponse.ErrorException.Message, restResponse.ErrorException);
            }

            UpdateUsedWeight(restResponse);

            var response = restResponse.Content;

            if (restResponse.StatusCode == (HttpStatusCode)429)
            {
                // превышен лимит без бана: ждём Retry-After, чтобы не получить 418

                DateTime pauseUntil = DateTime.UtcNow.AddSeconds(10);

                for (int i = 0; i < restResponse.Headers.Count; i++)
                {
                    if (restResponse.Headers[i].Name == "Retry-After")
                    {
                        int retrySeconds;

                        if (int.TryParse(Convert.ToString(restResponse.Headers[i].Value), out retrySeconds))
                        {
                            pauseUntil = DateTime.UtcNow.AddSeconds(retrySeconds);
                        }
                    }
                }

                if (pauseUntil > _ipBannedUntil)
                {
                    _ipBannedUntil = pauseUntil;

                    SendLogMessage("Binance Futures: 429 Too Many Requests. REST requests are paused until "
                        + pauseUntil.ToString("yyyy.MM.dd HH:mm:ss") + " UTC", LogMessageType.System);
                }
            }

            if (response.StartsWith("<!DOCTYPE"))
            {
                throw new Exception(response);
            }
            else if (IsErrorResponse((int)restResponse.StatusCode, response))
            {
                SendLogMessage("Binance Futures: REST " + endpoint + " HTTP " + (int)restResponse.StatusCode + ": " + RestBodyPreview(response), LogMessageType.Error);

                TryRegisterIpBan(response);

                var error = JsonConvert.DeserializeAnonymousType(response, new ErrorMessage());
                // BUG-0345: carrying the exchange error code out; body without msg -> raw response instead of null-message exception
                if (error == null || string.IsNullOrEmpty(error.msg))
                {
                    throw new Exception(response);
                }
                throw new Exception(error.code == 0 ? error.msg : error.code + ": " + error.msg);
            }

            return response;
        }

        // A WAF page is rejected before the status check; non-2xx status is the documented error signal
        internal static bool IsErrorResponse(int statusCode, string response)
        {
            if (response != null && response.StartsWith("<!DOCTYPE"))
            {
                return true;
            }

            return statusCode < 200 || statusCode > 299;
        }

        private static string RestBodyPreview(string response)
        {
            if (string.IsNullOrEmpty(response))
            {
                return "<empty>";
            }

            string text = response.Replace('\r', ' ').Replace('\n', ' ');
            if (text.Length > 1000)
            {
                text = text.Substring(0, 1000);
            }

            return text;
        }

        private string HandleHttpRequestException(Exception ex)
        {
            // Any server response is an explicit rejection; only a request lost without response justifies the safe create repeat
            if (!ex.Message.Contains("Network error"))
            {
                Interlocked.Exchange(ref _createResponseLost, 0);
            }

            if (IsTimestampMismatch(ex.ToString()))
            {
                // Comparison uses the same monotonic base that produced the signed timestamp; wall clock would call every positive offset "ahead"
                long nowMs = _timeSynced
                    ? TimeStampMs(_serverTimeAtSyncMs, _syncTickMs, Environment.TickCount64)
                    : WallNowMs();
                string cls = _lastSignedTimestampMs == 0
                    ? "unknown"
                    : (_lastSignedTimestampMs >= nowMs ? "ahead" : "outside");

                SendLogMessage("Binance Futures: -1021 class=" + cls
                    + " endpoint=" + _lastSignedEndpoint
                    + " t_timestamp=" + _lastSignedTimestampMs
                    + " t_serverEstimateMs=" + nowMs
                    + " sendLagMs=" + (_lastExecStartMs - _lastSignedStampTickMs), LogMessageType.Error);

                if (_timeSynced)
                {
                    _timeSynced = false;
                    _pendingSyncSource = "forced-1021";
                    SendLogMessage("Binance Futures: time base invalidated source=flag", LogMessageType.Error);
                }

                return null;
            }
            if (ex.ToString().Contains("This listenKey does not exist"))
            {
                RenewListenKey();
                return null;
            }
            if (ex.ToString().Contains("Unknown order sent"))
            {
                _lastRequestUnknownOrder = true;
                return null;
            }

            _lastRestError = ex.Message;
            SendLogMessage(ex.ToString(), LogMessageType.Error);
            return null;
        }

        // Exact code token for the timestamp-outside-recv-window error; the -1021x family (-10210 and up) must not trip this branch
        internal static readonly Regex TimestampMismatchPattern =
            new Regex(@"(?<!\d)-1021(?!\d)", RegexOptions.Compiled);

        internal static bool IsTimestampMismatch(string text)
        {
            return text != null && TimestampMismatchPattern.IsMatch(text);
        }

        private TimeSpan _serverTimeOffset = TimeSpan.Zero;

        private DateTime _lastServerTimeSync = DateTime.MinValue;

        private DateTime _lastTimeSyncFailLog = DateTime.MinValue;

        private const long TimeSyncTtlMs = 300000;
        private const long RttCutoffMs = 2000;
        private const long DualClockForceMs = 2000;
        private const long DualClockWarnMs = 500;
        private const long TimeSyncRetryBackoffMs = 60000;
        private const long TimeSyncMaxStaleMs = 900000;
        private long _serverTimeAtSyncMs;
        private long _syncTickMs;
        private long _wallAtSyncMs;
        private long _syncRetryAfterTickMs;
        private volatile bool _timeSynced;
        private volatile bool _clockDriftWarned;
        private volatile bool _lastRequestUnknownOrder;
        private long _lastExecRttMs;
        private long _lastExecStartMs;
        private long _lastSignedTimestampMs;
        private long _lastSignedStampTickMs;
        private string _lastSignedEndpoint = "";
        private string _pendingSyncSource = "";
        private int _createResponseLost;
        private long _createLostAtMs;

        internal static long ComputeTimeBaseMs(long serverTimeMs, long rttMs)
        {
            return serverTimeMs + rttMs / 2;
        }

        internal static long TimeStampMs(long baseMs, long syncTickMs, long nowTickMs)
        {
            return baseMs + (nowTickMs - syncTickMs);
        }

        private static long WallNowMs()
        {
            return (DateTime.UtcNow.Ticks - new DateTime(1970, 1, 1).Ticks) / TimeSpan.TicksPerMillisecond;
        }

        private string GetNonce()
        {
            if (_timeSynced && Environment.TickCount64 - _syncTickMs >= TimeSyncMaxStaleMs)
            {
                // A base that no refresh has replaced within the stale cap is no longer trusted
                _timeSynced = false;
                _pendingSyncSource = "stale-cap";
            }

            if (_timeSynced)
            {
                CheckClockDrift();

                if (_timeSynced && Environment.TickCount64 - _syncTickMs >= TimeSyncTtlMs
                    && Environment.TickCount64 >= _syncRetryAfterTickMs)
                {
                    SyncServerTime("ttl");
                }
            }
            else
            {
                string source = _pendingSyncSource;
                _pendingSyncSource = "";
                SyncServerTime(source.Length == 0 ? "on-demand" : source);
            }

            if (!_timeSynced)
            {
                throw new InvalidOperationException(
                    "Binance Futures: signed request blocked, no time base (source=signed-blocked-no-base)");
            }

            return TimeStampMs(_serverTimeAtSyncMs, _syncTickMs, Environment.TickCount64).ToString();
        }

        // A wall-clock jump invalidates the sync estimate; monotonic drift alone never changes the signed timestamp.
        private void CheckClockDrift()
        {
            long monoElapsed = Environment.TickCount64 - _syncTickMs;
            long drift = Math.Abs(monoElapsed - (WallNowMs() - _wallAtSyncMs));

            if (drift > DualClockForceMs)
            {
                if (Environment.TickCount64 >= _syncRetryAfterTickMs)
                {
                    SyncServerTime("forced-clockjump");
                }
                return;
            }

            if (drift >= DualClockWarnMs && !_clockDriftWarned)
            {
                _clockDriftWarned = true;
                SendLogMessage("Binance Futures: clock drift detected, driftMs=" + drift, LogMessageType.System);
            }
        }

        private void SyncServerTime(string source)
        {
            string resTime = CreateQuery(Method.GET, "/" + type_str_selector + "/v1/time", null, false);
            // Execute-only RTT: rate-gate and weight wait are not network latency and must not trip the cutoff
            ApplyTimeResponse(resTime, _lastExecRttMs, source);
        }

        // true = time base rebuilt. A failed or over-cutoff sync keeps any live base; staleness and the retry backoff bound the degradation.
        // A response landing after Dispose must not resurrect the revoked base.
        private bool ApplyTimeResponse(string resTime, long rttMs, string source)
        {
            if (_disposed) { return false; }

            long serverTimeMs = 0;

            if (!string.IsNullOrEmpty(resTime))
            {
                try
                {
                    var result = JsonConvert.DeserializeAnonymousType(resTime, new BinanceTime());
                    if (result != null && result.serverTime > 0)
                    {
                        serverTimeMs = result.serverTime;
                    }
                }
                catch (Exception)
                {
                    serverTimeMs = 0;
                }
            }

            if (serverTimeMs == 0)
            {
                // A dead /time keeps a live base (master kept the stale offset); the backoff and the stale cap bound the degradation
                _syncRetryAfterTickMs = Environment.TickCount64 + TimeSyncRetryBackoffMs;

                if (_lastTimeSyncFailLog == DateTime.MinValue || _lastTimeSyncFailLog.AddMinutes(1) < DateTime.UtcNow)
                {
                    _lastTimeSyncFailLog = DateTime.UtcNow;
                    SendLogMessage("Binance Futures: time sync failed, source=" + source
                        + (_timeSynced ? ", stale base kept" : ""), LogMessageType.Error);
                }

                return false;
            }

            if (rttMs > RttCutoffMs)
            {
                _syncRetryAfterTickMs = Environment.TickCount64 + TimeSyncRetryBackoffMs;
                SendLogMessage("Binance Futures: time sync response dropped, rttMs=" + rttMs + " source=" + source
                    + (_timeSynced ? ", stale base kept" : ""), LogMessageType.Error);
                return false;
            }

            long wallNowMs = WallNowMs();
            _serverTimeAtSyncMs = ComputeTimeBaseMs(serverTimeMs, rttMs);
            _syncTickMs = Environment.TickCount64;
            _wallAtSyncMs = wallNowMs;
            _serverTimeOffset = TimeSpan.FromMilliseconds(_serverTimeAtSyncMs - wallNowMs);
            _lastServerTimeSync = DateTime.UtcNow;
            _timeSynced = true;
            _clockDriftWarned = false;

            SendLogMessage("Binance Futures: sync-applied source=" + source
                + " rttMs=" + rttMs
                + " rttHalfMs=" + rttMs / 2
                + " offsetMs=" + (long)Math.Round(_serverTimeOffset.TotalMilliseconds)
                + " syncedAtUtc=" + _lastServerTimeSync.ToString("HH:mm:ss.fff"), LogMessageType.System);

            return true;
        }

        private string CreateSignature(string message)
        {
            var messageBytes = Encoding.UTF8.GetBytes(message);
            var keyBytes = Encoding.UTF8.GetBytes(SecretKey);
            var hash = new HMACSHA256(keyBytes);
            var computedHash = hash.ComputeHash(messageBytes);
            return BitConverter.ToString(computedHash).Replace("-", "").ToLower();
        }

        private byte[] Hmacsha256(byte[] keyByte, byte[] messageBytes)
        {
            using (var hash = new HMACSHA256(keyByte))
            {
                return hash.ComputeHash(messageBytes);
            }
        }

        public void SetLeverage(Security security, decimal leverage) { }

        #endregion

        #region 13 Log

        private void SendLogMessage(string message, LogMessageType type)
        {
            Action<string, LogMessageType> handler = LogMessageEvent;
            if (handler == null)
            {
                return;
            }

            try
            {
                handler(message, type);
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage(BuildLogParkLine(message, type, error), LogMessageType.Error);
            }
        }

        private const string LogParkConnectorName = "BinanceFutures";

        private static string BuildLogParkLine(string message, LogMessageType type, Exception error)
        {
            string line = "[LogPark] " + LogParkConnectorName + " | " + type + " | " + message + " | subscriber failure: " + error;
            return line.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ');
        }

        public event Action<string, LogMessageType> LogMessageEvent;

        public event Action<Funding> FundingUpdateEvent;

        public event Action<SecurityVolumes> Volume24hUpdateEvent;

        #endregion
    }

    public class OpenInterestData
    {
        public string SecutityName { get; set; }
        public string OpenInterestValue { get; set; }
    }
}
