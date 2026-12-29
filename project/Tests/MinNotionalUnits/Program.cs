/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

using System;
using System.Reflection;
using OsEngine.Entity;

namespace OsEngine.MinNotional.Units
{
    public static class Program
    {
        public static int Main()
        {
            int passed = 0;
            int failed = 0;

            try
            {
                RunTest("Disabled when MinNotional <= 0", TestDisabled, ref passed, ref failed);
                RunTest("Below, exact boundary and above MinNotional", TestThresholds, ref passed, ref failed);
                RunTest("Lot <= 0 treated as 1 and Lot > 1 multiplies notional", TestLots, ref passed, ref failed);
                RunTest("Non-positive price or volume rejected when enabled", TestNonPositiveRejected, ref passed, ref failed);
                RunTest("ParseMinNotional handles empty, garbage, negative and valid values", TestParse, ref passed, ref failed);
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

        private static bool InvokeMeets(Security sec, decimal price, decimal volume)
        {
            MethodInfo method = typeof(Security).GetMethod("MeetsMinNotional", BindingFlags.NonPublic | BindingFlags.Instance);
            if (method == null)
            {
                throw new InvalidOperationException("Security.MeetsMinNotional not found");
            }

            return (bool)method.Invoke(sec, new object[] { price, volume });
        }

        private static decimal InvokeParse(string raw)
        {
            MethodInfo method = typeof(Security).GetMethod("ParseMinNotional", BindingFlags.NonPublic | BindingFlags.Static);
            if (method == null)
            {
                throw new InvalidOperationException("Security.ParseMinNotional not found");
            }

            return (decimal)method.Invoke(null, new object[] { raw });
        }

        private static void AssertTrue(bool value, string message)
        {
            if (!value)
            {
                throw new InvalidOperationException(message);
            }
        }

        private static void TestDisabled()
        {
            Security s0 = new Security { Lot = 1, MinNotional = 0 };
            Security sNeg = new Security { Lot = 1, MinNotional = -50 };
            AssertTrue(InvokeMeets(s0, 1, 1), "MinNotional=0 must allow order");
            AssertTrue(InvokeMeets(sNeg, 0, 0), "Negative MinNotional must disable check");
        }

        private static void TestThresholds()
        {
            Security sec = new Security { Lot = 1, MinNotional = 100 };
            AssertTrue(!InvokeMeets(sec, 99.99m, 1), "Below threshold must be rejected");
            AssertTrue(InvokeMeets(sec, 100m, 1), "Exact boundary must pass");
            AssertTrue(InvokeMeets(sec, 100.01m, 1), "Above threshold must pass");
        }

        private static void TestLots()
        {
            Security zeroLot = new Security { Lot = 0, MinNotional = 100 };
            AssertTrue(InvokeMeets(zeroLot, 100m, 1), "Lot=0 must behave as 1");
            AssertTrue(!InvokeMeets(zeroLot, 99m, 1), "Lot=0 below threshold must fail");

            Security twoLot = new Security { Lot = 2, MinNotional = 100 };
            AssertTrue(InvokeMeets(twoLot, 50m, 1), "Lot=2 must multiply notional to 100");
        }

        private static void TestNonPositiveRejected()
        {
            Security sec = new Security { Lot = 1, MinNotional = 100 };
            AssertTrue(!InvokeMeets(sec, 0m, 10m), "Zero price must fail");
            AssertTrue(!InvokeMeets(sec, 10m, 0m), "Zero volume must fail");
            AssertTrue(!InvokeMeets(sec, -100m, -2m), "Two negatives must NOT pass MinNotional");
        }

        private static void TestParse()
        {
            AssertTrue(InvokeParse(null) == 0m, "null must parse as 0");
            AssertTrue(InvokeParse("") == 0m, "empty must parse as 0");
            AssertTrue(InvokeParse("abc") == 0m, "garbage must parse as 0");
            AssertTrue(InvokeParse("-10") == 0m, "negative must parse as 0");
            AssertTrue(InvokeParse("50,5") == 0m, "comma must not be parsed as thousands separator");
            AssertTrue(InvokeParse("50.5") == 50.5m, "valid decimal must parse");
            AssertTrue(InvokeParse(" 1000 ") == 1000m, "trimmed integer must parse");
        }
    }
}
