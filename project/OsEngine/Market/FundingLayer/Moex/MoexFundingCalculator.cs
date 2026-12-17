/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

using OsEngine.Entity;

namespace OsEngine.Market.FundingLayer.Moex
{
    /// <summary>
    /// MOEX funding formula: amount = -S × baseVolume × swapRate. S=+1 long, -1 short.
    /// Positive swap → long pays, short receives.
    /// Формула фандинга MOEX: сумма = -S × базовыйОбъём × swapRate. S=+1 лонг, -1 шорт.
    /// Положительный swap → лонг платит, шорт получает.
    /// </summary>
    public static class MoexFundingCalculator
    {
        public static decimal Calculate(decimal baseVolume, decimal swapRate, Side direction)
        {
            decimal sign = direction == Side.Sell ? -1m : 1m;
            return -sign * baseVolume * swapRate;
        }
    }
}
