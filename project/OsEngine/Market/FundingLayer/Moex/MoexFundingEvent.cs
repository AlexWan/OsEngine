/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

using System;
using System.Collections.Generic;

namespace OsEngine.Market.FundingLayer.Moex
{
    /// <summary>
    /// A settled MOEX perpetual-futures funding event.
    /// Итоговое событие фандинга бессрочного фьючерса MOEX.
    /// </summary>
    public class MoexFundingEvent
    {
        /// <summary>
        /// Event time in UTC. For MOEX it is the clearing time (19:00 MSK) of the trade date.
        /// Время события в UTC. Для MOEX это время клиринга (19:00 МСК) торговой даты.
        /// </summary>
        public DateTimeOffset EventTimeUtc { get; set; }

        /// <summary>
        /// Trade date of the source (ISS TRADEDATE), yyyy-MM-dd.
        /// Торговая дата источника (ISS TRADEDATE), yyyy-MM-dd.
        /// </summary>
        public string TradeDate { get; set; }

        /// <summary>
        /// Raw SWAPRATE: funding in RUB per base-asset unit.
        /// Сырой SWAPRATE: фандинг в рублях за единицу базового актива.
        /// </summary>
        public decimal SwapRate { get; set; }

        /// <summary>
        /// Official clearing settlement price from ISS (SETTLEPRICE). Null for old files.
        /// Официальная расчётная цена клиринга из ISS (SETTLEPRICE). Null для старых файлов.
        /// </summary>
        public decimal? SettlePrice { get; set; }

        /// <summary>
        /// Normalized funding rate as a decimal fraction: SwapRate / SettlePrice. Stored in JSON; backfilled on load when missing.
        /// Нормализованная ставка фандинга десятичной долей: SwapRate / SettlePrice. Хранится в JSON; дозаполняется при чтении старых файлов.
        /// </summary>
        public decimal? FundingRate { get; set; }
    }

    /// <summary>
    /// Storage file content: source metadata and the array of settled events.
    /// Содержимое файла хранилища: метаданные источника и массив итоговых событий.
    /// </summary>
    public class MoexFundingFile
    {
        public string Connector { get; set; } = "MoexDataServer";

        public string SecurityName { get; set; }

        public string SecurityClass { get; set; }

        public string Currency { get; set; } = "RUB";

        public DateTimeOffset? PreviousFundingTimeUtc { get; set; }

        public DateTimeOffset? NextFundingTimeUtc { get; set; }

        public int? FundingIntervalMinutes { get; set; }

        public decimal? CurrentFundingRatePercent { get; set; }

        public List<MoexFundingEvent> Events { get; set; } = new List<MoexFundingEvent>();
    }
}
