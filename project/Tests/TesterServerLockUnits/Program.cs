/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using OsEngine.Entity;
using OsEngine.Market.Servers.Tester;

namespace OsEngine.TesterServer.LockUnits
{
    public static class Program
    {
        public static int Main()
        {
            int passed = 0;
            int failed = 0;

            try
            {
                RunTest("TryWaitOrdersLockForStart returns false while locked", TestWaitTimesOut, ref passed, ref failed);
                RunTest("TryWaitOrdersLockForStart returns true after unlock", TestWaitSucceedsWhenFree, ref passed, ref failed);
                RunTest("TryClearOrdersForStart preserves OrdersActive on timeout", TestClearPreservesOrdersOnTimeout, ref passed, ref failed);
                RunTest("TryClearOrdersForStart clears OrdersActive after unlock", TestClearRemovesOrdersWhenFree, ref passed, ref failed);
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

        private static object CreateUninitializedTester(out object locker, out List<Order> orders)
        {
            Type serverType = typeof(Market.Servers.Tester.TesterServer);
            object server = RuntimeHelpers.GetUninitializedObject(serverType);
            locker = new object();
            orders = new List<Order>();
            orders.Add(new Order { NumberUser = 1 });

            FieldInfo lockerField = serverType.GetField("_ordersActiveLocker", BindingFlags.NonPublic | BindingFlags.Instance);
            FieldInfo ordersField = serverType.GetField("OrdersActive", BindingFlags.NonPublic | BindingFlags.Instance);
            if (lockerField == null || ordersField == null)
            {
                throw new InvalidOperationException("TesterServer fields _ordersActiveLocker or OrdersActive not found");
            }

            lockerField.SetValue(server, locker);
            ordersField.SetValue(server, orders);
            return server;
        }

        private static bool InvokeBoolMethod(object server, string methodName, int timeoutMs)
        {
            MethodInfo method = server.GetType().GetMethod(methodName, BindingFlags.NonPublic | BindingFlags.Instance);
            if (method == null)
            {
                throw new InvalidOperationException($"Method {methodName} not found on TesterServer");
            }

            object result = method.Invoke(server, new object[] { timeoutMs });
            return (bool)result;
        }

        private static void TestWaitTimesOut()
        {
            object locker;
            List<Order> orders;
            object server = CreateUninitializedTester(out locker, out orders);

            ManualResetEventSlim locked = new ManualResetEventSlim(false);
            ManualResetEventSlim release = new ManualResetEventSlim(false);
            Thread holder = new Thread(new ThreadStart(delegate
            {
                lock (locker)
                {
                    locked.Set();
                    release.Wait(5000);
                }
            }));
            holder.IsBackground = true;
            holder.Start();
            try
            {
                if (!locked.Wait(2000))
                {
                    throw new InvalidOperationException("Holder thread failed to acquire lock");
                }

                Stopwatch sw = Stopwatch.StartNew();
                bool ok = InvokeBoolMethod(server, "TryWaitOrdersLockForStart", 150);
                sw.Stop();
                if (ok)
                {
                    throw new InvalidOperationException("Expected timeout false while lock is held");
                }

                if (sw.ElapsedMilliseconds > 2000)
                {
                    throw new InvalidOperationException($"Timeout took too long: {sw.ElapsedMilliseconds} ms");
                }
            }
            finally
            {
                release.Set();
                holder.Join(2000);
            }
        }

        private static void TestWaitSucceedsWhenFree()
        {
            object locker;
            List<Order> orders;
            object server = CreateUninitializedTester(out locker, out orders);

            if (!InvokeBoolMethod(server, "TryWaitOrdersLockForStart", 1000))
            {
                throw new InvalidOperationException("Expected true when lock is free");
            }
        }

        private static void TestClearPreservesOrdersOnTimeout()
        {
            object locker;
            List<Order> orders;
            object server = CreateUninitializedTester(out locker, out orders);

            ManualResetEventSlim locked = new ManualResetEventSlim(false);
            ManualResetEventSlim release = new ManualResetEventSlim(false);
            Thread holder = new Thread(new ThreadStart(delegate
            {
                lock (locker)
                {
                    locked.Set();
                    release.Wait(5000);
                }
            }));
            holder.IsBackground = true;
            holder.Start();
            try
            {
                if (!locked.Wait(2000))
                {
                    throw new InvalidOperationException("Holder thread failed to acquire lock");
                }

                bool ok = InvokeBoolMethod(server, "TryClearOrdersForStart", 150);
                if (ok)
                {
                    throw new InvalidOperationException("Expected false when lock is held");
                }

                if (orders.Count != 1)
                {
                    throw new InvalidOperationException($"OrdersActive must remain untouched on timeout, count={orders.Count}");
                }
            }
            finally
            {
                release.Set();
                holder.Join(2000);
            }
        }

        private static void TestClearRemovesOrdersWhenFree()
        {
            object locker;
            List<Order> orders;
            object server = CreateUninitializedTester(out locker, out orders);

            if (!InvokeBoolMethod(server, "TryClearOrdersForStart", 1000))
            {
                throw new InvalidOperationException("Expected true when lock is free");
            }

            if (orders.Count != 0)
            {
                throw new InvalidOperationException($"OrdersActive must be cleared, count={orders.Count}");
            }
        }
    }
}
