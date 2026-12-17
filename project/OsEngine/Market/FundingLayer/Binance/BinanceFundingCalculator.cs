/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

using OsEngine.Entity;

namespace OsEngine.Market.FundingLayer.Binance
{
    /// <summary>
    /// Binance USD-M funding formula: amount = -S × baseVolume × price × rate.
    /// rate is a decimal fraction. Positive rate → long pays. "Special" is not accrued.
    /// Формула фандинга Binance USD-M: сумма = -S × базовыйОбъём × цена × ставка.
    /// ставка — десятичная доля. Положительная ставка → лонг платит. "Special" не начисляется.
    /// </summary>
    public static class BinanceFundingCalculator
    {
        public static decimal Calculate(decimal baseVolume, decimal price, decimal rate, Side direction)
        {
            decimal sign = direction == Side.Sell ? -1m : 1m;
            return -sign * baseVolume * price * rate;
        }
    }
}
