/*
 *Your rights to use the code are governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 *Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using OsEngine.Entity;
using OsEngine.Language;
using OsEngine.Logging;
using OsEngine.Market.Servers.Bitfinex.Json;
using OsEngine.Market.Servers.Entity;
using RestSharp;
using OsEngine.Entity.WebSocketOsEngine;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;


namespace OsEngine.Market.Servers.Bitfinex
{
    public class BitfinexSpotServer : AServer
    {
        public BitfinexSpotServer(int uniqueNumber)
        {
            ServerNum = uniqueNumber;
            BitfinexSpotServerRealization realization = new BitfinexSpotServerRealization();
            ServerRealization = realization;

            CreateParameterString(OsLocalization.Market.ServerParamPublicKey, "");
            CreateParameterPassword(OsLocalization.Market.ServerParameterSecretKey, "");

            ServerParameters[0].Comment = OsLocalization.Market.Label246;
            ServerParameters[1].Comment = OsLocalization.Market.Label247;
        }
    }

    public class BitfinexSpotServerRealization : IServerRealization
    {
        #region 1 Constructor, Status, Connection

        public BitfinexSpotServerRealization()
        {
            ServerStatus = ServerConnectStatus.Disconnect;

            Thread threadForPublicMessagesMarketDepths = new Thread(PublicMessageMarketDepthsReader);
            threadForPublicMessagesMarketDepths.IsBackground = true;
            threadForPublicMessagesMarketDepths.Name = "PublicMarketDepthsMessageReaderBitfinex";
            threadForPublicMessagesMarketDepths.Start();

            Thread threadForPublicTradesMessages = new Thread(PublicMessageTradesReader);
            threadForPublicTradesMessages.IsBackground = true;
            threadForPublicTradesMessages.Name = "PublicTradeMessageReaderBitfinex";
            threadForPublicTradesMessages.Start();

            Thread threadForPrivateMessages = new Thread(PrivateMessageReader);
            threadForPrivateMessages.IsBackground = true;
            threadForPrivateMessages.Name = "PrivateMessageReaderBitfinex";
            threadForPrivateMessages.Start();

            Thread threadCheckAliveWebSocket = new Thread(CheckAliveWebSocket);
            threadCheckAliveWebSocket.IsBackground = true;
            threadCheckAliveWebSocket.Name = "CheckAliveWebSocket";
            threadCheckAliveWebSocket.Start();
        }

        public DateTime ServerTime { get; set; }

        public void Connect(WebProxy proxy = null)
        {
            try
            {
                lock (_portfolioValueBeginsLock)
                {
                    _portfolioValueBegins.Clear();
                }

                _publicKey = ((ServerParameterString)ServerParameters[0]).Value;
                _secretKey = ((ServerParameterPassword)ServerParameters[1]).Value;

                if (string.IsNullOrEmpty(_publicKey) || string.IsNullOrEmpty(_secretKey))
                {
                    SendLogMessage("Error:Invalid public or secret key.", LogMessageType.Error);
                    return;
                }

                string _apiPath = "v2/platform/status";

                IRestResponse response = CreatePublicQuery(_apiPath, Method.GET);

                if (response.StatusCode == HttpStatusCode.OK)
                {
                    string responseBody = response.Content;

                    if (responseBody.Contains("1"))
                    {
                        FIFOListWebSocketPublicMarketDepthsMessage = new ConcurrentQueue<string>();
                        FIFOListWebSocketPublicTradesMessage = new ConcurrentQueue<string>();
                        FIFOListWebSocketPrivateMessage = new ConcurrentQueue<string>();
                        CreatePublicWebSocketMarketDepthsConnect();
                        CreatePublicWebSocketTradesConnect();
                        CreatePrivateWebSocketConnect();
                        CheckActivationSockets();

                        SendLogMessage("Start Bitfinex Connection", LogMessageType.System);
                    }
                    else if (responseBody.Contains("0"))
                    {
                        SendLogMessage("Status: Maintenance mode", LogMessageType.System);
                    }
                }
                else
                {
                    SendLogMessage($"No connection to Bitfinex server. Code:{response.StatusCode}, Error:{response.Content}", LogMessageType.Error);
                    ServerStatus = ServerConnectStatus.Disconnect;
                    DisconnectEvent?.Invoke();
                }
            }
            catch (Exception exception)
            {
                SendLogMessage("Connection cannot be open Bitfinex. exception:" + exception.ToString(), LogMessageType.Error);
                ServerStatus = ServerConnectStatus.Disconnect;
                DisconnectEvent?.Invoke();
            }
        }

        public void Dispose()
        {
            try
            {
                UnsubscribeFromAllChannels();

                _securities?.Clear();
                _portfolios?.Clear();

                lock (_lockerCheckActivateionSockets)
                {
                    _subscribedSecurities?.Clear();
                    _socketsGeneration++;
                }

                lock (_portfolioValueBeginsLock)
                {
                    _portfolioValueBegins.Clear();
                }

                DeleteWebSocketConnection();
            }
            catch (Exception exception)
            {
                SendLogMessage("Dispose method error: " + exception.ToString(), LogMessageType.System);
            }

            FIFOListWebSocketPublicMarketDepthsMessage = null;
            FIFOListWebSocketPublicTradesMessage = null;
            FIFOListWebSocketPrivateMessage = null;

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

        public ServerType ServerType
        {
            get { return ServerType.BitfinexSpot; }
        }

        public event Action ConnectEvent;

        public event Action DisconnectEvent;

        public event Action ForceCheckOrdersAfterReconnectEvent { add { } remove { } }

        public bool IsCompletelyDeleted { get; set; }

        #endregion

        #region 2 Properties 

        public List<IServerParameter> ServerParameters { get; set; }

        public ServerConnectStatus ServerStatus { get; set; }

        private string _publicKey = "";

        private string _secretKey = "";

        private string _baseUrl = "https://api.bitfinex.com";

        #endregion

        #region 3 Securities

        public Dictionary<string, decimal> minSizes = new Dictionary<string, decimal>();

        public event Action<List<Security>> SecurityEvent;

        private RateGate _rateGateSecurity = new RateGate(1, TimeSpan.FromMilliseconds(2100));

        private List<Security> _securities = new List<Security>();

        public void GetSecurities()
        {
            try
            {
                _rateGateSecurity.WaitToProceed();

                RequestMinSizes();

                string _apiPath = "v2/tickers?symbols=ALL";

                IRestResponse response = CreatePublicQuery(_apiPath, Method.GET);

                if (response.StatusCode == HttpStatusCode.OK)
                {
                    string jsonResponse = response.Content;

                    List<List<string>> securityList = JsonConvert.DeserializeObject<List<List<string>>>(jsonResponse);

                    if (securityList == null)
                    {
                        SendLogMessage("GetSecurities> Deserialization resulted in null", LogMessageType.Error);
                        return;
                    }

                    if (securityList.Count > 0)
                    {
                        SendLogMessage("Securities loaded. Count: " + securityList.Count, LogMessageType.System);
                        SecurityEvent?.Invoke(_securities);
                    }

                    List<Security> securities = new List<Security>();

                    for (int i = 0; i < securityList.Count; i++)
                    {
                        List<string> item = securityList[i];

                        string symbol = item[0]?.ToString();
                        string price = item[7]?.ToString()?.Replace('.', ',');
                        string volume = item[8]?.ToString()?.Replace('.', ',');

                        if (symbol.Contains("F0")
                            || symbol.Contains("TEST")
                            || symbol.Contains("ALT")
                            || symbol.Contains("HILSV")
                            || symbol.Contains("TITAN")
                            || symbol.Contains("USTBL")
                            || !symbol.StartsWith("t"))
                        {
                            continue;
                        }

                        if (string.IsNullOrEmpty(symbol) || string.IsNullOrEmpty(price) || string.IsNullOrEmpty(volume))
                        {
                            SendLogMessage($"GetSecurities> Skip ticker without price or volume. Symbol:{symbol}", LogMessageType.Error);
                            continue;
                        }

                        Security newSecurity = new Security();

                        newSecurity.Exchange = ServerType.BitfinexSpot.ToString();
                        newSecurity.Name = symbol;
                        newSecurity.NameFull = symbol;
                        newSecurity.NameClass = GetNameClass(symbol);
                        newSecurity.NameId = symbol;
                        newSecurity.SecurityType = SecurityType.CurrencyPair;
                        newSecurity.Lot = 1;
                        newSecurity.State = SecurityStateType.Activ;
                        newSecurity.Decimals = price.DecimalsCount() == 0 ? 1 : price.DecimalsCount();
                        newSecurity.PriceStep = newSecurity.Decimals.GetValueByDecimals();

                        if (newSecurity.PriceStep == 0)
                        {
                            newSecurity.PriceStep = 1;
                        }

                        newSecurity.PriceStepCost = newSecurity.PriceStep;
                        newSecurity.DecimalsVolume = DigitsAfterComma(volume);
                        newSecurity.MinTradeAmount = GetMinSize(symbol);
                        newSecurity.MinTradeAmountType = MinTradeAmountType.Contract;
                        newSecurity.VolumeStep = newSecurity.DecimalsVolume.GetValueByDecimals();
                        securities.Add(newSecurity);
                    }

                    SecurityEvent?.Invoke(securities);
                }
                else
                {
                    SendLogMessage($"Securities request error. Code:{response.StatusCode}, Error:{response.Content}", LogMessageType.Error);
                }
            }
            catch (Exception exception)
            {
                SendLogMessage("Securities request exception" + exception.ToString(), LogMessageType.Error);
            }
        }

        private int DigitsAfterComma(string valueNumber)
        {
            int commaPosition = valueNumber.IndexOf(',');
            int digitsAfterComma = valueNumber.Length - commaPosition - 1;

            return digitsAfterComma;
        }

        public void RequestMinSizes()
        {
            _rateGateSecurity.WaitToProceed();

            try
            {
                string _apiPath = "/v2/conf/pub:info:pair";

                IRestResponse response = CreatePublicQuery(_apiPath, Method.GET);

                if (response.StatusCode == HttpStatusCode.OK && !string.IsNullOrEmpty(response.Content))
                {
                    List<List<object>> data = JsonConvert.DeserializeObject<List<List<object>>>(response.Content);

                    for (int i = 0; i < data.Count; i++)
                    {
                        List<object> subArray = data[i];

                        for (int j = 0; j < subArray.Count; j++)
                        {
                            object[] pairData = JsonConvert.DeserializeObject<object[]>(subArray[j]?.ToString());
                            string pair = "t" + (pairData[0]?.ToString() ?? "");
                            object[] pairData2 = JsonConvert.DeserializeObject<object[]>(pairData[1]?.ToString());

                            string minSizeString = pairData2[3].ToString();
                            decimal minSize;

                            if (decimal.TryParse(minSizeString, System.Globalization.NumberStyles.Float,
                                        System.Globalization.CultureInfo.InvariantCulture, out minSize))
                            {
                                minSizes.Add(pair, minSize);
                            }
                        }
                    }
                }
                else
                {
                    SendLogMessage($"Failed to request min sizes. Code:{response.StatusCode}, Error:{response.Content}", LogMessageType.Error);
                }
            }
            catch (Exception ex)
            {
                SendLogMessage($"Error : {ex.Message}", LogMessageType.Error);
            }
        }

        private string GetNameClass(string security)
        {
            switch (security)
            {
                case string s when s.EndsWith("USD"):
                    return "USD";
                case string s when s.EndsWith("UST"):
                    return "USDT";
                case string s when s.EndsWith("BTC"):
                    return "BTC";
                case string s when s.EndsWith("EUR"):
                    return "EUR";
                case string s when s.EndsWith("JPY"):
                    return "JPY";
                case string s when s.EndsWith("GBP"):
                    return "GBP";
                case string s when s.EndsWith("ETH"):
                    return "ETH";
                case string s when s.EndsWith("CNHT"):
                    return "CNHT";
                case string s when s.EndsWith("XAUT"):
                    return "XAUT";
                case string s when s.EndsWith("MXNT"):
                    return "MXNT";
                case string s when s.EndsWith("TRY"):
                    return "TRY";
                case string s when s.EndsWith("USDR"):
                    return "USDR";
                case string s when s.EndsWith("USDQ"):
                    return "USDQ";
            }

            return "CurrencyPair";
        }

        public decimal GetMinSize(string symbol)
        {
            if (minSizes.TryGetValue(symbol, out decimal minSize))
            {
                return minSize;
            }

            return 1;
        }

        #endregion

        #region 4 Portfolios

        private List<Portfolio> _portfolios = new List<Portfolio>();

        public event Action<List<Portfolio>> PortfolioEvent;

        private RateGate _rateGatePortfolio = new RateGate(1, TimeSpan.FromMilliseconds(750));

        private readonly object _portfoliosSyncLock = new object();

        // Wallet updates ('wu' and REST wallets) carry only the current BALANCE ([2]);
        // the API has no start-of-period metric (docs: ws-auth-wallets / rest-auth-wallets).
        // Latch the first observed balance per currency so ValueBegin keeps the engine-wide
        // "balance at session start" semantics; reset on Connect/Dispose (TraderNet pattern).
        private readonly Dictionary<string, decimal> _portfolioValueBegins = new Dictionary<string, decimal>();

        private readonly object _portfolioValueBeginsLock = new object();

        private decimal GetOrLatchPortfolioValueBegin(string currency, decimal observedBalance)
        {
            lock (_portfolioValueBeginsLock)
            {
                decimal begin;

                if (_portfolioValueBegins.TryGetValue(currency, out begin))
                {
                    return begin;
                }

                _portfolioValueBegins[currency] = observedBalance;

                return observedBalance;
            }
        }

        public void GetPortfolios()
        {
            CreateQueryPortfolio();

            if (_portfolios.Count != 0)
            {
                PortfolioEvent?.Invoke(_portfolios);
            }
        }

        private void CreateQueryPortfolio()
        {
            try
            {
                _rateGatePortfolio.WaitToProceed();

                string _apiPath = "v2/auth/r/wallets";

                IRestResponse response = CreatePrivateQuery(_apiPath, Method.POST, null);

                if (response.StatusCode == HttpStatusCode.OK)
                {
                    List<PositionOnBoard> positions = new List<PositionOnBoard>();

                    // BUG-0547: docs/reference/rest-auth-wallets Wallet layout is a 7-element array:
                    // [5]=LAST_CHANGE (String|Null) + [6]=LAST_CHANGE_METADATA — optional JSON object
                    // present on rows with a ledger change (live tr320: rows 0 and 2 carry the object,
                    // TRX row has [5]=Null). Typed List<List<string>> threw JsonReaderException
                    // (Newtonsoft reports Path '[0][5]' — buffer off-by-one, the object is at [6])
                    // and the WHOLE REST snapshot was lost on every call. Parse rows as JToken,
                    // read [0..4] as strings, ignore [5]/[6] regardless of their type.
                    List<List<JToken>> wallets = JsonConvert.DeserializeObject<List<List<JToken>>>(response.Content);

                    for (int i = 0; i < wallets.Count; i++)
                    {
                        List<JToken> wallet = wallets[i];

                        // BUG-0547 S-3/G1: Null and Boolean in [0]..[2] corrupt the money path
                        // (null currency -> ArgumentNullException in the latch, Null balance ->
                        // phantom position latched at 0 for the session, negative ValueBlocked),
                        // so such rows are malformed too. [3] is unused; [4]=Null is the
                        // documented BUG-0534 edge — there only structured tail cells stay skipped.
                        if (wallet == null
                            || wallet.Count < 5
                            || IsMalformedWalletCell(wallet[0])
                            || IsMalformedWalletCell(wallet[1])
                            || IsMalformedWalletCell(wallet[2])
                            || IsStructuredWalletCell(wallet[3])
                            || IsStructuredWalletCell(wallet[4]))
                        {
                            SendLogMessage("CreateQueryPortfolio> malformed wallet row. Index:" + i, LogMessageType.Error);
                            continue;
                        }

                        string walletType = WalletCellToString(wallet[0]);
                        string currency = WalletCellToString(wallet[1]);
                        string balance = WalletCellToString(wallet[2]);
                        string available = WalletCellToString(wallet[4]);

                        if (walletType == "exchange")
                        {
                            PositionOnBoard position = new PositionOnBoard();

                            position.PortfolioName = "BitfinexSpotPortfolio";
                            position.SecurityNameCode = currency;
                            position.ValueBegin = GetOrLatchPortfolioValueBegin(currency, balance.ToDecimal());

                            if (available != null)
                            {
                                position.ValueCurrent = available.ToDecimal();
                                position.ValueBlocked = balance.ToDecimal() - available.ToDecimal();
                            }
                            else
                            {
                                // BUG-0534: [4]=BALANCE_AVAILABLE — Float/Null по docs/reference/ws-auth-wallets
                                // (shared Wallet layout, «available balance is null if the value has not yet
                                // been calculated»): фолбэк на [2]=BALANCE, та же семантика, что WS 'wu' (fix/bug-0514)
                                position.ValueCurrent = balance.ToDecimal();
                                position.ValueBlocked = 0;
                                SendLogMessage("CreateQueryPortfolio> Available balance not calculated. Wallet: "
                                    + position.SecurityNameCode + ". Fallback to BALANCE", LogMessageType.System);
                            }

                            positions.Add(position);
                        }
                    }

                    SyncPortfolio(positions);
                }
                else
                {
                    SendLogMessage($"Portfolio request error. Code:{response.StatusCode}, Error:{response.Content}", LogMessageType.Error);
                }
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }
        }

        private static bool IsStructuredWalletCell(JToken cell)
        {
            return cell != null && (cell.Type == JTokenType.Object || cell.Type == JTokenType.Array);
        }

        private static bool IsMalformedWalletCell(JToken cell)
        {
            return cell == null
                || cell.Type == JTokenType.Null
                || cell.Type == JTokenType.Boolean
                || cell.Type == JTokenType.Object
                || cell.Type == JTokenType.Array;
        }

        private static string WalletCellToString(JToken cell)
        {
            if (cell == null || cell.Type == JTokenType.Null)
            {
                return null;
            }

            // JValue formats Float by current culture; the old raw-text reader was
            // invariant — keep cells (money values) culture-independent
            if (cell is JValue value
                && (value.Type == JTokenType.Integer || value.Type == JTokenType.Float))
            {
                return ((IFormattable)value.Value).ToString(null, System.Globalization.CultureInfo.InvariantCulture);
            }

            return cell.ToString();
        }

        /// <summary>
        /// Bitfinex exposes exactly one portfolio. A REST snapshot and every WS 'wu' frame must update
        /// the existing entry in place (SetNewPosition); a new entry per frame grew _portfolios without
        /// bound (bug-0521). REST (AServer thread) and WS (socket thread) are serialised by the lock.
        /// </summary>
        private void SyncPortfolio(List<PositionOnBoard> positions)
        {
            lock (_portfoliosSyncLock)
            {
                Portfolio portfolio = _portfolios.Find(p => p.Number == "BitfinexSpotPortfolio");

                if (portfolio == null)
                {
                    portfolio = new Portfolio();

                    portfolio.Number = "BitfinexSpotPortfolio";
                    portfolio.ValueBegin = 1;
                    portfolio.ValueCurrent = 1;
                    portfolio.ServerType = ServerType.BitfinexSpot;

                    _portfolios.Add(portfolio);
                }

                for (int i = 0; i < positions.Count; i++)
                {
                    portfolio.SetNewPosition(positions[i]);
                }

                PortfolioEvent?.Invoke(_portfolios);
            }
        }

        /// <summary>
        /// Docs (ws-auth-wallets): the authenticated channel 0 automatically delivers a full wallets
        /// snapshot [0,"ws",[[TYPE,CURRENCY,BALANCE,UNSETTLED,BALANCE_AVAILABLE,...],...]] on every
        /// subscribe/reconnect. The frame had no branch in PrivateMessageReader and was silently
        /// dropped (bug-0526). Field semantics mirror the 'wu' WS path and the REST wallets path.
        /// </summary>
        private void UpdatePortfolioSnapshot(string json)
        {
            try
            {
                List<object> root = JsonConvert.DeserializeObject<List<object>>(json);

                if (root == null || root.Count < 3 || root[2] == null)
                {
                    SendLogMessage("UpdatePortfolioSnapshot> Invalid wallets snapshot frame", LogMessageType.Error);
                    return;
                }

                List<List<object>> wallets =
                    JsonConvert.DeserializeObject<List<List<object>>>(root[2].ToString());

                if (wallets == null || wallets.Count == 0)
                {
                    SendLogMessage("UpdatePortfolioSnapshot> Empty wallets snapshot", LogMessageType.System);
                    return;
                }

                List<PositionOnBoard> positions = new List<PositionOnBoard>();

                for (int i = 0; i < wallets.Count; i++)
                {
                    List<object> wallet = wallets[i];

                    if (wallet == null || wallet.Count < 5 || wallet[2] == null)
                    {
                        SendLogMessage("UpdatePortfolioSnapshot> Malformed wallet entry skipped", LogMessageType.Error);
                        continue;
                    }

                    // [5]=DESCRIPTION/[6]=META не читаем: на счёте с реальной историей сделок live (tr314)
                    // они приходят объектами, и binding строки List<string> ронял весь кадр
                    // (JsonReaderException). Читаемое поле — то же, что у 'wu'
                    if (wallet[0] as string == "exchange" && wallet[1] != null)
                    {
                        PositionOnBoard position = new PositionOnBoard();

                        position.PortfolioName = "BitfinexSpotPortfolio";
                        position.SecurityNameCode = wallet[1].ToString();

                        decimal balance = Convert.ToDecimal(wallet[2]);
                        position.ValueBegin = balance;

                        if (wallet[4] != null)
                        {
                            position.ValueCurrent = Convert.ToDecimal(wallet[4]);
                            position.ValueBlocked = balance - Convert.ToDecimal(wallet[4]);
                        }
                        else
                        {
                            // [4]=BALANCE_AVAILABLE is Float/Null по docs ("null if the value has not yet
                            // been calculated") — фолбэк на [2], та же семантика, что 'wu' (bug-0514) и REST (BUG-0534)
                            position.ValueCurrent = balance;
                            position.ValueBlocked = 0;
                        }

                        positions.Add(position);
                    }
                }

                if (positions.Count == 0)
                {
                    SendLogMessage("UpdatePortfolioSnapshot> Snapshot without exchange wallets", LogMessageType.System);
                    return;
                }

                SyncPortfolio(positions);
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }
        }

        #endregion

        #region 5 Data

        private HashSet<(string security, DateTime start, DateTime end)> _loadedIntervals = new HashSet<(string, DateTime, DateTime)>();

        public List<Trade> GetTickDataToSecurity(Security security, DateTime startTime, DateTime endTime, DateTime actualTime)
        {
            startTime = DateTime.SpecifyKind(startTime, DateTimeKind.Utc);
            endTime = DateTime.SpecifyKind(endTime, DateTimeKind.Utc);
            actualTime = DateTime.SpecifyKind(actualTime, DateTimeKind.Utc);

            int limit = 10000;

            List<Trade> trades = new List<Trade>();

            if (endTime > DateTime.UtcNow)
            {
                endTime = DateTime.UtcNow;
            }

            if (!CheckTime(startTime, endTime, actualTime))
            {
                return null;
            }

            TimeSpan additionTime = TimeSpan.FromMinutes(1440);

            DateTime nextStartTime = startTime;

            while (nextStartTime < endTime)
            {
                DateTime nextEndTime = nextStartTime.Add(additionTime);

                if (nextEndTime > endTime)
                {
                    nextEndTime = endTime;
                }

                var intervalKey = (security.Name, nextStartTime, nextEndTime);

                if (_loadedIntervals.Contains(intervalKey))
                {

                    trades.RemoveAll(t => t.Time >= nextStartTime && t.Time <= nextEndTime);

                    _loadedIntervals.Remove(intervalKey);
                }

                List<Trade> newTrades = GetTrades(security.Name, limit, nextStartTime, nextEndTime);

                if (newTrades == null
                    || newTrades.Count == 0)
                {
                    return null;
                }
                else
                {
                    trades.AddRange(newTrades);

                    _loadedIntervals.Add(intervalKey);
                }

                nextStartTime = nextEndTime.AddMinutes(1);
            }

            trades.Sort((a, b) => a.Time.CompareTo(b.Time));

            for (int i = trades.Count - 1; i > 0; i--)
            {
                Trade tradeNow = trades[i];
                Trade tradeLast = trades[i - 1];

                if (tradeLast.Time == tradeNow.Time)
                {
                    trades.RemoveAt(i);
                }
            }

            return trades;
        }

        private RateGate _rateGateTrades = new RateGate(1, TimeSpan.FromMilliseconds(4500));

        private List<Trade> GetTrades(string security, int limit, DateTime startTime, DateTime endTime)
        {
            try
            {
                _rateGateTrades.WaitToProceed();

                long startDate = new DateTimeOffset(startTime).ToUnixTimeMilliseconds();
                long endDate = new DateTimeOffset(endTime).ToUnixTimeMilliseconds();

                string _apiPath = $"/v2/trades/{security}/hist?limit={limit}&start={startDate}&end={endDate}";

                IRestResponse response = CreatePublicQuery(_apiPath, Method.GET);

                if (response.StatusCode == HttpStatusCode.OK)
                {
                    List<List<object>> tradeList = JsonConvert.DeserializeObject<List<List<object>>>(response.Content);

                    List<Trade> trades = new List<Trade>();

                    if (tradeList == null
                        || tradeList.Count == 0)
                    {
                        return trades;
                    }

                    DateTime lastTime = DateTime.MinValue;

                    for (int i = 0; i < tradeList.Count; i++)
                    {
                        DateTime tradeTime = TimeManager.GetDateTimeFromTimeStamp(Convert.ToInt64(tradeList[i][1]));

                        Trade newTrade = new Trade();

                        newTrade.Id = tradeList[i][0].ToString();
                        newTrade.Time = TimeManager.GetDateTimeFromTimeStamp(Convert.ToInt64(tradeList[i][1]));
                        newTrade.SecurityNameCode = security;
                        // BUG-0509: numeric payload fields are Float per Bitfinex v2 docs, boxed Double after
                        // JsonConvert<List<object>>. ToString()+culture parser zeroes dust (|v|<1e-4) under
                        // comma cultures; Convert.To* reads the boxed value directly, null->0. String paths
                        // (wallets REST :427, candles :830, CreateMyTrade :2870) stay as-is: Newtonsoft
                        // ReadAsString for List<List<string>> deserializes JSON numbers invariantly.
                        decimal amount = Convert.ToDecimal(tradeList[i][2]);
                        newTrade.Volume = Math.Abs(amount);
                        newTrade.Price = Convert.ToDecimal(tradeList[i][3]);
                        newTrade.Side = amount > 0 ? Side.Buy : Side.Sell;

                        trades.Add(newTrade);
                    }

                    return trades;
                }
                else
                {
                    SendLogMessage($"The request returned an error. {response.StatusCode} - {response.Content}", LogMessageType.Error);

                    return new List<Trade>();
                }
            }
            catch (Exception e)
            {
                SendLogMessage(e.ToString(), LogMessageType.Error);

                return new List<Trade>();
            }
        }

        public List<Candle> GetLastCandleHistory(Security security, TimeFrameBuilder timeFrameBuilder, int candleCount)
        {
            int tfTotalMinutes = (int)timeFrameBuilder.TimeFrameTimeSpan.TotalMinutes;
            DateTime timeEnd = DateTime.UtcNow;
            DateTime timeStart = timeEnd.AddMinutes(-tfTotalMinutes * candleCount);

            return GetCandleDataToSecurity(security, timeFrameBuilder, timeStart, timeEnd, timeStart);
        }

        public List<Candle> GetCandleDataToSecurity(Security security, TimeFrameBuilder timeFrameBuilder, DateTime startTime, DateTime endTime, DateTime actualTime)
        {
            startTime = DateTime.SpecifyKind(startTime, DateTimeKind.Utc);
            endTime = DateTime.SpecifyKind(endTime, DateTimeKind.Utc);
            actualTime = DateTime.SpecifyKind(actualTime, DateTimeKind.Utc);

            if (startTime != actualTime)
            {
                startTime = actualTime;
            }

            int tfTotalMinutes = (int)timeFrameBuilder.TimeFrameTimeSpan.TotalMinutes;

            if (!CheckTf(tfTotalMinutes))
            {
                return null;
            }

            if (endTime > DateTime.UtcNow)
            {
                endTime = DateTime.UtcNow;
            }

            if (!CheckTime(startTime, endTime, actualTime))
            {
                return null;
            }

            int countNeedToLoad = GetCountCandlesFromPeriod(startTime, endTime, timeFrameBuilder.TimeFrameTimeSpan);

            return GetCandleHistory(security.NameFull, timeFrameBuilder.TimeFrameTimeSpan, true, countNeedToLoad, endTime);
        }

        public List<Candle> GetCandleHistory(string nameSec, TimeSpan tf, bool isOsData, int countToLoad, DateTime timeEnd)
        {
            int limit = 9990;

            List<Candle> allCandles = new List<Candle>();

            DateTime startTime = timeEnd - TimeSpan.FromMinutes(tf.TotalMinutes * countToLoad);
            HashSet<DateTime> uniqueTimes = new HashSet<DateTime>();

            int candlesLoaded = 0;
            string timeFrame = GetInterval(tf);

            DateTime periodEnd = startTime;

            while (candlesLoaded < countToLoad && periodEnd < timeEnd)
            {
                int candlesToLoad = Math.Min(limit, countToLoad - candlesLoaded);
                DateTime periodStart = startTime;

                periodEnd = periodStart.AddMinutes(tf.TotalMinutes * candlesToLoad);

                if (periodEnd > DateTime.UtcNow)
                {
                    periodEnd = DateTime.UtcNow;
                }

                List<Candle> rangeCandles = CreateQueryCandles(nameSec, timeFrame, periodStart, periodEnd, candlesToLoad);

                if (rangeCandles == null)
                {
                    return null;
                }

                if (rangeCandles.Count == 0)
                {
                    return null;
                }

                for (int i = 0; i < rangeCandles.Count; i++)
                {
                    if (uniqueTimes.Add(rangeCandles[i].TimeStart))
                    {
                        allCandles.Add(rangeCandles[i]);
                    }
                }

                int actualCandlesLoaded = rangeCandles.Count;

                candlesLoaded += actualCandlesLoaded;
                startTime = allCandles[allCandles.Count - 1].TimeStart;

                if (periodEnd >= timeEnd)
                {
                    break;
                }
            }

            for (int i = allCandles.Count - 1; i >= 0; i--)
            {
                if (allCandles[i].TimeStart > timeEnd)
                {
                    allCandles.RemoveAt(i);
                }
            }

            for (int i = allCandles.Count - 1; i > 0; i--)
            {
                if (allCandles[i].TimeStart == allCandles[i - 1].TimeStart)
                {
                    allCandles.RemoveAt(i);
                }
            }

            return allCandles;
        }

        private bool CheckTime(DateTime startTime, DateTime endTime, DateTime actualTime)
        {
            if (startTime >= endTime ||
                startTime >= DateTime.UtcNow ||
                actualTime > endTime ||
                actualTime > DateTime.UtcNow)
            {
                SendLogMessage("Error: The date is incorrect", LogMessageType.User);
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

        private string GetInterval(TimeSpan tf)
        {
            if (tf.Days > 0)
            {
                return $"{tf.Days}D";
            }
            else if (tf.Hours > 0)
            {
                return $"{tf.Hours}h";
            }
            else if (tf.Minutes > 0)
            {
                return $"{tf.Minutes}m";
            }
            else
            {
                SendLogMessage("Error:The timeframe is incorrect", LogMessageType.User);
                return null;
            }
        }

        private int GetCountCandlesFromPeriod(DateTime startTime, DateTime endTime, TimeSpan tf)
        {
            TimeSpan timePeriod = endTime - startTime;

            if (tf.Days > 0)
            {
                return Convert.ToInt32(timePeriod.TotalDays / tf.TotalDays);
            }
            else if (tf.Hours > 0)
            {
                return Convert.ToInt32(timePeriod.TotalHours / tf.TotalHours);
            }
            else if (tf.Minutes > 0)
            {
                return Convert.ToInt32(timePeriod.TotalMinutes / tf.TotalMinutes);
            }
            else
            {
                SendLogMessage(" Timeframe must be defined in days, hours, or minutes.", LogMessageType.Error);
            }

            return 0;
        }

        private RateGate _rateGateCandleHistory = new RateGate(1, TimeSpan.FromMilliseconds(2100));

        private List<Candle> CreateQueryCandles(string nameSec, string tf, DateTime startTime, DateTime endTime, int limit)
        {
            _rateGateCandleHistory.WaitToProceed();

            try
            {
                long startDate = TimeManager.GetTimeStampMilliSecondsToDateTime(startTime);
                long endDate = TimeManager.GetTimeStampMilliSecondsToDateTime(endTime);

                string _apiPath = $"/v2/candles/trade:{tf}:{nameSec}/hist?sort=1&start={startDate}&end={endDate}&limit={limit}";

                IRestResponse response = CreatePublicQuery(_apiPath, Method.GET);

                if (response.StatusCode == HttpStatusCode.OK)
                {
                    string jsonResponse = response.Content;

                    List<List<string>> candles = JsonConvert.DeserializeObject<List<List<string>>>(jsonResponse);

                    if (candles == null
                        || candles.Count == 0)
                    {
                        return null;
                    }

                    List<BitfinexCandle> candleList = new List<BitfinexCandle>();

                    for (int i = 0; i < candles.Count; i++)
                    {
                        List<string> candleData = candles[i];

                        BitfinexCandle newCandle = new BitfinexCandle();

                        newCandle.Mts = candleData[0].ToString();
                        newCandle.Open = candleData[1].ToString();
                        newCandle.Close = candleData[2].ToString();
                        newCandle.High = candleData[3].ToString();
                        newCandle.Low = candleData[4].ToString();
                        newCandle.Volume = candleData[5].ToString();

                        candleList.Add(newCandle);
                    }

                    return ConvertToCandles(candleList);
                }
                else
                {
                    SendLogMessage($"Failed to query candles. Code:{response.StatusCode}, Error:{response.Content}", LogMessageType.Error);
                }
            }
            catch (Exception exception)
            {
                SendLogMessage($"Request error{exception.Message}", LogMessageType.Error);
            }

            return null;
        }

        private List<Candle> ConvertToCandles(List<BitfinexCandle> candleList)
        {
            List<Candle> candles = new List<Candle>();

            try
            {
                for (int i = 0; i < candleList.Count; i++)
                {
                    BitfinexCandle candle = candleList[i];

                    try
                    {
                        if (string.IsNullOrEmpty(candle.Mts) || string.IsNullOrEmpty(candle.Open) ||
                            string.IsNullOrEmpty(candle.Close) || string.IsNullOrEmpty(candle.High) ||
                            string.IsNullOrEmpty(candle.Low) || string.IsNullOrEmpty(candle.Volume))
                        {
                            SendLogMessage("Candle data contains null or empty values", LogMessageType.Error);
                            continue;
                        }

                        if ((candle.Open).ToDecimal() == 0 || (candle.Close).ToDecimal() == 0 ||
                            (candle.High).ToDecimal() == 0 || (candle.Low).ToDecimal() == 0 ||
                            (candle.Volume).ToDecimal() == 0)
                        {
                            SendLogMessage("Candle data contains zero values", LogMessageType.Error);
                            continue;
                        }

                        Candle newCandle = new Candle();

                        newCandle.State = CandleState.Finished;
                        newCandle.TimeStart = TimeManager.GetDateTimeFromTimeStamp(Convert.ToInt64(candle.Mts));
                        newCandle.Open = candle.Open.ToDecimal();
                        newCandle.Close = candle.Close.ToDecimal();
                        newCandle.High = candle.High.ToDecimal();
                        newCandle.Low = candle.Low.ToDecimal();
                        newCandle.Volume = candle.Volume.ToDecimal();

                        candles.Add(newCandle);
                    }
                    catch (Exception exception)
                    {
                        SendLogMessage($"Format exception: {exception.Message}", LogMessageType.Error);
                    }
                }

                return candles;
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
                return null;
            }
        }

        #endregion

        #region  6 WebSocket creation

        private string _webSocketPublicUrl = "wss://api-pub.bitfinex.com/ws/2";

        private string _webSocketPrivateUrl = "wss://api.bitfinex.com/ws/2";

        private readonly object _lockerCheckActivateionSockets = new object();

        // Bumped when socket lists are torn down; rotation rechecks it before re-adding
        private int _socketsGeneration;

        private List<WebSocket> _webSocketPublicMarketDepths = new List<WebSocket>();

        private List<WebSocket> _webSocketPublicTrades = new List<WebSocket>();

        private WebSocket _webSocketPrivate;

        private ConcurrentQueue<string> FIFOListWebSocketPublicMarketDepthsMessage = new ConcurrentQueue<string>();

        private ConcurrentQueue<string> FIFOListWebSocketPublicTradesMessage = new ConcurrentQueue<string>();

        private ConcurrentQueue<string> FIFOListWebSocketPrivateMessage = new ConcurrentQueue<string>();

        // Copy under the locker so callers use sockets outside it; null entries are skipped
        private WebSocket[] GetMarketDepthsSnapshot()
        {
            lock (_lockerCheckActivateionSockets)
            {
                List<WebSocket> sockets = new List<WebSocket>();

                for (int i = 0; i < _webSocketPublicMarketDepths.Count; i++)
                {
                    if (_webSocketPublicMarketDepths[i] != null)
                    {
                        sockets.Add(_webSocketPublicMarketDepths[i]);
                    }
                }

                return sockets.ToArray();
            }
        }

        // Copy under the locker so callers use sockets outside it; null entries are skipped
        private WebSocket[] GetTradesSnapshot()
        {
            lock (_lockerCheckActivateionSockets)
            {
                List<WebSocket> sockets = new List<WebSocket>();

                for (int i = 0; i < _webSocketPublicTrades.Count; i++)
                {
                    if (_webSocketPublicTrades[i] != null)
                    {
                        sockets.Add(_webSocketPublicTrades[i]);
                    }
                }

                return sockets.ToArray();
            }
        }

        private void CreatePublicWebSocketMarketDepthsConnect()
        {
            try
            {
                if (FIFOListWebSocketPublicMarketDepthsMessage == null)
                {
                    FIFOListWebSocketPublicMarketDepthsMessage = new ConcurrentQueue<string>();
                }

                WebSocket webSocketNew = CreateNewPublicMarketDepthsSocket();

                if (webSocketNew == null)
                {
                    SendLogMessage("CreatePublicWebSocketMarketDepthsConnect: public socket factory failed, connection incomplete", LogMessageType.Warning);
                    return;
                }

                lock (_lockerCheckActivateionSockets)
                {
                    _webSocketPublicMarketDepths.Add(webSocketNew);
                }
            }
            catch (Exception ex)
            {
                SendLogMessage($"{ex.Message} {ex.StackTrace}", LogMessageType.Error);
            }
        }

        private WebSocket CreateNewPublicMarketDepthsSocket()
        {
            try
            {
                WebSocket webSocketPublicMarketDepthsNew = new WebSocket(_webSocketPublicUrl);
                /*webSocketPublicMarketDepthsNew.SslConfiguration.EnabledSslProtocols
                = System.Security.Authentication.SslProtocols.None
                | System.Security.Authentication.SslProtocols.Tls12
                | System.Security.Authentication.SslProtocols.Tls13;*/
                webSocketPublicMarketDepthsNew.EmitOnPing = true;
                webSocketPublicMarketDepthsNew.OnOpen += WebSocketPublicMarketDepthsNew_OnOpen;
                webSocketPublicMarketDepthsNew.OnClose += WebSocketPublicMarketDepthsNew_OnClose;
                webSocketPublicMarketDepthsNew.OnMessage += WebSocketPublicMarketDepthsNew_OnMessage;
                webSocketPublicMarketDepthsNew.OnError += WebSocketPublicMarketDepthsNew_OnError;
                webSocketPublicMarketDepthsNew.ConnectAsync();

                return webSocketPublicMarketDepthsNew;
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
                return null;
            }
        }

        private void CreatePublicWebSocketTradesConnect()
        {
            try
            {
                if (FIFOListWebSocketPublicTradesMessage == null)
                {
                    FIFOListWebSocketPublicTradesMessage = new ConcurrentQueue<string>();
                }

                WebSocket webSocketNew = CreateNewPublicTradesSocket();

                if (webSocketNew == null)
                {
                    SendLogMessage("CreatePublicWebSocketTradesConnect: public socket factory failed, connection incomplete", LogMessageType.Warning);
                    return;
                }

                lock (_lockerCheckActivateionSockets)
                {
                    _webSocketPublicTrades.Add(webSocketNew);
                }
            }
            catch (Exception ex)
            {
                SendLogMessage($"{ex.Message} {ex.StackTrace}", LogMessageType.Error);
            }
        }

        private WebSocket CreateNewPublicTradesSocket()
        {
            try
            {
                WebSocket webSocketPublicTradesNew = new WebSocket(_webSocketPublicUrl);
                /*webSocketPublicTradesNew.SslConfiguration.EnabledSslProtocols
                = System.Security.Authentication.SslProtocols.None
                | System.Security.Authentication.SslProtocols.Tls12
                | System.Security.Authentication.SslProtocols.Tls13;*/
                webSocketPublicTradesNew.EmitOnPing = true;
                webSocketPublicTradesNew.OnOpen += WebSocketPublicTradesNew_OnOpen;
                webSocketPublicTradesNew.OnClose += WebSocketPublicTradesNew_OnClose;
                webSocketPublicTradesNew.OnMessage += WebSocketPublicTradesNew_OnMessage;
                webSocketPublicTradesNew.OnError += WebSocketPublicTradesNew_OnError;
                webSocketPublicTradesNew.ConnectAsync();

                return webSocketPublicTradesNew;
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
                return null;
            }
        }

        // Detach first so a discarded rotation socket cannot raise OnClose into a live session
        private void CloseUnrotatedMarketDepths(WebSocket webSocketPublicMarketDepths)
        {
            try
            {
                webSocketPublicMarketDepths.OnOpen -= WebSocketPublicMarketDepthsNew_OnOpen;
                webSocketPublicMarketDepths.OnClose -= WebSocketPublicMarketDepthsNew_OnClose;
                webSocketPublicMarketDepths.OnMessage -= WebSocketPublicMarketDepthsNew_OnMessage;
                webSocketPublicMarketDepths.OnError -= WebSocketPublicMarketDepthsNew_OnError;

                if (webSocketPublicMarketDepths.ReadyState == WebSocketState.Open)
                {
                    webSocketPublicMarketDepths.CloseAsync();
                }
            }
            catch (Exception error)
            {
                SendLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void CloseUnrotatedTrades(WebSocket webSocketPublicTrades)
        {
            try
            {
                webSocketPublicTrades.OnOpen -= WebSocketPublicTradesNew_OnOpen;
                webSocketPublicTrades.OnClose -= WebSocketPublicTradesNew_OnClose;
                webSocketPublicTrades.OnMessage -= WebSocketPublicTradesNew_OnMessage;
                webSocketPublicTrades.OnError -= WebSocketPublicTradesNew_OnError;

                if (webSocketPublicTrades.ReadyState == WebSocketState.Open)
                {
                    webSocketPublicTrades.CloseAsync();
                }
            }
            catch (Exception error)
            {
                SendLogMessage(error.ToString(), LogMessageType.Error);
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

                WebSocket webSocketPrivate = new WebSocket(_webSocketPrivateUrl);
                /*webSocketPrivate.SslConfiguration.EnabledSslProtocols
                = System.Security.Authentication.SslProtocols.None
                | System.Security.Authentication.SslProtocols.Tls12
                | System.Security.Authentication.SslProtocols.Tls13;*/
                webSocketPrivate.EmitOnPing = true;
                webSocketPrivate.OnOpen += WebSocketPrivate_Opened;
                webSocketPrivate.OnClose += WebSocketPrivate_Closed;
                webSocketPrivate.OnMessage += WebSocketPrivate_MessageReceived;
                webSocketPrivate.OnError += WebSocketPrivate_Error;

                lock (_lockerCheckActivateionSockets)
                {
                    _webSocketPrivate = webSocketPrivate;
                }

                webSocketPrivate.ConnectAsync();
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }
        }

        private void DeleteWebSocketConnection()
        {
            List<WebSocket> marketDepthsSnapshot = new List<WebSocket>();
            List<WebSocket> tradesSnapshot = new List<WebSocket>();
            WebSocket webSocketPrivate = null;
            int marketDepthsNulls = 0;
            int tradesNulls = 0;

            lock (_lockerCheckActivateionSockets)
            {
                for (int i = 0; i < _webSocketPublicMarketDepths.Count; i++)
                {
                    if (_webSocketPublicMarketDepths[i] != null)
                    {
                        marketDepthsSnapshot.Add(_webSocketPublicMarketDepths[i]);
                    }
                    else
                    {
                        marketDepthsNulls++;
                    }
                }

                for (int i = 0; i < _webSocketPublicTrades.Count; i++)
                {
                    if (_webSocketPublicTrades[i] != null)
                    {
                        tradesSnapshot.Add(_webSocketPublicTrades[i]);
                    }
                    else
                    {
                        tradesNulls++;
                    }
                }

                _webSocketPublicMarketDepths.Clear();
                _webSocketPublicTrades.Clear();
                webSocketPrivate = _webSocketPrivate;
                _webSocketPrivate = null;
                _socketsGeneration++;
            }

            if (marketDepthsNulls > 0)
            {
                SendLogMessage("teardown MarketDepths skipped " + marketDepthsNulls + " null sockets", LogMessageType.System);
            }

            if (tradesNulls > 0)
            {
                SendLogMessage("teardown Trades skipped " + tradesNulls + " null sockets", LogMessageType.System);
            }

            // Detach and close run outside the locker: socket callbacks there must not deadlock on it
            try
            {
                for (int i = 0; i < marketDepthsSnapshot.Count; i++)
                {
                    WebSocket webSocketPublicMarketDepthsNew = marketDepthsSnapshot[i];

                    webSocketPublicMarketDepthsNew.OnOpen -= WebSocketPublicMarketDepthsNew_OnOpen;
                    webSocketPublicMarketDepthsNew.OnClose -= WebSocketPublicMarketDepthsNew_OnClose;
                    webSocketPublicMarketDepthsNew.OnMessage -= WebSocketPublicMarketDepthsNew_OnMessage;
                    webSocketPublicMarketDepthsNew.OnError -= WebSocketPublicMarketDepthsNew_OnError;

                    if (webSocketPublicMarketDepthsNew.ReadyState == WebSocketState.Open)
                    {
                        webSocketPublicMarketDepthsNew.CloseAsync();
                    }
                }
            }
            catch (Exception error)
            {
                SendLogMessage(error.ToString(), LogMessageType.Error);
            }

            try
            {
                for (int i = 0; i < tradesSnapshot.Count; i++)
                {
                    WebSocket webSocketPublicTradesNew = tradesSnapshot[i];

                    webSocketPublicTradesNew.OnOpen -= WebSocketPublicTradesNew_OnOpen;
                    webSocketPublicTradesNew.OnClose -= WebSocketPublicTradesNew_OnClose;
                    webSocketPublicTradesNew.OnMessage -= WebSocketPublicTradesNew_OnMessage;
                    webSocketPublicTradesNew.OnError -= WebSocketPublicTradesNew_OnError;

                    if (webSocketPublicTradesNew.ReadyState == WebSocketState.Open)
                    {
                        webSocketPublicTradesNew.CloseAsync();
                    }
                }
            }
            catch (Exception error)
            {
                SendLogMessage(error.ToString(), LogMessageType.Error);
            }

            if (webSocketPrivate != null)
            {
                try
                {
                    webSocketPrivate.OnOpen -= WebSocketPrivate_Opened;
                    webSocketPrivate.OnClose -= WebSocketPrivate_Closed;
                    webSocketPrivate.OnMessage -= WebSocketPrivate_MessageReceived;
                    webSocketPrivate.OnError -= WebSocketPrivate_Error;
                    webSocketPrivate.CloseAsync();
                }
                catch (Exception error)
                {
                    SendLogMessage(error.ToString(), LogMessageType.Error);
                }
            }
        }

        #endregion

        #region  7 WebSocket events

        private void WebSocketPublicMarketDepthsNew_OnError(object sender, ErrorEventArgs e)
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

        private void WebSocketPublicMarketDepthsNew_OnMessage(object sender, MessageEventArgs e)
        {
            try
            {
                if (ServerStatus == ServerConnectStatus.Disconnect
                    || e?.Data == null
                    || string.IsNullOrEmpty(e.Data))
                {
                    return;
                }

                if (FIFOListWebSocketPublicMarketDepthsMessage == null)
                {
                    return;
                }

                if (e.Data.Contains("pong"))
                { // pong message
                    return;
                }

                if (e.Data.Contains("hb"))
                { // heartbeating
                    return;
                }

                FIFOListWebSocketPublicMarketDepthsMessage?.Enqueue(e.Data);
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }
        }

        private void WebSocketPublicMarketDepthsNew_OnClose(object sender, CloseEventArgs e)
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

        private void WebSocketPublicMarketDepthsNew_OnOpen(object sender, EventArgs e)
        {
            try
            {
                CheckActivationSockets();

                SendLogMessage("WebSocket public MarketDepths Bitfinex open.", LogMessageType.System);
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }
        }

        private void WebSocketPublicTradesNew_OnError(object sender, ErrorEventArgs e)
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

        private void WebSocketPublicTradesNew_OnMessage(object sender, MessageEventArgs e)
        {
            try
            {
                if (ServerStatus == ServerConnectStatus.Disconnect
                    || e?.Data == null
                    || string.IsNullOrEmpty(e.Data))
                {
                    return;
                }

                if (FIFOListWebSocketPublicTradesMessage == null)
                {
                    return;
                }

                if (e.Data.Contains("pong"))
                { // pong message
                    return;
                }

                if (e.Data.Contains("hb"))
                { // heartbeating
                    return;
                }

                FIFOListWebSocketPublicTradesMessage?.Enqueue(e.Data);
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }
        }

        private void WebSocketPublicTradesNew_OnClose(object sender, CloseEventArgs e)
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

        private void WebSocketPublicTradesNew_OnOpen(object sender, EventArgs e)
        {
            try
            {
                CheckActivationSockets();

                SendLogMessage("WebSocket public Trades Bitfinex open.", LogMessageType.System);
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }
        }

        private void WebSocketPrivate_Opened(object sender, EventArgs e)
        {
            _privateFrameBufferedLogged = false;
            _privateAuthBufferedLogged = false;
            try
            {
                GenerateAuthenticate();
                CheckActivationSockets();

                SendLogMessage("Connection to private data is Open", LogMessageType.System);
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }
        }

        private void WebSocketPrivate_Closed(object sender, CloseEventArgs e)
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

        private void WebSocketPrivate_MessageReceived(object sender, MessageEventArgs e)
        {
            try
            {
                // Статус-гейт убран: auth-ответ и chan-0 снапшоты приходят до флипа ServerStatus
                // и терялись. Кадры окна до активации буферизуются очередью; рост ограничен
                // периодом до ближайшего реконнекта/Dispose, роутер читает по FIFO после флипа,
                // Connect() пересоздаёт очередь
                if (e?.Data == null
                    || string.IsNullOrEmpty(e?.Data))
                {
                    return;
                }

                if (FIFOListWebSocketPrivateMessage == null)
                {
                    return;
                }

                if (e.Data.Contains("pong"))
                { // pong message
                    return;
                }

                if (e.Data.Contains("hb"))
                { // heartbeating
                    return;
                }

                if (ServerStatus == ServerConnectStatus.Disconnect)
                {
                    LogPrivateFrameBufferedBeforeActivation(e.Data);
                }

                FIFOListWebSocketPrivateMessage?.Enqueue(e.Data);
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }
        }

        private bool _privateFrameBufferedLogged;
        private bool _privateAuthBufferedLogged;

        // Фиксированные сообщения, payload не логируется: в кадре могут быть ключи и номера портфелей
        private void LogPrivateFrameBufferedBeforeActivation(string data)
        {
            // Сбой логирования поглощается: helper вызывается из WS-callback приёма, выпущенное
            // исключение (бьющий или неподписанный LogMessageEvent) убило бы receive-луп
            // WebSocketOsEngine и кадр; флаг ставим только после успеха, чтобы неудачная попытка
            // не глушила buffered-строки всей сессии
            try
            {
                if (data.IndexOf("\"event\":\"auth\"", StringComparison.Ordinal) >= 0)
                {
                    if (_privateAuthBufferedLogged)
                    {
                        return;
                    }
                    SendLogMessage("WebSocket private authentication received before sockets activation. Buffered.", LogMessageType.System);
                    _privateAuthBufferedLogged = true;
                }
                else if (!_privateFrameBufferedLogged)
                {
                    SendLogMessage("WebSocket private frame buffered before sockets activation.", LogMessageType.System);
                    _privateFrameBufferedLogged = true;
                }
            }
            catch (Exception)
            {
                // Молча: логгер здесь — сам источник отказа, логировать отказ им же нельзя
            }
        }

        private void GenerateAuthenticate()
        {
            try
            {
                string nonce = (DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()).ToString();
                string authPayload = "AUTH" + nonce;
                string authSig;

                using (var hmac = new HMACSHA384(Encoding.UTF8.GetBytes(_secretKey)))
                {
                    byte[] hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(authPayload));
                    authSig = BitConverter.ToString(hash).Replace("-", "").ToLower();
                }

                var payload = new
                {
                    @event = "auth",
                    apiKey = _publicKey,
                    authSig,
                    authNonce = nonce,
                    authPayload
                };

                string authJson = JsonConvert.SerializeObject(payload);
                _webSocketPrivate.SendAsync(authJson);
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }
        }

        private void CheckActivationSockets()
        {
            bool disconnectRequired = false;
            bool connectFlipped = false;
            bool socketsActivated = false;
            Exception handlerError = null;

            // Verdict only under the locker; events, Disconnect and logging run outside it
            lock (_lockerCheckActivateionSockets)
            {
                try
                {
                    disconnectRequired = _webSocketPrivate == null
                        || _webSocketPrivate?.ReadyState != WebSocketState.Open;

                    if (!disconnectRequired && _webSocketPublicMarketDepths.Count == 0)
                    {
                        disconnectRequired = true;
                    }

                    if (!disconnectRequired
                        && (_webSocketPublicMarketDepths[0] == null
                        || _webSocketPublicMarketDepths[0]?.ReadyState != WebSocketState.Open))
                    {
                        disconnectRequired = true;
                    }

                    if (!disconnectRequired && _webSocketPublicTrades.Count == 0)
                    {
                        disconnectRequired = true;
                    }

                    if (!disconnectRequired
                        && (_webSocketPublicTrades[0] == null
                        || _webSocketPublicTrades[0]?.ReadyState != WebSocketState.Open))
                    {
                        disconnectRequired = true;
                    }

                    if (!disconnectRequired)
                    {
                        if (ServerStatus != ServerConnectStatus.Connect)
                        {
                            ServerStatus = ServerConnectStatus.Connect;
                            connectFlipped = true;
                        }

                        socketsActivated = true;
                    }
                }
                catch (Exception exception)
                {
                    handlerError = exception;
                }
            }

            if (handlerError != null)
            {
                SendLogMessage(handlerError.ToString(), LogMessageType.Error);
                return;
            }

            if (disconnectRequired)
            {
                Disconnect();
            }

            if (connectFlipped)
            {
                ConnectEvent?.Invoke();
            }

            if (socketsActivated)
            {
                SendLogMessage("All sockets activated.", LogMessageType.System);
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
                    Thread.Sleep(20000);

                    if (ServerStatus == ServerConnectStatus.Disconnect)
                    {
                        continue;
                    }

                    WebSocket[] marketDepthsSnapshot = GetMarketDepthsSnapshot();
                    WebSocket[] tradesSnapshot = GetTradesSnapshot();

                    for (int i = 0; i < marketDepthsSnapshot.Length; i++)
                    {
                        WebSocket webSocketPublicMarketDepths = marketDepthsSnapshot[i];
                        if (webSocketPublicMarketDepths.ReadyState == WebSocketState.Open)
                        {
                            webSocketPublicMarketDepths.SendAsync("{\"event\":\"ping\", \"cid\":1204}");
                        }
                        else
                        {
                            Disconnect();
                        }
                    }

                    for (int i = 0; i < tradesSnapshot.Length; i++)
                    {
                        WebSocket webSocketPublicTrades = tradesSnapshot[i];
                        if (webSocketPublicTrades.ReadyState == WebSocketState.Open)
                        {
                            webSocketPublicTrades.SendAsync("{\"event\":\"ping\", \"cid\":1254}");
                        }
                        else
                        {
                            Disconnect();
                        }
                    }

                    WebSocket webSocketPrivate = _webSocketPrivate;

                    if (webSocketPrivate != null
                        && (webSocketPrivate.ReadyState == WebSocketState.Open
                    || webSocketPrivate.ReadyState == WebSocketState.Connecting))
                    {
                        webSocketPrivate.SendAsync("{\"event\":\"ping\", \"cid\":1274}");
                    }
                    else
                    {
                        Disconnect();
                    }
                }
                catch (Exception error)
                {
                    SendLogMessage(error.ToString(), LogMessageType.Error);
                }
            }
        }

        #endregion

        #region  9  WebSocket security subscribe

        private List<string> _subscribedSecurities = new List<string>();

        private RateGate _rateGateSubscribed = new RateGate(1, TimeSpan.FromMilliseconds(2500));

        public void Subscribe(Security security)
        {
            try
            {
                _rateGateSubscribed.WaitToProceed();

                CreateSubscribeMessageWebSocket(security);
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }
        }

        private void CreateSubscribeMessageWebSocket(Security security)
        {
            try
            {
                if (ServerStatus == ServerConnectStatus.Disconnect)
                {
                    return;
                }

                WebSocket webSocketPublicMarketDepths = null;
                WebSocket webSocketPublicTrades = null;
                bool rotateNow = false;
                bool socketMissing = false;
                bool socketNotOpen = false;
                int socketsGeneration = 0;

                // Dedup, socket gate and record run under the locker so a concurrent teardown cannot slip between them
                lock (_lockerCheckActivateionSockets)
                {
                    bool alreadySubscribed = false;

                    for (int i = 0; i < _subscribedSecurities.Count; i++)
                    {
                        if (_subscribedSecurities[i].Equals(security.Name))
                        {
                            alreadySubscribed = true;
                            break;
                        }
                    }

                    if (alreadySubscribed
                        || _webSocketPublicMarketDepths.Count == 0
                        || _webSocketPublicTrades.Count == 0)
                    {
                        return;
                    }

                    webSocketPublicMarketDepths = _webSocketPublicMarketDepths[_webSocketPublicMarketDepths.Count - 1];
                    webSocketPublicTrades = _webSocketPublicTrades[_webSocketPublicTrades.Count - 1];

                    if (webSocketPublicMarketDepths == null
                        || webSocketPublicTrades == null)
                    {
                        socketMissing = true;
                    }
                    else if (webSocketPublicMarketDepths.ReadyState != WebSocketState.Open
                        || webSocketPublicTrades.ReadyState != WebSocketState.Open)
                    {
                        socketNotOpen = true;
                    }
                    else
                    {
                        // The dedup gate never retries a recorded name, so record it only when both public sockets are present.
                        _subscribedSecurities.Add(security.Name);
                        rotateNow = _subscribedSecurities.Count % 15 == 0;
                        socketsGeneration = _socketsGeneration;
                    }
                }

                if (socketMissing)
                {
                    SendLogMessage("CreateSubscribeMessageWebSocket: public socket missing. subscribe skipped, no public socket", LogMessageType.Warning);
                    return;
                }

                if (socketNotOpen)
                {
                    SendLogMessage($"CreateSubscribeMessageWebSocket: public socket not open, subscribe skipped for {security.Name}. MD ready={webSocketPublicMarketDepths.ReadyState} TR ready={webSocketPublicTrades.ReadyState}", LogMessageType.Warning);
                    return;
                }

                if (rotateNow)
                {
                    // creating a new socket
                    WebSocket newSocketMarketDepths = CreateNewPublicMarketDepthsSocket();
                    WebSocket newSocketTrades = CreateNewPublicTradesSocket();

                    if (newSocketMarketDepths == null
                        || newSocketTrades == null)
                    {
                        // A discarded socket may already be connecting; detach handlers so it emits no server signals.
                        if (newSocketMarketDepths != null)
                        {
                            newSocketMarketDepths.OnOpen -= WebSocketPublicMarketDepthsNew_OnOpen;
                            newSocketMarketDepths.OnClose -= WebSocketPublicMarketDepthsNew_OnClose;
                            newSocketMarketDepths.OnError -= WebSocketPublicMarketDepthsNew_OnError;
                            newSocketMarketDepths.CloseAsync();
                        }

                        if (newSocketTrades != null)
                        {
                            newSocketTrades.OnOpen -= WebSocketPublicTradesNew_OnOpen;
                            newSocketTrades.OnClose -= WebSocketPublicTradesNew_OnClose;
                            newSocketTrades.OnError -= WebSocketPublicTradesNew_OnError;
                            newSocketTrades.CloseAsync();
                        }

                        SendLogMessage("CreateSubscribeMessageWebSocket: socket rotation skipped, new public socket is null. Sending continues on current sockets", LogMessageType.Warning);

                        // Rotation is all-or-nothing: close the survivor instead of leaking it open with attached handlers
                        if (newSocketMarketDepths != null)
                        {
                            CloseUnrotatedMarketDepths(newSocketMarketDepths);
                        }

                        if (newSocketTrades != null)
                        {
                            CloseUnrotatedTrades(newSocketTrades);
                        }
                    }
                    else
                    {
                        DateTime timeEndMarketDepths = DateTime.Now.AddSeconds(10);
                        while (newSocketMarketDepths.ReadyState != WebSocketState.Open)
                        {
                            Thread.Sleep(500);

                            if (timeEndMarketDepths < DateTime.Now)
                            {
                                break;
                            }
                        }

                        DateTime timeEndTrades = DateTime.Now.AddSeconds(10);
                        while (newSocketTrades.ReadyState != WebSocketState.Open)
                        {
                            Thread.Sleep(500);

                            if (timeEndTrades < DateTime.Now)
                            {
                                break;
                            }
                        }

                        bool rotationAccepted = false;

                        if (newSocketMarketDepths.ReadyState == WebSocketState.Open
                            && newSocketTrades.ReadyState == WebSocketState.Open)
                        {
                            lock (_lockerCheckActivateionSockets)
                            {
                                if (ServerStatus != ServerConnectStatus.Disconnect
                                    && _socketsGeneration == socketsGeneration)
                                {
                                    _webSocketPublicMarketDepths.Add(newSocketMarketDepths);
                                    _webSocketPublicTrades.Add(newSocketTrades);
                                    webSocketPublicMarketDepths = newSocketMarketDepths;
                                    webSocketPublicTrades = newSocketTrades;
                                    rotationAccepted = true;
                                }
                            }
                        }

                        if (!rotationAccepted)
                        {
                            // Re-adding after teardown would resurrect sockets in the cleared lists
                            if (newSocketMarketDepths != null)
                            {
                                CloseUnrotatedMarketDepths(newSocketMarketDepths);
                            }

                            if (newSocketTrades != null)
                            {
                                CloseUnrotatedTrades(newSocketTrades);
                            }
                        }
                    }
                }

                if (webSocketPublicMarketDepths != null
                    && webSocketPublicTrades != null)
                {
                    webSocketPublicMarketDepths.SendAsync($"{{\"event\":\"subscribe\",\"channel\":\"book\",\"symbol\":\"{security.Name}\",\"prec\":\"P0\",\"freq\":\"F0\",\"len\":\"25\"}}");
                    webSocketPublicTrades.SendAsync($"{{\"event\":\"subscribe\",\"channel\":\"trades\",\"symbol\":\"{security.Name}\"}}");
                }
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }
        }

        private void UnsubscribeFromAllChannels()
        {
            try
            {
                if (ServerStatus == ServerConnectStatus.Disconnect)
                {
                    return;
                }

                WebSocket[] marketDepthsSnapshot = GetMarketDepthsSnapshot();
                WebSocket[] tradesSnapshot = GetTradesSnapshot();

                for (int i = 0; i < marketDepthsSnapshot.Length; i++)
                {
                    WebSocket webSocketPublicMarketDepths = marketDepthsSnapshot[i];

                    if (webSocketPublicMarketDepths.ReadyState == WebSocketState.Open)
                    {
                        List<int> depthChanIds;

                        lock (_channelDictionariesLocker)
                        {
                            depthChanIds = new List<int>(_depthDictionary.Keys);

                            _depthDictionary.Clear();
                        }

                        // Send outside the lock: its sync throw raises OnError -> SendLogMessage on the holding thread
                        // (WebSocketOsEngine.cs :223); UI-marshalling log subscribers (Log.cs :1360) then deadlock
                        // against AServer.Delete() waiting on the same locker
                        for (int k = 0; k < depthChanIds.Count; k++)
                        {
                            string message = "{\"event\":\"unsubscribe\",\"chanId\":" + depthChanIds[k] + "}";

                            webSocketPublicMarketDepths.SendAsync(message);
                        }
                    }
                }

                for (int i = 0; i < tradesSnapshot.Length; i++)
                {
                    WebSocket webSocketPublicTrades = tradesSnapshot[i];

                    if (webSocketPublicTrades.ReadyState == WebSocketState.Open)
                    {
                        List<int> tradeChanIds;

                        lock (_channelDictionariesLocker)
                        {
                            tradeChanIds = new List<int>(_tradeDictionary.Keys);

                            _tradeDictionary.Clear();
                        }

                        // Send outside the lock, see depth block above
                        for (int j = 0; j < tradeChanIds.Count; j++)
                        {
                            string message = "{\"event\":\"unsubscribe\",\"chanId\":" + tradeChanIds[j] + "}";

                            webSocketPublicTrades.SendAsync(message);
                        }
                    }
                }

                SendLogMessage("All subscriptions have been successfully removed", LogMessageType.System);
            }
            catch (Exception exception)
            {
                SendLogMessage("Error unsubscribing from channels:" + exception.ToString(), LogMessageType.Error);
            }
        }

        #endregion

        #region  10 WebSocket parsing the messages

        public event Action<Trade> NewTradesEvent;

        public event Action<MyTrade> MyTradeEvent;

        public event Action<Order> MyOrderEvent;

        private int _currentChannelIdDepth;

        private int _channelIdTrade;

        // chanId->symbol dictionaries: written by WS reader threads; Dispose (UnsubscribeFromAllChannels) clears them from AServer daemon, UI or MCP thread (AServer.Delete)
        private readonly object _channelDictionariesLocker = new object();

        private Dictionary<int, string> _tradeDictionary = new Dictionary<int, string>();

        private Dictionary<int, string> _depthDictionary = new Dictionary<int, string>();

        private void PublicMessageMarketDepthsReader()
        {
            while (true)
            {
                try
                {
                    if (ServerStatus == ServerConnectStatus.Disconnect)
                    {
                        Thread.Sleep(2000);
                        continue;
                    }

                    if (FIFOListWebSocketPublicMarketDepthsMessage.IsEmpty)
                    {
                        Thread.Sleep(1);
                        continue;
                    }

                    FIFOListWebSocketPublicMarketDepthsMessage.TryDequeue(out string message);

                    if (message == null)
                    {
                        continue;
                    }

                    if (message.Contains("book"))
                    {
                        BitfinexSubscriptionResponse responseDepth = JsonConvert.DeserializeObject<BitfinexSubscriptionResponse>(message);

                        int key = Convert.ToInt32(responseDepth.ChanId);

                        lock (_channelDictionariesLocker)
                        {
                            if (!_depthDictionary.ContainsKey(key))
                            {
                                _depthDictionary.Add(key, responseDepth.Symbol);
                                _currentChannelIdDepth = key;
                            }
                        }
                    }

                    if (message.Contains("[["))
                    {
                        List<object> root = JsonConvert.DeserializeObject<List<object>>(message);

                        int channelId = Convert.ToInt32(root[0]);

                        if (root == null || root.Count < 2)
                        {
                            SendLogMessage("Incorrect message format: insufficient elements.", LogMessageType.Error);

                            return;
                        }

                        if (channelId == _currentChannelIdDepth)
                        {
                            SnapshotDepth(message);
                        }
                    }

                    if (!message.Contains("[[")
                        && !message.Contains("ws")
                        && !message.Contains("event"))
                    {
                        UpdateDepth(message);
                    }
                }
                catch (Exception exception)
                {
                    Thread.Sleep(5000);
                    SendLogMessage(exception.ToString(), LogMessageType.Error);
                }
            }
        }

        private void PublicMessageTradesReader()
        {
            while (true)
            {
                try
                {
                    if (ServerStatus == ServerConnectStatus.Disconnect)
                    {
                        Thread.Sleep(2000);
                        continue;
                    }

                    if (FIFOListWebSocketPublicTradesMessage.IsEmpty)
                    {
                        Thread.Sleep(1);
                        continue;
                    }

                    FIFOListWebSocketPublicTradesMessage.TryDequeue(out string message);

                    if (message == null)
                    {
                        continue;
                    }

                    if (message.Contains("trades"))
                    {
                        BitfinexSubscriptionResponse responseTrade = JsonConvert.DeserializeObject<BitfinexSubscriptionResponse>(message);

                        int key = Convert.ToInt32(responseTrade.ChanId);

                        lock (_channelDictionariesLocker)
                        {
                            if (!_tradeDictionary.ContainsKey(key))
                            {
                                _tradeDictionary.Add(key, responseTrade.Symbol);
                                _channelIdTrade = key;
                            }
                        }
                    }

                    // Snapshot frame [chanId,[[...]]] arrives on every subscribe/resubscribe.
                    // It is logged and dropped here: it must not reach UpdateTrade below.
                    // Own try-catch so a malformed frame cannot trigger the reader-level
                    // 5-second sleep in the outer catch. Guard before any element access.
                    if (message.Contains("[["))
                    {
                        try
                        {
                            List<object> root = JsonConvert.DeserializeObject<List<object>>(message);

                            System.Collections.IList snapshot = root != null && root.Count >= 2
                                ? root[1] as System.Collections.IList
                                : null;

                            if (snapshot != null)
                            {
                                SendLogMessage("Trades snapshot on channel " + Convert.ToInt32(root[0])
                                    + ": " + snapshot.Count + " trades. Not replayed", LogMessageType.System);

                                continue;
                            }
                        }
                        catch (Exception exception)
                        {
                            SendLogMessage("Trades snapshot parse failed: " + exception.Message, LogMessageType.Error);
                        }
                    }

                    // Live updates (te/tu) only. Snapshot replay is a deliberate rejection:
                    // NewTradesEvent is a forward-only live tape, history is loaded via
                    // GetTickDataToSecurity. Re-subscription after reconnect is on the
                    // consumer (NeedToReconnectEvent), the connector keeps no channel state.
                    if (message.Contains("te")
                        && _channelIdTrade != 0
                        && !message.Contains("event"))
                    {
                        UpdateTrade(message);
                    }
                }
                catch (Exception exception)
                {
                    Thread.Sleep(5000);
                    SendLogMessage(exception.ToString(), LogMessageType.Error);
                }
            }
        }

        private void PrivateMessageReader()
        {
            while (true)
            {
                try
                {
                    if (ServerStatus == ServerConnectStatus.Disconnect)
                    {
                        Thread.Sleep(2000);
                        continue;
                    }

                    if (FIFOListWebSocketPrivateMessage.IsEmpty)
                    {
                        Thread.Sleep(1);
                        continue;
                    }

                    FIFOListWebSocketPrivateMessage.TryDequeue(out string message);

                    if (message == null)
                    {
                        continue;
                    }

                    if (message.Contains("\"event\":\"info\""))
                    {
                        SendLogMessage("WebSocket private opened", LogMessageType.System);
                    }

                    if (message.Contains("\"event\":\"auth\""))
                    {
                        BitfinexAuthResponseWebSocket authResponse = JsonConvert.DeserializeObject<BitfinexAuthResponseWebSocket>(message);

                        if (authResponse.Status == "OK")
                        {
                            SendLogMessage("WebSocket authentication successful", LogMessageType.System);
                        }
                        else
                        {
                            ServerStatus = ServerConnectStatus.Disconnect;
                            DisconnectEvent?.Invoke();
                            SendLogMessage($"WebSocket authentication error: Invalid public or secret key: {authResponse.Msg}", LogMessageType.Error);
                        }
                    }
                    else if (message.StartsWith("[0,\"tu\",["))
                    {
                        UpdateMyTrade(message);
                    }
                    else if (message.StartsWith("[0,\"on\",[") || message.StartsWith("[0,\"oc\",[") || message.StartsWith("[0,\"ou\",["))
                    {
                        UpdateOrder(message);
                    }
                    else if (message.StartsWith("[0,\"wu\",["))
                    {
                        UpdatePortfolio(message);
                    }
                    else if (message.StartsWith("[0,\"ws\",["))
                    {
                        UpdatePortfolioSnapshot(message);
                    }
                }
                catch (Exception exception)
                {
                    Thread.Sleep(5000);
                    SendLogMessage(exception.ToString(), LogMessageType.Error);
                }
            }
        }

        private DateTime _lastTimeMd = DateTime.MinValue;

        public event Action<MarketDepth> MarketDepthEvent;

        private List<MarketDepth> _marketDepths = new List<MarketDepth>();

        private void SnapshotDepth(string message)
        {
            try
            {
                if (string.IsNullOrEmpty(message))
                {
                    SendLogMessage("SnapshotDept> Received empty message", LogMessageType.Error);
                    return;
                }

                List<object> root = JsonConvert.DeserializeObject<List<object>>(message);

                if (root == null || root.Count < 2)
                {
                    SendLogMessage("SnapshotDept> Invalid root structure", LogMessageType.Error);

                    return;
                }

                int channelId = Convert.ToInt32(root[0]);

                string securityName = GetSymbolByKeyInDepth(channelId);

                List<List<object>> snapshot = JsonConvert.DeserializeObject<List<List<object>>>(root[1].ToString());

                if (snapshot == null || snapshot.Count == 0)
                {
                    SendLogMessage("Snapshot data is empty", LogMessageType.Error);

                    return;
                }

                if (_marketDepths == null)
                {
                    _marketDepths = new List<MarketDepth>();
                }

                MarketDepth needDepth = _marketDepths.Find(depth =>
                    depth.SecurityNameCode == securityName);

                if (needDepth == null)
                {
                    needDepth = new MarketDepth();

                    needDepth.SecurityNameCode = securityName;
                    _marketDepths.Add(needDepth);
                }

                List<MarketDepthLevel> asks = new List<MarketDepthLevel>();
                List<MarketDepthLevel> bids = new List<MarketDepthLevel>();

                for (int i = 0; i < snapshot.Count; i++)
                {
                    List<object> value = snapshot[i];

                    decimal amount = Convert.ToDecimal(value[2]);

                    if (amount > 0)
                    {
                        bids.Add(new MarketDepthLevel()
                        {
                            Bid = Convert.ToDouble(value[2]),
                            Price = Convert.ToDouble(value[0]),
                        });
                    }
                    else
                    {
                        asks.Add(new MarketDepthLevel()
                        {
                            Ask = Math.Abs(Convert.ToDouble(value[2])),
                            Price = Convert.ToDouble(value[0]),
                        });
                    }
                }

                needDepth.Asks = asks;
                needDepth.Bids = bids;
                needDepth.Time = ServerTime;

                if (needDepth.Time < _lastTimeMd)
                {
                    needDepth.Time = _lastTimeMd;
                }
                else if (needDepth.Time == _lastTimeMd)
                {
                    _lastTimeMd = DateTime.FromBinary(_lastTimeMd.Ticks + 1);

                    needDepth.Time = _lastTimeMd;
                }
                _lastTimeMd = needDepth.Time;

                if (MarketDepthEvent != null)
                {
                    MarketDepthEvent(needDepth.GetCopy());
                }
            }
            catch (Exception error)
            {
                SendLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void UpdateDepth(string message)
        {
            try
            {
                if (string.IsNullOrEmpty(message))
                {
                    SendLogMessage("UpdateDepth> Received empty message", LogMessageType.Error);
                    return;
                }

                List<object> root = JsonConvert.DeserializeObject<List<object>>(message);

                if (root == null || root.Count < 2)
                {
                    SendLogMessage("UpdateDepth> Invalid root structure", LogMessageType.Error);
                    return;
                }

                List<object> update = root[1] == null
                    ? null
                    : JsonConvert.DeserializeObject<List<object>>(root[1].ToString());

                // Bitfinex sends [chanId,[]] as the initial book snapshot of a symbol whose book is
                // empty (thin pairs, caught live: [157041,[]] on tCH100:UST). Zero book entries is
                // not malformed data: docs list BOOK_ENTRIES as an array of currently active entries.
                // Nothing to apply -> skip quietly, keep it out of the server error log.
                if (update != null && update.Count == 0)
                {
                    SendLogMessage("UpdateDepth> Empty book snapshot. Symbol: "
                        + GetSymbolByKeyInDepth(Convert.ToInt32(root[0])) + ", Channel: " + root[0], LogMessageType.System);

                    return;
                }

                if (update == null || update.Count < 3)
                {
                    string raw = message.Length > 200 ? message.Substring(0, 200) : message;

                    SendLogMessage("UpdateDepth> Invalid update data. Frame: " + raw, LogMessageType.Error);

                    return;
                }

                int channelId = Convert.ToInt32(root[0]);
                string securityName = GetSymbolByKeyInDepth(channelId);

                if (_marketDepths == null)
                {
                    return;
                }

                MarketDepth needDepth = _marketDepths.Find(depth =>
                      depth.SecurityNameCode == securityName);

                if (needDepth == null)
                {
                    return;
                }

                double price = Convert.ToDouble(update[0]);
                // count is Int per v2 docs (live run: boxed Int64) — culture-safe as-is
                double count = (update[1]).ToString().ToDouble();
                double amount = Convert.ToDouble(update[2]);

                needDepth.Time = ServerTime;

                if (needDepth.Time < _lastTimeMd)
                {
                    needDepth.Time = _lastTimeMd;
                }
                else if (needDepth.Time == _lastTimeMd)
                {
                    _lastTimeMd = DateTime.FromBinary(_lastTimeMd.Ticks + 1);

                    needDepth.Time = _lastTimeMd;
                }

                _lastTimeMd = needDepth.Time;

                if (count == 0)
                {
                    if (amount < 0)
                    {
                        needDepth.Asks.Remove(needDepth.Asks.Find(level => level.Price == price));
                    }
                    if (amount > 0)
                    {
                        needDepth.Bids.Remove(needDepth.Bids.Find(level => level.Price == price));
                    }
                    return;
                }
                else if (amount > 0)
                {
                    MarketDepthLevel needLevel = needDepth.Bids.Find(bid => bid.Price == price);

                    if (needLevel == null)
                    {
                        needDepth.Bids.Add(new MarketDepthLevel()
                        {
                            Bid = amount,

                            Price = price
                        });

                        needDepth.Bids.Sort((level, depthLevel) => level.Price > depthLevel.Price ? -1 : level.Price < depthLevel.Price ? 1 : 0);
                    }
                    else
                    {
                        needLevel.Bid = amount;
                    }
                }
                else if (amount < 0)
                {
                    MarketDepthLevel needLevel = needDepth.Asks.Find(ask => ask.Price == price);

                    if (needLevel == null)
                    {
                        needDepth.Asks.Add(new MarketDepthLevel()
                        {
                            Ask = Math.Abs(amount),

                            Price = price
                        });

                        needDepth.Asks.Sort((level, depthLevel) => level.Price > depthLevel.Price ? 1 : level.Price < depthLevel.Price ? -1 : 0);
                    }
                    else
                    {
                        needLevel.Ask = Math.Abs(amount);
                    }
                }

                if (needDepth.Asks.Count < 2 ||
                    needDepth.Bids.Count < 2)
                {
                    return;
                }

                if (needDepth.Asks[0].Price > needDepth.Asks[1].Price)
                {
                    needDepth.Asks.RemoveAt(0);
                }

                if (needDepth.Bids[0].Price < needDepth.Bids[1].Price)
                {
                    needDepth.Asks.RemoveAt(0);
                }

                if (needDepth.Asks[0].Price < needDepth.Bids[0].Price)
                {
                    if (needDepth.Asks[0].Price < needDepth.Bids[1].Price)
                    {
                        needDepth.Asks.Remove(needDepth.Asks[0]);
                    }
                    else if (needDepth.Bids[0].Price > needDepth.Asks[1].Price)
                    {
                        needDepth.Bids.Remove(needDepth.Bids[0]);
                    }
                }

                if (MarketDepthEvent != null)
                {
                    MarketDepthEvent(needDepth.GetCopy());
                }
            }
            catch (Exception error)
            {
                SendLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void UpdateTrade(string message)
        {
            // tu (trade updated) comes for the same trade as te with identical id and payload (Bitfinex WS v2):
            // only te is routed in PublicMessageTradesReader, otherwise NewTradesEvent fires twice per trade.

            try
            {
                List<object> root = JsonConvert.DeserializeObject<List<object>>(message);

                if (root == null || root.Count < 3 || root[2] == null)
                {
                    SendLogMessage("UpdateTrade> Root json empty or too short", LogMessageType.Error);
                    return;
                }

                List<object> tradeData = JsonConvert.DeserializeObject<List<object>>(root[2].ToString());

                int channelId = Convert.ToInt32(root[0]);

                if (tradeData == null || tradeData.Count < 4)
                {
                    SendLogMessage("UpdateTrade> Trade payload json empty or too short", LogMessageType.Error);
                    return;
                }

                // Рабочий гейт формы кадра: выше стоящие проверки намеренно не исправлены
                // (линия BUG-0501); без них null/короткий массив дали бы молчаливый нулевой
                // трейд, т.к. Convert.ToDecimal(null)=0. Текст Error — штатный.
                if (tradeData == null || tradeData.Count < 4 || tradeData[2] == null || tradeData[3] == null)
                {
                    SendLogMessage("UpdateTrade> Trade payload fields are null", LogMessageType.Error);
                    return;
                }

                Trade newTrade = new Trade();

                newTrade.SecurityNameCode = GetSymbolByKeyInTrades(channelId);
                newTrade.Id = tradeData[0].ToString();
                // BUG-0498: число берём из boxed-значения напрямую. ToString() текущей культуры
                // на comma-culture даёт «4,12E-05» для |Double|<1e-4, а ToDecimal()->ToDouble()
                // парсит экспоненту только по InvariantCulture и молча возвращает 0.
                newTrade.Price = Convert.ToDecimal(tradeData[3]);

                decimal volume = Convert.ToDecimal(tradeData[2]);

                // BUG-0500: сторона по знаку сырого AMOUNT (Bitfinex WS v2: AMOUNT<0 = продан).
                // Ранее Math.Abs стирал знак до ветки Side, и все тейды становились Buy.
                newTrade.Side = volume < 0 ? Side.Sell : Side.Buy;
                newTrade.Volume = Math.Abs(volume);
                newTrade.Time = TimeManager.GetDateTimeFromTimeStamp(Convert.ToInt64(tradeData[1]));

                // BUG-0498: пыльные трейды (<1e-4) раньше терялись в нуль; строка подтверждает
                // работу парсинга на живом потоке
                if (newTrade.Volume > 0 && newTrade.Volume < 0.0001m)
                {
                    SendLogMessage("UpdateTrade> Dust Trade Parsed. Sec: " + newTrade.SecurityNameCode
                        + " Volume: " + newTrade.Volume, LogMessageType.System);
                }

                NewTradesEvent?.Invoke(newTrade);
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }
        }

        private void UpdateMyTrade(string message)
        {
            try
            {
                List<object> tradyList = JsonConvert.DeserializeObject<List<object>>(message);

                if (tradyList == null || tradyList.Count < 3)
                {
                    return;
                }

                string tradeDataJson = tradyList[2]?.ToString();

                if (string.IsNullOrEmpty(tradeDataJson))
                {
                    return;
                }
                List<object> tradeData = JsonConvert.DeserializeObject<List<object>>(tradeDataJson);

                if (tradeData == null || tradeData.Count < 11)
                {
                    SendLogMessage("UpdateMyTrade> Trade payload json is null", LogMessageType.Error);
                    return;
                }

                MyTrade myTrade = new MyTrade();

                myTrade.Time = TimeManager.GetDateTimeFromTimeStamp(Convert.ToInt64(tradeData[2]));
                myTrade.SecurityNameCode = Convert.ToString(tradeData[1]);
                myTrade.NumberOrderParent = (tradeData[3]).ToString();
                myTrade.Price = Convert.ToDecimal(tradeData[7]);
                myTrade.NumberTrade = (tradeData[0]).ToString();
                decimal volume = Convert.ToDecimal(tradeData[4]);
                myTrade.Side = volume > 0 ? Side.Buy : Side.Sell;

                if (volume < 0)
                {
                    volume = Math.Abs(volume);
                }

                string commissionSecName = tradeData[10].ToString();

                if (myTrade.SecurityNameCode.StartsWith("t" + commissionSecName))
                {
                    myTrade.Volume = volume + Convert.ToDecimal(tradeData[9]);
                }
                else
                {
                    myTrade.Volume = volume;
                }

                MyTradeEvent?.Invoke(myTrade);

                SendLogMessage(myTrade.ToString(), LogMessageType.Trade);
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }
        }

        private void UpdateOrder(string message)
        {
            try
            {
                List<object> rootArray = JsonConvert.DeserializeObject<List<object>>(message);

                if (rootArray == null || rootArray.Count < 3)
                {
                    SendLogMessage("UpdateOrder> Root json is null", LogMessageType.Error);
                    return;
                }

                List<object> orderDataList = JsonConvert.DeserializeObject<List<object>>(rootArray[2].ToString());

                if (orderDataList == null || orderDataList.Count < 17)
                {
                    SendLogMessage("UpdateOrder> Order payload json is null", LogMessageType.Error);
                    return;
                }

                Order updateOrder = new Order();

                updateOrder.SecurityNameCode = (orderDataList[3]).ToString();
                updateOrder.TimeCreate = TimeManager.GetDateTimeFromTimeStamp(Convert.ToInt64(orderDataList[4]));
                updateOrder.TimeCallBack = TimeManager.GetDateTimeFromTimeStamp(Convert.ToInt64(orderDataList[5]));

                try
                {
                    updateOrder.NumberUser = Convert.ToInt32(orderDataList[2]);
                }
                catch (Exception error)
                {
                    SendLogMessage(error.ToString(), LogMessageType.Error);
                }

                updateOrder.NumberMarket = (orderDataList[0]).ToString();
                updateOrder.Side = Convert.ToDecimal(orderDataList[7]) > 0 ? Side.Buy : Side.Sell;
                updateOrder.State = GetOrderState((orderDataList[13]).ToString());

                string typeOrder = (orderDataList[8]).ToString();

                if (typeOrder == "EXCHANGE LIMIT")
                {
                    updateOrder.TypeOrder = OrderPriceType.Limit;
                }

                else
                {
                    updateOrder.TypeOrder = OrderPriceType.Market;
                }

                updateOrder.Price = Convert.ToDecimal(orderDataList[16]);
                updateOrder.ServerType = ServerType.BitfinexSpot;
                decimal volume = Convert.ToDecimal(orderDataList[7]);

                if (volume < 0)
                {
                    volume = Math.Abs(volume);
                }

                updateOrder.Volume = volume;
                updateOrder.PortfolioNumber = "BitfinexSpotPortfolio";

                MyOrderEvent?.Invoke(updateOrder);
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }
        }

        private void UpdatePortfolio(string json)
        {
            try
            {
                List<object> walletArray = JsonConvert.DeserializeObject<List<object>>(json);
                List<object> wallet = JsonConvert.DeserializeObject<List<object>>(walletArray[2].ToString());

                if (walletArray == null)
                {
                    return;
                }

                if (wallet == null)
                {
                    return;
                }

                List<PositionOnBoard> positions = new List<PositionOnBoard>();

                if (wallet[0].ToString() == "exchange")
                {
                    PositionOnBoard position = new PositionOnBoard();

                    position.PortfolioName = "BitfinexSpotPortfolio";
                    position.SecurityNameCode = wallet[1].ToString();
                    // Docs (ws-auth-wallets): [2]=BALANCE total, [4]=BALANCE_AVAILABLE is the current one,
                    // null while not calculated yet -> fall back to [2]. Mirrors REST path (CreateQueryPortfolio).
                    decimal balance = Convert.ToDecimal(wallet[2]);

                    // Begin latched at first snapshot of this currency (see _portfolioValueBegins).
                    position.ValueBegin = GetOrLatchPortfolioValueBegin(wallet[1].ToString(), balance);
                    position.ValueCurrent = wallet[4] != null ? Convert.ToDecimal(wallet[4]) : balance;

                    if (wallet[4] != null)
                    {
                        position.ValueBlocked = balance - Convert.ToDecimal(wallet[4]);
                    }
                    else
                    {
                        position.ValueBlocked = 0;
                    }

                    positions.Add(position);
                }

                SyncPortfolio(positions);
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }
        }

        #endregion

        #region  11 Trade

        private RateGate _rateGateOrder = new RateGate(90, TimeSpan.FromMinutes(1));

        public void SendOrder(Order order)
        {
            try
            {
                _rateGateOrder.WaitToProceed();

                string _apiPath = "v2/auth/w/order/submit";

                BitfinexOrderData newOrder = new BitfinexOrderData();

                newOrder.Cid = order.NumberUser.ToString();
                newOrder.Symbol = order.SecurityNameCode;
                order.PortfolioNumber = "BitfinexSpotPortfolio";

                if (order.TypeOrder == OrderPriceType.Limit)
                {
                    newOrder.OrderType = "EXCHANGE LIMIT";
                }
                else
                {
                    newOrder.OrderType = "EXCHANGE MARKET";
                }

                newOrder.Price = order.TypeOrder == OrderPriceType.Market ? null : order.Price.ToString().Replace(",", ".");

                if (order.Side.ToString() == "Sell")
                {
                    newOrder.Amount = "-" + (order.Volume).ToString().Replace(",", ".");
                }
                else
                {
                    newOrder.Amount = (order.Volume).ToString().Replace(",", ".");
                }

                string body = $"{{\"type\":\"{newOrder.OrderType}\",\"symbol\":\"{newOrder.Symbol}\"," +
                    $"\"amount\":\"{newOrder.Amount}\",\"price\":\"{newOrder.Price}\",\"cid\":{newOrder.Cid}}}";

                IRestResponse response = CreatePrivateQuery(_apiPath, Method.POST, body);

                if (response.StatusCode != HttpStatusCode.OK)
                {
                    SendLogMessage($"Error Order exception {response.Content}", LogMessageType.Error);
                    order.State = OrderStateType.Fail;
                    MyOrderEvent?.Invoke(order);
                }
            }
            catch (Exception exception)
            {
                SendLogMessage("Order send exception " + exception.ToString(), LogMessageType.Error);
            }
        }

        public void CancelAllOrders()
        {
            try
            {
                _rateGateOrder.WaitToProceed();

                string _apiPath = "v2/auth/w/order/cancel/multi";
                string body = $"{{\"all\":1}}";

                IRestResponse response = CreatePrivateQuery(_apiPath, Method.POST, body);

                if (response == null)
                {
                    return;
                }

                if (response.StatusCode == HttpStatusCode.OK)
                {
                    List<object> responseJson = JsonConvert.DeserializeObject<List<object>>(response.Content);

                    if (responseJson == null)
                    {
                        SendLogMessage("Deserialization resulted in null", LogMessageType.Error);

                        return;
                    }

                    if (responseJson.Contains("oc_multi-req"))
                    {
                        SendLogMessage($"All active orders canceled: {response.Content}", LogMessageType.Trade);

                        GetPortfolios();
                    }
                    else
                    {
                        SendLogMessage($" {response.Content}", LogMessageType.Error);
                    }
                }
                else
                {
                    SendLogMessage($"Error : Failed to cancel all orders", LogMessageType.Error);
                }
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }
        }

        public bool CancelOrder(Order order)
        {
            try
            {
                _rateGateOrder.WaitToProceed();

                string _apiPath = "v2/auth/w/order/cancel";

                if (order.State == OrderStateType.Cancel)
                {
                    return true;
                }

                string body = $"{{\"id\":{order.NumberMarket}}}";

                IRestResponse response = CreatePrivateQuery(_apiPath, Method.POST, body);

                if (response.StatusCode == HttpStatusCode.OK)
                {
                    string responseBody = response.Content;

                    List<object> responseJson = JsonConvert.DeserializeObject<List<object>>(responseBody);

                    if (responseJson == null)
                    {
                        OrderStateType state = GetOrderStatus(order);

                        if (state == OrderStateType.None)
                        {
                            SendLogMessage("CancelOrder> Deserialization resulted in null", LogMessageType.Error);
                            return false;
                        }
                        else
                        {
                            return true;
                        }
                    }
                    return true;
                }
                else
                {
                    OrderStateType state = GetOrderStatus(order);

                    if (state == OrderStateType.None)
                    {
                        SendLogMessage($" Error Order cancellation:  {response.Content}, {response.ErrorMessage}", LogMessageType.Error);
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

        public void ChangeOrderPrice(Order order, decimal newPrice)
        {
            _rateGateOrder.WaitToProceed();

            try
            {
                string price = newPrice.ToString().Replace(',', '.');

                if (order.TypeOrder == OrderPriceType.Market)
                {
                    SendLogMessage("ChangeOrderPrice> Can't change price for  Order Market", LogMessageType.Error);
                    return;
                }

                string _apiPath = "v2/auth/w/order/update";
                string body = $"{{\"id\":{order.NumberMarket},\"price\":\"{price}\"}}";

                IRestResponse response = CreatePrivateQuery(_apiPath, Method.POST, body);

                if (order.State == OrderStateType.Cancel)
                {
                    return;
                }

                if (response.StatusCode == HttpStatusCode.OK)
                {
                    string responseBody = response.Content;

                    if (string.IsNullOrEmpty(responseBody))
                    {
                        SendLogMessage("ChangeOrderPrice> Response body is empty.", LogMessageType.Error);
                        return;
                    }

                    List<object> responseArray = JsonConvert.DeserializeObject<List<object>>(responseBody);

                    if (responseArray == null)
                    {
                        SendLogMessage("Invalid response array structure.", LogMessageType.Error);
                        return;
                    }

                    List<object> orderDataArray = JsonConvert.DeserializeObject<List<object>>(responseArray[4].ToString());

                    if (orderDataArray == null)
                    {
                        SendLogMessage("ChangeOrderPrice> Invalid response array structure.", LogMessageType.Error);
                        return;
                    }

                    order.Price = Convert.ToDecimal(orderDataArray[16]);
                    order.State = GetOrderState(orderDataArray[13].ToString());

                    SendLogMessage("Order change price. New price: " + order.Price
                      + "  " + order.SecurityNameCode, LogMessageType.Trade);
                }
                else
                {
                    SendLogMessage("Change price order Fail. Status: "
                    + response.Content + "  " + order.SecurityNameCode, LogMessageType.Error);
                }
            }

            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }
        }

        public void CancelAllOrdersToSecurity(Security security)
        {

        }

        public List<Order> GetAllOpenOrders()
        {
            List<Order> orders = new List<Order>();

            try
            {
                _rateGateOrder.WaitToProceed();

                string _apiPath = "v2/auth/r/orders";

                IRestResponse response = CreatePrivateQuery(_apiPath, Method.POST, null);

                if (response.StatusCode == HttpStatusCode.OK)
                {
                    string responseBody = response.Content;

                    if (string.IsNullOrEmpty(responseBody) || responseBody == "[]")
                    {
                        SendLogMessage("GetAllOpenOrders> No active orders found.", LogMessageType.Trade);
                        return null;
                    }

                    List<List<object>> listOrders = JsonConvert.DeserializeObject<List<List<object>>>(response.Content);

                    if (listOrders == null)
                    {
                        SendLogMessage("GetAllOpenOrders> Deserialization resulted in null", LogMessageType.Error);
                        return null;
                    }

                    for (int i = 0; i < listOrders.Count; i++)
                    {
                        List<object> orderData = listOrders[i];

                        Order activeOrder = new Order();

                        activeOrder.TimeCallBack = TimeManager.GetDateTimeFromTimeStamp(Convert.ToInt64(orderData[5]));
                        activeOrder.TimeCreate = TimeManager.GetDateTimeFromTimeStamp(Convert.ToInt64(orderData[4]));
                        activeOrder.ServerType = ServerType.BitfinexSpot;
                        activeOrder.SecurityNameCode = orderData[3].ToString();

                        try
                        {
                            activeOrder.NumberUser = Convert.ToInt32(orderData[2]);
                        }
                        catch (Exception error)
                        {
                            SendLogMessage(error.ToString(), LogMessageType.Error);
                        }

                        activeOrder.NumberMarket = orderData[0].ToString();
                        activeOrder.Side = Convert.ToDecimal(orderData[7]) > 0 ? Side.Buy : Side.Sell;
                        activeOrder.State = GetOrderState(orderData[13].ToString());
                        decimal volume = Convert.ToDecimal(orderData[7]);

                        if (volume < 0)
                        {
                            volume = Math.Abs(volume);
                        }
                        activeOrder.Volume = volume;
                        activeOrder.Price = Convert.ToDecimal(orderData[16]);
                        activeOrder.PortfolioNumber = "BitfinexSpotPortfolio";

                        orders.Add(activeOrder);
                    }
                }
                else
                {
                    SendLogMessage($"GetAllOpenOrders>  Can't get all orders. State Code: {response.Content}", LogMessageType.Error);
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
            try
            {
                if (order == null || order.NumberUser == 0)
                {
                    SendLogMessage("GetOrderStatus> Order or NumberUser is null or zero.", LogMessageType.Error);
                    return OrderStateType.None;
                }

                List<Order> ordersActive = GetAllOpenOrders();
                List<Order> ordersHistory = GetHistoryOrders();

                Order orderOnMarket = null;

                if (ordersActive != null)
                {
                    for (int i = 0; i < ordersActive.Count; i++)
                    {
                        if (ordersActive[i].NumberUser == order.NumberUser)
                        {
                            orderOnMarket = ordersActive[i];
                            break;
                        }
                    }
                }

                if (orderOnMarket == null && ordersHistory != null && ordersHistory.Count > 0)
                {
                    for (int i = 0; i < ordersHistory.Count; i++)
                    {
                        if (ordersHistory[i].NumberUser == order.NumberUser)
                        {
                            orderOnMarket = ordersHistory[i];
                            break;
                        }
                    }
                }

                if (orderOnMarket == null)
                {
                    SendLogMessage($"GetOrderStatus> Order with NumberUser {order.NumberUser} not found.", LogMessageType.Error);
                    return OrderStateType.None;
                }

                MyOrderEvent?.Invoke(orderOnMarket);

                if (orderOnMarket.State == OrderStateType.Done
                || orderOnMarket.State == OrderStateType.Partial)
                {
                    CreateMyTrade(order.SecurityNameCode, order.NumberUser);
                }

                return orderOnMarket.State;
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }

            return OrderStateType.None;
        }

        private void CreateMyTrade(string nameSec, int numberUser)
        {
            _rateGateOrder.WaitToProceed();

            try
            {
                string _apiPath = $"v2/auth/r/trades/{nameSec}/hist";

                IRestResponse response = CreatePrivateQuery(_apiPath, Method.POST, null);

                if (response.StatusCode == HttpStatusCode.OK)
                {
                    List<List<string>> data = JsonConvert.DeserializeObject<List<List<string>>>(response.Content);

                    if (data != null && data.Count > 0)
                    {
                        for (int i = 0; i < data.Count; i++)
                        {
                            List<string> tradeData = data[i];

                            if (tradeData == null)
                            {
                                return;
                            }

                            int userNumber = 0;

                            try
                            {
                                userNumber = Convert.ToInt32(tradeData[11]);
                            }
                            catch (Exception error)
                            {
                                SendLogMessage(error.ToString(), LogMessageType.Error);
                            }

                            if (numberUser == userNumber)
                            {
                                MyTrade myTrade = new MyTrade();

                                myTrade.Time = TimeManager.GetDateTimeFromTimeStamp(Convert.ToInt64(tradeData[2]));
                                myTrade.SecurityNameCode = Convert.ToString(tradeData[1]);
                                myTrade.NumberOrderParent = (tradeData[3]).ToString();
                                myTrade.Price = (tradeData[7]).ToString().ToDecimal();
                                myTrade.NumberTrade = (tradeData[0]).ToString();
                                decimal volume = (tradeData[4]).ToString().ToDecimal();
                                myTrade.Side = volume > 0 ? Side.Buy : Side.Sell;

                                if (volume < 0)
                                {
                                    volume = Math.Abs(volume);
                                }

                                string commissionSecName = tradeData[10].ToString();

                                if (myTrade.SecurityNameCode.StartsWith("t" + commissionSecName))
                                {
                                    myTrade.Volume = volume + tradeData[9].ToString().ToDecimal();
                                }
                                else
                                {
                                    myTrade.Volume = volume;
                                }

                                MyTradeEvent?.Invoke(myTrade);
                            }
                        }
                    }
                }
                else
                {
                    SendLogMessage($"CreateMyTrade>. Http State Code: {response.StatusCode}, Content: {response.Content}", LogMessageType.Error);
                }
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }
        }

        public void GetAllActivOrders()
        {
            List<Order> orders = GetAllOpenOrders();

            if (orders == null
                || orders.Count == 0)
            {
                return;
            }

            for (int i = 0; i < orders.Count; i++)
            {
                MyOrderEvent?.Invoke(orders[i]);
            }
        }

        public List<Order> GetHistoryOrders()
        {
            _rateGateOrder.WaitToProceed();

            List<Order> ordersHistory = new List<Order>();

            try
            {
                string _apiPath = "v2/auth/r/orders/hist";

                IRestResponse response = CreatePrivateQuery(_apiPath, Method.POST, null);

                if (response.StatusCode == HttpStatusCode.OK)
                {
                    List<List<object>> data = JsonConvert.DeserializeObject<List<List<object>>>(response.Content);

                    if (data != null && data.Count > 0)
                    {
                        for (int i = 0; i < data.Count; i++)
                        {
                            List<object> orderData = data[i];

                            if (orderData != null && orderData.Count > 0)
                            {
                                Order historyOrder = new Order();

                                if (int.TryParse(orderData[2]?.ToString(), out int number))
                                {
                                    historyOrder.NumberUser = Convert.ToInt32(number);
                                }

                                historyOrder.NumberMarket = orderData[0]?.ToString();
                                historyOrder.TimeCreate = TimeManager.GetDateTimeFromTimeStamp(Convert.ToInt64(orderData[5]));
                                historyOrder.TimeCallBack = TimeManager.GetDateTimeFromTimeStamp(Convert.ToInt64(orderData[4]));
                                historyOrder.ServerType = ServerType.BitfinexSpot;
                                historyOrder.SecurityNameCode = orderData[3]?.ToString();
                                historyOrder.Side = Convert.ToDecimal(orderData[7]) > 0 ? Side.Buy : Side.Sell;
                                historyOrder.State = GetOrderState(orderData[13]?.ToString());
                                string typeOrder = orderData[8].ToString();

                                if (typeOrder == "EXCHANGE LIMIT")
                                {
                                    historyOrder.TypeOrder = OrderPriceType.Limit;
                                }
                                else
                                {
                                    historyOrder.TypeOrder = OrderPriceType.Market;
                                }

                                decimal volume = Convert.ToDecimal(orderData[7]);

                                if (volume < 0)
                                {
                                    volume = Math.Abs(volume);
                                }

                                historyOrder.Price = Convert.ToDecimal(orderData[16]);
                                historyOrder.PortfolioNumber = "BitfinexSpotPortfolio";
                                historyOrder.Volume = volume;

                                ordersHistory.Add(historyOrder);
                            }
                        }
                    }
                }
                else
                {
                    SendLogMessage($"GetHistoryOrders>. Http State Code: {response.StatusCode}, Content: {response.Content}", LogMessageType.Error);
                }
            }
            catch (Exception exception)
            {
                SendLogMessage(exception.ToString(), LogMessageType.Error);
            }

            return ordersHistory;
        }

        private OrderStateType GetOrderState(string orderStateResponse)
        {
            if (orderStateResponse.StartsWith("ACTIVE"))
            {
                return OrderStateType.Active;
            }
            else if (orderStateResponse.StartsWith("EXECUTED"))
            {
                return OrderStateType.Done;
            }
            else if (orderStateResponse.StartsWith("PARTIALLY FILLED"))
            {
                return OrderStateType.Partial;
            }
            else if (orderStateResponse.StartsWith("CANCELED"))
            {
                return OrderStateType.Cancel;
            }

            return OrderStateType.None;
        }

        private string GetSymbolByKeyInTrades(int channelId)
        {
            string symbol = "";

            lock (_channelDictionariesLocker)
            {
                if (_tradeDictionary.TryGetValue(channelId, out symbol))
                {
                    return symbol;
                }
            }
            return null;
        }

        private string GetSymbolByKeyInDepth(int channelId)
        {
            string symbol = "";

            lock (_channelDictionariesLocker)
            {
                if (_depthDictionary.TryGetValue(channelId, out symbol))
                {
                    return symbol;
                }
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

        public event Action<News> NewsEvent { add { } remove { } }

        public bool SubscribeNews()
        {
            return false;
        }

        public event Action<OptionMarketDataForConnector> AdditionalMarketDataEvent { add { } remove { } }

        #endregion

        #region  12 Queries

        private IRestResponse CreatePublicQuery(string path, Method method)
        {
            try
            {
                RestClient client = new RestClient(_baseUrl);
                RestRequest request = new RestRequest(path, method);
                request.AddHeader("accept", "application/json");
                IRestResponse response = client.Execute(request);

                // bug-0749: RestSharp не бросает сетевые/TLS-ошибки, они в ответе; без этой ветки отказ молча проглатывается
                if (response.ResponseStatus != ResponseStatus.Completed || response.ErrorException != null)
                {
                    SendLogMessage("CreatePublicQuery error. Url: " + _baseUrl + path + ". ResponseStatus: "
                        + response.ResponseStatus + ". StatusCode: " + response.StatusCode + ". Error: "
                        + (response.ErrorException != null ? response.ErrorException.ToString() : response.ErrorMessage),
                        LogMessageType.Error);
                }

                return response;
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.Message, LogMessageType.Error);
                return null;
            }
        }

        private IRestResponse CreatePrivateQuery(string path, Method method, string body)
        {
            try
            {
                string nonce = (DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()).ToString();
                string signature = $"/api/{path}{nonce}{body}";
                string sig = ComputeHmacSha384(_secretKey, signature);

                RestClient client = new RestClient(_baseUrl);
                RestRequest request = new RestRequest(path, method);

                request.AddHeader("accept", "application/json");
                request.AddHeader("bfx-nonce", nonce);
                request.AddHeader("bfx-apikey", _publicKey);
                request.AddHeader("bfx-signature", sig);

                if (body != null)
                {
                    request.AddParameter("application/json", body, ParameterType.RequestBody);
                }

                IRestResponse response = client.Execute(request);

                // bug-0749: RestSharp не бросает сетевые/TLS-ошибки, они в ответе; без этой ветки отказ молча проглатывается
                if (response.ResponseStatus != ResponseStatus.Completed || response.ErrorException != null)
                {
                    SendLogMessage("CreatePrivateQuery error. Url: " + _baseUrl + path + ". ResponseStatus: "
                        + response.ResponseStatus + ". StatusCode: " + response.StatusCode + ". Error: "
                        + (response.ErrorException != null ? response.ErrorException.ToString() : response.ErrorMessage),
                        LogMessageType.Error);
                }

                return response;
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.Message, LogMessageType.Error);
                return null;
            }
        }

        private string ComputeHmacSha384(string apiSecret, string signature)
        {
            using HMACSHA384 hmac = new HMACSHA384(Encoding.UTF8.GetBytes(apiSecret));
            {
                byte[] output = hmac.ComputeHash(Encoding.UTF8.GetBytes(signature));

                return BitConverter.ToString(output).Replace("-", "").ToLower();
            }
        }
        public void SetLeverage(Security security, decimal leverage) { }

        #endregion

        #region 13 Log

        public event Action<string, LogMessageType> LogMessageEvent;

        public event Action<Funding> FundingUpdateEvent { add { } remove { } }

        public event Action<SecurityVolumes> Volume24hUpdateEvent { add { } remove { } }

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

        private const string LogParkConnectorName = "BitfinexSpot";

        private static string BuildLogParkLine(string message, LogMessageType type, Exception error)
        {
            string line = "[LogPark] " + LogParkConnectorName + " | " + type + " | " + message + " | subscriber failure: " + error;
            return line.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ');
        }

        #endregion
    }
}
