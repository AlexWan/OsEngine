/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;

namespace OsEngine.Logging
{
    /// <summary> One crash report per exception signature per window, process-wide. </summary>
    public sealed class CrashReportThrottle
    {
        public const long WindowMs = 60_000;

        public static readonly CrashReportThrottle Shared = new CrashReportThrottle();

        private const int MaxSignatures = 256;
        private const int MaxSignatureLength = 1024;
        private const int MaxFrames = 5;

        private readonly object _gate = new object();
        private Dictionary<string, long> _lastAccepted = new Dictionary<string, long>();

        public bool ShouldReport(string signature)
        {
            return ShouldReport(signature, NowMs());
        }

        // The window restarts on every accepted report: a stuck crash re-reports once per window.
        public bool ShouldReport(string signature, long nowMs)
        {
            try
            {
                lock (_gate)
                {
                    long lastAccepted;
                    if (_lastAccepted.TryGetValue(signature, out lastAccepted) && nowMs - lastAccepted < WindowMs)
                    {
                        return false;
                    }
                    _lastAccepted[signature] = nowMs;
                    if (_lastAccepted.Count > MaxSignatures)
                    {
                        EvictExpired(nowMs);
                    }
                    return true;
                }
            }
            catch (Exception)
            {
                return true;
            }
        }

        public static string Signature(Exception ex, string channel)
        {
            try
            {
                string prefix = (channel == null ? string.Empty : channel) + "|";
                Exception basis = Unwrap(ex);
                if (basis == null)
                {
                    return Truncate(prefix + "<unknown>|");
                }
                string signature = prefix + basis.GetType().FullName + "|" + Frames(basis);
                AggregateException aggregate = ex as AggregateException;
                if (aggregate != null && aggregate.InnerExceptions.Count > 1)
                {
                    signature += "+" + (aggregate.InnerExceptions.Count - 1);
                }
                return Truncate(signature);
            }
            catch (Exception)
            {
                return (channel == null ? string.Empty : channel) + "|<unknown>|";
            }
        }

        // Applied once: the real exception hides behind the AggregateException wrapper (TASK channel).
        public static Exception Unwrap(Exception ex)
        {
            try
            {
                AggregateException aggregate = ex as AggregateException;
                if (aggregate != null && aggregate.InnerExceptions.Count > 0)
                {
                    return aggregate.InnerExceptions[0];
                }
                return ex;
            }
            catch (Exception)
            {
                return ex;
            }
        }

        // Stopwatch time is monotonic: system clock changes and timezones cannot shift the window.
        private static long NowMs()
        {
            return Stopwatch.GetTimestamp() * 1000L / Stopwatch.Frequency;
        }

        // First frames only: throw sites stay distinguishable, deep async tails are unbounded noise.
        private static string Frames(Exception basis)
        {
            string stack = basis.StackTrace;
            if (string.IsNullOrEmpty(stack))
            {
                return string.Empty;
            }
            string[] lines = stack.Split('\n');
            StringBuilder frames = new StringBuilder();
            int taken = 0;
            for (int i = 0; i < lines.Length && taken < MaxFrames; i++)
            {
                string frame = lines[i].Trim();
                if (frame.Length == 0)
                {
                    continue;
                }
                if (taken > 0)
                {
                    frames.Append("; ");
                }
                frames.Append(frame);
                taken++;
            }
            return frames.ToString();
        }

        // Under _gate: on overflow drop expired entries; if still over cap, wipe the map (fail-open).
        private void EvictExpired(long nowMs)
        {
            List<string> expired = new List<string>();
            foreach (KeyValuePair<string, long> entry in _lastAccepted)
            {
                if (nowMs - entry.Value >= WindowMs)
                {
                    expired.Add(entry.Key);
                }
            }
            foreach (string key in expired)
            {
                _lastAccepted.Remove(key);
            }
            if (_lastAccepted.Count > MaxSignatures)
            {
                _lastAccepted.Clear();
            }
        }

        private static string Truncate(string value)
        {
            if (value.Length <= MaxSignatureLength)
            {
                return value;
            }
            return value.Substring(0, MaxSignatureLength);
        }
    }
}
