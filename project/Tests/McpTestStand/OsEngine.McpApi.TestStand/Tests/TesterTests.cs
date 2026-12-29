/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace OsEngine.McpApi.TestStand.Tests
{
    /// <summary>
    /// Tests for Tester configuration tools (stages 10.1–10.5).
    /// Covers data, execution, portfolio configuration, robot management and parameters.
    /// </summary>
    public class TesterTests
    {
        private const string Module = "TESTER";
        private const string TestSetName = "McpReleaseSet";

        private readonly TestContext _context;

        public TesterTests(TestContext context)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
        }

        public void RunAll()
        {
            _context.PrintModuleHeader(Module);

            TestStrictSpecsSchema();
            TestOpenMode();
            TestStartRefusalReturnsError();
            TestDataConfiguration();
            TestExecutionConfiguration();
            TestPortfolioConfiguration();
            TestRobotManagement();
            TestRunSimulation();
            TestGetReport();
            TestJournalData();
            TestStatsCoincidence();
            TestScreenerConfiguration();
            TestIndexArbitrage();
            TestPositionSupportScreener();
            TestBotPositionsScreener();
            TestBotPositionsSimple();
            TestPositionSupportUnsupportedTab();
            TestStatusDataExhausted();
        }

        private void TestOpenMode()
        {
            const string method = "terminal_open_mode";
            object request = new { mode = "tester" };

            try
            {
                _context.PrintRequest(Module, method, request);
                string response = _context.Client.ToolsCall(method, request);
                _context.PrintResponse(response);

                if (!response.Contains("Opening mode tester"))
                {
                    _context.RecordFail(Module, method, "response does not contain 'Opening mode tester'");
                    return;
                }

                _context.RecordPass(Module, method, "operation accepted");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private void TestDataConfiguration()
        {
            if (!WaitForTesterServer())
            {
                return;
            }

            TestDataGetAvailableSets();
            TestDataGetConfig();
            TestDataSetConfig();
        }

        private void TestExecutionConfiguration()
        {
            TestExecutionGetConfig();
            TestExecutionSetConfig();
            CleanupExecutionConfig();
        }

        private void TestPortfolioConfiguration()
        {
            TestPortfolioGetConfig();
            TestPortfolioSetConfig();
            TestPortfolioTabCapitalRoundTrip();
            TestPortfolioTabCapitalInvalidNoMutation();
        }

        private void TestRobotManagement()
        {
            TestGetBotsInitial();
            TestBotCreate();
            TestBotGetParams();
            TestBotSetParams();
            TestBotClickParamButton();
            TestBotGetSources();
            TestBotConfigTabSimple();
            TestBotPositionSupportSimple();
            TestBotGrid();
            TestJournalSettings();
            TestGetBotsAfterCreate();
            TestBotDelete();
            TestGetBotsAfterDelete();
        }

        private bool WaitForTesterServer()
        {
            const string method = "tester_data_get_config";
            DateTime deadline = DateTime.Now.AddSeconds(10);

            while (DateTime.Now < deadline)
            {
                try
                {
                    string response = _context.Client.ToolsCall(method, new { });

                    using (var document = JsonDocument.Parse(response))
                    {
                        JsonElement result = document.RootElement;

                        if (result.TryGetProperty("IsError", out JsonElement isError) && !isError.GetBoolean())
                        {
                            return true;
                        }
                    }
                }
                catch
                {
                    // ignore and retry
                }

                Thread.Sleep(500);
            }

            _context.RecordFail(Module, method, "tester server is not available after open_mode");
            return false;
        }

        private void TestDataGetAvailableSets()
        {
            const string method = "tester_data_get_available_sets";
            object request = new { };

            try
            {
                _context.PrintRequest(Module, method, request);
                string response = _context.Client.ToolsCall(method, request);
                _context.PrintResponse(response);

                if (!TryParseConfig(response, method, out JsonElement sets))
                {
                    return;
                }

                if (sets.ValueKind != JsonValueKind.Array)
                {
                    _context.RecordFail(Module, method, "response is not an array");
                    return;
                }

                if (sets.GetArrayLength() == 0)
                {
                    _context.RecordFail(Module, method, "available sets list is empty");
                    return;
                }

                bool foundTestSet = false;
                foreach (JsonElement item in sets.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.String && item.GetString() == TestSetName)
                    {
                        foundTestSet = true;
                        break;
                    }
                }

                if (!foundTestSet)
                {
                    _context.RecordPass(Module, method, $"set '{TestSetName}' not found, check skipped (run the Data module first)");
                    return;
                }

                _context.RecordPass(Module, method, $"sets_count={sets.GetArrayLength()}");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private void TestDataGetConfig()
        {
            const string method = "tester_data_get_config";
            object request = new { };

            try
            {
                _context.PrintRequest(Module, method, request);
                string response = _context.Client.ToolsCall(method, request);
                _context.PrintResponse(response);

                if (!TryParseConfig(response, method, out JsonElement config))
                {
                    return;
                }

                if (!config.TryGetProperty("source_type", out _))
                {
                    _context.RecordFail(Module, method, "source_type missing");
                    return;
                }

                if (!config.TryGetProperty("type_tester_data", out _))
                {
                    _context.RecordFail(Module, method, "type_tester_data missing");
                    return;
                }

                if (!config.TryGetProperty("date_from", out _))
                {
                    _context.RecordFail(Module, method, "date_from missing");
                    return;
                }

                if (!config.TryGetProperty("date_to", out _))
                {
                    _context.RecordFail(Module, method, "date_to missing");
                    return;
                }

                if (!config.TryGetProperty("delete_trades_from_memory", out _))
                {
                    _context.RecordFail(Module, method, "delete_trades_from_memory missing");
                    return;
                }

                _context.RecordPass(Module, method, "config received");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private void TestDataSetConfig()
        {
            const string method = "tester_data_set_config";

            object request = new
            {
                source_type = "Set",
                set_name = TestSetName,
                type_tester_data = "Candle",
                date_from = "2024-01-01T00:00:00",
                date_to = "2024-06-30T00:00:00",
                delete_trades_from_memory = true
            };

            try
            {
                _context.PrintRequest(Module, method, request);
                string response = _context.Client.ToolsCall(method, request);
                _context.PrintResponse(response);

                if (!TryParseConfig(response, method, out JsonElement config))
                {
                    return;
                }

                if (!config.TryGetProperty("source_type", out JsonElement sourceType)
                    || sourceType.GetString() != "Set")
                {
                    _context.RecordFail(Module, method, "source_type mismatch");
                    return;
                }

                if (!config.TryGetProperty("set_name", out JsonElement setName)
                    || setName.GetString() != TestSetName)
                {
                    _context.RecordFail(Module, method, "set_name mismatch");
                    return;
                }

                if (!config.TryGetProperty("type_tester_data", out JsonElement typeTesterData)
                    || typeTesterData.GetString() != "Candle")
                {
                    _context.RecordFail(Module, method, "type_tester_data mismatch");
                    return;
                }

                if (!config.TryGetProperty("date_from", out JsonElement dateFrom))
                {
                    _context.RecordFail(Module, method, "date_from mismatch");
                    return;
                }

                string dateFromValue = dateFrom.GetString() ?? string.Empty;
                if (!dateFromValue.StartsWith("2024-01-01"))
                {
                    _context.RecordFail(Module, method, "date_from mismatch");
                    return;
                }

                if (!config.TryGetProperty("date_to", out JsonElement dateTo))
                {
                    _context.RecordFail(Module, method, "date_to mismatch");
                    return;
                }

                string dateToValue = dateTo.GetString() ?? string.Empty;
                if (!dateToValue.StartsWith("2024-06-30"))
                {
                    _context.RecordFail(Module, method, "date_to mismatch");
                    return;
                }

                if (!config.TryGetProperty("delete_trades_from_memory", out JsonElement deleteTrades)
                    || !deleteTrades.GetBoolean())
                {
                    _context.RecordFail(Module, method, "delete_trades_from_memory mismatch");
                    return;
                }

                _context.RecordPass(Module, method, "config set and verified");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private void TestExecutionGetConfig()
        {
            const string method = "tester_execution_get_config";
            object request = new { };

            try
            {
                _context.PrintRequest(Module, method, request);
                string response = _context.Client.ToolsCall(method, request);
                _context.PrintResponse(response);

                if (!TryParseConfig(response, method, out JsonElement config))
                {
                    return;
                }

                if (!config.TryGetProperty("market_slippage_steps", out _))
                {
                    _context.RecordFail(Module, method, "market_slippage_steps missing");
                    return;
                }

                if (!config.TryGetProperty("slippage_to_simple_order", out _))
                {
                    _context.RecordFail(Module, method, "slippage_to_simple_order missing");
                    return;
                }

                if (!config.TryGetProperty("slippage_to_stop_order", out _))
                {
                    _context.RecordFail(Module, method, "slippage_to_stop_order missing");
                    return;
                }

                if (!config.TryGetProperty("order_execution_type", out _))
                {
                    _context.RecordFail(Module, method, "order_execution_type missing");
                    return;
                }

                if (!config.TryGetProperty("non_trade_periods", out _))
                {
                    _context.RecordFail(Module, method, "non_trade_periods missing");
                    return;
                }

                _context.RecordPass(Module, method, "config received");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private void TestExecutionSetConfig()
        {
            const string method = "tester_execution_set_config";

            object request = new
            {
                market_slippage_steps = 3,
                slippage_to_simple_order = 5,
                slippage_to_stop_order = 10,
                order_execution_type = "Intersection",
                non_trade_periods = new[]
                {
                    new
                    {
                        date_start = "2024-01-02T10:00:00",
                        date_end = "2024-01-02T11:00:00",
                        is_on = true
                    }
                }
            };

            try
            {
                _context.PrintRequest(Module, method, request);
                string response = _context.Client.ToolsCall(method, request);
                _context.PrintResponse(response);

                if (!TryParseConfig(response, method, out JsonElement config))
                {
                    return;
                }

                if (!config.TryGetProperty("market_slippage_steps", out JsonElement marketSlippage)
                    || marketSlippage.GetInt32() != 3)
                {
                    _context.RecordFail(Module, method, "market_slippage_steps mismatch");
                    return;
                }

                if (!config.TryGetProperty("slippage_to_simple_order", out JsonElement slippageSimple)
                    || slippageSimple.GetInt32() != 5)
                {
                    _context.RecordFail(Module, method, "slippage_to_simple_order mismatch");
                    return;
                }

                if (!config.TryGetProperty("slippage_to_stop_order", out JsonElement slippageStop)
                    || slippageStop.GetInt32() != 10)
                {
                    _context.RecordFail(Module, method, "slippage_to_stop_order mismatch");
                    return;
                }

                object invalidRequest = new
                {
                    market_slippage_steps = -1,
                    slippage_to_simple_order = 99
                };
                string invalidResponse = _context.Client.ToolsCall(method, invalidRequest);
                if (!invalidResponse.Contains("market_slippage_steps", StringComparison.OrdinalIgnoreCase)
                    || !invalidResponse.Contains("non-negative", StringComparison.OrdinalIgnoreCase))
                {
                    _context.RecordFail(Module, method, "negative market_slippage_steps was not rejected");
                    return;
                }

                string verifyResponse = _context.Client.ToolsCall("tester_execution_get_config", new { });
                JsonElement verifyConfig;
                if (!TryParseConfig(verifyResponse, "tester_execution_get_config", out verifyConfig)
                    || verifyConfig.GetProperty("market_slippage_steps").GetInt32() != 3
                    || verifyConfig.GetProperty("slippage_to_simple_order").GetInt32() != 5)
                {
                    _context.RecordFail(Module, method, "negative market_slippage_steps mutated state");
                    return;
                }

                if (!config.TryGetProperty("order_execution_type", out JsonElement orderExecutionType)
                    || orderExecutionType.GetString() != "Intersection")
                {
                    _context.RecordFail(Module, method, "order_execution_type mismatch");
                    return;
                }

                if (!config.TryGetProperty("non_trade_periods", out JsonElement periods)
                    || periods.GetArrayLength() != 1)
                {
                    _context.RecordFail(Module, method, "non_trade_periods mismatch");
                    return;
                }

                _context.RecordPass(Module, method, "config set and verified");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private void CleanupExecutionConfig()
        {
            const string method = "tester_execution_set_config";

            object request = new
            {
                market_slippage_steps = 0,
                slippage_to_simple_order = 0,
                slippage_to_stop_order = 0,
                order_execution_type = "Touch",
                non_trade_periods = new object[0]
            };

            try
            {
                _context.PrintRequest(Module, method, request);
                string response = _context.Client.ToolsCall(method, request);
                _context.PrintResponse(response);

                if (!TryParseConfig(response, method, out JsonElement config))
                {
                    _context.RecordFail(Module, method, "cleanup failed: could not parse config response");
                    return;
                }

                if (!config.TryGetProperty("market_slippage_steps", out JsonElement marketSlippage)
                    || marketSlippage.GetInt32() != 0)
                {
                    _context.RecordFail(Module, method, "cleanup failed: market_slippage_steps not zero");
                    return;
                }

                if (!config.TryGetProperty("slippage_to_stop_order", out JsonElement slippageStop)
                    || slippageStop.GetInt32() != 0)
                {
                    _context.RecordFail(Module, method, "cleanup failed: slippage_to_stop_order not zero");
                    return;
                }

                if (!config.TryGetProperty("order_execution_type", out JsonElement orderExecutionType)
                    || orderExecutionType.GetString() != "Touch")
                {
                    _context.RecordFail(Module, method, "cleanup failed: order_execution_type not Touch");
                    return;
                }

                if (!config.TryGetProperty("non_trade_periods", out JsonElement periods)
                    || periods.GetArrayLength() != 0)
                {
                    _context.RecordFail(Module, method, "cleanup failed: non_trade_periods not empty");
                    return;
                }

                _context.RecordPass(Module, method, "execution config cleaned up");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private void TestPortfolioGetConfig()
        {
            const string method = "tester_portfolio_get_config";
            object request = new { };

            try
            {
                _context.PrintRequest(Module, method, request);
                string response = _context.Client.ToolsCall(method, request);
                _context.PrintResponse(response);

                if (!TryParseConfig(response, method, out JsonElement config))
                {
                    return;
                }

                if (!config.TryGetProperty("start_portfolio", out _))
                {
                    _context.RecordFail(Module, method, "start_portfolio missing");
                    return;
                }

                if (!config.TryGetProperty("portfolio_calculation_enabled", out _))
                {
                    _context.RecordFail(Module, method, "portfolio_calculation_enabled missing");
                    return;
                }

                if (!config.TryGetProperty("tab_capital", out JsonElement tabCapital)
                    || tabCapital.ValueKind != JsonValueKind.Object)
                {
                    _context.RecordFail(Module, method, "tab_capital missing or not object");
                    return;
                }

                if (!config.TryGetProperty("tab_balances", out JsonElement tabBalances)
                    || tabBalances.ValueKind != JsonValueKind.Object)
                {
                    _context.RecordFail(Module, method, "tab_balances missing or not object");
                    return;
                }

                _context.RecordPass(Module, method, "config received");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private void TestPortfolioSetConfig()
        {
            const string method = "tester_portfolio_set_config";

            object request = new
            {
                start_portfolio = 1000000m,
                portfolio_calculation_enabled = true
            };

            try
            {
                _context.PrintRequest(Module, method, request);
                string response = _context.Client.ToolsCall(method, request);
                _context.PrintResponse(response);

                if (!TryParseConfig(response, method, out JsonElement config))
                {
                    return;
                }

                if (!config.TryGetProperty("start_portfolio", out JsonElement startPortfolio)
                    || startPortfolio.GetDecimal() != 1000000m)
                {
                    _context.RecordFail(Module, method, "start_portfolio mismatch");
                    return;
                }

                if (!config.TryGetProperty("portfolio_calculation_enabled", out JsonElement portfolioCalc)
                    || !portfolioCalc.GetBoolean())
                {
                    _context.RecordFail(Module, method, "portfolio_calculation_enabled mismatch");
                    return;
                }

                _context.RecordPass(Module, method, "config set and verified");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private void TestPortfolioTabCapitalRoundTrip()
        {
            const string method = "tester_portfolio_set_config_tab_capital";
            object setRequest = new
            {
                tab_capital = new Dictionary<string, decimal>
                {
                    ["TabA"] = 100000m,
                    ["TabB"] = 250000m
                }
            };

            try
            {
                _context.PrintRequest(Module, method, setRequest);
                string setResponse = _context.Client.ToolsCall("tester_portfolio_set_config", setRequest);
                _context.PrintResponse(setResponse);

                if (!TryParseConfig(setResponse, method, out JsonElement config))
                {
                    return;
                }

                if (!config.TryGetProperty("tab_capital", out JsonElement tabCapital)
                    || tabCapital.ValueKind != JsonValueKind.Object
                    || !tabCapital.TryGetProperty("TabA", out JsonElement tabA) || tabA.GetDecimal() != 100000m
                    || !tabCapital.TryGetProperty("TabB", out JsonElement tabB) || tabB.GetDecimal() != 250000m)
                {
                    _context.RecordFail(Module, method, "tab_capital round-trip mismatch");
                    return;
                }

                if (!config.TryGetProperty("tab_balances", out JsonElement tabBalances)
                    || tabBalances.ValueKind != JsonValueKind.Object)
                {
                    _context.RecordFail(Module, method, "tab_balances missing");
                    return;
                }

                object clearRequest = new { tab_capital = new Dictionary<string, decimal>() };
                string clearResponse = _context.Client.ToolsCall("tester_portfolio_set_config", clearRequest);
                if (!TryParseConfig(clearResponse, method, out JsonElement cleared))
                {
                    return;
                }

                if (!cleared.TryGetProperty("tab_capital", out JsonElement clearedMap)
                    || clearedMap.ValueKind != JsonValueKind.Object
                    || clearedMap.EnumerateObject().Any())
                {
                    _context.RecordFail(Module, method, "tab_capital clear with {} failed");
                    return;
                }

                _context.RecordPass(Module, method, "tab_capital set, read and cleared");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private void TestPortfolioTabCapitalInvalidNoMutation()
        {
            const string method = "tester_portfolio_set_config_tab_capital_invalid";
            object invalidRequest = new
            {
                start_portfolio = 777777m,
                portfolio_calculation_enabled = false,
                tab_capital = new Dictionary<string, decimal>
                {
                    ["BadTab"] = -100m
                }
            };

            try
            {
                _context.PrintRequest(Module, method, invalidRequest);
                string invalidResponse = _context.Client.ToolsCall("tester_portfolio_set_config", invalidRequest);
                _context.PrintResponse(invalidResponse);

                bool rejected = false;
                string errorText = string.Empty;
                using (JsonDocument doc = JsonDocument.Parse(invalidResponse))
                {
                    JsonElement root = doc.RootElement;
                    if (root.TryGetProperty("IsError", out JsonElement isErrorTop)
                        && isErrorTop.ValueKind == JsonValueKind.True)
                    {
                        rejected = true;
                    }
                    else if (root.TryGetProperty("isError", out JsonElement isErrorCamel)
                        && isErrorCamel.ValueKind == JsonValueKind.True)
                    {
                        rejected = true;
                    }
                    else if (root.TryGetProperty("error", out _))
                    {
                        rejected = true;
                    }

                    if (root.TryGetProperty("Content", out JsonElement content)
                        && content.ValueKind == JsonValueKind.Array
                        && content.GetArrayLength() > 0
                        && content[0].TryGetProperty("Text", out JsonElement textProp)
                        && textProp.ValueKind == JsonValueKind.String)
                    {
                        errorText = textProp.GetString() ?? string.Empty;
                    }
                }

                if (!rejected || !errorText.Contains("tab_capital value must be positive"))
                {
                    _context.RecordFail(Module, method, "negative tab_capital was not rejected with expected message: " + errorText);
                    return;
                }

                string getResponse = _context.Client.ToolsCall("tester_portfolio_get_config", new { });
                if (!TryParseConfig(getResponse, method, out JsonElement current))
                {
                    return;
                }

                if (current.GetProperty("start_portfolio").GetDecimal() != 1000000m
                    || !current.GetProperty("portfolio_calculation_enabled").GetBoolean())
                {
                    _context.RecordFail(Module, method, "invalid tab_capital mutated portfolio settings");
                    return;
                }

                _context.RecordPass(Module, method, "invalid tab_capital rejected without mutation");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private const string TestStrategyName = "TwoTimeFramesBot";
        private string _createdBotName = string.Empty;

        private void TestGetBotsInitial()
        {
            const string method = "bot_get_list";
            object request = new { };

            try
            {
                _context.PrintRequest(Module, method, request);
                string response = _context.Client.ToolsCall(method, request);
                _context.PrintResponse(response);

                if (!TryParseConfig(response, method, out JsonElement config))
                {
                    return;
                }

                if (!config.TryGetProperty("bots", out JsonElement bots))
                {
                    _context.RecordFail(Module, method, "bots property missing");
                    return;
                }

                if (bots.ValueKind != JsonValueKind.Array)
                {
                    _context.RecordFail(Module, method, "bots is not an array");
                    return;
                }

                _context.RecordPass(Module, method, $"count={bots.GetArrayLength()}");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private void TestBotCreate()
        {
            const string method = "bot_create";
            object request = new { strategy_name = TestStrategyName };

            try
            {
                _context.PrintRequest(Module, method, request);
                string response = _context.Client.ToolsCall(method, request);
                _context.PrintResponse(response);

                if (!TryParseConfig(response, method, out JsonElement config))
                {
                    return;
                }

                if (!config.TryGetProperty("number", out JsonElement number))
                {
                    _context.RecordFail(Module, method, "number missing");
                    return;
                }

                if (!config.TryGetProperty("class_name", out JsonElement className)
                    || className.GetString() != TestStrategyName)
                {
                    _context.RecordFail(Module, method, "class_name mismatch");
                    return;
                }

                if (!config.TryGetProperty("name", out JsonElement name))
                {
                    _context.RecordFail(Module, method, "name missing");
                    return;
                }

                _createdBotName = name.GetString() ?? string.Empty;
                _context.RecordPass(Module, method, $"number={number.GetInt32()}, name={_createdBotName}");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private void TestBotGetParams()
        {
            const string method = "bot_get_params";
            object request = new { bot_id = _createdBotName };

            try
            {
                _context.PrintRequest(Module, method, request);
                string response = _context.Client.ToolsCall(method, request);
                _context.PrintResponse(response);

                if (!TryParseConfig(response, method, out JsonElement config))
                {
                    return;
                }

                if (!config.TryGetProperty("parameters", out JsonElement parameters))
                {
                    _context.RecordFail(Module, method, "parameters property missing");
                    return;
                }

                if (parameters.ValueKind != JsonValueKind.Array)
                {
                    _context.RecordFail(Module, method, "parameters is not an array");
                    return;
                }

                _context.RecordPass(Module, method, $"count={parameters.GetArrayLength()}");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private void TestBotSetParams()
        {
            const string method = "bot_set_params";
            const string paramName = "PC length";
            const int newValue = 25;

            object request = new
            {
                bot_id = _createdBotName,
                parameters = new Dictionary<string, object>
                {
                    { paramName, newValue }
                }
            };

            try
            {
                _context.PrintRequest(Module, method, request);
                string response = _context.Client.ToolsCall(method, request);
                _context.PrintResponse(response);

                if (!TryParseConfig(response, method, out JsonElement config))
                {
                    return;
                }

                if (!config.TryGetProperty("updated_count", out JsonElement updatedCount)
                    || updatedCount.GetInt32() != 1)
                {
                    _context.RecordFail(Module, method, "updated_count mismatch");
                    return;
                }

                // Verify the parameter was actually changed
                string verifyResponse = _context.Client.ToolsCall("bot_get_params", new { bot_id = _createdBotName });
                if (!TryParseConfig(verifyResponse, "bot_get_params", out JsonElement verifyConfig))
                {
                    _context.RecordFail(Module, method, "failed to verify parameter change");
                    return;
                }

                if (!verifyConfig.TryGetProperty("parameters", out JsonElement parameters))
                {
                    _context.RecordFail(Module, method, "parameters missing in verify response");
                    return;
                }

                bool found = false;
                foreach (JsonElement param in parameters.EnumerateArray())
                {
                    if (param.TryGetProperty("name", out JsonElement name)
                        && name.GetString() == paramName)
                    {
                        found = true;
                        if (!param.TryGetProperty("value", out JsonElement value)
                            || value.GetInt32() != newValue)
                        {
                            _context.RecordFail(Module, method, $"parameter '{paramName}' value mismatch");
                            return;
                        }
                        break;
                    }
                }

                if (!found)
                {
                    _context.RecordFail(Module, method, $"parameter '{paramName}' not found");
                    return;
                }

                _context.RecordPass(Module, method, $"{paramName}={newValue}");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private void TestBotClickParamButton()
        {
            const string method = "bot_click_param_button";
            const string createMethod = "bot_create";
            const string deleteMethod = "bot_delete";
            const string strategy = "Lesson2Bot1";
            string? buttonBotName = null;

            string[] buttons = new[]
            {
                "Button1. String",
                "Button2. Int",
                "Button3. Decimal",
                "Button4. Bool",
                "Button5. DateTime"
            };

            try
            {
                // the tool must be registered in tools/list
                object listRequest = new { };
                _context.PrintRequest(Module, "tools/list", listRequest);
                string listResponse = _context.Client.SendRequest("tools/list", listRequest);
                _context.PrintResponse(listResponse);

                using (JsonDocument listDocument = JsonDocument.Parse(listResponse))
                {
                    JsonElement root = listDocument.RootElement;

                    if (!root.TryGetProperty("Tools", out JsonElement tools))
                    {
                        _context.RecordFail(Module, "tools/list", "Tools array is missing");
                        return;
                    }

                    bool registered = tools.EnumerateArray()
                        .Any(t => t.GetProperty("name").GetString() == method);

                    if (!registered)
                    {
                        _context.RecordFail(Module, "tools/list", $"{method} tool is missing");
                        return;
                    }

                    _context.RecordPass(Module, "tools/list", $"{method} tool registered");
                }

                // create a robot whose parameters contain only buttons
                object createRequest = new { strategy_name = strategy };
                _context.PrintRequest(Module, createMethod, createRequest);
                string createResponse = _context.Client.ToolsCall(createMethod, createRequest);
                _context.PrintResponse(createResponse);

                if (!TryParseConfig(createResponse, createMethod, out JsonElement createConfig))
                {
                    _context.RecordFail(Module, method, $"failed to create {strategy}");
                    return;
                }

                buttonBotName = createConfig.GetProperty("name").GetString() ?? string.Empty;

                // click every button of the robot
                foreach (string buttonName in buttons)
                {
                    object request = new { bot_id = buttonBotName, param_name = buttonName };
                    _context.PrintRequest(Module, method, request);
                    string response = _context.Client.ToolsCall(method, request);
                    _context.PrintResponse(response);

                    if (!TryParseConfig(response, method, out JsonElement config))
                    {
                        return;
                    }

                    if (!config.TryGetProperty("clicked", out JsonElement clicked)
                        || !clicked.GetBoolean())
                    {
                        _context.RecordFail(Module, method, $"clicked is false for '{buttonName}'");
                        return;
                    }

                    if (!config.TryGetProperty("param_name", out JsonElement paramName)
                        || paramName.GetString() != buttonName)
                    {
                        _context.RecordFail(Module, method, $"param_name mismatch for '{buttonName}'");
                        return;
                    }
                }

                _context.RecordPass(Module, method, $"clicked {buttons.Length} buttons on '{buttonBotName}'");

                // negative cases: human-readable errors are expected
                RecordClickButtonError(buttonBotName, "No such button", "not found");
                RecordClickButtonError(_createdBotName, "PC length", "is not a button");
                RecordClickButtonError("NoSuchBot_12345", buttons[0], "not found");
                RecordClickButtonError(buttonBotName, null, "param_name is required");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
            finally
            {
                if (!string.IsNullOrEmpty(buttonBotName))
                {
                    try
                    {
                        object deleteRequest = new { bot_id = buttonBotName };
                        _context.PrintRequest(Module, deleteMethod, deleteRequest);
                        string deleteResponse = _context.Client.ToolsCall(deleteMethod, deleteRequest);
                        _context.PrintResponse(deleteResponse);
                    }
                    catch
                    {
                        // cleanup failure must not override the test result
                    }
                }
            }
        }

        private void RecordClickButtonError(string botId, string? paramName, string expectedText)
        {
            const string method = "bot_click_param_button";
            object request = paramName == null
                ? (object)new { bot_id = botId }
                : new { bot_id = botId, param_name = paramName };

            _context.PrintRequest(Module, method, request);
            string response = _context.Client.ToolsCall(method, request);
            _context.PrintResponse(response);

            using (JsonDocument document = JsonDocument.Parse(response))
            {
                JsonElement root = document.RootElement;

                if (!root.TryGetProperty("IsError", out JsonElement isError)
                    || isError.ValueKind != JsonValueKind.True)
                {
                    _context.RecordFail(Module, method, $"expected IsError=true for '{paramName}' on '{botId}'");
                    return;
                }

                string text = string.Empty;

                if (root.TryGetProperty("Content", out JsonElement content)
                    && content.GetArrayLength() > 0)
                {
                    text = content[0].GetProperty("Text").GetString() ?? string.Empty;
                }

                if (!text.Contains(expectedText))
                {
                    _context.RecordFail(Module, method, $"error text does not contain '{expectedText}': {text}");
                    return;
                }

                _context.RecordPass(Module, method, $"'{paramName ?? "<missing>"}' on '{botId}': {expectedText}");
            }
        }

        private void TestBotGetSources()
        {
            const string createMethod = "bot_create";
            const string getSourcesMethod = "bot_get_sources";
            const string deleteMethod = "bot_delete";
            const string allSourcesStrategy = "AllSourcesInOneSample";
            string? allSourcesBotName = null;

            try
            {
                // Create a robot with all source types
                object createRequest = new { strategy_name = allSourcesStrategy };
                _context.PrintRequest(Module, createMethod, createRequest);
                string createResponse = _context.Client.ToolsCall(createMethod, createRequest);
                _context.PrintResponse(createResponse);

                if (!TryParseConfig(createResponse, createMethod, out JsonElement createConfig))
                {
                    _context.RecordFail(Module, getSourcesMethod, "failed to create AllSourcesInOneSample");
                    return;
                }

                allSourcesBotName = createConfig.GetProperty("name").GetString() ?? string.Empty;

                // Get sources
                object request = new { bot_id = allSourcesBotName };
                _context.PrintRequest(Module, getSourcesMethod, request);
                string response = _context.Client.ToolsCall(getSourcesMethod, request);
                _context.PrintResponse(response);

                if (!TryParseConfig(response, getSourcesMethod, out JsonElement config))
                {
                    return;
                }

                if (!config.TryGetProperty("sources", out JsonElement sources))
                {
                    _context.RecordFail(Module, getSourcesMethod, "sources property missing");
                    return;
                }

                if (sources.ValueKind != JsonValueKind.Array)
                {
                    _context.RecordFail(Module, getSourcesMethod, "sources is not an array");
                    return;
                }

                HashSet<string> expectedTypes = new HashSet<string>
                {
                    "Simple", "Index", "Pair", "Screener", "Polygon", "Cluster", "News"
                };

                HashSet<string> actualTypes = new HashSet<string>();
                foreach (JsonElement source in sources.EnumerateArray())
                {
                    if (source.TryGetProperty("type", out JsonElement type))
                    {
                        actualTypes.Add(type.GetString() ?? string.Empty);
                    }
                }

                if (!expectedTypes.SetEquals(actualTypes))
                {
                    string missing = string.Join(", ", expectedTypes.Except(actualTypes));
                    string extra = string.Join(", ", actualTypes.Except(expectedTypes));
                    _context.RecordFail(Module, getSourcesMethod, $"types mismatch. Missing: [{missing}], Extra: [{extra}]");
                    return;
                }

                if (sources.GetArrayLength() != expectedTypes.Count)
                {
                    _context.RecordFail(Module, getSourcesMethod, $"expected {expectedTypes.Count} sources, got {sources.GetArrayLength()}");
                    return;
                }

                _context.RecordPass(Module, getSourcesMethod, $"count={sources.GetArrayLength()}, types=[{string.Join(", ", actualTypes)}]");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, getSourcesMethod, error.Message);
            }
            finally
            {
                if (!string.IsNullOrWhiteSpace(allSourcesBotName))
                {
                    try
                    {
                        object deleteRequest = new { bot_id = allSourcesBotName };
                        _context.PrintRequest(Module, deleteMethod, deleteRequest);
                        string deleteResponse = _context.Client.ToolsCall(deleteMethod, deleteRequest);
                        _context.PrintResponse(deleteResponse);
                    }
                    catch (Exception cleanupError)
                    {
                        _context.RecordFail(Module, getSourcesMethod, $"cleanup failed: {cleanupError.Message}");
                    }
                }
            }
        }

        private void TestBotConfigTabSimple()
        {
            const string getSourcesMethod = "bot_get_sources";
            const string getMethod = "bot_get_config_tab_simple";
            const string setMethod = "bot_set_config_tab_simple";

            try
            {
                // Find first Simple tab name
                object sourcesRequest = new { bot_id = _createdBotName };
                _context.PrintRequest(Module, getSourcesMethod, sourcesRequest);
                string sourcesResponse = _context.Client.ToolsCall(getSourcesMethod, sourcesRequest);
                _context.PrintResponse(sourcesResponse);

                if (!TryParseConfig(sourcesResponse, getSourcesMethod, out JsonElement sourcesConfig))
                {
                    _context.RecordFail(Module, getMethod, "failed to get sources");
                    return;
                }

                if (!sourcesConfig.TryGetProperty("sources", out JsonElement sources)
                    || sources.ValueKind != JsonValueKind.Array)
                {
                    _context.RecordFail(Module, getMethod, "sources property missing");
                    return;
                }

                string tabName = string.Empty;
                foreach (JsonElement source in sources.EnumerateArray())
                {
                    if (source.TryGetProperty("type", out JsonElement type)
                        && type.GetString() == "Simple"
                        && source.TryGetProperty("name", out JsonElement name))
                    {
                        tabName = name.GetString() ?? string.Empty;
                        break;
                    }
                }

                if (string.IsNullOrWhiteSpace(tabName))
                {
                    _context.RecordFail(Module, getMethod, "no Simple tab found");
                    return;
                }

                // Get current config
                object getRequest = new { bot_id = _createdBotName, tab_name = tabName };
                _context.PrintRequest(Module, getMethod, getRequest);
                string getResponse = _context.Client.ToolsCall(getMethod, getRequest);
                _context.PrintResponse(getResponse);

                if (!TryParseConfig(getResponse, getMethod, out JsonElement currentConfig))
                {
                    return;
                }

                string[] requiredFields = new[]
                {
                    "server_type", "portfolio_name", "emulator_is_on", "commission_type",
                    "commission_value", "security_class", "security_name",
                    "candle_market_data_type", "candle_create_method_type", "time_frame",
                    "save_trades_in_candles", "build_non_trading_candles"
                };

                foreach (string field in requiredFields)
                {
                    if (!currentConfig.TryGetProperty(field, out _))
                    {
                        _context.RecordFail(Module, getMethod, $"{field} missing");
                        return;
                    }
                }

                // Build a new config toggling values that don't depend on external securities
                string currentCommissionType = currentConfig.GetProperty("commission_type").GetString() ?? "None";
                decimal currentCommissionValue = currentConfig.GetProperty("commission_value").GetDecimal();
                bool currentSaveTrades = currentConfig.GetProperty("save_trades_in_candles").GetBoolean();
                bool currentBuildNonTrading = currentConfig.GetProperty("build_non_trading_candles").GetBoolean();
                string currentTimeFrame = currentConfig.GetProperty("time_frame").GetString() ?? "Min30";

                string newCommissionType = currentCommissionType == "Percent" ? "None" : "Percent";
                decimal newCommissionValue = currentCommissionValue == 0m ? 0.01m : 0m;
                bool newSaveTrades = !currentSaveTrades;
                bool newBuildNonTrading = !currentBuildNonTrading;
                string newTimeFrame = currentTimeFrame == "Min30" ? "Min15" : "Min30";

                object setRequest = new
                {
                    bot_id = _createdBotName,
                    tab_name = tabName,
                    commission_type = newCommissionType,
                    commission_value = newCommissionValue,
                    time_frame = newTimeFrame,
                    save_trades_in_candles = newSaveTrades,
                    build_non_trading_candles = newBuildNonTrading
                };

                _context.PrintRequest(Module, setMethod, setRequest);
                string setResponse = _context.Client.ToolsCall(setMethod, setRequest);
                _context.PrintResponse(setResponse);

                if (!TryParseConfig(setResponse, setMethod, out JsonElement setConfig))
                {
                    return;
                }

                if (setConfig.GetProperty("commission_type").GetString() != newCommissionType)
                {
                    _context.RecordFail(Module, setMethod, "commission_type mismatch");
                    return;
                }

                if (setConfig.GetProperty("commission_value").GetDecimal() != newCommissionValue)
                {
                    _context.RecordFail(Module, setMethod, "commission_value mismatch");
                    return;
                }

                if (setConfig.GetProperty("time_frame").GetString() != newTimeFrame)
                {
                    _context.RecordFail(Module, setMethod, "time_frame mismatch");
                    return;
                }

                if (setConfig.GetProperty("save_trades_in_candles").GetBoolean() != newSaveTrades)
                {
                    _context.RecordFail(Module, setMethod, "save_trades_in_candles mismatch");
                    return;
                }

                if (setConfig.GetProperty("build_non_trading_candles").GetBoolean() != newBuildNonTrading)
                {
                    _context.RecordFail(Module, setMethod, "build_non_trading_candles mismatch");
                    return;
                }

                // Verify with get
                string verifyResponse = _context.Client.ToolsCall(getMethod, getRequest);
                if (!TryParseConfig(verifyResponse, getMethod, out JsonElement verifyConfig))
                {
                    _context.RecordFail(Module, setMethod, "failed to verify config");
                    return;
                }

                if (verifyConfig.GetProperty("commission_type").GetString() != newCommissionType
                    || verifyConfig.GetProperty("commission_value").GetDecimal() != newCommissionValue
                    || verifyConfig.GetProperty("time_frame").GetString() != newTimeFrame
                    || verifyConfig.GetProperty("save_trades_in_candles").GetBoolean() != newSaveTrades
                    || verifyConfig.GetProperty("build_non_trading_candles").GetBoolean() != newBuildNonTrading)
                {
                    _context.RecordFail(Module, setMethod, "verify config mismatch");
                    return;
                }

                _context.RecordPass(Module, setMethod, $"tab={tabName}, tf={newTimeFrame}");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, setMethod, error.Message);
            }
        }

        private void TestBotPositionSupportSimple()
        {
            const string getSourcesMethod = "bot_get_sources";
            const string getMethod = "bot_get_position_support";
            const string setMethod = "bot_set_position_support";

            try
            {
                // Find first Simple tab name
                object sourcesRequest = new { bot_id = _createdBotName };
                _context.PrintRequest(Module, getSourcesMethod, sourcesRequest);
                string sourcesResponse = _context.Client.ToolsCall(getSourcesMethod, sourcesRequest);
                _context.PrintResponse(sourcesResponse);

                if (!TryParseConfig(sourcesResponse, getSourcesMethod, out JsonElement sourcesConfig))
                {
                    _context.RecordFail(Module, getMethod, "failed to get sources");
                    return;
                }

                if (!sourcesConfig.TryGetProperty("sources", out JsonElement sources)
                    || sources.ValueKind != JsonValueKind.Array)
                {
                    _context.RecordFail(Module, getMethod, "sources property missing");
                    return;
                }

                string tabName = string.Empty;
                foreach (JsonElement source in sources.EnumerateArray())
                {
                    if (source.TryGetProperty("type", out JsonElement type)
                        && type.GetString() == "Simple"
                        && source.TryGetProperty("name", out JsonElement name))
                    {
                        tabName = name.GetString() ?? string.Empty;
                        break;
                    }
                }

                if (string.IsNullOrWhiteSpace(tabName))
                {
                    _context.RecordFail(Module, getMethod, "no Simple tab found");
                    return;
                }

                // Get current position support settings
                object getRequest = new { bot_id = _createdBotName, tab_name = tabName };
                _context.PrintRequest(Module, getMethod, getRequest);
                string getResponse = _context.Client.ToolsCall(getMethod, getRequest);
                _context.PrintResponse(getResponse);

                if (!TryParseConfig(getResponse, getMethod, out JsonElement currentConfig))
                {
                    return;
                }

                string[] requiredFields = new[]
                {
                    "stop_is_on", "stop_distance", "stop_slippage",
                    "profit_is_on", "profit_distance", "profit_slippage",
                    "second_to_open_is_on", "second_to_open",
                    "second_to_close_is_on", "second_to_close",
                    "setback_to_open_is_on", "setback_to_open_position",
                    "setback_to_close_is_on", "setback_to_close_position",
                    "double_exit_is_on", "type_double_exit_order", "double_exit_slippage",
                    "values_type", "order_type_time", "limits_maker_only"
                };

                foreach (string field in requiredFields)
                {
                    if (!currentConfig.TryGetProperty(field, out _))
                    {
                        _context.RecordFail(Module, getMethod, $"{field} missing");
                        return;
                    }
                }

                // Set new values, setback_to_open/close are different on purpose
                object setRequest = new
                {
                    bot_id = _createdBotName,
                    tab_name = tabName,
                    stop_is_on = true,
                    stop_distance = 77m,
                    stop_slippage = 3m,
                    profit_is_on = true,
                    profit_distance = 55m,
                    profit_slippage = 4m,
                    second_to_open_is_on = true,
                    second_to_open = 120,
                    second_to_close_is_on = true,
                    second_to_close = 90,
                    setback_to_open_is_on = true,
                    setback_to_open_position = 9m,
                    setback_to_close_is_on = true,
                    setback_to_close_position = 21m,
                    double_exit_is_on = false,
                    type_double_exit_order = "Market",
                    double_exit_slippage = 6m,
                    values_type = "Percent",
                    order_type_time = "GTC",
                    limits_maker_only = true
                };

                _context.PrintRequest(Module, setMethod, setRequest);
                string setResponse = _context.Client.ToolsCall(setMethod, setRequest);
                _context.PrintResponse(setResponse);

                if (!TryParseConfig(setResponse, setMethod, out JsonElement setConfig))
                {
                    return;
                }

                string setError = CheckPositionSupportValues(setConfig);
                if (setError != null)
                {
                    _context.RecordFail(Module, setMethod, setError);
                    return;
                }

                // Verify with get
                string verifyResponse = _context.Client.ToolsCall(getMethod, getRequest);
                if (!TryParseConfig(verifyResponse, getMethod, out JsonElement verifyConfig))
                {
                    _context.RecordFail(Module, setMethod, "failed to verify position support");
                    return;
                }

                string verifyError = CheckPositionSupportValues(verifyConfig);
                if (verifyError != null)
                {
                    _context.RecordFail(Module, setMethod, $"verify: {verifyError}");
                    return;
                }

                _context.RecordPass(Module, setMethod, $"tab={tabName}");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, setMethod, error.Message);
            }
        }

        private string CheckPositionSupportValues(JsonElement config)
        {
            if (config.GetProperty("stop_is_on").GetBoolean() != true) return "stop_is_on mismatch";
            if (config.GetProperty("stop_distance").GetDecimal() != 77m) return "stop_distance mismatch";
            if (config.GetProperty("stop_slippage").GetDecimal() != 3m) return "stop_slippage mismatch";
            if (config.GetProperty("profit_is_on").GetBoolean() != true) return "profit_is_on mismatch";
            if (config.GetProperty("profit_distance").GetDecimal() != 55m) return "profit_distance mismatch";
            if (config.GetProperty("profit_slippage").GetDecimal() != 4m) return "profit_slippage mismatch";
            if (config.GetProperty("second_to_open_is_on").GetBoolean() != true) return "second_to_open_is_on mismatch";
            if (config.GetProperty("second_to_open").GetDouble() != 120) return "second_to_open mismatch";
            if (config.GetProperty("second_to_close_is_on").GetBoolean() != true) return "second_to_close_is_on mismatch";
            if (config.GetProperty("second_to_close").GetDouble() != 90) return "second_to_close mismatch";
            if (config.GetProperty("setback_to_open_is_on").GetBoolean() != true) return "setback_to_open_is_on mismatch";
            if (config.GetProperty("setback_to_open_position").GetDecimal() != 9m) return "setback_to_open_position mismatch";
            if (config.GetProperty("setback_to_close_is_on").GetBoolean() != true) return "setback_to_close_is_on mismatch";
            if (config.GetProperty("setback_to_close_position").GetDecimal() != 21m) return "setback_to_close_position mismatch";
            if (config.GetProperty("double_exit_is_on").GetBoolean() != false) return "double_exit_is_on mismatch";
            if (config.GetProperty("type_double_exit_order").GetString() != "Market") return "type_double_exit_order mismatch";
            if (config.GetProperty("double_exit_slippage").GetDecimal() != 6m) return "double_exit_slippage mismatch";
            if (config.GetProperty("values_type").GetString() != "Percent") return "values_type mismatch";
            if (config.GetProperty("order_type_time").GetString() != "GTC") return "order_type_time mismatch";
            if (config.GetProperty("limits_maker_only").GetBoolean() != true) return "limits_maker_only mismatch";
            return null;
        }

        private void TestBotGrid()
        {
            const string getSourcesMethod = "bot_get_sources";
            const string getMethod = "bot_grid_get";
            const string createMethod = "bot_grid_create";
            const string setSettingsMethod = "bot_grid_set_settings";
            const string setRegimeMethod = "bot_grid_set_regime";
            const string deleteMethod = "bot_grid_delete";

            try
            {
                // Find first Simple tab name
                object sourcesRequest = new { bot_id = _createdBotName };
                _context.PrintRequest(Module, getSourcesMethod, sourcesRequest);
                string sourcesResponse = _context.Client.ToolsCall(getSourcesMethod, sourcesRequest);
                _context.PrintResponse(sourcesResponse);

                if (!TryParseConfig(sourcesResponse, getSourcesMethod, out JsonElement sourcesConfig))
                {
                    _context.RecordFail(Module, createMethod, "failed to get sources");
                    return;
                }

                string tabName = string.Empty;

                foreach (JsonElement source in sourcesConfig.GetProperty("sources").EnumerateArray())
                {
                    if (source.TryGetProperty("type", out JsonElement type)
                        && type.GetString() == "Simple"
                        && source.TryGetProperty("name", out JsonElement name))
                    {
                        tabName = name.GetString() ?? string.Empty;
                        break;
                    }
                }

                if (string.IsNullOrWhiteSpace(tabName))
                {
                    _context.RecordFail(Module, createMethod, "no Simple tab found");
                    return;
                }

                // Invalid create must be rejected before creating anything
                object invalidCreate = new
                {
                    bot_id = _createdBotName,
                    tab_name = tabName,
                    grid_type = "MarketMaking",
                    first_price = 100m,
                    line_count_start = 5,
                    line_step = 0m,
                    start_volume = 2m
                };

                _context.PrintRequest(Module, createMethod, invalidCreate);
                string invalidResponse = _context.Client.ToolsCall(createMethod, invalidCreate);
                _context.PrintResponse(invalidResponse);

                if (!ExpectErrorContains(invalidResponse, createMethod, "line_step"))
                {
                    return;
                }

                // Create MarketMaking grid
                object createRequest = new
                {
                    bot_id = _createdBotName,
                    tab_name = tabName,
                    grid_type = "MarketMaking",
                    grid_side = "Buy",
                    first_price = 100m,
                    line_count_start = 5,
                    type_step = "Absolute",
                    line_step = 1m,
                    type_profit = "Percent",
                    profit_step = 1m,
                    type_volume = "Contracts",
                    start_volume = 2m
                };

                _context.PrintRequest(Module, createMethod, createRequest);
                string createResponse = _context.Client.ToolsCall(createMethod, createRequest);
                _context.PrintResponse(createResponse);

                if (!TryParseConfig(createResponse, createMethod, out JsonElement created))
                {
                    return;
                }

                if (created.GetProperty("number").GetInt32() != 1
                    || created.GetProperty("grid_type").GetString() != "MarketMaking"
                    || created.GetProperty("regime").GetString() != "Off"
                    || created.GetProperty("lines_count").GetInt32() != 5)
                {
                    _context.RecordFail(Module, createMethod, "created grid header mismatch");
                    return;
                }

                JsonElement firstLine = created.GetProperty("lines")[0];

                if (firstLine.GetProperty("price_enter").GetDecimal() != 100m
                    || firstLine.GetProperty("price_exit").GetDecimal() != 101m
                    || firstLine.GetProperty("volume").GetDecimal() != 2m
                    || firstLine.GetProperty("side").GetString() != "Buy")
                {
                    _context.RecordFail(Module, createMethod, "first grid line mismatch");
                    return;
                }

                _context.RecordPass(Module, createMethod, $"tab={tabName}, lines=5");

                // Get list and single grid
                object getListRequest = new { bot_id = _createdBotName, tab_name = tabName };
                _context.PrintRequest(Module, getMethod, getListRequest);
                string getListResponse = _context.Client.ToolsCall(getMethod, getListRequest);
                _context.PrintResponse(getListResponse);

                if (!TryParseConfig(getListResponse, getMethod, out JsonElement listConfig))
                {
                    return;
                }

                if (listConfig.GetProperty("count").GetInt32() != 1)
                {
                    _context.RecordFail(Module, getMethod, "grid list count mismatch");
                    return;
                }

                object getOneRequest = new { bot_id = _createdBotName, tab_name = tabName, grid_number = 1 };
                string getOneResponse = _context.Client.ToolsCall(getMethod, getOneRequest);

                if (!TryParseConfig(getOneResponse, getMethod, out JsonElement oneConfig)
                    || oneConfig.GetProperty("number").GetInt32() != 1
                    || oneConfig.GetProperty("lines_count").GetInt32() != 5)
                {
                    _context.RecordFail(Module, getMethod, "single grid response mismatch");
                    return;
                }

                _context.RecordPass(Module, getMethod, "list and single grid received");

                // Set settings: prime + stop_and_profit + trailing + creator (regime Off)
                object setRequest = new
                {
                    bot_id = _createdBotName,
                    tab_name = tabName,
                    grid_number = 1,
                    max_open_orders_in_market = 3,
                    profit_regime = "On",
                    profit_value = 2.5m,
                    trailing_up_is_on = true,
                    trailing_up_step = 1m,
                    trailing_up_limit = 2m,
                    first_price = 90m
                };

                _context.PrintRequest(Module, setSettingsMethod, setRequest);
                string setResponse = _context.Client.ToolsCall(setSettingsMethod, setRequest);
                _context.PrintResponse(setResponse);

                if (!TryParseConfig(setResponse, setSettingsMethod, out JsonElement setConfig))
                {
                    return;
                }

                if (setConfig.GetProperty("max_open_orders_in_market").GetInt32() != 3
                    || setConfig.GetProperty("stop_and_profit").GetProperty("profit_regime").GetString() != "On"
                    || setConfig.GetProperty("stop_and_profit").GetProperty("profit_value").GetDecimal() != 2.5m
                    || setConfig.GetProperty("trailing_up").GetProperty("trailing_up_is_on").GetBoolean() != true
                    || setConfig.GetProperty("creator").GetProperty("first_price").GetDecimal() != 90m)
                {
                    _context.RecordFail(Module, setSettingsMethod, "settings were not applied");
                    return;
                }

                _context.RecordPass(Module, setSettingsMethod, "settings updated");

                // Regime On, then creator settings must be rejected
                object regimeOnRequest = new
                {
                    bot_id = _createdBotName,
                    tab_name = tabName,
                    grid_number = 1,
                    regime = "On"
                };

                _context.PrintRequest(Module, setRegimeMethod, regimeOnRequest);
                string regimeOnResponse = _context.Client.ToolsCall(setRegimeMethod, regimeOnRequest);
                _context.PrintResponse(regimeOnResponse);

                if (!TryParseConfig(regimeOnResponse, setRegimeMethod, out JsonElement regimeConfig)
                    || regimeConfig.GetProperty("regime").GetString() != "On")
                {
                    _context.RecordFail(Module, setRegimeMethod, "regime was not set to On");
                    return;
                }

                object lockedSettings = new
                {
                    bot_id = _createdBotName,
                    tab_name = tabName,
                    grid_number = 1,
                    line_step = 5m
                };

                string lockedResponse = _context.Client.ToolsCall(setSettingsMethod, lockedSettings);

                if (!ExpectErrorContains(lockedResponse, setSettingsMethod, "regime is Off"))
                {
                    return;
                }

                object regimeOffRequest = new
                {
                    bot_id = _createdBotName,
                    tab_name = tabName,
                    grid_number = 1,
                    regime = "Off"
                };

                string regimeOffResponse = _context.Client.ToolsCall(setRegimeMethod, regimeOffRequest);

                if (!TryParseConfig(regimeOffResponse, setRegimeMethod, out JsonElement regimeOffConfig)
                    || regimeOffConfig.GetProperty("regime").GetString() != "Off")
                {
                    _context.RecordFail(Module, setRegimeMethod, "regime was not set back to Off");
                    return;
                }

                _context.RecordPass(Module, setRegimeMethod, "regime On/Off, creator settings locked while On");

                // Second grid: OpenPosition
                object createOpenPosRequest = new
                {
                    bot_id = _createdBotName,
                    tab_name = tabName,
                    grid_type = "OpenPosition",
                    grid_side = "Sell",
                    first_price = 200m,
                    line_count_start = 3,
                    type_step = "Percent",
                    line_step = 1m,
                    start_volume = 1m
                };

                _context.PrintRequest(Module, createMethod, createOpenPosRequest);
                string createOpenPosResponse = _context.Client.ToolsCall(createMethod, createOpenPosRequest);
                _context.PrintResponse(createOpenPosResponse);

                if (!TryParseConfig(createOpenPosResponse, createMethod, out JsonElement createdOpenPos))
                {
                    return;
                }

                if (createdOpenPos.GetProperty("number").GetInt32() != 2
                    || createdOpenPos.GetProperty("grid_type").GetString() != "OpenPosition"
                    || createdOpenPos.GetProperty("lines_count").GetInt32() != 3)
                {
                    _context.RecordFail(Module, createMethod, "OpenPosition grid mismatch");
                    return;
                }

                // Delete both grids
                object deleteRequest = new { bot_id = _createdBotName, tab_name = tabName, grid_number = 2 };
                _context.PrintRequest(Module, deleteMethod, deleteRequest);
                string deleteResponse = _context.Client.ToolsCall(deleteMethod, deleteRequest);
                _context.PrintResponse(deleteResponse);

                if (!TryParseConfig(deleteResponse, deleteMethod, out JsonElement deleteConfig)
                    || deleteConfig.GetProperty("deleted").GetBoolean() != true)
                {
                    _context.RecordFail(Module, deleteMethod, "grid 2 was not deleted");
                    return;
                }

                object deleteFirstRequest = new { bot_id = _createdBotName, tab_name = tabName, grid_number = 1 };
                string deleteFirstResponse = _context.Client.ToolsCall(deleteMethod, deleteFirstRequest);

                if (!TryParseConfig(deleteFirstResponse, deleteMethod, out JsonElement deleteFirstConfig)
                    || deleteFirstConfig.GetProperty("deleted").GetBoolean() != true)
                {
                    _context.RecordFail(Module, deleteMethod, "grid 1 was not deleted");
                    return;
                }

                string finalListResponse = _context.Client.ToolsCall(getMethod, getListRequest);

                if (!TryParseConfig(finalListResponse, getMethod, out JsonElement finalList)
                    || finalList.GetProperty("count").GetInt32() != 0)
                {
                    _context.RecordFail(Module, deleteMethod, "grids remain after delete");
                    return;
                }

                _context.RecordPass(Module, deleteMethod, "both grids deleted");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, createMethod, error.Message);
            }
        }

        private void TestStartRefusalReturnsError()
        {
            const string method = "tester_start_refusal_returns_error";

            try
            {
                string response = _context.Client.ToolsCall("tester_start", new { });
                bool isError = !string.IsNullOrEmpty(response)
                    && (response.Contains("\"isError\":true", StringComparison.OrdinalIgnoreCase)
                        || response.Contains("\"error\"", StringComparison.OrdinalIgnoreCase));
                if (!isError)
                {
                    _context.RecordFail(Module, method, "expected error response on unconfigured tester");
                    return;
                }

                _context.RecordPass(Module, method, "tester_start returns error on refused start");
            }
            catch (Exception error)
            {
                _context.RecordFail(Module, method, error.ToString());
            }
        }

        private void TestStrictSpecsSchema()
        {
            const string method = "tester_start_strict_specs_schema";

            try
            {
                JsonElement tools = GetToolsArray(_context.Client.ToolsList());
                JsonElement tool = FindToolNamed(tools, "tester_start");

                if (tool.ValueKind == JsonValueKind.Undefined)
                {
                    _context.RecordFail(Module, method, "tester_start not found in tools/list");
                    return;
                }

                JsonElement schema = default;

                if (!TryProp(tool, "inputSchema", out schema) && !TryProp(tool, "InputSchema", out schema))
                {
                    _context.RecordFail(Module, method, "tester_start has no inputSchema");
                    return;
                }

                bool strictFound = false;
                bool typeOk = false;

                if (TryProp(schema, "properties", out JsonElement properties)
                    && properties.ValueKind == JsonValueKind.Object
                    && TryProp(properties, "strict_specs", out JsonElement strict))
                {
                    strictFound = true;
                    typeOk = TryProp(strict, "type", out JsonElement typeElement)
                        && typeElement.ValueKind == JsonValueKind.String
                        && typeElement.GetString() == "boolean";
                }

                bool notRequired = true;

                if (TryProp(schema, "required", out JsonElement required)
                    && required.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement item in required.EnumerateArray())
                    {
                        if (item.GetString() == "strict_specs")
                        {
                            notRequired = false;
                        }
                    }
                }

                if (strictFound && typeOk && notRequired)
                {
                    _context.RecordPass(Module, method, "tester_start schema has optional boolean strict_specs");
                }
                else
                {
                    _context.RecordFail(Module, method,
                        $"strict_specs: found={strictFound}, typeOk={typeOk}, optional={notRequired}");
                }
            }
            catch (Exception error)
            {
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private void TestStrictSpecsInvalidType()
        {
            const string method = "tester_start_strict_specs_invalid_type";

            try
            {
                object request = new { strict_specs = "yes" };
                _context.PrintRequest(Module, method, request);
                string response = _context.Client.ToolsCall("tester_start", request);
                _context.PrintResponse(response);

                if (ExpectErrorContains(response, method, "strict_specs must be a boolean"))
                {
                    _context.RecordPass(Module, method, "non-boolean strict_specs rejected");
                }
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private void TestStrictSpecsIncomplete()
        {
            const string method = "tester_start_strict_specs_incomplete_spec";

            try
            {
                object request = new { strict_specs = true };
                _context.PrintRequest(Module, method, request);
                string response = _context.Client.ToolsCall("tester_start", request);
                _context.PrintResponse(response);

                bool rejected = ExpectErrorContains(response, method,
                    "missing or invalid in SecuritiesSettings.txt");

                // Safety: if the fixture unexpectedly had complete specs and started, stop it.
                _context.Client.ToolsCall("tester_stop", new { });

                if (rejected)
                {
                    _context.RecordPass(Module, method, "strict_specs=true rejected incomplete specifications");
                }
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private JsonElement GetToolsArray(string toolsListResponse)
        {
            using (JsonDocument document = JsonDocument.Parse(toolsListResponse))
            {
                JsonElement tools;

                if (!TryProp(document.RootElement, "Tools", out tools)
                    && !TryProp(document.RootElement, "tools", out tools))
                {
                    throw new InvalidOperationException("tools/list has no Tools array");
                }

                return tools.Clone();
            }
        }

        private static bool TryProp(JsonElement element, string name, out JsonElement value)
        {
            if (element.ValueKind == JsonValueKind.Object)
            {
                if (element.TryGetProperty(name, out value))
                {
                    return true;
                }

                foreach (JsonProperty property in element.EnumerateObject())
                {
                    if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                    {
                        value = property.Value;
                        return true;
                    }
                }
            }

            value = default;
            return false;
        }

        private static JsonElement FindToolNamed(JsonElement tools, string name)
        {
            foreach (JsonElement tool in tools.EnumerateArray())
            {
                string toolName = TryProp(tool, "name", out JsonElement nameElement)
                    && nameElement.ValueKind == JsonValueKind.String
                    ? nameElement.GetString() ?? string.Empty
                    : string.Empty;

                if (toolName == name)
                {
                    return tool;
                }
            }

            return default;
        }

        private bool ExpectErrorContains(string response, string method, string expectedText)
        {
            try
            {
                using (JsonDocument document = JsonDocument.Parse(response))
                {
                    JsonElement result = document.RootElement;

                    if (!result.TryGetProperty("IsError", out JsonElement isError) || !isError.GetBoolean())
                    {
                        _context.RecordFail(Module, method, "expected IsError, got success");
                        return false;
                    }

                    string text = result.GetProperty("Content")[0].GetProperty("Text").GetString() ?? string.Empty;

                    if (!text.Contains(expectedText))
                    {
                        _context.RecordFail(Module, method, $"error text does not contain '{expectedText}': {text}");
                        return false;
                    }
                }

                return true;
            }
            catch (Exception error)
            {
                _context.RecordFail(Module, method, $"ExpectErrorContains failed: {error.Message}");
                return false;
            }
        }

        private void TestBotPositionsSimple()
        {
            const string method = "bot_position_open_at_market_simple";
            const string getMethod = "bot_position_get_open";
            const string openMethod = "bot_position_open_at_market";
            const string closeMethod = "bot_position_close_at_market";
            string botName = string.Empty;

            try
            {
                _context.Client.ToolsCall("tester_stop", new { });

                if (!WaitForTesterServer())
                {
                    _context.RecordFail(Module, method, "tester server not available");
                    return;
                }

                if (!IsDataSetAvailable(TestSetName))
                {
                    _context.RecordPass(Module, method, $"data set '{TestSetName}' not found, test skipped (run the Data module first)");
                    return;
                }

                if (!ConfigureDataSetForRun(method))
                {
                    return;
                }

                if (!WaitForTesterSecurities(method, out string securityName, out string securityClass))
                {
                    return;
                }

                botName = CreateRobot(method, "TwoTimeFramesBot");
                if (string.IsNullOrWhiteSpace(botName))
                {
                    return;
                }

                if (!ConfigureRobotTab(method, botName, securityName, securityClass))
                {
                    return;
                }

                WaitForTabSubscription(method);

                // Find first Simple tab name
                object sourcesRequest = new { bot_id = botName };
                string sourcesResponse = _context.Client.ToolsCall("bot_get_sources", sourcesRequest);

                if (!TryParseConfig(sourcesResponse, "bot_get_sources", out JsonElement sourcesConfig))
                {
                    _context.RecordFail(Module, openMethod, "failed to get sources");
                    return;
                }

                string tabName = string.Empty;

                foreach (JsonElement source in sourcesConfig.GetProperty("sources").EnumerateArray())
                {
                    if (source.TryGetProperty("type", out JsonElement type)
                        && type.GetString() == "Simple"
                        && source.TryGetProperty("name", out JsonElement name))
                    {
                        tabName = name.GetString() ?? string.Empty;
                        break;
                    }
                }

                // price without is_fake must be rejected
                object badOpen = new
                {
                    bot_id = botName,
                    tab_name = tabName,
                    side = "Buy",
                    volume = 1m,
                    price = 100m
                };

                _context.PrintRequest(Module, openMethod, badOpen);
                string badOpenResponse = _context.Client.ToolsCall(openMethod, badOpen);
                _context.PrintResponse(badOpenResponse);

                if (!ExpectErrorContains(badOpenResponse, openMethod, "is_fake"))
                {
                    return;
                }

                // Fake open
                object openRequest = new
                {
                    bot_id = botName,
                    tab_name = tabName,
                    side = "Buy",
                    volume = 3m,
                    is_fake = true,
                    price = 100m
                };

                _context.PrintRequest(Module, openMethod, openRequest);
                string openResponse = _context.Client.ToolsCall(openMethod, openRequest);
                _context.PrintResponse(openResponse);

                if (!TryParseConfig(openResponse, openMethod, out JsonElement opened))
                {
                    return;
                }

                int positionNumber = opened.GetProperty("position_number").GetInt32();

                if (opened.GetProperty("direction").GetString() != "Buy"
                    || opened.GetProperty("open_volume").GetDecimal() != 3m)
                {
                    _context.RecordFail(Module, openMethod, "opened position mismatch");
                    return;
                }

                _context.RecordPass(Module, openMethod, $"position_number={positionNumber}");

                // Get open positions
                object getRequest = new { bot_id = botName, tab_name = tabName };
                _context.PrintRequest(Module, getMethod, getRequest);
                string getResponse = _context.Client.ToolsCall(getMethod, getRequest);
                _context.PrintResponse(getResponse);

                if (!TryParseConfig(getResponse, getMethod, out JsonElement getConfig))
                {
                    return;
                }

                if (getConfig.GetProperty("count").GetInt32() != 1)
                {
                    _context.RecordFail(Module, getMethod, $"expected 1 open position, got {getConfig.GetProperty("count").GetInt32()}");
                    return;
                }

                _context.RecordPass(Module, getMethod, "1 fake position listed");

                // Fake close
                object closeRequest = new
                {
                    bot_id = botName,
                    tab_name = tabName,
                    position_number = positionNumber,
                    is_fake = true,
                    price = 101m
                };

                _context.PrintRequest(Module, closeMethod, closeRequest);
                string closeResponse = _context.Client.ToolsCall(closeMethod, closeRequest);
                _context.PrintResponse(closeResponse);

                if (!TryParseConfig(closeResponse, closeMethod, out JsonElement closed))
                {
                    return;
                }

                if (closed.GetProperty("closed_volume").GetDecimal() != 3m)
                {
                    _context.RecordFail(Module, closeMethod, "closed volume mismatch");
                    return;
                }

                string finalGetResponse = _context.Client.ToolsCall(getMethod, getRequest);

                if (!TryParseConfig(finalGetResponse, getMethod, out JsonElement finalConfig)
                    || finalConfig.GetProperty("count").GetInt32() != 0)
                {
                    _context.RecordFail(Module, closeMethod, "position remains open after close");
                    return;
                }

                // Second close of the same position must fail
                string secondCloseResponse = _context.Client.ToolsCall(closeMethod, closeRequest);

                if (!ExpectErrorContains(secondCloseResponse, closeMethod, "not found"))
                {
                    return;
                }

                _context.RecordPass(Module, closeMethod, "position closed, second close rejected");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, $"TestBotPositionsSimple failed: {error.Message}");
            }
            finally
            {
                if (!string.IsNullOrWhiteSpace(botName))
                {
                    _context.Client.ToolsCall("bot_delete", new { bot_id = botName });
                }

                _context.Client.ToolsCall("tester_stop", new { });
            }
        }

        private void TestJournalSettings()
        {
            const string method = "bot_journal_settings";
            const string getMethod = "bot_journal_get_settings";
            const string setMethod = "bot_journal_set_settings";

            try
            {
                // Get settings for all robots.
                object getAllRequest = new { };
                _context.PrintRequest(Module, getMethod, getAllRequest);
                string getAllResponse = _context.Client.ToolsCall(getMethod, getAllRequest);
                _context.PrintResponse(getAllResponse);

                if (!TryParseConfig(getAllResponse, getMethod, out JsonElement allConfig))
                {
                    _context.RecordFail(Module, method, "failed to get all settings");
                    return;
                }

                if (!allConfig.TryGetProperty("robots", out JsonElement robots)
                    || robots.ValueKind != JsonValueKind.Array
                    || robots.GetArrayLength() == 0)
                {
                    _context.RecordFail(Module, method, "robots array missing or empty");
                    return;
                }

                JsonElement first = robots[0];
                string botName = first.GetProperty("bot_name").GetString() ?? string.Empty;

                if (string.IsNullOrWhiteSpace(botName))
                {
                    _context.RecordFail(Module, method, "first robot name is empty");
                    return;
                }

                string group = first.GetProperty("group").GetString() ?? string.Empty;
                decimal mult = first.GetProperty("mult").GetDecimal();
                bool isOn = first.GetProperty("is_on").GetBoolean();

                if (group != string.Empty || mult != 100m || !isOn)
                {
                    _context.RecordFail(Module, method, $"unexpected defaults: group={group}, mult={mult}, is_on={isOn}");
                    return;
                }

                // Set custom settings for the first bot.
                object setRequest = new
                {
                    settings = new[]
                    {
                        new { bot_name = botName, group = "test", mult = 50m, is_on = false }
                    }
                };

                _context.PrintRequest(Module, setMethod, setRequest);
                string setResponse = _context.Client.ToolsCall(setMethod, setRequest);
                _context.PrintResponse(setResponse);

                if (!TryParseConfig(setResponse, setMethod, out JsonElement setResult))
                {
                    _context.RecordFail(Module, method, "failed to set settings");
                    return;
                }

                if (!setResult.TryGetProperty("updated_count", out JsonElement updatedCount)
                    || updatedCount.GetInt32() != 1)
                {
                    _context.RecordFail(Module, method, "updated_count mismatch");
                    return;
                }

                // Get settings for a single bot and verify.
                object getOneRequest = new { bot_name = botName };
                _context.PrintRequest(Module, getMethod, getOneRequest);
                string getOneResponse = _context.Client.ToolsCall(getMethod, getOneRequest);
                _context.PrintResponse(getOneResponse);

                if (!TryParseConfig(getOneResponse, getMethod, out JsonElement oneConfig))
                {
                    _context.RecordFail(Module, method, "failed to get single bot settings");
                    return;
                }

                if (!oneConfig.TryGetProperty("robots", out JsonElement oneRobots)
                    || oneRobots.GetArrayLength() != 1)
                {
                    _context.RecordFail(Module, method, "single bot settings should contain exactly one robot");
                    return;
                }

                JsonElement one = oneRobots[0];
                string oneGroup = one.GetProperty("group").GetString() ?? string.Empty;
                decimal oneMult = one.GetProperty("mult").GetDecimal();
                bool oneIsOn = one.GetProperty("is_on").GetBoolean();

                if (oneGroup != "test" || oneMult != 50m || oneIsOn)
                {
                    _context.RecordFail(Module, method, $"set values not applied: group={oneGroup}, mult={oneMult}, is_on={oneIsOn}");
                    return;
                }

                // Restore defaults.
                object restoreRequest = new
                {
                    settings = new[]
                    {
                        new { bot_name = botName, group = string.Empty, mult = 100m, is_on = true }
                    }
                };

                _context.Client.ToolsCall(setMethod, restoreRequest);

                _context.RecordPass(Module, method, $"bot={botName}");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private void TestGetBotsAfterCreate()
        {
            const string method = "bot_get_list";
            object request = new { };

            try
            {
                _context.PrintRequest(Module, method, request);
                string response = _context.Client.ToolsCall(method, request);
                _context.PrintResponse(response);

                if (!TryParseConfig(response, method, out JsonElement config))
                {
                    return;
                }

                if (!config.TryGetProperty("bots", out JsonElement bots))
                {
                    _context.RecordFail(Module, method, "bots property missing");
                    return;
                }

                bool found = false;
                foreach (JsonElement bot in bots.EnumerateArray())
                {
                    if (bot.TryGetProperty("name", out JsonElement name)
                        && name.GetString() == _createdBotName)
                    {
                        found = true;
                        break;
                    }
                }

                if (!found)
                {
                    _context.RecordFail(Module, method, $"created bot '{_createdBotName}' not found");
                    return;
                }

                _context.RecordPass(Module, method, $"count={bots.GetArrayLength()}");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private void TestBotDelete()
        {
            const string method = "bot_delete";
            object request = new { bot_id = _createdBotName };

            try
            {
                _context.PrintRequest(Module, method, request);
                string response = _context.Client.ToolsCall(method, request);
                _context.PrintResponse(response);

                if (!TryParseConfig(response, method, out JsonElement config))
                {
                    return;
                }

                if (!config.TryGetProperty("deleted", out JsonElement deleted)
                    || !deleted.GetBoolean())
                {
                    _context.RecordFail(Module, method, "deleted is false");
                    return;
                }

                _context.RecordPass(Module, method, $"bot '{_createdBotName}' deleted");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private void TestGetBotsAfterDelete()
        {
            const string method = "bot_get_list";
            object request = new { };

            try
            {
                _context.PrintRequest(Module, method, request);
                string response = _context.Client.ToolsCall(method, request);
                _context.PrintResponse(response);

                if (!TryParseConfig(response, method, out JsonElement config))
                {
                    return;
                }

                if (!config.TryGetProperty("bots", out JsonElement bots))
                {
                    _context.RecordFail(Module, method, "bots property missing");
                    return;
                }

                foreach (JsonElement bot in bots.EnumerateArray())
                {
                    if (bot.TryGetProperty("name", out JsonElement name)
                        && name.GetString() == _createdBotName)
                    {
                        _context.RecordFail(Module, method, $"deleted bot '{_createdBotName}' is still present");
                        return;
                    }
                }

                _context.RecordPass(Module, method, $"count={bots.GetArrayLength()}");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private void TestGetReport()
        {
            const string method = "tester_get_report";
            object request = new { };

            try
            {
                _context.PrintRequest(Module, method, request);
                string response = _context.Client.ToolsCall(method, request);
                _context.PrintResponse(response);

                if (!TryParseConfig(response, method, out JsonElement config))
                {
                    return;
                }

                string[] requiredSections = new[]
                {
                    "date", "robots", "data_set", "tester_settings",
                    "statistics_full", "robot_results", "positions", "cash_flows"
                };

                foreach (string section in requiredSections)
                {
                    if (!config.TryGetProperty(section, out _))
                    {
                        _context.RecordFail(Module, method, $"{section} section missing");
                        return;
                    }
                }

                if (!config.TryGetProperty("robots", out JsonElement robots) || robots.ValueKind != JsonValueKind.Array)
                {
                    _context.RecordFail(Module, method, "robots is not an array");
                    return;
                }

                if (!config.TryGetProperty("robot_results", out JsonElement robotResults) || robotResults.ValueKind != JsonValueKind.Array)
                {
                    _context.RecordFail(Module, method, "robot_results is not an array");
                    return;
                }

                if (!config.TryGetProperty("positions", out JsonElement positions) || positions.ValueKind != JsonValueKind.Array)
                {
                    _context.RecordFail(Module, method, "positions is not an array");
                    return;
                }

                if (!config.TryGetProperty("cash_flows", out JsonElement cashFlows) || cashFlows.ValueKind != JsonValueKind.Array)
                {
                    _context.RecordFail(Module, method, "cash_flows is not an array");
                    return;
                }

                if (!config.TryGetProperty("statistics_full", out JsonElement statisticsFull) || statisticsFull.ValueKind != JsonValueKind.Object)
                {
                    _context.RecordFail(Module, method, "statistics_full is not an object");
                    return;
                }

                _context.RecordPass(Module, method, $"sections=8, robots={robots.GetArrayLength()}, robot_results={robotResults.GetArrayLength()}, positions={positions.GetArrayLength()}, cash_flows={cashFlows.GetArrayLength()}");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private bool TryParseConfig(string response, string method, out JsonElement config)
        {
            config = default;

            using (var document = JsonDocument.Parse(response))
            {
                JsonElement result = document.RootElement;

                if (!result.TryGetProperty("IsError", out JsonElement isError) || isError.GetBoolean())
                {
                    _context.RecordFail(Module, method, "IsError is true");
                    return false;
                }

                if (!result.TryGetProperty("Content", out JsonElement content) || content.GetArrayLength() == 0)
                {
                    _context.RecordFail(Module, method, "Content is empty");
                    return false;
                }

                string text = content[0].GetProperty("Text").GetString() ?? string.Empty;

                if (string.IsNullOrWhiteSpace(text))
                {
                    _context.RecordFail(Module, method, "Content text is empty");
                    return false;
                }

                using (var innerDocument = JsonDocument.Parse(text))
                {
                    config = innerDocument.RootElement.Clone();
                    return true;
                }
            }
        }

        private void TestStatsCoincidence()
        {
            const string checkName = "report_vs_journal";
            const string reportMethod = "tester_get_report";
            const string journalMethod = "bot_journal_get_statistics";

            try
            {
                _context.PrintRequest(Module, checkName, new { });
                string reportResponse = _context.Client.ToolsCall(reportMethod, new { });

                if (!TryParseConfig(reportResponse, reportMethod, out JsonElement reportConfig))
                {
                    _context.RecordFail(Module, checkName, "failed to parse report");
                    return;
                }

                if (!reportConfig.TryGetProperty("statistics_full", out JsonElement reportStats)
                    || reportStats.ValueKind != JsonValueKind.Object)
                {
                    _context.RecordFail(Module, checkName, "statistics_full missing");
                    return;
                }

                string journalResponse = _context.Client.ToolsCall(journalMethod, new { bot_name = "" });
                _context.PrintResponse(journalResponse);

                using (var journalDocument = JsonDocument.Parse(journalResponse))
                {
                    JsonElement journalResult = journalDocument.RootElement;

                    if (!journalResult.TryGetProperty("IsError", out JsonElement isError) || isError.GetBoolean())
                    {
                        _context.RecordFail(Module, checkName, "journal IsError is true");
                        return;
                    }

                    if (!journalResult.TryGetProperty("Content", out JsonElement journalContent) || journalContent.GetArrayLength() == 0)
                    {
                        _context.RecordFail(Module, checkName, "journal Content empty");
                        return;
                    }

                    string journalText = journalContent[0].GetProperty("Text").GetString() ?? string.Empty;

                    using (var journalInner = JsonDocument.Parse(journalText))
                    {
                        JsonElement journalStats = journalInner.RootElement;

                        List<string> mismatches = new List<string>();

                        CheckDecimalEqual(reportStats, "profit_percent", journalStats, "net_profit_percent", "profit_percent", mismatches);
                        CheckDecimalEqual(reportStats, "max_drawdown", journalStats, "max_drawdown_percent", "max_drawdown", mismatches);
                        CheckDecimalEqual(reportStats, "sharpe_ratio", journalStats, "sharpe", "sharpe", mismatches);
                        CheckDecimalEqual(reportStats, "profit_factor", journalStats, "profit_factor", "profit_factor", mismatches);
                        CheckDecimalEqual(reportStats, "recovery", journalStats, "recovery", "recovery", mismatches);
                        CheckDecimalEqual(reportStats, "commission", journalStats, "commission", "commission", mismatches);
                        CheckIntEqual(reportStats, "trades", journalStats, "deals_count", "deals_count", mismatches);
                        CheckIntEqual(reportStats, "winning_trades", journalStats, "profitable_deals", "profitable_deals", mismatches);

                        if (mismatches.Count > 0)
                        {
                            _context.RecordFail(Module, checkName, string.Join("; ", mismatches));
                            return;
                        }
                    }
                }

                _context.RecordPass(Module, checkName, "tester_get_report.statistics_full matches bot_journal_get_statistics");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, checkName, error.Message);
            }
        }

        private static void CheckDecimalEqual(JsonElement a, string aName, JsonElement b, string bName, string label, List<string> mismatches)
        {
            if (!a.TryGetProperty(aName, out JsonElement aEl) || !aEl.TryGetDecimal(out decimal aVal)
                || !b.TryGetProperty(bName, out JsonElement bEl) || !bEl.TryGetDecimal(out decimal bVal))
            {
                mismatches.Add($"{label}: field missing or not a number");
                return;
            }

            if (Math.Abs(aVal - bVal) > 0.0001m)
            {
                mismatches.Add($"{label}: report={aVal}, journal={bVal}");
            }
        }

        private static void CheckIntEqual(JsonElement a, string aName, JsonElement b, string bName, string label, List<string> mismatches)
        {
            if (!a.TryGetProperty(aName, out JsonElement aEl) || !aEl.TryGetInt32(out int aVal)
                || !b.TryGetProperty(bName, out JsonElement bEl) || !bEl.TryGetInt32(out int bVal))
            {
                mismatches.Add($"{label}: field missing or not an int");
                return;
            }

            if (aVal != bVal)
            {
                mismatches.Add($"{label}: report={aVal}, journal={bVal}");
            }
        }

        #region Run simulation test

        private void TestRunSimulation()
        {
            const string method = "tester_run_simulation";
            string botName = string.Empty;
            SseCollector? collector = null;

            if (_context.Client.StreamableHttp)
            {
                _context.RecordPass(Module, method, "event-driven run — skipped on v2 transport (v1 SSE channel)");
                return;
            }

            try
            {
                if (!WaitForTesterServer())
                {
                    _context.RecordFail(Module, method, "tester server not available");
                    return;
                }

                if (!IsDataSetAvailable(TestSetName))
                {
                    _context.RecordPass(Module, method, $"data set '{TestSetName}' not found, test skipped (run the Data module first)");
                    return;
                }

                // 1. Configure data set.
                if (!ConfigureDataSetForRun(method))
                {
                    return;
                }

                // 2. Wait for securities to load and get the first one.
                if (!WaitForTesterSecurities(method, out string securityName, out string securityClass))
                {
                    return;
                }

                // 3. Create robot.
                botName = CreateRobot(method, "ParabolicBollinger");
                if (string.IsNullOrWhiteSpace(botName))
                {
                    return;
                }

                // 4. Turn robot regime On.
                if (!SetRobotRegime(method, botName, "On"))
                {
                    return;
                }

                // 5. Configure first Simple tab.
                if (!ConfigureRobotTab(method, botName, securityName, securityClass))
                {
                    return;
                }

                WaitForTabSubscription(method);

                // 6. Start SSE collector before running tester.
                collector = new SseCollector(_context.Client, eventName => eventName.StartsWith("tester.test."));
                collector.Start();

                // 7. Start tester and enable fast forward.
                if (!StartTester(method))
                {
                    collector.Stop(TimeSpan.Zero);
                    return;
                }

                if (!EnableFastForward(method))
                {
                    collector.Stop(TimeSpan.Zero);
                    return;
                }

                // 8. Wait for completion and poll status.
                List<string> statusLog = new List<string>();
                if (!WaitForTesterCompletion(method, statusLog))
                {
                    collector.Stop(TimeSpan.Zero);
                    return;
                }

                // 9. Stop collector and read tester events.
                collector.Stop(TimeSpan.FromSeconds(5));
                List<string> events = collector.GetEvents();

                // 10. Verify events.
                string[] requiredEvents = new[] { "tester.test.started", "tester.test.progress", "tester.test.paused", "tester.test.finished" };
                List<string> missingEvents = new List<string>();
                foreach (string requiredEvent in requiredEvents)
                {
                    if (!events.Contains(requiredEvent))
                    {
                        missingEvents.Add(requiredEvent);
                    }
                }

                if (missingEvents.Count > 0)
                {
                    _context.RecordFail(Module, method, $"missing events: {string.Join(", ", missingEvents)}. Got: {string.Join(", ", events.Distinct())}");
                    return;
                }

                if (statusLog.Count < 2)
                {
                    _context.RecordFail(Module, method, "status was not polled multiple times");
                    return;
                }

                _context.RecordPass(Module, method, $"events=[{string.Join(", ", events.Distinct())}], statuses={statusLog.Count}");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
            finally
            {
                collector?.Stop(TimeSpan.Zero);

                if (!string.IsNullOrWhiteSpace(botName))
                {
                    try
                    {
                        _context.Client.ToolsCall("bot_delete", new { bot_id = botName });
                    }
                    catch
                    {
                        // ignore cleanup errors
                    }
                }
            }
        }

        private void TestJournalData()
        {
            const string method = "tester_journal_data";
            string botName = string.Empty;

            try
            {
                _context.Client.ToolsCall("tester_stop", new { });

                if (!WaitForTesterServer())
                {
                    _context.RecordFail(Module, method, "tester server not available");
                    return;
                }

                if (!IsDataSetAvailable(TestSetName))
                {
                    _context.RecordPass(Module, method, $"data set '{TestSetName}' not found, test skipped (run the Data module first)");
                    return;
                }

                if (!ConfigureDataSetForRun(method))
                {
                    return;
                }

                if (!WaitForTesterSecurities(method, out string securityName, out string securityClass))
                {
                    return;
                }

                botName = CreateRobot(method, "ParabolicBollinger");
                if (string.IsNullOrWhiteSpace(botName))
                {
                    return;
                }

                if (!SetRobotRegime(method, botName, "On"))
                {
                    return;
                }

                if (!ConfigureRobotTab(method, botName, securityName, securityClass))
                {
                    return;
                }

                WaitForTabSubscription(method);

                TestStrictSpecsInvalidType();
                TestStrictSpecsIncomplete();

                if (!StartTester(method))
                {
                    return;
                }

                if (!EnableFastForward(method))
                {
                    return;
                }

                List<string> statusLog = new List<string>();
                if (!WaitForTesterCompletion(method, statusLog))
                {
                    return;
                }

                if (!TestJournalForBot(method, null))
                {
                    return;
                }

                if (!TestJournalForBot(method, botName))
                {
                    return;
                }

                _context.RecordPass(Module, method, $"bot={botName}, statuses={statusLog.Count}");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
            finally
            {
                if (!string.IsNullOrWhiteSpace(botName))
                {
                    try
                    {
                        _context.Client.ToolsCall("bot_delete", new { bot_id = botName });
                    }
                    catch
                    {
                        // ignore cleanup errors
                    }
                }

                try
                {
                    _context.Client.ToolsCall("tester_stop", new { });
                }
                catch
                {
                    // ignore cleanup errors
                }
            }
        }

        private bool TestJournalForBot(string method, string? botName)
        {
            string target = botName ?? "all";

            // Summary
            if (!CallJournalMethod("bot_journal_get_summary", new { bot_name = botName }, out JsonElement summary))
            {
                _context.RecordFail(Module, method, $"summary failed for {target}");
                return false;
            }

            if (!summary.TryGetProperty("total_profit_abs", out _)
                || !summary.TryGetProperty("total_profit_percent", out _)
                || !summary.TryGetProperty("period_start", out _)
                || !summary.TryGetProperty("period_end", out _))
            {
                _context.RecordFail(Module, method, $"summary fields missing for {target}");
                return false;
            }

            // Equity
            if (!CallJournalMethod("bot_journal_get_equity", new { bot_name = botName, chart_type = "DepositPercent" }, out JsonElement equity))
            {
                _context.RecordFail(Module, method, $"equity failed for {target}");
                return false;
            }

            if (!equity.TryGetProperty("points", out JsonElement equityPoints)
                || equityPoints.ValueKind != JsonValueKind.Array)
            {
                _context.RecordFail(Module, method, $"equity points missing for {target}");
                return false;
            }

            if (botName != null && equityPoints.GetArrayLength() == 0)
            {
                _context.RecordFail(Module, method, $"equity is empty for {target}");
                return false;
            }

            // Statistics
            if (!CallJournalMethod("bot_journal_get_statistics", new { bot_name = botName, side = "All" }, out JsonElement statistics))
            {
                _context.RecordFail(Module, method, $"statistics failed for {target}");
                return false;
            }

            string[] statFields = new[] { "net_profit", "net_profit_percent", "deals_count", "average_holding_time", "sharpe", "profit_factor", "recovery", "profitable_deals", "losing_deals", "max_drawdown_percent", "commission", "capital_utilization_percent" };
            foreach (string field in statFields)
            {
                if (!statistics.TryGetProperty(field, out _))
                {
                    _context.RecordFail(Module, method, $"statistics field '{field}' missing for {target}");
                    return false;
                }
            }

            if (botName != null
                && (!statistics.TryGetProperty("deals_count", out JsonElement dealsCount)
                    || dealsCount.GetInt32() == 0))
            {
                _context.RecordFail(Module, method, $"no deals for {target}");
                return false;
            }

            // Drawdown
            if (!CallJournalMethod("bot_journal_get_drawdown", new { bot_name = botName }, out JsonElement drawdown))
            {
                _context.RecordFail(Module, method, $"drawdown failed for {target}");
                return false;
            }

            if (!drawdown.TryGetProperty("points", out JsonElement drawdownPoints)
                || drawdownPoints.ValueKind != JsonValueKind.Array)
            {
                _context.RecordFail(Module, method, $"drawdown points missing for {target}");
                return false;
            }

            // Volume
            if (!CallJournalMethod("bot_journal_get_volume", new { bot_name = botName }, out JsonElement volume))
            {
                _context.RecordFail(Module, method, $"volume failed for {target}");
                return false;
            }

            if (!volume.TryGetProperty("points", out JsonElement volumePoints)
                || volumePoints.ValueKind != JsonValueKind.Array)
            {
                _context.RecordFail(Module, method, $"volume points missing for {target}");
                return false;
            }

            // Open positions
            if (!CallJournalMethod("bot_journal_get_open_positions", new { bot_name = botName, limit = 100, offset = 0 }, out JsonElement openPositions))
            {
                _context.RecordFail(Module, method, $"open_positions failed for {target}");
                return false;
            }

            if (!openPositions.TryGetProperty("positions", out _)
                || !openPositions.TryGetProperty("count", out _))
            {
                _context.RecordFail(Module, method, $"open_positions fields missing for {target}");
                return false;
            }

            // Closed positions
            if (!CallJournalMethod("bot_journal_get_closed_positions", new { bot_name = botName, include_failed = false, limit = 100, offset = 0 }, out JsonElement closedPositions))
            {
                _context.RecordFail(Module, method, $"closed_positions failed for {target}");
                return false;
            }

            if (!closedPositions.TryGetProperty("positions", out JsonElement closedItems)
                || !closedPositions.TryGetProperty("count", out JsonElement closedCount))
            {
                _context.RecordFail(Module, method, $"closed_positions fields missing for {target}");
                return false;
            }

            if (botName != null && closedCount.GetInt32() == 0)
            {
                _context.RecordFail(Module, method, $"no closed positions for {target}");
                return false;
            }

            return true;
        }

        private bool CallJournalMethod(string method, object request, out JsonElement config)
        {
            config = default;

            try
            {
                _context.PrintRequest(Module, method, request);
                string response = _context.Client.ToolsCall(method, request);
                _context.PrintResponse(response);
                return TryParseConfig(response, method, out config);
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
                return false;
            }
        }

        private bool ConfigureDataSetForRun(string method)
        {
            return ConfigureDataSetWithPeriodEnd(method, "2024-06-30T00:00:00");
        }

        private bool ConfigureDataSetWithPeriodEnd(string method, string dateTo)
        {
            const string setMethod = "tester_data_set_config";

            object request = new
            {
                source_type = "Set",
                set_name = TestSetName,
                type_tester_data = "Candle",
                date_from = "2024-01-01T00:00:00",
                date_to = dateTo,
                delete_trades_from_memory = true
            };

            try
            {
                _context.PrintRequest(Module, setMethod, request);
                string response = _context.Client.ToolsCall(setMethod, request);
                _context.PrintResponse(response);

                if (!TryParseConfig(response, setMethod, out JsonElement config))
                {
                    _context.RecordFail(Module, method, "failed to configure data set");
                    return false;
                }

                if (!config.TryGetProperty("set_name", out JsonElement setName)
                    || setName.GetString() != TestSetName)
                {
                    _context.RecordFail(Module, method, "data set name mismatch");
                    return false;
                }

                return true;
            }
            catch (Exception error)
            {
                _context.RecordFail(Module, method, $"ConfigureDataSetForRun failed: {error.Message}");
                return false;
            }
        }

        private bool IsDataSetAvailable(string setName)
        {
            const string getMethod = "tester_data_get_available_sets";

            try
            {
                string response = _context.Client.ToolsCall(getMethod, new { });

                using (JsonDocument document = JsonDocument.Parse(response))
                {
                    JsonElement result = document.RootElement;

                    if (!result.TryGetProperty("IsError", out JsonElement isError) || isError.GetBoolean())
                    {
                        return false;
                    }

                    string text = result.GetProperty("Content")[0].GetProperty("Text").GetString() ?? string.Empty;

                    using (JsonDocument innerDocument = JsonDocument.Parse(text))
                    {
                        foreach (JsonElement item in innerDocument.RootElement.EnumerateArray())
                        {
                            if (item.ValueKind == JsonValueKind.String && item.GetString() == setName)
                            {
                                return true;
                            }
                        }
                    }
                }

                return false;
            }
            catch
            {
                return false;
            }
        }

        private bool WaitForTesterSecurities(string method, out string securityName, out string securityClass)
        {
            securityName = string.Empty;
            securityClass = string.Empty;
            const string getMethod = "tester_get_securities";
            DateTime deadline = DateTime.Now.AddSeconds(60);

            try
            {
                while (DateTime.Now < deadline)
                {
                    string response = _context.Client.ToolsCall(getMethod, new { });

                    if (!TryParseConfig(response, getMethod, out JsonElement config))
                    {
                        Thread.Sleep(500);
                        continue;
                    }

                    if (!config.TryGetProperty("securities", out JsonElement securities)
                        || securities.ValueKind != JsonValueKind.Array)
                    {
                        Thread.Sleep(500);
                        continue;
                    }

                    if (securities.GetArrayLength() == 0)
                    {
                        Thread.Sleep(500);
                        continue;
                    }

                    _context.PrintRequest(Module, getMethod, new { });
                    _context.PrintResponse(response);

                    JsonElement first = securities[0];
                    JsonElement candleFrames;
                    if (!first.TryGetProperty("candle_time_frames", out candleFrames)
                        || candleFrames.ValueKind != JsonValueKind.Array)
                    {
                        _context.RecordFail(Module, getMethod, "candle_time_frames array missing in tester_get_securities");
                        return false;
                    }
                    securityName = first.GetProperty("name").GetString() ?? string.Empty;
                    securityClass = first.GetProperty("class_name").GetString() ?? string.Empty;
                    return true;
                }

                _context.RecordFail(Module, method, "tester has no securities after timeout. Cannot run simulation.");
                return false;
            }
            catch (Exception error)
            {
                _context.RecordFail(Module, method, $"WaitForTesterSecurities failed: {error.Message}");
                return false;
            }
        }

        private string CreateRobot(string method, string strategyName)
        {
            const string createMethod = "bot_create";

            try
            {
                object request = new { strategy_name = strategyName };
                _context.PrintRequest(Module, createMethod, request);
                string response = _context.Client.ToolsCall(createMethod, request);
                _context.PrintResponse(response);

                if (!TryParseConfig(response, createMethod, out JsonElement config))
                {
                    _context.RecordFail(Module, method, "failed to create robot");
                    return string.Empty;
                }

                if (!config.TryGetProperty("name", out JsonElement name))
                {
                    _context.RecordFail(Module, method, "created robot name missing");
                    return string.Empty;
                }

                return name.GetString() ?? string.Empty;
            }
            catch (Exception error)
            {
                _context.RecordFail(Module, method, $"CreateRobot failed: {error.Message}");
                return string.Empty;
            }
        }

        private bool SetRobotRegime(string method, string botName, string regime)
        {
            const string setParamsMethod = "bot_set_params";

            try
            {
                object request = new
                {
                    bot_id = botName,
                    parameters = new Dictionary<string, object> { { "Regime", regime } }
                };

                _context.PrintRequest(Module, setParamsMethod, request);
                string response = _context.Client.ToolsCall(setParamsMethod, request);
                _context.PrintResponse(response);

                if (!TryParseConfig(response, setParamsMethod, out JsonElement config))
                {
                    _context.RecordFail(Module, method, "failed to set robot regime");
                    return false;
                }

                if (!config.TryGetProperty("updated_count", out JsonElement updatedCount)
                    || updatedCount.GetInt32() != 1)
                {
                    _context.RecordFail(Module, method, "robot regime was not updated");
                    return false;
                }

                return true;
            }
            catch (Exception error)
            {
                _context.RecordFail(Module, method, $"SetRobotRegime failed: {error.Message}");
                return false;
            }
        }

        private bool SetScreenerTradeParameters(string method, string botName)
        {
            const string setParamsMethod = "bot_set_params";

            try
            {
                object request = new
                {
                    bot_id = botName,
                    parameters = new Dictionary<string, object>
                    {
                        { "Regime", "On" },
                        { "Volatility cluster to trade", 0 }
                    }
                };

                _context.PrintRequest(Module, setParamsMethod, request);
                string response = _context.Client.ToolsCall(setParamsMethod, request);
                _context.PrintResponse(response);

                if (!TryParseConfig(response, setParamsMethod, out JsonElement config))
                {
                    _context.RecordFail(Module, method, "failed to set screener parameters");
                    return false;
                }

                if (!config.TryGetProperty("updated_count", out JsonElement updatedCount)
                    || updatedCount.GetInt32() != 2)
                {
                    _context.RecordFail(Module, method, $"screener parameters were not updated (updated_count={updatedCount})");
                    return false;
                }

                return true;
            }
            catch (Exception error)
            {
                _context.RecordFail(Module, method, $"SetScreenerTradeParameters failed: {error.Message}");
                return false;
            }
        }

        private bool ConfigureRobotTab(string method, string botName, string securityName, string securityClass)
        {
            const string getSourcesMethod = "bot_get_sources";
            const string setConfigMethod = "bot_set_config_tab_simple";

            try
            {
                // Find first Simple tab.
                string sourcesResponse = _context.Client.ToolsCall(getSourcesMethod, new { bot_id = botName });
                if (!TryParseConfig(sourcesResponse, getSourcesMethod, out JsonElement sourcesConfig))
                {
                    _context.RecordFail(Module, method, "failed to get robot sources");
                    return false;
                }

                if (!sourcesConfig.TryGetProperty("sources", out JsonElement sources)
                    || sources.ValueKind != JsonValueKind.Array)
                {
                    _context.RecordFail(Module, method, "sources missing");
                    return false;
                }

                string tabName = string.Empty;
                foreach (JsonElement source in sources.EnumerateArray())
                {
                    if (source.TryGetProperty("type", out JsonElement type)
                        && type.GetString() == "Simple"
                        && source.TryGetProperty("name", out JsonElement name))
                    {
                        tabName = name.GetString() ?? string.Empty;
                        break;
                    }
                }

                if (string.IsNullOrWhiteSpace(tabName))
                {
                    _context.RecordFail(Module, method, "no Simple tab found");
                    return false;
                }

                object request = new
                {
                    bot_id = botName,
                    tab_name = tabName,
                    server_type = "Tester",
                    portfolio_name = "GodMode",
                    security_name = securityName,
                    security_class = securityClass,
                    time_frame = "Min30"
                };

                _context.PrintRequest(Module, setConfigMethod, request);
                string response = _context.Client.ToolsCall(setConfigMethod, request);
                _context.PrintResponse(response);

                if (!TryParseConfig(response, setConfigMethod, out JsonElement config))
                {
                    _context.RecordFail(Module, method, "failed to configure robot tab");
                    return false;
                }

                if (config.GetProperty("security_name").GetString() != securityName)
                {
                    _context.RecordFail(Module, method, "security_name mismatch");
                    return false;
                }

                return true;
            }
            catch (Exception error)
            {
                _context.RecordFail(Module, method, $"ConfigureRobotTab failed: {error.Message}");
                return false;
            }
        }

        private void WaitForTabSubscription(string method)
        {
            // The connector subscribes to the tester server asynchronously.
            // Wait long enough for the subscription to complete and for the
            // 5-second "security just started" guard in TestingStart to expire.
            Thread.Sleep(6000);
        }

        private bool StartTester(string method)
        {
            const string startMethod = "tester_start";
            DateTime deadline = DateTime.Now.AddSeconds(120);

            try
            {
                while (DateTime.Now < deadline)
                {
                    object request = new { fast_forward = true };
                    _context.PrintRequest(Module, startMethod, request);
                    string response = _context.Client.ToolsCall(startMethod, request);
                    _context.PrintResponse(response);

                    // тестер отклоняет старт, пока идёт подключение бумаг в торги,
                    // поэтому повторяем запрос до перехода в Play
                    if (IsTesterRegimePlay(response))
                    {
                        return true;
                    }

                    Thread.Sleep(2000);
                }

                _context.RecordFail(Module, method, "tester did not reach Play regime in 120s");
                return false;
            }
            catch (Exception error)
            {
                _context.RecordFail(Module, method, $"StartTester failed: {error.Message}");
                return false;
            }
        }

        private bool IsTesterRegimePlay(string response)
        {
            try
            {
                using (JsonDocument document = JsonDocument.Parse(response))
                {
                    JsonElement result = document.RootElement;

                    if (!result.TryGetProperty("IsError", out JsonElement isError) || isError.GetBoolean())
                    {
                        return false;
                    }

                    string text = result.GetProperty("Content")[0].GetProperty("Text").GetString() ?? string.Empty;

                    using (JsonDocument innerDocument = JsonDocument.Parse(text))
                    {
                        return innerDocument.RootElement.TryGetProperty("regime", out JsonElement regime)
                            && regime.GetString() == "Play";
                    }
                }
            }
            catch
            {
                return false;
            }
        }

        private bool EnableFastForward(string method)
        {
            const string statusMethod = "tester_get_status";
            const string fastForwardMethod = "tester_fast_forward";
            DateTime deadline = DateTime.Now.AddSeconds(30);

            try
            {
                while (DateTime.Now < deadline)
                {
                    string statusResponse = _context.Client.ToolsCall(statusMethod, new { });
                    if (!TryParseConfig(statusResponse, statusMethod, out JsonElement status))
                    {
                        Thread.Sleep(100);
                        continue;
                    }

                    bool fastForward = status.GetProperty("fast_forward").GetBoolean();

                    if (fastForward)
                    {
                        return true;
                    }

                    _context.PrintRequest(Module, fastForwardMethod, new { });
                    string response = _context.Client.ToolsCall(fastForwardMethod, new { });
                    _context.PrintResponse(response);

                    Thread.Sleep(100);
                }

                _context.RecordFail(Module, method, "failed to enable tester fast forward");
                return false;
            }
            catch (Exception error)
            {
                _context.RecordFail(Module, method, $"EnableFastForward failed: {error.Message}");
                return false;
            }
        }

        private bool WaitForTesterCompletion(string method, List<string> statusLog)
        {
            const string statusMethod = "tester_get_status";
            DateTime deadline = DateTime.Now.AddSeconds(300);

            // Take an initial snapshot so very fast simulations still produce
            // more than one status log entry.
            try
            {
                string response = _context.Client.ToolsCall(statusMethod, new { });

                if (TryParseConfig(response, statusMethod, out JsonElement initialStatus))
                {
                    string regime = initialStatus.GetProperty("regime").GetString() ?? string.Empty;
                    string timeNow = initialStatus.GetProperty("time_now").GetString() ?? string.Empty;
                    double progress = initialStatus.GetProperty("progress_percent").GetDouble();
                    statusLog.Add($"{regime}|{timeNow}|{progress}%");
                }
            }
            catch
            {
                // ignore initial poll errors
            }

            while (DateTime.Now < deadline)
            {
                try
                {
                    string response = _context.Client.ToolsCall(statusMethod, new { });
                    if (!TryParseConfig(response, statusMethod, out JsonElement status))
                    {
                        Thread.Sleep(1000);
                        continue;
                    }

                    string regime = status.GetProperty("regime").GetString() ?? string.Empty;
                    string timeNow = status.GetProperty("time_now").GetString() ?? string.Empty;
                    string timeEnd = status.GetProperty("time_end").GetString() ?? string.Empty;
                    double progress = status.GetProperty("progress_percent").GetDouble();

                    string logEntry = $"{regime}|{timeNow}|{progress}%";
                    statusLog.Add(logEntry);

                    if (regime == "Pause"
                        && DateTime.TryParse(timeNow, out DateTime now)
                        && DateTime.TryParse(timeEnd, out DateTime end)
                        && now >= end)
                    {
                        return true;
                    }

                    // A data-exhaustion stop ends the run before time_end; a status without the field keeps the time-based oracle.
                    if (ReadDataExhausted(status))
                    {
                        return true;
                    }

                    if (regime == "NotActive")
                    {
                        _context.RecordFail(Module, method, "tester stopped unexpectedly");
                        return false;
                    }
                }
                catch
                {
                    // ignore and retry
                }

                Thread.Sleep(1000);
            }

            _context.RecordFail(Module, method, "tester did not complete within timeout");
            return false;
        }

        private void TestStatusDataExhausted()
        {
            const string method = "tester_status_data_exhausted";
            const string exhaustionDateTo = "2024-07-15T00:00:00";
            const string normalEndDateTo = "2024-06-15T00:00:00";
            string botName = string.Empty;

            try
            {
                _context.Client.ToolsCall("tester_stop", new { });

                if (!WaitForTesterServer())
                {
                    return;
                }

                if (!IsDataSetAvailable(TestSetName))
                {
                    _context.RecordPass(Module, method, $"data set '{TestSetName}' not found, test skipped (run the Data module first)");
                    return;
                }

                if (!ConfigureDataSetWithPeriodEnd(method, exhaustionDateTo))
                {
                    return;
                }

                if (!WaitForTesterSecurities(method, out string securityName, out string securityClass))
                {
                    return;
                }

                botName = CreateRobot(method, "ParabolicBollinger");
                if (string.IsNullOrWhiteSpace(botName))
                {
                    return;
                }

                if (!SetRobotRegime(method, botName, "On"))
                {
                    return;
                }

                if (!ConfigureRobotTab(method, botName, securityName, securityClass))
                {
                    return;
                }

                WaitForTabSubscription(method);

                ScenarioDataExhaustion(method + "_S1", exhaustionDateTo);
                ScenarioManualPause(method + "_S2", exhaustionDateTo);
                ScenarioNormalEnd(method + "_S3", normalEndDateTo);
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
            finally
            {
                StopTesterQuietly();

                if (!string.IsNullOrWhiteSpace(botName))
                {
                    try
                    {
                        _context.Client.ToolsCall("bot_delete", new { bot_id = botName });
                    }
                    catch
                    {
                        // ignore cleanup errors
                    }
                }
            }
        }

        private void ScenarioDataExhaustion(string check, string dateTo)
        {
            if (!ConfigureDataSetWithPeriodEnd(check, dateTo))
            {
                return;
            }

            if (!StartTester(check))
            {
                return;
            }

            if (!EnableFastForward(check))
            {
                return;
            }

            if (!WaitForTesterRegime(check, "Pause", 120, out JsonElement status))
            {
                return;
            }

            bool fieldPresent = status.TryGetProperty("data_exhausted", out JsonElement flag);
            bool dataExhausted = fieldPresent && flag.ValueKind == JsonValueKind.True;

            if (dataExhausted && TryTimeNowBeforeTimeEnd(status))
            {
                _context.RecordPass(Module, check, "exhaustion stop reported: data_exhausted=true, time_now<time_end");
                return;
            }

            _context.RecordFail(Module, check,
                $"expected data_exhausted=true with time_now<time_end; field_present={fieldPresent}, data_exhausted={dataExhausted}, time_now_before_end={TryTimeNowBeforeTimeEnd(status)}");
        }

        private void ScenarioManualPause(string check, string dateTo)
        {
            StopTesterQuietly();

            if (!ConfigureDataSetWithPeriodEnd(check, dateTo))
            {
                return;
            }

            if (!StartTester(check))
            {
                return;
            }

            if (!EnableFastForward(check))
            {
                return;
            }

            _context.PrintRequest(Module, "tester_pause", new { });
            string pauseResponse = _context.Client.ToolsCall("tester_pause", new { });
            _context.PrintResponse(pauseResponse);

            if (!WaitForTesterRegime(check, "Pause", 60, out JsonElement status))
            {
                return;
            }

            if (ReadDataExhausted(status))
            {
                _context.RecordFail(Module, check, "user pause reported data_exhausted=true");
                return;
            }

            _context.RecordPass(Module, check, "user pause keeps data_exhausted false");
        }

        private void ScenarioNormalEnd(string check, string dateTo)
        {
            StopTesterQuietly();

            if (!ConfigureDataSetWithPeriodEnd(check, dateTo))
            {
                return;
            }

            if (!StartTester(check))
            {
                return;
            }

            if (!EnableFastForward(check))
            {
                return;
            }

            List<string> statusLog = new List<string>();
            if (!WaitForTesterCompletion(check, statusLog))
            {
                return;
            }

            string response = _context.Client.ToolsCall("tester_get_status", new { });
            if (!TryParseConfig(response, "tester_get_status", out JsonElement status))
            {
                _context.RecordFail(Module, check, "final status is unreadable");
                return;
            }

            if (ReadDataExhausted(status))
            {
                _context.RecordFail(Module, check, "normal period end reported data_exhausted=true");
                return;
            }

            string regime = status.GetProperty("regime").GetString() ?? string.Empty;
            if (regime != "Pause" || !TryTimeNowAtOrAfterTimeEnd(status))
            {
                _context.RecordFail(Module, check, $"normal end oracle not met: regime={regime}");
                return;
            }

            _context.RecordPass(Module, check, "normal period end: Pause with time_now>=time_end, data_exhausted=false");
        }

        private void StopTesterQuietly()
        {
            try
            {
                _context.Client.ToolsCall("tester_stop", new { });
            }
            catch
            {
                // ignore stop errors between scenarios
            }

            Thread.Sleep(500);
        }

        private bool WaitForTesterRegime(string method, string expectedRegime, int timeoutSeconds, out JsonElement status)
        {
            const string statusMethod = "tester_get_status";
            status = default;
            DateTime deadline = DateTime.Now.AddSeconds(timeoutSeconds);

            while (DateTime.Now < deadline)
            {
                try
                {
                    string response = _context.Client.ToolsCall(statusMethod, new { });

                    if (TryParseConfig(response, statusMethod, out JsonElement current))
                    {
                        string regime = current.GetProperty("regime").GetString() ?? string.Empty;

                        if (regime == expectedRegime)
                        {
                            status = current;
                            return true;
                        }

                        if (regime == "NotActive")
                        {
                            _context.RecordFail(Module, method, $"tester stopped unexpectedly while waiting for {expectedRegime}");
                            return false;
                        }
                    }
                }
                catch
                {
                    // ignore and retry
                }

                Thread.Sleep(1000);
            }

            _context.RecordFail(Module, method, $"tester did not reach {expectedRegime} within {timeoutSeconds}s");
            return false;
        }

        // Absence of the flag is false: engines predating the field never report the exhaustion stop.
        private static bool ReadDataExhausted(JsonElement status)
        {
            return status.TryGetProperty("data_exhausted", out JsonElement flag)
                && flag.ValueKind == JsonValueKind.True;
        }

        private static bool TryTimeNowBeforeTimeEnd(JsonElement status)
        {
            return TryParseStatusTimes(status, out DateTime now, out DateTime end) && now < end;
        }

        private static bool TryTimeNowAtOrAfterTimeEnd(JsonElement status)
        {
            return TryParseStatusTimes(status, out DateTime now, out DateTime end) && now >= end;
        }

        private static bool TryParseStatusTimes(JsonElement status, out DateTime now, out DateTime end)
        {
            string timeNow = status.GetProperty("time_now").GetString() ?? string.Empty;
            string timeEnd = status.GetProperty("time_end").GetString() ?? string.Empty;
            bool nowParsed = DateTime.TryParse(timeNow, out now);
            bool endParsed = DateTime.TryParse(timeEnd, out end);
            return nowParsed && endParsed;
        }

        private void TestScreenerConfiguration()
        {
            const string method = "tester_screener_configuration";
            string botName = string.Empty;

            try
            {
                _context.Client.ToolsCall("tester_stop", new { });

                if (!WaitForTesterServer())
                {
                    return;
                }

                if (!IsDataSetAvailable(TestSetName))
                {
                    _context.RecordPass(Module, method, $"data set '{TestSetName}' not found, test skipped (run the Data module first)");
                    return;
                }

                if (!ConfigureDataSetForRun(method))
                {
                    return;
                }

                List<(string Name, string Class)> securities = GetTesterSecuritiesList(method);

                if (securities == null || securities.Count == 0)
                {
                    _context.RecordPass(Module, method, "no tester securities available, screener test skipped");
                    return;
                }

                botName = CreateRobot(method, "AlgoStart1LinearRegression");
                if (string.IsNullOrWhiteSpace(botName))
                {
                    return;
                }

                string tabName = GetScreenerTabName(method, botName);
                if (string.IsNullOrWhiteSpace(tabName))
                {
                    return;
                }

                if (!ConfigureScreenerTab(method, botName, tabName, securities))
                {
                    return;
                }

                if (!WaitForScreenerTabs(method, botName, tabName, securities.Count))
                {
                    return;
                }

                // The default volatility cluster filter prevents trading when only
                // two securities are loaded. Disable it so the screener can trade.
                if (!SetScreenerTradeParameters(method, botName))
                {
                    return;
                }

                if (!StartTester(method))
                {
                    return;
                }

                if (!EnableFastForward(method))
                {
                    return;
                }

                List<string> statusLog = new List<string>();
                if (!WaitForTesterCompletion(method, statusLog))
                {
                    return;
                }

                object statisticsRequest = new { bot_name = botName, side = "All" };
                if (!CallJournalMethod("bot_journal_get_statistics", statisticsRequest, out JsonElement statistics))
                {
                    _context.RecordFail(Module, method, "failed to get journal statistics");
                    return;
                }

                if (!statistics.TryGetProperty("deals_count", out JsonElement dealsCount)
                    || dealsCount.GetInt32() == 0)
                {
                    _context.RecordFail(Module, method, "screener finished without trades");
                    return;
                }

                _context.RecordPass(Module, method, $"bot={botName}, securities={securities.Count}, deals={dealsCount.GetInt32()}");
            }
            catch (Exception error)
            {
                _context.RecordFail(Module, method, $"TestScreenerConfiguration failed: {error.Message}");
            }
            finally
            {
                if (!string.IsNullOrWhiteSpace(botName))
                {
                    _context.Client.ToolsCall("bot_delete", new { bot_id = botName });
                }

                _context.Client.ToolsCall("tester_stop", new { });
            }
        }

        private void TestPositionSupportScreener()
        {
            const string method = "bot_set_position_support_screener";
            string botName = string.Empty;

            try
            {
                _context.Client.ToolsCall("tester_stop", new { });

                if (!WaitForTesterServer())
                {
                    _context.RecordFail(Module, method, "tester server not available");
                    return;
                }

                if (!IsDataSetAvailable(TestSetName))
                {
                    _context.RecordPass(Module, method, $"data set '{TestSetName}' not found, test skipped (run the Data module first)");
                    return;
                }

                if (!ConfigureDataSetForRun(method))
                {
                    return;
                }

                List<(string Name, string Class)> securities = GetTesterSecuritiesList(method);

                if (securities == null || securities.Count == 0)
                {
                    _context.RecordPass(Module, method, "no tester securities available, screener position support test skipped");
                    return;
                }

                botName = CreateRobot(method, "AlgoStart1LinearRegression");
                if (string.IsNullOrWhiteSpace(botName))
                {
                    return;
                }

                string tabName = GetScreenerTabName(method, botName);
                if (string.IsNullOrWhiteSpace(tabName))
                {
                    return;
                }

                if (!ConfigureScreenerTab(method, botName, tabName, securities))
                {
                    return;
                }

                if (!WaitForScreenerTabs(method, botName, tabName, securities.Count))
                {
                    return;
                }

                const string getMethod = "bot_get_position_support";
                const string setMethod = "bot_set_position_support";

                // setback_to_open/close are different on purpose
                object setRequest = new
                {
                    bot_id = botName,
                    tab_name = tabName,
                    stop_is_on = true,
                    stop_distance = 91m,
                    second_to_open_is_on = true,
                    second_to_open = 37,
                    setback_to_open_is_on = true,
                    setback_to_open_position = 9m,
                    setback_to_close_is_on = true,
                    setback_to_close_position = 21m,
                    limits_maker_only = true
                };

                _context.PrintRequest(Module, setMethod, setRequest);
                string setResponse = _context.Client.ToolsCall(setMethod, setRequest);
                _context.PrintResponse(setResponse);

                if (!TryParseConfig(setResponse, setMethod, out JsonElement setConfig))
                {
                    return;
                }

                string setError = CheckScreenerPositionSupportValues(setConfig);
                if (setError != null)
                {
                    _context.RecordFail(Module, setMethod, setError);
                    return;
                }

                object getRequest = new { bot_id = botName, tab_name = tabName };
                _context.PrintRequest(Module, getMethod, getRequest);
                string getResponse = _context.Client.ToolsCall(getMethod, getRequest);
                _context.PrintResponse(getResponse);

                if (!TryParseConfig(getResponse, getMethod, out JsonElement getConfig))
                {
                    _context.RecordFail(Module, setMethod, "failed to verify position support");
                    return;
                }

                string verifyError = CheckScreenerPositionSupportValues(getConfig);
                if (verifyError != null)
                {
                    _context.RecordFail(Module, setMethod, $"verify: {verifyError}");
                    return;
                }

                _context.RecordPass(Module, method, $"bot={botName}, tab={tabName}, tabs={securities.Count}");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, $"TestPositionSupportScreener failed: {error.Message}");
            }
            finally
            {
                if (!string.IsNullOrWhiteSpace(botName))
                {
                    _context.Client.ToolsCall("bot_delete", new { bot_id = botName });
                }

                _context.Client.ToolsCall("tester_stop", new { });
            }
        }

        private string CheckScreenerPositionSupportValues(JsonElement config)
        {
            if (config.GetProperty("stop_is_on").GetBoolean() != true) return "stop_is_on mismatch";
            if (config.GetProperty("stop_distance").GetDecimal() != 91m) return "stop_distance mismatch";
            if (config.GetProperty("second_to_open_is_on").GetBoolean() != true) return "second_to_open_is_on mismatch";
            if (config.GetProperty("second_to_open").GetDouble() != 37) return "second_to_open mismatch";
            if (config.GetProperty("setback_to_open_is_on").GetBoolean() != true) return "setback_to_open_is_on mismatch";
            if (config.GetProperty("setback_to_open_position").GetDecimal() != 9m) return "setback_to_open_position mismatch";
            if (config.GetProperty("setback_to_close_is_on").GetBoolean() != true) return "setback_to_close_is_on mismatch";
            if (config.GetProperty("setback_to_close_position").GetDecimal() != 21m) return "setback_to_close_position mismatch";
            if (config.GetProperty("limits_maker_only").GetBoolean() != true) return "limits_maker_only mismatch";
            return null;
        }

        private void TestBotPositionsScreener()
        {
            const string method = "bot_position_open_at_market_screener";
            string botName = string.Empty;

            try
            {
                _context.Client.ToolsCall("tester_stop", new { });

                if (!WaitForTesterServer())
                {
                    _context.RecordFail(Module, method, "tester server not available");
                    return;
                }

                if (!IsDataSetAvailable(TestSetName))
                {
                    _context.RecordPass(Module, method, $"data set '{TestSetName}' not found, test skipped (run the Data module first)");
                    return;
                }

                if (!ConfigureDataSetForRun(method))
                {
                    return;
                }

                List<(string Name, string Class)> securities = GetTesterSecuritiesList(method);

                if (securities == null || securities.Count == 0)
                {
                    _context.RecordPass(Module, method, "no tester securities available, screener positions test skipped");
                    return;
                }

                botName = CreateRobot(method, "AlgoStart1LinearRegression");
                if (string.IsNullOrWhiteSpace(botName))
                {
                    return;
                }

                string tabName = GetScreenerTabName(method, botName);
                if (string.IsNullOrWhiteSpace(tabName))
                {
                    return;
                }

                if (!ConfigureScreenerTab(method, botName, tabName, securities))
                {
                    return;
                }

                if (!WaitForScreenerTabs(method, botName, tabName, securities.Count))
                {
                    return;
                }

                const string getMethod = "bot_position_get_open";
                const string openMethod = "bot_position_open_at_market";
                const string closeMethod = "bot_position_close_at_market";
                string securityName = securities[0].Name;

                // security_name обязателен для скринера: открытие с несуществующей бумагой — ошибка
                object badOpen = new
                {
                    bot_id = botName,
                    tab_name = tabName,
                    side = "Buy",
                    volume = 1m,
                    security_name = "MCP_FAKE_SECURITY",
                    is_fake = true,
                    price = 100m
                };

                _context.PrintRequest(Module, openMethod, badOpen);
                string badOpenResponse = _context.Client.ToolsCall(openMethod, badOpen);
                _context.PrintResponse(badOpenResponse);

                if (!ExpectErrorContains(badOpenResponse, openMethod, "not found"))
                {
                    return;
                }

                // Fake open на внутренней вкладке по имени бумаги
                object openRequest = new
                {
                    bot_id = botName,
                    tab_name = tabName,
                    side = "Buy",
                    volume = 2m,
                    security_name = securityName,
                    is_fake = true,
                    price = 100m
                };

                _context.PrintRequest(Module, openMethod, openRequest);
                string openResponse = _context.Client.ToolsCall(openMethod, openRequest);
                _context.PrintResponse(openResponse);

                if (!TryParseConfig(openResponse, openMethod, out JsonElement opened))
                {
                    return;
                }

                int positionNumber = opened.GetProperty("position_number").GetInt32();

                // Get по скринеру без security_name — позиции всех внутренних вкладок
                object getRequest = new { bot_id = botName, tab_name = tabName };
                string getResponse = _context.Client.ToolsCall(getMethod, getRequest);

                if (!TryParseConfig(getResponse, getMethod, out JsonElement getConfig))
                {
                    return;
                }

                bool found = false;

                foreach (JsonElement position in getConfig.GetProperty("positions").EnumerateArray())
                {
                    if (position.GetProperty("security_name").GetString() == securityName
                        && position.GetProperty("position_number").GetInt32() == positionNumber)
                    {
                        found = true;
                        break;
                    }
                }

                if (!found)
                {
                    _context.RecordFail(Module, openMethod, "fake position not found in screener get_open");
                    return;
                }

                _context.RecordPass(Module, openMethod, $"security={securityName}, position_number={positionNumber}");

                // Fake close
                object closeRequest = new
                {
                    bot_id = botName,
                    tab_name = tabName,
                    position_number = positionNumber,
                    security_name = securityName,
                    is_fake = true,
                    price = 101m
                };

                _context.PrintRequest(Module, closeMethod, closeRequest);
                string closeResponse = _context.Client.ToolsCall(closeMethod, closeRequest);
                _context.PrintResponse(closeResponse);

                if (!TryParseConfig(closeResponse, closeMethod, out JsonElement closed))
                {
                    return;
                }

                string finalGetResponse = _context.Client.ToolsCall(getMethod, getRequest);

                if (!TryParseConfig(finalGetResponse, getMethod, out JsonElement finalConfig)
                    || finalConfig.GetProperty("count").GetInt32() != 0)
                {
                    _context.RecordFail(Module, closeMethod, "position remains open after close");
                    return;
                }

                _context.RecordPass(Module, closeMethod, "screener position closed");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, $"TestBotPositionsScreener failed: {error.Message}");
            }
            finally
            {
                if (!string.IsNullOrWhiteSpace(botName))
                {
                    _context.Client.ToolsCall("bot_delete", new { bot_id = botName });
                }

                _context.Client.ToolsCall("tester_stop", new { });
            }
        }

        private void TestPositionSupportUnsupportedTab()
        {
            const string getMethod = "bot_get_position_support";
            const string setMethod = "bot_set_position_support";
            string botName = string.Empty;

            try
            {
                botName = CreateRobot(getMethod, "IndexArbitrageClassic");
                if (string.IsNullOrWhiteSpace(botName))
                {
                    return;
                }

                List<string> indexTabs = GetIndexTabNames(getMethod, botName);
                if (indexTabs.Count == 0)
                {
                    _context.RecordFail(Module, getMethod, "no Index tab found in IndexArbitrageClassic");
                    return;
                }

                object getRequest = new { bot_id = botName, tab_name = indexTabs[0] };
                _context.PrintRequest(Module, getMethod, getRequest);
                string getResponse = _context.Client.ToolsCall(getMethod, getRequest);
                _context.PrintResponse(getResponse);

                if (!ExpectPositionSupportError(getResponse, getMethod, "Index"))
                {
                    return;
                }

                _context.RecordPass(Module, getMethod, "Index tab rejected with descriptive error");

                object setRequest = new { bot_id = botName, tab_name = indexTabs[0], stop_is_on = true };
                _context.PrintRequest(Module, setMethod, setRequest);
                string setResponse = _context.Client.ToolsCall(setMethod, setRequest);
                _context.PrintResponse(setResponse);

                if (!ExpectPositionSupportError(setResponse, setMethod, "Index"))
                {
                    return;
                }

                _context.RecordPass(Module, setMethod, "Index tab rejected with descriptive error");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, getMethod, $"TestPositionSupportUnsupportedTab failed: {error.Message}");
            }
            finally
            {
                if (!string.IsNullOrWhiteSpace(botName))
                {
                    _context.Client.ToolsCall("bot_delete", new { bot_id = botName });
                }
            }
        }

        private bool ExpectPositionSupportError(string response, string method, string tabType)
        {
            try
            {
                using (JsonDocument document = JsonDocument.Parse(response))
                {
                    JsonElement result = document.RootElement;

                    if (!result.TryGetProperty("IsError", out JsonElement isError) || !isError.GetBoolean())
                    {
                        _context.RecordFail(Module, method, $"expected IsError for {tabType} tab");
                        return false;
                    }

                    string text = result.GetProperty("Content")[0].GetProperty("Text").GetString() ?? string.Empty;

                    if (!text.Contains("does not support position support")
                        || !text.Contains(tabType)
                        || !text.Contains("Simple")
                        || !text.Contains("Screener"))
                    {
                        _context.RecordFail(Module, method, $"error message is not descriptive: {text}");
                        return false;
                    }
                }

                return true;
            }
            catch (Exception error)
            {
                _context.RecordFail(Module, method, $"ExpectPositionSupportError failed: {error.Message}");
                return false;
            }
        }

        private List<(string Name, string Class)> GetTesterSecuritiesList(string method)
        {
            const string getMethod = "tester_get_securities";
            DateTime deadline = DateTime.Now.AddSeconds(60);

            try
            {
                while (DateTime.Now < deadline)
                {
                    string response = _context.Client.ToolsCall(getMethod, new { });

                    if (!TryParseConfig(response, getMethod, out JsonElement config))
                    {
                        Thread.Sleep(500);
                        continue;
                    }

                    if (!config.TryGetProperty("securities", out JsonElement securities)
                        || securities.ValueKind != JsonValueKind.Array)
                    {
                        Thread.Sleep(500);
                        continue;
                    }

                    if (securities.GetArrayLength() == 0)
                    {
                        Thread.Sleep(500);
                        continue;
                    }

                    _context.PrintRequest(Module, getMethod, new { });
                    _context.PrintResponse(response);

                    List<(string, string)> result = new List<(string, string)>();

                    foreach (JsonElement item in securities.EnumerateArray())
                    {
                        string name = item.TryGetProperty("name", out JsonElement nameEl)
                            ? nameEl.GetString() ?? string.Empty
                            : string.Empty;

                        string className = item.TryGetProperty("class_name", out JsonElement classEl)
                            ? classEl.GetString() ?? string.Empty
                            : string.Empty;

                        if (!string.IsNullOrWhiteSpace(name))
                        {
                            result.Add((name, className));
                        }
                    }

                    return result;
                }

                _context.RecordFail(Module, method, "tester has no securities after timeout");
                return new List<(string, string)>();
            }
            catch (Exception error)
            {
                _context.RecordFail(Module, method, $"GetTesterSecuritiesList failed: {error.Message}");
                return new List<(string, string)>();
            }
        }

        private string GetScreenerTabName(string method, string botName)
        {
            const string getSourcesMethod = "bot_get_sources";

            try
            {
                string sourcesResponse = _context.Client.ToolsCall(getSourcesMethod, new { bot_id = botName });
                if (!TryParseConfig(sourcesResponse, getSourcesMethod, out JsonElement sourcesConfig))
                {
                    _context.RecordFail(Module, method, "failed to get robot sources");
                    return string.Empty;
                }

                if (!sourcesConfig.TryGetProperty("sources", out JsonElement sources)
                    || sources.ValueKind != JsonValueKind.Array)
                {
                    _context.RecordFail(Module, method, "sources missing");
                    return string.Empty;
                }

                foreach (JsonElement source in sources.EnumerateArray())
                {
                    if (source.TryGetProperty("type", out JsonElement type)
                        && type.GetString() == "Screener"
                        && source.TryGetProperty("name", out JsonElement name))
                    {
                        return name.GetString() ?? string.Empty;
                    }
                }

                _context.RecordFail(Module, method, "no Screener tab found");
                return string.Empty;
            }
            catch (Exception error)
            {
                _context.RecordFail(Module, method, $"GetScreenerTabName failed: {error.Message}");
                return string.Empty;
            }
        }

        private bool ConfigureScreenerTab(string method, string botName, string tabName, List<(string Name, string Class)> securities)
        {
            const string setConfigMethod = "bot_set_config_tab_screener";
            const string getConfigMethod = "bot_get_config_tab_screener";

            try
            {
                object[] securitiesArray = securities
                    .Select(s => new { name = s.Name, class_name = s.Class, is_on = true })
                    .ToArray();

                object request = new
                {
                    bot_id = botName,
                    tab_name = tabName,
                    server_type = "Tester",
                    server_name = "Tester",
                    portfolio_name = "GodMode",
                    emulator_is_on = true,
                    time_frame = "Min30",
                    securities = securitiesArray
                };

                _context.PrintRequest(Module, setConfigMethod, request);
                string response = _context.Client.ToolsCall(setConfigMethod, request);
                _context.PrintResponse(response);

                if (!TryParseConfig(response, setConfigMethod, out JsonElement config))
                {
                    _context.RecordFail(Module, method, "failed to configure screener tab");
                    return false;
                }

                if (!config.TryGetProperty("tabs_count", out JsonElement tabsCount)
                    || tabsCount.GetInt32() != securities.Count)
                {
                    // The tabs may not be created immediately. We will wait for them later.
                }

                // Verify that get_config returns the same data.
                _context.PrintRequest(Module, getConfigMethod, new { bot_id = botName, tab_name = tabName });
                string getResponse = _context.Client.ToolsCall(getConfigMethod, new { bot_id = botName, tab_name = tabName });
                _context.PrintResponse(getResponse);

                if (!TryParseConfig(getResponse, getConfigMethod, out JsonElement getConfig))
                {
                    _context.RecordFail(Module, method, "failed to get screener tab config");
                    return false;
                }

                if (!getConfig.TryGetProperty("securities", out JsonElement storedSecurities)
                    || storedSecurities.GetArrayLength() != securities.Count)
                {
                    _context.RecordFail(Module, method, "screener securities count mismatch after get_config");
                    return false;
                }

                return true;
            }
            catch (Exception error)
            {
                _context.RecordFail(Module, method, $"ConfigureScreenerTab failed: {error.Message}");
                return false;
            }
        }

        private bool WaitForScreenerTabs(string method, string botName, string tabName, int expectedCount)
        {
            const string getConfigMethod = "bot_get_config_tab_screener";
            DateTime deadline = DateTime.Now.AddSeconds(60);

            try
            {
                while (DateTime.Now < deadline)
                {
                    string response = _context.Client.ToolsCall(getConfigMethod, new { bot_id = botName, tab_name = tabName });

                    if (!TryParseConfig(response, getConfigMethod, out JsonElement config))
                    {
                        Thread.Sleep(500);
                        continue;
                    }

                    if (config.TryGetProperty("tabs_count", out JsonElement tabsCount)
                        && tabsCount.GetInt32() == expectedCount)
                    {
                        // Give the connectors a moment to finish subscribing.
                        Thread.Sleep(6000);
                        return true;
                    }

                    Thread.Sleep(500);
                }

                _context.RecordFail(Module, method, $"screener tabs did not reach expected count {expectedCount}");
                return false;
            }
            catch (Exception error)
            {
                _context.RecordFail(Module, method, $"WaitForScreenerTabs failed: {error.Message}");
                return false;
            }
        }

        #endregion

        #region Index arbitrage test

        private (string Name, string Class) FindSecurityByBaseName(List<(string Name, string Class)> securities, string baseName)
        {
            return securities.FirstOrDefault(s =>
            {
                string name = s.Name;

                if (name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                {
                    name = name.Substring(0, name.Length - 4);
                }

                return name.Equals(baseName, StringComparison.OrdinalIgnoreCase);
            });
        }

        private void TestIndexArbitrage()
        {
            const string method = "tester_index_arbitrage";
            string botName = string.Empty;

            try
            {
                _context.Client.ToolsCall("tester_stop", new { });

                if (!WaitForTesterServer())
                {
                    _context.RecordFail(Module, method, "tester server not available");
                    return;
                }

                if (!IsDataSetAvailable(TestSetName))
                {
                    _context.RecordPass(Module, method, $"data set '{TestSetName}' not found, test skipped (run the Data module first)");
                    return;
                }

                // The MOEX data set is prepared by the Data module.
                if (!ConfigureIndexArbitrageDataSet(method))
                {
                    return;
                }

                List<(string Name, string Class)> securities = GetTesterSecuritiesList(method);

                if (securities == null || securities.Count < 4)
                {
                    _context.RecordFail(Module, method, $"tester set has only {securities?.Count ?? 0} securities, need 4");
                    return;
                }

                (string Name, string Class) sber = FindSecurityByBaseName(securities, "SBER");
                (string Name, string Class) vtbr = FindSecurityByBaseName(securities, "VTBR");
                (string Name, string Class) gazp = FindSecurityByBaseName(securities, "GAZP");
                (string Name, string Class) lkoh = FindSecurityByBaseName(securities, "LKOH");

                if (string.IsNullOrWhiteSpace(sber.Name) || string.IsNullOrWhiteSpace(vtbr.Name)
                    || string.IsNullOrWhiteSpace(gazp.Name) || string.IsNullOrWhiteSpace(lkoh.Name))
                {
                    _context.RecordFail(Module, method, "required securities SBER/VTBR/GAZP/LKOH not found in tester set");
                    return;
                }

                // 3. Create robot and configure parameters.
                botName = CreateRobot(method, "IndexArbitrageClassic");
                if (string.IsNullOrWhiteSpace(botName))
                {
                    return;
                }

                if (!SetIndexArbitrageParams(method, botName))
                {
                    return;
                }

                List<string> indexTabs = GetIndexTabNames(method, botName);
                List<string> screenerTabs = GetScreenerTabNames(method, botName);

                if (indexTabs.Count < 2 || screenerTabs.Count < 2)
                {
                    _context.RecordFail(Module, method, $"robot tabs missing: index={indexTabs.Count}, screener={screenerTabs.Count}");
                    return;
                }

                // 4. Configure index tabs.
                if (!ConfigureIndexTab(method, botName, indexTabs[0], new[] { sber, vtbr }, "A0+A1"))
                {
                    return;
                }

                if (!ConfigureIndexTab(method, botName, indexTabs[1], new[] { gazp, lkoh }, "A0+A1"))
                {
                    return;
                }

                if (!WaitForIndexTabs(method, botName, indexTabs[0], 2)
                    || !WaitForIndexTabs(method, botName, indexTabs[1], 2))
                {
                    return;
                }

                // 5. Configure screener tabs.
                if (!ConfigureScreenerTab(method, botName, screenerTabs[0], new List<(string, string)> { sber, vtbr }))
                {
                    return;
                }

                if (!ConfigureScreenerTab(method, botName, screenerTabs[1], new List<(string, string)> { gazp, lkoh }))
                {
                    return;
                }

                if (!WaitForScreenerTabs(method, botName, screenerTabs[0], 2)
                    || !WaitForScreenerTabs(method, botName, screenerTabs[1], 2))
                {
                    return;
                }

                // 6. Run tester.
                if (!StartTester(method))
                {
                    return;
                }

                if (!EnableFastForward(method))
                {
                    return;
                }

                List<string> statusLog = new List<string>();
                if (!WaitForTesterCompletion(method, statusLog))
                {
                    return;
                }

                // 7. Verify closed positions.
                if (!CallJournalMethod("bot_journal_get_closed_positions", new { bot_name = botName, include_failed = false, limit = 100, offset = 0 }, out JsonElement closedPositions))
                {
                    _context.RecordFail(Module, method, "failed to get closed positions");
                    return;
                }

                if (!closedPositions.TryGetProperty("count", out JsonElement closedCount)
                    || closedCount.GetInt32() == 0)
                {
                    _context.RecordFail(Module, method, "no closed positions after index arbitrage test");
                    return;
                }

                _context.RecordPass(Module, method, $"bot={botName}, closed_positions={closedCount.GetInt32()}");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, $"TestIndexArbitrage failed: {error.Message}");
            }
            finally
            {
                if (!string.IsNullOrWhiteSpace(botName))
                {
                    try
                    {
                        _context.Client.ToolsCall("bot_delete", new { bot_id = botName });
                    }
                    catch
                    {
                        // ignore cleanup errors
                    }
                }

                try
                {
                    _context.Client.ToolsCall("tester_stop", new { });
                }
                catch
                {
                    // ignore cleanup errors
                }
            }
        }


        private bool ConfigureIndexArbitrageDataSet(string method)
        {
            const string setMethod = "tester_data_set_config";
            const string setName = TestSetName;

            object request = new
            {
                source_type = "Set",
                set_name = setName,
                type_tester_data = "Candle",
                date_from = "2024-01-01T00:00:00",
                date_to = "2024-06-30T00:00:00",
                delete_trades_from_memory = true
            };

            try
            {
                _context.PrintRequest(Module, setMethod, request);
                string response = _context.Client.ToolsCall(setMethod, request);
                _context.PrintResponse(response);

                if (!TryParseConfig(response, setMethod, out JsonElement config))
                {
                    _context.RecordFail(Module, method, "failed to configure tester data set");
                    return false;
                }

                if (!config.TryGetProperty("set_name", out JsonElement setNameEl)
                    || setNameEl.GetString() != setName)
                {
                    _context.RecordFail(Module, method, "tester data set name mismatch");
                    return false;
                }

                return true;
            }
            catch (Exception error)
            {
                _context.RecordFail(Module, method, $"ConfigureIndexArbitrageDataSet failed: {error.Message}");
                return false;
            }
        }

        private List<string> GetIndexTabNames(string method, string botName)
        {
            const string getSourcesMethod = "bot_get_sources";
            List<string> result = new List<string>();

            try
            {
                string sourcesResponse = _context.Client.ToolsCall(getSourcesMethod, new { bot_id = botName });
                if (!TryParseConfig(sourcesResponse, getSourcesMethod, out JsonElement sourcesConfig))
                {
                    _context.RecordFail(Module, method, "failed to get robot sources for index tabs");
                    return result;
                }

                if (!sourcesConfig.TryGetProperty("sources", out JsonElement sources)
                    || sources.ValueKind != JsonValueKind.Array)
                {
                    _context.RecordFail(Module, method, "sources missing");
                    return result;
                }

                foreach (JsonElement source in sources.EnumerateArray())
                {
                    if (source.TryGetProperty("type", out JsonElement type)
                        && type.GetString() == "Index"
                        && source.TryGetProperty("name", out JsonElement name))
                    {
                        result.Add(name.GetString() ?? string.Empty);
                    }
                }

                return result;
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, $"GetIndexTabNames failed: {error.Message}");
                return result;
            }
        }

        private List<string> GetScreenerTabNames(string method, string botName)
        {
            const string getSourcesMethod = "bot_get_sources";
            List<string> result = new List<string>();

            try
            {
                string sourcesResponse = _context.Client.ToolsCall(getSourcesMethod, new { bot_id = botName });
                if (!TryParseConfig(sourcesResponse, getSourcesMethod, out JsonElement sourcesConfig))
                {
                    _context.RecordFail(Module, method, "failed to get robot sources for screener tabs");
                    return result;
                }

                if (!sourcesConfig.TryGetProperty("sources", out JsonElement sources)
                    || sources.ValueKind != JsonValueKind.Array)
                {
                    _context.RecordFail(Module, method, "sources missing");
                    return result;
                }

                foreach (JsonElement source in sources.EnumerateArray())
                {
                    if (source.TryGetProperty("type", out JsonElement type)
                        && type.GetString() == "Screener"
                        && source.TryGetProperty("name", out JsonElement name))
                    {
                        result.Add(name.GetString() ?? string.Empty);
                    }
                }

                return result;
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, $"GetScreenerTabNames failed: {error.Message}");
                return result;
            }
        }

        private bool SetIndexArbitrageParams(string method, string botName)
        {
            const string setParamsMethod = "bot_set_params";

            try
            {
                object request = new
                {
                    bot_id = botName,
                    parameters = new Dictionary<string, object>
                    {
                        { "Regime", "On" },
                        { "Regime Close Position", "Reverse signal" },
                        { "Correlatioin min value", 0.5m }
                    }
                };

                _context.PrintRequest(Module, setParamsMethod, request);
                string response = _context.Client.ToolsCall(setParamsMethod, request);
                _context.PrintResponse(response);

                if (!TryParseConfig(response, setParamsMethod, out JsonElement config))
                {
                    _context.RecordFail(Module, method, "failed to set index arbitrage parameters");
                    return false;
                }

                if (!config.TryGetProperty("updated_count", out JsonElement updatedCount)
                    || updatedCount.GetInt32() != 3)
                {
                    _context.RecordFail(Module, method, $"index arbitrage parameters were not updated (updated_count={updatedCount})");
                    return false;
                }

                return true;
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, $"SetIndexArbitrageParams failed: {error.Message}");
                return false;
            }
        }

        private bool ConfigureIndexTab(string method, string botName, string tabName, (string Name, string Class)[] securities, string formula)
        {
            const string setConfigMethod = "bot_set_config_tab_index";
            const string getConfigMethod = "bot_get_config_tab_index";

            try
            {
                object[] securitiesArray = securities
                    .Select(s => new { name = s.Name, class_name = s.Class, is_on = true })
                    .ToArray();

                object request = new
                {
                    bot_id = botName,
                    tab_name = tabName,
                    server_type = "Tester",
                    server_name = "Tester",
                    portfolio_name = "GodMode",
                    emulator_is_on = true,
                    time_frame = "Min30",
                    user_formula = formula,
                    calculation_depth = 1000,
                    auto_formula = new
                    {
                        regime = "Off",
                        day_of_week = "Tuesday",
                        hour = 12,
                        sec_count = securities.Length,
                        days_look_back = 10,
                        sort_type = "FirstInArray",
                        mult_type = "EqualWeighted",
                        write_log_on_rebuild = false
                    },
                    securities = securitiesArray
                };

                _context.PrintRequest(Module, setConfigMethod, request);
                string response = _context.Client.ToolsCall(setConfigMethod, request);
                _context.PrintResponse(response);

                if (!TryParseConfig(response, setConfigMethod, out JsonElement config))
                {
                    _context.RecordFail(Module, method, $"failed to configure index tab '{tabName}'");
                    return false;
                }

                if (!config.TryGetProperty("tabs_count", out JsonElement tabsCount)
                    || tabsCount.GetInt32() != securities.Length)
                {
                    // Tabs may not be created immediately; we will wait for them later.
                }

                // Verify that get_config returns the same data.
                _context.PrintRequest(Module, getConfigMethod, new { bot_id = botName, tab_name = tabName });
                string getResponse = _context.Client.ToolsCall(getConfigMethod, new { bot_id = botName, tab_name = tabName });
                _context.PrintResponse(getResponse);

                if (!TryParseConfig(getResponse, getConfigMethod, out JsonElement getConfig))
                {
                    _context.RecordFail(Module, method, $"failed to get index tab config for '{tabName}'");
                    return false;
                }

                if (!getConfig.TryGetProperty("securities", out JsonElement storedSecurities)
                    || storedSecurities.GetArrayLength() != securities.Length)
                {
                    _context.RecordFail(Module, method, $"index securities count mismatch after get_config for '{tabName}'");
                    return false;
                }

                if (!VerifyAutoFormulaConfig(getConfig, securities.Length))
                {
                    _context.RecordFail(Module, method, $"auto-formula config mismatch after get_config for '{tabName}'");
                    return false;
                }

                return true;
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, $"ConfigureIndexTab failed: {error.Message}");
                return false;
            }
        }

        private bool VerifyAutoFormulaConfig(JsonElement config, int expectedSecCount)
        {
            if (!config.TryGetProperty("auto_formula", out JsonElement autoFormula)
                || autoFormula.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            string regime = autoFormula.TryGetProperty("regime", out JsonElement regimeElement)
                ? regimeElement.GetString() ?? string.Empty
                : string.Empty;

            if (regime != "Off")
            {
                return false;
            }

            string sortType = autoFormula.TryGetProperty("sort_type", out JsonElement sortTypeElement)
                ? sortTypeElement.GetString() ?? string.Empty
                : string.Empty;

            if (sortType != "FirstInArray")
            {
                return false;
            }

            string multType = autoFormula.TryGetProperty("mult_type", out JsonElement multTypeElement)
                ? multTypeElement.GetString() ?? string.Empty
                : string.Empty;

            if (multType != "EqualWeighted")
            {
                return false;
            }

            int secCount = autoFormula.TryGetProperty("sec_count", out JsonElement secCountElement)
                ? secCountElement.GetInt32()
                : 0;

            if (secCount != expectedSecCount)
            {
                return false;
            }

            return true;
        }

        private bool WaitForIndexTabs(string method, string botName, string tabName, int expectedCount)
        {
            const string getConfigMethod = "bot_get_config_tab_index";
            DateTime deadline = DateTime.Now.AddSeconds(60);

            try
            {
                while (DateTime.Now < deadline)
                {
                    string response = _context.Client.ToolsCall(getConfigMethod, new { bot_id = botName, tab_name = tabName });

                    if (!TryParseConfig(response, getConfigMethod, out JsonElement config))
                    {
                        Thread.Sleep(500);
                        continue;
                    }

                    if (config.TryGetProperty("tabs_count", out JsonElement tabsCount)
                        && tabsCount.GetInt32() == expectedCount)
                    {
                        // Give the connectors a moment to finish subscribing.
                        Thread.Sleep(6000);
                        return true;
                    }

                    Thread.Sleep(500);
                }

                _context.RecordFail(Module, method, $"index tabs '{tabName}' did not reach expected count {expectedCount}");
                return false;
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, $"WaitForIndexTabs failed: {error.Message}");
                return false;
            }
        }

        #endregion

        #region SSE collector

        private class SseCollector
        {
            private readonly McpApiClient _client;
            private readonly Predicate<string> _filter;
            private readonly List<string> _events = new List<string>();
            private readonly object _locker = new object();
            private HttpResponseMessage? _response;
            private Stream? _stream;
            private StreamReader? _reader;
            private Thread? _thread;
            private bool _stopRequested;

            public SseCollector(McpApiClient client, Predicate<string> filter)
            {
                _client = client;
                _filter = filter;
            }

            public void Start()
            {
                _stopRequested = false;
                _thread = new Thread(ReadLoop);
                _thread.IsBackground = true;
                _thread.Start();
            }

            public void Stop(TimeSpan waitForRemaining)
            {
                // Give the reader a chance to pick up events that were in flight
                // before asking it to shut down.
                if (waitForRemaining > TimeSpan.Zero)
                {
                    Thread.Sleep(waitForRemaining);
                }

                _stopRequested = true;

                try
                {
                    _response?.Dispose();
                }
                catch
                {
                    // ignore
                }

                if (_thread != null && _thread.IsAlive)
                {
                    _thread.Join(TimeSpan.FromSeconds(1));
                }
            }

            public List<string> GetEvents()
            {
                lock (_locker)
                {
                    return new List<string>(_events);
                }
            }

            private void ReadLoop()
            {
                try
                {
                    _response = _client.GetSseResponse();
                    _stream = _response.Content.ReadAsStreamAsync().GetAwaiter().GetResult();
                    _reader = new StreamReader(_stream, Encoding.UTF8);

                    string eventName = string.Empty;
                    string data = string.Empty;

                    while (!_stopRequested)
                    {
                        if (_reader.EndOfStream)
                        {
                            Thread.Sleep(50);
                            continue;
                        }

                        string? line = _reader.ReadLine();
                        if (line == null)
                        {
                            break;
                        }

                        if (line.StartsWith("event: "))
                        {
                            eventName = line.Substring("event: ".Length).Trim();
                        }
                        else if (line.StartsWith("data: "))
                        {
                            data = line.Substring("data: ".Length).Trim();
                        }
                        else if (string.IsNullOrEmpty(line))
                        {
                            if (!string.IsNullOrEmpty(eventName) && _filter(eventName))
                            {
                                lock (_locker)
                                {
                                    _events.Add(eventName);
                                }
                            }

                            eventName = string.Empty;
                            data = string.Empty;
                        }
                    }
                }
                catch
                {
                    // ignore read errors
                }
            }
        }

        #endregion
    }
}
