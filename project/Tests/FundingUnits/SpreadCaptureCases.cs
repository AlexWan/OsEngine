// FundingSpreadCapture — offline smoke-проверки каркаса робота.
using System;
using System.Collections.Generic;
using System.Reflection;
using OsEngine.Entity;
using OsEngine.OsTrader.Panels;
using OsEngine.OsTrader.Panels.Tab;

namespace OsEngine.Tests.FundingUnits
{
    internal static partial class Program
    {
        private static void CaseFundingSpreadCaptureSkeleton()
        {
            Console.WriteLine("-- FundingSpreadCapture skeleton");

            Type robotType = typeof(BotPanel).Assembly.GetType("OsEngine.Robots.FundingSet.FundingSpreadCapture");
            Check("FSC1 robot type exists", robotType != null,
                robotType == null ? "missing" : "ok");

            if (robotType == null)
            {
                return;
            }

            BotPanel robot = null;

            try
            {
                string instanceName = "unit_spread_capture_" + Guid.NewGuid().ToString("N");
                robot = (BotPanel)Activator.CreateInstance(robotType, instanceName, StartProgram.IsOsOptimizer);

                Check("FSC2 two Simple tabs in Optimizer", robot.TabsSimple != null && robot.TabsSimple.Count == 2,
                    "count=" + (robot.TabsSimple == null ? 0 : robot.TabsSimple.Count));

                BotTabSimple futures = (BotTabSimple)robotType.GetField("_futures",
                    BindingFlags.Instance | BindingFlags.NonPublic).GetValue(robot);
                BotTabSimple spot = (BotTabSimple)robotType.GetField("_spot",
                    BindingFlags.Instance | BindingFlags.NonPublic).GetValue(robot);
                Check("FSC3 futures and spot tabs are distinct", futures != null && spot != null && futures != spot,
                    "futures=" + (futures != null) + " spot=" + (spot != null));

                string[] requiredParameters =
                {
                    "Regime", "Volume type", "Volume", "Trade asset in portfolio", "Futures price coefficient",
                    "Hedge ratio", "Max hedge deviation percent", "Futures mode", "Spot mode",
                    "Min abs spread percent", "Entry window seconds", "Min seconds before funding",
                    "Exit candles after funding", "Max holding minutes", "Close on data loss", "Close on shutdown",
                    "Check second leg", "Second leg wait seconds", "Use current funding filter",
                    "Min abs current funding %", "Funding exchange", "History download days",
                    "Download funding history", "Auto update", "Auto update interval min"
                };
                List<string> missing = new List<string>();

                for (int i = 0; i < requiredParameters.Length; i++)
                {
                    if (robot.Parameters.Find(parameter => parameter.Name == requiredParameters[i]) == null)
                    {
                        missing.Add(requiredParameters[i]);
                    }
                }

                Check("FSC4 all agreed parameters exist", missing.Count == 0,
                    "missing=" + string.Join(",", missing));

                string[] requiredGroups =
                {
                    "Base", "Entry", "Exit", "Funding"
                };
                List<string> missingGroups = new List<string>();

                for (int i = 0; i < requiredGroups.Length; i++)
                {
                    if (robot.Parameters.Find(parameter => parameter.TabName == requiredGroups[i]) == null)
                    {
                        missingGroups.Add(requiredGroups[i]);
                    }
                }

                Check("FSC5 all parameter groups exist", missingGroups.Count == 0,
                    "missing=" + string.Join(",", missingGroups));

                StrategyParameterString regime = (StrategyParameterString)robot.Parameters.Find(
                    parameter => parameter.Name == "Regime");
                StrategyParameterString currentFilter = (StrategyParameterString)robot.Parameters.Find(
                    parameter => parameter.Name == "Use current funding filter");
                StrategyParameterBool closeOnShutdown = (StrategyParameterBool)robot.Parameters.Find(
                    parameter => parameter.Name == "Close on shutdown");
                Check("FSC6 safe defaults", regime.ValueString == "Off"
                    && currentFilter.ValueString == "Off" && closeOnShutdown.ValueBool == false,
                    "regime=" + regime.ValueString + " current=" + currentFilter.ValueString
                    + " shutdown=" + closeOnShutdown.ValueBool);
            }
            finally
            {
                if (robot != null)
                {
                    robot.Delete();
                }
            }
        }

        private static void CaseFundingSpreadCaptureEntryRules()
        {
            Console.WriteLine("-- FundingSpreadCapture entry rules");

            Type robotType = typeof(BotPanel).Assembly.GetType("OsEngine.Robots.FundingSet.FundingSpreadCapture");
            MethodInfo spread = robotType.GetMethod("CalculateSpreadPercent", BindingFlags.Static | BindingFlags.NonPublic);
            Check("FSC7 entry rule helpers exist", spread != null, spread == null ? "missing" : "ok");

            if (spread == null)
            {
                return;
            }

            decimal? spreadValue = (decimal?)spread.Invoke(null, new object[] { 101m, 200m, 2m });
            Check("FSC8 spread uses futures coefficient", spreadValue == 1m,
                "spread=" + spreadValue);
            Check("FSC9 invalid spot price rejects spread",
                (decimal?)spread.Invoke(null, new object[] { 101m, 0m, 1m }) == null, "null");

            MethodInfo resolveSide = robotType.GetMethod("ResolveEntrySide", BindingFlags.Static | BindingFlags.NonPublic);
            Check("FSC10 automatic directions follow spread",
                (Side?)resolveSide.Invoke(null, new object[] { "On", 1m, true }) == Side.Sell
                && (Side?)resolveSide.Invoke(null, new object[] { "On", 1m, false }) == Side.Buy
                && (Side?)resolveSide.Invoke(null, new object[] { "On", -1m, true }) == Side.Buy
                && (Side?)resolveSide.Invoke(null, new object[] { "On", -1m, false }) == Side.Sell, "On/On both signs");
            Check("FSC11 forced and Off modes are independent",
                (Side?)resolveSide.Invoke(null, new object[] { "OnlyLong", -1m, true }) == Side.Buy
                && (Side?)resolveSide.Invoke(null, new object[] { "OnlyShort", 1m, false }) == Side.Sell
                && (Side?)resolveSide.Invoke(null, new object[] { "Off", 1m, true }) == null, "OnlyLong/OnlyShort/Off");

            MethodInfo skipSpot = robotType.GetMethod("ShouldSkipSpotLeg", BindingFlags.Static | BindingFlags.NonPublic);
            Check("FSC11b same-direction pair keeps futures and skips spot", skipSpot != null
                && !(bool)skipSpot.Invoke(null, new object[] { Side.Sell, Side.Buy })
                && (bool)skipSpot.Invoke(null, new object[] { Side.Buy, Side.Buy })
                && (bool)skipSpot.Invoke(null, new object[] { Side.Sell, Side.Sell })
                && !(bool)skipSpot.Invoke(null, new object[] { Side.Sell, null })
                && !(bool)skipSpot.Invoke(null, new object[] { null, Side.Buy }),
                "opposite hedge vs same side / single leg");

            MethodInfo window = robotType.GetMethod("IsEntryWindowOpen", BindingFlags.Static | BindingFlags.NonPublic);
            DateTimeOffset next = new DateTimeOffset(2026, 12, 22, 16, 0, 0, TimeSpan.Zero);
            Check("FSC12 entry time window boundaries",
                (bool)window.Invoke(null, new object[] { next, next.AddSeconds(-60), 60, 5 })
                && (bool)window.Invoke(null, new object[] { next, next.AddSeconds(-5), 60, 5 })
                && !(bool)window.Invoke(null, new object[] { next, next.AddSeconds(-61), 60, 5 })
                && !(bool)window.Invoke(null, new object[] { next, next.AddSeconds(-4), 60, 5 })
                && !(bool)window.Invoke(null, new object[] { next, next.AddSeconds(1), 60, 5 }), "60/5 seconds");

            MethodInfo exposure = robotType.GetMethod("CalculateBaseExposure", BindingFlags.Static | BindingFlags.NonPublic);
            Check("FSC13 exposure includes price volume and lot",
                (decimal)exposure.Invoke(null, new object[] { 100m, 2m, 10m }) == 2000m, "exposure=2000");

            MethodInfo deviation = robotType.GetMethod("CalculateHedgeDeviationPercent", BindingFlags.Static | BindingFlags.NonPublic);
            decimal deviationValue = (decimal)deviation.Invoke(null, new object[] { 100m, 101m });
            Check("FSC14 hedge deviation uses actual exposure", Math.Abs(deviationValue - 0.990099m) < 0.000001m,
                "deviation=" + deviationValue);

            MethodInfo normalize = robotType.GetMethod("NormalizeVolume", BindingFlags.Static | BindingFlags.NonPublic);
            Check("FSC15 volume is rounded down to volume step",
                (decimal)normalize.Invoke(null, new object[] { 1.239m, 0.1m, 3 }) == 1.2m
                && (decimal)normalize.Invoke(null, new object[] { 0.05m, 0.1m, 3 }) == 0m, "1.239->1.2 and 0.05->0");

            MethodInfo wait = robotType.GetMethod("IsSecondLegWaitElapsed", BindingFlags.Static | BindingFlags.NonPublic);
            DateTimeOffset opened = new DateTimeOffset(2026, 12, 22, 15, 59, 0, TimeSpan.Zero);
            Check("FSC16 second leg wait uses server time",
                !(bool)wait.Invoke(null, new object[] { opened, opened.AddSeconds(29), 30 })
                && (bool)wait.Invoke(null, new object[] { opened, opened.AddSeconds(30), 30 }), "29/30 seconds");

            MethodInfo synchronized = robotType.GetMethod("AreLastFinishedCandlesSynchronized",
                BindingFlags.Static | BindingFlags.NonPublic);
            Check("FSC25 candle synchronization helper exists", synchronized != null,
                synchronized == null ? "missing" : "ok");

            if (synchronized != null)
            {
                List<Candle> matching = new List<Candle> { new Candle { TimeStart = opened.DateTime } };
                List<Candle> mismatched = new List<Candle> { new Candle { TimeStart = opened.AddMinutes(30).DateTime } };
                Check("FSC26 entry requires matching last finished candle timestamps",
                    !(bool)synchronized.Invoke(null, new object[] { null, matching })
                    && !(bool)synchronized.Invoke(null, new object[] { new List<Candle>(), matching })
                    && !(bool)synchronized.Invoke(null, new object[] { mismatched, matching })
                    && (bool)synchronized.Invoke(null, new object[] { matching, matching }), "null/empty/mismatch/match");
            }
        }

        private static void CaseFundingSpreadCaptureCurrentFilter()
        {
            Console.WriteLine("-- FundingSpreadCapture current filter");

            Type robotType = typeof(BotPanel).Assembly.GetType("OsEngine.Robots.FundingSet.FundingSpreadCapture");
            MethodInfo rateAllowed = robotType.GetMethod("IsCurrentFundingRateAllowed", BindingFlags.Static | BindingFlags.NonPublic);
            Check("FSC17 current filter helpers exist", rateAllowed != null, rateAllowed == null ? "missing" : "ok");

            if (rateAllowed == null)
            {
                return;
            }

            Check("FSC18 current threshold uses absolute value",
                (bool)rateAllowed.Invoke(null, new object[] { 0.01m, 0.01m })
                && (bool)rateAllowed.Invoke(null, new object[] { -0.02m, 0.01m })
                && !(bool)rateAllowed.Invoke(null, new object[] { 0.005m, 0.01m })
                && !(bool)rateAllowed.Invoke(null, new object[] { null, 0.01m }), "positive/negative/missing");

            MethodInfo timestampFresh = robotType.GetMethod("IsCurrentFundingTimestampFresh", BindingFlags.Static | BindingFlags.NonPublic);
            DateTimeOffset now = new DateTimeOffset(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);
            Check("FSC19 freshness follows update interval",
                (bool)timestampFresh.Invoke(null, new object[] { now.AddMinutes(-2).UtcDateTime, now, 1 })
                && !(bool)timestampFresh.Invoke(null, new object[] { now.AddMinutes(-2).AddSeconds(-1).UtcDateTime, now, 1 })
                && !(bool)timestampFresh.Invoke(null, new object[] { now.AddSeconds(1).UtcDateTime, now, 1 })
                && (bool)timestampFresh.Invoke(null, new object[] { now.AddMinutes(-119).UtcDateTime, now, 60 })
                && !(bool)timestampFresh.Invoke(null, new object[] { now.AddMinutes(-121).UtcDateTime, now, 60 }), "2 minutes / 120 minutes");

            MethodInfo shouldApply = robotType.GetMethod("ShouldApplyCurrentFundingFilter", BindingFlags.Static | BindingFlags.NonPublic);
            Check("FSC20 current filter is Real-only and optional",
                (bool)shouldApply.Invoke(null, new object[] { "On", StartProgram.IsOsTrader })
                && !(bool)shouldApply.Invoke(null, new object[] { "Off", StartProgram.IsOsTrader })
                && !(bool)shouldApply.Invoke(null, new object[] { "On", StartProgram.IsTester })
                && !(bool)shouldApply.Invoke(null, new object[] { "On", StartProgram.IsOsOptimizer }), "Real/Tester/Optimizer");
        }

        private static void CaseFundingSpreadCaptureExitRules()
        {
            Console.WriteLine("-- FundingSpreadCapture exit rules");

            Type robotType = typeof(BotPanel).Assembly.GetType("OsEngine.Robots.FundingSet.FundingSpreadCapture");
            MethodInfo resolveFunding = robotType.GetMethod("ResolveFundingTimeUtc", BindingFlags.Static | BindingFlags.NonPublic);
            Check("FSC21 exit rule helpers exist", resolveFunding != null, resolveFunding == null ? "missing" : "ok");

            if (resolveFunding == null)
            {
                return;
            }

            DateTimeOffset opened = new DateTimeOffset(2026, 12, 22, 15, 59, 30, TimeSpan.Zero);
            DateTimeOffset funding = new DateTimeOffset(2026, 12, 22, 16, 0, 0, TimeSpan.Zero);
            DateTimeOffset next = funding.AddHours(8);
            List<DateTimeOffset> settled = new List<DateTimeOffset> { funding.AddHours(-8), funding, next };
            Check("FSC22 restart recovers first settled after position open",
                (DateTimeOffset?)resolveFunding.Invoke(null, new object[] { settled, opened, next }) == funding,
                "funding=" + funding);
            Check("FSC22b next funding is used before first settled",
                (DateTimeOffset?)resolveFunding.Invoke(null, new object[] { new List<DateTimeOffset>(), opened, next }) == next,
                "next=" + next);

            MethodInfo countCandles = robotType.GetMethod("CountCompletedCandlesAfterFunding", BindingFlags.Static | BindingFlags.NonPublic);
            List<DateTimeOffset> starts = new List<DateTimeOffset>
            {
                funding.AddMinutes(-30), funding, funding.AddMinutes(30), funding.AddMinutes(60)
            };
            Check("FSC23 exit counts completed candles started after funding",
                (int)countCandles.Invoke(null, new object[] { starts, funding, funding.AddMinutes(90) }) == 3
                && (int)countCandles.Invoke(null, new object[] { starts, funding.AddMinutes(5), funding.AddMinutes(90) }) == 2
                && (int)countCandles.Invoke(null, new object[] { starts, funding, funding }) == 0
                && (int)countCandles.Invoke(null, new object[] { starts, funding, funding.AddMinutes(15) }) == 1,
                "boundary and inside candle, Tester candle at serverTime not completed");

            MethodInfo maxHolding = robotType.GetMethod("IsMaxHoldingExceeded", BindingFlags.Static | BindingFlags.NonPublic);
            Check("FSC24 max holding uses position open time",
                !(bool)maxHolding.Invoke(null, new object[] { opened, opened.AddMinutes(59), 60 })
                && (bool)maxHolding.Invoke(null, new object[] { opened, opened.AddMinutes(60), 60 }), "59/60 minutes");
        }
    }
}
