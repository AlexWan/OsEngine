// bug-1252 TZ unit harness (test-only, local).
// U1 and U5 are the RED core: on the base, an empty On-set fires
// data_set_load_completed_event with percent=0 and caches finished=true.
// The fix gates the set event behind OsDataSet.HasSecuritiesWithLoaders().
// U2, U3, U4 are behaviour pins that must hold on base and on the fix.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using OsEngine.Entity;
using OsEngine.OsData;

namespace Units1252
{
    internal static class Units1252
    {
        private static int _fail;
        private static int _pass;

        private static int Main()
        {
            AppDomain.CurrentDomain.UnhandledException += (sender, args) =>
            {
                Console.WriteLine("FATAL unhandled: " + args.ExceptionObject);
                Environment.Exit(97);
            };

            Run("U1_EmptySet_On_NoSetEvent", TestU1);
            Run("U2_InProgressSet_NoFire", TestU2);
            Run("U3_CompletedSet_NoRepeat", TestU3);
            Run("U4_CompletedBeforeWatcher_SingleFire", TestU4);
            Run("U5_SecurityWithoutLoaders_NoSetEvent", TestU5);

            Console.WriteLine("==== pass=" + _pass + " fail=" + _fail + " ====");
            return _fail;
        }

        private static void Run(string id, Action body)
        {
            Console.WriteLine("---- " + id + " ----");
            try
            {
                body();
                _pass++;
                Console.WriteLine("RESULT " + id + " PASS");
            }
            catch (Exception error)
            {
                _fail++;
                Exception inner = error is TargetInvocationException ? error.InnerException ?? error : error;
                Console.WriteLine("RESULT " + id + " FAIL - " + inner.GetType().Name + ": " + inner.Message);
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition)
            {
                throw new Exception(message);
            }
        }

        // ---- seam ----

        private static readonly Type MasterType = typeof(OsDataMaster);
        private static readonly Type DataSetType = typeof(OsDataSet);
        private static readonly Type LoaderType = typeof(SecurityTfLoader);
        private static readonly Type PieType = typeof(DataPie);

        private static object GetField(object target, Type type, string name)
        {
            FieldInfo field = type.GetField(name,
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (field == null)
            {
                throw new Exception("field not found: " + type.Name + "." + name);
            }
            return field.GetValue(target);
        }

        private static void SetField(object target, Type type, string name, object value)
        {
            FieldInfo field = type.GetField(name,
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (field == null)
            {
                throw new Exception("field not found: " + type.Name + "." + name);
            }
            field.SetValue(target, value);
        }

        // Uninitialized OsDataMaster with the fields CheckLoadCompletedStates
        // dereferences seeded explicitly (lesson BUG-0117: GetUninitializedObject
        // skips field initializers, so both lockers and both edge-state
        // dictionaries must be injected before the first call).
        private static object CreateMaster(List<OsDataSet> sets, Action<string, decimal> setEvent)
        {
            object master = FormatterServices.GetUninitializedObject(MasterType);

            SetField(master, MasterType, "_setsLocker", new object());
            SetField(master, MasterType, "_loadEventsLocker", new object());
            SetField(master, MasterType, "_setLoadCompletedStates", new Dictionary<string, bool>());
            SetField(master, MasterType, "_securityLoadCompletedStates", new Dictionary<string, bool>());
            SetField(master, MasterType, "Sets", sets);
            SetField(master, MasterType, "_setLoadCompleted", setEvent);

            return master;
        }

        private static void InvokeCheck(object master)
        {
            MethodInfo check = MasterType.GetMethod(
                "CheckLoadCompletedStates", BindingFlags.Instance | BindingFlags.NonPublic);
            if (check == null)
            {
                throw new Exception("CheckLoadCompletedStates not found on OsDataMaster");
            }
            check.Invoke(master, null);
        }

        // OsDataSet without ctor: no Load(), no WorkerArea thread, no disk I/O.
        // Every field the poller touches is seeded explicitly.
        private static OsDataSet CreateSet(string setName, DataSetState regime)
        {
            OsDataSet set = (OsDataSet)FormatterServices.GetUninitializedObject(DataSetType);
            set.SetName = setName;
            set.BaseSettings = new SettingsToLoadSecurity();
            set.BaseSettings.Regime = regime;
            set.SecuritiesLoad = new List<SecurityToLoad>();
            return set;
        }

        private static SecurityToLoad CreateSecurity(string secName)
        {
            SecurityToLoad security = new SecurityToLoad();
            security.SecName = secName;
            return security;
        }

        // Loader with totalPieCount pies (loadedPieCount of them in Load
        // state) and the given loader Status, built without ctors
        // (the real ctor CreatePaths does disk I/O).
        private static SecurityTfLoader CreateLoader(
            SecurityToLoad security, TimeFrame frame, int totalPieCount, int loadedPieCount, string loaderStatus)
        {
            SecurityTfLoader loader = (SecurityTfLoader)FormatterServices.GetUninitializedObject(LoaderType);
            loader.TimeFrame = frame;

            List<DataPie> pies = new List<DataPie>();
            for (int i = 0; i < totalPieCount; i++)
            {
                // The string ctor only stores the path field; no disk I/O.
                DataPie pie = new DataPie(".");
                if (i < loadedPieCount)
                {
                    SetField(pie, PieType, "Status", ParseEnum(PieType, "DataPieStatus", "Load"));
                }
                pies.Add(pie);
            }
            SetField(loader, LoaderType, "DataPies", pies);

            SetField(loader, LoaderType, "Status", ParseEnum(LoaderType, "SecurityLoadStatus", loaderStatus));
            security.SecLoaders.Add(loader);
            return loader;
        }

        private static object ParseEnum(Type anchor, string enumSimpleName, string name)
        {
            Type enumType = anchor.Assembly.GetType("OsEngine.OsData." + enumSimpleName, true);
            return Enum.Parse(enumType, name);
        }

        private static object SetCachedState(object master, string setName)
        {
            Dictionary<string, bool> states =
                (Dictionary<string, bool>)GetField(master, MasterType, "_setLoadCompletedStates");
            bool state;
            return states.TryGetValue(setName, out state) ? (object)state : null;
        }

        // ---- tests ----

        // U1: an empty set in Regime=On must not fire the set-completed event.
        // Base defect (RED): vacuum truth of IsLoadFinished fires once with
        // percent=0 and caches finished=true, killing the real completion event.
        private static void TestU1()
        {
            List<Fire> fires = new List<Fire>();
            object master = CreateMaster(
                new List<OsDataSet> { CreateSet("bug1252-u1-empty", DataSetState.On) },
                Capture(fires));

            InvokeCheck(master);

            Console.WriteLine("  fires=" + Describe(fires));
            Assert(fires.Count == 0,
                "empty On-set must not fire the set-completed event, fires=" + Describe(fires));

            Assert(SetCachedState(master, "bug1252-u1-empty") == null,
                "empty set must not cache finished=true in the edge cache, cached=" +
                    SetCachedState(master, "bug1252-u1-empty"));
        }

        // U2: one security with one in-progress loader (Status=Loading, 4 pies,
        // 1 loaded). Pin: in-progress sets never fire, and the setup really has
        // work to do (PiecesToLoad() > 0, TZ note Z2), so a firing set carries
        // a non-zero real percent.
        private static void TestU2()
        {
            OsDataSet set = CreateSet("bug1252-u2-loading", DataSetState.On);
            SecurityToLoad security = CreateSecurity("TESTER-U2");
            set.SecuritiesLoad.Add(security);
            SecurityTfLoader loader = CreateLoader(security, TimeFrame.Hour1, 4, 1, "Loading");

            List<Fire> fires = new List<Fire>();
            object master = CreateMaster(new List<OsDataSet> { set }, Capture(fires));

            InvokeCheck(master);

            Console.WriteLine("  fires=" + Describe(fires) +
                " pieces=" + security.PiecesToLoad() +
                " loaderPercent=" + loader.PercentLoad() +
                " setIsLoadFinished=" + set.IsLoadFinished());
            Assert(security.PiecesToLoad() > 0, "setup must have pieces to load");
            Assert(fires.Count == 0,
                "in-progress set (Status=Loading) must not fire, fires=" + Describe(fires));
        }

        // U3: completed non-empty set fires exactly once, percent is real
        // (2 of 4 loaded pies = 50), and a repeated tick does not re-fire.
        private static void TestU3()
        {
            OsDataSet set = CreateSet("bug1252-u3-done", DataSetState.On);
            SecurityToLoad security = CreateSecurity("TESTER-U3");
            set.SecuritiesLoad.Add(security);
            SecurityTfLoader loader = CreateLoader(security, TimeFrame.Hour1, 4, 2, "Load");

            List<Fire> fires = new List<Fire>();
            object master = CreateMaster(new List<OsDataSet> { set }, Capture(fires));

            InvokeCheck(master);
            InvokeCheck(master);

            Console.WriteLine("  fires=" + Describe(fires) +
                " loaderPercent=" + loader.PercentLoad() +
                " setPercent=" + set.PercentLoad());
            Assert(fires.Count == 1,
                "completed set must fire exactly once over two ticks, fires=" + Describe(fires));
            Assert(fires.Count == 1 && fires[0].Percent == 50m,
                "event percent must be real (loaded/total = 2/4 = 50), fires=" + Describe(fires));
        }

        // U4: BC pin. A set completed before the watcher (empty edge cache,
        // e.g. data completed before the events thread started) fires once.
        // This behaviour must be identical on base and on the fix.
        private static void TestU4()
        {
            OsDataSet set = CreateSet("bug1252-u4-bc", DataSetState.On);
            SecurityToLoad security = CreateSecurity("TESTER-U4");
            set.SecuritiesLoad.Add(security);
            CreateLoader(security, TimeFrame.Hour1, 2, 2, "Load");

            List<Fire> fires = new List<Fire>();
            object master = CreateMaster(new List<OsDataSet> { set }, Capture(fires));

            InvokeCheck(master);

            Console.WriteLine("  fires=" + Describe(fires));
            Assert(fires.Count == 1,
                "set completed before watcher must fire exactly once, fires=" + Describe(fires));
        }

        // U5: set with one security whose SecLoaders list is empty must not
        // fire. Base defect (RED): IsLoadFinished skips such security and
        // returns true, so the event comes with percent=0.
        private static void TestU5()
        {
            OsDataSet set = CreateSet("bug1252-u5-noloaders", DataSetState.On);
            set.SecuritiesLoad.Add(CreateSecurity("TESTER-U5"));

            List<Fire> fires = new List<Fire>();
            object master = CreateMaster(new List<OsDataSet> { set }, Capture(fires));

            InvokeCheck(master);

            Console.WriteLine("  fires=" + Describe(fires) +
                " setIsLoadFinished=" + set.IsLoadFinished());
            Assert(fires.Count == 0,
                "security without loaders must not fire the set-completed event, fires=" +
                    Describe(fires));
        }

        // ---- helpers ----

        private class Fire
        {
            public string SetName;
            public decimal Percent;
        }

        private static Action<string, decimal> Capture(List<Fire> fires)
        {
            return (setName, percent) =>
            {
                Fire fire = new Fire();
                fire.SetName = setName;
                fire.Percent = percent;
                fires.Add(fire);
            };
        }

        private static string Describe(List<Fire> fires)
        {
            if (fires.Count == 0)
            {
                return "0";
            }
            string[] parts = new string[fires.Count];
            for (int i = 0; i < fires.Count; i++)
            {
                parts[i] = "{" + fires[i].SetName + "@" + fires[i].Percent + "}";
            }
            return fires.Count + " " + string.Join(" ", parts);
        }
    }
}
