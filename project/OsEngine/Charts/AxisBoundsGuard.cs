/*
 * Your rights to use code governed by this license http://o-s-a.net/doc/license_simple_engine.pdf
 *Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */
using System;

namespace OsEngine.Charts
{
    internal static class AxisBoundsGuard
    {
        // Margin below decimal.MaxValue keeps (decimal) casts of bounds and of their difference safe
        internal const double DecimalSafeBound = 7.9e28;

        internal static bool TryFiniteBounds(double min, double max, out double safeMin, out double safeMax)
        {
            safeMin = min;
            safeMax = max;

            if (!double.IsFinite(min) || !double.IsFinite(max))
            {
                return false;
            }

            if (Math.Abs(min) > DecimalSafeBound || Math.Abs(max) > DecimalSafeBound)
            {
                return false;
            }

            if (max <= min)
            {
                return false;
            }

            if (max - min > DecimalSafeBound)
            {
                return false;
            }

            return true;
        }
    }
}
