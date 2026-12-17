/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

namespace OsEngine.Market.FundingLayer
{
    /// <summary>
    /// Per-app funding settings: enable flags and timezone per exchange. Tester and Optimizer keep separate instances.
    /// Настройки фандинга приложения: флаги включения и таймзона на биржу. Tester и Optimizer хранят отдельные экземпляры.
    /// </summary>
    public class FundingSettings
    {
        public bool MoexIsOn;

        public bool BybitIsOn;

        public bool BinanceIsOn;

        public string MoexTimeZoneId = "Russian Standard Time";

        public string BybitTimeZoneId = "UTC";

        public string BinanceTimeZoneId = "UTC";

        public bool IsEnabled(FundingExchange exchange)
        {
            switch (exchange)
            {
                case FundingExchange.Moex: return MoexIsOn;
                case FundingExchange.Bybit: return BybitIsOn;
                case FundingExchange.Binance: return BinanceIsOn;
            }

            return false;
        }

        public string GetTimeZoneId(FundingExchange exchange)
        {
            switch (exchange)
            {
                case FundingExchange.Moex: return MoexTimeZoneId;
                case FundingExchange.Bybit: return BybitTimeZoneId;
                case FundingExchange.Binance: return BinanceTimeZoneId;
            }

            return "UTC";
        }
    }
}
