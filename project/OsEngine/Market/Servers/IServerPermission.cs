

namespace OsEngine.Market.Servers
{
    public interface IServerPermission
    {
        ServerType ServerType { get; }

        #region Data Feed Permissions

        bool DataFeedTf1SecondCanLoad { get; }

        bool DataFeedTf2SecondCanLoad { get; }

        bool DataFeedTf5SecondCanLoad { get; }

        bool DataFeedTf10SecondCanLoad { get; }

        bool DataFeedTf15SecondCanLoad { get; }

        bool DataFeedTf20SecondCanLoad { get; }

        bool DataFeedTf30SecondCanLoad { get; }

        bool DataFeedTf1MinuteCanLoad { get; }

        bool DataFeedTf2MinuteCanLoad { get; }

        bool DataFeedTf5MinuteCanLoad { get; }

        bool DataFeedTf10MinuteCanLoad { get; }

        bool DataFeedTf15MinuteCanLoad { get; }

        bool DataFeedTf30MinuteCanLoad { get; }

        bool DataFeedTf1HourCanLoad { get; }

        bool DataFeedTf2HourCanLoad { get; }

        bool DataFeedTf4HourCanLoad { get; }

        bool DataFeedTfDayCanLoad { get; }

        bool DataFeedTfTickCanLoad { get; }

        bool DataFeedTfMarketDepthCanLoad { get; }

        bool DataFeedTfMarketDepthHistoryCanLoad
        {
            get { return false; }

        }

        #endregion

        #region Trade Permissions

        bool MarketOrdersIsSupport { get; }

        bool StopOrdersIsSupport { get; }

        bool IsCanChangeOrderPrice { get; }

        bool IsUseLotToCalculateProfit { get; }

        TimeFramePermission TradeTimeFramePermission { get; }

        int WaitTimeSecondsAfterFirstStartToSendOrders { get; }

        bool UseStandardCandlesStarter { get; }

        bool ManuallyClosePositionOnBoard_IsOn { get; }

        string[] ManuallyClosePositionOnBoard_ValuesForTrimmingName { get; }

        string[] ManuallyClosePositionOnBoard_ExceptionPositionNames { get; }

        bool CanQueryOrdersAfterReconnect { get; }

        bool CanQueryOrderStatus { get; }

        bool CanGetOrderLists { get; }

        bool HaveOnlyMakerLimitsRealization { get; }

        #endregion

        #region Other Permissions

        bool IsNewsServer { get; }

        bool IsSupports_CheckDataFeedLogic { get; }

        string[] CheckDataFeedLogic_ExceptionSecuritiesClass { get; }

        int CheckDataFeedLogic_NoDataMinutesToDisconnect { get; }

        bool IsSupports_MultipleInstances { get; }

        bool IsSupports_ProxyFor_MultipleInstances { get; }

        bool IsSupports_AsyncOrderSending { get; }

        int AsyncOrderSending_RateGateLimitMls { get; }

        bool IsSupports_AsyncCandlesStarter { get; }

        int AsyncCandlesStarter_RateGateLimitMls { get; }

        string[] IpAddressServer { get; }

        bool Leverage_IsSupports { get; }

        decimal Leverage_StandardValue { get; }

        string[] Leverage_SupportClasses { get; }

        bool CanChangeOrderMarketNumber { get; }

        OrderLifeTimePermission OrdersLifeTimeRealization { get; }

        // Opt-in: each PortfolioEvent is an authoritative full snapshot allowing host-side removal.
        // Null positions payload means unknown; an empty positions list means no positions.
        bool PortfolioEventIsFullSnapshot { get { return false; } }

        #endregion
    }

    public class OrderLifeTimePermission
    {
        public bool GtcIsReady = false;

        public bool SpecifiedIsReady = true;

        public bool DayIsReady = false;

        // false запрещает табло молча подменять неподдерживаемый выбранный срок на
        // Specified: значение доходит до коннектора и отказывается им; default true
        // сохраняет текущее поведение всех прочих серверов
        public bool SilentFallbackToSpecified = true;
    }

    public class TimeFramePermission
    {
        public bool TimeFrameSec1IsOn = true;

        public bool TimeFrameSec2IsOn = true;

        public bool TimeFrameSec5IsOn = true;

        public bool TimeFrameSec10IsOn = true;

        public bool TimeFrameSec15IsOn = true;

        public bool TimeFrameSec20IsOn = true;

        public bool TimeFrameSec30IsOn = true;

        public bool TimeFrameMin1IsOn = true;

        public bool TimeFrameMin2IsOn = true;

        public bool TimeFrameMin3IsOn = true;

        public bool TimeFrameMin5IsOn = true;

        public bool TimeFrameMin10IsOn = true;

        public bool TimeFrameMin15IsOn = true;

        public bool TimeFrameMin20IsOn = true;

        public bool TimeFrameMin30IsOn = true;

        public bool TimeFrameMin45IsOn = true;

        public bool TimeFrameHour1IsOn = true;

        public bool TimeFrameHour2IsOn = true;

        public bool TimeFrameHour4IsOn = true;

        public bool TimeFrameDayIsOn = true;

    }
}