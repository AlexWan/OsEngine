/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

using System;
using OsEngine.Entity;

namespace OsEngine.Market.FundingLayer.Shared
{
    /// <summary>
    /// One applied funding accrual shown in the Tester Funding tab.
    /// Одно применённое начисление фандинга, отображаемое на вкладке Funding в Тестере.
    /// </summary>
    public class FundingAccrualRecord
    {
        public long Sequence;

        public DateTime EventTime;

        public FundingExchange Exchange;

        public string SecurityName;

        public string BotName;

        public Side Direction;

        public decimal Volume;

        public decimal Price;

        public decimal? Rate;

        public decimal SwapRate;

        public decimal Amount;

        public string Currency;
    }
}
