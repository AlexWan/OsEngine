/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

using System;
using System.Collections.Generic;

namespace OsEngine.Market.FundingLayer.Bybit
{
    /// <summary>
    /// A settled Bybit linear-perpetual funding event.
    /// Итоговое событие фандинга линейного бессрочного контракта Bybit.
    /// </summary>
    public class BybitFundingEvent
    {
        /// <summary>
        /// Event time in UTC (fundingRateTimestamp).
        /// Время события в UTC (fundingRateTimestamp).
        /// </summary>
        public DateTimeOffset EventTimeUtc { get; set; }

        /// <summary>
        /// Funding rate as a decimal fraction: 0.0001 = 0.01%.
        /// Ставка фандинга десятичной долей: 0.0001 = 0.01%.
        /// </summary>
        public decimal FundingRate { get; set; }

        /// <summary>
        /// Mark price. Null: Bybit funding history does not provide it.
        /// Цена маркировки. Null: история фандинга Bybit её не отдаёт.
        /// </summary>
        public decimal? MarkPrice { get; set; }
    }

    /// <summary>
    /// Storage file content: source metadata and the array of settled events.
    /// Содержимое файла хранилища: метаданные источника и массив итоговых событий.
    /// </summary>
    public class BybitFundingFile
    {
        public string Connector { get; set; } = "Bybit";

        public string SecurityName { get; set; }

        public string SecurityClass { get; set; }

        public string Currency { get; set; } = "USDT";

        public DateTimeOffset? PreviousFundingTimeUtc { get; set; }

        public DateTimeOffset? NextFundingTimeUtc { get; set; }

        public int? FundingIntervalMinutes { get; set; }

        public decimal? CurrentFundingRatePercent { get; set; }

        public List<BybitFundingEvent> Events { get; set; } = new List<BybitFundingEvent>();
    }
}
