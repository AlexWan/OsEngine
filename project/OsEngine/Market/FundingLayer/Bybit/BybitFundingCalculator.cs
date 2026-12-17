/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

using OsEngine.Entity;

namespace OsEngine.Market.FundingLayer.Bybit
{
    /// <summary>
    /// Bybit linear funding formula: amount = -S × baseVolume × price × rate.
    /// rate is a decimal fraction (0.0001 = 0.01%). Positive rate → long pays.
    /// Формула фандинга Bybit (линейный): сумма = -S × базовыйОбъём × цена × ставка.
    /// ставка — десятичная доля (0.0001 = 0.01%). Положительная ставка → лонг платит.
    /// </summary>
    public static class BybitFundingCalculator
    {
        public static decimal Calculate(decimal baseVolume, decimal price, decimal rate, Side direction)
        {
            decimal sign = direction == Side.Sell ? -1m : 1m;
            return -sign * baseVolume * price * rate;
        }
    }
}
