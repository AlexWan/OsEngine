/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using OsEngine.Entity;
using OsEngine.Market.Servers.Tester;

namespace OsEngine.TesterTimeFrames.Units
{
    public static class Program
    {
        public static int Main()
        {
            int passed = 0;
            int failed = 0;

            try
            {
                RunTest("CandleFrames sorts unique Candle timeframes by span", TestSortAndDedup, ref passed, ref failed);
                RunTest("CandleFrames skips null, empty names and non-Candle types", TestFilters, ref passed, ref failed);
                RunTest("CandleFrames uses Ordinal case-sensitive grouping", TestOrdinalCase, ref passed, ref failed);
                RunTest("CandleFrames returns empty map for null input", TestNullInput, ref passed, ref failed);
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error.ToString());
                return 2;
            }

            Console.WriteLine($"Total: {passed}/{passed + failed} passed ({failed} failed)");
            return failed == 0 ? 0 : 1;
        }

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
                Console.WriteLine($"FAIL: {name} -> {error.ToString()}");
            }
        }

        private static Dictionary<string, string[]> InvokeCandleFrames(List<SecurityTester> items)
        {
            Type serverType = typeof(TesterServer);
            MethodInfo method = serverType.GetMethod("CandleFrames", BindingFlags.NonPublic | BindingFlags.Static);
            if (method == null)
            {
                throw new InvalidOperationException("TesterServer.CandleFrames not found");
            }

            object result = method.Invoke(null, new object[] { items });
            return (Dictionary<string, string[]>)result;
        }

        private static SecurityTester MakeItem(string name, SecurityTesterDataType dataType, TimeFrame tf, TimeSpan span)
        {
            SecurityTester item = (SecurityTester)RuntimeHelpers.GetUninitializedObject(typeof(SecurityTester));
            item.DataType = dataType;
            item.Security = name == null ? null : new Security { Name = name };
            SetField(item, "_timeFrame", tf);
            item.TimeFrameSpan = span;
            return item;
        }

        private static void SetField(object target, string fieldName, object value)
        {
            FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
            if (field == null)
            {
                throw new InvalidOperationException($"Field {fieldName} not found on {target.GetType().Name}");
            }

            field.SetValue(target, value);
        }

        private static void AssertEqual(string actual, string expected, string message)
        {
            if (!string.Equals(actual, expected, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"{message}: expected '{expected}', got '{actual}'");
            }
        }

        private static void TestSortAndDedup()
        {
            List<SecurityTester> items = new List<SecurityTester>();
            items.Add(MakeItem("SVH4", SecurityTesterDataType.Candle, TimeFrame.Day, TimeSpan.FromDays(1)));
            items.Add(MakeItem("SVH4", SecurityTesterDataType.Candle, TimeFrame.Min5, TimeSpan.FromMinutes(5)));
            items.Add(MakeItem("SVH4", SecurityTesterDataType.Candle, TimeFrame.Day, TimeSpan.FromDays(1)));

            Dictionary<string, string[]> map = InvokeCandleFrames(items);
            if (map.Count != 1 || map["SVH4"].Length != 2)
            {
                throw new InvalidOperationException($"Unexpected grouping count={map.Count}");
            }

            AssertEqual(map["SVH4"][0], "Min5", "First frame must be shortest span");
            AssertEqual(map["SVH4"][1], "Day", "Second frame must be longest span");
        }

        private static void TestFilters()
        {
            List<SecurityTester> items = new List<SecurityTester>();
            items.Add(null);
            items.Add(MakeItem(null, SecurityTesterDataType.Candle, TimeFrame.Min5, TimeSpan.FromMinutes(5)));
            items.Add(MakeItem("", SecurityTesterDataType.Candle, TimeFrame.Min5, TimeSpan.FromMinutes(5)));
            items.Add(MakeItem("SBER", SecurityTesterDataType.Tick, TimeFrame.Tick, TimeSpan.Zero));
            items.Add(MakeItem("GAZP", SecurityTesterDataType.MarketDepth, TimeFrame.MarketDepth, TimeSpan.Zero));
            items.Add(MakeItem("LKOH", SecurityTesterDataType.Candle, TimeFrame.Hour1, TimeSpan.FromHours(1)));

            Dictionary<string, string[]> map = InvokeCandleFrames(items);
            if (map.Count != 1 || !map.ContainsKey("LKOH"))
            {
                throw new InvalidOperationException($"Expected only LKOH, count={map.Count}");
            }
        }

        private static void TestOrdinalCase()
        {
            List<SecurityTester> items = new List<SecurityTester>();
            items.Add(MakeItem("Si", SecurityTesterDataType.Candle, TimeFrame.Min5, TimeSpan.FromMinutes(5)));
            items.Add(MakeItem("SI", SecurityTesterDataType.Candle, TimeFrame.Day, TimeSpan.FromDays(1)));

            Dictionary<string, string[]> map = InvokeCandleFrames(items);
            if (map.Count != 2)
            {
                throw new InvalidOperationException($"Expected Ordinal separation, count={map.Count}");
            }
        }

        private static void TestNullInput()
        {
            Dictionary<string, string[]> map = InvokeCandleFrames(null);
            if (map.Count != 0)
            {
                throw new InvalidOperationException($"Expected empty map for null input, count={map.Count}");
            }
        }
    }
}
