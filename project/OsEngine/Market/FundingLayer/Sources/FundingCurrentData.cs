/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

using System;

namespace OsEngine.Market.FundingLayer.Sources
{
    /// <summary>
    /// Latest public funding values returned by an exchange source.
    /// Актуальные публичные значения funding, полученные из источника биржи.
    /// </summary>
    public class FundingCurrentData
    {
        public DateTimeOffset? NextFundingTimeUtc { get; set; }

        public int? FundingIntervalMinutes { get; set; }

        public decimal? CurrentFundingRatePercent { get; set; }
    }
}
