/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using OsEngine.Entity;
using OsEngine.Market.Servers.Tester;

namespace OsEngine.TabPortfolios.Units
{
    public static class Program
    {
        #region Entry point

        public static int Main()
        {
            int passed = 0;
            int failed = 0;

            try
            {
                RunTest("Two tabs isolate PnL and positions while aggregate stays clean", TestTwoTabsIsolation, ref passed, ref failed);
                RunTest("Tab names use Ordinal case sensitivity", TestOrdinalCase, ref passed, ref failed);
                RunTest("Unknown tab updates aggregate only", TestUnknownTab, ref passed, ref failed);
                RunTest("Disabled ProfitMarketIsOn skips tab and aggregate PnL", TestProfitMarketDisabled, ref passed, ref failed);
                RunTest("Repeated ResetTabAccounts resets balances and clears positions", TestRepeatedReset, ref passed, ref failed);
                RunTest("Empty config clears active tab accounts on reset", TestEmptyClear, ref passed, ref failed);
                RunTest("Null or empty portfolios do not throw on reset, profit, position or lookup", TestNullOrEmptyPortfolios, ref passed, ref failed);
                RunTest("ConfigureTabCapital rejects invalid keys, non-positive values and null", TestConfigureValidation, ref passed, ref failed);
                RunTest("NextTabCapital and GetTabBalances return defensive copies", TestDefensiveCopies, ref passed, ref failed);
                RunTest("GetPortfolioForName resolves TesterTab_ keys and returns null when missing", TestGetPortfolioForName, ref passed, ref failed);
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error.ToString());
                return 2;
            }

            Console.WriteLine($"Total: {passed}/{passed + failed} passed ({failed} failed)");
            return failed == 0 ? 0 : 1;
        }

        #endregion

        #region Helpers

        private static void RunTest(string name, Action action, ref int passed, ref int failed)
        {
            try
            {
                action();
                passed++;
                Console.WriteLine($"PASS: {name}");
            }
            catch (Exception error)
            {
                failed++;
                Console.WriteLine($"FAIL: {name} -> {error}");
            }
        }

        private static TesterServer CreateServer(decimal aggregateCapital = 500000m, bool withPortfolio = true)
        {
            TesterServer server = (TesterServer)RuntimeHelpers.GetUninitializedObject(typeof(TesterServer));
            SetField(server, "_tabAccountsLock", new object());
            SetField(server, "_nextTabCapital", new Dictionary<string, decimal>(StringComparer.Ordinal));
            SetField(server, "_tabAccounts", new Dictionary<string, Portfolio>(StringComparer.Ordinal));
            SetField(server, "_profitMarketIsOn", true);
            SetField(server, "_testerRegime", TesterRegime.NotActive);
            server.ProfitArray = new List<decimal>();

            if (withPortfolio)
            {
                Portfolio aggregate = new Portfolio
                {
                    Number = "GodMode",
                    ServerUniqueName = "Tester",
                    ValueBegin = aggregateCapital,
                    ValueCurrent = aggregateCapital
                };
                aggregate.ClearPositionOnBoard();
                SetField(server, "_portfolios", new List<Portfolio> { aggregate });
            }
            else
            {
                SetField(server, "_portfolios", null);
            }

            return server;
        }

        private static PositionOnBoard FindPositionBySecurity(List<PositionOnBoard> positions, string securityNameCode)
        {
            if (positions == null)
            {
                return null;
            }

            for (int i = 0; i < positions.Count; i++)
            {
                if (positions[i] != null && positions[i].SecurityNameCode == securityNameCode)
                {
                    return positions[i];
                }
            }

            return null;
        }

        private static void SetField(object target, string fieldName, object value)
        {
            FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
            if (field == null)
            {
                throw new InvalidOperationException("Field not found: " + fieldName);
            }

            field.SetValue(target, value);
        }

        private static void InvokeVoid(object target, string methodName, Type[] argTypes, object[] args)
        {
            MethodInfo method = target.GetType().GetMethod(methodName, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance, null, argTypes, null);
            if (method == null)
            {
                throw new InvalidOperationException("Method not found: " + methodName);
            }

            try
            {
                method.Invoke(target, args);
            }
            catch (TargetInvocationException tie) when (tie.InnerException != null)
            {
                throw tie.InnerException;
            }
        }

        private static T Invoke<T>(object target, string methodName, Type[] argTypes, object[] args)
        {
            MethodInfo method = target.GetType().GetMethod(methodName, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance, null, argTypes, null);
            if (method == null)
            {
                throw new InvalidOperationException("Method not found: " + methodName);
            }

            try
            {
                return (T)method.Invoke(target, args);
            }
            catch (TargetInvocationException tie) when (tie.InnerException != null)
            {
                throw tie.InnerException;
            }
        }

        private static T GetProp<T>(object target, string propName)
        {
            PropertyInfo prop = target.GetType().GetProperty(propName, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
            if (prop == null)
            {
                throw new InvalidOperationException("Property not found: " + propName);
            }

            return (T)prop.GetValue(target);
        }

        private static void AssertEqual<T>(T expected, T actual, string message)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
            {
                throw new InvalidOperationException($"{message}: expected={expected}, actual={actual}");
            }
        }

        private static void AssertConfigureThrowsArgumentException(TesterServer server, Dictionary<string, decimal> amounts, string message)
        {
            try
            {
                InvokeVoid(server, "ConfigureTabCapital", new[] { typeof(Dictionary<string, decimal>) }, new object[] { amounts });
            }
            catch (ArgumentException)
            {
                return;
            }

            throw new InvalidOperationException($"Expected ArgumentException: {message}");
        }

        #endregion

        #region Tests

        private static void TestTwoTabsIsolation()
        {
            TesterServer server = CreateServer(1000000m);
            Dictionary<string, decimal> cfg = new Dictionary<string, decimal>(StringComparer.Ordinal)
            {
                ["TabA"] = 100000m,
                ["TabB"] = 250000m
            };

            InvokeVoid(server, "ConfigureTabCapital", new[] { typeof(Dictionary<string, decimal>) }, new object[] { cfg });
            InvokeVoid(server, "ResetTabAccounts", Type.EmptyTypes, Array.Empty<object>());

            Portfolio tabA = Invoke<Portfolio>(server, "AccountForTab", new[] { typeof(string) }, new object[] { "TabA" });
            Portfolio tabB = Invoke<Portfolio>(server, "AccountForTab", new[] { typeof(string) }, new object[] { "TabB" });

            AssertEqual(100000m, tabA.ValueCurrent, "TabA initial");
            AssertEqual(250000m, tabB.ValueCurrent, "TabB initial");

            Order orderA = new Order { SecurityNameCode = "SBER", Side = Side.Buy, Volume = 10m, PortfolioNumber = tabA.Number };
            Order orderB = new Order { SecurityNameCode = "SBER", Side = Side.Sell, Volume = 4m, PortfolioNumber = tabB.Number };
            InvokeVoid(server, "ChangePosition", new[] { typeof(Order) }, new object[] { orderA });
            InvokeVoid(server, "ChangePosition", new[] { typeof(Order) }, new object[] { orderB });

            AssertEqual(10m, FindPositionBySecurity(tabA.GetPositionOnBoard(), "SBER").ValueCurrent, "TabA position");
            AssertEqual(-4m, FindPositionBySecurity(tabB.GetPositionOnBoard(), "SBER").ValueCurrent, "TabB position");

            PositionOnBoard aggPos = FindPositionBySecurity(server.Portfolios[0].GetPositionOnBoard(), "SBER");
            AssertEqual(6m, aggPos.ValueCurrent, "Aggregate position");
            AssertEqual("GodMode", aggPos.PortfolioName, "Aggregate PortfolioName must not use TesterTab_");

            InvokeVoid(server, "AddProfit", new[] { typeof(decimal), typeof(string) }, new object[] { 1500m, "TabA" });
            InvokeVoid(server, "AddProfit", new[] { typeof(decimal), typeof(string) }, new object[] { -500m, "TabB" });

            AssertEqual(101500m, tabA.ValueCurrent, "TabA PnL");
            AssertEqual(249500m, tabB.ValueCurrent, "TabB PnL");
            AssertEqual(1001000m, server.Portfolios[0].ValueCurrent, "Aggregate PnL");
        }

        private static void TestOrdinalCase()
        {
            TesterServer server = CreateServer();
            Dictionary<string, decimal> cfg = new Dictionary<string, decimal>(StringComparer.Ordinal)
            {
                ["TabA"] = 100000m,
                ["taba"] = 200000m
            };

            InvokeVoid(server, "ConfigureTabCapital", new[] { typeof(Dictionary<string, decimal>) }, new object[] { cfg });
            InvokeVoid(server, "ResetTabAccounts", Type.EmptyTypes, Array.Empty<object>());

            Portfolio upper = Invoke<Portfolio>(server, "AccountForTab", new[] { typeof(string) }, new object[] { "TabA" });
            Portfolio lower = Invoke<Portfolio>(server, "AccountForTab", new[] { typeof(string) }, new object[] { "taba" });
            AssertEqual(100000m, upper.ValueCurrent, "Upper TabA");
            AssertEqual(200000m, lower.ValueCurrent, "Lower taba");
        }

        private static void TestUnknownTab()
        {
            TesterServer server = CreateServer(100000m);
            InvokeVoid(server, "ConfigureTabCapital", new[] { typeof(Dictionary<string, decimal>) }, new object[] { new Dictionary<string, decimal> { ["TabA"] = 50000m } });
            InvokeVoid(server, "ResetTabAccounts", Type.EmptyTypes, Array.Empty<object>());

            Portfolio unknown = Invoke<Portfolio>(server, "AccountForTab", new[] { typeof(string) }, new object[] { "OtherTab" });
            AssertEqual(null, unknown, "Unknown tab account");

            InvokeVoid(server, "AddProfit", new[] { typeof(decimal), typeof(string) }, new object[] { 300m, "OtherTab" });
            AssertEqual(100300m, server.Portfolios[0].ValueCurrent, "Aggregate updated");
            AssertEqual(50000m, Invoke<Portfolio>(server, "AccountForTab", new[] { typeof(string) }, new object[] { "TabA" }).ValueCurrent, "TabA untouched");
        }

        private static void TestProfitMarketDisabled()
        {
            TesterServer server = CreateServer(100000m);
            SetField(server, "_profitMarketIsOn", false);
            InvokeVoid(server, "ConfigureTabCapital", new[] { typeof(Dictionary<string, decimal>) }, new object[] { new Dictionary<string, decimal> { ["TabA"] = 50000m } });
            InvokeVoid(server, "ResetTabAccounts", Type.EmptyTypes, Array.Empty<object>());

            InvokeVoid(server, "AddProfit", new[] { typeof(decimal), typeof(string) }, new object[] { 999m, "TabA" });
            AssertEqual(100000m, server.Portfolios[0].ValueCurrent, "Aggregate unchanged when ProfitMarketIsOn=false");
            AssertEqual(50000m, Invoke<Portfolio>(server, "AccountForTab", new[] { typeof(string) }, new object[] { "TabA" }).ValueCurrent, "TabA unchanged when ProfitMarketIsOn=false");
        }

        private static void TestRepeatedReset()
        {
            TesterServer server = CreateServer();
            InvokeVoid(server, "ConfigureTabCapital", new[] { typeof(Dictionary<string, decimal>) }, new object[] { new Dictionary<string, decimal> { ["TabA"] = 50000m } });
            InvokeVoid(server, "ResetTabAccounts", Type.EmptyTypes, Array.Empty<object>());

            Portfolio tabA = Invoke<Portfolio>(server, "AccountForTab", new[] { typeof(string) }, new object[] { "TabA" });
            InvokeVoid(server, "AddProfit", new[] { typeof(decimal), typeof(string) }, new object[] { 2500m, "TabA" });
            InvokeVoid(server, "ChangePosition", new[] { typeof(Order) }, new object[] { new Order { SecurityNameCode = "GAZP", Side = Side.Buy, Volume = 3m, PortfolioNumber = tabA.Number } });

            InvokeVoid(server, "ResetTabAccounts", Type.EmptyTypes, Array.Empty<object>());
            Portfolio tabAAfter = Invoke<Portfolio>(server, "AccountForTab", new[] { typeof(string) }, new object[] { "TabA" });
            AssertEqual(50000m, tabAAfter.ValueCurrent, "Reset balance");
            AssertEqual(0, tabAAfter.GetPositionOnBoard().Count, "Reset positions");
        }

        private static void TestEmptyClear()
        {
            TesterServer server = CreateServer();
            InvokeVoid(server, "ConfigureTabCapital", new[] { typeof(Dictionary<string, decimal>) }, new object[] { new Dictionary<string, decimal> { ["TabA"] = 50000m } });
            InvokeVoid(server, "ResetTabAccounts", Type.EmptyTypes, Array.Empty<object>());

            InvokeVoid(server, "ConfigureTabCapital", new[] { typeof(Dictionary<string, decimal>) }, new object[] { new Dictionary<string, decimal>() });
            InvokeVoid(server, "ResetTabAccounts", Type.EmptyTypes, Array.Empty<object>());

            AssertEqual(null, Invoke<Portfolio>(server, "AccountForTab", new[] { typeof(string) }, new object[] { "TabA" }), "Cleared account");
            AssertEqual(0, Invoke<Dictionary<string, decimal>>(server, "GetTabBalances", Type.EmptyTypes, Array.Empty<object>()).Count, "Cleared balances");
        }

        private static void TestNullOrEmptyPortfolios()
        {
            TesterServer server = CreateServer(withPortfolio: false);
            InvokeVoid(server, "ConfigureTabCapital", new[] { typeof(Dictionary<string, decimal>) }, new object[] { new Dictionary<string, decimal> { ["TabA"] = 50000m } });
            InvokeVoid(server, "ResetTabAccounts", Type.EmptyTypes, Array.Empty<object>());
            InvokeVoid(server, "AddProfit", new[] { typeof(decimal), typeof(string) }, new object[] { 100m, "TabA" });
            InvokeVoid(server, "ChangePosition", new[] { typeof(Order) }, new object[] { new Order { SecurityNameCode = "SBER", Side = Side.Buy, Volume = 1m, PortfolioNumber = "TesterTab_TabA" } });
            AssertEqual(null, server.GetPortfolioForName("TesterTab_TabA"), "Lookup with null portfolios");

            SetField(server, "_portfolios", new List<Portfolio>());
            InvokeVoid(server, "ResetTabAccounts", Type.EmptyTypes, Array.Empty<object>());
            InvokeVoid(server, "AddProfit", new[] { typeof(decimal), typeof(string) }, new object[] { 100m, "TabA" });
            InvokeVoid(server, "ChangePosition", new[] { typeof(Order) }, new object[] { new Order { SecurityNameCode = "SBER", Side = Side.Buy, Volume = 1m, PortfolioNumber = "TesterTab_TabA" } });
            AssertEqual(null, server.GetPortfolioForName("TesterTab_TabA"), "Lookup with empty portfolios");
        }

        private static void TestConfigureValidation()
        {
            TesterServer server = CreateServer();
            AssertConfigureThrowsArgumentException(server, null, "null dictionary");
            AssertConfigureThrowsArgumentException(server, new Dictionary<string, decimal> { [""] = 100m }, "empty key");
            AssertConfigureThrowsArgumentException(server, new Dictionary<string, decimal> { ["  "] = 100m }, "whitespace key");
            AssertConfigureThrowsArgumentException(server, new Dictionary<string, decimal> { ["TabA"] = 0m }, "zero capital");
            AssertConfigureThrowsArgumentException(server, new Dictionary<string, decimal> { ["TabA"] = -5m }, "negative capital");
        }

        private static void TestDefensiveCopies()
        {
            TesterServer server = CreateServer();
            Dictionary<string, decimal> input = new Dictionary<string, decimal>(StringComparer.Ordinal) { ["TabA"] = 50000m };
            InvokeVoid(server, "ConfigureTabCapital", new[] { typeof(Dictionary<string, decimal>) }, new object[] { input });
            input["TabA"] = 1m;
            AssertEqual(50000m, GetProp<Dictionary<string, decimal>>(server, "NextTabCapital")["TabA"], "Input mutation ignored");

            Dictionary<string, decimal> snapshot = GetProp<Dictionary<string, decimal>>(server, "NextTabCapital");
            snapshot["TabA"] = 2m;
            AssertEqual(50000m, GetProp<Dictionary<string, decimal>>(server, "NextTabCapital")["TabA"], "Returned NextTabCapital copy");

            InvokeVoid(server, "ResetTabAccounts", Type.EmptyTypes, Array.Empty<object>());
            Dictionary<string, decimal> balances = Invoke<Dictionary<string, decimal>>(server, "GetTabBalances", Type.EmptyTypes, Array.Empty<object>());
            balances["TabA"] = 3m;
            AssertEqual(50000m, Invoke<Dictionary<string, decimal>>(server, "GetTabBalances", Type.EmptyTypes, Array.Empty<object>())["TabA"], "Returned balances copy");
        }

        private static void TestGetPortfolioForName()
        {
            TesterServer server = CreateServer();
            InvokeVoid(server, "ConfigureTabCapital", new[] { typeof(Dictionary<string, decimal>) }, new object[] { new Dictionary<string, decimal> { ["TabA"] = 75000m } });
            InvokeVoid(server, "ResetTabAccounts", Type.EmptyTypes, Array.Empty<object>());

            Portfolio found = server.GetPortfolioForName("TesterTab_TabA");
            AssertEqual(75000m, found.ValueCurrent, "Found TesterTab_TabA");
            AssertEqual(null, server.GetPortfolioForName("TesterTab_Missing"), "Missing TesterTab_ returns null");
        }

        #endregion
    }
}
