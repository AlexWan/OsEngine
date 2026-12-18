/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using System;

namespace OsEngine.Logging
{
    /// <summary>
    /// Suppression policy for unobserved faults of third-party library background tasks at teardown.
    /// </summary>
    internal static class UnobservedTaskPolicy
    {
        // A stack frame prefix, not a message substring: the library name alone is not proof its code faulted.
        private const string TeardownFrameKey = "at QuikSharp.";

        internal static bool IsThirdPartyTeardown(Exception e)
        {
            if (e == null)
            {
                return false;
            }

            if (e.ToString().IndexOf(TeardownFrameKey, StringComparison.Ordinal) < 0)
            {
                return false;
            }

            return HasTeardownFaultType(e);
        }

        private static bool HasTeardownFaultType(Exception e)
        {
            if (e is NullReferenceException || e is ObjectDisposedException)
            {
                return true;
            }

            if (e is AggregateException aggregate)
            {
                foreach (Exception inner in aggregate.Flatten().InnerExceptions)
                {
                    if (HasTeardownFaultType(inner))
                    {
                        return true;
                    }
                }

                return false;
            }

            if (e.InnerException != null)
            {
                return HasTeardownFaultType(e.InnerException);
            }

            return false;
        }
    }
}
