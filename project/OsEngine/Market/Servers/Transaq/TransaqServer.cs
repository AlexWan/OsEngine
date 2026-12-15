/*
 *Your rights to use the code are governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 *Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using OsEngine.Entity;
using OsEngine.Language;
using OsEngine.Logging;
using OsEngine.Market.Servers.Alor;
using OsEngine.Market.Servers.Entity;
using OsEngine.Market.Servers.Transaq.TransaqEntity;
using RestSharp;
using RestSharp.Deserializers;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Xml;
using System.Xml.Serialization;
using Candle = OsEngine.Entity.Candle;
using Order = OsEngine.Entity.Order;
using Security = OsEngine.Entity.Security;
using Trade = OsEngine.Entity.Trade;

namespace OsEngine.Market.Servers.Transaq
{
    public class TransaqServer : AServer
    {
        public TransaqServer()
        {
            ServerRealization = new TransaqServerRealization();

            CreateParameterString(OsLocalization.Market.Message63, ""); // 0
            CreateParameterPassword(OsLocalization.Market.Message64, ""); // 1
            CreateParameterString(OsLocalization.Market.Label41, "tr1.finam.ru"); // 2
            CreateParameterString(OsLocalization.Market.Message90, "3900"); // 3
            CreateParameterString(OsLocalization.Market.Message100, "6:50/23:50"); // 4
            CreateParameterBoolean(OsLocalization.Market.UseMoexStock, true); // 5 
            CreateParameterBoolean(OsLocalization.Market.UseFunds, false); // 6 
            CreateParameterBoolean(OsLocalization.Market.UseOtcStock, false); // 7
            CreateParameterBoolean(OsLocalization.Market.UseFutures, true); // 8
            CreateParameterBoolean(OsLocalization.Market.UseCurrency, false); // 9
            CreateParameterBoolean(OsLocalization.Market.UseOptions, false); // 10
            CreateParameterBoolean(OsLocalization.Market.UseOther, false); // 11
            CreateParameterBoolean(OsLocalization.Market.FullLogConnector, false); // 12
            CreateParameterButton(OsLocalization.Market.ButtonNameChangePassword); // 13
            CreateParameterBoolean(OsLocalization.Market.ReconnectingAfterNoneOrder, true); // 14
            CreateParameterBoolean(OsLocalization.Market.UseCreditMargin, true); // 15

            ServerParameters[4].Comment = OsLocalization.Market.Label160;
            ServerParameters[5].Comment = OsLocalization.Market.Label193;
            ServerParameters[6].Comment = OsLocalization.Market.Label194;
            ServerParameters[7].Comment = OsLocalization.Market.Label195;
            ServerParameters[8].Comment = OsLocalization.Market.Label107;
            ServerParameters[9].Comment = OsLocalization.Market.Label107;
            ServerParameters[10].Comment = OsLocalization.Market.Label107;
            ServerParameters[11].Comment = OsLocalization.Market.Label107;
            ServerParameters[12].Comment = OsLocalization.Market.Label309;
            ServerParameters[13].Comment = OsLocalization.Market.Label105;
            ServerParameters[14].Comment = OsLocalization.Market.Label315;
            ServerParameters[15].Comment = OsLocalization.Market.UseCreditMarginDescription;
        }
    }

    public class TransaqServerRealization : IServerRealization
    {
        #region 1 Constructor, Status, Connection

        public TransaqServerRealization()
        {
            ServerStatus = ServerConnectStatus.Disconnect;

            _deserializer = new XmlDeserializer();
            _logPath = AppDomain.CurrentDomain.BaseDirectory + @"Engine\TransaqLog";

            DirectoryInfo dirInfo = new DirectoryInfo(_logPath);

            _myCallbackDelegate = new CallBackDelegate(CallBackDataHandler);
            SetCallback(_myCallbackDelegate);

            if (!dirInfo.Exists)
            {
                dirInfo.Create();
            }

            Thread worker = new Thread(CycleGettingPortfolios);
            worker.Name = "ThreadTransaqGetPortfolio";
            worker.IsBackground = true;
            worker.Start();

            Thread worker2 = new Thread(ThreadPrivateDataParsingWorkPlace);
            worker2.Name = "ThreadTransaqDataParsing";
            worker2.IsBackground = true;
            worker2.Start();

            Thread worker3 = new Thread(ThreadTradesParsingWorkPlace);
            worker3.Name = "TransaqThreadTradesParsing";
            worker3.IsBackground = true;
            worker3.Start();

            Thread worker4 = new Thread(ThreadMarketDepthsParsingWorkPlace);
            worker4.Name = "TransaqThreadDepthsParsing";
            worker4.IsBackground = true;
            worker4.Start();

            Thread worker5 = new Thread(Converter);
            worker5.Name = "TransaqThreadConverter";
            worker5.IsBackground = true;
            worker5.Start();

            Thread worker6 = new Thread(ThreadUpdateAndSubscribeSecurity);
            worker6.Name = "TransaqThreadUpdateSecurity";
            worker6.IsBackground = true;
            worker6.Start();

            Thread worker7 = new Thread(ThreadHistoricalDataParsingWorkPlace);
            worker7.Name = "TransaqThreadUpdateHistoricalData";
            worker7.IsBackground = true;
            worker7.Start();

            Thread worker8 = new Thread(ThreadSecurityInfoParsingWorkPlace);
            worker8.Name = "TransaqThreadUpdateSecurityInfo";
            worker8.IsBackground = true;
            worker8.Start();
        }

        public ServerType ServerType
        {
            get { return ServerType.Transaq; }
        }

        public List<IServerParameter> ServerParameters { get; set; }

        public DateTime ServerTime { get; set; }

        public ServerConnectStatus ServerStatus { get; set; }

        private readonly string _logPath;

        delegate bool CallBackDelegate(IntPtr pData);

        private CallBackDelegate _myCallbackDelegate;

        public void Connect(WebProxy proxy)
        {
            string time = ((ServerParameterString)ServerParameters[4]).Value;
            if (CheckConnectionTime(time) == false)
            {
                return;
            }

            string login = ((ServerParameterString)ServerParameters[0]).Value;
            string password = ((ServerParameterPassword)ServerParameters[1]).Value;
            string serverIp = ((ServerParameterString)ServerParameters[2]).Value;
            string serverPort = ((ServerParameterString)ServerParameters[3]).Value;

            _useMoexStock = ((ServerParameterBool)ServerParameters[5]).Value;
            _useFunds = ((ServerParameterBool)ServerParameters[6]).Value;
            _useOtcStock = ((ServerParameterBool)ServerParameters[7]).Value;
            _useFutures = ((ServerParameterBool)ServerParameters[8]).Value;
            _useCurrency = ((ServerParameterBool)ServerParameters[9]).Value;
            _useOptions = ((ServerParameterBool)ServerParameters[10]).Value;
            _useOther = ((ServerParameterBool)ServerParameters[11]).Value;
            _fullLog = ((ServerParameterBool)ServerParameters[12]).Value;
            ServerParameterButton btn = ((ServerParameterButton)ServerParameters[13]);
            _reconectingAfterNone = ((ServerParameterBool)ServerParameters[14]).Value;
            _useCredit = ((ServerParameterBool)ServerParameters[15]).Value;

            IServerParameter fullDepthParam = ServerParameters.Find(p => p.Name == OsLocalization.Market.ServerParam10);

            if (fullDepthParam != null)
            {
                _fullMarketDepthIsOn = ((ServerParameterBool)fullDepthParam).Value;
            }
            else
            {
                _fullMarketDepthIsOn = true;
            }

            btn.UserClickButton += () => { ButtonClickChangePasswordWindowShow(); };

            try
            {
                _isLibraryInitialized = ConnectorInitialize();

                // formation of the command text / формирование текста команды
                string cmd = "<command id=\"connect\">";
                cmd = cmd + "<login>" + login + "</login>";
                cmd = cmd + "<password>" + password + "</password>";
                cmd = cmd + "<host>" + serverIp + "</host>";
                cmd = cmd + "<port>" + serverPort + "</port>";
                cmd = cmd + "<milliseconds>true</milliseconds>";
                cmd = cmd + "<push_pos_equity>" + 3 + "</push_pos_equity>";
                cmd = cmd + "<rqdelay>100</rqdelay>";
                cmd = cmd + "</command>";

                // sending the command / отправка команды
                ConnectorSendCommand(cmd);
            }
            catch (Exception e)
            {
                SendLogMessage(e.ToString(), LogMessageType.Error);
            }
        }

        private bool CheckConnectionTime(string time)
        {
            string[] parts = time.Split('/');

            string[] from = parts[0].Split(':');
            string[] to = parts[1].Split(':');

            int hoursFrom, minutesFrom, hoursTo, minutesTo;

            if (!int.TryParse(from[0], out hoursFrom) || !int.TryParse(from[1], out minutesFrom)
                || !int.TryParse(to[0], out hoursTo) || !int.TryParse(to[1], out minutesTo))
            {
                SendLogMessage($"Данные содержат не числовое значение: {time}", LogMessageType.Error);
                return false;
            }

            if (hoursFrom < 0 || hoursFrom > 23 || hoursTo < 0 || hoursTo > 23 ||
                minutesFrom < 0 || minutesFrom > 59 || minutesTo < 0 || minutesTo > 59)
            {
                SendLogMessage($"Время подключения указано некорректно: {time}", LogMessageType.Error);
                return false;
            }

            TimeSpan connectionTimeFrom = new TimeSpan(hoursFrom, minutesFrom, 0);
            TimeSpan connectionTimeTo = new TimeSpan(hoursTo, minutesTo, 0);

            DateTime nowInMoscow = DateTime.Now.ToUniversalTime().AddHours(3);
            TimeSpan nowInMoscowTimeSpan = new TimeSpan(nowInMoscow.Hour, nowInMoscow.Minute, 0);

            if (connectionTimeTo < nowInMoscowTimeSpan)
            {
                bool isTimeWork = nowInMoscowTimeSpan >= connectionTimeTo || nowInMoscowTimeSpan < connectionTimeTo;
                return isTimeWork;
            }
            else
            {
                bool isTimeWork = nowInMoscowTimeSpan >= connectionTimeFrom && nowInMoscowTimeSpan < connectionTimeTo;
                return isTimeWork;
            }
        }

        /// <summary>
        /// Initializes the library: starts the callback queue processing thread
        /// Выполняет инициализацию библиотеки: запускает поток обработки очереди обратных вызовов
        /// </summary>
        public bool ConnectorInitialize()
        {
            try
            {
                IntPtr pResult = Initialize(MarshalUtf8.StringToHGlobalUtf8(_logPath), 1);

                if (!pResult.Equals(IntPtr.Zero))
                {
                    MarshalUtf8.PtrToStringUtf8(pResult);

                    FreeMemory(pResult);

                    return false;
                }
                else
                {
                    FreeMemory(pResult);
                    return true;
                }
            }
            catch (Exception e)
            {
                SendLogMessage(e.ToString(), LogMessageType.Error);
                return false;
            }
        }

        /// <summary>
        /// disconnect to exchange
        /// разорвать соединение с биржей 
        /// </summary>
        public void Disconnect()
        {
            try
            {
                // formation of the command text / формирование текста команды
                string cmd = "<command id=\"disconnect\">";
                cmd = cmd + "</command>";

                // sending the command / отправка команды
                ConnectorSendCommand(cmd);
            }
            catch (Exception e)
            {
                SendLogMessage(e.ToString(), LogMessageType.Error);
            }
        }

        private bool _isLibraryInitialized = false;

        public void Dispose()
        {
            try
            {
                Disconnected();

                if (_isLibraryInitialized == true)
                {
                    Disconnect();
                    Thread.Sleep(2000);
                    bool res = ConnectorUnInitialize();

                    _isLibraryInitialized = !res;
                }
            }
            catch (Exception e)
            {
                SendLogMessage(e.ToString(), LogMessageType.Error);
            }
            finally
            {
                _newsIsSubscribed = false;

                _depths?.Clear();

                _depthsByBidAsk?.Clear();

                _depths = null;

                lock (_allCandleSeriesLocker)
                {
                    _allCandleSeries?.Clear();
                }

                _newMessage = new ConcurrentQueue<string>();

                _transaqSecuritiesInString = new ConcurrentQueue<string>();

                _securities = new List<Security>();

                _secsSpecification = new List<SecurityInfoUpd>();

                _subscribeSecurities = new List<Security>();

                _unsignedSecurities = new List<Security>();

                _mdQueue = new ConcurrentQueue<string>();

                _bestBidAsk = new ConcurrentQueue<string>();

                _myTradesQueue = new ConcurrentQueue<string>();

                _tradesQueue = new ConcurrentQueue<string>();

                _ordersQueue = new ConcurrentQueue<string>();

                _portfoliosQueue = new ConcurrentQueue<string>();

                _positionsQueue = new ConcurrentQueue<string>();

                _clientLimitsQueue = new ConcurrentQueue<string>();

                _clientInfoQueue = new ConcurrentQueue<string>();

                _candlesQueue = new ConcurrentQueue<string>();

                _activeOrders = new List<InfoActiveOrder>();

                lock (_orderKeysLocker)
                {
                    _tidToKey.Clear();
                    _keyToTid.Clear();
                    _tidInsertionOrder.Clear();
                }

                _securitiesUpdateExpiration = new List<Security>();

                _lastUpdateSecurityArrayTime = DateTime.MinValue;
            }
        }

        /// <summary>
        /// Shuts down the internal threads of the library, including completing thread queue callbacks
        /// Выполняет остановку внутренних потоков библиотеки, в том числе завершает поток обработки очереди обратных вызовов
        /// </summary>
        public bool ConnectorUnInitialize()
        {
            try
            {
                IntPtr pResult = UnInitialize();

                if (!pResult.Equals(IntPtr.Zero))
                {
                    MarshalUtf8.PtrToStringUtf8(pResult);
                    FreeMemory(pResult);
                    return false;
                }
                else
                {
                    FreeMemory(pResult);
                    return true;
                }
            }
            catch (Exception e)
            {
                SendLogMessage(e.ToString(), LogMessageType.Error);
                return false;
            }
        }

        public event Action ConnectEvent;

        public event Action DisconnectEvent;

        // Field-like event: AServer subscribes here and the Converter thread raises
        // it on the soft-reconnect branch below.
        public event Action ForceCheckOrdersAfterReconnectEvent;

        public bool IsCompletelyDeleted { get; set; }

        #endregion

        #region 2 Properties

        private bool _useMoexStock = false;

        private bool _useFunds = false;

        private bool _useOtcStock = false;

        private bool _useFutures = false;

        private bool _useOptions = false;

        private bool _useCurrency = false;

        private bool _useOther = false;

        private bool _fullLog;

        private bool _fullMarketDepthIsOn;

        private bool _reconectingAfterNone = false;

        private bool _useCredit = true;

        private ConcurrentDictionary<string, bool> _securityUseCredit = new ConcurrentDictionary<string, bool>();

        #endregion

        #region 3 Client to Transaq

        private void Connected()
        {
            SendLogMessage("Transaq client activated ", LogMessageType.System);

            if (ServerStatus != ServerConnectStatus.Connect)
            {
                ServerStatus = ServerConnectStatus.Connect;
                ConnectEvent?.Invoke();

                List<Security> toResubscribe = new List<Security>();

                lock (_subscribeSecuritiesLocker)
                {
                    toResubscribe.AddRange(_subscribeSecurities);
                    _subscribeSecurities.Clear();
                }

                for (int i = 0; i < toResubscribe.Count; i++)
                {
                    Subscribe(toResubscribe[i]);
                }
            }
        }

        private void Disconnected()
        {
            if (ServerStatus != ServerConnectStatus.Disconnect)
            {
                SendLogMessage("Transaq client disconnected ", LogMessageType.System);

                ServerStatus = ServerConnectStatus.Disconnect;
                DisconnectEvent?.Invoke();
            }
        }

        private void NeedChangePassword()
        {
            Application.Current.Dispatcher.Invoke((Action)delegate
            {
                string message = OsLocalization.Market.Message94;

                ChangeTransaqPassword changeTransaqPasswordWindow = new ChangeTransaqPassword(message, this);
                changeTransaqPasswordWindow.ShowDialog();
            });
        }

        private void ButtonClickChangePasswordWindowShow()
        {
            ChangeTransaqPassword changeTransaqPassword = new ChangeTransaqPassword(this);
            changeTransaqPassword.ShowDialog();
        }

        public void ChangePassword(string oldPassword, string newPassword, ChangeTransaqPassword window)
        {
            try
            {
                if (ServerStatus == ServerConnectStatus.Disconnect)
                {
                    window.TextInfo.Text = OsLocalization.Market.Label102;
                    return;
                }

                string cmd = $"<command id=\"change_pass\" oldpass=\"{oldPassword}\" newpass=\"{newPassword}\"/>";

                // sending command / отправка команды
                string res = ConnectorSendCommand(cmd);

                if (res == "<result success=\"true\"/>")
                {
                    ((ServerParameterPassword)ServerParameters[1]).Value = newPassword;
                    window.TextInfo.Text = OsLocalization.Market.Label103;
                }
                else
                {
                    window.TextInfo.Text = res;
                }

                Dispose();
            }
            catch (Exception ex)
            {
                window.TextInfo.Text = ex.ToString();
            }
        }

        #endregion

        #region 4 Securities

        public void GetSecurities() { }

        private List<Security> _securities = new List<Security>();

        private List<Security> _securitiesUpdateExpiration = new List<Security>();

        private ConcurrentQueue<string> _transaqSecuritiesInString = new ConcurrentQueue<string>();

        private List<SecurityInfoUpd> _secsSpecification = new List<SecurityInfoUpd>();

        private static readonly string[] _transaqDateFormats = new string[]
        {
            "dd.MM.yyyy",
            "dd.MM.yyyy HH:mm:ss",
            "yyyy-MM-dd",
            "yyyy-MM-dd HH:mm:ss",
            "yyyy-MM-ddTHH:mm:ss",
            "yyyyMMdd"
        };

        private readonly HashSet<string> _badExpirationValuesLogged = new HashSet<string>();

        private const int BadExpirationLogCap = 100;

        /// <summary>
        /// Разбор дат из sec_info. Сервер может прислать мусор вместо даты (например ".000"),
        /// Convert.ToDateTime на таком значении бросал FormatException и останавливал
        /// ThreadUpdateAndSubscribeSecurity, а инструмент навсегда оставался без спецификации.
        /// </summary>
        private bool TryParseTransaqDate(string value, out DateTime date)
        {
            date = DateTime.MinValue;

            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            string trimmed = value.Trim();

            if (DateTime.TryParseExact(trimmed, _transaqDateFormats, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out date))
            {
                return true;
            }

            if (DateTime.TryParse(trimmed, CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
            {
                return true;
            }

            date = DateTime.MinValue;

            return false;
        }

        private void LogBadExpirationValue(SecurityInfo info, string value)
        {
            try
            {
                string secId = info != null ? info.SecId : null;
                string secCode = info != null ? info.SecCode : null;
                string secName = info != null ? info.SecName : null;
                string market = info != null ? info.Market : null;

                string key = secId + "|" + value;

                lock (_badExpirationValuesLogged)
                {
                    if (_badExpirationValuesLogged.Count > BadExpirationLogCap)
                    {
                        return;
                    }

                    if (!_badExpirationValuesLogged.Add(key))
                    {
                        return;
                    }

                    if (_badExpirationValuesLogged.Count == BadExpirationLogCap)
                    {
                        SendLogMessage("sec_info. Слишком много неизвестных форматов mat_date ("
                            + BadExpirationLogCap + "). Дальше такие сообщения не логируются.",
                            LogMessageType.Warning);
                    }
                }

                SendLogMessage("sec_info. mat_date в неизвестном формате: '" + value + "'. Бумага: secid "
                    + secId + ", seccode " + secCode + ", " + secName + ", market " + market
                    + ". Дата экспирации не установлена.", LogMessageType.Warning);
            }
            catch (Exception error)
            {
                SendLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void ThreadUpdateAndSubscribeSecurity()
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

                    if (!_transaqSecuritiesInString.IsEmpty)
                    {
                        DateTime waitStart = DateTime.Now;

                        while (true)
                        {
                            Thread.Sleep(500);

                            if (_lastUpdateSecurityArrayTime == DateTime.MinValue
                                && waitStart.AddSeconds(60) > DateTime.Now)
                            {
                                continue;
                            }
                            if (_lastUpdateSecurityArrayTime.AddSeconds(3) > DateTime.Now
                                && waitStart.AddSeconds(60) > DateTime.Now)
                            {
                                continue;
                            }

                            break;
                        }

                        bool isChangedSecurity = false;
                        while (_transaqSecuritiesInString.IsEmpty == false)
                        {
                            string curArray = null;

                            if (_transaqSecuritiesInString.TryDequeue(out curArray))
                            {
                                if (IsCreateSecurities(curArray))
                                {
                                    isChangedSecurity = true;
                                }
                            }
                        }

                        if (!isChangedSecurity)
                        {
                            continue;
                        }

                        _securities.RemoveAll(s => s == null);

                        if (_securities.Count == 0)
                        {
                            continue;
                        }

                        SecurityEvent?.Invoke(_securities);

                        _needToUpdateSpecifications = true;

                        SendLogMessage("Securities count: " + _securities.Count, LogMessageType.System);
                    }
                    else if (!_securityInfoQueue.IsEmpty)
                    {
                        string data = null;

                        if (_securityInfoQueue.TryDequeue(out data))
                        {
                            SecurityInfo transaqSecurities = _deserializer.Deserialize<SecurityInfo>(new RestResponse() { Content = data });

                            if (transaqSecurities != null
                                && !string.IsNullOrEmpty(transaqSecurities.SecId))
                            {
                                for (int i = 0; i < _securitiesUpdateExpiration.Count; i++)
                                {
                                    if (_securitiesUpdateExpiration[i].NameId != transaqSecurities.SecId)
                                    {
                                        continue;
                                    }

                                    if (TryParseTransaqDate(transaqSecurities.MatDate, out DateTime expiration))
                                    {
                                        _securitiesUpdateExpiration[i].Expiration = expiration;
                                    }
                                    else if (!string.IsNullOrEmpty(transaqSecurities.MatDate))
                                    {
                                        LogBadExpirationValue(transaqSecurities, transaqSecurities.MatDate);
                                    }

                                    // инструмент вынимаем из очереди ожидания в любом случае,
                                    // иначе одного кривого mat_date хватит, чтобы список никогда не опустел
                                    _securitiesUpdateExpiration.RemoveAt(i);

                                    break;
                                }
                            }

                            if (_securitiesUpdateExpiration.Count == 0)
                            {
                                SecurityEvent?.Invoke(_securities);
                            }
                        }
                    }
                    else if (_unsignedSecurities.Count != 0)
                    {
                        Security security = null;

                        lock (_subscribeSecuritiesLocker)
                        {
                            if (_unsignedSecurities.Count != 0)
                            {
                                security = _unsignedSecurities[0];
                                _unsignedSecurities.RemoveAt(0);
                            }
                        }

                        if (security == null)
                        {
                            continue;
                        }

                        string secKey = security.Name + "_" + security.NameClass;

                        if (_lastSubscribeAttemptTime.TryGetValue(secKey, out DateTime lastAttempt)
                            && lastAttempt.AddSeconds(30) > DateTime.Now)
                        {
                            lock (_subscribeSecuritiesLocker)
                            {
                                _unsignedSecurities.Add(security);
                            }

                            Thread.Sleep(1000);
                            continue;
                        }

                        _lastSubscribeAttemptTime[secKey] = DateTime.Now;

                        Subscribe(security);
                    }
                    else
                    {
                        Thread.Sleep(1000);
                    }
                }
                catch (Exception ex)
                {
                    SendLogMessage("ThreadUpdateAndSubscribeSecurity error: " + ex.ToString(), LogMessageType.Error);
                    Thread.Sleep(5000);
                }
            }
        }

        private void UpdateSecurity(SecurityInfoUpd secs)
        {
            bool isInArray = false;

            for (int i = 0; i < _secsSpecification.Count; i++)
            {
                if (_secsSpecification[i].Secid == secs.Secid)
                {
                    _secsSpecification[i] = secs;
                    isInArray = true;
                    break;
                }
            }

            if (isInArray == false)
            {
                _secsSpecification.Add(secs);
            }

            if (_securities == null ||
                _securities.Count == 0)
            {
                return;
            }

            _needToUpdateSpecifications = true;
        }

        private bool _needToUpdateSpecifications = false;

        private void UpDateAllSpecifications()
        {
            if (_needToUpdateSpecifications == false)
            {
                return;
            }

            _needToUpdateSpecifications = false;

            if (_securities == null ||
                _securities.Count == 0)
            {
                return;
            }

            if (_secsSpecification == null
                || _secsSpecification.Count == 0)
            {
                return;
            }

            for (int i = 0; i < _secsSpecification.Count; i++)
            {
                SecurityInfoUpd secInfo = _secsSpecification[i];

                for (int j = 0; j < _securities.Count; j++)
                {
                    Security secCur = _securities[j];

                    if (secCur.NameId == secInfo.Secid)
                    {
                        if (string.IsNullOrEmpty(secInfo.Maxprice) == false)
                        {
                            secCur.PriceLimitHigh = secInfo.Maxprice.ToDecimal();
                        }

                        if (string.IsNullOrEmpty(secInfo.Minprice) == false)
                        {
                            secCur.PriceLimitLow = secInfo.Minprice.ToDecimal();
                        }

                        if (string.IsNullOrEmpty(secInfo.Buy_deposit) == false)
                        {
                            secCur.MarginBuy = secInfo.Buy_deposit.ToDecimal();
                        }
                        if (string.IsNullOrEmpty(secInfo.Sell_deposit) == false)
                        {
                            secCur.MarginSell = secInfo.Sell_deposit.ToDecimal();
                        }

                        break;
                    }
                }
            }
        }

        private DateTime _lastUpdateSecurityArrayTime;

        private object _lockerCreateSecurities = new object();

        private bool IsCreateSecurities(string data)
        {
            lock (_lockerCreateSecurities)
            {
                List<TransaqEntity.Security> transaqSecurities = _deserializer.Deserialize<List<TransaqEntity.Security>>(new RestResponse() { Content = data });

                bool isChangedSecurity = false;

                for (int i = 0; i < transaqSecurities.Count; i++)
                {
                    TransaqEntity.Security securityData = transaqSecurities[i];

                    try
                    {
                        if (!CheckFilter(securityData))
                        {
                            continue;
                        }

                        Security security = new Security();

                        security.Name = securityData.Seccode;
                        security.NameFull = securityData.Shortname;
                        security.NameClass = securityData.Board;
                        security.NameId = securityData.Secid;
                        security.Decimals = Convert.ToInt32(securityData.Decimals);
                        security.Exchange = securityData.Market;
                        security.VolumeStep = 1;

                        if (securityData.Sectype == "FUT")
                        {
                            int countD = 0;

                            for (int i2 = 0; i2 < security.NameFull.Length; i2++)
                            {
                                if (security.NameFull[i2] == '-')
                                {
                                    countD++;
                                }
                            }

                            if (countD >= 2)
                            {
                                security.NameClass = "FUTSPREAD";
                            }
                        }

                        if (securityData.Sectype == "FUT")
                        {
                            security.SecurityType = SecurityType.Futures;
                            security.UsePriceStepCostToCalculateVolume = true;

                            string cmd = $"<command id=\"get_securities_info\">\r\n<secid>{security.NameId}</secid>\r\n</command>\r\n";

                            string res = ConnectorSendCommand(cmd);

                            if (res.StartsWith("<result success=\"true\""))
                            {
                                _securitiesUpdateExpiration.Add(security);
                            }
                        }
                        else if (securityData.Sectype == "SHARE")
                        {
                            security.SecurityType = SecurityType.Stock;
                        }
                        else if (securityData.Sectype == "OPT")
                        {
                            security.SecurityType = SecurityType.Option;
                            security.UsePriceStepCostToCalculateVolume = true;

                            string cmd = $"<command id=\"get_securities_info\">\r\n<secid>{security.NameId}</secid>\r\n</command>\r\n";

                            string res = ConnectorSendCommand(cmd);

                            if (res.StartsWith("<result success=\"true\""))
                            {
                                _securitiesUpdateExpiration.Add(security);
                            }
                        }
                        else if (securityData.Sectype == "BOND")
                        {
                            security.SecurityType = SecurityType.Bond;
                        }
                        else if (securityData.Sectype == "CURRENCY"
                            || securityData.Sectype == "CETS"
                            || security.NameClass == "CETS")
                        {
                            security.SecurityType = SecurityType.CurrencyPair;
                        }
                        else if (securityData.Sectype == "FUND")
                        {
                            security.SecurityType = SecurityType.Fund;
                        }
                        else if (security.NameClass == "MCT"
                           && (security.NameFull.Contains("call") || security.NameFull.Contains("put")))
                        {
                            security.NameClass = "MCT_put_call";
                            security.SecurityType = SecurityType.Option;
                            security.UsePriceStepCostToCalculateVolume = true;
                        }
                        else if (security.NameClass == "MCT")
                        {
                            security.SecurityType = SecurityType.Futures;
                            security.UsePriceStepCostToCalculateVolume = true;
                        }
                        else if (security.NameClass == "QUOTES")
                        {
                            // ignore
                        }
                        else if (security.NameClass == "DVP")
                        {
                            // ignore
                        }
                        else if (security.NameClass == "INDEXM"
                            || security.NameClass == "INDEXE"
                            || security.NameClass == "INDEXR")
                        {
                            security.SecurityType = SecurityType.Index;
                        }

                        if (security.SecurityType == SecurityType.None)
                        {
                            security.SecurityType = SecurityType.Bond;
                        }

                        bool useCreditAllowed = securityData.Opmask != null
                            && securityData.Opmask.Usecredit == "yes";

                        _securityUseCredit[security.Name + "_" + security.NameClass] = useCreditAllowed;

                        security.Lot = securityData.Lotsize.ToDecimal();

                        if (security.Lot == 0)
                        {
                            security.Lot = 1;
                        }

                        security.PriceStep = securityData.Minstep.ToDecimal();

                        if (security.PriceStep == 0
                            && security.SecurityType != SecurityType.Index)
                        {
                            continue;
                        }

                        decimal pointCost;

                        try
                        {
                            pointCost = securityData.Point_cost.ToDecimal();
                        }
                        catch
                        {
                            decimal.TryParse(securityData.Point_cost, NumberStyles.Float, CultureInfo.InvariantCulture, out pointCost);
                        }

                        if (security.SecurityType == SecurityType.Futures
                        || security.SecurityType == SecurityType.Option)
                        {
                            security.PriceStepCost = security.PriceStep * pointCost * (decimal)Math.Pow(10, security.Decimals - 2);
                        }
                        else
                        {
                            security.PriceStepCost = security.PriceStep;
                        }

                        if (securityData.Active == "true"
                            || security.SecurityType == SecurityType.Index)
                        {
                            security.State = SecurityStateType.Activ;
                        }
                        else
                        {
                            security.State = SecurityStateType.Close;
                        }

                        if (security.State != SecurityStateType.Activ)
                        {
                            continue;
                        }

                        if (_securities.Contains(security))
                        {
                            continue;
                        }

                        isChangedSecurity = true;
                        _securities.Add(security);
                    }
                    catch (Exception e)
                    {
                        SendLogMessage(e.Message, LogMessageType.Error);
                    }
                }

                if (isChangedSecurity)
                    return true;
                else
                    return false;
            }
        }

        private object _filterLocker = new object();

        private bool CheckFilter(TransaqEntity.Security security)
        {
            lock (_filterLocker)
            {
                if (security.Sectype == "SHARE")
                {
                    if (security.Board == "TQTF" || security.Board == "TQIF") // Фонды
                    {
                        if (_useFunds)
                        {
                            return true;
                        }
                    }

                    if (security.Board == "MTQR" || security.Board == "SPFEQ") // другие внебиржевые акции
                    {
                        if (_useOtcStock)
                        {
                            return true;
                        }
                    }

                    if (security.Board == "TQBR") // moex акции
                    {
                        if (_useMoexStock)
                        {
                            return true;
                        }
                    }

                    return false;
                }

                if (security.Sectype == "FUT")
                {
                    if (_useFutures)
                    {
                        return true;
                    }
                    return false;
                }

                if (security.Sectype == "OPT")
                {
                    if (_useOptions)
                    {
                        return true;
                    }
                    return false;
                }

                if (security.Sectype == "CETS" || security.Sectype == "CURRENCY")
                {
                    if (_useCurrency)
                    {
                        return true;
                    }
                    return false;
                }

                if (_useOther)
                {
                    return true;
                }

                return false;
            }
        }

        public event Action<List<Security>> SecurityEvent;

        #endregion

        #region 5 Portfolios

        public void GetPortfolios()
        {

        }

        private List<Portfolio> _portfolios;

        private void CycleGettingPortfolios()
        {
            while (true)
            {
                try
                {
                    Thread.Sleep(3000);

                    if (ServerStatus == ServerConnectStatus.Disconnect)
                    {
                        continue;
                    }

                    if (_clients == null || _clients.Count == 0)
                    {
                        continue;
                    }

                    for (int i = 0; i < _clients.Count; i++)
                    {
                        if (ServerStatus == ServerConnectStatus.Disconnect)
                        {
                            break;
                        }

                        Client client = _clients[i];

                        string command;

                        if (client.Type == "mct")
                        {
                            command = $"<command id=\"get_portfolio_mct\" client=\"{client.Id}\"/>";

                            string res = ConnectorSendCommand(command);

                            if (res != "<result success=\"true\"/>")
                            {
                                Thread.Sleep(5000);
                            }
                        }
                        else
                        {
                            if (!string.IsNullOrEmpty(client.Union))
                            {
                                command = $"<command id=\"get_mc_portfolio\" union=\"{client.Union}\"/>";
                            }
                            else
                            {
                                command = $"<command id=\"get_mc_portfolio\" client=\"{client.Id}\"/>";
                            }

                            string res = ConnectorSendCommand(command);

                            if (res != "<result success=\"true\"/>")
                            {
                                Thread.Sleep(5000);
                            }
                        }

                        if (string.IsNullOrEmpty(client.Union) && !string.IsNullOrEmpty(client.Forts_acc))
                        {
                            command = $"<command id=\"get_client_limits\" client=\"{client.Id}\"/>";
                            string res = ConnectorSendCommand(command);

                            if (res != "<result success=\"true\"/>")
                            {
                                Thread.Sleep(5000);
                            }
                        }
                    }
                }
                catch (Exception error)
                {
                    SendLogMessage("CycleGettingPortfolios error: " + error.ToString(), LogMessageType.Error);
                    Thread.Sleep(5000);
                }
            }
        }

        private List<Client> _clients;

        /// <summary>
        /// Соответствие борд -> market id. Заполняется из сообщения &lt;boards&gt;, которое сервер
        /// присылает при подключении. Нужен для выбора конкретного торгового счёта под заявку.
        /// </summary>
        private readonly Dictionary<string, string> _boardMarket = new Dictionary<string, string>();

        private readonly object _boardMarketLocker = new object();

        private readonly object _clientsLocker = new object();

        private void ParseBoards(string data)
        {
            try
            {
                Boards boards = Deserialize<Boards>(data);

                if (boards == null || boards.List == null)
                {
                    return;
                }

                lock (_boardMarketLocker)
                {
                    for (int i = 0; i < boards.List.Count; i++)
                    {
                        BoardInfo board = boards.List[i];

                        if (board == null
                            || string.IsNullOrEmpty(board.Id)
                            || string.IsNullOrEmpty(board.Market))
                        {
                            continue;
                        }

                        _boardMarket[board.Id] = board.Market;
                    }
                }
            }
            catch (Exception error)
            {
                SendLogMessage("ParseBoards error: " + error, LogMessageType.Error);
            }
        }

        /// <summary>
        /// Ищет id торгового счёта (client), который обслуживает указанный борд в рамках объединённого счёта (union).
        /// Возвращает null, если однозначно выбрать счёт нельзя.
        /// clientsLoaded = false означает, что сервер ещё не присылал список счетов (данные не готовы),
        /// diagnostic — текст причины для лога заявки.
        /// </summary>
        private string ResolveClientForBoard(string union, string board, out bool clientsLoaded, out string diagnostic)
        {
            clientsLoaded = false;
            diagnostic = null;

            try
            {
                if (string.IsNullOrEmpty(union))
                {
                    diagnostic = "пустой union в имени портфеля";
                    return null;
                }

                string market = null;

                lock (_boardMarketLocker)
                {
                    if (!string.IsNullOrEmpty(board))
                    {
                        _boardMarket.TryGetValue(board, out market);
                    }
                }

                lock (_clientsLocker)
                {
                    if (_clients == null || _clients.Count == 0)
                    {
                        diagnostic = "список торговых счетов ещё не загружен";
                        return null;
                    }

                    clientsLoaded = true;

                    List<Client> candidates = _clients.FindAll(
                        c => c != null
                        && !string.IsNullOrEmpty(c.Id)
                        && string.Equals(c.Union, union, StringComparison.OrdinalIgnoreCase));

                    if (candidates.Count == 0)
                    {
                        diagnostic = "в union " + union + " нет ни одного торгового счёта";
                        return null;
                    }

                    if (!string.IsNullOrEmpty(market))
                    {
                        List<Client> byMarket = candidates.FindAll(c => c.Market == market);

                        if (byMarket.Count == 1)
                        {
                            return byMarket[0].Id;
                        }

                        if (byMarket.Count > 1)
                        {
                            // валюта счёта — второй признак после рынка
                            Client rub = byMarket.Find(c => c.Currency == "RUB");
                            Client usd = byMarket.Find(c => c.Currency == "USD");

                            if (rub != null && usd == null)
                            {
                                return rub.Id;
                            }

                            if (usd != null && rub == null)
                            {
                                return usd.Id;
                            }

                            diagnostic = "для борда " + board + " (market " + market + ") в union "
                                + union + " несколько счетов: " + FormatClients(byMarket);

                            return null;
                        }
                    }

                    if (candidates.Count == 1)
                    {
                        return candidates[0].Id;
                    }

                    string marketText = string.IsNullOrEmpty(market) ? "неизвестен" : market;

                    diagnostic = "для борда " + board + " (market " + marketText + ") в union " + union
                        + " подходящий счёт не найден. Есть счета: " + FormatClients(candidates);

                    return null;
                }
            }
            catch (Exception error)
            {
                diagnostic = "ошибка подбора торгового счёта: " + error.Message;

                SendLogMessage("ResolveClientForBoard error: " + error, LogMessageType.Error);

                return null;
            }
        }

        private static string FormatClients(List<Client> clients)
        {
            string result = string.Empty;

            for (int i = 0; i < clients.Count; i++)
            {
                result += clients[i].Id + "(market " + clients[i].Market + ", " + clients[i].Currency
                    + ", " + clients[i].Type + ") ";
            }

            return result;
        }

        private void ClientsInfoUpdate(Client clientInfo)
        {
            try
            {
                if (clientInfo == null || string.IsNullOrEmpty(clientInfo.Id))
                {
                    return;
                }

                lock (_clientsLocker)
                {
                    if (_clients == null)
                    {
                        _clients = new List<Client>();
                    }

                    // дедупликация по id: сервер повторяет <client> на каждый RELOAD CLN,
                    // раньше счёт находился по константному предикату и список разрастался копиями
                    Client needClient = _clients.Find(c => c != null && c.Id == clientInfo.Id);

                    if (clientInfo.Remove == "true")
                    {
                        if (needClient != null)
                        {
                            _clients.Remove(needClient);
                        }

                        return;
                    }

                    if (needClient == null)
                    {
                        _clients.Add(clientInfo);
                    }
                    else
                    {
                        needClient.Market = clientInfo.Market;
                        needClient.Currency = clientInfo.Currency;
                        needClient.Type = clientInfo.Type;
                        needClient.Union = clientInfo.Union;
                        needClient.Forts_acc = clientInfo.Forts_acc;
                    }
                }
            }
            catch (Exception error)
            {
                SendLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void UpdateClientPortfolio(string portfolio)
        {
            try
            {
                if (_portfolios == null)
                {
                    _portfolios = new List<Portfolio>();
                }

                Portfolio unitedPortfolio = ParsePortfolio(portfolio);

                Portfolio needPortfolio = _portfolios.Find(p => p.Number == unitedPortfolio.Number);

                if (needPortfolio != null)
                {
                    _portfolios.Remove(needPortfolio);
                }
                _portfolios.Add(unitedPortfolio);

                PortfolioEvent?.Invoke(_portfolios);
            }
            catch (Exception error)
            {
                SendLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private Portfolio ParsePortfolio(string data)
        {
            XmlDocument doc = new XmlDocument();
            doc.LoadXml(data);

            XmlElement root = doc.DocumentElement;

            if (root == null)
            {
                return null;
            }

            string union = root.GetAttribute("union");
            string client = root.GetAttribute("client");

            XmlNode openEquity = root.SelectSingleNode("open_equity");
            XmlNode equity = root.SelectSingleNode("equity");
            XmlNode go = root.SelectSingleNode("go");
            XmlNode cover = root.SelectSingleNode("cover");
            XmlNode pnl = root.SelectSingleNode("unrealized_pnl");

            XmlNodeList allSecurity = root.GetElementsByTagName("security");

            Portfolio portfolio = new Portfolio();

            if (openEquity != null)
            {
                portfolio.ValueBegin = openEquity.InnerText.ToDecimal();
            }
            if (equity != null)
            {
                portfolio.ValueCurrent = equity.InnerText.ToDecimal();
            }
            if (equity != null
                && cover != null
                && go != null)
            {
                decimal allValue = equity.InnerText.ToDecimal();
                decimal coverValue = cover.InnerText.ToDecimal();
                decimal blockValue = go.InnerText.ToDecimal();
                portfolio.ValueBlocked =
                    (allValue
                    - coverValue)
                    + blockValue;
            }

            if (pnl != null)
            {
                portfolio.UnrealizedPnl = pnl.InnerText.ToDecimal();
            }

            if (!string.IsNullOrEmpty(union))
            {
                portfolio.Number = "United_" + union;
            }
            else
            {
                portfolio.Number = client;
            }

            List<decimal> coverByAllPositions = new List<decimal>();

            for (int i = 0; i < allSecurity.Count; i++)
            {
                XmlNode node = (XmlNode)allSecurity[i];

                PositionOnBoard pos = new PositionOnBoard();

                pos.SecurityNameCode = node.SelectSingleNode("seccode")?.InnerText;
                pos.PortfolioName = portfolio.Number;

                string marketCode = node.SelectSingleNode("market")?.InnerText;

                XmlNode beginNode = node.SelectSingleNode("open_balance");
                XmlNode buyNode = node.SelectSingleNode("bought");
                XmlNode sellNode = node.SelectSingleNode("sold");
                XmlNode pnlPos = node.SelectSingleNode("unrealized_pnl");

                XmlNode coverSec = node.SelectSingleNode("cover");
                coverByAllPositions.Add(coverSec.InnerText.ToDecimal());

                decimal lot = 1;

                for (int j = 0; j < _securities.Count; j++)
                {
                    if (pos.SecurityNameCode == _securities[j].Name && marketCode == _securities[j].Exchange)
                    {
                        lot = _securities[j].Lot;
                        break;
                    }
                }

                if (beginNode != null)
                {
                    pos.ValueBegin = beginNode.InnerText.ToDecimal() / lot;
                }

                if (pnlPos != null)
                {
                    pos.UnrealizedPnl = pnlPos.InnerText.ToDecimal();
                }

                if (buyNode != null &&
                    sellNode != null)
                {
                    pos.ValueCurrent = pos.ValueBegin + buyNode.InnerText.ToDecimal() / lot - sellNode.InnerText.ToDecimal() / lot;
                }

                portfolio.SetNewPosition(pos);
            }

            // остатки по портфелю в валюте портфеля

            XmlNode currencyPortfolio = root.SelectSingleNode("portfolio_currency");

            if (currencyPortfolio != null)
            {
                XmlNode balance = currencyPortfolio.SelectSingleNode("cover");
                string cr = currencyPortfolio.Attributes[0].Value;

                PositionOnBoard posCur = new PositionOnBoard();
                posCur.SecurityNameCode = cr;
                posCur.PortfolioName = portfolio.Number;

                if (coverByAllPositions.Count > 0)
                {
                    decimal summCover = 0;

                    for (int i = 0; i < coverByAllPositions.Count; i++)
                    {
                        summCover += coverByAllPositions[i];
                    }

                    decimal allValue = equity.InnerText.ToDecimal();
                    posCur.ValueCurrent = allValue - summCover;
                }

                portfolio.SetNewPosition(posCur);
            }

            return portfolio;
        }

        private void UpdateClientLimits(ClientLimits clientLimits)
        {
            try
            {
                if (_portfolios == null)
                {
                    return;
                }

                Portfolio needPortfolio = _portfolios.Find(p => p.Number == clientLimits.Client);

                if (needPortfolio != null)
                {
                    InitPortfolio(needPortfolio, clientLimits);
                }

                PortfolioEvent?.Invoke(_portfolios);

            }
            catch (Exception error)
            {
                SendLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private Portfolio InitPortfolio(Portfolio portfolio, ClientLimits clientLimits)
        {
            portfolio.ValueBegin = clientLimits.MoneyCurrent.ToDecimal();
            portfolio.ValueCurrent = clientLimits.MoneyFree.ToDecimal();
            portfolio.ValueBlocked = clientLimits.MoneyReserve.ToDecimal();
            portfolio.UnrealizedPnl = clientLimits.Profit.ToDecimal();

            return portfolio;
        }

        private void UpdateClientPositions(TransaqPositions transaqPositions)
        {
            if (_portfolios == null)
            {
                _portfolios = new List<Portfolio>();
            }

            if (transaqPositions.Forts_position.Count == 0)
            {
                for (int i = 0; i < _portfolios.Count; i++)
                {
                    Portfolio portfolio = _portfolios[i];
                    portfolio.ClearPositionOnBoard();
                }
            }
            else
            {
                for (int i = 0; i < transaqPositions.Forts_position.Count; i++)
                {
                    Forts_position fortsPosition = transaqPositions.Forts_position[i];
                    Portfolio needPortfolio = _portfolios.Find(p => p.Number == fortsPosition.Client);

                    if (needPortfolio != null)
                    {
                        PositionOnBoard pos = new PositionOnBoard()
                        {
                            SecurityNameCode = fortsPosition.Seccode,
                            ValueBegin = fortsPosition.Startnet.ToDecimal(),
                            ValueCurrent = fortsPosition.Totalnet.ToDecimal(),
                            ValueBlocked = fortsPosition.Openbuys.ToDecimal() +
                                           fortsPosition.Opensells.ToDecimal(),
                            PortfolioName = needPortfolio.Number,

                        };
                        needPortfolio.SetNewPosition(pos);
                    }
                }
            }

            PortfolioEvent?.Invoke(_portfolios);
        }

        public event Action<List<Portfolio>> PortfolioEvent;

        #endregion

        #region 6 Data

        public List<Trade> GetTickDataToSecurity(Security security, DateTime startTime, DateTime endTime, DateTime actualTime)
        {
            return null;
        }

        public List<Candle> GetCandleDataToSecurity(Security security, TimeFrameBuilder timeFrameBuilder, DateTime startTime, DateTime endTime,
            DateTime actualTime)
        {
            return null;
        }

        public List<Candle> GetLastCandleHistory(Security security, TimeFrameBuilder timeFrameBuilder, int candleCount)
        {
            // stopped or disconnected — don't send command and don't raise Error (server stop is a routine, not a failure)
            if (ServerStatus != ServerConnectStatus.Connect)
            {
                // security?.Name: this log runs outside try, a raw NRE here would escape the method (master threw inside try -> Error + null)
                SendLogMessage($"Candle history request for {security?.Name} skipped: not connected. ServerStatus before rate gate wait: {ServerStatus}", LogMessageType.System);
                return null;
            }

            _rateGateCandle.WaitToProceed();

            // the status can drop while the rate gate holds the thread. TML rejects commands without connection
            if (ServerStatus != ServerConnectStatus.Connect)
            {
                SendLogMessage($"Candle history request for {security?.Name} aborted after rate-gate wait. ServerStatus: {ServerStatus}", LogMessageType.System);
                return null;
            }

            try
            {
                int newTf;
                int oldTf;
                string needPeriodId = GetNeedIdPeriod(timeFrameBuilder.TimeFrame, out newTf, out oldTf);

                lock (_allCandleSeriesLocker)
                {
                    _allCandleSeries.RemoveAll(s => s.Seccode == security.Name && s.Period == needPeriodId);
                }

                string cmd = "<command id=\"gethistorydata\">";
                cmd += "<security>";

                string board = security.NameClass;

                if (board == "FUTSPREAD")
                {
                    board = "FUT";
                }

                cmd += "<board>" + board + "</board>";
                cmd += "<seccode>" + security.Name + "</seccode>";
                cmd += "</security>";
                cmd += "<period>" + needPeriodId + "</period>";
                cmd += "<count>" + candleCount + "</count>";
                cmd += "<reset>" + "true" + "</reset>";
                cmd += "</command>";

                // sending command / отправка команды
                string res = ConnectorSendCommand(cmd);

                SendLogMessage($"Candle history command sent for {security.Name}. ServerStatus: {ServerStatus}, result: {res}", LogMessageType.System);

                if (res != "<result success=\"true\"/>")
                {
                    // connection was closed after the re-check (Stop/rate-gate race): DLL rejects the command — routine, not Error, and no reason to wait
                    if (ServerStatus != ServerConnectStatus.Connect)
                    {
                        SendLogMessage(OsLocalization.Market.Message95 + "  " + res, LogMessageType.System);
                        return null;
                    }

                    SendLogMessage(OsLocalization.Market.Message95 + "  " + res, LogMessageType.Error);
                }

                DateTime startLoadingTime = DateTime.Now;

                while (true)
                {
                    TransaqEntity.Candles candles = null;

                    lock (_allCandleSeriesLocker)
                    {
                        for (int i = 0; i < _allCandleSeries.Count; i++)
                        {
                            TransaqEntity.Candles curSeries = _allCandleSeries[i];

                            if (curSeries.Seccode == security.Name && curSeries.Period == needPeriodId)
                            {
                                candles = curSeries;
                                break;
                            }
                        }
                    }

                    if (candles != null
                        && candles.Status == "3")
                    {
                        SendLogMessage($"Candle history for {security.Name} is temporarily unavailable. Try again later.", LogMessageType.Error);

                        lock (_allCandleSeriesLocker)
                        {
                            _allCandleSeries.Remove(candles);
                        }

                        return null;
                    }

                    bool isComplete = candles != null
                        && (candles.Status == "0"
                            || candles.Status == "1"
                            || string.IsNullOrEmpty(candles.Status));

                    if (isComplete == false)
                    {
                        // connection closed while waiting for history — abort quietly, without Error and without the full timeout
                        if (ServerStatus != ServerConnectStatus.Connect)
                        {
                            SendLogMessage($"Waiting for candle history for {security.Name} aborted: connection closed.", LogMessageType.System);

                            lock (_allCandleSeriesLocker)
                            {
                                if (candles != null)
                                {
                                    _allCandleSeries.Remove(candles);
                                }
                            }

                            return null;
                        }

                        if (startLoadingTime.AddSeconds(20) > DateTime.Now)
                        {
                            Thread.Sleep(200);
                            continue;
                        }

                        if (candles == null)
                        {
                            break;
                        }
                    }

                    List<Candle> donorCandles = ParseCandles(candles);
                    List<Candle> newCandle = new List<Candle>();

                    if ((timeFrameBuilder.TimeFrame == TimeFrame.Min1 && needPeriodId == "1") ||
                        (timeFrameBuilder.TimeFrame == TimeFrame.Min5 && needPeriodId == "2") ||
                        (timeFrameBuilder.TimeFrame == TimeFrame.Min15 && needPeriodId == "3") ||
                        (timeFrameBuilder.TimeFrame == TimeFrame.Hour1 && needPeriodId == "4") ||
                        (timeFrameBuilder.TimeFrame == TimeFrame.Day && needPeriodId == "5"))
                    {
                        newCandle = donorCandles;
                    }
                    else
                    {
                        newCandle = BuildCandles(donorCandles, newTf, oldTf);
                    }

                    for (int i = 0; newCandle != null && i < newCandle.Count; i++)
                    {
                        if (newCandle[i] == null)
                        {
                            newCandle.RemoveAt(i);
                            i--;
                        }
                    }

                    for (int i = 1; newCandle != null && i < newCandle.Count; i++)
                    {
                        if (newCandle[i - 1].TimeStart == newCandle[i].TimeStart)
                        {
                            newCandle.RemoveAt(i);
                            i--;
                        }
                    }

                    for (int i = 0; newCandle != null && i < newCandle.Count; i++)
                    {
                        if (newCandle[i].Open == 0
                        || newCandle[i].High == 0
                        || newCandle[i].Low == 0
                            || newCandle[i].Close == 0)
                        {
                            newCandle.RemoveAt(i);
                            i--;
                        }
                    }

                    lock (_allCandleSeriesLocker)
                    {
                        _allCandleSeries.Remove(candles);
                    }

                    return newCandle;

                }

                SendLogMessage($"No candle data was received for the security {security.Name}", LogMessageType.Error);

                return null;
            }
            catch (Exception ex)
            {
                SendLogMessage("Error GetCandles  " + ex.ToString(), LogMessageType.Error);
                return null;
            }
        }

        private RateGate _rateGateCandle = new RateGate(1, TimeSpan.FromMilliseconds(300));

        private List<Candle> ParseCandles(TransaqEntity.Candles candles)
        {
            try
            {
                List<Candle> osCandles = new List<Candle>();

                for (int i = 0; i < candles.Candle.Count; i++)
                {
                    Candle osCandle = new Candle();
                    osCandle.Open = candles.Candle[i].Open.ToDecimal();
                    osCandle.High = candles.Candle[i].High.ToDecimal();
                    osCandle.Low = candles.Candle[i].Low.ToDecimal();
                    osCandle.Close = candles.Candle[i].Close.ToDecimal();
                    osCandle.Volume = candles.Candle[i].Volume.ToDecimal();
                    osCandle.TimeStart = DateTime.Parse(candles.Candle[i].Date);

                    if (string.IsNullOrEmpty(candles.Candle[i].Oi) == false)
                    {
                        osCandle.OpenInterest = candles.Candle[i].Oi.ToDecimal();
                    }

                    osCandles.Add(osCandle);
                }

                return osCandles;
            }
            catch
            {
                return null;
            }
        }

        private void MergeCandleSeries(TransaqEntity.Candles newCandles)
        {
            lock (_allCandleSeriesLocker)
            {
                TransaqEntity.Candles existing = null;

                for (int i = 0; i < _allCandleSeries.Count; i++)
                {
                    if (_allCandleSeries[i].Seccode == newCandles.Seccode
                        && _allCandleSeries[i].Period == newCandles.Period)
                    {
                        existing = _allCandleSeries[i];
                        break;
                    }
                }

                if (existing == null
                    || existing.Status == "0"
                    || existing.Status == "1")
                {
                    if (existing != null)
                    {
                        _allCandleSeries.Remove(existing);
                    }

                    _allCandleSeries.Add(newCandles);

                    return;
                }

                existing.Status = newCandles.Status;

                if (newCandles.Candle == null
                    || newCandles.Candle.Count == 0)
                {
                    return;
                }

                DateTime lastDate = DateTime.Parse(existing.Candle[existing.Candle.Count - 1].Date);

                for (int i = 0; i < newCandles.Candle.Count; i++)
                {
                    if (DateTime.Parse(newCandles.Candle[i].Date) > lastDate)
                    {
                        existing.Candle.Add(newCandles.Candle[i]);
                    }
                }
            }
        }

        private List<Candle> BuildCandles(List<Candle> oldCandles, int needTf, int oldTf)
        {
            List<Candle> newCandles = new List<Candle>();

            if (oldCandles == null ||
                oldCandles.Count == 0)
            {
                return newCandles;
            }

            int index;

            if (needTf == 120) // если таймфрейм 2 часа
            {
                index = oldCandles.FindIndex(can => can.TimeStart.Hour % 2 == 0);
            }
            else if (needTf == 1440) // если таймфрейм 1 день
            {
                index = oldCandles.FindIndex(can => can.TimeStart.Hour == 10 &&
                                                    can.TimeStart.Minute == 0 &&
                                                    can.TimeStart.Second == 0);

                for (int i = index; i < oldCandles.Count; i++)
                {
                    if (oldCandles[i].TimeStart.Hour == 10 &&
                        oldCandles[i].TimeStart.Minute == 0 &&
                        oldCandles[i].TimeStart.Second == 0)
                    {
                        if (newCandles.Count != 0)
                        {
                            newCandles[newCandles.Count - 1].State = CandleState.Finished;
                        }
                        newCandles.Add(new Candle());
                        newCandles[newCandles.Count - 1].State = CandleState.None;
                        newCandles[newCandles.Count - 1].Open = oldCandles[i].Open;
                        newCandles[newCandles.Count - 1].TimeStart = oldCandles[i].TimeStart;
                        newCandles[newCandles.Count - 1].OpenInterest = oldCandles[i].OpenInterest;
                        newCandles[newCandles.Count - 1].Low = Decimal.MaxValue;
                    }

                    if (newCandles.Count == 0)
                    {
                        continue;
                    }

                    newCandles[newCandles.Count - 1].High = oldCandles[i].High > newCandles[newCandles.Count - 1].High
                        ? oldCandles[i].High
                        : newCandles[newCandles.Count - 1].High;

                    newCandles[newCandles.Count - 1].Low = oldCandles[i].Low < newCandles[newCandles.Count - 1].Low
                        ? oldCandles[i].Low
                        : newCandles[newCandles.Count - 1].Low;

                    newCandles[newCandles.Count - 1].Close = oldCandles[i].Close;
                    newCandles[newCandles.Count - 1].Volume += oldCandles[i].Volume;
                    newCandles[newCandles.Count - 1].OpenInterest = oldCandles[i].OpenInterest;
                }

                return newCandles;
            }
            else
            {
                // Ищем индекс первой свечи, у которой минута времени начала(TimeStart.Minute) кратна целевому таймфрейму
                index = oldCandles.FindIndex(can => can.TimeStart.Minute % needTf == 0);
            }

            if (index < 0)
            {
                index = 0;
            }

            Candle newCandle = null;

            for (int i = index; i < oldCandles.Count; i++)
            {
                Candle currentCandle = oldCandles[i];

                // Проверяем, нужно ли начать новую свечу
                if (newCandle == null || currentCandle.TimeStart.Subtract(newCandle.TimeStart).TotalMinutes >= needTf)
                {
                    // Завершаем предыдущую свечу, если она существует
                    if (newCandle != null)
                    {
                        newCandle.State = CandleState.Finished;
                        newCandles.Add(newCandle);
                    }

                    // Создаём новую свечу с выравниванием времени
                    newCandle = new Candle
                    {
                        TimeStart = currentCandle.TimeStart,
                        Open = currentCandle.Open,
                        OpenInterest = currentCandle.OpenInterest,
                        High = currentCandle.High,
                        Low = currentCandle.Low,
                        Volume = currentCandle.Volume,
                        Close = currentCandle.Close,
                        State = CandleState.Started
                    };

                    if (needTf <= 60
                        && currentCandle.TimeStart.Minute % needTf != 0)  //AVP, если свечка пришла в некратное ТФ время, например, был пропуск свечи, то ТФ правим на кратное. на MOEX  в пропущенные на клиринге свечках, на 10 минутках давало сбой - сдвиг свечек на 5 минут.
                    {
                        newCandle.TimeStart = currentCandle.TimeStart.AddMinutes((currentCandle.TimeStart.Minute % needTf) * -1);
                    }
                }
                else
                {
                    // Обновляем текущую свечу
                    newCandle.High = Math.Max(newCandle.High, currentCandle.High);
                    newCandle.Low = Math.Min(newCandle.Low, currentCandle.Low);
                    newCandle.Volume += currentCandle.Volume;
                    newCandle.OpenInterest = currentCandle.OpenInterest;
                    newCandle.Close = currentCandle.Close;
                }

                // Если это последняя свеча, добавляем её
                if (i == oldCandles.Count - 1)
                {
                    newCandle.State = CandleState.Started; // Оставляем как Started для последней свечи
                    newCandles.Add(newCandle);
                }
            }

            return newCandles;
        }

        private string GetNeedIdPeriod(TimeFrame tf, out int newTf, out int oldTf)
        {
            switch (tf)
            {
                case TimeFrame.Min1:
                    newTf = 1;
                    oldTf = 1;
                    return "1";
                case TimeFrame.Min2:
                    newTf = 2;
                    oldTf = 1;
                    return "1";
                case TimeFrame.Min3:
                    newTf = 3;
                    oldTf = 1;
                    return "1";
                case TimeFrame.Min5:
                    newTf = 5;
                    oldTf = 5;
                    return "2";
                case TimeFrame.Min10:
                    newTf = 10;
                    oldTf = 5;
                    return "2";
                case TimeFrame.Min20:
                    newTf = 20;
                    oldTf = 5;
                    return "2";
                case TimeFrame.Min15:
                    newTf = 15;
                    oldTf = 15;
                    return "3";
                case TimeFrame.Min30:
                    newTf = 30;
                    oldTf = 15;
                    return "3";
                case TimeFrame.Min45:
                    newTf = 45;
                    oldTf = 15;
                    return "3";
                case TimeFrame.Hour1:
                    newTf = 60;
                    oldTf = 60;
                    return "4";
                case TimeFrame.Hour2:
                    newTf = 120;
                    oldTf = 60;
                    return "4";
                case TimeFrame.Hour4:
                    newTf = 240;
                    oldTf = 60;
                    return "4";
                case TimeFrame.Day:
                    newTf = 1440;
                    oldTf = 1440;
                    return "5";
                default:
                    newTf = 0;
                    oldTf = 0;
                    return "6";
            }
        }

        private List<TransaqEntity.Candles> _allCandleSeries = new List<TransaqEntity.Candles>();

        private readonly object _allCandleSeriesLocker = new object();

        #endregion

        #region 7 Security subscribe

        private RateGate _rateGateSubscribe = new RateGate(1, TimeSpan.FromMilliseconds(300));

        private List<Security> _subscribeSecurities = new List<Security>();

        private List<Security> _unsignedSecurities = new List<Security>();

        private readonly object _subscribeSecuritiesLocker = new object();

        private Dictionary<string, DateTime> _lastSubscribeAttemptTime = new Dictionary<string, DateTime>();

        private HashSet<string> _subscribeFailLogged = new HashSet<string>();

        public void Subscribe(Security security)
        {
            if (ServerStatus == ServerConnectStatus.Disconnect)
            {
                return;
            }

            lock (_subscribeSecuritiesLocker)
            {
                for (int i = 0; i < _subscribeSecurities.Count; i++)
                {
                    if (_subscribeSecurities[i].Name == security.Name
                        && _subscribeSecurities[i].NameId == security.NameId
                         && _subscribeSecurities[i].NameFull == security.NameFull
                        && _subscribeSecurities[i].NameClass == security.NameClass)
                    {
                        return;
                    }
                }
            }

            if (CheckSecurityAvailability(security))
            {
                SubscribeRecursion(security, 1);
                return;
            }

            lock (_subscribeSecuritiesLocker)
            {
                bool isInQueue = false;

                for (int i = 0; i < _unsignedSecurities.Count; i++)
                {
                    if (_unsignedSecurities[i].Name == security.Name
                        && _unsignedSecurities[i].NameClass == security.NameClass)
                    {
                        isInQueue = true;
                        break;
                    }
                }

                if (isInQueue == false)
                {
                    _unsignedSecurities.Add(security);
                }

                string secKey = security.Name + "_" + security.NameClass;

                if (_subscribeFailLogged.Contains(secKey) == false)
                {
                    _subscribeFailLogged.Add(secKey);
                }
            }
        }

        private void SubscribeRecursion(Security security, int counter)
        {
            _rateGateSubscribe.WaitToProceed();

            if (ServerStatus == ServerConnectStatus.Disconnect)
            {
                // the re-subscribe loop popped this security. Abandoning it here would drop the subscription forever
                SendLogMessage($"Subscribe to {security.Name} skipped after rate-gate wait. ServerStatus: {ServerStatus}", LogMessageType.System);
                RequeueUnsignedSecurity(security);
                return;
            }

            string board = security.NameClass;

            if (board == "FUTSPREAD")
            {
                board = "FUT";
            }

            string cmdTrades = "<command id=\"subscribe\">";
            cmdTrades += "<alltrades>";
            cmdTrades += "<security>";
            cmdTrades += "<board>" + board + "</board>";
            cmdTrades += "<seccode>" + security.Name + "</seccode>";
            cmdTrades += "</security>";
            cmdTrades += "</alltrades>";
            cmdTrades += "</command>";

            // sending command / отправка команды
            string resTrades = ConnectorSendCommand(cmdTrades);

            if (resTrades != "<result success=\"true\"/>")
            {
                SendLogMessage($"Trades subscribe command rejected for {security.Name}. ServerStatus: {ServerStatus}, result: {resTrades}", LogMessageType.System);
            }

            string cmdDepth = "<command id=\"subscribe\">";

            if (_fullMarketDepthIsOn == true)
            {
                cmdDepth += "<quotes>";
            }
            else
            {
                cmdDepth += "<quotations>";
            }

            cmdDepth += "<security>";
            cmdDepth += "<board>" + board + "</board>";
            cmdDepth += "<seccode>" + security.Name + "</seccode>";
            cmdDepth += "</security>";

            if (_fullMarketDepthIsOn == true)
            {
                cmdDepth += "</quotes>";
            }
            else
            {
                cmdDepth += "</quotations>";
            }

            cmdDepth += "</command>";

            // the connection can drop between the two subscribe commands
            if (ServerStatus == ServerConnectStatus.Disconnect)
            {
                SendLogMessage($"Market depth subscribe to {security.Name} skipped before command. ServerStatus: {ServerStatus}", LogMessageType.System);
                RequeueUnsignedSecurity(security);
                return;
            }

            string resDepth = ConnectorSendCommand(cmdDepth);

            if (resDepth != "<result success=\"true\"/>")
            {
                SendLogMessage($"Market depth subscribe command rejected for {security.Name}. ServerStatus: {ServerStatus}, result: {resDepth}", LogMessageType.System);
            }

            bool tradesFailed = resTrades != "<result success=\"true\"/>";
            bool depthFailed = resDepth != "<result success=\"true\"/>";

            if (tradesFailed || depthFailed)
            {
                if (counter >= 3)
                {
                    if (tradesFailed)
                    {
                        SendLogMessage("Subscribe to trades error " + security.Name + "   " + resTrades, LogMessageType.Error);
                    }

                    if (depthFailed)
                    {
                        SendLogMessage("Subscribe to market depth error " + security.Name + "   " + resDepth, LogMessageType.Error);
                    }

                    lock (_subscribeSecuritiesLocker)
                    {
                        bool isInQueue = false;

                        for (int i = 0; i < _unsignedSecurities.Count; i++)
                        {
                            if (_unsignedSecurities[i].Name == security.Name
                                && _unsignedSecurities[i].NameClass == security.NameClass)
                            {
                                isInQueue = true;
                                break;
                            }
                        }

                        if (isInQueue == false)
                        {
                            _unsignedSecurities.Add(security);
                        }
                    }

                    return;
                }
                else
                {
                    if (ServerStatus == ServerConnectStatus.Disconnect)
                    {
                        SendLogMessage($"Subscribe retry to {security.Name} stopped. ServerStatus: {ServerStatus}", LogMessageType.System);
                        RequeueUnsignedSecurity(security);
                        return;
                    }

                    counter++;
                    SubscribeRecursion(security, counter);
                    return;
                }
            }

            lock (_subscribeSecuritiesLocker)
            {
                _subscribeSecurities.Add(security);
                _subscribeFailLogged.Remove(security.Name + "_" + security.NameClass);
            }
        }

        private void RequeueUnsignedSecurity(Security security)
        {
            bool requeued = false;

            lock (_subscribeSecuritiesLocker)
            {
                bool isInQueue = false;

                for (int i = 0; i < _unsignedSecurities.Count; i++)
                {
                    if (_unsignedSecurities[i].Name == security.Name
                        && _unsignedSecurities[i].NameClass == security.NameClass)
                    {
                        isInQueue = true;
                        break;
                    }
                }

                if (isInQueue == false)
                {
                    _unsignedSecurities.Add(security);
                    requeued = true;
                }
            }

            if (requeued)
            {
                SendLogMessage($"Security {security.Name} re-queued for subscribe retry", LogMessageType.System);
            }
        }

        public bool SubscribeNews()
        {
            if (ServerStatus == ServerConnectStatus.Disconnect)
            {
                return false;
            }

            _newsIsSubscribed = true;

            return true;
        }

        private bool _newsIsSubscribed = false;

        public event Action<News> NewsEvent;

        #endregion

        #region 8 Trade

        public void SendOrder(Order order)
        {
            try
            {
                string side = order.Side == Side.Buy ? "B" : "S";

                Security needSec = _securities.Find(
                    s => s.Name == order.SecurityNameCode &&
                    s.NameClass == order.SecurityClassCode);


                if (needSec == null)
                {
                    needSec = _securities.Find(
                    s => s.Name == order.SecurityNameCode);
                }

                string cmd = "<command id=\"neworder\">";
                cmd += "<security>";

                string board = needSec.NameClass;

                if (board == "FUTSPREAD")
                {
                    board = "FUT";
                }

                cmd += "<board>" + board + "</board>";
                cmd += "<seccode>" + needSec.Name + "</seccode>";
                cmd += "</security>";

                if (order.PortfolioNumber.StartsWith("United_"))
                {
                    string union = order.PortfolioNumber.Substring("United_".Length);

                    // Заявка по <union> на объединённом счёте Финама отвергается сервером
                    // ответом "Нет подходящего торгового счёта", если в union несколько счетов.
                    // Поэтому явно указываем счёт (client), подходящий борду заявки.
                    string resolveError;
                    bool clientsLoaded;

                    string clientId = ResolveClientForBoard(union, board, out clientsLoaded, out resolveError);

                    if (!string.IsNullOrEmpty(clientId))
                    {
                        cmd += "<client>" + clientId + "</client>";

                        SendLogMessage("SendOrder. Portfolio " + order.PortfolioNumber + " -> client "
                            + clientId + ", board " + board, LogMessageType.System);
                    }
                    else if (!clientsLoaded)
                    {
                        // счета ещё не пришли от сервера — шлём как раньше, по union
                        SendLogMessage("SendOrder. " + resolveError + ". Заявка будет отправлена по union "
                            + union + ".", LogMessageType.Warning);

                        cmd += "<union>" + union + "</union>";
                    }
                    else
                    {
                        // неоднозначность нельзя решать догадкой: сервер отклонит заявку без объяснения
                        SendLogMessage("SendOrderFall. Заявка не отправлена. " + resolveError, LogMessageType.Error);

                        order.State = OrderStateType.Fail;

                        MyOrderEvent?.Invoke(order);

                        return;
                    }
                }
                else
                {
                    cmd += "<client>" + order.PortfolioNumber + "</client>";
                }
                if (order.TypeOrder == OrderPriceType.Limit)
                {
                    cmd += "<price>" + order.Price.ToString().Replace(',', '.') + "</price>";
                }
                else if (order.TypeOrder == OrderPriceType.Market)
                {
                    cmd += "<bymarket/>";
                }

                string volume = order.Volume.ToString();

                volume = volume.Replace(",0", "");
                volume = volume.Replace(".0", "");

                cmd += "<quantity>" + volume + "</quantity>";
                cmd += "<buysell>" + side + "</buysell>";
                cmd += "<brokerref>" + order.NumberUser + "</brokerref>";
                cmd += "<unfilled> PutInQueue </unfilled>";

                order.Comment = order.NumberUser.ToString();

                if (_useCredit
                    && needSec.SecurityType != SecurityType.Futures
                    && needSec.SecurityType != SecurityType.Option
                    && IsUseCreditAllowed(needSec))
                {
                    cmd += "<usecredit/>";
                }

                cmd += "</command>";

                lock (_sendOrdersLocker)
                {
                    _sendOrders.Add(order);
                    if (_sendOrders.Count > 500)
                    {
                        _sendOrders.RemoveAt(0);
                    }
                }

                // bug-0058: одна строка на фактическую отправку, после всех гейтов сборки команды
                SendLogMessage("SendOrder. NumberUser " + order.NumberUser + ", Seccode " + needSec.Name
                    + ", " + side + " " + order.TypeOrder + ", Volume " + volume, LogMessageType.System);

                // sending command / отправка команды
                string res = ConnectorSendCommand(cmd);

                if (res == null)
                {
                    order.State = OrderStateType.Fail;
                    SendLogMessage("SendOrderFall. Order num: " + order.NumberUser, LogMessageType.Error);
                }

                Result result = Deserialize<Result>(res);

                if (!result.Success)
                {
                    order.State = OrderStateType.Fail;
                    SendLogMessage("SendOrderFall" + result.Message, LogMessageType.Error);

                    MyOrderEvent?.Invoke(order);
                }
                else
                {
                    // NumberUser вызывающей заявки не мутируем (bug-0058): transactionid живёт только в маппинге
                    RegisterOrderKey(result.TransactionId, order);

                    SendLogMessage("SendOrder accepted. NumberUser " + order.NumberUser
                        + ", Transactionid " + result.TransactionId, LogMessageType.System);
                }

                order.TimeCallBack = ServerTime;
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private bool IsUseCreditAllowed(Security security)
        {
            string key = security.Name + "_" + security.NameClass;

            if (_securityUseCredit.TryGetValue(key, out bool allowed))
            {
                return allowed;
            }

            return false;
        }

        private List<Order> _sendOrders = new List<Order>();

        private readonly object _sendOrdersLocker = new object();

        // bug-0058: сервер назначает transactionid, наружу отдаём локальный NumberUser (контракт Entity/Order.cs).
        // Пары tid<->NumberUser живут здесь; в статусах локальный номер берём из эхо brokerref,
        // команды после реконнекта резолвятся через _activeOrders (перестроится из потока статусов).
        private readonly Dictionary<int, (int NumberUser, OrderPriceType Type)> _tidToKey =
            new Dictionary<int, (int NumberUser, OrderPriceType Type)>();

        private readonly Dictionary<int, int> _keyToTid = new Dictionary<int, int>();

        // FIFO-трекер вставки: Dictionary порядка не хранит, evict по нему. Лимит как у _sendOrders
        private readonly Queue<int> _tidInsertionOrder = new Queue<int>();

        private readonly object _orderKeysLocker = new object();

        private const int OrderKeysCap = 500;

        /// <summary>
        /// Биржевой номер заявки (orderno) -> локальный номер (NumberUser).
        /// Нужен после переподключения: в истории заявок сервер уже не присылает brokerref,
        /// а transactionid выдаёт новый, поэтому пару приходится восстанавливать по orderno.
        /// Живёт в памяти, переживает реконнект внутри процесса (капу сбрасываем целиком).
        /// </summary>
        private readonly Dictionary<string, int> _numberUserByOrderno = new Dictionary<string, int>();

        private readonly object _ordernoKeysLocker = new object();

        private const int OrdernoKeysCap = 1000;

        private void RegisterOrdernoKey(string orderno, int numberUser)
        {
            if (string.IsNullOrEmpty(orderno)
                || orderno == "0"
                || numberUser == 0)
            {
                return;
            }

            lock (_ordernoKeysLocker)
            {
                if (_numberUserByOrderno.Count > OrdernoKeysCap)
                {
                    _numberUserByOrderno.Clear();
                }

                _numberUserByOrderno[orderno] = numberUser;
            }
        }

        private bool TryGetNumberUserByOrderno(string orderno, out int numberUser)
        {
            numberUser = 0;

            if (string.IsNullOrEmpty(orderno))
            {
                return false;
            }

            lock (_ordernoKeysLocker)
            {
                return _numberUserByOrderno.TryGetValue(orderno, out numberUser);
            }
        }

        private void RegisterOrderKey(int transactionId, Order order)
        {
            lock (_orderKeysLocker)
            {
                if (_tidToKey.ContainsKey(transactionId) == false)
                {
                    _tidInsertionOrder.Enqueue(transactionId);
                }

                _tidToKey[transactionId] = (order.NumberUser, order.TypeOrder);
                _keyToTid[order.NumberUser] = transactionId;

                // Relocating appends to the queue; draining evicts old and new tids together.
                while ((_tidToKey.Count > OrderKeysCap || _tidInsertionOrder.Count > OrderKeysCap)
                    && _tidInsertionOrder.Count > 0)
                {
                    int oldTid = _tidInsertionOrder.Dequeue();

                    if (_tidToKey.TryGetValue(oldTid, out var oldKey))
                    {
                        _tidToKey.Remove(oldTid);
                        _keyToTid.Remove(oldKey.NumberUser);
                    }
                }
            }
        }

        private void RemoveOrderKey(int transactionId)
        {
            lock (_orderKeysLocker)
            {
                if (_tidToKey.TryGetValue(transactionId, out var key))
                {
                    _tidToKey.Remove(transactionId);
                    _keyToTid.Remove(key.NumberUser);
                }
            }
        }

        private void RelocateOrderKey(int oldTransactionId, int newTransactionId)
        {
            lock (_orderKeysLocker)
            {
                if (_tidToKey.TryGetValue(oldTransactionId, out var key) == false)
                {
                    return;
                }

                _tidToKey.Remove(oldTransactionId);
                _keyToTid.Remove(key.NumberUser);
                _tidToKey[newTransactionId] = key;
                _keyToTid[key.NumberUser] = newTransactionId;
                _tidInsertionOrder.Enqueue(newTransactionId);
            }
        }

        private bool TryGetTransactionId(Order order, out int transactionId)
        {
            for (int i = _activeOrders.Count - 1; i > -1; i--)
            {
                if (_activeOrders[i].NumberMarket == order.NumberMarket
                    && _activeOrders[i].Transactionid != 0)
                {
                    transactionId = _activeOrders[i].Transactionid;
                    return true;
                }
            }

            lock (_orderKeysLocker)
            {
                if (_keyToTid.TryGetValue(order.NumberUser, out transactionId))
                {
                    return true;
                }
            }

            transactionId = 0;
            return false;
        }

        private int ResolveLocalNumberUser(TransaqEntity.Order order)
        {
            if (string.IsNullOrEmpty(order.Brokerref) == false
                && int.TryParse(order.Brokerref, out int brokerref)
                && brokerref != 0)
            {
                RegisterOrdernoKey(order.Orderno, brokerref);

                return brokerref;
            }

            if (int.TryParse(order.Transactionid, out int msgTid))
            {
                lock (_orderKeysLocker)
                {
                    if (_tidToKey.TryGetValue(msgTid, out var key))
                    {
                        RegisterOrdernoKey(order.Orderno, key.NumberUser);

                        return key.NumberUser;
                    }
                }
            }

            // заявка пришла из истории сервера (после переподключения brokerref не присылается,
            // а transactionid новый) — узнаём свою заявку по биржевому номеру
            if (TryGetNumberUserByOrderno(order.Orderno, out int byOrderno))
            {
                return byOrderno;
            }

            if (int.TryParse(order.Transactionid, out msgTid))
            {
                // сюда попадают только заявки, выставленные до старта этого процесса: их локальный номер
                // действительно неизвестен, это штатная ситуация, а не ошибка коннектора
                LogRestoredOrderWithoutNumber(order, msgTid);

                return msgTid;
            }

            return 0;
        }

        private readonly HashSet<string> _restoredOrderLogged = new HashSet<string>();

        private void LogRestoredOrderWithoutNumber(TransaqEntity.Order order, int transactionId)
        {
            try
            {
                string key = string.IsNullOrEmpty(order.Orderno) ? order.Transactionid : order.Orderno;

                lock (_restoredOrderLogged)
                {
                    if (_restoredOrderLogged.Count > 200
                        || !_restoredOrderLogged.Add(key))
                    {
                        return;
                    }
                }

                SendLogMessage("Заявка из истории сервера без brokerref: локальный номер неизвестен, "
                    + $"используем transactionid. Status {order.Status}, Orderno {order.Orderno}, Transactionid {transactionId}",
                    LogMessageType.Warning);
            }
            catch (Exception error)
            {
                SendLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        public bool CancelOrder(Order order)
        {
            try
            {
                SendLogMessage("CancelOrder. NumberUser " + order.NumberUser + ", NumberMarket " + order.NumberMarket
                    + ", Seccode " + order.SecurityNameCode, LogMessageType.System);

                if (TryGetTransactionId(order, out int transactionId) == false)
                {
                    SendLogMessage("CancelOrder. Transactionid not found. NumberUser: " + order.NumberUser + ", NumberMarket: " + order.NumberMarket, LogMessageType.Error);
                    return false;
                }

                string cmd = "<command id=\"cancelorder\">";
                cmd += "<transactionid>" + transactionId + "</transactionid>";
                cmd += "</command>";

                // отправка команды
                string res = ConnectorSendCommand(cmd);

                if (!res.StartsWith("<result success=\"true\""))
                {
                    SendLogMessage("CancelOrder method error " + res, LogMessageType.Error);
                }
                else
                {
                    SendLogMessage("CancelOrder sent. NumberUser " + order.NumberUser
                        + ", Transactionid " + transactionId, LogMessageType.System);

                    return true;
                }
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);
            }

            return false;
        }

        private RateGate _rateGateChangePriceOrder = new RateGate(1, TimeSpan.FromMilliseconds(200));

        public void ChangeOrderPrice(Order order, decimal newPrice)
        {
            try
            {
                SendLogMessage("ChangeOrderPrice. NumberUser " + order.NumberUser + ", NumberMarket " + order.NumberMarket
                    + ", Seccode " + order.SecurityNameCode + ", new Price " + newPrice, LogMessageType.System);

                _rateGateChangePriceOrder.WaitToProceed();

                if (TryGetTransactionId(order, out int transactionId) == false)
                {
                    // An unresolvable tid fails honestly: the order must not stay active.
                    order.State = OrderStateType.Fail;
                    SendLogMessage("ChangeOrderPrice. Transactionid not found. NumberUser: " + order.NumberUser, LogMessageType.Error);

                    MyOrderEvent?.Invoke(order);

                    order.TimeCallBack = ServerTime;

                    return;
                }

                Security needSec = _securities.Find(
                    s => s.Name == order.SecurityNameCode &&
                    s.NameClass == order.SecurityClassCode);

                if (needSec == null)
                {
                    needSec = _securities.Find(
                    s => s.Name == order.SecurityNameCode);
                }

                string board;
                string seccode;

                if (needSec != null)
                {
                    board = needSec.NameClass;
                    seccode = needSec.Name;
                }
                else
                {
                    board = order.SecurityClassCode;
                    seccode = order.SecurityNameCode;
                }

                if (board == "FUTSPREAD")
                {
                    board = "FUT";
                }

                // Server move lookup is board-scoped: the security block is mandatory.
                string cmd = "<command id=\"moveorder\">";
                cmd += "<transactionid>" + transactionId + "</transactionid>";
                cmd += "<price>" + newPrice.ToString().Replace(',', '.') + "</price>";
                cmd += "<moveflag>0</moveflag>";
                cmd += "<security>";
                cmd += "<board>" + board + "</board>";
                cmd += "<seccode>" + seccode + "</seccode>";
                cmd += "</security>";
                cmd += "</command>";

                // sending command / отправка команды
                string res = ConnectorSendCommand(cmd);

                if (res == null)
                {
                    order.State = OrderStateType.Fail;
                    SendLogMessage("SendOrderFall. Order num: " + order.NumberUser, LogMessageType.Error);
                }

                Result result = Deserialize<Result>(res);

                if (!result.Success)
                {
                    order.State = OrderStateType.Fail;
                    SendLogMessage("ChangeOrderFall" + result.Message, LogMessageType.Error);

                    MyOrderEvent?.Invoke(order);
                }
                else
                {
                    SendLogMessage("ChangeOrderPrice accepted. NumberUser " + order.NumberUser
                        + ", new Transactionid " + result.TransactionId
                        + ", OrderKey relocated " + (result.TransactionId != 0 && result.TransactionId != transactionId),
                        LogMessageType.System);

                    // A move issues a new transactionid: the key pair and active entries follow it.
                    if (result.TransactionId != 0)
                    {
                        if (result.TransactionId != transactionId)
                        {
                            RelocateOrderKey(transactionId, result.TransactionId);
                        }

                        for (int i = 0; i < _activeOrders.Count; i++)
                        {
                            if (_activeOrders[i].Transactionid == transactionId)
                            {
                                _activeOrders[i].Transactionid = result.TransactionId;
                            }
                        }
                    }

                    order.Price = newPrice;
                }

                order.TimeCallBack = ServerTime;
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        // bug-0058: заглушки Transaq молчали — вызов виден РОВНО ОДИН раз за процесс на метод (флаг-гейт)
        private readonly HashSet<string> _unsupportedWarned = new HashSet<string>();

        private readonly object _unsupportedWarnedLocker = new object();

        private void LogUnsupportedOnce(string methodName)
        {
            lock (_unsupportedWarnedLocker)
            {
                if (_unsupportedWarned.Contains(methodName))
                {
                    return;
                }

                _unsupportedWarned.Add(methodName);
            }

            SendLogMessage(methodName + ". Метод не поддерживается коннектором Transaq", LogMessageType.Warning);
        }

        public void CancelAllOrders()
        {
            LogUnsupportedOnce("CancelAllOrders");
        }

        public void GetOrdersState(List<Order> orders)
        {
            LogUnsupportedOnce("GetOrdersState");
        }

        public void ResearchTradesToOrders(List<Order> orders)
        {
            LogUnsupportedOnce("ResearchTradesToOrders");
        }

        public void CancelAllOrdersToSecurity(Security security)
        {
            LogUnsupportedOnce("CancelAllOrdersToSecurity");
        }

        public void GetAllActivOrders()
        {
            LogUnsupportedOnce("GetAllActivOrders");
        }

        public OrderStateType GetOrderStatus(Order order)
        {
            LogUnsupportedOnce("GetOrderStatus");

            return OrderStateType.None;
        }

        public List<Order> GetActiveOrders(int startIndex, int count)
        {
            LogUnsupportedOnce("GetActiveOrders");

            return null;
        }

        public List<Order> GetHistoricalOrders(int startIndex, int count)
        {
            LogUnsupportedOnce("GetHistoricalOrders");

            return null;
        }

        #endregion

        #region 9 Parsing incomig data

        private ConcurrentQueue<string> _newMessage = new ConcurrentQueue<string>();

        /// <summary>
        /// processor of data from callbacks 
        /// обработчик данных пришедших через каллбек
        /// </summary>
        /// <param name="pData">data from Transaq / данные, поступившие от транзака</param>
        private bool CallBackDataHandler(IntPtr pData)
        {
            try
            {

                string data = MarshalUtf8.PtrToStringUtf8(pData);
                _newMessage.Enqueue(data);
                FreeMemory(pData);

                return true;
            }
            catch (Exception e)
            {
                SendLogMessage(e.ToString(), LogMessageType.Error);
                return false;
            }
        }

        /// <summary>
        /// takes messages from the shared queue, converts them to C# classes, and sends them to up
        /// берет сообщения из общей очереди, конвертирует их в классы C# и отправляет на верх
        /// </summary>
        private void Converter()
        {
            while (true)
            {
                try
                {
                    if (!_newMessage.IsEmpty)
                    {
                        string data;

                        if (_newMessage.TryDequeue(out data))
                        {
                            // тяжёлые данные переносим в другую очередь разбирающуюся другим потоком
                            if (data.StartsWith("<quotes>"))
                            {
                                _mdQueue.Enqueue(data);
                            }
                            else if (data.StartsWith("<quotations>"))
                            {
                                _bestBidAsk.Enqueue(data);
                            }
                            else if (data.StartsWith("<alltrades>"))
                            {
                                _tradesQueue.Enqueue(data);
                            }
                            else if (data.StartsWith("<pits>"))
                            {
                                continue;
                            }
                            else if (data.StartsWith("<orders>"))
                            {
                                _ordersQueue.Enqueue(data);
                            }
                            else if (data.StartsWith("<mc_portfolio"))
                            {
                                _portfoliosQueue.Enqueue(data);
                            }
                            else if (data.StartsWith("<positions"))
                            {
                                _positionsQueue.Enqueue(data);
                            }
                            else if (data.StartsWith("<trades>"))
                            {
                                _myTradesQueue.Enqueue(data);
                            }
                            else if (data.StartsWith("<sec_info_upd>"))
                            {
                                _securityInfoUpdQueue.Enqueue(data);
                            }
                            else if (data.StartsWith("<sec_info secid="))
                            {
                                _securityInfoQueue.Enqueue(data);
                            }
                            else if (data.StartsWith("<securities>"))
                            {
                                _transaqSecuritiesInString.Enqueue(data);
                                _lastUpdateSecurityArrayTime = DateTime.Now;
                            }
                            else if (data.StartsWith("<clientlimits"))
                            {
                                _clientLimitsQueue.Enqueue(data);
                            }
                            else if (data.StartsWith("<client"))
                            {
                                _clientInfoQueue.Enqueue(data);
                            }
                            else if (data.StartsWith("<candles"))
                            {
                                _candlesQueue.Enqueue(data);
                            }
                            else if (data.StartsWith("<candlekinds>"))
                            {

                            }
                            else if (data.StartsWith("<messages>"))
                            {
                                if (data.Contains("Время действия Вашего пароля истекло"))
                                {
                                    NeedChangePassword();

                                    Disconnected();
                                }
                            }
                            else if (data.StartsWith("<server_status"))
                            {
                                ServerStatus status = Deserialize<ServerStatus>(data);

                                if (status.Connected == "true")
                                {
                                    if (ServerStatus == ServerConnectStatus.Disconnect
                                        && data.Contains("recover=\"true\"") == false)
                                    {
                                        Connected();
                                    }
                                    else
                                    {
                                        if (data.Contains("recover=\"true\""))
                                        {
                                            SendLogMessage("Transaq client status error: <Reconnect>", LogMessageType.Error);

                                            Disconnected();
                                        }
                                    }
                                }
                                else if (status.Connected == "false")
                                {
                                    Disconnected();
                                }
                                else if (status.Connected == "error")
                                {
                                    SendLogMessage("Transaq client status error: " + status.Text, LogMessageType.Error);
                                    Disconnected();
                                }
                            }
                            else if (data.StartsWith("<error>"))
                            {
                                SendLogMessage($"Transaq. Пришла ошибка с сервера: {data}", LogMessageType.Error);
                            }
                            else if (data.StartsWith("<news_header>"))
                            {
                                if (_newsIsSubscribed)
                                {
                                    _newsIdQueue.Enqueue(data);
                                }
                            }
                            else if (data.StartsWith("<news_body>"))
                            {
                                if (_newsIsSubscribed)
                                {
                                    _newsBodyQueue.Enqueue(data);
                                }
                            }
                            else if (data.StartsWith("<boards>"))
                            {
                                ParseBoards(data);
                            }
                            else if (data.StartsWith("<markets>")
                                || data.StartsWith("<portfolio_mct client")
                                || data.StartsWith("<overnight status=")
                                 || data.StartsWith("<union id=")
                                || data.StartsWith("<candlekinds>"))
                            {
                                // do nothin
                            }
                            else if (data.Contains("OsEngineTransaqReconnect"))
                            {
                                if (ServerStatus == ServerConnectStatus.Connect)
                                {
                                    // Order-hub query flags are false for Transaq, so the hub thread cannot
                                    // re-check orders here. The signal reaches AServer and clears cancel
                                    // suppression: cancels for orders still Active are re-sent after reconnect.
                                    ForceCheckOrdersAfterReconnectEvent?.Invoke();

                                    Dispose();
                                }
                            }
                            else
                            {
                                SendLogMessage($"Пришло необработанное сообщение с сервера. Зачастую это просто информационное сообщение и его можно игнорировать: {data}", LogMessageType.System);
                            }
                        }
                    }
                    else
                    {
                        Thread.Sleep(1);
                    }
                }
                catch (Exception exception)
                {
                    SendLogMessage(exception.ToString(), LogMessageType.Error);
                    Thread.Sleep(5000);
                }
            }
        }

        private ConcurrentQueue<string> _ordersQueue = new ConcurrentQueue<string>();

        private ConcurrentQueue<string> _myTradesQueue = new ConcurrentQueue<string>();

        private ConcurrentQueue<string> _tradesQueue = new ConcurrentQueue<string>();

        private ConcurrentQueue<string> _mdQueue = new ConcurrentQueue<string>();

        private ConcurrentQueue<string> _bestBidAsk = new ConcurrentQueue<string>();

        private ConcurrentQueue<string> _portfoliosQueue = new ConcurrentQueue<string>();

        private ConcurrentQueue<string> _positionsQueue = new ConcurrentQueue<string>();

        private ConcurrentQueue<string> _clientLimitsQueue = new ConcurrentQueue<string>();

        private ConcurrentQueue<string> _clientInfoQueue = new ConcurrentQueue<string>();

        private ConcurrentQueue<string> _candlesQueue = new ConcurrentQueue<string>();

        private ConcurrentQueue<string> _securityInfoUpdQueue = new ConcurrentQueue<string>();

        private ConcurrentQueue<string> _securityInfoQueue = new ConcurrentQueue<string>();

        private ConcurrentQueue<string> _newsIdQueue = new ConcurrentQueue<string>();

        private ConcurrentQueue<string> _newsBodyQueue = new ConcurrentQueue<string>();

        private List<TransaqNews> _news = new List<TransaqNews>();

        private void ThreadHistoricalDataParsingWorkPlace()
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

                    if (_candlesQueue.IsEmpty == false)
                    {
                        string data = null;

                        if (_candlesQueue.TryDequeue(out data))
                        {
                            TransaqEntity.Candles newCandles = Deserialize<TransaqEntity.Candles>(data);

                            if (newCandles != null)
                            {
                                MergeCandleSeries(newCandles);
                            }
                        }
                    }
                    else if (_newsIdQueue.IsEmpty == false)
                    {
                        string data = null;

                        if (_newsIdQueue.TryDequeue(out data))
                        {
                            TransaqNews newsTransaq = _deserializer.Deserialize<TransaqNews>(new RestResponse() { Content = data });

                            _news.Add(newsTransaq);

                            if (_news.Count > 100)
                            {
                                _news.RemoveAt(0);
                            }

                            string cmd =
                                $"<command id=\"get_news_body\" news_id=\"{newsTransaq.Id}\"/>";

                            // sending command / отправка команды
                            string res = ConnectorSendCommand(cmd);

                        }
                    }
                    else if (_newsBodyQueue.IsEmpty == false)
                    {
                        string data = null;

                        if (_newsBodyQueue.TryDequeue(out data))
                        {
                            TransaqNewsBody newsTransaq = _deserializer.Deserialize<TransaqNewsBody>(new RestResponse() { Content = data });

                            TransaqNews myNews = null;

                            for (int i = 0; i < _news.Count; i++)
                            {
                                if (_news[i].Id == newsTransaq.Id)
                                {
                                    myNews = _news[i];
                                    myNews.NewsBody = newsTransaq.Text;
                                    break;
                                }
                            }

                            if (myNews == null)
                            {
                                continue;
                            }

                            News news = new News();

                            news.TimeMessage = DateTime.Parse(myNews.Timestamp);
                            news.Source = this.ServerType + " " + myNews.Source;
                            news.Value = myNews.NewsBody;

                            if (news != null)
                            {
                                NewsEvent?.Invoke(news);
                            }
                        }
                    }
                    else
                    {
                        Thread.Sleep(1);
                    }
                }
                catch (Exception e)
                {
                    SendLogMessage(e.ToString(), LogMessageType.Error);
                    Thread.Sleep(5000);
                }
            }
        }

        private void ThreadSecurityInfoParsingWorkPlace()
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

                    if (_securityInfoUpdQueue.IsEmpty == false)
                    {
                        string data = null;

                        if (_securityInfoUpdQueue.TryDequeue(out data))
                        {
                            SecurityInfoUpd newInfo =
                                _deserializer.Deserialize<SecurityInfoUpd>(new RestResponse() { Content = data });

                            UpdateSecurity(newInfo);
                        }
                    }
                    else if (_needToUpdateSpecifications == true)
                    {
                        UpDateAllSpecifications();
                    }
                    else
                    {
                        Thread.Sleep(1);
                    }
                }
                catch (Exception e)
                {
                    SendLogMessage(e.ToString(), LogMessageType.Error);
                    Thread.Sleep(5000);
                }
            }
        }

        private void ThreadPrivateDataParsingWorkPlace()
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

                    if (_ordersQueue.IsEmpty == false)
                    {
                        string data = null;

                        if (_ordersQueue.TryDequeue(out data))
                        {
                            List<TransaqEntity.Order> orders =
                                _deserializer.Deserialize<List<TransaqEntity.Order>>(new RestResponse() { Content = data });

                            UpdateMyOrders(orders);
                        }
                    }
                    else if (_myTradesQueue.IsEmpty == false)
                    {
                        string data = null;

                        if (_myTradesQueue.TryDequeue(out data))
                        {
                            List<TransaqEntity.Trade> trades =
                                _deserializer.Deserialize<List<TransaqEntity.Trade>>(new RestResponse() { Content = data });

                            UpdateMyTrades(trades);
                        }
                    }
                    else if (_portfoliosQueue.IsEmpty == false)
                    {
                        string data = null;

                        if (_portfoliosQueue.TryDequeue(out data))
                        {
                            UpdateClientPortfolio(data);
                        }
                    }
                    else if (_positionsQueue.IsEmpty == false)
                    {
                        string data = null;

                        if (_positionsQueue.TryDequeue(out data))
                        {
                            TransaqPositions positions = Deserialize<TransaqPositions>(data);

                            UpdateClientPositions(positions);
                        }
                    }
                    else if (_clientLimitsQueue.IsEmpty == false)
                    {
                        string data = null;

                        if (_clientLimitsQueue.TryDequeue(out data))
                        {
                            ClientLimits limits = Deserialize<ClientLimits>(data);

                            UpdateClientLimits(limits);
                        }
                    }
                    else if (_clientInfoQueue.IsEmpty == false)
                    {
                        string data = null;

                        if (_clientInfoQueue.TryDequeue(out data))
                        {
                            Client clientInfo = _deserializer.Deserialize<Client>(new RestResponse() { Content = data });

                            ClientsInfoUpdate(clientInfo);
                        }
                    }
                    else
                    {
                        Thread.Sleep(1);
                    }
                }
                catch (Exception e)
                {
                    SendLogMessage(e.ToString(), LogMessageType.Error);
                    Thread.Sleep(5000);
                }
            }
        }

        private void ThreadTradesParsingWorkPlace()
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

                    if (_tradesQueue.IsEmpty == false)
                    {
                        string data = null;

                        if (_tradesQueue.TryDequeue(out data))
                        {
                            List<TransaqEntity.Trade> trades =
                                _deserializer.Deserialize<List<TransaqEntity.Trade>>(new RestResponse() { Content = data });

                            UpdateTrades(trades);
                        }
                    }
                    else
                    {
                        Thread.Sleep(1);
                    }
                }
                catch (Exception e)
                {
                    SendLogMessage(e.ToString(), LogMessageType.Error);
                    Thread.Sleep(5000);
                }
            }
        }

        private void ThreadMarketDepthsParsingWorkPlace()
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

                    if (_mdQueue.IsEmpty == false)
                    {
                        string data = null;

                        if (_mdQueue.TryDequeue(out data))
                        {
                            List<Quote> quotes = _deserializer.Deserialize<List<Quote>>(new RestResponse() { Content = data });

                            UpdateMarketDepths(quotes);
                        }
                    }
                    if (_bestBidAsk.IsEmpty == false)
                    {
                        string data = null;

                        if (_bestBidAsk.TryDequeue(out data))
                        {
                            QuotationsList quotes = Deserialize<QuotationsList>(data);

                            for (int i = 0; i < quotes.Quotations.Count; i++)
                            {
                                UpdateBidAsk(quotes.Quotations[i]);
                            }
                        }
                    }
                    else
                    {
                        Thread.Sleep(1);
                    }
                }
                catch (Exception e)
                {
                    SendLogMessage(e.ToString(), LogMessageType.Error);
                    Thread.Sleep(5000);
                }
            }
        }

        private void UpdateMyTrades(List<TransaqEntity.Trade> trades)
        {
            for (int i = 0; i < trades.Count; i++)
            {
                TransaqEntity.Trade trade = trades[i];

                MyTrade myTrade = new MyTrade();
                myTrade.Time = DateTime.Parse(trade.Time);
                myTrade.NumberOrderParent = trade.Orderno;
                myTrade.NumberTrade = trade.Tradeno;
                myTrade.Volume = trade.Quantity.ToDecimal();
                myTrade.Price = trade.Price.ToDecimal();
                myTrade.SecurityNameCode = trade.Seccode;
                myTrade.Side = trade.Buysell == "B" ? Side.Buy : Side.Sell;

                if (_fullLog)
                {
                    SendLogMessage($"Пришел трейд: Security {myTrade.SecurityNameCode}, NumberOrder {myTrade.NumberOrderParent}, Side {myTrade.Side}, Price {myTrade.Price} " +
                        $"Volume {myTrade.Volume}, Time {myTrade.Time}", LogMessageType.System);
                }

                MyTradeEvent?.Invoke(myTrade);
            }
        }

        private List<InfoActiveOrder> _activeOrders = new List<InfoActiveOrder>();

        private void UpdateMyOrders(List<TransaqEntity.Order> orders)
        {
            for (int i = 0; i < orders.Count; i++)
            {
                TransaqEntity.Order order = orders[i];

                if (order.Orderno == "0")
                {
                    if (order.Status == "cancelled" ||
                         order.Status == "expired" ||
                         order.Status == "disabled" ||
                         order.Status == "removed")
                    {
                        Order failOrder = new Order();

                        if (order.Status == "removed"
                        && string.IsNullOrEmpty(order.Result) == false)
                        {
                            SendLogMessage(order.Result, LogMessageType.Error);
                        }

                        int goneTid = Convert.ToInt32(order.Transactionid);

                        for (int j = _activeOrders.Count - 1; j > -1; j--)
                        {
                            if (_activeOrders[j].Transactionid == goneTid)
                            {
                                _activeOrders.Remove(_activeOrders[j]);
                            }
                        }

                        RemoveOrderKey(goneTid);

                        failOrder.NumberUser = ResolveLocalNumberUser(order);
                        failOrder.NumberMarket = order.Orderno;
                        failOrder.TimeCallBack = order.Time != null ? DateTime.Parse(order.Time) : ServerTime;
                        failOrder.State = OrderStateType.Cancel;

                        MyOrderEvent?.Invoke(failOrder);
                    }
                    else
                    {
                        // bug-0058: раньше этот статус глотался молча
                        SendLogMessage($"Ордер отброшен без биржевого номера. Status {order.Status}, Transactionid {order.Transactionid}, Brokerref {order.Brokerref}, Sec {order.Seccode}", LogMessageType.System);
                    }

                    continue;
                }

                Order newOrder = new Order();
                newOrder.SecurityNameCode = order.Seccode;
                newOrder.NumberUser = ResolveLocalNumberUser(order);
                newOrder.SecurityClassCode = order.Board;
                newOrder.NumberMarket = order.Orderno;

                newOrder.TimeCallBack = order.Time != null ? DateTime.Parse(order.Time) : ServerTime;
                newOrder.Side = order.Buysell == "B" ? Side.Buy : Side.Sell;
                newOrder.Volume = order.Quantity.ToDecimal();
                newOrder.Price = order.Price.ToDecimal();
                newOrder.ServerType = ServerType.Transaq;

                if (string.IsNullOrEmpty(order.Union) == false)
                {
                    newOrder.PortfolioNumber = "United_" + order.Union;
                }
                else
                {
                    newOrder.PortfolioNumber = order.Client;
                }

                lock (_sendOrdersLocker)
                {
                    if (string.IsNullOrEmpty(newOrder.NumberMarket) == false
                        && newOrder.NumberUser != 0
                        && newOrder.NumberMarket != "0")
                    {
                        bool typeFound = false;

                        for (int i2 = _sendOrders.Count - 1; i2 > -1; i2--)
                        {
                            if (_sendOrders[i2].NumberUser == newOrder.NumberUser)
                            {
                                newOrder.TypeOrder = _sendOrders[i2].TypeOrder;
                                typeFound = true;
                                break;
                            }
                        }

                        // запись _sendOrders могла быть вытеснена капой — тип берём из маппинга
                        if (typeFound == false
                            && int.TryParse(order.Transactionid, out int mapTid))
                        {
                            lock (_orderKeysLocker)
                            {
                                if (_tidToKey.TryGetValue(mapTid, out var mapKey))
                                {
                                    newOrder.TypeOrder = mapKey.Type;
                                }
                            }
                        }
                    }
                }

                if (order.Status == "active")
                {
                    if (order.Result.Contains("Цена сделки вне лимита"))
                    {
                        SendLogMessage(order.Result, LogMessageType.Error);
                    }

                    InfoActiveOrder lostActiveOrder = new InfoActiveOrder();
                    // H1 bug-0058: tid берём из сообщения сервера, не из newOrder.NumberUser (там локальный номер)
                    lostActiveOrder.Transactionid = Convert.ToInt32(order.Transactionid);
                    lostActiveOrder.NumberMarket = newOrder.NumberMarket;

                    if (order.Balance.ToDecimal() > 0 && newOrder.Volume != order.Balance.ToDecimal())
                    {
                        newOrder.State = OrderStateType.Partial;
                        newOrder.VolumeExecute = newOrder.Volume - order.Balance.ToDecimal();
                    }

                    else
                    {
                        newOrder.State = OrderStateType.Active;
                    }

                    // A status may arrive with the new tid while the old entry lives; refresh instead of adding.
                    bool activeUpdated = false;

                    for (int j = 0; j < _activeOrders.Count; j++)
                    {
                        if (_activeOrders[j].Transactionid == lostActiveOrder.Transactionid)
                        {
                            _activeOrders[j].NumberMarket = lostActiveOrder.NumberMarket;
                            activeUpdated = true;
                            break;
                        }
                    }

                    if (activeUpdated == false)
                    {
                        _activeOrders.Add(lostActiveOrder);
                    }
                }
                else if (order.Status == "cancelled" ||
                         order.Status == "expired" ||
                         order.Status == "disabled" ||
                         order.Status == "removed")
                {
                    if (order.Status == "removed"
                        && string.IsNullOrEmpty(order.Result) == false)
                    {
                        SendLogMessage(order.Result, LogMessageType.Error);
                    }

                    newOrder.State = OrderStateType.Cancel;

                    RemoveOrderKey(Convert.ToInt32(order.Transactionid));

                    // Remove-all is keyed by orderno: an empty echo must not drop entries that have no orderno yet.
                    if (long.TryParse(order.Orderno, out long terminalOrderno) && terminalOrderno > 0)
                    {
                        for (int j = _activeOrders.Count - 1; j > -1; j--)
                        {
                            if (_activeOrders[j].NumberMarket == newOrder.NumberMarket)
                            {
                                _activeOrders.RemoveAt(j);
                            }
                        }
                    }
                }
                else if (order.Status == "matched")
                {
                    newOrder.State = OrderStateType.Done;

                    RemoveOrderKey(Convert.ToInt32(order.Transactionid));

                    if (long.TryParse(order.Orderno, out long terminalOrderno) && terminalOrderno > 0)
                    {
                        for (int j = _activeOrders.Count - 1; j > -1; j--)
                        {
                            if (_activeOrders[j].NumberMarket == newOrder.NumberMarket)
                            {
                                _activeOrders.RemoveAt(j);
                            }
                        }
                    }
                }
                else if (order.Status == "denied" ||
                         order.Status == "rejected" ||
                         order.Status == "failed" ||
                         order.Status == "refused")
                {
                    if (string.IsNullOrEmpty(order.Result) == false)
                    {
                        SendLogMessage(order.Result, LogMessageType.Error);
                    }
                    newOrder.State = OrderStateType.Fail;

                    RemoveOrderKey(Convert.ToInt32(order.Transactionid));
                }
                else if (order.Status == "forwarding" ||
                         order.Status == "wait" ||
                         order.Status == "watching")
                {
                    newOrder.State = OrderStateType.Pending;
                }
                else if (order.Status == "inactive")
                {
                    SendLogMessage($"Пришел ответ от сервера: статус ордера не известен из-за проблем со связью с биржей", LogMessageType.System);
                    newOrder.State = OrderStateType.None;

                    if (_reconectingAfterNone)
                    {
                        _newMessage.Enqueue("OsEngineTransaqReconnect");
                    }
                }
                else
                {
                    SendLogMessage($"Пришел необработанный статус ордера: Security {newOrder.SecurityNameCode}, NumberMarket {newOrder.NumberMarket}, NumberUser {newOrder.NumberUser}, Transactionid {order.Transactionid}, Side {newOrder.Side}, Price {newOrder.Price} " +
                        $"Volume {newOrder.Volume}, VolumeExecute {newOrder.VolumeExecute}, Time {newOrder.TimeCallBack}, Status {newOrder.State}", LogMessageType.System);
                    newOrder.State = OrderStateType.None;

                    if (_reconectingAfterNone)
                    {
                        _newMessage.Enqueue("OsEngineTransaqReconnect");
                    }
                }

                if (_fullLog)
                {
                    SendLogMessage($"Пришел ордер: Security {newOrder.SecurityNameCode}, NumberMarket {newOrder.NumberMarket}, NumberUser {newOrder.NumberUser}, Transactionid {order.Transactionid}, Side {newOrder.Side}, Price {newOrder.Price} " +
                        $"Volume {newOrder.Volume}, VolumeExecute {newOrder.VolumeExecute}, Time {newOrder.TimeCallBack}, Status {newOrder.State}", LogMessageType.System);
                }

                MyOrderEvent?.Invoke(newOrder);
            }
        }

        private List<MarketDepth> _depths;

        DateTime _lastMdTime;

        private void UpdateMarketDepths(List<Quote> quotes)
        {
            if (quotes == null || quotes.Count == 0)
            {
                return;
            }

            if (_depths == null)
            {
                _depths = new List<MarketDepth>();
            }

            Dictionary<string, List<Quote>> sortedQuotes = new Dictionary<string, List<Quote>>();


            for (int i = 0; i < quotes.Count; i++)
            {
                Quote quote = quotes[i];
                if (!sortedQuotes.ContainsKey(quote.Seccode))
                {
                    sortedQuotes.Add(quote.Seccode, new List<Quote>());
                }

                sortedQuotes[quote.Seccode].Add(quote);
            }

            List<string> keys = new List<string>(sortedQuotes.Keys);
            for (int index = 0; index < keys.Count; index++)
            {
                string key = keys[index];
                List<Quote> sortedQuote = sortedQuotes[key];

                MarketDepth needDepth = _depths.Find(depth => depth.SecurityNameCode == sortedQuote[0].Seccode);

                if (needDepth == null)
                {
                    needDepth = new MarketDepth();
                    needDepth.SecurityNameCode = sortedQuote[0].Seccode;
                    _depths.Add(needDepth);
                }

                for (int i = 0; i < sortedQuote.Count; i++)
                {
                    if (sortedQuote[i].Buy > 0)
                    {
                        MarketDepthLevel needLevel = needDepth.Bids.Find(level => level.Price == Convert.ToDouble(sortedQuote[i].Price));
                        if (needLevel != null)
                        {
                            needLevel.Bid = Convert.ToDouble(sortedQuote[i].Buy);
                        }
                        else
                        {
                            if (sortedQuote[i].Price == 0)
                            {
                                continue;
                            }

                            needDepth.Bids.Add(new MarketDepthLevel()
                            {
                                Price = Convert.ToDouble(sortedQuote[i].Price),
                                Bid = Convert.ToDouble(sortedQuote[i].Buy),
                            });
                            needDepth.Bids.Sort((a, b) =>
                            {
                                if (a.Price > b.Price)
                                {
                                    return -1;
                                }
                                else if (a.Price < b.Price)
                                {
                                    return 1;
                                }
                                else
                                {
                                    return 0;
                                }
                            });

                            while (needDepth.Asks.Count > 0 &&
                             needDepth.Bids[0].Price >= needDepth.Asks[0].Price)
                            {
                                needDepth.Asks.RemoveAt(0);
                            }
                        }
                    }

                    if (sortedQuote[i].Sell > 0)
                    {
                        MarketDepthLevel needLevel = needDepth.Asks.Find(level => level.Price == Convert.ToDouble(sortedQuote[i].Price));
                        if (needLevel != null)
                        {
                            needLevel.Ask = Convert.ToDouble(sortedQuote[i].Sell);
                        }
                        else
                        {
                            if (sortedQuote[i].Price == 0)
                            {
                                continue;
                            }

                            needDepth.Asks.Add(new MarketDepthLevel()
                            {
                                Price = Convert.ToDouble(sortedQuote[i].Price),
                                Ask = Convert.ToDouble(sortedQuote[i].Sell),
                            });
                            needDepth.Asks.Sort((a, b) =>
                            {
                                if (a.Price > b.Price)
                                {
                                    return 1;
                                }
                                else if (a.Price < b.Price)
                                {
                                    return -1;
                                }
                                else
                                {
                                    return 0;
                                }
                            });

                            while (needDepth.Bids.Count > 0 &&
                             needDepth.Bids[0].Price >= needDepth.Asks[0].Price)
                            {
                                needDepth.Bids.RemoveAt(0);
                            }
                        }
                    }

                    if (sortedQuote[i].Buy == -1)
                    {
                        int deleteLevelIndex = needDepth.Bids.FindIndex(level => level.Price == Convert.ToDouble(sortedQuote[i].Price));
                        if (deleteLevelIndex != -1)
                        {
                            needDepth.Bids.RemoveAt(deleteLevelIndex);
                        }
                    }

                    if (sortedQuote[i].Sell == -1)
                    {
                        int deleteLevelIndex = needDepth.Asks.FindIndex(level => level.Price == Convert.ToDouble(sortedQuote[i].Price));
                        if (deleteLevelIndex != -1)
                        {
                            needDepth.Asks.RemoveAt(deleteLevelIndex);
                        }
                    }
                }

                needDepth.Time = ServerTime == DateTime.MinValue ? TimeManager.GetExchangeTime("Russian Standard Time") : ServerTime;

                if (needDepth.Time <= _lastMdTime)
                {
                    needDepth.Time = _lastMdTime.AddTicks(1);
                }

                _lastMdTime = needDepth.Time;

                if ((needDepth.Asks == null ||
                    needDepth.Asks.Count == 0)
                    &&
                    (needDepth.Bids == null ||
                    needDepth.Bids.Count == 0))
                {
                    continue;
                }

                while (needDepth.Bids.Count > 0 &&
                    needDepth.Asks.Count > 0 &&
                    needDepth.Bids[0].Price >= needDepth.Asks[0].Price)
                {
                    needDepth.Bids.RemoveAt(0);
                }

                while (needDepth.Bids.Count > 25)
                {
                    needDepth.Bids.RemoveAt(needDepth.Bids.Count - 1);
                }

                while (needDepth.Asks.Count > 25)
                {
                    needDepth.Asks.RemoveAt(needDepth.Asks.Count - 1);
                }

                if (MarketDepthEvent != null)
                {
                    MarketDepthEvent(needDepth.GetCopy());
                }
            }
        }

        private List<MdSaveObj> _depthsByBidAsk = new List<MdSaveObj>();

        private Dictionary<string, OpenInterestValue> _openInterestData = new Dictionary<string, OpenInterestValue>(); // save open interest data to use later in trade updates

        private void UpdateBidAsk(BidAsk quotes)
        {
            if (quotes.Offer == null
               && quotes.Offerdepth == null
               && quotes.Bid == null
               && quotes.Biddepth == null)
            {
                return;
            }

            if (quotes.Seccode == null
                || quotes.SecId == null)
            {
                return;
            }

            MarketDepth needDepth = null;

            if (quotes.Bid != null ||
                quotes.Biddepth != null)
            {
                needDepth = null;

                for (int i = 0; i < _depthsByBidAsk.Count; i++)
                {
                    if (_depthsByBidAsk[i].SecurityNameCode == quotes.Seccode
                        && _depthsByBidAsk[i].SecurityId == quotes.SecId)
                    {
                        needDepth = _depthsByBidAsk[i].MarketDepth;
                    }
                }

                if (needDepth == null)
                {
                    needDepth = new MarketDepth();
                    needDepth.SecurityNameCode = quotes.Seccode;

                    MdSaveObj saveObj = new MdSaveObj();
                    saveObj.MarketDepth = needDepth;
                    saveObj.SecurityNameCode = quotes.Seccode;
                    saveObj.SecurityId = quotes.SecId;

                    _depthsByBidAsk.Add(saveObj);
                }

                if (needDepth.Bids == null
                    || needDepth.Bids.Count == 0)
                {
                    needDepth.Bids.Add(new MarketDepthLevel());
                }

                MarketDepthLevel bid = needDepth.Bids[0];

                if (quotes.Biddepth != null)
                {
                    bid.Bid = quotes.Biddepth.ToDouble();
                }

                if (quotes.Bid != null)
                {
                    bid.Price = quotes.Bid.ToDouble();
                }

                if (bid.Price == 0)
                {
                    return;
                }
                if (bid.Bid == 0)
                {
                    bid.Bid = 1;
                }
            }

            if (quotes.Offer != null
               || quotes.Offerdepth != null)
            {
                needDepth = null;

                for (int i = 0; i < _depthsByBidAsk.Count; i++)
                {
                    if (_depthsByBidAsk[i].SecurityNameCode == quotes.Seccode
                        && _depthsByBidAsk[i].SecurityId == quotes.SecId)
                    {
                        needDepth = _depthsByBidAsk[i].MarketDepth;
                        break;
                    }
                }

                if (needDepth == null)
                {
                    needDepth = new MarketDepth();
                    needDepth.SecurityNameCode = quotes.Seccode;

                    MdSaveObj saveObj = new MdSaveObj();
                    saveObj.MarketDepth = needDepth;
                    saveObj.SecurityNameCode = quotes.Seccode;
                    saveObj.SecurityId = quotes.SecId;

                    _depthsByBidAsk.Add(saveObj);
                }

                if (needDepth.Asks == null
                   || needDepth.Asks.Count == 0)
                {
                    needDepth.Asks.Add(new MarketDepthLevel());
                }

                MarketDepthLevel ask = needDepth.Asks[0];

                if (quotes.Offerdepth != null)
                {
                    ask.Ask = quotes.Offerdepth.ToDouble();
                }
                if (quotes.Offer != null)
                {
                    ask.Price = quotes.Offer.ToDouble();
                }

                if (ask.Price == 0)
                {
                    return;
                }
                if (ask.Ask == 0)
                {
                    ask.Ask = 1;
                }
            }

            needDepth.Time = ServerTime == DateTime.MinValue ? TimeManager.GetExchangeTime("Russian Standard Time") : ServerTime;

            if (needDepth.Time <= _lastMdTime)
            {
                needDepth.Time = _lastMdTime.AddTicks(1);
            }

            _lastMdTime = needDepth.Time;

            if (_openInterestData.TryGetValue(needDepth.SecurityNameCode, out OpenInterestValue saveOiValue) == true)
            {
                needDepth.OpenInterest = saveOiValue.ValueOi;
            }

            if (MarketDepthEvent != null)
            {
                MarketDepthEvent(needDepth.GetCopy());
            }
        }

        private void UpdateTrades(List<TransaqEntity.Trade> trades)
        {
            for (int i = 0; i < trades.Count; i++)
            {
                TransaqEntity.Trade t = trades[i];

                if (string.IsNullOrEmpty(t.Price)
                    || string.IsNullOrEmpty(t.Quantity))
                {
                    continue;
                }

                Trade trade = new Trade();
                trade.SecurityNameCode = t.Seccode;
                trade.Id = t.Tradeno;
                trade.Price = t.Price.ToDecimal();
                trade.Side = t.Buysell == "B" ? Side.Buy : Side.Sell;
                trade.Volume = t.Quantity.ToDecimal();
                trade.Time = DateTime.Parse(t.Time);

                if (string.IsNullOrEmpty(t.Openinterest) == false)
                {
                    trade.OpenInterest = t.Openinterest.ToDecimal();

                    OpenInterestValue saveOiValue = null;

                    if (_openInterestData.TryGetValue(t.Seccode, out saveOiValue) == true)
                    {
                        saveOiValue.ValueOi = trade.OpenInterest;
                    }
                    else
                    {
                        saveOiValue = new OpenInterestValue();
                        saveOiValue.SecurityName = t.Seccode;
                        saveOiValue.ValueOi = trade.OpenInterest;
                        _openInterestData.Add(t.Seccode, saveOiValue);
                    }
                }

                NewTradesEvent?.Invoke(trade);
            }
        }

        public event Action<Order> MyOrderEvent;

        public event Action<MyTrade> MyTradeEvent;

        public event Action<MarketDepth> MarketDepthEvent;

        public event Action<Trade> NewTradesEvent;

        public event Action<OptionMarketDataForConnector> AdditionalMarketDataEvent { add { } remove { } }

        #endregion

        #region 10 Log messages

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

        private const string LogParkConnectorName = "Transaq";

        private static string BuildLogParkLine(string message, LogMessageType type, Exception error)
        {
            string line = "[LogPark] " + LogParkConnectorName + " | " + type + " | " + message + " | subscriber failure: " + error;
            return line.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ');
        }

        public event Action<string, LogMessageType> LogMessageEvent;

        public event Action<Funding> FundingUpdateEvent { add { } remove { } }

        public event Action<SecurityVolumes> Volume24hUpdateEvent { add { } remove { } }

        #endregion

        #region 11 Queries

        private readonly object _commandLocker = new object();

        /// <summary>
        /// sent the command
        /// отправить команду
        /// </summary>
        /// <param name="command">command as a XML document / команда в виде XML документа</param>
        /// <returns>result of sending command/результат отправки команды</returns>
        public string ConnectorSendCommand(string command)
        {
            // bug-0058 R1: тела connect и change_pass несут логин/пароль — в лог только id команды, даже под _fullLog
            string commandForLog = CommandForLog(command);

            try
            {
                if (_fullLog)
                {
                    SendLogMessage("ConnectorSendCommand. Команда: " + commandForLog, LogMessageType.System);
                }

                lock (_commandLocker)
                {
                    IntPtr pData = MarshalUtf8.StringToHGlobalUtf8(command);
                    IntPtr pResult = SendCommand(pData);

                    string result = MarshalUtf8.PtrToStringUtf8(pResult);

                    Marshal.FreeHGlobal(pData);
                    FreeMemory(pResult);

                    if (_fullLog)
                    {
                        // эхо пароля в тексте ошибки не исключено — ответ на кред-команду тоже не печатаем
                        SendLogMessage("ConnectorSendCommand. Ответ сервера: "
                            + (commandForLog == command ? result : "<скрыто, кредитная команда>"),
                            LogMessageType.System);
                    }

                    return result;
                }
            }
            catch (AccessViolationException)
            {
                // bug-0058: раньше молча. shortcut: в net10 без legacy-политики ThrowOnAccessViolation этот catch не срабатывает — AV роняет процесс раньше лога
                SendLogMessage("ConnectorSendCommand. AccessViolation при отправке команды: " + commandForLog,
                    LogMessageType.Error);

                return null;
            }
            catch (Exception e)
            {
                SendLogMessage(e.ToString(), LogMessageType.Error);
                return null;
            }
        }

        /// <summary>
        /// command text safe for log / текст команды, безопасный для лога (bug-0058 R1)
        /// </summary>
        private static string CommandForLog(string command)
        {
            if (string.IsNullOrEmpty(command))
            {
                return "<empty>";
            }

            if (command.StartsWith("<command id=\"connect\""))
            {
                return "<command id=\"connect\" тело скрыто (креды)/hidden>";
            }

            if (command.StartsWith("<command id=\"change_pass\""))
            {
                return "<command id=\"change_pass\" тело скрыто (креды)/hidden>";
            }

            return command;
        }

        public void SetLeverage(Security security, decimal leverage)
        {
            LogUnsupportedOnce("SetLeverage");
        }

        #endregion

        #region 12 Helpers

        private object _securityAvabilityLocker = new object();

        private bool CheckSecurityAvailability(Security security)
        {
            lock (_securityAvabilityLocker)
            {
                // проверка на случай, если запрос происходит раньше, чем данная бумага пришла с биржи.
                if (_securities != null && _securities.Count != 0)
                {
                    for (int i = 0; i < _securities.Count; i++)
                    {
                        Security currentSec = _securities[i];

                        if (currentSec.Name == security.Name
                            && currentSec.NameFull == security.NameFull
                            && currentSec.NameClass == security.NameClass)
                        {
                            return true;
                        }
                    }
                }

                return false;
            }
        }

        private readonly XmlDeserializer _deserializer;

        /// <summary>
        /// converts a string of data to needed format
        /// преобразует строку с данными в нужный формат
        /// </summary>
        /// <typeparam name="T">type for converting / тип, в который нужно преобразовать данные</typeparam>
        /// <param name="data">data string / строка с данными</param>
        /// <returns>nessesary object / объект нужного типа</returns>
        public T Deserialize<T>(string data)
        {
            T newData;
            XmlSerializer formatter = new XmlSerializer(typeof(T));
            using (StringReader fs = new StringReader(data))
            {
                newData = (T)formatter.Deserialize(fs);
            }
            return newData;
        }

        //--------------------------------------------------------------------------------
        // file of library TXmlConnector.the dll must be in the same folder as the program
        // файл библиотеки TXmlConnector.dll должен находиться в одной папке с программой

        [DllImport("txmlconnector64.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern bool SetCallback(CallBackDelegate pCallback);

        [DllImport("txmlconnector64.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern IntPtr SendCommand(IntPtr pData);

        [DllImport("txmlconnector64.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern bool FreeMemory(IntPtr pData);

        [DllImport("TXmlConnector64.dll", CallingConvention = CallingConvention.Winapi)]
        private static extern IntPtr Initialize(IntPtr pPath, Int32 logLevel);

        [DllImport("TXmlConnector64.dll", CallingConvention = CallingConvention.Winapi)]
        private static extern IntPtr UnInitialize();

        [DllImport("TXmlConnector64.dll", CallingConvention = CallingConvention.Winapi)]
        private static extern IntPtr SetLogLevel(Int32 logLevel);
        //--------------------------------------------------------------------------------

        #endregion
    }

    public class MdSaveObj
    {
        public MarketDepth MarketDepth;

        public string SecurityNameCode;

        public string SecurityId;
    }

}
