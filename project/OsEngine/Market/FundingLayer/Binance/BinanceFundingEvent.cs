/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

using System;
using System.Collections.Generic;

namespace OsEngine.Market.FundingLayer.Binance
{
    /// <summary>
    /// A settled Binance USD-M (linear) funding event.
    /// Итоговое событие фандинга линейного (USD-M) контракта Binance.
    /// </summary>
    public class BinanceFundingEvent
    {
        /// <summary>
        /// Event time in UTC (fundingTime).
        /// Время события в UTC (fundingTime).
        /// </summary>
        public DateTimeOffset EventTimeUtc { get; set; }

        /// <summary>
        /// Funding rate as a decimal fraction: 0.0001 = 0.01%.
        /// Ставка фандинга десятичной долей: 0.0001 = 0.01%.
        /// </summary>
        public decimal FundingRate { get; set; }

        /// <summary>
        /// Mark price. Null for old records where the exchange did not provide it.
        /// Цена маркировки. Null для старых записей, где биржа её не отдала.
        /// </summary>
        public decimal? MarkPrice { get; set; }

        /// <summary>
        /// Rate type of the source: "Regular" or "Special". Special is not accrued.
        /// Тип ставки источника: "Regular" или "Special". Special не начисляется.
        /// </summary>
        public string RateType { get; set; }
    }

    /// <summary>
    /// Storage file content: source metadata and the array of settled events.
    /// Содержимое файла хранилища: метаданные источника и массив итоговых событий.
    /// </summary>
    public class BinanceFundingFile
    {
        public string Connector { get; set; } = "BinanceFutures";

        public string SecurityName { get; set; }

        public string SecurityClass { get; set; }

        public string Currency { get; set; } = "USDT";

        public DateTimeOffset? PreviousFundingTimeUtc { get; set; }

        public DateTimeOffset? NextFundingTimeUtc { get; set; }

        public int? FundingIntervalMinutes { get; set; }

        public decimal? CurrentFundingRatePercent { get; set; }

        public List<BinanceFundingEvent> Events { get; set; } = new List<BinanceFundingEvent>();
    }
}
