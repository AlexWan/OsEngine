/*
 *Your rights to use the code are governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 *Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using Newtonsoft.Json;
using OsEngine.Entity;
using OsEngine.Entity.WebSocketOsEngine;
using OsEngine.Language;
using OsEngine.Logging;
using OsEngine.Market.Servers.Bybit.Entities;
using OsEngine.Market.Servers.Entity;
using RestSharp;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;


namespace OsEngine.Market.Servers.Bybit
{
    public class BybitServer : AServer
    {
        public BybitServer(int uniqueNumber)
        {
            ServerNum = uniqueNumber;
            BybitServerRealization realization = new BybitServerRealization();
            ServerRealization = realization;

            CreateParameterString(OsLocalization.Market.ServerParamPublicKey, "");
            CreateParameterPassword(OsLocalization.Market.ServerParameterSecretKey, "");
            CreateParameterEnum("Server type", Net_type.MainNet.ToString(), new List<string>() { Net_type.MainNet.ToString(),
                Net_type.Demo.ToString(), Net_type.EEA.ToString(), Net_type.HongKong.ToString(), Net_type.Turkey.ToString(),
                Net_type.Kazakhstan.ToString(), Net_type.Georgia.ToString(), Net_type.UAE.ToString(), Net_type.Indonesia.ToString(), Net_type.Japan.ToString() });
            CreateParameterEnum("Margin Mode", MarginMode.Cross.ToString(), new List<string>() { MarginMode.Cross.ToString(), MarginMode.Isolated.ToString(), MarginMode.Portfolio.ToString() });
            CreateParameterBoolean("Hedge Mode", true);
            ServerParameters[4].ValueChange += BybitServer_ValueChange;
            CreateParameterBoolean("Extended Data", false);
            CreateParameterBoolean("Use Options", false);
            CreateParameterBoolean("Use Shared RateGate", false);
            ServerParameterEnum marketDepth = CreateParameterEnum("Market depth", "50", new List<string>() { "50", "200", "1000" });
            marketDepth.Comment = OsLocalization.Market.SetDepthLevelsDescription;

            ServerParameterBool fullLog = CreateParameterBoolean(OsLocalization.Market.FullLogConnector, false);
            fullLog.Comment = OsLocalization.Market.FullLogConnectorDescription;

            realization.UseFullMarketDepth = this._needToUseFullMarketDepth;

            ServerParameters[0].Comment = OsLocalization.Market.Label246;
            ServerParameters[1].Comment = OsLocalization.Market.Label247;
            ServerParameters[2].Comment = OsLocalization.Market.Label248;
            ServerParameters[3].Comment = OsLocalization.Market.Label249;
            ServerParameters[4].Comment = OsLocalization.Market.Label250;
            ServerParameters[5].Comment = OsLocalization.Market.Label252;
            ServerParameters[6].Comment = OsLocalization.Market.Label253;
            ServerParameters[7].Comment = OsLocalization.Market.Label324;
        }

        private void BybitServer_ValueChange()
        {
            ((BybitServerRealization)ServerRealization).HedgeMode = ((ServerParameterBool)ServerParameters[4]).Value;
        }
    }

    public class BybitServerRealization : IServerRealization
    {

        #region 1 Constructor, Status, Connection

        public BybitServerRealization()
        {
            ServerStatus = ServerConnectStatus.Disconnect;
            supported_intervals = CreateIntervalDictionary();

            Thread threadPrivateMessageReader = new Thread(ThreadPrivateMessageReader);
            threadPrivateMessageReader.Name = "ThreadBybitPrivateMessageReader";
            threadPrivateMessageReader.IsBackground = true;
            threadPrivateMessageReader.Start();

            Thread threadPublicMessageReader = new Thread(ThreadPublicMessageReader);
            threadPublicMessageReader.Name = "ThreadBybitPublicMessageReader";
            threadPublicMessageReader.IsBackground = true;
            threadPublicMessageReader.Start();

            Thread threadMessageReaderOrderBookSpot = new Thread(ThreadMessageReaderOrderBookSpot);
            threadMessageReaderOrderBookSpot.Name = "ThreadBybitMessageReaderOrderBookSpot";
            threadMessageReaderOrderBookSpot.IsBackground = true;
            threadMessageReaderOrderBookSpot.Start();

            Thread threadMessageReaderOrderBookLinear = new Thread(ThreadMessageReaderOrderBookLinear);
            threadMessageReaderOrderBookLinear.Name = "ThreadBybitMessageReaderOrderBookLinear";
            threadMessageReaderOrderBookLinear.IsBackground = true;
            threadMessageReaderOrderBookLinear.Start();

            Thread threadMessageReaderTradesSpot = new Thread(ThreadMessageReaderTradesSpot);
            threadMessageReaderTradesSpot.Name = "ThreadBybitMessageReaderTradesSpot";
            threadMessageReaderTradesSpot.IsBackground = true;
            threadMessageReaderTradesSpot.Start();

            Thread threadMessageReaderTradesLinear = new Thread(ThreadMessageReaderTradesLinear);
            threadMessageReaderTradesLinear.Name = "ThreadBybitMessageReaderTradesLinear";
            threadMessageReaderTradesLinear.IsBackground = true;
            threadMessageReaderTradesLinear.Start();

            Thread threadGetPortfolios = new Thread(ThreadGetPortfolios);
            threadGetPortfolios.Name = "ThreadBybitGetPortfolios";
            threadGetPortfolios.IsBackground = true;
            threadGetPortfolios.Start();

            Thread threadCheckAlivePublicWebSocket = new Thread(ThreadCheckAliveWebSocketThread);
            threadCheckAlivePublicWebSocket.Name = "ThreadBybitCheckAliveWebSocketThread";
            threadCheckAlivePublicWebSocket.IsBackground = true;
            threadCheckAlivePublicWebSocket.Start();

            Thread threadMessageReaderOrderBookInverse = new Thread(ThreadMessageReaderOrderBookInverse);
            threadMessageReaderOrderBookInverse.Name = "ThreadBybitMessageReaderOrderBookInverse";
            threadMessageReaderOrderBookInverse.IsBackground = true;
            threadMessageReaderOrderBookInverse.Start();

            Thread threadMessageReaderTradesInverse = new Thread(ThreadMessageReaderTradesInverse);
            threadMessageReaderTradesInverse.Name = "ThreadBybitMessageReaderTradesInverse";
            threadMessageReaderTradesInverse.IsBackground = true;
            threadMessageReaderTradesInverse.Start();

            Thread threadMessageReaderTradesOption = new Thread(ThreadMessageReaderTradesOption);
            threadMessageReaderTradesOption.Name = "ThreadBybitMessageReaderTradesOption";
            threadMessageReaderTradesOption.IsBackground = true;
            threadMessageReaderTradesOption.Start();

            Thread threadMessageReaderOrderBookOption = new Thread(ThreadMessageReaderOrderBookOption);
            threadMessageReaderOrderBookOption.Name = "ThreadBybitMessageReaderOrderBookOption";
            threadMessageReaderOrderBookOption.IsBackground = true;
            threadMessageReaderOrderBookOption.Start();
        }

        private WebProxy _myProxy;

        public void Connect(WebProxy proxy = null)
        {
            try
            {
                _myProxy = proxy;
                _reconnectAllowed = true;

                PublicKey = ((ServerParameterString)ServerParameters[0]).Value;
                SecretKey = ((ServerParameterPassword)ServerParameters[1]).Value;
                net_type = (Net_type)Enum.Parse(typeof(Net_type), ((ServerParameterEnum)ServerParameters[2]).Value);
                margineMode = (MarginMode)Enum.Parse(typeof(MarginMode), ((ServerParameterEnum)ServerParameters[3]).Value);
                HedgeMode = ((ServerParameterBool)ServerParameters[4]).Value;

                if (((ServerParameterBool)ServerParameters[5]).Value == true)
                {
                    _extendedMarketData = true;
                }
                else
                {
                    _extendedMarketData = false;
                }

                if (((ServerParameterBool)ServerParameters[6]).Value == true)
                {
                    _useOptions = true;
                }
                else
                {
                    _useOptions = false;
                }

                if (!CheckApiKeyInformation(PublicKey))
                {
                    Disconnect();

                    return;
                }

                CreatePublicWebSocketConnect();
                CreatePrivateWebSocketConnect();

                CheckFullActivation();
                SetMargineMode();
                //SetPositionMode();
            }
            catch (Exception ex)
            {
                SendLogMessage($"Can`t run ByBit connector. No internet connection. {ex.ToString()} {ex.StackTrace}", LogMessageType.Error);
            }
        }

        public void Disconnect()
        {
            if (ServerStatus != ServerConnectStatus.Disconnect)
            {
                ServerStatus = ServerConnectStatus.Disconnect;
                _lastMessageTimeByTopic.Clear();
                _topicResubscribeCount.Clear();
                _topicNextResubscribeAllowedUtc.Clear();
                DisconnectEvent?.Invoke();
            }
        }

        private void CheckFullActivation()
        {
            try
            {
                // проверка ключа выполняется один раз в Connect(). Здесь только быстрые проверки сокетов —
                // метод вызывается из событий сокетов и не должен делать синхронные REST-запросы
                if (webSocketPrivate == null
                    || webSocketPrivate?.ReadyState != WebSocketState.Open)
                {
                    Disconnect();
                    return;
                }

                if (_webSocketPublicSpot.Count == 0
                    || _webSocketPublicLinear.Count == 0
                    || _webSocketPublicInverse.Count == 0)
                {
                    Disconnect();
                    return;
                }

                WebSocket webSocketPublicSpot = _webSocketPublicSpot[0].Socket;

                if (webSocketPublicSpot == null
                    || webSocketPublicSpot?.ReadyState != WebSocketState.Open)
                {
                    Disconnect();
                    return;
                }

                WebSocket webSocketPublicLinear = _webSocketPublicLinear[0].Socket;

                if (webSocketPublicLinear == null
                    || webSocketPublicLinear?.ReadyState != WebSocketState.Open)
                {
                    Disconnect();
                    return;
                }

                WebSocket webSocketPublicInvers = _webSocketPublicInverse[0].Socket;

                if (webSocketPublicInvers == null
                    || webSocketPublicInvers?.ReadyState != WebSocketState.Open)
                {
                    Disconnect();
                    return;
                }

                if (_useOptions)
                {
                    if (_webSocketPublicOption.Count == 0)
                    {
                        Disconnect();
                        return;
                    }

                    WebSocket webSocketPublicOption = _webSocketPublicOption[0].Socket;

                    if (webSocketPublicOption == null
                        || webSocketPublicOption?.ReadyState != WebSocketState.Open)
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
            catch (Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        public void Dispose()
        {
            // на время разборки состояния seamless-реконнект запрещаем:
            // watchdog не должен пересоздавать сокеты посреди Dispose
            _reconnectAllowed = false;

            try
            {
                DisposePublicWebSocket();
            }
            catch
            {

            }

            try
            {
                DisposePrivateWebSocket();
            }
            catch
            {

            }

            SubscribeSecuritySpot.Clear();
            SubscribeSecurityLinear.Clear();
            SubscribeSecurityInverse.Clear();
            SubscribedSecurityOption.Clear();
            _subscribedOptionTradeBaseCoins.Clear();

            concurrentQueueMessagePublicWebSocket = new ConcurrentQueue<string>();
            _concurrentQueueMessageOrderBookSpot = new ConcurrentQueue<ResponseWebSocketMessage<ResponseOrderBook>>();
            _concurrentQueueMessageOrderBookLinear = new ConcurrentQueue<ResponseWebSocketMessage<ResponseOrderBook>>();
            _concurrentQueueMessageOrderBookInverse = new ConcurrentQueue<ResponseWebSocketMessage<ResponseOrderBook>>();
            _concurrentQueueMessageOrderBookOption = new ConcurrentQueue<ResponseWebSocketMessage<ResponseOrderBook>>();
            concurrentQueueMessagePrivateWebSocket = new ConcurrentQueue<string>();
            _concurrentQueueTickersLinear = new ConcurrentQueue<string>();
            _concurrentQueueTickersInverse = new ConcurrentQueue<string>();
            _concurrentQueueTickersOption = new ConcurrentQueue<string>();
            _concurrentQueueTickersSpot = new ConcurrentQueue<string>();

            _concurrentQueueTradesSpot = new ConcurrentQueue<string>();
            _concurrentQueueTradesLinear = new ConcurrentQueue<string>();
            _concurrentQueueTradesInverse = new ConcurrentQueue<string>();
            _concurrentQueueTradesOption = new ConcurrentQueue<string>();

            _orderBooksSpot.Clear();
            _orderBooksLinear.Clear();
            _orderBooksInverse.Clear();
            _orderBooksOption.Clear();
            _lastMessageTimeBySocket.Clear();

            // бюджет seamless-попыток приватного сокета обнуляем вместе с остальным состоянием:
            // после полного реконнекта канал снова должен иметь все 3 попытки
            _privateReconnectAttempts = 0;
            _lastPrivateReconnectTime = DateTime.MinValue;

            Disconnect();
        }

        private void SetMargineMode()
        {
            try
            {
                string mode = "REGULAR_MARGIN";

                if (margineMode == MarginMode.Isolated)
                {
                    mode = "ISOLATED_MARGIN";
                }
                else if (margineMode == MarginMode.Portfolio)
                {
                    mode = "PORTFOLIO_MARGIN";
                }

                Dictionary<string, object> parametrs = new Dictionary<string, object>();
                parametrs["setMarginMode"] = mode;
                IRestResponse responseMessage = CreatePrivateQuery(parametrs, Method.POST, "/v5/account/set-margin-mode");

                if (responseMessage.StatusCode == HttpStatusCode.OK)
                {
                    ResponseRestMessage<ResultMode> responseMode = JsonConvert.DeserializeObject<ResponseRestMessage<ResultMode>>(responseMessage.Content);

                    if (responseMode.retCode != "0")
                    {
                        SendLogMessage($"Margin mode error. {responseMode.retCode} || {responseMode.result.reasons[0].reasonCode} || msg: {responseMode.retMsg} || {responseMode.result.reasons[0].reasonMsg}", LogMessageType.Error);
                    }
                }
                else
                {
                    SendLogMessage($"Margin mode error. Code: {responseMessage.StatusCode} || msg: {responseMessage.Content}", LogMessageType.Error);
                }
            }
            catch (Exception ex)
            {
                SendLogMessage($"Margin mode error. {ex.ToString()}", LogMessageType.Error);
            }
        }

        private void SetPositionMode()
        {
            try
            {
                if (ServerStatus == ServerConnectStatus.Disconnect)
                {
                    return;
                }

                Dictionary<string, object> parametrs = new Dictionary<string, object>();
                parametrs.Clear();
                parametrs["category"] = Category.linear.ToString();
                parametrs["coin"] = "USDT";
                parametrs["mode"] = HedgeMode == true ? "3" : "0"; //Position mode. 0: Merged Single. 3: Both Sides

                IRestResponse responseMessage = CreatePrivateQuery(parametrs, Method.POST, "/v5/position/switch-mode");

                if (responseMessage.StatusCode == HttpStatusCode.OK)
                {
                    ResponseRestMessage<object> responseMode = JsonConvert.DeserializeObject<ResponseRestMessage<object>>(responseMessage.Content);

                    if (responseMode.retCode != "0" && !responseMode.retMsg.Contains("Pm mode cannot support"))
                    {
                        SendLogMessage($"Position mode error. {responseMode.retCode} || msg: {responseMode.retMsg}", LogMessageType.Error);
                    }
                }
                else
                {
                    SendLogMessage($"Position mode error. Code: {responseMessage.StatusCode} || msg: {responseMessage.Content}", LogMessageType.Error);
                }
            }
            catch (Exception ex)
            {
                SendLogMessage($"Position mode error: {ex.ToString()}", LogMessageType.Error);
            }
        }

        public bool IsCompletelyDeleted { get; set; }

        public event Action ConnectEvent;

        public event Action DisconnectEvent;

        public event Action ForceCheckOrdersAfterReconnectEvent;

        // бесшовный реконнект одиночных сокетов: умерший сокет пересоздаётся без рестарта коннектора (паттерн BCS/TInvest)
        private bool _reconnectAllowed = false;

        private readonly object _seamlessReconnectLocker = new object();

        private DateTime _lastPrivateReconnectTime = DateTime.MinValue;

        private int _privateReconnectAttempts = 0;

        #endregion 1

        #region 2 Properties

        public ServerType ServerType => ServerType.Bybit;

        public ServerConnectStatus ServerStatus { get; set; }

        public DateTime ServerTime { get; set; }

        public List<IServerParameter> ServerParameters { get; set; }

        private readonly Dictionary<double, string> supported_intervals;

        private string PublicKey = String.Empty;

        private string SecretKey = String.Empty;

        private Net_type net_type;

        private MarginMode margineMode;

        private bool _hedgeMode;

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

        private bool _extendedMarketData;

        private bool _useOptions;

        private List<string> _listLinearCurrency = new List<string>() { "USDC", "USDT" };

        // параметры ищем по имени, а не по индексу — устойчиво к добавлению новых параметров (паттерн FinamGrpc)
        private int marketDepthDeep
        {
            get
            {
                IServerParameter fullDepthParameter = ServerParameters.Find(FindFullDepthParameter);

                if (fullDepthParameter is ServerParameterBool fullDepth)
                {
                    if (fullDepth.Value == false)
                    {
                        return 1;
                    }
                }
                else
                {
                    return 1; // параметр не найден — безопасный дефолт, полный стакан выключен
                }

                IServerParameter depthParameter = ServerParameters.Find(FindMarketDepthParameter);

                if (depthParameter is ServerParameterEnum depthEnum)
                {
                    if (depthEnum.Value == "200")
                    {
                        return 200;
                    }

                    if (depthEnum.Value == "1000")
                    {
                        return 1000;
                    }
                }

                return 50;
            }
        }

        private bool FindFullDepthParameter(IServerParameter parameter)
        {
            return parameter.Name == OsLocalization.Market.ServerParam10;
        }

        private bool FindMarketDepthParameter(IServerParameter parameter)
        {
            return parameter.Name == "Market depth";
        }

        private int marketDepthDeepOption
        {
            get
            {
                // опционы отдают только глубины 25 и 100
                return marketDepthDeep >= 200 ? 100 : 25;
            }
        }

        private string main_Url = "https://api.bybit.com";

        private string test_Url = "https://api-demo.bybit.com";

        private string EEA_Url = "https://api.bybit.eu";

        private string HongKong_Url = "https://api.spark-fintech.com";

        private string Turkey_Url = "https://api.bybit.tr";

        private string Kazakhstan_Url = "https://api.bybit.kz";

        private string Georgia_Url = "https://api.bybitgeorgia.ge";

        private string UAE_Url = "https://api.bybit.ae";

        private string Indonesia_Url = "https://api.bybit.id";

        private string Japan_Url = "https://api.manepa.jp";

        private string mainWsPublicUrl = "wss://stream.bybit.com/v5/public/";

        private string testWsPublicUrl = "wss://stream.bybit.com/v5/public/";

        private string TurkeyWsPublicUrl = "wss://stream.bybit.tr/v5/public/";

        private string KazakhstanWsPublicUrl = "wss://stream.bybit.kz/v5/public/";

        private string HongKongWsPublicUrl = "wss://stream.spark-fintech.com/v5/public/";

        private string GeorgiaWsPublicUrl = "wss://stream.bybitgeorgia.ge/v5/public/";

        private string IndonesiaWsPublicUrl = "wss://stream.bybit.id/v5/public/";

        private string JapanWsPublicUrl = "wss://stream.manepa.jp/v5/public/";

        private string mainWsPrivateUrl = "wss://stream.bybit.com/v5/private";

        private string TurkeyWsPrivateUrl = "wss://stream.bybit.tr/v5/private";

        private string KazakhstanWsPrivateUrl = "wss://stream.bybit.kz/v5/private";

        private string HongKongWsPrivateUrl = "wss://stream.spark-fintech.com/v5/private";

        private string GeorgiaWsPrivateUrl = "wss://stream.bybitgeorgia.ge/v5/private";

        private string IndonesiaWsPrivateUrl = "wss://stream.bybit.id/v5/private";

        private string JapanWsPrivateUrl = "wss://stream.manepa.jp/v5/private";

        private string testWsPrivateUrl = "wss://stream-demo.bybit.com/v5/private";

        private string wsPublicUrl(Category category = Category.spot)
        {
            string url;

            // EEA и UAE — по доке отдельных WS-доменов нет, используем основной стрим
            if (net_type == Net_type.Turkey)
            {
                url = TurkeyWsPublicUrl;
            }
            else if (net_type == Net_type.Kazakhstan)
            {
                url = KazakhstanWsPublicUrl;
            }
            else if (net_type == Net_type.HongKong)
            {
                url = HongKongWsPublicUrl;
            }
            else if (net_type == Net_type.Georgia)
            {
                url = GeorgiaWsPublicUrl;
            }
            else if (net_type == Net_type.Indonesia)
            {
                url = IndonesiaWsPublicUrl;
            }
            else if (net_type == Net_type.Japan)
            {
                url = JapanWsPublicUrl;
            }
            else if (net_type == Net_type.Demo)
            {
                url = testWsPublicUrl;
            }
            else
            {
                url = mainWsPublicUrl;
            }

            switch (category)
            {
                case Category.spot:
                    url = url + "spot";
                    break;
                case Category.linear:
                    url = url + "linear";
                    break;
                case Category.inverse:
                    url = url + "inverse";
                    break;
                case Category.option:
                    url = url + "option";
                    break;
                default:
                    break;
            }

            return url;
        }

        private string wsPrivateUrl
        {
            get
            {
                // EEA и UAE — по доке отдельных WS-доменов нет, используем основной стрим
                if (net_type == Net_type.Turkey)
                {
                    return TurkeyWsPrivateUrl;
                }
                else if (net_type == Net_type.Kazakhstan)
                {
                    return KazakhstanWsPrivateUrl;
                }
                else if (net_type == Net_type.HongKong)
                {
                    return HongKongWsPrivateUrl;
                }
                else if (net_type == Net_type.Georgia)
                {
                    return GeorgiaWsPrivateUrl;
                }
                else if (net_type == Net_type.Indonesia)
                {
                    return IndonesiaWsPrivateUrl;
                }
                else if (net_type == Net_type.Japan)
                {
                    return JapanWsPrivateUrl;
                }
                else if (net_type == Net_type.Demo)
                {
                    return testWsPrivateUrl;
                }
                else
                {
                    return mainWsPrivateUrl;
                }
            }
        }

        private string RestUrl
        {
            get
            {
                if (net_type == Net_type.MainNet)
                {
                    return main_Url;
                }
                else if (net_type == Net_type.EEA)
                {
                    return EEA_Url;
                }
                else if (net_type == Net_type.HongKong)
                {
                    return HongKong_Url;
                }
                else if (net_type == Net_type.Turkey)
                {
                    return Turkey_Url;
                }
                else if (net_type == Net_type.Kazakhstan)
                {
                    return Kazakhstan_Url;
                }
                else if (net_type == Net_type.Georgia)
                {
                    return Georgia_Url;
                }
                else if (net_type == Net_type.UAE)
                {
                    return UAE_Url;
                }
                else if (net_type == Net_type.Indonesia)
                {
                    return Indonesia_Url;
                }
                else if (net_type == Net_type.Japan)
                {
                    return Japan_Url;
                }
                else
                {
                    return test_Url;
                }
            }
        }

        #endregion 2

        #region 3 Securities

        private List<Security> _securities;

        // reload не должен дописывать в список дубли — это бесконечная память; ключ тройной
        // (NameId|Name|NameClass), как матчит слияние бумаг в AServer
        private readonly HashSet<string> _knownSecurityKeys = new HashSet<string>();

        private static string SecurityKey(Security security)
        {
            return security.NameId + "|" + security.Name + "|" + security.NameClass;
        }

        private void LoadInstrumentsForCategory(Category category)
        {
            Dictionary<string, object> parametrs = new Dictionary<string, object>();
            parametrs.Add("limit", "1000");
            parametrs["category"] = category.ToString();

            string cursor = "";

            while (true)
            {
                parametrs["cursor"] = cursor;

                IRestResponse responseMessage = CreatePublicQuery(parametrs, Method.GET, "/v5/market/instruments-info");

                if (responseMessage.StatusCode == HttpStatusCode.OK)
                {
                    ResponseRestMessage<ArraySymbols> responseSymbols = JsonConvert.DeserializeObject<ResponseRestMessage<ArraySymbols>>(responseMessage.Content);

                    if (responseSymbols != null && responseSymbols.retCode == "0" && responseSymbols.retMsg == "OK")
                    {
                        ConvertSecurities(responseSymbols, category);
                    }
                    else
                    {
                        SendLogMessage($"{category} securities error. Code: {responseSymbols?.retCode}\nMessage: {responseSymbols?.retMsg}", LogMessageType.Error);
                        break;
                    }

                    if (string.IsNullOrEmpty(responseSymbols.result.nextPageCursor))
                    {
                        break;
                    }
                    else
                    {
                        cursor = responseSymbols.result.nextPageCursor;
                    }
                }
                else
                {
                    SendLogMessage($"Securities error. Code: {responseMessage.StatusCode} || msg: {responseMessage.Content}", LogMessageType.Error);
                    break;
                }
            }
        }

        public void GetSecurities()
        {
            try
            {
                if (_securities == null)
                {
                    _securities = new List<Security>();
                }

                // набор ключей перестраивается от текущего списка на каждом входе: он переживает
                // re-байнд OrderBy ниже, а повторная загрузка не должна добавлять дубли
                _knownSecurityKeys.Clear();

                for (int i = 0; i < _securities.Count; i++)
                {
                    _knownSecurityKeys.Add(SecurityKey(_securities[i]));
                }

                LoadInstrumentsForCategory(Category.spot);
                LoadInstrumentsForCategory(Category.linear);
                LoadInstrumentsForCategory(Category.inverse);

                if (_useOptions)
                {
                    LoadOptionInstruments();
                }

                if (_securities.Count > 0)
                {
                    _securities = _securities.OrderBy(s => s.Name).ToList();
                }

                // словарь разрядностей объёма для быстрого доступа из потоков сокетов — без линейного поиска на каждый тик
                Dictionary<string, int> volumeDecimals = new Dictionary<string, int>();

                for (int i = 0; i < _securities.Count; i++)
                {
                    volumeDecimals[_securities[i].Name] = _securities[i].DecimalsVolume;
                }

                _volumeDecimalsBySecurity = volumeDecimals;

                SendLogMessage($"Securities loaded count. Total: {_securities.Count}", LogMessageType.System);

                SecurityEvent?.Invoke(_securities);
            }
            catch (Exception ex)
            {
                SendLogMessage($"Securities request error. {ex.ToString()}", LogMessageType.Error);
            }
        }

        private void LoadOptionInstruments()
        {
            Dictionary<string, object> parametrs = new Dictionary<string, object>();
            parametrs.Add("limit", "1000");

            parametrs["category"] = Category.option.ToString();
            parametrs["baseCoin"] = "All"; // All — все базовые активы одной пагинацией, без хардкода списка базовых монет
            parametrs["cursor"] = "";
            bool allLoaded = false;

            while (!allLoaded)
            {
                IRestResponse responseMessage = CreatePublicQuery(parametrs, Method.GET, "/v5/market/instruments-info");

                if (responseMessage.StatusCode == HttpStatusCode.OK)
                {
                    ResponseRestMessage<ArraySymbols> responseSymbols = JsonConvert.DeserializeObject<ResponseRestMessage<ArraySymbols>>(responseMessage.Content);

                    if (responseSymbols != null
                        && responseSymbols.retMsg == "success")
                    {
                        ConvertSecurities(responseSymbols, Category.option);
                    }
                    else
                    {
                        SendLogMessage($"Option securities error. Code: {responseSymbols.retCode}\n"
                                       + $"Message: {responseSymbols.retMsg}", LogMessageType.Error);
                        allLoaded = true;
                    }

                    if (responseSymbols.result.nextPageCursor == "")
                    {
                        allLoaded = true;
                    }
                    else
                    {
                        parametrs["cursor"] = responseSymbols.result.nextPageCursor; // we need to get the next page
                    }
                }
                else
                {
                    SendLogMessage($"Option securities error: {responseMessage.StatusCode} || msg: {responseMessage.Content}", LogMessageType.Error);
                    //break;
                }
            }
        }

        private void ConvertSecurities(ResponseRestMessage<ArraySymbols> symbols, Category category)
        {
            try
            {
                for (int i = 0; i < symbols.result.list.Count; i++)
                {
                    Symbols oneSec = symbols.result.list[i];

                    if (oneSec.status.ToLower() == "trading")
                    {
                        Security security = new Security();
                        security.NameFull = oneSec.symbol;

                        if (category == Category.linear
                            || category == Category.inverse)
                        {
                            security.SecurityType = SecurityType.Futures;

                            DateTime origin = new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc);
                            DateTime expiration = origin.AddMilliseconds(oneSec.deliveryTime.ToDouble());
                            security.Expiration = expiration;
                            security.UnderlyingAsset = oneSec.baseCoin + oneSec.quoteCoin;
                        }
                        else
                        {
                            security.SecurityType = SecurityType.CurrencyPair;
                        }

                        if (category == Category.spot)
                        {
                            security.Name = oneSec.symbol;
                            security.NameId = oneSec.symbol;
                            security.NameClass = oneSec.quoteCoin;
                            security.MinTradeAmount = oneSec.lotSizeFilter.minOrderAmt.ToDecimal();
                            security.MinTradeAmountType = MinTradeAmountType.C_Currency;
                        }
                        else if (category == Category.linear)
                        {
                            security.Name = oneSec.symbol + ".P";
                            security.NameId = oneSec.symbol + ".P";

                            if (security.NameFull.EndsWith("PERP"))
                            {
                                security.NameClass = oneSec.contractType + "_PERP";
                            }
                            else
                            {
                                security.NameClass = oneSec.contractType;
                            }

                            security.MinTradeAmount = oneSec.lotSizeFilter.minOrderQty.ToDecimal();
                            security.MinTradeAmountType = MinTradeAmountType.Contract;
                        }
                        else if (category == Category.inverse)
                        {
                            security.Name = oneSec.symbol + ".I";
                            security.NameId = oneSec.symbol + ".I";
                            security.NameClass = oneSec.contractType;
                            security.MinTradeAmount = oneSec.lotSizeFilter.minOrderQty.ToDecimal();
                            security.MinTradeAmountType = MinTradeAmountType.Contract;
                        }
                        else if (category == Category.option)
                        {
                            security.SecurityType = SecurityType.Option;
                            security.Name = oneSec.symbol;
                            security.NameId = oneSec.symbol;
                            security.NameClass = oneSec.quoteCoin + "_Options";
                            security.MinTradeAmount = oneSec.lotSizeFilter.minOrderQty.ToDecimal();
                            security.MinTradeAmountType = MinTradeAmountType.Contract;
                            security.OptionType = oneSec.optionsType == "Call" ? OptionType.Call : OptionType.Put;

                            // https://bybit-exchange.github.io/docs/api-explorer/v5/market/instrument
                            // get strike price from symbol signature
                            string[] tokens = oneSec.symbol.Split('-');

                            security.UnderlyingAsset = oneSec.baseCoin + (oneSec.quoteCoin == "USDT" ? "USDT" : "") + "-" + tokens[1] + ".P";

                            // Strike price is always the 3rd token
                            string strikeStr = tokens[2].Trim();
                            security.Strike = strikeStr.ToDecimal();

                            // set expiration/delivery
                            DateTime origin = new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc);
                            DateTime expiration = origin.AddMilliseconds(oneSec.deliveryTime.ToDouble());
                            security.Expiration = expiration;
                        }
                        else
                        {
                            security.NameClass = oneSec.contractType;
                        }

                        int.TryParse(oneSec.priceScale, out int ps);
                        security.Decimals = ps;

                        security.PriceStep = oneSec.priceFilter.tickSize.ToDecimal();
                        security.PriceStepCost = oneSec.priceFilter.tickSize.ToDecimal();

                        if (oneSec.lotSizeFilter.qtyStep != null)
                        {
                            security.DecimalsVolume = GetDecimalsVolume(oneSec.lotSizeFilter.qtyStep);
                            security.VolumeStep = oneSec.lotSizeFilter.qtyStep.ToDecimal();
                        }
                        else
                        {
                            security.DecimalsVolume = oneSec.lotSizeFilter.basePrecision.DecimalsCount();
                            security.VolumeStep = oneSec.lotSizeFilter.basePrecision.ToDecimal();
                        }

                        security.State = SecurityStateType.Activ;
                        security.Exchange = ServerType.Bybit.ToString();
                        security.Lot = 1;

                        if (_knownSecurityKeys.Add(SecurityKey(security)))
                        {
                            _securities.Add(security);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                SendLogMessage($"Securities request error. {ex.ToString()}", LogMessageType.Error);
            }
        }

        private int GetDecimalsVolume(string str)
        {
            string[] s = str.Split('.');

            if (s.Length > 1)
            {
                return s[1].Length;
            }
            else
            {
                return 0;
            }
        }

        public event Action<List<Security>> SecurityEvent;

        #endregion 3

        #region 4 Portfolios

        private void ThreadGetPortfolios()
        {
            while (true)
            {
                if (IsCompletelyDeleted == true)
                {
                    return;
                }

                if (ServerStatus != ServerConnectStatus.Connect)
                {
                    Thread.Sleep(3000);
                    continue;
                }

                if (portfolios.Count == 0)
                {
                    Thread.Sleep(3000);
                    continue;
                }

                try
                {
                    Thread.Sleep(5000);
                    CreateQueryPortfolio(false);
                }
                catch (Exception ex)
                {
                    SendLogMessage($"{ex.ToString()}", LogMessageType.Error);
                }
            }
        }

        private List<Portfolio> portfolios = new List<Portfolio>();

        public void GetPortfolios()
        {
            CreateQueryPortfolio(true);
        }

        private RateGate _rateGatePortfolio = new RateGate(1, TimeSpan.FromMilliseconds(30));

        private void CreateQueryPortfolio(bool IsUpdateValueBegin)
        {
            _rateGatePortfolio.WaitToProceed();

            if (portfolios == null)
            {
                portfolios = new List<Portfolio>();
            }

            try
            {
                Dictionary<string, object> parametrs = new Dictionary<string, object>();
                parametrs["accountType"] = "UNIFIED";
                IRestResponse responseMessage = CreatePrivateQuery(parametrs, Method.GET, "/v5/account/wallet-balance");

                if (responseMessage.StatusCode != HttpStatusCode.OK)
                {
                    if (responseMessage.StatusCode != 0)
                    {
                        SendLogMessage($"Portfolio error. Code: {responseMessage.StatusCode} || msg: {responseMessage.Content}", LogMessageType.Error);
                    }

                    return;
                }

                ResponseRestMessageList<AccountBalance> responseAccountBalance = JsonConvert.DeserializeObject<ResponseRestMessageList<AccountBalance>>(responseMessage.Content);

                if (responseAccountBalance != null
                        && responseAccountBalance.retCode == "0"
                        && responseAccountBalance.retMsg == "OK")
                {
                    List<Portfolio> newPortfolios = new List<Portfolio>();

                    for (int j = 0; responseAccountBalance != null && j < responseAccountBalance.result.list.Count; j++)
                    {
                        AccountBalance item = responseAccountBalance.result.list[j];
                        string portNumber = "Bybit" + item.accountType;

                        Portfolio portfolio = BybitPortfolioCreator(item, portNumber, IsUpdateValueBegin);

                        if (portfolio == null)
                        {
                            continue;
                        }

                        // ValueBegin — база на старт/полную перезагрузку;
                        // портфель уже есть в списке (реконнект/периодический опрос) — сохраняем прежний baseline
                        Portfolio existing = portfolios.Find(p => p.Number == portNumber);

                        if (existing != null)
                        {
                            portfolio.ValueBegin = existing.ValueBegin;
                        }

                        List<PositionOnBoard> PositionOnBoard = GetPositionsLinear(portfolio.Number, IsUpdateValueBegin);
                        PositionOnBoard.AddRange(GetPositionsInverse(portfolio.Number, IsUpdateValueBegin));

                        List<PositionOnBoard> spotPositions = GetPositionsSpot(item.coin, portfolio.Number, IsUpdateValueBegin);

                        if (spotPositions != null)
                        {
                            PositionOnBoard.AddRange(spotPositions);
                        }

                        // позиции, которые были в портфеле, но исчезли с биржи (закрыты):
                        // движок позиции никогда не удаляет, только мержит — поэтому шлём их занулёнными
                        if (existing != null)
                        {
                            List<PositionOnBoard> oldPositions = existing.GetPositionOnBoard();

                            if (oldPositions != null)
                            {
                                for (int i = 0; i < oldPositions.Count; i++)
                                {
                                    PositionOnBoard oldPos = oldPositions[i];
                                    PositionOnBoard stillThere = PositionOnBoard.Find(p => p.SecurityNameCode == oldPos.SecurityNameCode);

                                    if (stillThere == null)
                                    {
                                        PositionOnBoard closed = new PositionOnBoard();
                                        closed.PortfolioName = portfolio.Number;
                                        closed.SecurityNameCode = oldPos.SecurityNameCode;
                                        closed.ValueBegin = oldPos.ValueBegin;
                                        closed.ValueCurrent = 0;
                                        closed.ValueBlocked = 0;
                                        PositionOnBoard.Add(closed);
                                    }
                                }
                            }
                        }

                        for (int i = 0; i < PositionOnBoard.Count; i++)
                        {
                            // baseline позиции тоже сохраняем от прежнего портфеля
                            if (existing != null)
                            {
                                List<PositionOnBoard> oldPositions = existing.GetPositionOnBoard();
                                PositionOnBoard oldPosition = oldPositions?.Find(p => p.SecurityNameCode == PositionOnBoard[i].SecurityNameCode);

                                if (oldPosition != null)
                                {
                                    PositionOnBoard[i].ValueBegin = oldPosition.ValueBegin;
                                }
                            }

                            portfolio.SetNewPosition(PositionOnBoard[i]);
                        }

                        newPortfolios.Add(portfolio);
                    }

                    portfolios.Clear();
                    portfolios = newPortfolios;
                    PortfolioEvent?.Invoke(newPortfolios);
                }
                else
                {
                    SendLogMessage($"CreateQueryPortfolio>. Portfolio error. Code: {responseAccountBalance.retCode}\n"
                            + $"Message: {responseAccountBalance.retMsg}", LogMessageType.Error);
                }
            }
            catch (Exception ex)
            {
                SendLogMessage($"CreateQueryPortfolio>. Portfolio request error. {ex.ToString()}", LogMessageType.Error);
            }
        }

        private Portfolio BybitPortfolioCreator(AccountBalance data, string portfolioName, bool IsUpdateValueBegin)
        {
            try
            {
                Portfolio portfolio = new Portfolio();
                portfolio.Number = portfolioName;

                if (IsUpdateValueBegin)
                {
                    if (data.totalEquity.Length > 0)
                    {
                        portfolio.ValueBegin = Math.Round(data.totalEquity.ToDecimal(), 4);
                    }
                    else
                    {
                        portfolio.ValueBegin = 1;
                    }
                }

                if (data.totalEquity.Length > 0)
                {
                    portfolio.ValueCurrent = Math.Round(data.totalEquity.ToDecimal(), 4);
                }
                else
                {
                    portfolio.ValueCurrent = 1;
                }

                if (data.totalInitialMargin.Length > 0)
                {
                    portfolio.ValueBlocked = Math.Round(data.totalInitialMargin.ToDecimal(), 4);
                }
                else
                {
                    portfolio.ValueBlocked = 0;
                }

                if (data.totalPerpUPL.Length > 0)
                {
                    decimal.TryParse(data.totalPerpUPL, System.Globalization.NumberStyles.Number, CultureInfo.InvariantCulture, out portfolio.UnrealizedPnl);
                }
                else
                {
                    portfolio.UnrealizedPnl = 0;
                }

                return portfolio;
            }
            catch (Exception ex)
            {
                SendLogMessage($"BybitPortfolioCreator>. Portfolio parse error. {ex.ToString()}", LogMessageType.Error);
                return null;
            }
        }

        private RateGate _rateGatePositions = new RateGate(1, TimeSpan.FromMilliseconds(30));

        private List<PositionOnBoard> GetPositionsInverse(string portfolioNumber, bool IsUpdateValueBegin)
        {
            _rateGatePositions.WaitToProceed();

            List<PositionOnBoard> positionOnBoards = new List<PositionOnBoard>();

            try
            {
                Dictionary<string, object> parametrs = new Dictionary<string, object>();

                parametrs["category"] = Category.inverse;

                if (parametrs.ContainsKey("cursor"))
                {
                    parametrs.Remove("cursor");
                }

                string nextPageCursor = "";

                do
                {
                    IRestResponse responseMessage = CreatePrivateQuery(parametrs, Method.GET, "/v5/position/list");

                    if (responseMessage.StatusCode != HttpStatusCode.OK)
                    {
                        if (responseMessage.StatusCode != 0)
                        {
                            SendLogMessage($"GetPositionsInverse>. Position error: {responseMessage.StatusCode} || msg: {responseMessage.Content}", LogMessageType.Error);
                        }

                        return positionOnBoards;
                    }

                    ResponseRestMessageList<PositionOnBoardResult> responsePositionOnBoard = JsonConvert.DeserializeObject<ResponseRestMessageList<PositionOnBoardResult>>(responseMessage.Content);

                    if (responsePositionOnBoard != null
                    && responsePositionOnBoard.retCode == "0"
                    && responsePositionOnBoard.retMsg == "OK")
                    {
                        List<PositionOnBoard> poses = new List<PositionOnBoard>();

                        for (int i = 0; i < responsePositionOnBoard.result.list.Count; i++)
                        {
                            PositionOnBoardResult posJson = responsePositionOnBoard.result.list[i];

                            PositionOnBoard pos = new PositionOnBoard();

                            pos.PortfolioName = portfolioNumber;
                            pos.SecurityNameCode = posJson.symbol + ".I";

                            if (IsUpdateValueBegin)
                            {
                                pos.ValueBegin = posJson.size.ToDecimal() * (posJson.side == "Buy" ? 1 : -1);
                            }

                            pos.UnrealizedPnl = posJson.unrealisedPnl.ToDecimal();
                            pos.ValueCurrent = posJson.size.ToDecimal() * (posJson.side == "Buy" ? 1 : -1);

                            poses.Add(pos);
                        }

                        if (poses != null && poses.Count > 0)
                        {
                            positionOnBoards.AddRange(poses);
                        }

                        nextPageCursor = responsePositionOnBoard.result.nextPageCursor;

                        if (nextPageCursor.Length > 1)
                        {
                            parametrs["cursor"] = nextPageCursor;
                        }
                    }
                    else
                    {
                        SendLogMessage($"GetPositionsInverse>. Position error. Code: {responsePositionOnBoard.retCode}\n"
                                + $"Message: {responsePositionOnBoard.retMsg}", LogMessageType.Error);
                    }

                } while (nextPageCursor.Length > 1);

                return positionOnBoards;
            }
            catch (Exception ex)
            {
                SendLogMessage($"Position request error. {ex.ToString()}", LogMessageType.Error);
                return positionOnBoards;
            }
        }

        private List<PositionOnBoard> GetPositionsSpot(List<Coin> coinList, string portfolioNumber, bool IsUpdateValueBegin)
        {
            _rateGatePositions.WaitToProceed();

            List<PositionOnBoard> pb = new List<PositionOnBoard>();

            try
            {
                for (int j2 = 0; j2 < coinList.Count; j2++)
                {
                    Coin item2 = coinList[j2];
                    PositionOnBoard positions = new PositionOnBoard();
                    positions.PortfolioName = portfolioNumber;
                    positions.SecurityNameCode = item2.coin;

                    if (IsUpdateValueBegin)
                    {
                        decimal.TryParse(item2.walletBalance, System.Globalization.NumberStyles.Number, CultureInfo.InvariantCulture, out positions.ValueBegin);
                    }

                    decimal.TryParse(item2.equity, System.Globalization.NumberStyles.Number, CultureInfo.InvariantCulture, out positions.ValueCurrent);
                    decimal.TryParse(item2.locked, System.Globalization.NumberStyles.Number, CultureInfo.InvariantCulture, out positions.ValueBlocked);
                    decimal.TryParse(item2.unrealisedPnl, System.Globalization.NumberStyles.Number, CultureInfo.InvariantCulture, out positions.UnrealizedPnl);
                    pb.Add(positions);
                }

                return pb;
            }
            catch (Exception ex)
            {
                SendLogMessage($"GetPositionsSpot>. Position request error. {ex.ToString()}", LogMessageType.Error);
                return pb;
            }
        }

        private List<PositionOnBoard> GetPositionsLinear(string portfolioNumber, bool IsUpdateValueBegin)
        {
            _rateGatePositions.WaitToProceed();

            List<PositionOnBoard> positionOnBoards = new List<PositionOnBoard>();

            try
            {
                Dictionary<string, object> parametrs = new Dictionary<string, object>();

                for (int i = 0; i < _listLinearCurrency.Count; i++)
                {
                    parametrs["settleCoin"] = _listLinearCurrency[i];
                    parametrs["category"] = Category.linear;
                    parametrs["limit"] = 10;

                    if (parametrs.ContainsKey("cursor"))
                    {
                        parametrs.Remove("cursor");
                    }

                    string nextPageCursor = "";

                    do
                    {
                        IRestResponse responseMessage = CreatePrivateQuery(parametrs, Method.GET, "/v5/position/list");

                        if (responseMessage.StatusCode != HttpStatusCode.OK)
                        {
                            if (responseMessage.StatusCode != 0)
                            {
                                SendLogMessage($"GetPositionsLinear>. Position error: {responseMessage.StatusCode} || msg: {responseMessage.Content}", LogMessageType.Error);
                            }

                            return positionOnBoards;
                        }

                        ResponseRestMessageList<PositionOnBoardResult> responsePositionOnBoard = JsonConvert.DeserializeObject<ResponseRestMessageList<PositionOnBoardResult>>(responseMessage.Content);

                        if (responsePositionOnBoard != null
                        && responsePositionOnBoard.retCode == "0"
                        && responsePositionOnBoard.retMsg == "OK")
                        {
                            List<PositionOnBoard> positions = CreatePosOnBoard(responsePositionOnBoard.result.list, portfolioNumber, IsUpdateValueBegin);

                            if (positions != null && positions.Count > 0)
                            {
                                positionOnBoards.AddRange(positions);
                            }

                            nextPageCursor = responsePositionOnBoard.result.nextPageCursor;

                            if (nextPageCursor.Length > 1)
                            {
                                parametrs["cursor"] = nextPageCursor;
                            }
                        }
                        else
                        {
                            SendLogMessage($"GetPositionsLinear>. Position error. Code: {responsePositionOnBoard.retCode}\n"
                                    + $"Message: {responsePositionOnBoard.retMsg}", LogMessageType.Error);
                        }

                    } while (nextPageCursor.Length > 1);
                }
                return positionOnBoards;
            }
            catch (Exception ex)
            {
                SendLogMessage($"Position request error. {ex.ToString()}", LogMessageType.Error);
                return positionOnBoards;
            }
        }

        private List<PositionOnBoard> CreatePosOnBoard(List<PositionOnBoardResult> positions, string potrolioNumber, bool IsUpdateValueBegin)
        {
            List<PositionOnBoard> poses = new List<PositionOnBoard>();

            for (int i = 0; i < positions.Count; i++)
            {
                PositionOnBoardResult posJson = positions[i];

                PositionOnBoard pos = new PositionOnBoard();

                pos.PortfolioName = potrolioNumber;

                if (HedgeMode
                    && posJson.symbol.Contains("USDT"))
                {
                    if (posJson.side == "Buy")
                    {
                        pos.SecurityNameCode = posJson.symbol + ".P" + "_" + "LONG";
                    }
                    else
                    {
                        pos.SecurityNameCode = posJson.symbol + ".P" + "_" + "SHORT";
                    }
                }
                else
                {
                    pos.SecurityNameCode = posJson.symbol + ".P";
                }

                if (IsUpdateValueBegin)
                {
                    pos.ValueBegin = posJson.size.ToDecimal() * (posJson.side == "Buy" ? 1 : -1);
                }

                pos.UnrealizedPnl = posJson.unrealisedPnl.ToDecimal();
                pos.ValueCurrent = posJson.size.ToDecimal() * (posJson.side == "Buy" ? 1 : -1);

                poses.Add(pos);
            }

            return poses;
        }

        public event Action<List<Portfolio>> PortfolioEvent;

        #endregion 4

        #region 5 Data

        private RateGate _rateGateGetCandleHistory = new RateGate(1, TimeSpan.FromMilliseconds(80));

        private readonly object _rateGateGetCandleHistoryLocker = new object();

        public List<Candle> GetLastCandleHistory(Security security, TimeFrameBuilder timeFrameBuilder, int candleCount)
        {
            if (security.SecurityType == SecurityType.Option)
            {
                return new List<Candle>(); // no option history
            }

            int tfTotalMinutes = (int)timeFrameBuilder.TimeFrameTimeSpan.TotalMinutes;
            DateTime endTime = DateTime.UtcNow;
            DateTime startTime = endTime.AddMinutes(-tfTotalMinutes * candleCount);

            return GetCandleDataToSecurity(security, timeFrameBuilder, startTime, endTime, endTime);
        }

        public List<Candle> GetCandleDataToSecurity(Security security, TimeFrameBuilder timeFrameBuilder, DateTime startTime, DateTime endTime, DateTime actualTime)
        {
            lock (_rateGateGetCandleHistoryLocker)
            {
                _rateGateGetCandleHistory.WaitToProceed();
            }

            try
            {
                if (actualTime < startTime || actualTime > endTime)
                {
                    return null;
                }

                string category = Category.spot.ToString();

                if (security.Name.EndsWith(".P"))
                {
                    category = Category.linear.ToString();
                }
                else if (security.Name.EndsWith(".I"))
                {
                    category = Category.inverse.ToString();
                }

                if (!supported_intervals.ContainsKey(timeFrameBuilder.TimeFrameTimeSpan.TotalMinutes))
                {
                    return null;
                }

                Dictionary<string, object> parameters = new Dictionary<string, object>();
                parameters["category"] = category;
                parameters["symbol"] = security.Name.Split('.')[0];
                parameters["interval"] = supported_intervals[timeFrameBuilder.TimeFrameTimeSpan.TotalMinutes];
                parameters["limit"] = 1000;
                List<Candle> candles = new List<Candle>();
                parameters["start"] = TimeManager.GetTimeStampMilliSecondsToDateTime(startTime);
                parameters["end"] = TimeManager.GetTimeStampMilliSecondsToDateTime(endTime);

                do
                {
                    _rateGateGetCandleHistory.WaitToProceed();

                    IRestResponse responseMessage = RequestCandleHistoryWithRetries(parameters, Method.GET, "/v5/market/kline");

                    if (responseMessage.StatusCode != HttpStatusCode.OK)
                    {
                        if (responseMessage.StatusCode != 0)
                        {
                            SendLogMessage($"Candle History error. Code: {responseMessage.StatusCode} || msg: {responseMessage.Content}", LogMessageType.Error);
                        }

                        break;
                    }

                    List<Candle> newCandles = GetListCandles(responseMessage.Content);

                    if (newCandles != null && newCandles.Count > 0)
                    {
                        candles.InsertRange(0, newCandles);
                        if (candles[0].TimeStart > startTime)
                        {
                            parameters["end"] = TimeManager.GetTimeStampMilliSecondsToDateTime(candles[0].TimeStart.AddMinutes(timeFrameBuilder.TimeFrameTimeSpan.TotalMinutes * -1));
                        }
                        else
                        {
                            return candles;
                        }
                    }
                    else
                    {
                        break;
                    }

                } while (true);

                if (candles.Count > 0)
                {
                    return candles;
                }
            }
            catch (Exception ex)
            {
                SendLogMessage($"Candles request error. {ex.ToString()}", LogMessageType.Error);
            }

            return null;
        }

        private IRestResponse RequestCandleHistoryWithRetries(Dictionary<string, object> parameters, Method method, string uri)
        {
            IRestResponse result = null;
            for (int i = 0; i < 3; i++)
            {
                result = CreatePublicQuery(parameters, Method.GET, "/v5/market/kline");

                if (result.Content != null
                    && !result.Content.Contains("\"retCode\":10006"))
                {
                    break;
                }

                //SendLogMessage($"Rate limit exceeded (10006) for {uri}", LogMessageType.Error);
                Thread.Sleep(1000);
            }

            return result;
        }

        private List<Candle> GetListCandles(string candlesQuery)
        {
            List<Candle> candles = new List<Candle>();

            try
            {
                ResponseRestMessageList<List<string>> response = JsonConvert.DeserializeObject<ResponseRestMessageList<List<string>>>(candlesQuery);

                if (response != null
                        && response.retCode == "0"
                        && response.retMsg == "OK")
                {
                    for (int i = 0; i < response.result.list.Count; i++)
                    {
                        List<string> oneSec = response.result.list[i];

                        Candle candle = new Candle();

                        candle.TimeStart = DateTimeOffset.FromUnixTimeMilliseconds(long.Parse(oneSec[0].ToString())).UtcDateTime;
                        candle.Open = oneSec[1].ToString().ToDecimal();
                        candle.High = oneSec[2].ToString().ToDecimal();
                        candle.Low = oneSec[3].ToString().ToDecimal();
                        candle.Close = oneSec[4].ToString().ToDecimal();
                        candle.Volume = oneSec[5].ToString().ToDecimal();
                        candle.State = CandleState.Finished;

                        candles.Add(candle);
                    }

                    candles.Reverse();
                }
                else
                {
                    SendLogMessage($"GetListCandles>. Candles error. Code: {response.retCode}\n"
                            + $"Message: {response.retMsg}", LogMessageType.Error);
                }

            }
            catch (Exception ex)
            {
                SendLogMessage($"GetListCandles>. Candles request error. {ex.ToString()}", LogMessageType.Error);
                return new List<Candle>();
            }
            return candles;
        }

        private Dictionary<double, string> CreateIntervalDictionary()
        {
            Dictionary<double, string> dictionary = new Dictionary<double, string>();

            dictionary.Add(1, "1");
            dictionary.Add(3, "3");
            dictionary.Add(5, "5");
            dictionary.Add(15, "15");
            dictionary.Add(30, "30");
            dictionary.Add(60, "60");
            dictionary.Add(120, "120");
            dictionary.Add(240, "240");
            dictionary.Add(360, "360");
            dictionary.Add(720, "720");
            dictionary.Add(1440, "D");

            return dictionary;
        }

        public List<Trade> GetTickDataToSecurity(Security security, DateTime startTime, DateTime endTime, DateTime actualTime)
        {
            return null;
        }

        #endregion 5

        #region 6 WebSocket creation

        private List<BybitSocketWrapper> _webSocketPublicSpot = new List<BybitSocketWrapper>();

        private List<BybitSocketWrapper> _webSocketPublicLinear = new List<BybitSocketWrapper>();

        private List<BybitSocketWrapper> _webSocketPublicInverse = new List<BybitSocketWrapper>();

        private List<BybitSocketWrapper> _webSocketPublicOption = new List<BybitSocketWrapper>();

        private WebSocket webSocketPrivate;

        private ConcurrentQueue<string> concurrentQueueMessagePublicWebSocket;

        private ConcurrentQueue<string> concurrentQueueMessagePrivateWebSocket;

        private void CreatePublicWebSocketConnect()
        {
            try
            {
                if (concurrentQueueMessagePublicWebSocket == null)
                {
                    concurrentQueueMessagePublicWebSocket = new ConcurrentQueue<string>();
                }

                if (_concurrentQueueMessageOrderBookSpot == null)
                {
                    _concurrentQueueMessageOrderBookSpot = new ConcurrentQueue<ResponseWebSocketMessage<ResponseOrderBook>>();
                    _concurrentQueueMessageOrderBookLinear = new ConcurrentQueue<ResponseWebSocketMessage<ResponseOrderBook>>();
                    _concurrentQueueMessageOrderBookInverse = new ConcurrentQueue<ResponseWebSocketMessage<ResponseOrderBook>>();
                    _concurrentQueueMessageOrderBookOption = new ConcurrentQueue<ResponseWebSocketMessage<ResponseOrderBook>>();
                }

                _webSocketPublicSpot.Add(CreateNewSpotPublicSocket());
                _webSocketPublicLinear.Add(CreateNewLinearPublicSocket());
                _webSocketPublicInverse.Add(CreateNewInversePublicSocket());

                if (_useOptions)
                {
                    _webSocketPublicOption.Add(CreateNewOptionPublicSocket());
                }
            }
            catch (Exception ex)
            {
                SendLogMessage($"{ex.ToString()}", LogMessageType.Error);
            }
        }

        private BybitSocketWrapper CreateNewSpotPublicSocket()
        {
            BybitSocketWrapper wrapper = new BybitSocketWrapper();

            WebSocket webSocketPublicSpot = new WebSocket(wsPublicUrl(Category.spot));

            if (_myProxy != null)
            {
                webSocketPublicSpot.SetProxy(_myProxy);
            }

            webSocketPublicSpot.OnOpen += WebSocketPublic_Opened;
            webSocketPublicSpot.OnMessage += WebSocketPublic_MessageReceivedSpot;
            webSocketPublicSpot.OnError += WebSocketPublic_Error;
            webSocketPublicSpot.OnClose += WebSocketPublic_Closed;

            webSocketPublicSpot.ConnectAsync(TimeSpan.FromSeconds(30)); // таймаут на установку соединения, иначе на мёртвом маршруте нет ни OnOpen, ни OnError

            wrapper.Socket = webSocketPublicSpot;

            return wrapper;
        }

        private BybitSocketWrapper CreateNewLinearPublicSocket()
        {
            BybitSocketWrapper wrapper = new BybitSocketWrapper();

            WebSocket webSocketPublicLinear = new WebSocket(wsPublicUrl(Category.linear));

            if (_myProxy != null)
            {
                webSocketPublicLinear.SetProxy(_myProxy);
            }

            webSocketPublicLinear.OnOpen += WebSocketPublic_Opened;
            webSocketPublicLinear.OnMessage += WebSocketPublic_MessageReceivedLinear;
            webSocketPublicLinear.OnError += WebSocketPublic_Error;
            webSocketPublicLinear.OnClose += WebSocketPublic_Closed;

            webSocketPublicLinear.ConnectAsync(TimeSpan.FromSeconds(30)); // таймаут на установку соединения, иначе на мёртвом маршруте нет ни OnOpen, ни OnError

            wrapper.Socket = webSocketPublicLinear;

            return wrapper;
        }

        private BybitSocketWrapper CreateNewInversePublicSocket()
        {
            BybitSocketWrapper wrapper = new BybitSocketWrapper();

            WebSocket webSocketPublicInverse = new WebSocket(wsPublicUrl(Category.inverse));

            if (_myProxy != null)
            {
                webSocketPublicInverse.SetProxy(_myProxy);
            }

            webSocketPublicInverse.OnOpen += WebSocketPublic_Opened;
            webSocketPublicInverse.OnMessage += WebSocketPublicInverse_OnMessage;
            webSocketPublicInverse.OnError += WebSocketPublic_Error;
            webSocketPublicInverse.OnClose += WebSocketPublic_Closed;

            webSocketPublicInverse.ConnectAsync(TimeSpan.FromSeconds(30)); // таймаут на установку соединения, иначе на мёртвом маршруте нет ни OnOpen, ни OnError

            wrapper.Socket = webSocketPublicInverse;

            return wrapper;
        }

        private BybitSocketWrapper CreateNewOptionPublicSocket()
        {
            BybitSocketWrapper wrapper = new BybitSocketWrapper();

            WebSocket webSocketPublicOption = new WebSocket(wsPublicUrl(Category.option));

            if (_myProxy != null)
            {
                webSocketPublicOption.SetProxy(_myProxy);
            }

            webSocketPublicOption.OnOpen += WebSocketPublic_Opened;
            webSocketPublicOption.OnMessage += WebSocketPublicOption_OnMessage;
            webSocketPublicOption.OnError += WebSocketPublic_Error;
            webSocketPublicOption.OnClose += WebSocketPublic_Closed;

            webSocketPublicOption.ConnectAsync(TimeSpan.FromSeconds(30)); // таймаут на установку соединения, иначе на мёртвом маршруте нет ни OnOpen, ни OnError

            wrapper.Socket = webSocketPublicOption;

            return wrapper;
        }

        private void CreatePrivateWebSocketConnect()
        {
            try
            {
                if (concurrentQueueMessagePrivateWebSocket == null) concurrentQueueMessagePrivateWebSocket = new ConcurrentQueue<string>();

                webSocketPrivate = CreatePrivateSocket();
            }
            catch (Exception ex)
            {
                SendLogMessage($"{ex.ToString()}", LogMessageType.Error);
            }
        }

        private WebSocket CreatePrivateSocket()
        {
            WebSocket socket = new WebSocket(wsPrivateUrl);

            if (_myProxy != null)
            {
                socket.SetProxy(_myProxy);
            }

            socket.OnMessage += WebSocketPrivate_MessageReceived;
            socket.OnClose += WebSocketPrivate_Closed;
            socket.OnError += WebSocketPrivate_Error;
            socket.OnOpen += WebSocketPrivate_Opened;

            socket.ConnectAsync(TimeSpan.FromSeconds(30)); // таймаут на установку соединения, иначе на мёртвом маршруте нет ни OnOpen, ни OnError

            return socket;
        }

        #endregion 6

        #region 7 WebSocket events

        private void WebSocketPrivate_Opened(object sender, EventArgs e)
        {
            try
            {
                // активация нужна только при первичном подключении;
                // при бесшовном реконнекте статус уже Connect, а сокет в обёртке/поле ещё старый — проверка дала бы ложный Disconnect
                if (ServerStatus != ServerConnectStatus.Connect)
                {
                    CheckFullActivation();
                }

                // берём сокет из sender, а не из поля: при бесшовном реконнекте поле может ещё не переключиться на новый сокет
                WebSocket socket = sender as WebSocket ?? webSocketPrivate;

                string authRequest = GetWebSocketAuthRequest();
                socket?.SendAsync(authRequest);
                socket?.SendAsync("{\"op\":\"subscribe\",\"args\":[\"order\"]}");
                socket?.SendAsync("{\"op\":\"subscribe\", \"args\":[\"execution\"]}");
            }
            catch (Exception ex)
            {
                SendLogMessage($"{ex.ToString()}", LogMessageType.Error);
            }
        }

        private string GetWebSocketAuthRequest()
        {
            //long.TryParse(GetServerTime(), out long expires);

            long expires = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            expires += 10000;
            string signature = GenerateSignature(SecretKey, "GET/realtime" + expires);
            string sign = $"{{\"op\":\"auth\",\"args\":[\"{PublicKey}\",{expires},\"{signature}\"]}}";
            return sign;
        }

        private string GenerateSignature(string secret, string message)
        {
            using (HMACSHA256 hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret)))
            {
                byte[] hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(message));
                return BitConverter.ToString(hash).Replace("-", "").ToLower();
            }
        }

        private void WebSocketPrivate_Error(object sender, ErrorEventArgs e)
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
                    else if (message.Contains("Unable to connect to the remote server"))
                    {
                        // транзитный отказ подключения при обрыве сети — seamless переподключит сам, не пугаем Error'ом
                        SendLogMessage(e.Exception.ToString(), LogMessageType.System);
                    }
                    else if (e.Exception is OperationCanceledException)
                    {
                        // запись/чтение в уже мёртвый транспорт: симптом обрыва, первопричину ловят watchdog и OnClose
                        SendLogMessage(e.Exception.ToString(), LogMessageType.System);
                    }
                    else
                    {
                        SendLogMessage(e.Exception.ToString(), LogMessageType.Error);
                    }
                }
            }
            catch (Exception ex)
            {
                SendLogMessage($"{ex.ToString()}", LogMessageType.Error);
            }
        }

        private void WebSocketPrivate_Closed(object sender, CloseEventArgs e)
        {
            try
            {
                if (ServerStatus != ServerConnectStatus.Disconnect)
                {
                    // сначала пробуем бесшовно пересоздать приватный сокет без рестарта коннектора
                    if (sender is WebSocket socket
                        && TrySeamlessReconnectPrivate(socket))
                    {
                        return;
                    }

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

        private void WebSocketPrivate_MessageReceived(object sender, MessageEventArgs e)
        {
            if (sender is WebSocket webSocket)
            {
                _lastMessageTimeBySocket[webSocket] = DateTime.UtcNow;
            }

            if (ServerStatus != ServerConnectStatus.Connect)
            {
                // пропускаем только ответ авторизации — его нужно обработать независимо от статуса
                if (e.Data == null
                    || !e.Data.Contains("\"op\":\"auth\""))
                {
                    return;
                }
            }

            if (concurrentQueueMessagePrivateWebSocket != null)
            {
                concurrentQueueMessagePrivateWebSocket?.Enqueue(e.Data);
            }
        }

        private void WebSocketPublic_MessageReceivedSpot(object sender, MessageEventArgs e)
        {
            if (sender is WebSocket webSocket)
            {
                _lastMessageTimeBySocket[webSocket] = DateTime.UtcNow;
            }

            if (ServerStatus != ServerConnectStatus.Connect)
            {
                return;
            }

            // stamping here keeps topic liveness independent from parser-queue congestion
            StampTopic(Category.spot, GetTopicFromMessageHeader(e.Data));

            if (concurrentQueueMessagePublicWebSocket != null)
            {
                concurrentQueueMessagePublicWebSocket?.Enqueue(e.Data + ".SPOT");
            }
        }

        private void WebSocketPublic_MessageReceivedLinear(object sender, MessageEventArgs e)
        {
            if (sender is WebSocket webSocket)
            {
                _lastMessageTimeBySocket[webSocket] = DateTime.UtcNow;
            }

            if (ServerStatus != ServerConnectStatus.Connect)
            {
                return;
            }

            StampTopic(Category.linear, GetTopicFromMessageHeader(e.Data));

            if (concurrentQueueMessagePublicWebSocket != null)
            {
                concurrentQueueMessagePublicWebSocket?.Enqueue(e.Data);
            }
        }

        private void WebSocketPublicInverse_OnMessage(object sender, MessageEventArgs e)
        {
            if (sender is WebSocket webSocket)
            {
                _lastMessageTimeBySocket[webSocket] = DateTime.UtcNow;
            }

            if (ServerStatus != ServerConnectStatus.Connect)
            {
                return;
            }

            StampTopic(Category.inverse, GetTopicFromMessageHeader(e.Data));

            if (concurrentQueueMessagePublicWebSocket != null)
            {
                concurrentQueueMessagePublicWebSocket?.Enqueue(e.Data + ".INVERSE");
            }
        }

        private void WebSocketPublicOption_OnMessage(object sender, MessageEventArgs e)
        {
            if (sender is WebSocket webSocket)
            {
                _lastMessageTimeBySocket[webSocket] = DateTime.UtcNow;
            }

            if (ServerStatus != ServerConnectStatus.Connect)
            {
                return;
            }

            StampTopic(Category.option, GetTopicFromMessageHeader(e.Data));

            if (concurrentQueueMessagePublicWebSocket != null)
            {
                concurrentQueueMessagePublicWebSocket?.Enqueue(e.Data + ".OPTION");
            }
        }

        private void WebSocketPublic_Closed(object sender, CloseEventArgs e)
        {
            try
            {
                if (ServerStatus != ServerConnectStatus.Disconnect)
                {
                    // сначала пробуем бесшовно пересоздать умерший сокет без рестарта коннектора
                    if (sender is WebSocket socket
                        && TrySeamlessReconnectPublic(socket))
                    {
                        return;
                    }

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

        private void WebSocketPublic_Error(object sender, ErrorEventArgs e)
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
                    else if (message.Contains("Unable to connect to the remote server"))
                    {
                        // транзитный отказ подключения при обрыве сети — seamless переподключит сам, не пугаем Error'ом
                        SendLogMessage(e.Exception.ToString(), LogMessageType.System);
                    }
                    else if (e.Exception is OperationCanceledException)
                    {
                        // запись/чтение в уже мёртвый транспорт: симптом обрыва, первопричину ловят watchdog и OnClose
                        SendLogMessage(e.Exception.ToString(), LogMessageType.System);
                    }
                    else
                    {
                        SendLogMessage(e.Exception.ToString(), LogMessageType.Error);
                    }
                }
            }
            catch (Exception ex)
            {
                SendLogMessage($"{ex.ToString()}", LogMessageType.Error);
            }
        }

        private void WebSocketPublic_Opened(object sender, EventArgs e)
        {
            // активация нужна только при первичном подключении;
            // при бесшовном реконнекте статус уже Connect, а сокет в обёртке ещё старый — проверка дала бы ложный Disconnect
            if (ServerStatus != ServerConnectStatus.Connect)
            {
                CheckFullActivation();
            }
        }

        #endregion 7

        #region 8 WebSocket check alive

        private ConcurrentDictionary<WebSocket, DateTime> _lastMessageTimeBySocket = new ConcurrentDictionary<WebSocket, DateTime>();

        private void ThreadCheckAliveWebSocketThread()
        {
            while (true)
            {
                try
                {
                    if (IsCompletelyDeleted == true)
                    {
                        return;
                    }

                    Thread.Sleep(19000); // https://bybit-exchange.github.io/docs/v5/ws/connect#ip-limits To avoid network or program issues, we recommend that you send the ping heartbeat packet every 20 seconds to maintain the WebSocket connection.

                    if (ServerStatus != ServerConnectStatus.Connect)
                    {
                        continue;
                    }

                    // живость проверяем ping-пакетами и контролем входящих сообщений (CheckSocketsAliveByLastMessage),
                    // без синхронного REST-запроса — он мог висеть бесконечно при мёртвом соединении
                    for (int i = 0; i < _webSocketPublicSpot.Count; i++)
                    {
                        WebSocket webSocketPublicSpot = _webSocketPublicSpot[i].Socket;
                        if (webSocketPublicSpot != null && webSocketPublicSpot?.ReadyState == WebSocketState.Open)
                        {
                            webSocketPublicSpot?.SendAsync("{\"req_id\": \"OsEngine\", \"op\": \"ping\"}");
                        }
                    }

                    for (int i = 0; i < _webSocketPublicLinear.Count; i++)
                    {
                        WebSocket webSocketPublicLinear = _webSocketPublicLinear[i].Socket;

                        if (webSocketPublicLinear != null && webSocketPublicLinear?.ReadyState == WebSocketState.Open)
                        {
                            webSocketPublicLinear?.SendAsync("{\"req_id\": \"OsEngine\", \"op\": \"ping\"}");
                        }
                    }

                    for (int i = 0; i < _webSocketPublicInverse.Count; i++)
                    {
                        WebSocket webSocketPublicInverse = _webSocketPublicInverse[i].Socket;

                        if (webSocketPublicInverse != null && webSocketPublicInverse?.ReadyState == WebSocketState.Open)
                        {
                            webSocketPublicInverse?.SendAsync("{\"req_id\": \"OsEngine\", \"op\": \"ping\"}");
                        }
                    }

                    for (int i = 0; i < _webSocketPublicOption.Count; i++)
                    {
                        WebSocket webSocketPublicOption = _webSocketPublicOption[i].Socket;

                        if (webSocketPublicOption != null && webSocketPublicOption?.ReadyState == WebSocketState.Open)
                        {
                            webSocketPublicOption?.SendAsync("{\"req_id\": \"OsEngine\", \"op\": \"ping\"}");
                        }
                    }

                    if (webSocketPrivate != null && webSocketPrivate?.ReadyState == WebSocketState.Open)
                    {
                        webSocketPrivate?.SendAsync("{\"req_id\": \"OsEngine\", \"op\": \"ping\"}");
                    }

                    CheckSocketsAliveByLastMessage();

                    CheckTopicsAlive(DateTime.UtcNow);
                }
                catch (Exception ex)
                {
                    SendLogMessage($"{ex.ToString()}", LogMessageType.Error);
                }
            }
        }

        private void CheckSocketsAliveByLastMessage()
        {
            try
            {
                if (ServerStatus != ServerConnectStatus.Connect)
                {
                    return;
                }

                DateTime timeNow = DateTime.UtcNow;

                // приватный сокет первым: ордера и исполнения критичнее рыночных данных,
                // а публичные seamless-реконнекты держат общий лок по несколько секунд
                if (IsSocketDeadByTimeout(webSocketPrivate, timeNow, "private")
                    && TrySeamlessReconnectPrivate(webSocketPrivate) == false
                    && _reconnectAllowed)
                {
                    // тихая смерть сокета и попытки исчерпаны — эскалация в полный реконнект
                    EscalateDeadSocketToFullReconnect();
                    return;
                }

                CheckPublicPoolAlive(_webSocketPublicSpot, Category.spot, timeNow);
                CheckPublicPoolAlive(_webSocketPublicLinear, Category.linear, timeNow);
                CheckPublicPoolAlive(_webSocketPublicInverse, Category.inverse, timeNow);
                CheckPublicPoolAlive(_webSocketPublicOption, Category.option, timeNow);
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void CheckPublicPoolAlive(List<BybitSocketWrapper> pool, Category category, DateTime timeNow)
        {
            for (int i = 0; i < pool.Count; i++)
            {
                if (IsSocketDeadByTimeout(pool[i].Socket, timeNow, "public " + category + " " + i)
                    && TrySeamlessReconnectPublic(pool[i].Socket) == false
                    && _reconnectAllowed)
                {
                    // тихая смерть сокета и попытки исчерпаны — эскалация в полный реконнект
                    EscalateDeadSocketToFullReconnect();
                    return;
                }
            }
        }

        private void EscalateDeadSocketToFullReconnect()
        {
            if (ServerStatus == ServerConnectStatus.Disconnect)
            {
                return;
            }

            string message = this.GetType().Name + OsLocalization.Market.Message101 + "\n";
            message += OsLocalization.Market.Message102;

            SendLogMessage(message, LogMessageType.Error);
            ServerStatus = ServerConnectStatus.Disconnect;
            DisconnectEvent?.Invoke();
        }

        private bool IsSocketDeadByTimeout(WebSocket socket, DateTime timeNow, string socketName)
        {
            if (socket == null)
            {
                // при активном статусе сокет обязан существовать — его отсутствие означает сломанное состояние
                SendLogMessage($"Bybit WebSocket {socketName} is null while server is connected", LogMessageType.System);
                return true;
            }

            if (socket.ReadyState != WebSocketState.Open)
            {
                SendLogMessage($"Bybit WebSocket {socketName} state is {socket.ReadyState} while server is connected", LogMessageType.System);
                return true;
            }

            // первый заход только фиксирует время — даём сокету полный таймаут на первое сообщение или pong
            DateTime lastMessageTime = _lastMessageTimeBySocket.GetOrAdd(socket, timeNow);

            double silenceSeconds = (timeNow - lastMessageTime).TotalSeconds;

            // порог ~3 интервала ping (19 сек): за это время на живом сокете гарантированно приходит хотя бы pong
            if (silenceSeconds > 60)
            {
                SendLogMessage($"Bybit WebSocket {socketName}: no messages for {silenceSeconds:F0} seconds. Connection is dead", LogMessageType.System);
                return true;
            }

            return false;
        }

        #region Topic silence watchdog

        // Silence thresholds by topic kind: depth-1 re-pushes every 3s; trades and tickers push only on change
        private const double TopicSilenceSecondsPublicTrade = 300;
        private const double TopicSilenceSecondsOrderBookDepth1 = 30;
        private const double TopicSilenceSecondsOrderBookDefault = 300;
        private const double TopicSilenceSecondsTickers = 120;
        private const double TopicResubscribeMinIntervalSeconds = 60;
        private const int TopicResubscribeFailuresLimit = 3;

        private readonly ConcurrentDictionary<string, DateTime> _lastMessageTimeByTopic = new ConcurrentDictionary<string, DateTime>();
        private readonly ConcurrentDictionary<string, int> _topicResubscribeCount = new ConcurrentDictionary<string, int>();
        private readonly ConcurrentDictionary<string, DateTime> _topicNextResubscribeAllowedUtc = new ConcurrentDictionary<string, DateTime>();

        private void CheckTopicsAlive(DateTime timeNow)
        {
            try
            {
                if (ServerStatus != ServerConnectStatus.Connect)
                {
                    return;
                }

                CheckPoolTopicsAlive(_webSocketPublicSpot, Category.spot, timeNow);
                CheckPoolTopicsAlive(_webSocketPublicLinear, Category.linear, timeNow);
                CheckPoolTopicsAlive(_webSocketPublicInverse, Category.inverse, timeNow);
                CheckPoolTopicsAlive(_webSocketPublicOption, Category.option, timeNow);
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void CheckPoolTopicsAlive(List<BybitSocketWrapper> pool, Category category, DateTime timeNow)
        {
            for (int i = 0; i < pool.Count; i++)
            {
                BybitSocketWrapper wrapper = pool[i];
                WebSocket socket = wrapper.Socket;

                if (socket == null
                    || socket.ReadyState != WebSocketState.Open)
                {
                    continue;
                }

                // Subscriptions is a plain List mutated by Subscribe(); the watchdog works on a locked snapshot only
                List<string> snapshot;
                lock (wrapper.SubscriptionsLocker)
                {
                    snapshot = new List<string>(wrapper.Subscriptions);
                }

                for (int t = 0; t < snapshot.Count; t++)
                {
                    CheckTopicAlive(wrapper, category, snapshot[t], timeNow);
                }
            }
        }

        private void CheckTopicAlive(BybitSocketWrapper wrapper, Category category, string topic, DateTime timeNow)
        {
            string key = category + "." + topic;

            DateTime last;
            if (!_lastMessageTimeByTopic.TryGetValue(key, out last))
            {
                // first observation gives the topic the full silence timeout window
                _lastMessageTimeByTopic[key] = timeNow;
                return;
            }

            // give-up ends only with renewed traffic or socket replacement, never with a short silence
            int count;
            _topicResubscribeCount.TryGetValue(key, out count);

            if (count >= TopicResubscribeFailuresLimit)
            {
                return;
            }

            double silenceSeconds = (timeNow - last).TotalSeconds;

            if (silenceSeconds <= GetTopicSilenceThresholdSeconds(topic))
            {
                return;
            }

            DateTime nextAllowed;
            if (_topicNextResubscribeAllowedUtc.TryGetValue(key, out nextAllowed)
                && timeNow < nextAllowed)
            {
                return;
            }

            count++;
            _topicResubscribeCount[key] = count;
            _topicNextResubscribeAllowedUtc[key] = timeNow.AddSeconds(TopicResubscribeMinIntervalSeconds);

            List<string> singleTopic = new List<string>();
            singleTopic.Add(topic);

            // the locker makes the socket re-read atomic against a seamless replacement
            bool sent = false;
            lock (_seamlessReconnectLocker)
            {
                WebSocket liveSocket = wrapper.Socket;

                if (liveSocket != null
                    && liveSocket.ReadyState == WebSocketState.Open)
                {
                    SendSubscriptionsBatched(liveSocket, singleTopic, "unsubscribe");
                    SendSubscriptionsBatched(liveSocket, singleTopic, "subscribe");
                    sent = true;
                }
            }

            if (!sent)
            {
                // the attempt is charged only when the pair actually went out
                _topicResubscribeCount[key] = count - 1;
                _topicNextResubscribeAllowedUtc.TryRemove(key, out _);
                return;
            }

            // the pair starts the silence window for this topic, reader stamps move it forward on real messages
            _lastMessageTimeByTopic[key] = timeNow;

            SendLogMessage($"Bybit public topic dead by silence, re-subscribed: {topic}, silence={silenceSeconds:F0}s", LogMessageType.System);

            if (count == TopicResubscribeFailuresLimit)
            {
                SendLogMessage($"Bybit public topic still dead after {TopicResubscribeFailuresLimit} re-subscribes: {topic}. Socket is alive, full reconnect is not triggered", LogMessageType.Error);
            }
        }

        private static double GetTopicSilenceThresholdSeconds(string topic)
        {
            if (topic.StartsWith("publicTrade."))
            {
                return TopicSilenceSecondsPublicTrade;
            }

            if (topic.StartsWith("orderbook.1."))
            {
                return TopicSilenceSecondsOrderBookDepth1;
            }

            if (topic.StartsWith("orderbook."))
            {
                return TopicSilenceSecondsOrderBookDefault;
            }

            if (topic.StartsWith("tickers."))
            {
                return TopicSilenceSecondsTickers;
            }

            return TopicSilenceSecondsOrderBookDefault;
        }

        private void StampTopic(Category category, string topic)
        {
            if (string.IsNullOrEmpty(topic))
            {
                return;
            }

            string key = category + "." + topic;
            _lastMessageTimeByTopic[key] = DateTime.UtcNow;

            int count;
            if (_topicResubscribeCount.TryGetValue(key, out count)
                && count > 0)
            {
                // the topic returned, the escalation resets only here, silence below the threshold never resets it
                _topicResubscribeCount[key] = 0;
                _topicNextResubscribeAllowedUtc.TryRemove(key, out _);
            }
        }

        private void SeedTopicStampsAfterSocketReplacement(BybitSocketWrapper wrapper, Category category)
        {
            lock (wrapper.SubscriptionsLocker)
            {
                for (int t = 0; t < wrapper.Subscriptions.Count; t++)
                {
                    string key = category + "." + wrapper.Subscriptions[t];
                    _lastMessageTimeByTopic[key] = DateTime.UtcNow;
                    _topicResubscribeCount.TryRemove(key, out _);
                    _topicNextResubscribeAllowedUtc.TryRemove(key, out _);
                }
            }
        }

        private static string GetTopicFromMessageHeader(string message)
        {
            if (message == null
                || message.StartsWith("{\"topic\":\"") == false)
            {
                return null;
            }

            int end = message.IndexOf('"', 10);

            return end < 0 ? null : message.Substring(10, end - 10);
        }

        #endregion Topic silence watchdog

        private bool TrySeamlessReconnectPublic(WebSocket deadSocket)
        {
            lock (_seamlessReconnectLocker)
            {
                try
                {
                    if (_reconnectAllowed == false
                        || IsCompletelyDeleted
                        || ServerStatus != ServerConnectStatus.Connect)
                    {
                        return false;
                    }

                    Category category;
                    List<BybitSocketWrapper> pool;
                    BybitSocketWrapper wrapper = FindWrapperBySocket(deadSocket, out category, out pool);

                    if (wrapper == null)
                    {
                        // старый сокет, уже заменённый бесшовным реконнектом: его поздний OnClose игнорируем
                        SendLogMessage("Bybit WebSocket public: ignored close of stale socket", LogMessageType.System);
                        return true;
                    }

                    if (wrapper.LastReconnectTime != DateTime.MinValue
                        && wrapper.LastReconnectTime.AddSeconds(30) > DateTime.Now)
                    {
                        return true; // недавно уже пересоздавали — следующая попытка из watchdog
                    }

                    if (wrapper.ReconnectAttempts >= 3)
                    {
                        SendLogMessage($"Bybit WebSocket {category}: 3 seamless reconnect attempts failed. Full reconnect", LogMessageType.Error);
                        return false; // эскалация в полный реконнект через движок
                    }

                    wrapper.LastReconnectTime = DateTime.Now;
                    wrapper.ReconnectAttempts++;

                    SendLogMessage($"Bybit WebSocket {category} seamless reconnect attempt {wrapper.ReconnectAttempts}/3", LogMessageType.System);

                    BybitSocketWrapper newWrapper = CreatePublicSocketByCategory(category);

                    DateTime timeEnd = DateTime.Now.AddSeconds(10);

                    while (newWrapper.Socket.ReadyState != WebSocketState.Open)
                    {
                        Thread.Sleep(100);

                        if (timeEnd < DateTime.Now)
                        {
                            break;
                        }
                    }

                    if (newWrapper.Socket.ReadyState != WebSocketState.Open)
                    {
                        SendLogMessage($"Bybit WebSocket {category} seamless reconnect failed: socket not opened", LogMessageType.System);
                        ClosePublicSocketQuietly(newWrapper.Socket);
                        return true; // следующая попытка — из watchdog
                    }

                    WebSocket oldSocket = wrapper.Socket;
                    wrapper.Socket = newWrapper.Socket;

                    if (oldSocket != null)
                    {
                        _lastMessageTimeBySocket.TryRemove(oldSocket, out _);
                        ClosePublicSocketQuietly(oldSocket);
                    }

                    SendSubscriptionsBatched(wrapper.Socket, wrapper.Subscriptions, "subscribe");

                    wrapper.ReconnectAttempts = 0;

                    SendLogMessage($"Bybit WebSocket {category} reconnected seamlessly, {wrapper.Subscriptions.Count} subscriptions restored", LogMessageType.System);

                    SeedTopicStampsAfterSocketReplacement(wrapper, category);

                    return true;
                }
                catch (Exception ex)
                {
                    SendLogMessage(ex.ToString(), LogMessageType.Error);
                    return true; // не усугубляем: попробуем ещё из watchdog
                }
            }
        }

        private BybitSocketWrapper FindWrapperBySocket(WebSocket socket, out Category category, out List<BybitSocketWrapper> pool)
        {
            for (int i = 0; i < _webSocketPublicSpot.Count; i++)
            {
                if (ReferenceEquals(_webSocketPublicSpot[i].Socket, socket))
                {
                    category = Category.spot;
                    pool = _webSocketPublicSpot;
                    return _webSocketPublicSpot[i];
                }
            }

            for (int i = 0; i < _webSocketPublicLinear.Count; i++)
            {
                if (ReferenceEquals(_webSocketPublicLinear[i].Socket, socket))
                {
                    category = Category.linear;
                    pool = _webSocketPublicLinear;
                    return _webSocketPublicLinear[i];
                }
            }

            for (int i = 0; i < _webSocketPublicInverse.Count; i++)
            {
                if (ReferenceEquals(_webSocketPublicInverse[i].Socket, socket))
                {
                    category = Category.inverse;
                    pool = _webSocketPublicInverse;
                    return _webSocketPublicInverse[i];
                }
            }

            for (int i = 0; i < _webSocketPublicOption.Count; i++)
            {
                if (ReferenceEquals(_webSocketPublicOption[i].Socket, socket))
                {
                    category = Category.option;
                    pool = _webSocketPublicOption;
                    return _webSocketPublicOption[i];
                }
            }

            category = Category.spot;
            pool = null;
            return null;
        }

        private BybitSocketWrapper CreatePublicSocketByCategory(Category category)
        {
            if (category == Category.spot)
            {
                return CreateNewSpotPublicSocket();
            }

            if (category == Category.linear)
            {
                return CreateNewLinearPublicSocket();
            }

            if (category == Category.inverse)
            {
                return CreateNewInversePublicSocket();
            }

            return CreateNewOptionPublicSocket();
        }

        private void ClosePublicSocketQuietly(WebSocket socket)
        {
            try
            {
                if (socket == null)
                {
                    return;
                }

                // отписываем все возможные обработчики пулов — отписка от несуществующего обработчика безопасна
                socket.OnOpen -= WebSocketPublic_Opened;
                socket.OnMessage -= WebSocketPublic_MessageReceivedSpot;
                socket.OnMessage -= WebSocketPublic_MessageReceivedLinear;
                socket.OnMessage -= WebSocketPublicInverse_OnMessage;
                socket.OnMessage -= WebSocketPublicOption_OnMessage;
                socket.OnError -= WebSocketPublic_Error;
                socket.OnClose -= WebSocketPublic_Closed;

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

        private bool TrySeamlessReconnectPrivate(WebSocket deadSocket)
        {
            lock (_seamlessReconnectLocker)
            {
                try
                {
                    if (_reconnectAllowed == false
                        || IsCompletelyDeleted
                        || ServerStatus != ServerConnectStatus.Connect)
                    {
                        return false;
                    }

                    if (deadSocket != webSocketPrivate)
                    {
                        // старый сокет, уже заменённый бесшовным реконнектом: его поздний OnClose игнорируем
                        SendLogMessage("Bybit WebSocket private: ignored close of stale socket", LogMessageType.System);
                        return true;
                    }

                    if (_lastPrivateReconnectTime != DateTime.MinValue
                        && _lastPrivateReconnectTime.AddSeconds(30) > DateTime.Now)
                    {
                        return true; // недавно уже пересоздавали — следующая попытка из watchdog
                    }

                    if (_privateReconnectAttempts >= 3)
                    {
                        SendLogMessage("Bybit private WebSocket: 3 seamless reconnect attempts failed. Full reconnect", LogMessageType.Error);
                        return false; // эскалация в полный реконнект через движок
                    }

                    _lastPrivateReconnectTime = DateTime.Now;
                    _privateReconnectAttempts++;

                    SendLogMessage($"Bybit private WebSocket seamless reconnect attempt {_privateReconnectAttempts}/3", LogMessageType.System);

                    WebSocket newSocket = CreatePrivateSocket();

                    DateTime timeEnd = DateTime.Now.AddSeconds(10);

                    while (newSocket.ReadyState != WebSocketState.Open)
                    {
                        Thread.Sleep(100);

                        if (timeEnd < DateTime.Now)
                        {
                            break;
                        }
                    }

                    if (newSocket.ReadyState != WebSocketState.Open)
                    {
                        SendLogMessage("Bybit private WebSocket seamless reconnect failed: socket not opened", LogMessageType.System);
                        ClosePrivateSocketQuietly(newSocket);
                        return true; // следующая попытка — из watchdog
                    }

                    WebSocket oldSocket = webSocketPrivate;
                    webSocketPrivate = newSocket;

                    if (oldSocket != null)
                    {
                        _lastMessageTimeBySocket.TryRemove(oldSocket, out _);
                        ClosePrivateSocketQuietly(oldSocket);
                    }

                    _privateReconnectAttempts = 0;

                    // auth и подписки order/execution уйдут из Opened-хука нового сокета автоматически
                    SendLogMessage("Bybit private WebSocket reconnected seamlessly", LogMessageType.System);

                    ForceCheckOrdersAfterReconnectEvent?.Invoke();

                    return true;
                }
                catch (Exception ex)
                {
                    SendLogMessage(ex.ToString(), LogMessageType.Error);
                    return true; // не усугубляем: попробуем ещё из watchdog
                }
            }
        }

        private void ClosePrivateSocketQuietly(WebSocket socket)
        {
            try
            {
                if (socket == null)
                {
                    return;
                }

                socket.OnMessage -= WebSocketPrivate_MessageReceived;
                socket.OnClose -= WebSocketPrivate_Closed;
                socket.OnError -= WebSocketPrivate_Error;
                socket.OnOpen -= WebSocketPrivate_Opened;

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

        #endregion  8

        #region 9 Security subscribe

        private List<string> SubscribeSecuritySpot = new List<string>();

        private List<string> SubscribeSecurityLinear = new List<string>();

        private List<string> SubscribeSecurityInverse = new List<string>();

        private List<string> SubscribedSecurityOption = new List<string>();

        private List<string> _subscribedOptionTradeBaseCoins = new List<string>();

        private RateGate _rateGateSubscribe = new RateGate(1, TimeSpan.FromMilliseconds(50));

        public void Subscribe(Security security)
        {
            try
            {
                _rateGateSubscribe.WaitToProceed();

                if (ServerStatus == ServerConnectStatus.Disconnect)
                {
                    return;
                }

                if (!security.Name.EndsWith(".P")
                    && !security.Name.EndsWith(".I") && security.SecurityType != SecurityType.Option)
                {
                    if (SubscribeSecuritySpot == null)
                    {
                        return;
                    }

                    for (int i = 0; i < SubscribeSecuritySpot.Count; i++)
                    {
                        if (SubscribeSecuritySpot[i].Equals(security.Name))
                        {
                            return;
                        }
                    }

                    SubscribeSecuritySpot.Add(security.Name);

                    if (_webSocketPublicSpot.Count == 0)
                    {
                        return;
                    }

                    BybitSocketWrapper wrapperSpot = _webSocketPublicSpot[_webSocketPublicSpot.Count - 1];

                    if (wrapperSpot.Socket.ReadyState == WebSocketState.Open
                        && SubscribeSecuritySpot.Count != 0
                        && SubscribeSecuritySpot.Count % 50 == 0)
                    {
                        // creating a new socket
                        BybitSocketWrapper newWrapper = CreateNewSpotPublicSocket();

                        DateTime timeEnd = DateTime.Now.AddSeconds(10);
                        while (newWrapper.Socket.ReadyState != WebSocketState.Open)
                        {
                            Thread.Sleep(1000);

                            if (timeEnd < DateTime.Now)
                            {
                                break;
                            }
                        }

                        if (newWrapper.Socket.ReadyState == WebSocketState.Open)
                        {
                            _webSocketPublicSpot.Add(newWrapper);
                            wrapperSpot = newWrapper;
                        }
                    }

                    if (wrapperSpot != null && wrapperSpot.Socket != null)
                    {
                        string tradeTopic = $"publicTrade.{security.Name}";
                        string depthTopic = $"orderbook.{marketDepthDeep}.{security.Name}";

                        wrapperSpot.Socket?.SendAsync($"{{\"req_id\": \"trade0001\",  \"op\": \"subscribe\", \"args\": [\"{tradeTopic}\" ] }}");
                        wrapperSpot.Socket?.SendAsync($"{{\"req_id\": \"trade0001\",  \"op\": \"subscribe\", \"args\": [\"{depthTopic}\" ] }}");

                        lock (wrapperSpot.SubscriptionsLocker)
                        {
                            wrapperSpot.Subscriptions.Add(tradeTopic);
                            wrapperSpot.Subscriptions.Add(depthTopic);
                        }
                        StampTopic(Category.spot, tradeTopic);
                        StampTopic(Category.spot, depthTopic);

                        if (_extendedMarketData)
                        {
                            string tickerTopic = $"tickers.{security.Name}";
                            wrapperSpot.Socket?.SendAsync($"{{\"req_id\": \"trade0001\",  \"op\": \"subscribe\", \"args\": [\"{tickerTopic}\" ] }}");
                            lock (wrapperSpot.SubscriptionsLocker)
                            {
                                wrapperSpot.Subscriptions.Add(tickerTopic);
                            }
                            StampTopic(Category.spot, tickerTopic);
                        }
                    }
                }
                else if (security.Name.EndsWith(".P") && security.SecurityType != SecurityType.Option)
                {
                    if (SubscribeSecurityLinear == null)
                    {
                        return;
                    }

                    for (int i = 0; i < SubscribeSecurityLinear.Count; i++)
                    {
                        if (SubscribeSecurityLinear[i].Equals(security.Name))
                        {
                            return;
                        }
                    }

                    SubscribeSecurityLinear.Add(security.Name);

                    if (_webSocketPublicLinear.Count == 0)
                    {
                        return;
                    }

                    BybitSocketWrapper wrapperLinear = _webSocketPublicLinear[_webSocketPublicLinear.Count - 1];

                    if (wrapperLinear.Socket.ReadyState == WebSocketState.Open
                        && SubscribeSecurityLinear.Count != 0
                        && SubscribeSecurityLinear.Count % 50 == 0)
                    {
                        BybitSocketWrapper newWrapper = CreateNewLinearPublicSocket();

                        DateTime timeEnd = DateTime.Now.AddSeconds(10);
                        while (newWrapper.Socket.ReadyState != WebSocketState.Open)
                        {
                            Thread.Sleep(1000);

                            if (timeEnd < DateTime.Now)
                            {
                                break;
                            }
                        }

                        if (newWrapper.Socket.ReadyState == WebSocketState.Open)
                        {
                            _webSocketPublicLinear.Add(newWrapper);
                            wrapperLinear = newWrapper;
                        }
                    }

                    if (wrapperLinear != null
                        && wrapperLinear.Socket != null)
                    {
                        string symbolName = security.Name.Replace(".P", "");
                        string tradeTopic = $"publicTrade.{symbolName}";
                        string depthTopic = $"orderbook.{marketDepthDeep}.{symbolName}";

                        // топики фиксируем до отправки: если сокет умрёт в момент подписки,
                        // seamless-реконнект восстановит подписки по этому списку
                        lock (wrapperLinear.SubscriptionsLocker)
                        {
                            wrapperLinear.Subscriptions.Add(tradeTopic);
                            wrapperLinear.Subscriptions.Add(depthTopic);
                        }
                        StampTopic(Category.linear, tradeTopic);
                        StampTopic(Category.linear, depthTopic);

                        if (wrapperLinear.Socket?.ReadyState == WebSocketState.Open)
                        {
                            wrapperLinear.Socket?.SendAsync($"{{\"req_id\": \"trade0001\",  \"op\": \"subscribe\", \"args\": [\"{tradeTopic}\" ] }}");
                            wrapperLinear.Socket?.SendAsync($"{{\"req_id\": \"trade0001\",  \"op\": \"subscribe\", \"args\": [\"{depthTopic}\" ] }}");
                        }

                        if (_extendedMarketData)
                        {
                            string tickerTopic = $"tickers.{symbolName}";
                            lock (wrapperLinear.SubscriptionsLocker)
                            {
                                wrapperLinear.Subscriptions.Add(tickerTopic);
                            }
                            StampTopic(Category.linear, tickerTopic);

                            if (wrapperLinear.Socket?.ReadyState == WebSocketState.Open)
                            {
                                wrapperLinear.Socket?.SendAsync($"{{\"req_id\": \"trade0001\",  \"op\": \"subscribe\", \"args\": [\"{tickerTopic}\" ] }}");
                            }

                            GetFundingData(symbolName);
                        }
                    }
                }
                else if (security.Name.EndsWith(".I") && security.SecurityType != SecurityType.Option)
                {
                    if (SubscribeSecurityInverse == null)
                    {
                        return;
                    }

                    for (int i = 0; i < SubscribeSecurityInverse.Count; i++)
                    {
                        if (SubscribeSecurityInverse[i].Equals(security.Name))
                        {
                            return;
                        }
                    }

                    SubscribeSecurityInverse.Add(security.Name);

                    if (_webSocketPublicInverse.Count == 0)
                    {
                        return;
                    }

                    BybitSocketWrapper wrapperInverse = _webSocketPublicInverse[_webSocketPublicInverse.Count - 1];

                    if (wrapperInverse.Socket.ReadyState == WebSocketState.Open
                        && SubscribeSecurityInverse.Count != 0
                        && SubscribeSecurityInverse.Count % 50 == 0)
                    {
                        BybitSocketWrapper newWrapper = CreateNewInversePublicSocket();

                        DateTime timeEnd = DateTime.Now.AddSeconds(10);
                        while (newWrapper.Socket.ReadyState != WebSocketState.Open)
                        {
                            Thread.Sleep(1000);

                            if (timeEnd < DateTime.Now)
                            {
                                break;
                            }
                        }

                        if (newWrapper.Socket.ReadyState == WebSocketState.Open)
                        {
                            _webSocketPublicInverse.Add(newWrapper);
                            wrapperInverse = newWrapper;
                        }
                    }

                    if (wrapperInverse != null
                        && wrapperInverse.Socket != null)
                    {
                        string symbolName = security.Name.Replace(".I", "");
                        string tradeTopic = $"publicTrade.{symbolName}";
                        string depthTopic = $"orderbook.{marketDepthDeep}.{symbolName}";

                        // топики фиксируем до отправки: если сокет умрёт в момент подписки,
                        // seamless-реконнект восстановит подписки по этому списку
                        lock (wrapperInverse.SubscriptionsLocker)
                        {
                            wrapperInverse.Subscriptions.Add(tradeTopic);
                            wrapperInverse.Subscriptions.Add(depthTopic);
                        }
                        StampTopic(Category.inverse, tradeTopic);
                        StampTopic(Category.inverse, depthTopic);

                        if (wrapperInverse.Socket?.ReadyState == WebSocketState.Open)
                        {
                            wrapperInverse.Socket?.SendAsync($"{{\"req_id\": \"trade0001\",  \"op\": \"subscribe\", \"args\": [\"{tradeTopic}\" ] }}");
                            wrapperInverse.Socket?.SendAsync($"{{\"req_id\": \"trade0001\",  \"op\": \"subscribe\", \"args\": [\"{depthTopic}\" ] }}");
                        }

                        if (_extendedMarketData)
                        {
                            string tickerTopic = $"tickers.{symbolName}";
                            lock (wrapperInverse.SubscriptionsLocker)
                            {
                                wrapperInverse.Subscriptions.Add(tickerTopic);
                            }
                            StampTopic(Category.inverse, tickerTopic);

                            if (wrapperInverse.Socket?.ReadyState == WebSocketState.Open)
                            {
                                wrapperInverse.Socket?.SendAsync($"{{\"req_id\": \"trade0001\",  \"op\": \"subscribe\", \"args\": [\"{tickerTopic}\" ] }}");
                            }
                        }
                    }
                }
                else if (security.SecurityType == SecurityType.Option)
                {
                    if (_useOptions == false)
                    {
                        return;
                    }

                    if (SubscribedSecurityOption == null)
                    {
                        return;
                    }

                    for (int i = 0; i < SubscribedSecurityOption.Count; i++)
                    {
                        if (SubscribedSecurityOption[i].Equals(security.Name))
                        {
                            return;
                        }
                    }

                    SubscribedSecurityOption.Add(security.Name);

                    if (_webSocketPublicOption.Count == 0)
                    {
                        return;
                    }

                    BybitSocketWrapper wrapperOption = _webSocketPublicOption[^1];

                    if (wrapperOption.Socket.ReadyState == WebSocketState.Open
                        && SubscribedSecurityOption.Count != 0
                        && SubscribedSecurityOption.Count % 50 == 0)
                    {
                        BybitSocketWrapper newWrapper = CreateNewOptionPublicSocket();

                        DateTime timeEnd = DateTime.Now.AddSeconds(10);
                        while (newWrapper.Socket.ReadyState != WebSocketState.Open)
                        {
                            Thread.Sleep(1000);

                            if (timeEnd < DateTime.Now)
                            {
                                break;
                            }
                        }

                        if (newWrapper.Socket.ReadyState == WebSocketState.Open)
                        {
                            _webSocketPublicOption.Add(newWrapper);
                            wrapperOption = newWrapper;
                        }
                    }

                    // Note: option uses baseCoin, e.g., publicTrade.BTC https://bybit-exchange.github.io/docs/v5/websocket/public/trade
                    string baseCoin = security.Name.Split('-')[0];

                    if (!_subscribedOptionTradeBaseCoins.Contains(baseCoin))
                    {
                        string optionTradeTopic = $"publicTrade.{baseCoin}";
                        wrapperOption.Socket.SendAsync($"{{\"req_id\": \"trade0001\",  \"op\": \"subscribe\", \"args\": [\"{optionTradeTopic}\" ] }}");
                        lock (wrapperOption.SubscriptionsLocker)
                        {
                            wrapperOption.Subscriptions.Add(optionTradeTopic);
                        }
                        StampTopic(Category.option, optionTradeTopic);
                        _subscribedOptionTradeBaseCoins.Add(baseCoin);
                    }

                    string optionDepthTopic = $"orderbook.{marketDepthDeepOption}.{security.NameId}";
                    wrapperOption.Socket.SendAsync($"{{\"req_id\": \"trade0001\",  \"op\": \"subscribe\", \"args\": [\"{optionDepthTopic}\" ] }}"); // only 25 or 100 for options
                    lock (wrapperOption.SubscriptionsLocker)
                    {
                        wrapperOption.Subscriptions.Add(optionDepthTopic);
                    }
                    StampTopic(Category.option, optionDepthTopic);

                    if (_extendedMarketData)
                    {
                        string optionTickerTopic = $"tickers.{security.NameId}";
                        wrapperOption.Socket.SendAsync($"{{\"req_id\": \"trade0001\",  \"op\": \"subscribe\", \"args\": [\"{optionTickerTopic}\" ] }}");
                        lock (wrapperOption.SubscriptionsLocker)
                        {
                            wrapperOption.Subscriptions.Add(optionTickerTopic);
                        }
                        StampTopic(Category.option, optionTickerTopic);
                    }
                }
            }
            catch (Exception ex)
            {
                SendLogMessage($"{ex.ToString()}", LogMessageType.Error);
            }
        }
        private void GetFundingData(string security)
        {
            try
            {
                Dictionary<string, object> parametrs = new Dictionary<string, object>();
                parametrs.Add("symbol", security);
                parametrs.Add("category", Category.linear);

                IRestResponse responseMessage = CreatePublicQuery(parametrs, Method.GET, "/v5/market/instruments-info");

                if (responseMessage.StatusCode == HttpStatusCode.OK)
                {
                    ResponseRestMessage<ArraySymbols> responseSymbols = JsonConvert.DeserializeObject<ResponseRestMessage<ArraySymbols>>(responseMessage.Content);

                    if (responseSymbols != null
                        && responseSymbols.retCode == "0"
                        && responseSymbols.retMsg == "OK")
                    {
                        Symbols item = responseSymbols.result.list[0];

                        string sec = item.symbol + ".P";

                        Funding data = new Funding();

                        data.SecurityNameCode = sec;
                        int.TryParse(item.fundingInterval, out data.FundingIntervalHours);
                        data.MaxFundingRate = item.upperFundingRate.ToDecimal();
                        data.MinFundingRate = item.lowerFundingRate.ToDecimal();
                        data.FundingIntervalHours = data.FundingIntervalHours / 60;

                        FundingUpdateEvent?.Invoke(data);
                    }
                    else
                    {
                        SendLogMessage($"GetFundingData> error. Code: {responseSymbols.retCode}\n"
                            + $"Message: {responseSymbols.retMsg}", LogMessageType.Error);
                    }
                }
                else
                {
                    // StatusCode == 0 — транспортный обрыв (сеть легла): не логируем, это следствие, а не ошибка коннектора
                    if (responseMessage.StatusCode != 0)
                    {
                        SendLogMessage($"GetFundingData> error.. Code: {responseMessage.StatusCode} || msg: {responseMessage.Content}", LogMessageType.Error);
                    }
                }
            }
            catch (Exception ex)
            {
                SendLogMessage($"GetFundingData error. {ex.ToString()}", LogMessageType.Error);
            }
        }

        private void DisposePrivateWebSocket()
        {
            if (webSocketPrivate != null)
            {
                try
                {
                    if (webSocketPrivate.ReadyState == WebSocketState.Open)
                    {
                        // unsubscribe from a stream
                        webSocketPrivate.SendAsync("{\"req_id\": \"order_1\", \"op\": \"unsubscribe\",\"args\": [\"order\"]}");
                        webSocketPrivate.SendAsync("{\"req_id\": \"ticketInfo_1\", \"op\": \"unsubscribe\", \"args\": [ \"ticketInfo\"]}");
                    }
                    webSocketPrivate.OnMessage -= WebSocketPrivate_MessageReceived;
                    webSocketPrivate.OnClose -= WebSocketPrivate_Closed;
                    webSocketPrivate.OnError -= WebSocketPrivate_Error;
                    webSocketPrivate.OnOpen -= WebSocketPrivate_Opened;

                    webSocketPrivate.CloseAsync();
                    webSocketPrivate.Dispose();
                    webSocketPrivate = null;
                }
                catch (Exception ex)
                {
                    SendLogMessage($"{ex.ToString()}", LogMessageType.Error);
                }
            }
            webSocketPrivate = null;
            concurrentQueueMessagePrivateWebSocket = null;
        }
        private void DisposePublicWebSocket()
        {
            DisposePublicPool(_webSocketPublicSpot, WebSocketPublic_MessageReceivedSpot);
            DisposePublicPool(_webSocketPublicLinear, WebSocketPublic_MessageReceivedLinear);
            DisposePublicPool(_webSocketPublicInverse, WebSocketPublicInverse_OnMessage);
            DisposePublicPool(_webSocketPublicOption, WebSocketPublicOption_OnMessage);

            _orderBooksSpot.Clear();
            concurrentQueueMessagePublicWebSocket = null;
            _concurrentQueueMessageOrderBookSpot = null;
        }

        private void DisposePublicPool(List<BybitSocketWrapper> pool, Action<object, MessageEventArgs> onMessageHandler)
        {
            try
            {
                for (int i = 0; i < pool.Count; i++)
                {
                    BybitSocketWrapper wrapper = pool[i];
                    WebSocket socket = wrapper.Socket;

                    if (socket == null)
                    {
                        continue;
                    }

                    socket.OnOpen -= WebSocketPublic_Opened;
                    socket.OnMessage -= onMessageHandler;
                    socket.OnError -= WebSocketPublic_Error;
                    socket.OnClose -= WebSocketPublic_Closed;

                    try
                    {
                        if (socket.ReadyState == WebSocketState.Open
                            && wrapper.Subscriptions.Count > 0)
                        {
                            SendSubscriptionsBatched(socket, wrapper.Subscriptions, "unsubscribe");
                        }
                    }
                    catch (Exception ex)
                    {
                        SendLogMessage(ex.ToString(), LogMessageType.Error);
                    }

                    if (socket.ReadyState == WebSocketState.Open)
                    {
                        socket.CloseAsync();
                    }

                    socket.Dispose();
                    wrapper.Socket = null;
                }

                pool.Clear();
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void SendSubscriptionsBatched(WebSocket socket, List<string> topics, string op)
        {
            for (int i = 0; i < topics.Count; i += 10)
            {
                // до 10 топиков в одном сообщении — лимит Bybit на один subscribe/unsubscribe-запрос
                int count = Math.Min(10, topics.Count - i);
                string args = "";

                for (int j = 0; j < count; j++)
                {
                    args += "\"" + topics[i + j] + "\",";
                }

                args = args.TrimEnd(',');

                socket.SendAsync($"{{\"op\":\"{op}\",\"args\":[{args}]}}");
            }
        }

        public bool SubscribeNews()
        {
            return false;
        }

        public event Action<News> NewsEvent { add { } remove { } }

        #endregion 9

        #region 10 WebSocket parsing the messages

        public ServerParameterBool UseFullMarketDepth;

        private void ThreadPublicMessageReader()
        {
            while (true)
            {
                try
                {
                    if (concurrentQueueMessagePublicWebSocket == null
                        || concurrentQueueMessagePublicWebSocket.IsEmpty)
                    {
                        if (IsCompletelyDeleted == true)
                        {
                            return;
                        }

                        Thread.Sleep(1);
                    }
                    else
                    {
                        if (!concurrentQueueMessagePublicWebSocket.TryDequeue(out string _message))
                        {
                            continue;
                        }

                        Category category = Category.linear;
                        string message = _message;

                        if (_message.EndsWith(".SPOT"))
                        {
                            category = Category.spot;
                            message = _message.Replace("}.SPOT", "}");
                        }

                        if (_message.EndsWith(".INVERSE"))
                        {
                            category = Category.inverse;
                            message = _message.Replace("}.INVERSE", "}");
                        }

                        if (_message.EndsWith(".OPTION"))
                        {
                            category = Category.option;
                            message = _message.Replace("}.OPTION", "}");
                        }

                        if (message.StartsWith("{\"topic\":\"orderbook"))
                        {
                            ResponseWebSocketMessage<ResponseOrderBook> md =
                                 JsonConvert.DeserializeAnonymousType(message, new ResponseWebSocketMessage<ResponseOrderBook>());

                            if (category == Category.spot)
                            {
                                _concurrentQueueMessageOrderBookSpot?.Enqueue(md);
                            }
                            else if (category == Category.linear)
                            {
                                _concurrentQueueMessageOrderBookLinear.Enqueue(md);
                            }
                            else if (category == Category.inverse)
                            {
                                _concurrentQueueMessageOrderBookInverse.Enqueue(md);
                            }
                            else if (category == Category.option)
                            {
                                _concurrentQueueMessageOrderBookOption.Enqueue(md);
                            }

                            continue;
                        }
                        else if (message.StartsWith("{\"topic\":\"publicTrade"))
                        {
                            if (category == Category.spot)
                            {
                                _concurrentQueueTradesSpot.Enqueue(message);
                            }
                            else if (category == Category.linear)
                            {
                                _concurrentQueueTradesLinear.Enqueue(message);
                            }
                            else if (category == Category.inverse)
                            {
                                _concurrentQueueTradesInverse.Enqueue(message);
                            }
                            else if (category == Category.option)
                            {
                                _concurrentQueueTradesOption.Enqueue(message);
                            }

                            continue;
                        }
                        else if (message.StartsWith("{\"topic\":\"tickers"))
                        {
                            if (category == Category.linear)
                            {
                                _concurrentQueueTickersLinear.Enqueue(message);
                            }
                            else if (category == Category.inverse)
                            {
                                _concurrentQueueTickersInverse.Enqueue(message);
                            }
                            else if (category == Category.spot)
                            {
                                _concurrentQueueTickersSpot.Enqueue(message);
                            }
                            else if (category == Category.option)
                            {
                                _concurrentQueueTickersOption.Enqueue(message);
                            }

                            continue;
                        }

                        SubscribeMessage subscribeMessage =
                           JsonConvert.DeserializeAnonymousType(message, new SubscribeMessage());

                        if (subscribeMessage.op == "pong")
                        {
                            continue;
                        }

                        if (subscribeMessage.op != null)
                        {
                            if (subscribeMessage.success == "false")
                            {
                                if (subscribeMessage.ret_msg.Contains("already"))
                                {
                                    continue;
                                }
                                SendLogMessage("WebSocket Error: " + subscribeMessage.ret_msg, LogMessageType.Error);
                            }

                            continue;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Thread.Sleep(3000);
                    SendLogMessage(ex.ToString(), LogMessageType.Error);
                }
            }
        }

        private void ThreadPrivateMessageReader()
        {
            while (true)
            {
                try
                {
                    if (concurrentQueueMessagePrivateWebSocket == null
                        || concurrentQueueMessagePrivateWebSocket.IsEmpty)
                    {
                        if (IsCompletelyDeleted == true)
                        {
                            return;
                        }

                        Thread.Sleep(1);
                    }
                    else
                    {
                        if (!concurrentQueueMessagePrivateWebSocket.TryDequeue(out string message))
                        {
                            continue;
                        }

                        SubscribeMessage subscribeMessage =
                           JsonConvert.DeserializeAnonymousType(message, new SubscribeMessage());

                        if (subscribeMessage.op == "pong")
                        {
                            continue;
                        }

                        if (subscribeMessage.op == "auth")
                        {
                            if (subscribeMessage.success != null
                                && subscribeMessage.success.ToLower() == "false")
                            {
                                // ошибка авторизации приватного потока — логируем причину и уходим в реконнект
                                SendLogMessage("Bybit WebSocket private auth error: " + subscribeMessage.ret_msg, LogMessageType.Error);
                                Disconnect();
                            }

                            continue;
                        }

                        ResponseWebSocketMessage<object> response =
                          JsonConvert.DeserializeAnonymousType(message, new ResponseWebSocketMessage<object>());

                        if (response.topic != null)
                        {
                            if (response.topic.Contains("execution"))
                            {
                                UpdateMyTrade(message);
                                continue;
                            }
                            else if (response.topic.Contains("order"))
                            {
                                UpdateOrder(message);
                                continue;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Thread.Sleep(3000);
                    SendLogMessage(ex.ToString(), LogMessageType.Error);
                }
            }
        }

        private void UpdateMyTrade(string message)
        {
            try
            {
                ResponseWebSocketMyMessage<List<ResponseMyTrades>> responseMyTrades = JsonConvert.DeserializeAnonymousType(message, new ResponseWebSocketMyMessage<List<ResponseMyTrades>>());

                for (int i = 0; i < responseMyTrades.data.Count; i++)
                {
                    string execType = responseMyTrades.data[i].execType;

                    // в потоке execution приходят не только сделки, но и Funding/Delivery/MovePosition и т.п. — их пропускаем
                    if (execType != null
                        && execType != "Trade"
                        && execType != "AdlTrade"
                        && execType != "BustTrade"
                        && execType != "Settle")
                    {
                        continue;
                    }

                    MyTrade myTrade = new MyTrade();

                    if (responseMyTrades.data[i].category == Category.spot.ToString())
                    {
                        myTrade.SecurityNameCode = responseMyTrades.data[i].symbol;
                    }
                    else if (responseMyTrades.data[i].category == Category.linear.ToString())
                    {
                        myTrade.SecurityNameCode = responseMyTrades.data[i].symbol + ".P";
                    }
                    else if (responseMyTrades.data[i].category == Category.inverse.ToString())
                    {
                        myTrade.SecurityNameCode = responseMyTrades.data[i].symbol + ".I";
                    }
                    else
                    {
                        myTrade.SecurityNameCode = responseMyTrades.data[i].symbol;
                    }

                    myTrade.Time = TimeManager.GetDateTimeFromTimeStamp(Convert.ToInt64(responseMyTrades.data[i].execTime));
                    myTrade.NumberOrderParent = responseMyTrades.data[i].orderId;
                    myTrade.NumberTrade = responseMyTrades.data[i].execId;
                    myTrade.Price = responseMyTrades.data[i].execPrice.ToDecimal();
                    myTrade.Side = responseMyTrades.data[i].side.ToUpper().Equals("BUY") ? Side.Buy : Side.Sell;

                    if (responseMyTrades.data[i].category == Category.spot.ToString() && myTrade.Side == Side.Buy && !string.IsNullOrWhiteSpace(responseMyTrades.data[i].execFee))   // The spot commission for purchases is taken from the purchased coin.
                    {
                        myTrade.Volume = responseMyTrades.data[i].execQty.ToDecimal() - responseMyTrades.data[i].execFee.ToDecimal();
                        int decimalVolum = GetVolumeDecimals(myTrade.SecurityNameCode);
                        if (decimalVolum > 0)
                        {
                            myTrade.Volume = Math.Floor(myTrade.Volume * (decimal)Math.Pow(10, decimalVolum)) / (decimal)Math.Pow(10, decimalVolum);
                        }
                    }
                    else
                    {
                        myTrade.Volume = responseMyTrades.data[i].execQty.ToDecimal();
                    }

                    LogTradeInFullLog(myTrade, "WebSocket execution");

                    MyTradeEvent?.Invoke(myTrade);
                }
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private Dictionary<string, int> _volumeDecimalsBySecurity = new Dictionary<string, int>();

        private int GetVolumeDecimals(string security)
        {
            int decimals;

            if (_volumeDecimalsBySecurity.TryGetValue(security, out decimals))
            {
                return decimals;
            }

            return 0;
        }

        private void UpdateOrder(string message)
        {
            try
            {
                ResponseWebSocketMyMessage<List<ResponseOrder>> responseMyTrades = JsonConvert.DeserializeAnonymousType(message, new ResponseWebSocketMyMessage<List<ResponseOrder>>());

                for (int i = 0; i < responseMyTrades.data.Count; i++)
                {
                    OrderStateType stateType = OrderStateType.None;

                    stateType = responseMyTrades.data[i].orderStatus.ToUpper() switch
                    {
                        "CREATED" => OrderStateType.Active,
                        "NEW" => OrderStateType.Active,
                        "ORDER_NEW" => OrderStateType.Active,
                        "UNTRIGGERED" => OrderStateType.Active,
                        "PARTIALLYFILLED" => OrderStateType.Partial,
                        "FILLED" => OrderStateType.Done,
                        "ORDER_FILLED" => OrderStateType.Done,
                        "CANCELLED" => OrderStateType.Cancel,
                        "ORDER_CANCELLED" => OrderStateType.Cancel,
                        "PARTIALLYFILLEDCANCELED" => OrderStateType.Cancel,
                        "DEACTIVATED" => OrderStateType.Cancel,
                        "REJECTED" => OrderStateType.Fail,
                        "ORDER_REJECTED" => OrderStateType.Fail,
                        "ORDER_FAILED" => OrderStateType.Fail,
                        _ => OrderStateType.Cancel,
                    };

                    Order newOrder = new Order();

                    if (responseMyTrades.data[i].category.ToLower() == Category.spot.ToString())
                    {
                        newOrder.SecurityNameCode = responseMyTrades.data[i].symbol;
                    }
                    else if (responseMyTrades.data[i].category.ToLower() == Category.inverse.ToString())
                    {
                        newOrder.SecurityNameCode = responseMyTrades.data[i].symbol + ".I";
                    }
                    else if (responseMyTrades.data[i].category.ToLower() == Category.linear.ToString())
                    {
                        newOrder.SecurityNameCode = responseMyTrades.data[i].symbol + ".P";
                    }
                    else
                    {
                        newOrder.SecurityNameCode = responseMyTrades.data[i].symbol;
                    }

                    newOrder.TimeCreate = TimeManager.GetDateTimeFromTimeStamp(Convert.ToInt64(responseMyTrades.data[i].createdTime));

                    if (stateType == OrderStateType.Active)
                    {
                        newOrder.TimeCallBack = TimeManager.GetDateTimeFromTimeStamp(Convert.ToInt64(responseMyTrades.data[i].updatedTime));
                    }

                    if (stateType == OrderStateType.Cancel)
                    {
                        newOrder.TimeCancel = TimeManager.GetDateTimeFromTimeStamp(Convert.ToInt64(responseMyTrades.data[i].updatedTime));
                    }

                    try
                    {
                        if (string.IsNullOrEmpty(responseMyTrades.data[i].orderLinkId) == false)
                        {
                            newOrder.NumberUser = Convert.ToInt32(responseMyTrades.data[i].orderLinkId);
                        }
                    }
                    catch
                    {
                        // ignore
                    }

                    newOrder.TypeOrder = responseMyTrades.data[i].orderType.ToLower() == "market" ? OrderPriceType.Market : OrderPriceType.Limit;
                    newOrder.NumberMarket = responseMyTrades.data[i].orderId;

                    if (responseMyTrades.data[i].cumExecQty != null)
                    {
                        // как и в REST-пути GetOrders — исполненный объём берём из cumExecQty
                        newOrder.VolumeExecute = responseMyTrades.data[i].cumExecQty.ToDecimal();
                    }
                    newOrder.Side = responseMyTrades.data[i].side.ToUpper().Contains("BUY") ? Side.Buy : Side.Sell;
                    newOrder.State = stateType;

                    newOrder.Price = responseMyTrades.data[i].price.ToDecimal();
                    newOrder.Volume = responseMyTrades.data[i].qty.ToDecimal();
                    newOrder.ServerType = ServerType.Bybit;
                    newOrder.PortfolioNumber = "BybitUNIFIED";

                    LogOrderInFullLog(newOrder, "WebSocket order");

                    MyOrderEvent?.Invoke(newOrder);
                }
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void ThreadMessageReaderOrderBookSpot()
        {
            Category category = Category.spot;

            while (true)
            {
                try
                {
                    if (_concurrentQueueMessageOrderBookSpot == null
                        || _concurrentQueueMessageOrderBookSpot.IsEmpty)
                    {
                        if (IsCompletelyDeleted == true)
                        {
                            return;
                        }

                        Thread.Sleep(1);
                    }
                    else
                    {
                        ResponseWebSocketMessage<ResponseOrderBook> message;

                        if (!_concurrentQueueMessageOrderBookSpot.TryDequeue(out message))
                        {
                            Thread.Sleep(1);
                            continue;
                        }

                        UpdateOrderBook(message, category);

                        while (_concurrentQueueMessageOrderBookSpot?.Count > 50000)
                        {
                            _concurrentQueueMessageOrderBookSpot.TryDequeue(out message);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Thread.Sleep(5000);
                    SendLogMessage(ex.ToString(), LogMessageType.Error);
                }
            }
        }

        private void ThreadMessageReaderOrderBookInverse()
        {
            Category category = Category.inverse;

            while (true)
            {
                try
                {
                    if (_concurrentQueueMessageOrderBookInverse == null
                        || _concurrentQueueMessageOrderBookInverse.IsEmpty)
                    {
                        if (IsCompletelyDeleted == true)
                        {
                            return;
                        }

                        Thread.Sleep(1);
                    }
                    else
                    {
                        ResponseWebSocketMessage<ResponseOrderBook> message;

                        if (!_concurrentQueueMessageOrderBookInverse.TryDequeue(out message))
                        {
                            Thread.Sleep(1);
                            continue;
                        }

                        UpdateOrderBook(message, category);

                        while (_concurrentQueueMessageOrderBookInverse?.Count > 50000)
                        {
                            _concurrentQueueMessageOrderBookInverse.TryDequeue(out message);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Thread.Sleep(5000);
                    SendLogMessage(ex.ToString(), LogMessageType.Error);
                }
            }
        }

        private void ThreadMessageReaderOrderBookLinear()
        {
            Category category = Category.linear;

            while (true)
            {
                try
                {
                    if (_concurrentQueueMessageOrderBookLinear == null
                        || _concurrentQueueMessageOrderBookLinear.IsEmpty)
                    {
                        if (IsCompletelyDeleted == true)
                        {
                            return;
                        }

                        Thread.Sleep(1);
                    }
                    else
                    {
                        ResponseWebSocketMessage<ResponseOrderBook> message;

                        if (!_concurrentQueueMessageOrderBookLinear.TryDequeue(out message))
                        {
                            Thread.Sleep(1);
                            continue;
                        }

                        UpdateOrderBook(message, category);

                        while (_concurrentQueueMessageOrderBookLinear.Count > 50000)
                        {
                            _concurrentQueueMessageOrderBookLinear.TryDequeue(out message);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Thread.Sleep(5000);
                    SendLogMessage(ex.ToString(), LogMessageType.Error);
                }
            }
        }

        private void ThreadMessageReaderOrderBookOption()
        {
            Category category = Category.option;

            while (true)
            {
                try
                {
                    if (_concurrentQueueMessageOrderBookOption == null
                        || _concurrentQueueMessageOrderBookOption.IsEmpty)
                    {
                        if (IsCompletelyDeleted == true)
                        {
                            return;
                        }

                        Thread.Sleep(1);
                    }
                    else
                    {
                        ResponseWebSocketMessage<ResponseOrderBook> message;

                        if (!_concurrentQueueMessageOrderBookOption.TryDequeue(out message))
                        {
                            Thread.Sleep(1);
                            continue;
                        }

                        UpdateOrderBook(message, category);

                        while (_concurrentQueueMessageOrderBookOption.Count > 50000)
                        {
                            _concurrentQueueMessageOrderBookOption.TryDequeue(out message);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Thread.Sleep(5000);
                    SendLogMessage(ex.ToString(), LogMessageType.Error);
                }
            }
        }

        private ConcurrentQueue<ResponseWebSocketMessage<ResponseOrderBook>> _concurrentQueueMessageOrderBookSpot;
        private ConcurrentQueue<ResponseWebSocketMessage<ResponseOrderBook>> _concurrentQueueMessageOrderBookLinear;
        private ConcurrentQueue<ResponseWebSocketMessage<ResponseOrderBook>> _concurrentQueueMessageOrderBookInverse;
        private ConcurrentQueue<ResponseWebSocketMessage<ResponseOrderBook>> _concurrentQueueMessageOrderBookOption;

        private Dictionary<string, BybitOrderBookKeeper> _orderBooksSpot = new Dictionary<string, BybitOrderBookKeeper>();
        private Dictionary<string, BybitOrderBookKeeper> _orderBooksLinear = new Dictionary<string, BybitOrderBookKeeper>();
        private Dictionary<string, BybitOrderBookKeeper> _orderBooksInverse = new Dictionary<string, BybitOrderBookKeeper>();
        private Dictionary<string, BybitOrderBookKeeper> _orderBooksOption = new Dictionary<string, BybitOrderBookKeeper>();

        private void UpdateOrderBook(ResponseWebSocketMessage<ResponseOrderBook> responseDepth, Category category)
        {
            try
            {
                string[] topic = responseDepth.topic.Split('.');
                string sec = topic[2];

                if (category == Category.linear)
                {
                    sec = sec + ".P";
                }
                else if (category == Category.inverse)
                {
                    sec = sec + ".I";
                }

                Dictionary<string, BybitOrderBookKeeper> books = GetOrderBookStorage(category);

                BybitOrderBookKeeper keeper;

                if (books.TryGetValue(sec, out keeper) == false)
                {
                    keeper = new BybitOrderBookKeeper();
                    books.Add(sec, keeper);
                }

                long updateId = 0;
                long.TryParse(responseDepth.data.u, out updateId);

                bool isSnapshot = responseDepth.type == "snapshot" || updateId == 1;

                if (isSnapshot)
                {
                    // u=1 — рестарт фид-сервиса биржи, сообщение заменяет локальный стакан целиком
                    keeper.Reset();
                }

                keeper.ApplyLevels(responseDepth.data.b, true);
                keeper.ApplyLevels(responseDepth.data.a, false);

                MarketDepth marketDepth = keeper.GetMarketDepth(sec);

                if (marketDepth.Asks.Count == 0
                    || marketDepth.Bids.Count == 0)
                {
                    return;
                }

                marketDepth.Time = TimeManager.GetDateTimeFromTimeStamp((long)responseDepth.ts.ToDecimal());

                if (keeper.LastTime != DateTime.MinValue
                    && keeper.LastTime >= marketDepth.Time)
                {
                    marketDepth.Time = keeper.LastTime.AddTicks(1);
                }

                keeper.LastTime = marketDepth.Time;

                if (UseFullMarketDepth.Value == true)
                {
                    MarketDepthEvent?.Invoke(marketDepth.GetCopy());
                }
                else
                {
                    MarketDepthEvent?.Invoke(marketDepth.GetCopy(1));
                }
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private Dictionary<string, BybitOrderBookKeeper> GetOrderBookStorage(Category category)
        {
            if (category == Category.spot)
            {
                return _orderBooksSpot;
            }

            if (category == Category.inverse)
            {
                return _orderBooksInverse;
            }

            if (category == Category.option)
            {
                return _orderBooksOption;
            }

            return _orderBooksLinear;
        }

        public event Action<MarketDepth> MarketDepthEvent;

        private ConcurrentQueue<string> _concurrentQueueTradesSpot = new ConcurrentQueue<string>();

        private ConcurrentQueue<string> _concurrentQueueTradesLinear = new ConcurrentQueue<string>();

        private ConcurrentQueue<string> _concurrentQueueTradesInverse = new ConcurrentQueue<string>();

        private ConcurrentQueue<string> _concurrentQueueTradesOption = new ConcurrentQueue<string>();

        private void ThreadMessageReaderTradesSpot()
        {
            Category category = Category.spot;

            while (true)
            {
                try
                {
                    if (ServerStatus != ServerConnectStatus.Connect)
                    {
                        Thread.Sleep(3000);
                    }

                    if (_concurrentQueueTradesSpot != null
                        && _concurrentQueueTradesSpot.IsEmpty == false)
                    {
                        if (_concurrentQueueTradesSpot.TryDequeue(out string message))
                        {
                            UpdateTrade(message, category);
                        }
                    }
                    else if (_concurrentQueueTickersSpot != null
                    && _concurrentQueueTickersSpot.IsEmpty == false)
                    {
                        if (_concurrentQueueTickersSpot.TryDequeue(out string message2))
                        {
                            UpdateTicker(message2, category);
                        }
                    }
                    else
                    {
                        Thread.Sleep(1);
                    }
                }
                catch (Exception ex)
                {
                    Thread.Sleep(5000);
                    SendLogMessage(ex.ToString(), LogMessageType.Error);
                }
            }
        }

        private void ThreadMessageReaderTradesLinear()
        {
            Category category = Category.linear;

            while (true)
            {
                try
                {
                    if (ServerStatus != ServerConnectStatus.Connect)
                    {
                        Thread.Sleep(3000);
                    }

                    if (_concurrentQueueTradesLinear != null
                        && _concurrentQueueTradesLinear.IsEmpty == false)
                    {
                        if (_concurrentQueueTradesLinear.TryDequeue(out string message))
                        {
                            UpdateTrade(message, category);
                        }
                    }
                    else if (_concurrentQueueTickersLinear != null
                    && _concurrentQueueTickersLinear.IsEmpty == false)
                    {
                        if (_concurrentQueueTickersLinear.TryDequeue(out string message2))
                        {
                            UpdateTicker(message2, category);
                        }
                    }
                    else
                    {
                        Thread.Sleep(1);
                    }
                }
                catch (Exception ex)
                {
                    Thread.Sleep(5000);
                    SendLogMessage(ex.ToString(), LogMessageType.Error);
                }
            }
        }

        private void ThreadMessageReaderTradesInverse()
        {
            Category category = Category.inverse;

            while (true)
            {
                try
                {
                    if (ServerStatus != ServerConnectStatus.Connect)
                    {
                        Thread.Sleep(3000);
                    }

                    if (_concurrentQueueTradesInverse != null
                       && _concurrentQueueTradesInverse.IsEmpty == false)
                    {
                        if (_concurrentQueueTradesInverse.TryDequeue(out string message))
                        {
                            UpdateTrade(message, category);
                        }
                    }
                    else if (_concurrentQueueTickersInverse != null
                    && _concurrentQueueTickersInverse.IsEmpty == false)
                    {
                        if (_concurrentQueueTickersInverse.TryDequeue(out string message2))
                        {
                            UpdateTicker(message2, category);
                        }
                    }
                    else
                    {
                        Thread.Sleep(1);
                    }
                }
                catch (Exception ex)
                {
                    Thread.Sleep(5000);
                    SendLogMessage(ex.ToString(), LogMessageType.Error);
                }
            }
        }

        private void ThreadMessageReaderTradesOption()
        {
            Category category = Category.option;

            while (true)
            {
                try
                {
                    if (ServerStatus != ServerConnectStatus.Connect)
                    {
                        Thread.Sleep(3000);
                    }

                    if (_concurrentQueueTradesOption != null
                       && _concurrentQueueTradesOption.IsEmpty == false)
                    {
                        if (_concurrentQueueTradesOption.TryDequeue(out string message))
                        {
                            UpdateTrade(message, category);
                        }
                    }
                    else if (_concurrentQueueTickersOption != null
                    && _concurrentQueueTickersOption.IsEmpty == false)
                    {
                        if (_concurrentQueueTickersOption.TryDequeue(out string message2))
                        {
                            UpdateTicker(message2, category);
                        }
                    }
                    else
                    {
                        Thread.Sleep(1);
                    }
                }
                catch (Exception ex)
                {
                    Thread.Sleep(5000);
                    SendLogMessage(ex.ToString(), LogMessageType.Error);
                }
            }
        }

        private void UpdateTrade(string message, Category category)
        {
            try
            {
                ResponseWebSocketMessageList<ResponseTrade> responseTrade =
                               JsonConvert.DeserializeAnonymousType(message, new ResponseWebSocketMessageList<ResponseTrade>());

                for (int i = 0; i < responseTrade.data.Count; i++)
                {
                    ResponseTrade item = responseTrade.data[i];
                    {
                        Trade trade = new Trade();
                        trade.Id = item.i;
                        trade.Time = TimeManager.GetDateTimeFromTimeStamp((long)item.T.ToDecimal());
                        trade.Price = item.p.ToDecimal();
                        trade.Volume = item.v.ToDecimal();
                        trade.Side = item.S == "Buy" ? Side.Buy : Side.Sell;

                        if (item.L != null)     // L string Direction of price change.Unique field for future
                        {
                            if (category == Category.linear)
                            {
                                trade.SecurityNameCode = item.s + ".P";
                            }
                            else if (category == Category.inverse)
                            {
                                trade.SecurityNameCode = item.s + ".I";
                            }
                        }
                        else
                        {
                            trade.SecurityNameCode = item.s;
                        }

                        if (_extendedMarketData && category != Category.spot)
                        {
                            trade.OpenInterest = GetOpenInterest(trade.SecurityNameCode);
                        }

                        NewTradesEvent?.Invoke(trade);
                    }
                }
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private decimal GetOpenInterest(string securityNameCode)
        {
            Tickers ticker;

            if (_allTickers.TryGetValue(securityNameCode, out ticker))
            {
                return ticker.OpenInterest.ToDecimal();
            }

            return 0;
        }

        private ConcurrentQueue<string> _concurrentQueueTickersLinear = new ConcurrentQueue<string>();

        private ConcurrentQueue<string> _concurrentQueueTickersInverse = new ConcurrentQueue<string>();

        private ConcurrentQueue<string> _concurrentQueueTickersSpot = new ConcurrentQueue<string>();

        private ConcurrentQueue<string> _concurrentQueueTickersOption = new ConcurrentQueue<string>();

        private ConcurrentDictionary<string, Tickers> _allTickers = new ConcurrentDictionary<string, Tickers>();

        private void UpdateTicker(string message, Category category)
        {
            try
            {
                ResponseWebSocketMessage<ResponseTicker> responseTicker =
                                 JsonConvert.DeserializeAnonymousType(message, new ResponseWebSocketMessage<ResponseTicker>());

                if (responseTicker == null
                    || responseTicker.data == null)
                {
                    return;
                }

                Tickers tickers = new Tickers();

                if (category == Category.linear)
                {
                    tickers.SecurityName = responseTicker.data.symbol + ".P";
                }
                else if (category == Category.inverse)
                {
                    tickers.SecurityName = responseTicker.data.symbol + ".I";
                }
                else if (category == Category.spot)
                {
                    tickers.SecurityName = responseTicker.data.symbol;
                }
                else if (category == Category.option)
                {
                    tickers.SecurityName = responseTicker.data.symbol;

                    Security sec = _securities.Find(sec => sec.Name == responseTicker.data.symbol);

                    if (sec == null)
                    {
                        // бумага не найдена в загруженном списке — греки по ней не отдаём
                        SendLogMessage($"UpdateTicker>. Security not found: {responseTicker.data.symbol}", LogMessageType.Error);
                        return;
                    }

                    OptionMarketDataForConnector data = new OptionMarketDataForConnector();

                    data.SecurityName = responseTicker.data.symbol;
                    data.UnderlyingAsset = sec.UnderlyingAsset;

                    data.Delta = responseTicker.data.delta;
                    data.Gamma = responseTicker.data.gamma;
                    data.Vega = responseTicker.data.vega;
                    data.Theta = responseTicker.data.theta;
                    data.TimeCreate = responseTicker.ts;
                    data.BidIV = responseTicker.data.bidIv;
                    data.AskIV = responseTicker.data.askIv;
                    data.MarkIV = responseTicker.data.markPriceIv;
                    data.OpenInterest = responseTicker.data.openInterest;
                    data.MarkPrice = responseTicker.data.markPrice;
                    data.UnderlyingPrice = responseTicker.data.underlyingPrice;

                    AdditionalMarketDataEvent?.Invoke(data);
                }

                if (responseTicker.data.openInterestValue != null)
                {
                    tickers.OpenInterest = responseTicker.data.openInterestValue;
                    _allTickers[tickers.SecurityName] = tickers;
                }

                ResponseTicker item = responseTicker.data;

                // funding есть только у перпетуалов (linear/inverse); у спота и опционов этих полей в тикере нет
                if (category == Category.linear
                    || category == Category.inverse)
                {
                    Funding funding = new Funding();

                    funding.SecurityNameCode = tickers.SecurityName;
                    funding.CurrentValue = item.fundingRate.ToDecimal() * 100;
                    funding.NextFundingTime = TimeManager.GetDateTimeFromTimeStamp((long)item.nextFundingTime.ToDecimal());
                    funding.TimeUpdate = TimeManager.GetDateTimeFromTimeStamp((long)responseTicker.ts.ToDecimal());

                    FundingUpdateEvent?.Invoke(funding);
                }

                SecurityVolumes volume = new SecurityVolumes();

                volume.SecurityNameCode = tickers.SecurityName;
                volume.Volume24h = item.volume24h.ToDecimal();
                volume.Volume24hUSDT = item.turnover24h.ToDecimal();

                Volume24hUpdateEvent?.Invoke(volume);
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        public event Action<Order> MyOrderEvent;

        public event Action<MyTrade> MyTradeEvent;

        public event Action<OptionMarketDataForConnector> AdditionalMarketDataEvent;

        public event Action<Trade> NewTradesEvent;

        public event Action<Funding> FundingUpdateEvent;

        public event Action<SecurityVolumes> Volume24hUpdateEvent;

        #endregion 10

        #region 11 Trade

        public void SendOrder(Order order)
        {
            try
            {
                if (order.TypeOrder == OrderPriceType.Iceberg)
                {
                    SendLogMessage("Bybit doesn't support iceberg orders", LogMessageType.Error);
                    return;
                }

                // заведомо мёртвые ордера отсекаем локально, не тратя обращение к бирже
                if (order.Volume <= 0)
                {
                    SendLogMessage($"SendOrder>. Order with zero volume rejected: {order.SecurityNameCode}, volume {order.Volume}", LogMessageType.Error);
                    CreateOrderFail(order);
                    return;
                }

                if (order.TypeOrder == OrderPriceType.Limit
                    && order.Price <= 0)
                {
                    SendLogMessage($"SendOrder>. Limit order with zero price rejected: {order.SecurityNameCode}", LogMessageType.Error);
                    CreateOrderFail(order);
                    return;
                }

                string side = "Buy";

                if (order.Side == Side.Sell)
                {
                    side = "Sell";
                }

                string type = "Limit";

                if (order.TypeOrder == OrderPriceType.Market)
                {
                    type = "Market";
                }

                Dictionary<string, object> parameters = new Dictionary<string, object>();
                Security sec = _securities.Find(sec => sec.Name == order.SecurityNameCode);

                if (sec == null)
                {
                    // бумага не найдена в загруженном списке — ордер на биржу не уходит, сразу Fail
                    SendLogMessage($"SendOrder>. Security not found: {order.SecurityNameCode}", LogMessageType.Error);
                    CreateOrderFail(order);
                    return;
                }

                if ((order.SecurityClassCode != null
                    && order.SecurityClassCode.ToLower().Contains(Category.linear.ToString()))
                    || order.SecurityNameCode.EndsWith(".P"))
                {
                    parameters["category"] = Category.linear.ToString();
                }
                else if ((order.SecurityClassCode != null
                    && order.SecurityClassCode.ToLower().Contains(Category.inverse.ToString()))
                    || order.SecurityNameCode.EndsWith(".I"))
                {
                    parameters["category"] = Category.inverse.ToString();
                }
                else if (sec.SecurityType == SecurityType.Option)
                {
                    parameters["category"] = Category.option.ToString();
                }
                else
                {
                    parameters["category"] = Category.spot.ToString();
                }

                parameters["symbol"] = order.SecurityNameCode.Split('.')[0];
                parameters["positionIdx"] = 0; // hedge_mode;

                bool reduceOnly = false;

                if (HedgeMode
                    && order.SecurityClassCode == "LinearPerpetual"
                    && margineMode != MarginMode.Portfolio)
                {
                    if (order.PositionConditionType == OrderPositionConditionType.Close)
                    {
                        reduceOnly = true;
                        parameters["positionIdx"] = order.Side == Side.Buy ? "2" : "1";
                    }
                    else
                    {
                        parameters["positionIdx"] = order.Side == Side.Buy ? "1" : "2";
                    }
                }

                parameters["side"] = side;
                parameters["orderType"] = type;
                parameters["qty"] = order.Volume.ToString().Replace(",", ".");

                if (order.TypeOrder == OrderPriceType.Limit)
                {
                    parameters["price"] = order.Price.ToString().Replace(",", ".");
                }
                else if ((string)parameters["category"] == Category.spot.ToString())
                {
                    parameters["marketUnit"] = "baseCoin";
                }

                parameters["orderLinkId"] = order.NumberUser.ToString();

                if (HedgeMode)
                {
                    parameters["reduceOnly"] = reduceOnly;
                }

                string jsonPayload = parameters.Count > 0 ? GenerateQueryString(parameters) : "";

                _rateGateOrders.WaitToProceed();

                DateTime startTime = DateTime.Now;
                IRestResponse responseMessage = CreatePrivateQuery(parameters, Method.POST, "/v5/order/create");

                string isSuccessful = "ByBit error. The order was not accepted.";

                if (responseMessage.StatusCode == HttpStatusCode.OK)
                {
                    ResponseRestMessage<SendOrderResponse> responseOrder = JsonConvert.DeserializeObject<ResponseRestMessage<SendOrderResponse>>(responseMessage.Content);
                    isSuccessful = responseOrder.retMsg;

                    if (responseOrder != null
                        && responseOrder.retCode == "0"
                        && isSuccessful == "OK")
                    {
                        if (responseOrder.result.orderId != string.Empty)
                        {
                            DateTime placedTime = DateTime.Now;
                            order.State = OrderStateType.Active;
                            order.NumberMarket = responseOrder.result.orderId;
                            order.TimeCreate = DateTimeOffset.FromUnixTimeMilliseconds(Convert.ToInt64(responseOrder.time)).UtcDateTime;
                            order.TimeCallBack = DateTimeOffset.FromUnixTimeMilliseconds(Convert.ToInt64(responseOrder.time)).UtcDateTime.Add(placedTime.Subtract(startTime));
                            LogOrderInFullLog(order, "SendOrder");
                            MyOrderEvent?.Invoke(order);
                        }

                        return;
                    }
                    else
                    {
                        SendLogMessage($"SendOrder>. Order error. {jsonPayload}.\n" +
                            $" Code:{responseOrder.retCode}. Message: {responseOrder.retMsg}", LogMessageType.Error);
                        CreateOrderFail(order);
                    }
                }
                else
                {
                    SendLogMessage($"Order Fail. Status: {responseMessage.StatusCode} || {responseMessage.Content}", LogMessageType.Error);
                    CreateOrderFail(order);
                }
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void CreateOrderFail(Order order)
        {
            order.State = OrderStateType.Fail;

            LogOrderInFullLog(order, "SendOrderFail");

            MyOrderEvent?.Invoke(order);
        }

        public void ChangeOrderPrice(Order order, decimal newPrice)
        {
            try
            {
                Dictionary<string, object> parameters = new Dictionary<string, object>();
                Security sec = _securities.Find(sec => sec.Name == order.SecurityNameCode);

                if (sec == null)
                {
                    SendLogMessage($"ChangeOrderPrice>. Security not found: {order.SecurityNameCode}", LogMessageType.Error);
                    return;
                }

                if ((order.SecurityClassCode != null
                   && order.SecurityClassCode.ToLower().Contains(Category.linear.ToString()))
                   || order.SecurityNameCode.EndsWith(".P"))
                {
                    parameters["category"] = Category.linear.ToString();
                }
                else if ((order.SecurityClassCode != null
                    && order.SecurityClassCode.ToLower().Contains(Category.inverse.ToString()))
                    || order.SecurityNameCode.EndsWith(".I"))
                {
                    parameters["category"] = Category.inverse.ToString();
                }
                else if (sec.SecurityType == SecurityType.Option)
                {
                    parameters["category"] = Category.option.ToString();
                }
                else
                {
                    parameters["category"] = Category.spot.ToString();
                }

                parameters["symbol"] = order.SecurityNameCode.Split('.')[0];
                parameters["orderLinkId"] = order.NumberUser.ToString();
                parameters["price"] = newPrice.ToString().Replace(",", ".");

                _rateGateOrders.WaitToProceed();

                IRestResponse responseMessage = CreatePrivateQuery(parameters, Method.POST, "/v5/order/amend");

                if (responseMessage.StatusCode == HttpStatusCode.OK)
                {
                    ResponseRestMessageList<string> responseOrder = JsonConvert.DeserializeObject<ResponseRestMessageList<string>>(responseMessage.Content);

                    if (responseOrder != null
                        && responseOrder.retCode == "0"
                        && responseOrder.retMsg == "OK")
                    {
                        order.Price = newPrice;
                        LogOrderInFullLog(order, "ChangeOrderPrice");
                        MyOrderEvent?.Invoke(order);
                    }
                    else
                    {
                        SendLogMessage($"ChangeOrderPrice Fail. Code: {responseOrder.retCode}\n"
                                 + $"Message: {responseOrder.retMsg}", LogMessageType.Error);
                    }
                }
                else
                {
                    SendLogMessage($"ChangeOrderPrice Fail. Status: {responseMessage.StatusCode} || {responseMessage.Content}", LogMessageType.Error);
                }
            }
            catch (Exception ex)
            {
                SendLogMessage("ChangeOrderPrice Fail. " + order.SecurityNameCode + ex.ToString(), LogMessageType.Error);
            }
        }

        public bool CancelOrder(Order order)
        {
            Dictionary<string, object> parameters = new Dictionary<string, object>();
            Security sec = _securities.Find(sec => sec.Name == order.SecurityNameCode);

            if (sec == null)
            {
                SendLogMessage($"CancelOrder>. Security not found: {order.SecurityNameCode}", LogMessageType.Error);
                return false;
            }

            if ((order.SecurityClassCode != null
                  && order.SecurityClassCode.ToLower().Contains(Category.linear.ToString()))
                  || order.SecurityNameCode.EndsWith(".P"))
            {
                parameters["category"] = Category.linear.ToString();
            }
            else if ((order.SecurityClassCode != null
                && order.SecurityClassCode.ToLower().Contains(Category.inverse.ToString()))
                || order.SecurityNameCode.EndsWith(".I"))
            {
                parameters["category"] = Category.inverse.ToString();
            }
            else if (sec.SecurityType == SecurityType.Option)
            {
                parameters["category"] = Category.option.ToString();
            }
            else
            {
                parameters["category"] = Category.spot.ToString();
            }

            parameters["symbol"] = order.SecurityNameCode.Split('.')[0];

            if (string.IsNullOrEmpty(order.NumberMarket) == false)
            {
                parameters["orderId"] = order.NumberMarket;
            }
            else
            {
                parameters["orderLinkId"] = order.NumberUser.ToString();
            }

            try
            {
                //order.TimeCancel = DateTimeOffset.UtcNow.UtcDateTime;
                _rateGateOrders.WaitToProceed();

                IRestResponse responseMessage = CreatePrivateQuery(parameters, Method.POST, "/v5/order/cancel");

                if (responseMessage.StatusCode == HttpStatusCode.OK)
                {
                    ResponseRestMessageList<string> responseOrder = JsonConvert.DeserializeObject<ResponseRestMessageList<string>>(responseMessage.Content);

                    if (responseOrder != null
                        && responseOrder.retCode == "0"
                        && responseOrder.retMsg == "OK")
                    {
                        order.TimeCancel = DateTimeOffset.FromUnixTimeMilliseconds(Convert.ToInt64(responseOrder.time)).UtcDateTime;
                        order.State = OrderStateType.Cancel;
                        LogOrderInFullLog(order, "CancelOrder");
                        MyOrderEvent?.Invoke(order);
                        return true;
                    }
                    else
                    {
                        OrderStateType state = GetOrderStatus(order);

                        if (state == OrderStateType.None)
                        {
                            SendLogMessage($"Cancel Order Error. {order.SecurityNameCode} || {responseMessage.Content}.", LogMessageType.Error);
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
                        SendLogMessage($"Cancel Order Error. {order.SecurityNameCode} || {responseMessage.Content}.", LogMessageType.Error);
                        return false;
                    }
                    else
                    {
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                SendLogMessage($" Cancel Order Error. Order num {ex.ToString()}", LogMessageType.Error);
                return false;
            }
        }

        public void CancelAllOrdersToSecurity(Security security)
        {
            try
            {
                Dictionary<string, object> parametrs = new Dictionary<string, object>();

                if (security.NameClass.ToLower().Contains(Category.linear.ToString()))
                {
                    parametrs["category"] = Category.linear.ToString();
                }
                else if (security.NameClass.ToLower().Contains(Category.inverse.ToString()))
                {
                    parametrs["category"] = Category.inverse.ToString();
                }
                else if (security.SecurityType == SecurityType.Option)
                {
                    parametrs["category"] = Category.option.ToString();
                }
                else
                {
                    parametrs["category"] = Category.spot.ToString();
                }

                parametrs.Add("symbol", security.Name.Split('.')[0]);

                _rateGateOrders.WaitToProceed();

                CreatePrivateQuery(parametrs, Method.POST, "/v5/order/cancel-all");
            }
            catch (Exception ex)
            {
                SendLogMessage($"CancelAllOrdersToSecurity>. Order error. {ex.ToString()}", LogMessageType.Error);
            }
        }

        public void CancelAllOrders()
        {
            try
            {
                List<Order> ordersOpenAll = GetAllOrdersArray(100, true);

                for (int i = 0; i < ordersOpenAll.Count; i++)
                {
                    CancelOrder(ordersOpenAll[i]);
                }
            }
            catch (Exception ex)
            {
                SendLogMessage($"CancelAllOrders>. Order error. {ex.ToString()}", LogMessageType.Error);
            }
        }

        public void GetAllActivOrders()
        {
            try
            {
                List<Order> ordersOpenAll = GetAllOrdersArray(100, true);

                for (int i = 0; i < ordersOpenAll.Count; i++)
                {
                    MyOrderEvent?.Invoke(ordersOpenAll[i]);
                }
            }
            catch (Exception ex)
            {
                SendLogMessage($"GetAllActivOrders>. Order error. {ex.ToString()}", LogMessageType.Error);
            }
        }

        private List<Order> GetAllOrdersArray(int maxCountByCategory, bool onlyActive)
        {
            List<Order> ordersOpenAll = new List<Order>();

            List<Order> spotOrders = new List<Order>();
            GetOrders(Category.spot, null, spotOrders, null, maxCountByCategory, onlyActive);

            if (spotOrders != null
                && spotOrders.Count > 0)
            {
                ordersOpenAll.AddRange(spotOrders);
            }

            List<Order> inverseOrders = new List<Order>();
            GetOrders(Category.inverse, null, inverseOrders, null, maxCountByCategory, onlyActive);

            if (inverseOrders != null
                && inverseOrders.Count > 0)
            {
                ordersOpenAll.AddRange(inverseOrders);
            }

            for (int i = 0; i < _listLinearCurrency.Count; i++)
            {
                List<Order> linearOrders = new List<Order>();
                GetOrders(Category.linear, _listLinearCurrency[i], linearOrders, null, maxCountByCategory, onlyActive);

                if (linearOrders != null
                && linearOrders.Count > 0)
                {
                    ordersOpenAll.AddRange(linearOrders);
                }
            }

            ordersOpenAll = ordersOpenAll.OrderByDescending(order => order.TimeCreate).ToList();

            return ordersOpenAll;
        }

        private void GetOrders(Category category, string settleCoin, List<Order> array, string cursor, int maxCount, bool onlyActive)
        {
            try
            {
                Dictionary<string, object> parameters = new Dictionary<string, object>();

                parameters["category"] = category;
                parameters["limit"] = "50";

                if (onlyActive)
                {
                    parameters["openOnly"] = "0";
                }
                else
                {
                    parameters["openOnly"] = "1";
                }

                if (cursor != null)
                {
                    parameters["cursor"] = cursor;
                }

                if (category == Category.linear)
                {
                    parameters["settleCoin"] = settleCoin;
                }

                IRestResponse responseMessage = CreatePrivateQuery(parameters, Method.GET, "/v5/order/realtime");

                if (responseMessage.StatusCode != HttpStatusCode.OK)
                {
                    if (responseMessage.StatusCode != 0)
                    {
                        SendLogMessage($"Get all open orders request error: {responseMessage.StatusCode} || {responseMessage.Content}", LogMessageType.Error);
                    }

                    return;
                }

                ResponseRestMessageList<ResponseMessageOrders> responseOrder = JsonConvert.DeserializeObject<ResponseRestMessageList<ResponseMessageOrders>>(responseMessage.Content);

                if (responseOrder != null
                            && responseOrder.retCode == "0"
                            && responseOrder.retMsg == "OK")
                {
                    List<ResponseMessageOrders> ordChild = responseOrder.result.list;

                    List<Order> activeOrders = new List<Order>();

                    for (int i = 0; i < ordChild.Count; i++)
                    {
                        Order newOrder = ConvertRestOrderToOrder(ordChild[i], category);

                        LogOrderInFullLog(newOrder, "GetOrders");

                        activeOrders.Add(newOrder);
                    }

                    if (activeOrders.Count > 0)
                    {
                        array.AddRange(activeOrders);

                        if (array.Count > maxCount)
                        {
                            while (array.Count > maxCount)
                            {
                                array.RemoveAt(array.Count - 1);
                            }
                            return;
                        }
                        else if (array.Count < 50)
                        {
                            return;
                        }
                    }
                    else
                    {
                        return;
                    }

                    if (ordChild.Count > 1)
                    {
                        cursor = responseOrder.result.nextPageCursor;

                        if (string.IsNullOrEmpty(cursor) == false)
                        {
                            GetOrders(category, settleCoin, array, cursor, maxCount, onlyActive);
                        }
                    }

                    return;
                }
                else
                {
                    SendLogMessage($"GetOpenOrders>. Order error. Code: {responseOrder.retCode}\n"
                            + $"Message: {responseOrder.retMsg}", LogMessageType.Error);
                    return;
                }
            }
            catch (Exception ex)
            {
                SendLogMessage($"GetOpenOrders>. Order error. {ex.ToString()}", LogMessageType.Error);
                return;
            }
        }

        private List<MyTrade> GetMyTradesHistory(Order orderBase, Category category)
        {
            try
            {
                if (string.IsNullOrEmpty(orderBase.NumberMarket))
                {
                    return null;
                }

                Dictionary<string, object> parameters = new Dictionary<string, object>();

                parameters["category"] = category;
                parameters["symbol"] = orderBase.SecurityNameCode.Split('.')[0].ToUpper();
                parameters["orderId"] = orderBase.NumberMarket;

                IRestResponse responseMessage = CreatePrivateQuery(parameters, Method.GET, "/v5/execution/list");

                if (responseMessage.StatusCode == HttpStatusCode.OK)
                {
                    ResponseRestMessageList<ResponseMessageMyTrade> responseMyTrade = JsonConvert.DeserializeObject<ResponseRestMessageList<ResponseMessageMyTrade>>(responseMessage.Content);

                    if (responseMyTrade != null
                        && responseMyTrade.retCode == "0"
                        && responseMyTrade.retMsg == "OK")
                    {
                        List<ResponseMessageMyTrade> trChild = responseMyTrade.result.list;

                        List<MyTrade> myTrades = new List<MyTrade>();

                        for (int i = 0; i < trChild.Count; i++)
                        {
                            ResponseMessageMyTrade trade = trChild[i];

                            // тот же фильтр, что и в WS-потоке: только реальные исполнения, без Funding/Delivery/MovePosition
                            if (trade.execType != null
                                && trade.execType != "Trade"
                                && trade.execType != "AdlTrade"
                                && trade.execType != "BustTrade"
                                && trade.execType != "Settle")
                            {
                                continue;
                            }

                            MyTrade newTrade = new MyTrade();
                            newTrade.SecurityNameCode = trade.symbol;

                            if (category == Category.linear)
                            {
                                newTrade.SecurityNameCode = newTrade.SecurityNameCode + ".P";
                            }
                            else if (category == Category.inverse)
                            {
                                newTrade.SecurityNameCode = newTrade.SecurityNameCode + ".I";
                            }

                            newTrade.NumberTrade = trade.execId;
                            newTrade.NumberOrderParent = orderBase.NumberMarket;
                            newTrade.Price = trade.execPrice.ToDecimal();
                            newTrade.Time = TimeManager.GetDateTimeFromTimeStamp(Convert.ToInt64(trade.execTime));

                            string side = trade.side;

                            if (side == "Buy")
                            {
                                newTrade.Side = Side.Buy;
                            }
                            else
                            {
                                newTrade.Side = Side.Sell;
                            }

                            if (category == Category.spot && newTrade.Side == Side.Buy && !string.IsNullOrWhiteSpace(trade.execFee))
                            {   // The spot commission for purchases is taken from the purchased coin.
                                newTrade.Volume = trade.execQty.ToDecimal() - trade.execFee.ToDecimal();
                            }
                            else
                            {
                                newTrade.Volume = trade.execQty.ToDecimal();
                            }

                            myTrades.Add(newTrade);
                        }

                        return myTrades;
                    }
                    else
                    {
                        SendLogMessage($"Get my trades history error . Code: {responseMyTrade.retCode}\n"
                                + $"Message: {responseMyTrade.retMsg}", LogMessageType.Error);
                        return null;
                    }
                }
                else
                {
                    SendLogMessage($"Get my trades history error: {responseMessage.StatusCode} || {responseMessage.Content}", LogMessageType.Error);
                    return null;
                }
            }
            catch (Exception ex)
            {
                SendLogMessage($"GetMyTradesHistory>. Order error. {ex.ToString()}", LogMessageType.Error);
                return null;
            }
        }

        public List<Order> GetActiveOrders(int startIndex, int count)
        {
            int countToMethod = startIndex + count;

            // кэш на 2 секунды: пагинационные циклы не должны качать всё заново на каждый вызов
            bool needReload = _timeOrdersCashCreate.AddSeconds(2) < DateTime.Now;

            if (needReload == false
                && _activeOrdersCash.Count < countToMethod
                && _ordersCashIsComplete == false)
            {
                needReload = true;
            }

            if (needReload)
            {
                ReloadOrdersCash();
            }

            return GetOrdersRange(_activeOrdersCash, startIndex, count);
        }

        public List<Order> GetHistoricalOrders(int startIndex, int count)
        {
            int countToMethod = startIndex + count;

            bool needReload = _timeOrdersCashCreate.AddSeconds(2) < DateTime.Now;

            if (needReload == false
                && _historicalOrdersCash.Count < countToMethod
                && _ordersCashIsComplete == false)
            {
                needReload = true;
            }

            if (needReload)
            {
                ReloadOrdersCash();
            }

            return GetOrdersRange(_historicalOrdersCash, startIndex, count);
        }

        private void ReloadOrdersCash()
        {
            _historicalOrdersCash = GetAllOrdersArray(100, false);
            _activeOrdersCash = GetAllOrdersArray(100, true);

            // true — на бирже точно нет больше ордеров, чем в кэше: не догружаем при каждом запросе за краем диапазона
            _ordersCashIsComplete = _activeOrdersCash.Count < 100 && _historicalOrdersCash.Count < 100;
            _timeOrdersCashCreate = DateTime.Now;
        }

        private List<Order> GetOrdersRange(List<Order> source, int startIndex, int count)
        {
            List<Order> resultExit = new List<Order>();

            if (source != null
                && startIndex < source.Count)
            {
                if (startIndex + count < source.Count)
                {
                    resultExit = source.GetRange(startIndex, count);
                }
                else
                {
                    resultExit = source.GetRange(startIndex, source.Count - startIndex);
                }
            }

            return resultExit;
        }

        private List<Order> _activeOrdersCash = new List<Order>();
        private List<Order> _historicalOrdersCash = new List<Order>();
        private DateTime _timeOrdersCashCreate;
        private bool _ordersCashIsComplete = false;

        private Order ConvertRestOrderToOrder(ResponseMessageOrders order, Category category)
        {
            Order newOrder = new Order();
            newOrder.ServerType = this.ServerType;

            if (order.orderStatus == "Cancelled"
                || order.orderStatus == "Rejected"
                || order.orderStatus == "PartiallyFilledCanceled"
                || order.orderStatus == "Deactivated")
            {
                newOrder.State = OrderStateType.Cancel;
                newOrder.TimeCancel = TimeManager.GetDateTimeFromTimeStamp(Convert.ToInt64(order.updatedTime));
            }
            else if (order.orderStatus == "Filled")
            {
                newOrder.State = OrderStateType.Done;
                newOrder.TimeDone = TimeManager.GetDateTimeFromTimeStamp(Convert.ToInt64(order.updatedTime));
            }
            else if (order.orderStatus == "New"
                || order.orderStatus == "Untriggered")
            {
                newOrder.State = OrderStateType.Active;
            }
            else if (order.orderStatus == "PartiallyFilled")
            {
                newOrder.State = OrderStateType.Partial;
            }

            if (order.cumExecQty != null)
            {
                newOrder.VolumeExecute = order.cumExecQty.ToDecimal();
            }

            newOrder.TypeOrder = order.orderType.ToLower() == "market" ? OrderPriceType.Market : OrderPriceType.Limit;
            newOrder.PortfolioNumber = "BybitUNIFIED";

            newOrder.NumberMarket = order.orderId;
            newOrder.SecurityNameCode = order.symbol;

            if (category == Category.linear
                && newOrder.SecurityNameCode.EndsWith(".P") == false)
            {
                newOrder.SecurityNameCode = newOrder.SecurityNameCode + ".P";
            }

            if (category == Category.inverse
                && newOrder.SecurityNameCode.EndsWith(".I") == false)
            {
                newOrder.SecurityNameCode = newOrder.SecurityNameCode + ".I";
            }

            newOrder.Price = order.price.ToDecimal();
            newOrder.Volume = order.qty.ToDecimal();

            newOrder.TimeCallBack = TimeManager.GetDateTimeFromTimeStamp(Convert.ToInt64(order.updatedTime));
            newOrder.TimeCreate = TimeManager.GetDateTimeFromTimeStamp(Convert.ToInt64(order.createdTime));

            string numUser = order.orderLinkId;

            if (string.IsNullOrEmpty(numUser) == false)
            {
                try
                {
                    newOrder.NumberUser = Convert.ToInt32(numUser);
                }
                catch
                {
                    // ignore
                }
            }

            if (order.side == "Buy")
            {
                newOrder.Side = Side.Buy;
            }
            else
            {
                newOrder.Side = Side.Sell;
            }

            return newOrder;
        }

        private Order GetOrderByLinkId(Order orderBase, Category category)
        {
            try
            {
                Dictionary<string, object> parameters = new Dictionary<string, object>();
                parameters["category"] = category.ToString();
                parameters["orderLinkId"] = orderBase.NumberUser.ToString();

                IRestResponse responseMessage = CreatePrivateQuery(parameters, Method.GET, "/v5/order/realtime");

                if (responseMessage.StatusCode != HttpStatusCode.OK)
                {
                    if (responseMessage.StatusCode != 0)
                    {
                        SendLogMessage($"GetOrderByLinkId>. Order error: {responseMessage.StatusCode} || {responseMessage.Content}", LogMessageType.Error);
                    }

                    return null;
                }

                ResponseRestMessageList<ResponseMessageOrders> responseOrder = JsonConvert.DeserializeObject<ResponseRestMessageList<ResponseMessageOrders>>(responseMessage.Content);

                if (responseOrder != null
                    && responseOrder.retCode == "0"
                    && responseOrder.result != null
                    && responseOrder.result.list != null
                    && responseOrder.result.list.Count > 0)
                {
                    return ConvertRestOrderToOrder(responseOrder.result.list[0], category);
                }

                return null;
            }
            catch (Exception ex)
            {
                SendLogMessage($"GetOrderByLinkId>. Order error. {ex.ToString()}", LogMessageType.Error);
                return null;
            }
        }

        public OrderStateType GetOrderStatus(Order order)
        {
            try
            {
                Category category = Category.spot;

                if (order.SecurityNameCode.EndsWith(".P"))
                {
                    category = Category.linear;
                }
                else if (order.SecurityNameCode.EndsWith(".I"))
                {
                    category = Category.inverse;
                }

                if (_securities != null)
                {
                    Security sec = _securities.Find(sec => sec.Name == order.SecurityNameCode);

                    if (sec != null
                        && sec.SecurityType == SecurityType.Option)
                    {
                        category = Category.option;
                    }
                }

                // сначала точечный запрос по orderLinkId — 1 вызов вместо полной перезагрузки обоих кэшей
                Order myOrder = GetOrderByLinkId(order, category);

                if (myOrder == null)
                {
                    // ордер вне окна realtime — fallback на общий кэш
                    if (_timeOrdersCashCreate.AddSeconds(2) < DateTime.Now)
                    {
                        // обновляем массивы ордеров один раз в две секунды.
                        // Формируем КЭШ для массового запроса статусов на реконнекте
                        ReloadOrdersCash();
                    }

                    for (int i = 0; _historicalOrdersCash != null && i < _historicalOrdersCash.Count; i++)
                    {
                        if (_historicalOrdersCash[i].NumberUser == order.NumberUser)
                        {
                            myOrder = _historicalOrdersCash[i];
                            break;
                        }
                    }

                    if (myOrder == null)
                    {
                        for (int i = 0; _activeOrdersCash != null && i < _activeOrdersCash.Count; i++)
                        {
                            if (_activeOrdersCash[i].NumberUser == order.NumberUser)
                            {
                                myOrder = _activeOrdersCash[i];
                                break;
                            }
                        }
                    }

                    if (myOrder == null)
                    {
                        return OrderStateType.None;
                    }
                }

                LogOrderInFullLog(myOrder, "GetOrderStatus");

                MyOrderEvent?.Invoke(myOrder);

                // check trades

                if (myOrder.State == OrderStateType.Partial
                    || myOrder.State == OrderStateType.Done
                    || myOrder.VolumeExecute != 0)
                {
                    List<MyTrade> myTrades = GetMyTradesHistory(myOrder, category);

                    for (int i = 0; myTrades != null && i < myTrades.Count; i++)
                    {
                        LogTradeInFullLog(myTrades[i], "GetOrderStatus");
                        MyTradeEvent?.Invoke(myTrades[i]);
                    }
                }

                return myOrder.State;
            }
            catch (Exception ex)
            {
                SendLogMessage($"GetOrderStatus>. Order error. {ex.ToString()}", LogMessageType.Error);
            }

            return OrderStateType.None;
        }

        #endregion 11

        #region 12 Query

        private const string RecvWindow = "50000";

        private const int RestTimeoutMls = 15000;

        private static readonly RateGate _sharedRateGate = new RateGate(1, TimeSpan.FromMilliseconds(15));

        private RateGate _rateGate = new RateGate(1, TimeSpan.FromMilliseconds(15));

        private RateGate GetRateGate()
        {
            return ((ServerParameterBool)ServerParameters[7]).Value ? _sharedRateGate : _rateGate;
        }

        private RateGate _rateGateOrders = new RateGate(1, TimeSpan.FromMilliseconds(100));

        // bug-0654: static turnstile for account-wide rate gate (was interned literal; process-wide semantics kept).
        private static readonly object _httpClientLocker = new object();

        public bool CheckApiKeyInformation(string ApiKey)
        {
            string apiFromServer = "";

            try
            {
                IRestResponse responseMessage = CreatePrivateQuery(new Dictionary<string, object>(), Method.GET, "/v5/user/query-api");

                if (responseMessage.StatusCode == HttpStatusCode.OK)
                {
                    ResponseRestMessage<APKeyInformation> keyInformation = JsonConvert.DeserializeObject<ResponseRestMessage<APKeyInformation>>(responseMessage.Content);

                    if (keyInformation != null
                        && keyInformation.retCode == "0")
                    {

                        string api = keyInformation.result.apiKey;
                        apiFromServer = api.ToString();

                    }
                    else
                    {
                        SendLogMessage($"CheckApiKeyInformation>. Error. Code: {keyInformation.retCode}\n"
                            + $"Message: {keyInformation.retMsg}", LogMessageType.Error);
                    }
                }
                else
                {
                    if (responseMessage.StatusCode != 0)
                    {
                        SendLogMessage($"CheckApiKeyInformation>. Error. {responseMessage.StatusCode} || {responseMessage.Content}", LogMessageType.Error);
                    }
                }

                if (apiFromServer.Length < 1 || apiFromServer != ApiKey)
                {
                    return false;
                }
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);
                return false;
            }

            return true;
        }

        public IRestResponse CreatePrivateQuery(Dictionary<string, object> parameters, Method method, string uri)
        {
            lock (_httpClientLocker)
            {
                GetRateGate().WaitToProceed();
            }

            try
            {
                string timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();//GetServerTime();
                RestRequest request = null;
                string jsonPayload = "";
                string signature = "";

                if (method == Method.POST)
                {
                    signature = GeneratePostSignature(parameters, timestamp);
                    jsonPayload = parameters.Count > 0 ? JsonConvert.SerializeObject(parameters) : "";
                    request = new RestRequest(uri, method);
                    if (parameters.Count > 0)
                    {
                        request.AddParameter("application/json", jsonPayload, ParameterType.RequestBody);
                    }
                }
                if (method == Method.GET)
                {
                    signature = GenerateGetSignature(parameters, timestamp, PublicKey);
                    jsonPayload = parameters.Count > 0 ? GenerateQueryString(parameters) : "";
                    request = new RestRequest(uri + $"?" + jsonPayload, method);
                }

                request.AddHeader("X-BAPI-API-KEY", PublicKey);
                request.AddHeader("X-BAPI-SIGN", signature);
                request.AddHeader("X-BAPI-SIGN-TYPE", "2");
                request.AddHeader("X-BAPI-TIMESTAMP", timestamp);
                request.AddHeader("X-BAPI-RECV-WINDOW", RecvWindow);
                request.AddHeader("referer", "OsEngine");

                RestClient client = new RestClient(RestUrl);
                client.Timeout = RestTimeoutMls; // без таймаута Execute висит бесконечно на мёртвом соединении и замораживает поток реконнекта движка

                if (_myProxy != null)
                {
                    client.Proxy = _myProxy;
                }

                IRestResponse response = client.Execute(request);

                // bug-0663: RestSharp не бросает сетевые/TLS-ошибки, они в ответе; коллеры читают Content вслепую
                if (response.ResponseStatus != ResponseStatus.Completed || response.ErrorException != null)
                {
                    SendLogMessage("CreatePrivateQuery error. Url: " + RestUrl + ". ResponseStatus: "
                        + response.ResponseStatus + ". StatusCode: " + response.StatusCode + ". Error: "
                        + (response.ErrorException != null ? response.ErrorException.ToString() : response.ErrorMessage),
                        LogMessageType.Error);
                }

                return response;

                //if (response.StatusCode == HttpStatusCode.OK)
                //{
                //    return response.Content;
                //}
                //else
                //{
                //    if (response.Content.Contains("\"retCode\": 10006"))
                //    {
                //        SendLogMessage($"Limit 1000.Code:{response.StatusCode}, Message:{response.Content}", LogMessageType.Error);
                //    }
                //    else
                //    {
                //        SendLogMessage($"CreatePrivateQuery> BybitUnified Client.Code:{response.StatusCode}, Message:{response.Content}", LogMessageType.Error);
                //    }

                //    return null;
                //}
            }
            catch (Exception ex)
            {
                //if (ex.Message.Contains("A task was canceled") == false)
                //{
                //    SendLogMessage(ex.ToString(), LogMessageType.Error);
                //}

                SendLogMessage(ex.ToString(), LogMessageType.Error);

                return null;
            }
        }

        public IRestResponse CreatePublicQuery(Dictionary<string, object> parameters, Method method, string uri)
        {
            lock (_httpClientLocker)
            {
                GetRateGate().WaitToProceed();
            }

            try
            {
                string jsonPayload = parameters.Count > 0 ? GenerateQueryString(parameters) : "";
                string path = uri + $"?{jsonPayload}";

                RestRequest requestRest = new RestRequest(path, method);
                RestClient client = new RestClient(RestUrl);
                client.Timeout = RestTimeoutMls; // см. CreatePrivateQuery

                if (_myProxy != null)
                {
                    client.Proxy = _myProxy;
                }

                IRestResponse response = client.Execute(requestRest);

                // bug-0663: RestSharp не бросает сетевые/TLS-ошибки, они в ответе; коллеры читают Content вслепую
                if (response.ResponseStatus != ResponseStatus.Completed || response.ErrorException != null)
                {
                    SendLogMessage("CreatePublicQuery error. Url: " + RestUrl + ". ResponseStatus: "
                        + response.ResponseStatus + ". StatusCode: " + response.StatusCode + ". Error: "
                        + (response.ErrorException != null ? response.ErrorException.ToString() : response.ErrorMessage),
                        LogMessageType.Error);
                }

                return response;

                //if (response.StatusCode == HttpStatusCode.OK)
                //{
                //    return response.Content;
                //}
                //else
                //{
                //    if (response.Content.Contains("\"retCode\": 10006"))
                //    {
                //        SendLogMessage($"Limit 1000.Code:{response.StatusCode}, Message:{response.Content}", LogMessageType.Error);
                //    }
                //    else
                //    {
                //        SendLogMessage($"CreatePublicQuery> BybitUnified Client.Code:{response.StatusCode}, Message:{response.Content}", LogMessageType.Error);
                //    }

                //    return null;
                //}
            }
            catch (Exception ex)
            {
                //if (ex.Message.Contains("A task was canceled") == false)
                //{
                //    SendLogMessage(ex.ToString(), LogMessageType.Error);
                //}

                SendLogMessage(ex.ToString(), LogMessageType.Error);
                return null;
            }
        }

        private string GenerateQueryString(Dictionary<string, object> parameters)
        {
            List<string> pairs = new List<string>();
            string[] keysArray = new string[parameters.Count];
            parameters.Keys.CopyTo(keysArray, 0);

            for (int i = 0; i < keysArray.Length; i++)
            {
                string key = keysArray[i];
                pairs.Add($"{key}={parameters[key]}");
            }

            string res = string.Join("&", pairs);

            return res;
        }

        private readonly object _lockerServerTime = new object();

        public string GetServerTime()
        {
            lock (_lockerServerTime)
            {
                try
                {
                    long UtcNowUnixTimeMilliseconds = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    RestRequest requestRest = new RestRequest("/v5/market/time", Method.GET);
                    RestClient client = new RestClient(RestUrl);
                    client.Timeout = RestTimeoutMls; // см. CreatePrivateQuery

                    if (_myProxy != null)
                    {
                        client.Proxy = _myProxy;
                    }

                    IRestResponse response = client.Execute(requestRest);

                    if (response.StatusCode == HttpStatusCode.OK)
                    {
                        ResponseRestMessageList<string> timeFromServer = JsonConvert.DeserializeObject<ResponseRestMessageList<string>>(response.Content);

                        if (timeFromServer != null
                        && timeFromServer.retCode == "0")
                        {
                            if (timeFromServer == null)
                            {
                                return UtcNowUnixTimeMilliseconds.ToString();
                            }
                            string timeStamp = timeFromServer.time;

                            if (long.TryParse(timeStamp.ToString(), out long timestampServer))
                            {
                                return timeStamp.ToString();
                            }

                            return UtcNowUnixTimeMilliseconds.ToString();
                        }
                        else
                        {
                            SendLogMessage($"GetServerTime>. Error. Code: {timeFromServer.retCode}\n"
                                + $"Message: {timeFromServer.retMsg}", LogMessageType.Error);
                        }
                    }
                    else
                    {
                        string err = response.ErrorException == null
                            ? response.ErrorMessage
                            : response.ErrorException.GetType().Name + ": " + response.ErrorException.Message;

                        SendLogMessage($"GetServerTime>.Code:{response.StatusCode}, Message:{response.Content}. Error: {err}. Url: {RestUrl}", LogMessageType.Error);
                    }
                }
                catch (Exception ex)
                {
                    //if (ex.Message.Contains("A task was canceled") == false)
                    //{
                    //    SendLogMessage(ex.ToString(), LogMessageType.Error);
                    //}

                    SendLogMessage(ex.ToString(), LogMessageType.Error);
                }

                return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
            }
        }

        private string GeneratePostSignature(IDictionary<string, object> parameters, string Timestamp)
        {
            string paramJson = parameters.Count > 0 ? JsonConvert.SerializeObject(parameters) : "";
            string rawData = Timestamp + PublicKey + RecvWindow + paramJson;

            using HMACSHA256 hmac = new HMACSHA256(Encoding.UTF8.GetBytes(SecretKey));
            byte[] signature = hmac.ComputeHash(Encoding.UTF8.GetBytes(rawData));

            return BitConverter.ToString(signature).Replace("-", "").ToLower();
        }

        private string GenerateGetSignature(Dictionary<string, object> parameters, string Timestamp, string ApiKey)
        {
            string queryString = GenerateQueryString(parameters);
            string rawData = Timestamp + ApiKey + RecvWindow + queryString;

            return ComputeSignature(rawData);
        }

        private string ComputeSignature(string data)
        {
            using HMACSHA256 hmac = new HMACSHA256(Encoding.UTF8.GetBytes(SecretKey));
            byte[] signature = hmac.ComputeHash(Encoding.UTF8.GetBytes(data));

            return BitConverter.ToString(signature).Replace("-", "").ToLower();
        }

        public void SetLeverage(Security security, decimal leverage)
        {
            try
            {
                IRestResponse responseMessage = null;

                if (security.SecurityType == SecurityType.Futures)
                {
                    string category = Category.linear.ToString();

                    if (security.Name.EndsWith(".I"))
                    {
                        category = Category.inverse.ToString();
                    }

                    Dictionary<string, object> parameters = new Dictionary<string, object>();
                    parameters.Clear();
                    parameters["category"] = category;
                    parameters["symbol"] = security.Name.Split(".")[0];
                    parameters["buyLeverage"] = leverage.ToString().Replace(",", ".");
                    parameters["sellLeverage"] = leverage.ToString().Replace(",", ".");

                    responseMessage = CreatePrivateQuery(parameters, Method.POST, "/v5/position/set-leverage");
                }

                if (responseMessage == null)
                {
                    return;
                }

                if (responseMessage.StatusCode != HttpStatusCode.OK)
                {
                    SendLogMessage($"SetLeverage: {security.Name} - {responseMessage.Content}", LogMessageType.Error);
                    return;
                }

                ResponseRestMessageList<string> jsonResponce = JsonConvert.DeserializeObject<ResponseRestMessageList<string>>(responseMessage.Content);

                if (jsonResponce.retMsg != "OK")
                {
                    SendLogMessage($"SetLeverage: {security.Name} - {jsonResponce.retMsg}", LogMessageType.Error);
                }
            }
            catch (Exception ex)
            {
                SendLogMessage($"SetLeverage: {security.Name} - {ex.ToString()}", LogMessageType.Error);
            }
        }

        #endregion 12

        #region 13 Log

        public event Action<string, LogMessageType> LogMessageEvent;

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

        private const string LogParkConnectorName = "Bybit";

        private static string BuildLogParkLine(string message, LogMessageType type, Exception error)
        {
            string line = "[LogPark] " + LogParkConnectorName + " | " + type + " | " + message + " | subscriber failure: " + error;
            return line.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ');
        }

        private bool _fullLogFlagFileExists;

        private DateTime _fullLogFlagCheckUtc = DateTime.MinValue;

        private bool IsFullLog()
        {
            // флаг-файл надёжнее параметра: имя параметра локализовано и через MCP не задаётся,
            // плюс файл позволяет включить полный лог на лету без реконнекта.
            // File.Exists — syscall, на горячем пути дёргаем его не чаще раза в 5 секунд
            if (DateTime.UtcNow - _fullLogFlagCheckUtc > TimeSpan.FromSeconds(5))
            {
                _fullLogFlagCheckUtc = DateTime.UtcNow;
                _fullLogFlagFileExists = System.IO.File.Exists(@"Engine\BybitFullLog.flag"); // полное имя — using System.IO конфликтует с WebSocketOsEngine.ErrorEventArgs
            }

            if (_fullLogFlagFileExists)
            {
                return true;
            }

            if (ServerParameters != null)
            {
                IServerParameter parameter = ServerParameters.Find(FindFullLogParameter);

                if (parameter is ServerParameterBool fullLog)
                {
                    return fullLog.Value;
                }
            }

            return false;
        }

        private bool FindFullLogParameter(IServerParameter parameter)
        {
            return parameter.Name == OsLocalization.Market.FullLogConnector;
        }

        private void LogOrderInFullLog(Order order, string source = "")
        {
            if (IsFullLog())
            {
                SendLogMessage($"Пришел ордер: Source {source}, Security {order.SecurityNameCode}, NumberMarket {order.NumberMarket}, NumberUser {order.NumberUser}, Side {order.Side}, Price {order.Price} " +
                    $"Volume {order.Volume}, VolumeExecute {order.VolumeExecute}, Time {order.TimeCallBack}, Status {order.State}", LogMessageType.System);
            }
        }

        private void LogTradeInFullLog(MyTrade trade, string source = "")
        {
            if (IsFullLog())
            {
                SendLogMessage($"Пришел трейд: Source {source}, Security {trade.SecurityNameCode}, NumberOrder {trade.NumberOrderParent}, Side {trade.Side}, Price {trade.Price} " +
                    $"Volume {trade.Volume}, Time {trade.Time}", LogMessageType.System);
            }
        }

        #endregion 13
    }

    public class Tickers
    {
        public string SecurityName { get; set; }
        public string OpenInterest { get; set; }
    }

    public class BybitOrderBookKeeper
    {
        public SortedList<double, double> Bids = new SortedList<double, double>(new DescendingDoubleComparer());

        public SortedList<double, double> Asks = new SortedList<double, double>();

        public DateTime LastTime = DateTime.MinValue;

        public void Reset()
        {
            Bids.Clear();
            Asks.Clear();
        }

        public void ApplyLevels(string[,] levels, bool isBids)
        {
            if (levels == null || levels.Length < 2)
            {
                return;
            }

            SortedList<double, double> side = isBids ? Bids : Asks;

            for (int i = 0; i < levels.Length / 2; i++)
            {
                double price = levels[i, 0].ToDouble();
                double size = levels[i, 1].ToDouble();

                if (size == 0)
                {
                    side.Remove(price);
                }
                else
                {
                    side[price] = size;
                }
            }
        }

        public MarketDepth GetMarketDepth(string securityNameCode)
        {
            MarketDepth marketDepth = new MarketDepth();
            marketDepth.SecurityNameCode = securityNameCode;
            marketDepth.Asks = new List<MarketDepthLevel>(Asks.Count);
            marketDepth.Bids = new List<MarketDepthLevel>(Bids.Count);

            for (int i = 0; i < Asks.Count; i++)
            {
                marketDepth.Asks.Add(new MarketDepthLevel { Price = Asks.Keys[i], Ask = Asks.Values[i] });
            }

            for (int i = 0; i < Bids.Count; i++)
            {
                marketDepth.Bids.Add(new MarketDepthLevel { Price = Bids.Keys[i], Bid = Bids.Values[i] });
            }

            return marketDepth;
        }
    }

    public class DescendingDoubleComparer : IComparer<double>
    {
        public int Compare(double x, double y)
        {
            return y.CompareTo(x);
        }
    }


    #region 14 Enum

    public enum Net_type
    {
        MainNet,
        Demo,
        EEA,
        HongKong,
        Turkey,
        Kazakhstan,
        Georgia,
        UAE,
        Indonesia,
        Japan
    }

    public enum MarginMode
    {
        Cross,
        Isolated,
        Portfolio
    }

    public enum Category
    {
        spot,
        linear,
        inverse,
        option
    }

    #endregion 14
}