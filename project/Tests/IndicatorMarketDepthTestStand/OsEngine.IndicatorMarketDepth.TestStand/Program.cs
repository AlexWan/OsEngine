/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using OsEngine.IndicatorMarketDepth.TestStand.Tests;

namespace OsEngine.IndicatorMarketDepth.TestStand
{
    class Program
    {
        private static readonly List<string> _moduleCatalog = new List<string>();

        private static readonly HashSet<string> _matchedTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private static string _moduleFilter = string.Empty;

        static int Main(string[] args)
        {
            try
            {
                Console.OutputEncoding = Encoding.UTF8;
            }
            catch
            {
                // ignore
            }

            string logPath = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                $"indicator-market-depth-test-stand-{DateTime.Now:yyyyMMdd-HHmmss}.log");

            StreamWriter fileWriter = null;
            TextWriter originalOut = null;

            try
            {
                originalOut = Console.Out;
                fileWriter = new StreamWriter(logPath, false, Encoding.UTF8) { AutoFlush = true };
                Console.SetOut(new MultiTextWriter(originalOut, fileWriter));

                Console.WriteLine($"Log file: {logPath}");

                int failed = RunTestStand(args);
                return failed > 0 ? 1 : 0;
            }
            catch (Exception error)
            {
                Console.WriteLine($"Test stand failed: {error}");
                return 1;
            }
            finally
            {
                if (originalOut != null)
                {
                    try
                    {
                        Console.SetOut(originalOut);
                    }
                    catch
                    {
                        // ignore
                    }
                }

                fileWriter?.Dispose();
            }
        }

        private static int RunTestStand(string[] args)
        {
            StandOptions? options = ParseOptions(args);

            if (options == null)
            {
                return 1;
            }

            List<string> filterTokens = SplitFilterTokens(options.ModuleFilter);

            if (string.IsNullOrEmpty(options.ModuleFilter) == false && filterTokens.Count == 0)
            {
                Console.WriteLine("Module filter error: module filter contains no module names.");
                return 1;
            }

            if (string.IsNullOrEmpty(options.Robot) && FilterRequestsModule(filterTokens, "Smoke"))
            {
                Console.WriteLine("Module filter error: module 'Smoke' requires --robot <StrategyName>.");
                return 1;
            }

            if (!File.Exists(options.OsEnginePath))
            {
                throw new FileNotFoundException($"OsEngine.exe not found: {options.OsEnginePath}");
            }

            using (OsEngineProcessController processController = new OsEngineProcessController(options.OsEnginePath, options.Port, options.ApiKey))
            {
                processController.Restart(options.OsEngineArgs, TimeSpan.FromSeconds(options.TimeoutSeconds));

                McpApiClient client = processController.Client
                    ?? throw new InvalidOperationException("MCP client is not available after restart");

                Console.WriteLine("Running tests...");
                Console.WriteLine($"Module filter: {options.ModuleFilter}");
                Console.WriteLine($"Indicators: {string.Join(", ", options.Indicators)}");
                Console.WriteLine();

                TestContext context = new TestContext(client, processController, options.OsEnginePath, options.Port, options.ApiKey, options.TimeoutSeconds)
                {
                    Security = options.Security,
                    DateFrom = options.DateFrom,
                    DateTo = options.DateTo,
                    MinDataDays = options.MinDataDays
                };

                context.PrintHeader();

                Stopwatch stopwatch = Stopwatch.StartNew();

                RunAllTests(context, options);

                stopwatch.Stop();
                context.PrintSummary(stopwatch.Elapsed);

                return context.Failed;
            }
        }

        private static void RunAllTests(TestContext context, StandOptions options)
        {
            _moduleFilter = options.ModuleFilter ?? string.Empty;
            _matchedTokens.Clear();

            RunModule(context, 1, "Data", () => new DataPreparation(context).PrepareSet());

            int number = 2;

            foreach (string indicator in options.Indicators)
            {
                string indicatorName = indicator;
                RunModule(context, number, indicatorName, () => new IndicatorModule(context, indicatorName).Run());
                number++;
            }

            RunModule(context, number, "RobotLayer", () => new RobotLayerModule(context).Run());
            number++;

            RunModule(context, number, "ScreenerLayer", () => new ScreenerLayerModule(context).Run());
            number++;

            if (string.IsNullOrEmpty(options.Robot) == false)
            {
                Dictionary<string, object> botParams = ParseBotParams(options.Params);
                RunModule(context, number, "Smoke", () => new RobotsModule(context, options.Robot, botParams).Run());
                number++;
            }

            if (_moduleFilter.Length > 0)
            {
                List<string> unmatched = new List<string>();
                HashSet<string> reported = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (string token in SplitFilterTokens(_moduleFilter))
                {
                    if (_matchedTokens.Contains(token) == false && reported.Add(token))
                    {
                        unmatched.Add(token);
                    }
                }

                if (unmatched.Count > 0)
                {
                    Console.WriteLine($"Module filter error: no module matched: {string.Join(", ", unmatched)}. Available modules:");

                    foreach (string entry in _moduleCatalog)
                    {
                        Console.WriteLine(entry);
                    }

                    context.RecordFail("ModuleFilter", "Filter", "no module matched: " + string.Join(", ", unmatched));
                }
            }
        }

        private static List<string> SplitFilterTokens(string filter)
        {
            List<string> tokens = new List<string>();

            if (string.IsNullOrEmpty(filter))
            {
                return tokens;
            }

            foreach (string raw in filter.Split(','))
            {
                string token = raw.Trim();

                if (token.Length > 0)
                {
                    tokens.Add(token);
                }
            }

            return tokens;
        }

        private static bool FilterRequestsModule(List<string> tokens, string name)
        {
            foreach (string token in tokens)
            {
                if (string.Equals(token, name, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static Dictionary<string, object> ParseBotParams(string raw)
        {
            Dictionary<string, object> result = new Dictionary<string, object>();

            if (string.IsNullOrWhiteSpace(raw))
            {
                return result;
            }

            string[] parts = raw.Split(',');

            foreach (string part in parts)
            {
                string[] kv = part.Split('=');

                if (kv.Length != 2)
                {
                    continue;
                }

                string key = kv[0].Trim();
                string value = kv[1].Trim();

                int intValue;

                if (int.TryParse(value, out intValue))
                {
                    result[key] = intValue;
                    continue;
                }

                decimal decimalValue;

                if (decimal.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out decimalValue))
                {
                    result[key] = decimalValue;
                    continue;
                }

                result[key] = value;
            }

            return result;
        }

        private static void RunModule(TestContext context, int number, string name, Action run)
        {
            _moduleCatalog.Add($" {number,2}. {name}");

            if (_moduleFilter.Length > 0 && ModuleMatches(_moduleFilter, number, name) == false)
            {
                return;
            }

            Console.WriteLine($"[Module {number}] {name}");

            try
            {
                run();
            }
            catch (Exception error)
            {
                Console.WriteLine($"[{name}] Module failed: {error.Message}");
                context.RecordFail(name, "Module", error.Message);
            }
        }

        private static bool ModuleMatches(string filter, int number, string name)
        {
            bool matched = false;

            foreach (string token in SplitFilterTokens(filter))
            {
                bool hit;

                if (int.TryParse(token, out int moduleNumber))
                {
                    hit = moduleNumber == number;
                }
                else
                {
                    hit = string.Equals(name, token, StringComparison.OrdinalIgnoreCase);
                }

                if (hit)
                {
                    // Unmatched reporting reads every match back from _matchedTokens; an early stop would lose tokens.
                    _matchedTokens.Add(token);
                    matched = true;
                }
            }

            return matched;
        }

        private static StandOptions? ParseOptions(string[] args)
        {
            StandOptions options = new StandOptions
            {
                OsEnginePath = Path.GetFullPath(Path.Combine(
                    AppDomain.CurrentDomain.BaseDirectory,
                    "..", "..", "..", "..", "..", "..",
                    "OsEngine", "bin", "Debug", "OsEngine.exe")),
                Port = 6500,
                ApiKey = "osengine-mcp-default-key",
                TimeoutSeconds = 60,
                NoWait = false,
                OsEngineArgs = "-testerlight",
                Indicators = new List<string> { "OrderBookImbalance", "DepthVolume", "Spread", "DeltaCvd", "SpeedOfTape", "Rvol" },
                Security = "SBER"
            };

            options.DateTo = DateTime.Now.Date.AddDays(-2);

            while (options.DateTo.DayOfWeek == DayOfWeek.Saturday || options.DateTo.DayOfWeek == DayOfWeek.Sunday)
            {
                options.DateTo = options.DateTo.AddDays(-1);
            }

            options.DateFrom = options.DateTo.AddDays(-14);
            options.MinDataDays = 3;

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];

                switch (arg)
                {
                    case "--os-engine-path":
                        if (i + 1 >= args.Length)
                        {
                            Console.WriteLine($"Argument error: option {arg} requires a value.");
                            return null;
                        }
                        options.OsEnginePath = args[++i];
                        break;
                    case "--port":
                        if (i + 1 >= args.Length)
                        {
                            Console.WriteLine($"Argument error: option {arg} requires a value.");
                            return null;
                        }
                        options.Port = int.Parse(args[++i]);
                        break;
                    case "--api-key":
                        if (i + 1 >= args.Length)
                        {
                            Console.WriteLine($"Argument error: option {arg} requires a value.");
                            return null;
                        }
                        options.ApiKey = args[++i];
                        break;
                    case "--timeout":
                        if (i + 1 >= args.Length)
                        {
                            Console.WriteLine($"Argument error: option {arg} requires a value.");
                            return null;
                        }
                        options.TimeoutSeconds = int.Parse(args[++i]);
                        break;
                    case "--no-wait":
                        options.NoWait = true;
                        break;
                    case "--module":
                        if (i + 1 >= args.Length)
                        {
                            Console.WriteLine($"Argument error: option {arg} requires a value.");
                            return null;
                        }
                        options.ModuleFilter = args[++i];
                        break;
                    case "--indicator":
                        if (i + 1 >= args.Length)
                        {
                            Console.WriteLine($"Argument error: option {arg} requires a value.");
                            return null;
                        }
                        options.Indicators = new List<string> { args[++i] };
                        break;
                    case "--security":
                        if (i + 1 >= args.Length)
                        {
                            Console.WriteLine($"Argument error: option {arg} requires a value.");
                            return null;
                        }
                        options.Security = args[++i];
                        break;
                    case "--data-from":
                        if (i + 1 >= args.Length)
                        {
                            Console.WriteLine($"Argument error: option {arg} requires a value.");
                            return null;
                        }
                        options.DateFrom = DateTime.Parse(args[++i]);
                        break;
                    case "--data-to":
                        if (i + 1 >= args.Length)
                        {
                            Console.WriteLine($"Argument error: option {arg} requires a value.");
                            return null;
                        }
                        options.DateTo = DateTime.Parse(args[++i]);
                        break;
                    case "--min-data-days":
                        if (i + 1 >= args.Length)
                        {
                            Console.WriteLine($"Argument error: option {arg} requires a value.");
                            return null;
                        }
                        options.MinDataDays = int.Parse(args[++i]);
                        break;
                    case "--robot":
                        if (i + 1 >= args.Length)
                        {
                            Console.WriteLine($"Argument error: option {arg} requires a value.");
                            return null;
                        }
                        options.Robot = args[++i];
                        break;
                    case "--params":
                        if (i + 1 >= args.Length)
                        {
                            Console.WriteLine($"Argument error: option {arg} requires a value.");
                            return null;
                        }
                        options.Params = args[++i];
                        break;
                    default:
                        Console.WriteLine($"Argument error: unknown option {arg}.");
                        return null;
                }
            }

            return options;
        }
    }

    public class StandOptions
    {
        public string OsEnginePath = string.Empty;
        public int Port;
        public string ApiKey = string.Empty;
        public int TimeoutSeconds;
        public bool NoWait;
        public string OsEngineArgs = string.Empty;
        public List<string> Indicators = new List<string>();
        public string Security = string.Empty;
        public DateTime DateFrom;
        public DateTime DateTo;
        public int MinDataDays;
        public string Robot = string.Empty;
        public string Params = string.Empty;
        public string ModuleFilter = string.Empty;
    }

    public class MultiTextWriter : TextWriter
    {
        private readonly TextWriter _primary;

        private readonly TextWriter _secondary;

        public MultiTextWriter(TextWriter primary, TextWriter secondary)
        {
            _primary = primary;
            _secondary = secondary;
        }

        public override Encoding Encoding => _primary.Encoding;

        public override void Write(char value)
        {
            _primary.Write(value);
            _secondary.Write(value);
        }

        public override void WriteLine(string value)
        {
            _primary.WriteLine(value);
            _secondary.WriteLine(value);
        }

        public override void Flush()
        {
            _primary.Flush();
            _secondary.Flush();
        }
    }
}
