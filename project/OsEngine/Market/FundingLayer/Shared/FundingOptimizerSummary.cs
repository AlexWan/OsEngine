/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

namespace OsEngine.Market.FundingLayer.Shared
{
    /// <summary>
    /// Informational funding breakdown per exchange for the optimizer report.
    /// Информационная разбивка фандинга по биржам для отчёта оптимизатора.
    /// </summary>
    public class FundingOptimizerSummary
    {
        public decimal FundingMoex;

        public decimal FundingBybit;

        public decimal FundingBinance;
    }
}
