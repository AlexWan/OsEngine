/*
 * Your rights to use code governed by this license http://o-s-a.net/doc/license_simple_engine.pdf
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using OsEngine.Market;
using OsEngine.Market.Servers.Tester;

namespace OsEngine.Entity
{
    /// <summary>
    /// Order
    /// </summary>
    public class Order
    {
        public Order()
        {
            State = OrderStateType.None;
            TimeCreate = DateTime.MinValue;
            TimeCallBack = DateTime.MinValue;
            TimeCancel = DateTime.MinValue;
            TimeDone = DateTime.MinValue;
            NumberMarket = "";
            Side = Side.None;
            NumberPosition = 0;
            PositionAddTime = DateTime.MinValue;
        }

        /// <summary>
        /// Local time when the order was added to a position (not saved to disk).
        /// Used to age out unconfirmed orders (State=None) that never reached the exchange.
        /// </summary>
        public DateTime PositionAddTime;

        /// <summary>
        /// Order number in the robot
        /// </summary>
        public int NumberUser;

        /// <summary>
        /// Order number on the exchange
        /// </summary>
        public string NumberMarket;

        /// <summary>
        /// The number of the position where the order was opened
        /// </summary>
        public int NumberPosition;

        /// <summary>
        /// Instrument code for which the transaction took place
        /// </summary>
        public string SecurityNameCode;

        /// <summary>
        /// Code of the class to which the security belongs
        /// </summary>
        public string SecurityClassCode;

        /// <summary>
        /// Account number to which the order belongs
        /// </summary>
        public string PortfolioNumber;

        /// <summary>
        /// Direction
        /// </summary>
        public Side Side;

        /// <summary>
        /// Bid price
        /// </summary>
        public decimal Price;

        /// <summary>
        /// Trigger price of the stop order
        /// </summary>
        public decimal StopPrice;

        /// <summary>
        /// Market number of the parent order. Filled for child exchange orders
        /// spawned by an activated stop order
        /// </summary>
        public string ParentOrderNumberMarket;

        /// <summary>
        /// Market number of the child exchange order spawned after the stop order activation
        /// </summary>
        public string ChildOrderNumberMarket;

        /// <summary>
        /// Real price
        /// </summary>
        public decimal PriceReal
        {
            get
            {
                if ((State == OrderStateType.None
                    || State == OrderStateType.Active
                    || State == OrderStateType.Cancel)
                    && _trades == null)
                {
                    return 0;
                }

                return GetMiddlePrice();
            }
        }

        /// <summary>
        /// Volume
        /// </summary>
        public decimal Volume;

        /// <summary>
        /// Execute volume
        /// </summary>
        public decimal VolumeExecute
        {
            get
            {
                lock (_tradesLocker)
                {
                    if (_trades != null && (_volumeExecute == 0 || _volumeExecuteChange))
                    {
                        _volumeExecute = 0;

                        for (int i = 0; i < _trades.Count; i++)
                        {
                            if (_trades[i] == null)
                            {
                                continue;
                            }

                            _volumeExecute += _trades[i].Volume;
                        }

                        _volumeExecuteChange = false;
                        return _volumeExecute;
                    }
                    else
                    {
                        if (_volumeExecute == 0 && State == OrderStateType.Done)
                        {
                            return Volume;
                        }
                        return _volumeExecute;
                    }
                }
            }
            set
            {
                lock (_tradesLocker)
                {
                    _volumeExecute = value;
                }
            }
        }
        private decimal _volumeExecute;
        private bool _volumeExecuteChange;

        // кэш средней цены исполнения. В файл не сохраняется:
        // после перезапуска терминала пересчитывается по загруженным трейдам
        // Both fields are read and written only under _tradesLocker.
        private decimal _middlePriceCache;
        private bool _middlePriceChange = true;

        public void ReCalculateVolume()
        {
            lock (_tradesLocker)
            {
                _volumeExecuteChange = true;
                _middlePriceChange = true;
            }
        }

        /// <summary>
        /// My trades belonging to this order
        /// </summary>
        public List<MyTrade> MyTrades
        {
            get { return _trades; }
        }

        /// <summary>
        /// Order status: None, Pending, Done, Partial, Fail
        /// </summary>
        public OrderStateType State
        {
            get { return _state; }
            set
            {
                if (value == OrderStateType.Fail
                    && _trades != null
                    && _trades.Count > 1)
                {
                    return;
                }

                if (value == OrderStateType.Fail
                    &&
                    (State == OrderStateType.Done
                    || State == OrderStateType.Partial
                    || State == OrderStateType.Cancel))
                {
                    return;
                }

                if ((value == OrderStateType.Active
                    || value == OrderStateType.Active)
                    &&
                    (_state == OrderStateType.Done
                    || _state == OrderStateType.Partial)
                    )
                {
                    return;
                }

                if (value == OrderStateType.Active
                    && (_state == OrderStateType.Done
                    || _state == OrderStateType.Cancel))
                {
                    return;
                }

                _state = value;
            }
        }

        private OrderStateType _state;

        /// <summary>
        /// Order price type. Limit, Market
        /// </summary>
        public OrderPriceType TypeOrder;

        /// <summary>
        /// Why the order was created in the context of the position. Open is the opening order. Close is the closing order
        /// </summary>
        public OrderPositionConditionType PositionConditionType;

        /// <summary>
        /// User comment
        /// </summary>
        public string Comment;

        /// <summary>
        /// Time of the first response from the stock exchange on the order. Server time
        /// </summary>
        public DateTime TimeCallBack;

        /// <summary>
        /// Time of order removal from the system. Server time
        /// </summary>
        public DateTime TimeCancel;

        /// <summary>
        /// Order execution time. Server time
        /// </summary>
        public DateTime TimeDone;

        /// <summary>
        /// Order creation time in OsApi. Server time
        /// </summary>
        public DateTime TimeCreate;

        /// <summary>
        /// Bidding rate
        /// </summary>
        public TimeSpan TimeRoundTrip
        {
            get
            {
                if (TimeCallBack == DateTime.MinValue ||
                    TimeCreate == DateTime.MinValue)
                {
                    return new TimeSpan(0, 0, 0, 0);
                }

                return (TimeCallBack - TimeCreate);
            }
        }

        /// <summary>
        /// Time when the order was the first transaction
        /// if there are no deals on the order yet, it will return the time to create the order
        /// </summary>
        public DateTime TimeExecuteFirstTrade
        {
            get
            {
                if (MyTrades == null ||
                    MyTrades.Count == 0)
                {
                    return TimeCreate;
                }

                if (MyTrades[0] != null)
                {
                    return MyTrades[0].Time;
                }

                return TimeCreate;
            }
        }

        /// <summary>
        /// Lifetime on the exchange, after which the order must be withdrawn
        /// </summary>
        public TimeSpan LifeTime;

        /// <summary>
        /// Order lifetime type
        /// </summary>
        public OrderTypeTime OrderTypeTime;

        /// <summary>
        /// Flag saying that this order was created to close by stop or profit order
        /// the tester needs to perform it adequately
        /// </summary>
        public bool IsStopOrProfit;

        /// <summary>
        /// Already been canceled at least once
        /// </summary>
        public bool IsSendToCancel;

        /// <summary>
        /// Number of attempts to revoke the order
        /// </summary>
        public int CancellingTryCount;

        /// <summary>
        /// Put it on the queue for execution or withdraw it. True - only Maker can be used
        /// </summary>
        public bool LimitsMakerOnly;

        /// <summary>
        /// The last time an attempt was made to withdraw an order
        /// </summary>
        public DateTime LastCancelTryLocalTime;

        public ServerType ServerType;

        public string ServerName;

        public TimeFrame TimeFrameInTester;

        public SecurityTester MySecurityInTester;

        // deals with which the order was opened and calculation of the order execution price

        /// <summary>
        /// Order trades
        /// </summary>
        private List<MyTrade> _trades;

        // Leaf lock: never acquired before _dealsLocker or the Journal adapter lock; no external calls.
        private readonly object _tradesLocker = new object();

        /// <summary>
        /// Heck the ownership of the transaction to this order
        /// </summary>
        public void SetTrade(MyTrade trade)
        {
            lock (_tradesLocker)
            {
                if (trade.NumberOrderParent != NumberMarket)
                {
                    return;
                }

                if (_trades != null)
                {
                    for (int i = 0; i < _trades.Count; i++)
                    {
                        if (_trades[i] == null)
                        {
                            continue;
                        }
                        if (_trades[i].NumberTrade == trade.NumberTrade)
                        {
                            return;
                        }
                    }
                }

                if (_trades == null)
                {
                    _trades = new List<MyTrade>();
                }

                _trades.Add(trade);

                _volumeExecuteChange = true;
                _middlePriceChange = true;

                if (Volume == VolumeExecute)
                {
                    State = OrderStateType.Done;
                }

                if (State == OrderStateType.Fail)
                {
                    State = OrderStateType.Partial;
                }
            }
        }

        /// <summary>
        /// Remove the trade with the given trade number from this order. Returns true if a trade was removed
        /// </summary>
        public bool RemoveMyTrade(string numberTrade)
        {
            if (string.IsNullOrEmpty(numberTrade))
            {
                return false;
            }

            lock (_tradesLocker)
            {
                if (_trades == null)
                {
                    return false;
                }

                for (int i = 0; i < _trades.Count; i++)
                {
                    if (_trades[i] == null)
                    {
                        continue;
                    }

                    if (_trades[i].NumberTrade == numberTrade)
                    {
                        _trades.RemoveAt(i);
                        _volumeExecuteChange = true;
                        _middlePriceChange = true;
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// Take the average order execution price
        /// </summary>
        public decimal GetMiddlePrice()
        {
            lock (_tradesLocker)
            {
                if (_trades == null)
                {
                    return Price;
                }

                if (_middlePriceChange == false)
                {
                    return _middlePriceCache;
                }

                decimal price = 0;

                decimal volumeExecute = 0;

                for (int i = 0; i < _trades.Count; i++)
                {
                    if (_trades[i] == null)
                    {
                        continue;
                    }

                    price += _trades[i].Volume * _trades[i].Price;
                    volumeExecute += _trades[i].Volume;
                }

                if (volumeExecute == 0)
                {
                    return Price;
                }

                price = price / volumeExecute;

                _middlePriceCache = price;
                _middlePriceChange = false;

                return price;
            }
        }

        /// <summary>
        /// Take the time of execution of the last trade on the order
        /// </summary>
        public DateTime GetLastTradeTime()
        {
            if (_trades == null)
            {
                return TimeCallBack;
            }
            if (_trades.Count == 0)
            {
                return TimeCallBack;
            }
            if (_trades[0] == null)
            {
                return TimeCallBack;
            }
            return _trades[_trades.Count - 1].Time;
        }

        /// <summary>
        /// Whether the trades of this order came to the array
        /// </summary>
        public bool TradesIsComing
        {
            get
            {
                if (_trades == null
                    || _trades.Count == 0)
                {
                    return false;
                }
                else
                {
                    return true;
                }
            }
        }

        private static readonly CultureInfo CultureInfo = new CultureInfo("ru-RU");

        /// <summary>
        /// Take the string to save
        /// </summary>
        public StringBuilder GetStringForSave()
        {
            if (_saveString != null)
            {
                return _saveString;
            }

            lock (_tradesLocker)
            {
                StringBuilder result = new StringBuilder();

                result.Append(NumberUser + "@");

                result.Append(ServerType + "@");

                result.Append(NumberMarket.ToString(CultureInfo) + "@");
                result.Append(Side + "@");
                result.Append(Price.ToString(CultureInfo) + "@");
                result.Append(PriceReal.ToString(CultureInfo) + "@");
                result.Append(Volume.ToString(CultureInfo) + "@");
                result.Append(VolumeExecute.ToString(CultureInfo) + "@");
                result.Append(State + "@");
                result.Append(TypeOrder + "@");
                result.Append(TimeCallBack.ToString(CultureInfo) + "@");
                result.Append(EscapeField(SecurityNameCode) + "@");

                // null-safe through EscapeField — the old explicit null branch is not needed anymore
                result.Append(EscapeField(PortfolioNumber) + "@");

                result.Append(TimeCreate.ToString(CultureInfo) + "@");
                result.Append(TimeCancel.ToString(CultureInfo) + "@");
                result.Append(TimeCallBack.ToString(CultureInfo) + "@");

                result.Append(LifeTime + "@");

                // deals with which the order was opened and the order execution price was calculated

                if (_trades == null)
                {
                    result.Append("null");
                }
                else
                {
                    for (int i = 0; i < _trades.Count; i++)
                    {
                        if (_trades[i] == null)
                        {
                            continue;
                        }

                        result.Append(_trades[i].GetStringFofSave() + "*");
                    }
                }
                result.Append("@");

                result.Append(EscapeField(Comment) + "@");

                result.Append(TimeDone.ToString(CultureInfo) + "@");

                result.Append(OrderTypeTime + "@");

                result.Append(ServerName + "@");

                result.Append(IsSendToCancel + "&" + CancellingTryCount + "&" + LastCancelTryLocalTime.ToString(CultureInfo.InvariantCulture));

                result.Append("@" + StopPrice.ToString(CultureInfo));

                result.Append("@" + (ParentOrderNumberMarket ?? ""));
                result.Append("@" + (ChildOrderNumberMarket ?? ""));

                if (State == OrderStateType.Done && Volume == VolumeExecute &&
                    _trades != null && _trades.Count > 0)
                {
                    _saveString = result;
                }

                return result;
            }
        }

        private StringBuilder _saveString;

        /// <summary>
        /// Load order from incoming line
        /// </summary>
        public void SetOrderFromString(string saveString)
        {
            string[] saveArray = saveString.Split('@');
            NumberUser = Convert.ToInt32(saveArray[0]);

            Enum.TryParse(saveArray[1], true, out ServerType);

            NumberMarket = saveArray[2];
            Enum.TryParse(saveArray[3], true, out Side);
            Price = saveArray[4].ToDecimal();

            Volume = saveArray[6].ToDecimal();
            VolumeExecute = saveArray[7].ToDecimal();

            Enum.TryParse(saveArray[8], true, out _state);
            Enum.TryParse(saveArray[9], true, out TypeOrder);
            TimeCallBack = Convert.ToDateTime(saveArray[10], CultureInfo);

            SecurityNameCode = UnescapeFieldLegacy(saveArray[11]);
            PortfolioNumber = UnescapeFieldLegacy(saveArray[12]);

            TimeCreate = Convert.ToDateTime(saveArray[13], CultureInfo);
            TimeCancel = Convert.ToDateTime(saveArray[14], CultureInfo);
            TimeCallBack = Convert.ToDateTime(saveArray[15], CultureInfo);

            TimeSpan.TryParse(saveArray[16], out LifeTime);

            // deals with which the order was opened and the order execution price was calculated

            lock (_tradesLocker)
            {
                if (saveArray[17] == "null")
                {
                    _trades = null;
                }
                else
                {
                    string[] tradesArray = saveArray[17].Split('*');

                    _trades = new List<MyTrade>();

                    for (int i = 0; i < tradesArray.Length - 1; i++)
                    {
                        _trades.Add(new MyTrade());
                        _trades[i].SetTradeFromString(tradesArray[i]);
                    }
                }

                // трейды пересобраны из строки - кэши объёма и средней цены не валидны
                _volumeExecuteChange = true;
                _middlePriceChange = true;
            }

            Comment = UnescapeField(saveArray[18]);
            TimeDone = Convert.ToDateTime(saveArray[19], CultureInfo);

            if (saveArray.Length > 21)
            {
                Enum.TryParse(saveArray[20], true, out OrderTypeTime);
            }

            if (saveArray.Length > 22)
            {
                ServerName = saveArray[21];
            }

            if (saveArray.Length >= 23)
            {
                string[] cancelling = saveArray[22].Split("&");

                if (cancelling.Length == 3)
                {
                    IsSendToCancel = Convert.ToBoolean(cancelling[0]);
                    CancellingTryCount = Convert.ToInt32(cancelling[1]);
                    LastCancelTryLocalTime = Convert.ToDateTime(cancelling[2], CultureInfo.InvariantCulture);
                }
            }

            if (saveArray.Length > 23)
            {
                StopPrice = saveArray[23].ToDecimal();
            }

            if (saveArray.Length > 24
                && string.IsNullOrEmpty(saveArray[24]) == false)
            {
                ParentOrderNumberMarket = saveArray[24];
            }

            if (saveArray.Length > 25
                && string.IsNullOrEmpty(saveArray[25]) == false)
            {
                ChildOrderNumberMarket = saveArray[25];
            }
        }

        /// <summary>
        /// Broker text fields (Comment, SecurityNameCode, PortfolioNumber) are escaped reversibly.
        /// The saved line is nested in delimiters of three levels ('@' fields, '#' and '^' in the
        /// position line) and stored line-based, so these characters and CR/LF are escaped.
        /// '%' escapes itself first.
        /// </summary>
        private static string EscapeField(string value)
        {
            if (value == null)
            {
                return "";
            }

            return value
                .Replace("%", "%25")
                .Replace("@", "%40")
                .Replace("#", "%23")
                .Replace("^", "%5E")
                .Replace("\r", "%0D")
                .Replace("\n", "%0A");
        }

        private static string UnescapeField(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return value;
            }

            return value
                .Replace("%0D", "\r")
                .Replace("%0A", "\n")
                .Replace("%40", "@")
                .Replace("%23", "#")
                .Replace("%5E", "^")
                .Replace("%25", "%");
        }

        // '%' not starting a canon escape sequence — the record of '@' in old journals
        // written by the legacy @↔% hack (BUG-0457)
        private static readonly Regex LegacyBarePercent =
            new Regex("%(?!(?:25|40|23|5E|0D|0A))");

        /// <summary>
        /// Unescaping of SecurityNameCode/PortfolioNumber with back-compat for old journals: a bare
        /// '%' that does not start an EscapeField sequence is read as '@' (legacy-hack records,
        /// BUG-0457). A literal '%' inside an old record stays indistinguishable and reads as '@' —
        /// same as the old loader, state is not worsened. New saves carry no bare '%'.
        /// </summary>
        private static string UnescapeFieldLegacy(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return value;
            }
            return UnescapeField(LegacyBarePercent.Replace(value, "@"));
        }
    }

    /// <summary>
    /// Price type for order
    /// </summary>
    public enum OrderPriceType
    {
        /// <summary>
        /// Limit order. Those. bid at a certain price
        /// </summary>
        Limit,

        /// <summary>
        /// Market application. Those. application at any price
        /// </summary>
        Market,

        /// <summary>
        /// Iceberg application. Those. An application whose volume is not fully visible in the glass.
        /// </summary>
        Iceberg,

        /// <summary>
        /// Stop-limit order. Those. limit order placed on the server when the activation price (PriceCondition) is reached
        /// </summary>
        StopLimit,

        /// <summary>
        /// Stop-market order. Those. market order placed on the server when the activation price (PriceCondition) is reached
        /// </summary>
        StopMarket
    }

    /// <summary>
    /// Order status
    /// </summary>
    public enum OrderStateType
    {
        /// <summary>
        /// None
        /// </summary>
        None = 1,

        /// <summary>
        /// Accepted by the exchange and exhibited in the system
        /// </summary>
        Active = 2,

        /// <summary>
        /// Waiting for registration
        /// </summary>
        Pending = 3,

        /// <summary>
        /// Done
        /// </summary>
        Done = 4,

        /// <summary>
        /// Partitial done
        /// </summary>
        Partial = 5,

        /// <summary>
        /// Error
        /// </summary>
        Fail = 6,

        /// <summary>
        /// Cancel
        /// </summary>
        Cancel = 7,

        /// <summary>
        /// Status did not change after Active. Possible error
        /// </summary>
        LostAfterActive = 8,

        [Obsolete("Use Active")]
        Activ = 2,

        [Obsolete("Use Partial")]
        Patrial = 5,
    }

    /// <summary>
    /// The purpose of the order, opening or closing a position
    /// </summary>
    public enum OrderPositionConditionType
    {
        None,
        Open,
        Close
    }

    /// <summary>
    /// Order lifetime type
    /// </summary>
    public enum OrderTypeTime
    {
        /// <summary>
        /// Order will be valid for as long as specified in the LifeTime variable
        /// </summary>
        Specified,

        /// <summary>
        ///  Order will be in the queue until it is withdrawn
        /// </summary>
        GTC,

        /// <summary>
        /// Order will be throughout the day. 
        /// </summary>
        Day
    }
}
