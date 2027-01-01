/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using OsEngine.Candles;
using OsEngine.Candles.Factory;
using OsEngine.Candles.Series;
using OsEngine.Entity;
using OsEngine.Journal.Internal;
using OsEngine.Logging;
using JournalClass = OsEngine.Journal.Journal;
using OsEngine.Market;
using OsEngine.Market.Connectors;
using OsEngine.MCP.Json;
using OsEngine.OsTrader;
using OsEngine.OsTrader.Panels;
using OsEngine.OsTrader.Panels.Tab;
using OsEngine.OsTrader.Panels.Tab.Internal;
using OsEngine.OsTrader.Grids;
using OsEngine.Robots;

namespace OsEngine.MCP.Modules
{
    /// <summary>
    /// MCP API module for robot management.
    /// Works in any mode that has a robot list: IsTester, IsOsTrader, IsOsOptimizer.
    /// </summary>
    public class RobotsApi : IMcpToolProvider
    {
        #region Fields

        private readonly Action<string, object> _publishEvent;

        private readonly object _botLogLocker = new object();

        private readonly Dictionary<string, BotLogBuffer> _botLogBuffers = new Dictionary<string, BotLogBuffer>();

        #endregion

        #region Events

        public event Action<string, LogMessageType> NewLogMessageEvent;

        #endregion

        #region Constructors

        public RobotsApi(Action<string, object> publishEvent)
        {
            _publishEvent = publishEvent;
        }

        #endregion

        #region Public methods

        public McpJsonRpcResponse Handle(McpJsonRpcRequest request)
        {
            McpJsonRpcResponse response = new McpJsonRpcResponse
            {
                JsonRpc = "2.0",
                Id = request.Id
            };

            try
            {
                switch (request.Method)
                {
                    case "bot_get_list":
                        response.Result = GetBots();
                        break;

                    case "bot_create":
                        response.Result = CreateBot(request.Params);
                        break;

                    case "bot_delete":
                        response.Result = DeleteBot(request.Params);
                        break;

                    case "bot_get_params":
                        response.Result = GetBotParams(request.Params);
                        break;

                    case "bot_set_params":
                        response.Result = SetBotParams(request.Params);
                        break;

                    case "bot_click_param_button":
                        response.Result = ClickBotParamButton(request.Params);
                        break;

                    case "bot_wait_message":
                        response.Result = WaitBotMessage(request.Params);
                        break;

                    case "bot_get_sources":
                        response.Result = GetBotSources(request.Params);
                        break;

                    case "bot_get_data_freshness":
                        response.Result = GetDataFreshness(request.Params);
                        break;

                    case "bot_get_config_tab_simple":
                        response.Result = GetBotConfigTabSimple(request.Params);
                        break;

                    case "bot_set_config_tab_simple":
                        response.Result = SetBotConfigTabSimple(request.Params);
                        break;

                    case "bot_get_config_tab_screener":
                        response.Result = GetBotConfigTabScreener(request.Params);
                        break;

                    case "bot_set_config_tab_screener":
                        response.Result = SetBotConfigTabScreener(request.Params);
                        break;

                    case "bot_get_config_tab_index":
                        response.Result = GetBotConfigTabIndex(request.Params);
                        break;

                    case "bot_set_config_tab_index":
                        response.Result = SetBotConfigTabIndex(request.Params);
                        break;

                    case "bot_get_config_tab_pair":
                        response.Result = GetBotConfigTabPair(request.Params);
                        break;

                    case "bot_set_config_tab_pair":
                        response.Result = SetBotConfigTabPair(request.Params);
                        break;

                    case "bot_get_position_support":
                        response.Result = GetBotPositionSupport(request.Params);
                        break;

                    case "bot_set_position_support":
                        response.Result = SetBotPositionSupport(request.Params);
                        break;

                    case "bot_grid_get":
                        response.Result = GetBotGrid(request.Params);
                        break;

                    case "bot_grid_create":
                        response.Result = CreateBotGrid(request.Params);
                        break;

                    case "bot_grid_set_settings":
                        response.Result = SetBotGridSettings(request.Params);
                        break;

                    case "bot_grid_set_regime":
                        response.Result = SetBotGridRegime(request.Params);
                        break;

                    case "bot_grid_delete":
                        response.Result = DeleteBotGrid(request.Params);
                        break;

                    case "bot_position_get_open":
                        response.Result = GetBotPositionOpen(request.Params);
                        break;

                    case "bot_position_open_at_market":
                        response.Result = OpenBotPositionAtMarket(request.Params);
                        break;

                    case "bot_position_close_at_market":
                        response.Result = CloseBotPositionAtMarket(request.Params);
                        break;

                    case "bot_journal_get_settings":
                        response.Result = GetJournalSettings(request.Params);
                        break;

                    case "bot_journal_set_settings":
                        response.Result = SetJournalSettings(request.Params);
                        break;

                    case "bot_journal_get_summary":
                        response.Result = GetJournalSummary(request.Params);
                        break;

                    case "bot_journal_get_equity":
                        response.Result = GetJournalEquity(request.Params);
                        break;

                    case "bot_journal_get_statistics":
                        response.Result = GetJournalStatistics(request.Params);
                        break;

                    case "bot_journal_get_drawdown":
                        response.Result = GetJournalDrawdown(request.Params);
                        break;

                    case "bot_journal_get_volume":
                        response.Result = GetJournalVolume(request.Params);
                        break;

                    case "bot_journal_get_open_positions":
                        response.Result = GetJournalOpenPositions(request.Params);
                        break;

                    case "bot_journal_get_closed_positions":
                        response.Result = GetJournalClosedPositions(request.Params);
                        break;

                    default:
                        response.Error = new McpJsonRpcError
                        {
                            Code = -32601,
                            Message = $"Method '{request.Method}' not found in robots API"
                        };
                        break;
                }
            }
            catch (Exception error)
            {
                response.Error = new McpJsonRpcError
                {
                    Code = -32603,
                    Message = error.Message
                };
            }

            return response;
        }

        public List<McpTool> GetTools()
        {
            return new List<McpTool>
            {
                new McpTool
                {
                    Name = "bot_get_list",
                    Description = "Get list of robots loaded in the terminal",
                    InputSchema = new { type = "object", properties = new { }, required = new string[0] }
                },
                new McpTool
                {
                    Name = "bot_create",
                    Description = "Create a new robot",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            strategy_name = new { type = "string", description = "Strategy class name from wiki_robots_list" },
                            name = new { type = "string", description = "Optional unique robot name. Alias for bot_name. Generated automatically if not provided" },
                            bot_name = new { type = "string", description = "Optional unique robot name. Alias for name" }
                        },
                        required = new[] { "strategy_name" }
                    }
                },
                new McpTool
                {
                    Name = "bot_delete",
                    Description = "Delete a robot by name or number",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            bot_id = new { type = "string", description = "Robot number or unique name" }
                        },
                        required = new[] { "bot_id" }
                    }
                },
                new McpTool
                {
                    Name = "bot_get_params",
                    Description = "Get robot strategy parameters",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            bot_id = new { type = "string", description = "Robot number or unique name" }
                        },
                        required = new[] { "bot_id" }
                    }
                },
                new McpTool
                {
                    Name = "bot_set_params",
                    Description = "Set robot strategy parameters",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            bot_id = new { type = "string", description = "Robot number or unique name" },
                            parameters = new
                            {
                                type = "object",
                                additionalProperties = true,
                                description = "Dictionary of parameter names to values"
                            }
                        },
                        required = new[] { "bot_id", "parameters" }
                    }
                },
                new McpTool
                {
                    Name = "bot_click_param_button",
                    Description = "Click a Button-type strategy parameter of a robot (emulates user click in the parameters window)",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            bot_id = new { type = "string", description = "Robot number or unique name" },
                            param_name = new { type = "string", description = "Button parameter name from bot_get_params" }
                        },
                        required = new[] { "bot_id", "param_name" }
                    }
                },
                new McpTool
                {
                    Name = "bot_wait_message",
                    Description = "Wait for a robot log message containing the marker and return it (timeout_seconds 0 or omitted = wait indefinitely)",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            bot_id = new { type = "string", description = "Robot number or unique name" },
                            marker = new { type = "string", description = "Case-insensitive substring to wait for in the robot log" },
                            timeout_seconds = new { type = "integer", description = "Max seconds to wait. 0 or omitted = wait indefinitely" }
                        },
                        required = new[] { "bot_id", "marker" }
                    }
                },
                new McpTool
                {
                    Name = "bot_get_sources",
                    Description = "Get list of robot tabs (sources) with types and names",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            bot_id = new { type = "string", description = "Robot number or unique name" }
                        },
                        required = new[] { "bot_id" }
                    }
                },
                new McpTool
                {
                    Name = "bot_get_data_freshness",
                    Description = "Data freshness of a robot's Simple tabs: last tick, last candle, age against server time",
                    InputSchema = new { type = "object", properties = new { bot_id = new { type = "string", description = "Robot number or unique name" }, tab_name = new { type = "string", description = "Optional Simple tab name from bot_get_sources. If omitted, all Simple tabs" } }, required = new[] { "bot_id" } }
                },
                new McpTool
                {
                    Name = "bot_get_config_tab_simple",
                    Description = "Get BotTabSimple connector configuration",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            bot_id = new { type = "string", description = "Robot number or unique name" },
                            tab_name = new { type = "string", description = "Tab name from bot_get_sources" }
                        },
                        required = new[] { "bot_id", "tab_name" }
                    }
                },
                new McpTool
                {
                    Name = "bot_set_config_tab_simple",
                    Description = "Set BotTabSimple connector configuration",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            bot_id = new { type = "string", description = "Robot number or unique name" },
                            tab_name = new { type = "string", description = "Tab name from bot_get_sources" },
                            server_type = new { type = "string" },
                            server_full_name = new { type = "string" },
                            portfolio_name = new { type = "string" },
                            emulator_is_on = new { type = "boolean" },
                            commission_type = new { type = "string", description = "None, Percent, OneLotFix" },
                            commission_value = new { type = "number" },
                            security_class = new { type = "string" },
                            security_name = new { type = "string" },
                            events_is_on = new { type = "boolean" },
                            candle_market_data_type = new { type = "string", description = "Tick, MarketDepth" },
                            candle_create_method_type = new { type = "string", description = "Simple, Renko, Volume, Ticks, Delta, HeikenAshi, Revers, Range" },
                            time_frame = new { type = "string", description = "TimeFrame enum value" },
                            save_trades_in_candles = new { type = "boolean" },
                            build_non_trading_candles = new { type = "boolean" }
                        },
                        required = new[] { "bot_id", "tab_name" }
                    }
                },
                new McpTool
                {
                    Name = "bot_get_config_tab_screener",
                    Description = "Get BotTabScreener configuration",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            bot_id = new { type = "string", description = "Robot number or unique name" },
                            tab_name = new { type = "string", description = "Screener tab name from bot_get_sources" }
                        },
                        required = new[] { "bot_id", "tab_name" }
                    }
                },
                new McpTool
                {
                    Name = "bot_set_config_tab_screener",
                    Description = "Set BotTabScreener configuration (server, portfolio, time frame, securities)",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            bot_id = new { type = "string", description = "Robot number or unique name" },
                            tab_name = new { type = "string", description = "Screener tab name from bot_get_sources" },
                            server_type = new { type = "string" },
                            server_name = new { type = "string" },
                            portfolio_name = new { type = "string" },
                            emulator_is_on = new { type = "boolean" },
                            candle_market_data_type = new { type = "string", description = "Tick, MarketDepth" },
                            candle_create_method_type = new { type = "string", description = "Simple, Renko, Volume, Ticks, Delta, HeikenAshi, Revers, Range" },
                            commission_type = new { type = "string", description = "None, Percent, OneLotFix" },
                            commission_value = new { type = "number" },
                            save_trades_in_candles = new { type = "boolean" },
                            time_frame = new { type = "string", description = "TimeFrame enum value" },
                            securities_class = new { type = "string" },
                            events_is_on = new { type = "boolean" },
                            securities = new
                            {
                                type = "array",
                                description = "List of ActivatedSecurity objects: name, class, is_on",
                                items = new
                                {
                                    type = "object",
                                    properties = new
                                    {
                                        name = new { type = "string" },
                                        class_name = new { type = "string" },
                                        is_on = new { type = "boolean" }
                                    }
                                }
                            }
                        },
                        required = new[] { "bot_id", "tab_name" }
                    }
                },
                new McpTool
                {
                    Name = "bot_get_config_tab_index",
                    Description = "Get BotTabIndex configuration (formula, securities, time frame)",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            bot_id = new { type = "string", description = "Robot number or unique name" },
                            tab_name = new { type = "string", description = "Index tab name from bot_get_sources" }
                        },
                        required = new[] { "bot_id", "tab_name" }
                    }
                },
                new McpTool
                {
                    Name = "bot_set_config_tab_index",
                    Description = "Set BotTabIndex configuration (formula, securities, time frame, calculation depth, auto-formula)",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            bot_id = new { type = "string", description = "Robot number or unique name" },
                            tab_name = new { type = "string", description = "Index tab name from bot_get_sources" },
                            server_type = new { type = "string" },
                            server_name = new { type = "string" },
                            portfolio_name = new { type = "string" },
                            emulator_is_on = new { type = "boolean" },
                            candle_market_data_type = new { type = "string", description = "Tick, MarketDepth" },
                            candle_create_method_type = new { type = "string", description = "Simple, Renko, Volume, Ticks, Delta, HeikenAshi, Revers, Range" },
                            commission_type = new { type = "string", description = "None, Percent, OneLotFix" },
                            commission_value = new { type = "number" },
                            save_trades_in_candles = new { type = "boolean" },
                            time_frame = new { type = "string", description = "TimeFrame enum value" },
                            securities_class = new { type = "string" },
                            events_is_on = new { type = "boolean" },
                            user_formula = new { type = "string", description = "Index formula, e.g. A0+A1" },
                            calculation_depth = new { type = "integer", description = "Number of candles used for index calculation" },
                            percent_normalization = new { type = "boolean", description = "Normalize candles in percent before calculation" },
                            auto_formula = new
                            {
                                type = "object",
                                description = "Auto-formula builder settings",
                                properties = new
                                {
                                    regime = new { type = "string", description = "Off, OncePerHour, OncePerDay, OncePerWeek" },
                                    day_of_week = new { type = "string", description = "Monday..Sunday" },
                                    hour = new { type = "integer", description = "Hour of day to rebuild formula" },
                                    sec_count = new { type = "integer", description = "Number of securities to include in auto formula" },
                                    days_look_back = new { type = "integer", description = "Days to look back when selecting securities" },
                                    sort_type = new { type = "string", description = "FirstInArray, VolumeWeighted, MaxVolatilityWeighted, MinVolatilityWeighted" },
                                    mult_type = new { type = "string", description = "PriceWeighted, VolumeWeighted, EqualWeighted, Cointegration" },
                                    write_log_on_rebuild = new { type = "boolean" }
                                }
                            },
                            securities = new
                            {
                                type = "array",
                                description = "List of ActivatedSecurity objects: name, class, is_on",
                                items = new
                                {
                                    type = "object",
                                    properties = new
                                    {
                                        name = new { type = "string" },
                                        class_name = new { type = "string" },
                                        is_on = new { type = "boolean" }
                                    }
                                }
                            }
                        },
                        required = new[] { "bot_id", "tab_name" }
                    }
                },
                new McpTool
                {
                    Name = "bot_get_config_tab_pair",
                    Description = "Get BotTabPair configuration: tab standard and all trading pairs. Each pair has pair_num (key), pair_name, security_key (read-only identifier), pair-level events_is_on/emulator_is_on (one flag for both legs) and sec1_/sec2_ leg fields",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            bot_id = new { type = "string", description = "Robot number or unique name" },
                            tab_name = new { type = "string", description = "Pair tab name from bot_get_sources" }
                        },
                        required = new[] { "bot_id", "tab_name" }
                    }
                },
                new McpTool
                {
                    Name = "bot_set_config_tab_pair",
                    Description = "Set BotTabPair configuration (partial update). Address a pair by pair_num or create one with create_pair=true (pair_name is generated by the engine, not accepted; security_key is read-only). Without a key the fields apply to the tab standard and cascade to existing pairs. events_is_on=false is rejected for Tester robots. Pair-level flags apply to both legs. Limits: on the optimizer nothing persists (engine SaveStandartSettings and ConnectorCandles.Save are no-ops there); Tester forces leg PortfolioName to GodMode when the robot loads; data-field changes restart the subscription only outside the 1s reconnect throttle, so configure before tester_start; the engine silently ignores emulator_is_on while a leg has open positions",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            bot_id = new { type = "string", description = "Robot number or unique name" },
                            tab_name = new { type = "string", description = "Pair tab name from bot_get_sources" },
                            pair_num = new { type = "integer", description = "Existing pair key, exclusive with create_pair" },
                            create_pair = new { type = "boolean", description = "Create a new pair, exclusive with pair_num" },
                            sec1_server_type = new { type = "string", description = "ServerType enum value (leg 1)" },
                            sec2_server_type = new { type = "string", description = "ServerType enum value (leg 2)" },
                            sec1_server_full_name = new { type = "string" },
                            sec2_server_full_name = new { type = "string" },
                            sec1_portfolio_name = new { type = "string" },
                            sec2_portfolio_name = new { type = "string" },
                            sec1_security_name = new { type = "string" },
                            sec2_security_name = new { type = "string" },
                            sec1_security_class = new { type = "string" },
                            sec2_security_class = new { type = "string" },
                            sec1_time_frame = new { type = "string", description = "TimeFrame enum value. Written through the connector so builder and connector stay in sync" },
                            sec2_time_frame = new { type = "string", description = "TimeFrame enum value" },
                            sec1_commission_type = new { type = "string", description = "None, Percent, OneLotFix" },
                            sec2_commission_type = new { type = "string", description = "None, Percent, OneLotFix" },
                            sec1_commission_value = new { type = "number" },
                            sec2_commission_value = new { type = "number" },
                            events_is_on = new { type = "boolean", description = "Pair-level flag for both legs. false is rejected on Tester" },
                            emulator_is_on = new { type = "boolean", description = "Pair-level flag for both legs" },
                            sec1_trade_regime = new { type = "string", description = "Off, Market, Limit, Second" },
                            sec2_trade_regime = new { type = "string", description = "Off, Market, Limit, Second" },
                            sec1_volume_type = new { type = "string", description = "Currency, Contract" },
                            sec2_volume_type = new { type = "string", description = "Currency, Contract" },
                            sec1_slippage_type = new { type = "string", description = "Percent, Absolute" },
                            sec2_slippage_type = new { type = "string", description = "Percent, Absolute" },
                            sec1_slippage = new { type = "number", description = ">= 0" },
                            sec2_slippage = new { type = "number", description = ">= 0" },
                            sec1_volume = new { type = "number", description = "> 0" },
                            sec2_volume = new { type = "number", description = "> 0" },
                            correlation_look_back = new { type = "integer", description = ">= 2" },
                            cointegration_look_back = new { type = "integer", description = ">= 2" },
                            cointegration_deviation = new { type = "number", description = "> 0" },
                            auto_rebuild_correlation = new { type = "boolean" },
                            auto_rebuild_cointegration = new { type = "boolean" }
                        },
                        required = new[] { "bot_id", "tab_name" }
                    }
                },
                new McpTool
                {
                    Name = "bot_get_position_support",
                    Description = "Get position support settings (BotManualControl) for a robot tab. Supported tab types: Simple, Screener (returns settings of the first internal tab). Other tab types return an error. second_to_open/second_to_close are in seconds",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            bot_id = new { type = "string", description = "Robot number or unique name" },
                            tab_name = new { type = "string", description = "Tab name from bot_get_sources" }
                        },
                        required = new[] { "bot_id", "tab_name" }
                    }
                },
                new McpTool
                {
                    Name = "bot_set_position_support",
                    Description = "Set position support settings (BotManualControl) for a robot tab. All settings are optional. Supported tab types: Simple, Screener (settings are applied to the first internal tab and synced to all internal tabs). second_to_open/second_to_close are in seconds",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            bot_id = new { type = "string", description = "Robot number or unique name" },
                            tab_name = new { type = "string", description = "Tab name from bot_get_sources" },
                            stop_is_on = new { type = "boolean" },
                            stop_distance = new { type = "number" },
                            stop_slippage = new { type = "number" },
                            profit_is_on = new { type = "boolean" },
                            profit_distance = new { type = "number" },
                            profit_slippage = new { type = "number" },
                            second_to_open_is_on = new { type = "boolean" },
                            second_to_open = new { type = "number", description = "Seconds" },
                            second_to_close_is_on = new { type = "boolean" },
                            second_to_close = new { type = "number", description = "Seconds" },
                            setback_to_open_is_on = new { type = "boolean" },
                            setback_to_open_position = new { type = "number" },
                            setback_to_close_is_on = new { type = "boolean" },
                            setback_to_close_position = new { type = "number" },
                            double_exit_is_on = new { type = "boolean" },
                            type_double_exit_order = new { type = "string", description = "Limit, Market, Iceberg" },
                            double_exit_slippage = new { type = "number" },
                            values_type = new { type = "string", description = "MinPriceStep, Absolute, Percent" },
                            order_type_time = new { type = "string", description = "Specified, GTC, Day" },
                            limits_maker_only = new { type = "boolean" }
                        },
                        required = new[] { "bot_id", "tab_name" }
                    }
                },
                new McpTool
                {
                    Name = "bot_grid_get",
                    Description = "Get trade grids of a robot tab (Simple tabs only). Without grid_number returns the list of grids; with grid_number returns full grid settings and lines",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            bot_id = new { type = "string", description = "Robot number or unique name" },
                            tab_name = new { type = "string", description = "Tab name from bot_get_sources" },
                            grid_number = new { type = "integer", description = "Grid number on the tab" }
                        },
                        required = new[] { "bot_id", "tab_name" }
                    }
                },
                new McpTool
                {
                    Name = "bot_grid_create",
                    Description = "Create a trade grid on a robot tab (Simple tabs only). Lines are generated from first_price, line_count_start, line_step and start_volume",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            bot_id = new { type = "string", description = "Robot number or unique name" },
                            tab_name = new { type = "string", description = "Tab name from bot_get_sources" },
                            grid_type = new { type = "string", description = "MarketMaking, OpenPosition" },
                            grid_side = new { type = "string", description = "Buy (default), Sell" },
                            first_price = new { type = "number", description = "Price of the first line (> 0)" },
                            line_count_start = new { type = "integer", description = "Number of lines (> 0)" },
                            type_step = new { type = "string", description = "Absolute (default), Percent" },
                            line_step = new { type = "number", description = "Distance between lines (> 0)" },
                            step_multiplicator = new { type = "number" },
                            type_profit = new { type = "string", description = "Absolute, Percent (default)" },
                            profit_step = new { type = "number" },
                            profit_multiplicator = new { type = "number" },
                            type_volume = new { type = "string", description = "Contracts (default), ContractCurrency, DepositPercent" },
                            start_volume = new { type = "number", description = "Volume of the first line (> 0)" },
                            martingale_multiplicator = new { type = "number" },
                            trade_asset_in_portfolio = new { type = "string", description = "Prime (default)" }
                        },
                        required = new[] { "bot_id", "tab_name", "grid_type", "first_price", "line_count_start", "line_step", "start_volume" }
                    }
                },
                new McpTool
                {
                    Name = "bot_grid_set_settings",
                    Description = "Set trade grid settings (prime settings, grid creator, stop and profit, trailing up). All fields are optional. Grid creator fields can be changed only when regime is Off",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            bot_id = new { type = "string", description = "Robot number or unique name" },
                            tab_name = new { type = "string", description = "Tab name from bot_get_sources" },
                            grid_number = new { type = "integer", description = "Grid number on the tab" },
                            auto_clear_journal_is_on = new { type = "boolean" },
                            max_close_positions_in_journal = new { type = "integer" },
                            max_open_orders_in_market = new { type = "integer" },
                            max_close_orders_in_market = new { type = "integer" },
                            delay_in_real = new { type = "integer" },
                            check_micro_volumes = new { type = "boolean" },
                            max_distance_to_orders_percent = new { type = "number" },
                            open_orders_maker_only = new { type = "boolean" },
                            close_forced_regime_order_type = new { type = "string", description = "Limit, Market, Iceberg" },
                            grid_side = new { type = "string", description = "Buy, Sell" },
                            first_price = new { type = "number" },
                            line_count_start = new { type = "integer" },
                            type_step = new { type = "string", description = "Absolute, Percent" },
                            line_step = new { type = "number" },
                            step_multiplicator = new { type = "number" },
                            type_profit = new { type = "string", description = "Absolute, Percent" },
                            profit_step = new { type = "number" },
                            profit_multiplicator = new { type = "number" },
                            type_volume = new { type = "string", description = "Contracts, ContractCurrency, DepositPercent" },
                            start_volume = new { type = "number" },
                            martingale_multiplicator = new { type = "number" },
                            trade_asset_in_portfolio = new { type = "string" },
                            profit_regime = new { type = "string", description = "On, Off" },
                            profit_value_type = new { type = "string", description = "Absolute, Percent" },
                            profit_value = new { type = "number" },
                            stop_trading_after_profit = new { type = "boolean" },
                            stop_regime = new { type = "string", description = "On, Off" },
                            stop_value_type = new { type = "string", description = "Absolute, Percent" },
                            stop_value = new { type = "number" },
                            trail_stop_regime = new { type = "string", description = "On, Off" },
                            trail_stop_value_type = new { type = "string", description = "Absolute, Percent" },
                            trail_stop_value = new { type = "number" },
                            trailing_up_is_on = new { type = "boolean" },
                            trailing_up_step = new { type = "number" },
                            trailing_up_limit = new { type = "number" },
                            trailing_up_can_move_exit_order = new { type = "boolean" },
                            trailing_down_is_on = new { type = "boolean" },
                            trailing_down_step = new { type = "number" },
                            trailing_down_limit = new { type = "number" },
                            trailing_down_can_move_exit_order = new { type = "boolean" }
                        },
                        required = new[] { "bot_id", "tab_name", "grid_number" }
                    }
                },
                new McpTool
                {
                    Name = "bot_grid_set_regime",
                    Description = "Set trade grid regime. CloseForced closes all grid positions and switches back to Off automatically",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            bot_id = new { type = "string", description = "Robot number or unique name" },
                            tab_name = new { type = "string", description = "Tab name from bot_get_sources" },
                            grid_number = new { type = "integer", description = "Grid number on the tab" },
                            regime = new { type = "string", description = "On, Off, OffAndCancelOrders, CloseOnly, CloseForced" }
                        },
                        required = new[] { "bot_id", "tab_name", "grid_number", "regime" }
                    }
                },
                new McpTool
                {
                    Name = "bot_grid_delete",
                    Description = "Delete a trade grid from a robot tab. Fails if the grid has open positions or orders in market; close them first (bot_grid_set_regime with CloseForced)",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            bot_id = new { type = "string", description = "Robot number or unique name" },
                            tab_name = new { type = "string", description = "Tab name from bot_get_sources" },
                            grid_number = new { type = "integer", description = "Grid number on the tab" }
                        },
                        required = new[] { "bot_id", "tab_name", "grid_number" }
                    }
                },
                new McpTool
                {
                    Name = "bot_position_get_open",
                    Description = "Get open positions of a robot tab. For Screener tabs without security_name returns positions of all internal tabs; with security_name - of the specified one",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            bot_id = new { type = "string", description = "Robot number or unique name" },
                            tab_name = new { type = "string", description = "Tab name from bot_get_sources" },
                            security_name = new { type = "string", description = "Security name (internal tab of a Screener)" }
                        },
                        required = new[] { "bot_id", "tab_name" }
                    }
                },
                new McpTool
                {
                    Name = "bot_position_open_at_market",
                    Description = "Open a position at market on a robot tab. Real mode sends an order through the tab connector; fake mode (is_fake=true) only writes to the robot journal and requires a price (price parameter or last known price)",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            bot_id = new { type = "string", description = "Robot number or unique name" },
                            tab_name = new { type = "string", description = "Tab name from bot_get_sources" },
                            side = new { type = "string", description = "Buy, Sell" },
                            volume = new { type = "number", description = "> 0" },
                            security_name = new { type = "string", description = "Security name (required for Screener tabs)" },
                            is_fake = new { type = "boolean", description = "Journal-only position, no order (default false)" },
                            price = new { type = "number", description = "Price for fake open (only with is_fake=true)" }
                        },
                        required = new[] { "bot_id", "tab_name", "side", "volume" }
                    }
                },
                new McpTool
                {
                    Name = "bot_position_close_at_market",
                    Description = "Close a position at market on a robot tab. Without volume closes the whole position. Fake mode (is_fake=true) only writes to the robot journal",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            bot_id = new { type = "string", description = "Robot number or unique name" },
                            tab_name = new { type = "string", description = "Tab name from bot_get_sources" },
                            position_number = new { type = "integer", description = "Position number from bot_position_get_open" },
                            volume = new { type = "number", description = "Whole position if omitted" },
                            security_name = new { type = "string", description = "Security name (required for Screener tabs)" },
                            is_fake = new { type = "boolean", description = "Journal-only close, no order (default false)" },
                            price = new { type = "number", description = "Price for fake close (only with is_fake=true)" }
                        },
                        required = new[] { "bot_id", "tab_name", "position_number" }
                    }
                },
                new McpTool
                {
                    Name = "bot_journal_get_settings",
                    Description = "Get journal settings (robot group, multiplier and on/off state)",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            bot_id = new { type = new[] { "string", "integer" }, description = "Optional robot number or unique name. If omitted, returns settings for all robots" },
                            bot_name = new { type = "string", description = "Optional unique robot name (alias for bot_id). If omitted, returns settings for all robots" }
                        },
                        required = new string[0]
                    }
                },
                new McpTool
                {
                    Name = "bot_journal_set_settings",
                    Description = "Set journal settings (robot group, multiplier and on/off state)",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            bot_id = new { type = new[] { "string", "integer" }, description = "Optional robot number or unique name. If omitted, settings apply to all listed robots" },
                            bot_name = new { type = "string", description = "Optional unique robot name (alias for bot_id). If omitted, settings apply to all listed robots" },
                            settings = new
                            {
                                type = "array",
                                description = "Array of {bot_name or bot_id, group, mult, is_on}",
                                items = new
                                {
                                    type = "object",
                                    properties = new
                                    {
                                        bot_id = new { type = new[] { "string", "integer" } },
                                        bot_name = new { type = "string" },
                                        group = new { type = "string" },
                                        mult = new { type = "number" },
                                        is_on = new { type = "boolean" }
                                    },
                                    required = new string[0]
                                }
                            }
                        },
                        required = new[] { "settings" }
                    }
                },
                new McpTool
                {
                    Name = "bot_journal_get_summary",
                    Description = "Get journal summary: total profit and period",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            bot_id = new { type = new[] { "string", "integer" }, description = "Optional robot number or unique name. If omitted, returns summary for all robots" },
                            bot_name = new { type = "string", description = "Optional unique robot name (alias for bot_id). If omitted, returns summary for all robots" }
                        },
                        required = new string[0]
                    }
                },
                new McpTool
                {
                    Name = "bot_journal_get_equity",
                    Description = "Get equity curve",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            bot_id = new { type = new[] { "string", "integer" }, description = "Optional robot number or unique name. If omitted, returns equity for all robots" },
                            bot_name = new { type = "string", description = "Optional unique robot name (alias for bot_id). If omitted, returns equity for all robots" },
                            chart_type = new { type = "string", description = "Absolute, Percent1Contract, DepositPercent" }
                        },
                        required = new string[0]
                    }
                },
                new McpTool
                {
                    Name = "bot_journal_get_statistics",
                    Description = "Get journal statistics table",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            bot_id = new { type = new[] { "string", "integer" }, description = "Optional robot number or unique name. If omitted, returns statistics for all robots" },
                            bot_name = new { type = "string", description = "Optional unique robot name (alias for bot_id). If omitted, returns statistics for all robots" },
                            side = new { type = "string", description = "All, Long, Short" }
                        },
                        required = new string[0]
                    }
                },
                new McpTool
                {
                    Name = "bot_journal_get_drawdown",
                    Description = "Get drawdown curve",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            bot_id = new { type = new[] { "string", "integer" }, description = "Optional robot number or unique name. If omitted, returns drawdown for all robots" },
                            bot_name = new { type = "string", description = "Optional unique robot name (alias for bot_id). If omitted, returns drawdown for all robots" }
                        },
                        required = new string[0]
                    }
                },
                new McpTool
                {
                    Name = "bot_journal_get_volume",
                    Description = "Get volume and leverage per security",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            bot_id = new { type = new[] { "string", "integer" }, description = "Optional robot number or unique name. If omitted, returns volumes for all robots" },
                            bot_name = new { type = "string", description = "Optional unique robot name (alias for bot_id). If omitted, returns volumes for all robots" }
                        },
                        required = new string[0]
                    }
                },
                new McpTool
                {
                    Name = "bot_journal_get_open_positions",
                    Description = "Get open positions",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            bot_id = new { type = new[] { "string", "integer" }, description = "Optional robot number or unique name. If omitted, returns open positions for all robots" },
                            bot_name = new { type = "string", description = "Optional unique robot name (alias for bot_id). If omitted, returns open positions for all robots" },
                            limit = new { type = "integer" },
                            offset = new { type = "integer" }
                        },
                        required = new string[0]
                    }
                },
                new McpTool
                {
                    Name = "bot_journal_get_closed_positions",
                    Description = "Get closed positions",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            bot_id = new { type = new[] { "string", "integer" }, description = "Optional robot number or unique name. If omitted, returns closed positions for all robots" },
                            bot_name = new { type = "string", description = "Optional unique robot name (alias for bot_id). If omitted, returns closed positions for all robots" },
                            include_failed = new { type = "boolean" },
                            limit = new { type = "integer" },
                            offset = new { type = "integer" }
                        },
                        required = new string[0]
                    }
                }
            };
        }

        #endregion

        #region Private methods

        private OsTraderMaster GetMaster()
        {
            return OsTraderMaster.Master;
        }

        private OsTraderMaster GetMasterRequired()
        {
            OsTraderMaster master = GetMaster();
            if (master == null)
            {
                throw new InvalidOperationException("Robot master is not available. Open a mode that supports robots first.");
            }
            return master;
        }

        public object GetBots()
        {
            OsTraderMaster master = GetMasterRequired();
            List<object> bots = new List<object>();

            if (master.PanelsArray != null)
            {
                for (int i = 0; i < master.PanelsArray.Count; i++)
                {
                    BotPanel bot = master.PanelsArray[i];
                    bots.Add(new
                    {
                        number = i + 1,
                        class_name = bot.GetNameStrategyType(),
                        name = bot.NameStrategyUniq
                    });
                }
            }

            return new { bots = bots, count = bots.Count };
        }

        public BotPanel CreateBotPanel(JsonElement parameters)
        {
            OsTraderMaster master = GetMasterRequired();

            if (parameters.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Parameters must be an object");
            }

            if (!parameters.TryGetProperty("strategy_name", out JsonElement strategyNameElement)
                || strategyNameElement.ValueKind != JsonValueKind.String)
            {
                throw new ArgumentException("strategy_name is required");
            }

            string strategyName = strategyNameElement.GetString();

            string instanceName = null;
            if (parameters.TryGetProperty("name", out JsonElement nameElement)
                && nameElement.ValueKind == JsonValueKind.String)
            {
                instanceName = nameElement.GetString();
            }

            string aliasName = null;
            if (parameters.TryGetProperty("bot_name", out JsonElement botNameElement)
                && botNameElement.ValueKind != JsonValueKind.Null)
            {
                if (botNameElement.ValueKind != JsonValueKind.String)
                {
                    throw new ArgumentException("bot_name must be a string");
                }

                aliasName = botNameElement.GetString();
            }

            // The conflict is checked on raw strings: sanitizing first could hide differing inputs.
            if (!string.IsNullOrWhiteSpace(instanceName)
                && !string.IsNullOrWhiteSpace(aliasName)
                && instanceName != aliasName)
            {
                throw new ArgumentException(
                    $"Conflicting 'name' ('{instanceName}') and 'bot_name' ('{aliasName}') refer to different robot names");
            }

            if (string.IsNullOrWhiteSpace(instanceName)
                && !string.IsNullOrWhiteSpace(aliasName))
            {
                instanceName = aliasName;
            }

            List<string> includeNames = BotFactory.GetIncludeNamesStrategy();
            List<string> scriptNames = BotFactory.GetScriptsNamesStrategy();
            bool isScript = scriptNames.Contains(strategyName);

            if (!includeNames.Contains(strategyName) && !isScript)
            {
                throw new ArgumentException($"Unknown strategy: {strategyName}");
            }

            if (string.IsNullOrWhiteSpace(instanceName))
            {
                instanceName = GenerateUniqueBotName(strategyName, master);
            }
            else
            {
                instanceName = SanitizeBotName(instanceName);
            }

            if (BotNameExists(instanceName, master))
            {
                throw new ArgumentException($"Robot name '{instanceName}' already exists");
            }

            // The bot constructor can create WPF/WinForms controls (WindowsFormsHost), so it must run on the UI thread (STA)
            BotPanel bot = InvokeOnUiThread(
                () => BotFactory.GetStrategyForName(strategyName, instanceName, master._startProgram, isScript),
                "bot_create");

            if (bot == null)
            {
                throw new InvalidOperationException($"Failed to create robot '{strategyName}'");
            }

            try
            {
                InvokeOnUiThread(() => master.CreateNewBot(bot), "bot_create");
            }
            catch
            {
                try
                {
                    bot.Delete();
                }
                catch (Exception deleteError)
                {
                    SendLog("bot_create cleanup failed after error: " + deleteError, LogMessageType.Error);
                }

                throw;
            }

            AttachBotLog(bot);

            return bot;
        }

        private const int UiDispatcherTimeoutSeconds = 30;

        /// <summary>
        /// Run a UI-thread operation from an MCP worker without blocking the MCP request forever
        /// when the WPF dispatcher is busy or stopped. The timeout covers bot construction/removal,
        /// which are the MCP paths that can hang together with the UI thread.
        /// </summary>
        private static void InvokeOnUiThread(Action action, string operationName)
        {
            InvokeOnUiThread(action, operationName, TimeSpan.FromSeconds(UiDispatcherTimeoutSeconds));
        }

        private static void InvokeOnUiThread(Action action, string operationName, TimeSpan timeout)
        {
            InvokeOnUiThread<object>(() =>
            {
                action();
                return null;
            }, operationName, timeout);
        }

        private static T InvokeOnUiThread<T>(Func<T> action, string operationName)
        {
            return InvokeOnUiThread(action, operationName, TimeSpan.FromSeconds(UiDispatcherTimeoutSeconds));
        }

        private static T InvokeOnUiThread<T>(Func<T> action, string operationName, TimeSpan timeout)
        {
            System.Windows.Threading.Dispatcher dispatcher = MainWindow.GetDispatcher;

            if (dispatcher.CheckAccess())
            {
                return action();
            }

            TaskCompletionSource<T> completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);

            System.Windows.Threading.DispatcherOperation dispatcherOperation = dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    completion.TrySetResult(action());
                }
                catch (Exception error)
                {
                    completion.TrySetException(error);
                }
            }));

            if (!((IAsyncResult)completion.Task).AsyncWaitHandle.WaitOne(timeout))
            {
                dispatcherOperation.Abort();
                throw new TimeoutException(
                    "UI thread is not responding during " + operationName
                    + " (timeout " + timeout.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture) + " s).");
            }

            return completion.Task.GetAwaiter().GetResult();
        }

        private object CreateBot(JsonElement parameters)
        {
            BotPanel bot = CreateBotPanel(parameters);

            OsTraderMaster master = GetMaster();
            int number = 1;
            if (master?.PanelsArray != null)
            {
                for (int i = 0; i < master.PanelsArray.Count; i++)
                {
                    if (master.PanelsArray[i].NameStrategyUniq == bot.NameStrategyUniq)
                    {
                        number = i + 1;
                        break;
                    }
                }
            }

            return new
            {
                number = number,
                class_name = bot.GetNameStrategyType(),
                name = bot.NameStrategyUniq
            };
        }

        public object DeleteBot(JsonElement parameters)
        {
            OsTraderMaster master = GetMasterRequired();

            if (parameters.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Parameters must be an object");
            }

            if (!parameters.TryGetProperty("bot_id", out JsonElement botIdElement))
            {
                throw new ArgumentException("bot_id is required");
            }

            BotPanel botToDelete = null;
            int? number = null;

            if (botIdElement.ValueKind == JsonValueKind.Number && botIdElement.TryGetInt32(out int num))
            {
                number = num;
                if (num < 1 || master.PanelsArray == null || num > master.PanelsArray.Count)
                {
                    throw new ArgumentException($"Bot number {num} is out of range");
                }
                botToDelete = master.PanelsArray[num - 1];
            }
            else if (botIdElement.ValueKind == JsonValueKind.String)
            {
                string name = botIdElement.GetString();
                if (master.PanelsArray != null)
                {
                    for (int i = 0; i < master.PanelsArray.Count; i++)
                    {
                        if (master.PanelsArray[i].NameStrategyUniq == name)
                        {
                            botToDelete = master.PanelsArray[i];
                            number = i + 1;
                            break;
                        }
                    }
                }
                if (botToDelete == null)
                {
                    throw new ArgumentException($"Robot with name '{name}' not found");
                }
            }
            else
            {
                throw new ArgumentException("bot_id must be a number or string");
            }

            string deletedName = botToDelete.NameStrategyUniq;
            int deletedNumber = number.Value;
            string botIdString = botIdElement.ToString();

            DetachBotLog(botToDelete);

            // DeleteRobotByInstance dispatches a time-capped UI segment itself and caps the teardown wait
            if (master.DeleteRobotByInstance(botToDelete) == false)
            {
                throw new ArgumentException($"Deletion in progress for robot '{deletedName}'");
            }

            return new
            {
                deleted = true,
                bot_id = botIdString,
                number = deletedNumber,
                name = deletedName
            };
        }

        private string GenerateUniqueBotName(string baseName, OsTraderMaster master)
        {
            string sanitized = SanitizeBotName(baseName);
            if (string.IsNullOrWhiteSpace(sanitized))
            {
                sanitized = "Bot";
            }

            if (!BotNameExists(sanitized, master))
            {
                return sanitized;
            }

            int counter = 1;
            while (BotNameExists($"{sanitized}_{counter}", master))
            {
                counter++;
            }

            return $"{sanitized}_{counter}";
        }

        private string SanitizeBotName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return string.Empty;
            }

            return name
                .Replace("/", "").Replace("\\", "").Replace("*", "").Replace("-", "")
                .Replace("+", "").Replace(":", "").Replace("@", "").Replace(";", "")
                .Replace("%", "").Replace(">", "").Replace("<", "").Replace("^", "")
                .Replace("{", "").Replace("}", "").Replace("[", "").Replace("]", "")
                .Replace("`", "").Replace("(", "").Replace(")", "")
                .Replace("$", "").Replace("#", "").Replace("!", "").Replace("&", "")
                .Replace("?", "").Replace("=", "").Replace(",", "").Replace(".", "")
                .Replace("'", "").Replace("|", "").Replace("~", "").Replace("№", "")
                .Replace("\"", "")
                .Trim();
        }

        private bool BotNameExists(string name, OsTraderMaster master)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return true;
            }

            if (master.PanelsArray != null)
            {
                for (int i = 0; i < master.PanelsArray.Count; i++)
                {
                    if (master.PanelsArray[i].NameStrategyUniq == name)
                    {
                        return true;
                    }
                }
            }

            string realFile = @"Engine\SettingsRealKeeper.txt";
            string testerFile = @"Engine\SettingsTesterKeeper.txt";

            return NameExistsInFile(name, realFile) || NameExistsInFile(name, testerFile);
        }

        private bool NameExistsInFile(string name, string path)
        {
            if (!File.Exists(path))
            {
                return false;
            }

            try
            {
                using (StreamReader reader = new StreamReader(path))
                {
                    while (!reader.EndOfStream)
                    {
                        string line = reader.ReadLine();
                        if (string.IsNullOrWhiteSpace(line))
                        {
                            continue;
                        }

                        string[] parts = line.Split('@');
                        if (parts.Length > 0 && parts[0] == name)
                        {
                            return true;
                        }
                    }
                }
            }
            catch
            {
                // ignore file read errors
            }

            return false;
        }

        private BotPanel FindBot(OsTraderMaster master, JsonElement botIdElement)
        {
            if (botIdElement.ValueKind == JsonValueKind.Number && botIdElement.TryGetInt32(out int num))
            {
                if (num < 1 || master.PanelsArray == null || num > master.PanelsArray.Count)
                {
                    throw new ArgumentException($"Bot number {num} is out of range");
                }
                return master.PanelsArray[num - 1];
            }
            else if (botIdElement.ValueKind == JsonValueKind.String)
            {
                string name = botIdElement.GetString();
                if (master.PanelsArray != null)
                {
                    for (int i = 0; i < master.PanelsArray.Count; i++)
                    {
                        if (master.PanelsArray[i].NameStrategyUniq == name)
                        {
                            return master.PanelsArray[i];
                        }
                    }
                }
                throw new ArgumentException($"Robot with name '{name}' not found");
            }
            else
            {
                throw new ArgumentException("bot_id must be a number or string");
            }
        }

        private object GetBotParams(JsonElement parameters)
        {
            OsTraderMaster master = GetMasterRequired();

            if (parameters.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Parameters must be an object");
            }

            if (!parameters.TryGetProperty("bot_id", out JsonElement botIdElement))
            {
                throw new ArgumentException("bot_id is required");
            }

            BotPanel bot = FindBot(master, botIdElement);
            List<object> result = new List<object>();

            if (bot.Parameters != null)
            {
                for (int i = 0; i < bot.Parameters.Count; i++)
                {
                    IIStrategyParameter param = bot.Parameters[i];
                    object paramObj = SerializeParameter(param);
                    if (paramObj != null)
                    {
                        result.Add(paramObj);
                    }
                }
            }

            return new { parameters = result, count = result.Count };
        }

        private object SerializeParameter(IIStrategyParameter param)
        {
            switch (param.Type)
            {
                case StrategyParameterType.Int:
                    StrategyParameterInt intParam = (StrategyParameterInt)param;
                    return new
                    {
                        name = intParam.Name,
                        type = "Int",
                        value = intParam.ValueInt,
                        default_value = intParam.ValueIntDefolt,
                        start = intParam.ValueIntStart,
                        stop = intParam.ValueIntStop,
                        step = intParam.ValueIntStep,
                        step_type = intParam.StepType.ToString()
                    };

                case StrategyParameterType.Decimal:
                    StrategyParameterDecimal decimalParam = (StrategyParameterDecimal)param;
                    return new
                    {
                        name = decimalParam.Name,
                        type = "Decimal",
                        value = decimalParam.ValueDecimal,
                        default_value = decimalParam.ValueDecimalDefolt,
                        start = decimalParam.ValueDecimalStart,
                        stop = decimalParam.ValueDecimalStop,
                        step = decimalParam.ValueDecimalStep,
                        step_type = decimalParam.StepType.ToString()
                    };

                case StrategyParameterType.String:
                    StrategyParameterString stringParam = (StrategyParameterString)param;
                    return new
                    {
                        name = stringParam.Name,
                        type = "String",
                        value = stringParam.ValueString,
                        values = stringParam.ValuesString
                    };

                case StrategyParameterType.Bool:
                    StrategyParameterBool boolParam = (StrategyParameterBool)param;
                    return new
                    {
                        name = boolParam.Name,
                        type = "Bool",
                        value = boolParam.ValueBool,
                        default_value = boolParam.ValueBoolDefolt
                    };

                case StrategyParameterType.TimeOfDay:
                    StrategyParameterTimeOfDay timeParam = (StrategyParameterTimeOfDay)param;
                    return new
                    {
                        name = timeParam.Name,
                        type = "TimeOfDay",
                        value = $"{timeParam.Value.Hour:D2}:{timeParam.Value.Minute:D2}:{timeParam.Value.Second:D2}"
                    };

                case StrategyParameterType.CheckBox:
                    StrategyParameterCheckBox checkParam = (StrategyParameterCheckBox)param;
                    return new
                    {
                        name = checkParam.Name,
                        type = "CheckBox",
                        value = checkParam.CheckState.ToString()
                    };

                case StrategyParameterType.DecimalCheckBox:
                    StrategyParameterDecimalCheckBox decimalCheckParam = (StrategyParameterDecimalCheckBox)param;
                    return new
                    {
                        name = decimalCheckParam.Name,
                        type = "DecimalCheckBox",
                        value = decimalCheckParam.ValueDecimal,
                        check_state = decimalCheckParam.CheckState.ToString(),
                        default_value = decimalCheckParam.ValueDecimalDefolt,
                        start = decimalCheckParam.ValueDecimalStart,
                        stop = decimalCheckParam.ValueDecimalStop,
                        step = decimalCheckParam.ValueDecimalStep,
                        step_type = decimalCheckParam.StepType.ToString()
                    };

                case StrategyParameterType.Button:
                case StrategyParameterType.Label:
                    return new
                    {
                        name = param.Name,
                        type = param.Type.ToString()
                    };

                default:
                    return null;
            }
        }

        private object SetBotParams(JsonElement parameters)
        {
            OsTraderMaster master = GetMasterRequired();

            if (parameters.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Parameters must be an object");
            }

            if (!parameters.TryGetProperty("bot_id", out JsonElement botIdElement))
            {
                throw new ArgumentException("bot_id is required");
            }

            if (!parameters.TryGetProperty("parameters", out JsonElement paramsToSetElement)
                || paramsToSetElement.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("parameters is required and must be an object");
            }

            BotPanel bot = FindBot(master, botIdElement);
            List<string> updated = new List<string>();
            List<string> notFound = new List<string>();

            foreach (JsonProperty property in paramsToSetElement.EnumerateObject())
            {
                string paramName = property.Name;
                IIStrategyParameter targetParam = bot.Parameters?.Find(p => p.Name == paramName);

                if (targetParam == null)
                {
                    notFound.Add(paramName);
                    continue;
                }

                SetParameterValue(targetParam, property.Value);
                updated.Add(paramName);
            }

            if (updated.Count > 0)
            {
                // SaveParameters() skips writes during the 3-second window after the
                // bot constructor loads its parameters. MCP changes are already final,
                // so persist them explicitly instead of losing them on the next restart.
                bot.SaveParameters(force: true);
            }

            return new
            {
                updated = updated,
                updated_count = updated.Count,
                not_found = notFound,
                not_found_count = notFound.Count
            };
        }

        private object ClickBotParamButton(JsonElement parameters)
        {
            OsTraderMaster master = GetMasterRequired();

            if (parameters.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Parameters must be an object");
            }

            if (!parameters.TryGetProperty("bot_id", out JsonElement botIdElement))
            {
                throw new ArgumentException("bot_id is required");
            }

            if (!parameters.TryGetProperty("param_name", out JsonElement paramNameElement)
                || paramNameElement.ValueKind != JsonValueKind.String)
            {
                throw new ArgumentException("param_name is required and must be a string");
            }

            string paramName = paramNameElement.GetString();

            BotPanel bot = FindBot(master, botIdElement);

            IIStrategyParameter param = bot.Parameters?.Find(p => p.Name == paramName);

            if (param == null)
            {
                throw new ArgumentException($"Parameter '{paramName}' not found in robot '{bot.NameStrategyUniq}'");
            }

            if (param.Type != StrategyParameterType.Button)
            {
                throw new ArgumentException($"Parameter '{paramName}' of robot '{bot.NameStrategyUniq}' is not a button (type: {param.Type})");
            }

            StrategyParameterButton button = (StrategyParameterButton)param;

            try
            {
                if (MainWindow.GetDispatcher.CheckAccess())
                {
                    button.Click();
                }
                else
                {
                    MainWindow.GetDispatcher.Invoke(() => button.Click());
                }
            }
            catch (Exception error)
            {
                throw new InvalidOperationException(
                    $"Click on button '{paramName}' of robot '{bot.NameStrategyUniq}' failed: {error.Message}", error);
            }

            return new
            {
                bot = bot.NameStrategyUniq,
                param_name = button.Name,
                clicked = true
            };
        }

        private void SetParameterValue(IIStrategyParameter parameter, JsonElement valueElement)
        {
            switch (parameter.Type)
            {
                case StrategyParameterType.Int:
                    if (valueElement.ValueKind == JsonValueKind.Number && valueElement.TryGetInt32(out int intValue))
                    {
                        ((StrategyParameterInt)parameter).ValueInt = intValue;
                    }
                    else
                    {
                        throw new ArgumentException($"Parameter '{parameter.Name}' requires an integer value");
                    }
                    break;

                case StrategyParameterType.Decimal:
                    if (valueElement.ValueKind == JsonValueKind.Number && valueElement.TryGetDecimal(out decimal decimalValue))
                    {
                        ((StrategyParameterDecimal)parameter).ValueDecimal = decimalValue;
                    }
                    else
                    {
                        throw new ArgumentException($"Parameter '{parameter.Name}' requires a decimal value");
                    }
                    break;

                case StrategyParameterType.String:
                    if (valueElement.ValueKind == JsonValueKind.String)
                    {
                        ((StrategyParameterString)parameter).ValueString = valueElement.GetString();
                    }
                    else
                    {
                        throw new ArgumentException($"Parameter '{parameter.Name}' requires a string value");
                    }
                    break;

                case StrategyParameterType.Bool:
                    if (valueElement.ValueKind == JsonValueKind.True || valueElement.ValueKind == JsonValueKind.False)
                    {
                        ((StrategyParameterBool)parameter).ValueBool = valueElement.GetBoolean();
                    }
                    else
                    {
                        throw new ArgumentException($"Parameter '{parameter.Name}' requires a boolean value");
                    }
                    break;

                case StrategyParameterType.TimeOfDay:
                    if (valueElement.ValueKind == JsonValueKind.String
                        && TimeSpan.TryParse(valueElement.GetString(), out TimeSpan timeSpan))
                    {
                        StrategyParameterTimeOfDay timeParam = (StrategyParameterTimeOfDay)parameter;

                        // LoadParamFromString поднимает ValueChange, по которому BotPanel
                        // сохраняет параметры в файл. Прямая запись в Value.Hour/Minute/...
                        // событие не поднимает, и изменение теряется при перезапуске терминала.
                        timeParam.LoadParamFromString(new[]
                        {
                            timeParam.Name,
                            $"{timeSpan.Hours}:{timeSpan.Minutes}:{timeSpan.Seconds}:{timeSpan.Milliseconds}"
                        });
                    }
                    else
                    {
                        throw new ArgumentException($"Parameter '{parameter.Name}' requires a time value in HH:MM:SS format");
                    }
                    break;

                case StrategyParameterType.CheckBox:
                    if (valueElement.ValueKind == JsonValueKind.True || valueElement.ValueKind == JsonValueKind.False)
                    {
                        ((StrategyParameterCheckBox)parameter).CheckState = valueElement.GetBoolean()
                            ? CheckState.Checked
                            : CheckState.Unchecked;
                    }
                    else if (valueElement.ValueKind == JsonValueKind.String && TryParseSingleEnumName<CheckState>(valueElement.GetString(), true, out CheckState checkState))
                    {
                        ((StrategyParameterCheckBox)parameter).CheckState = checkState;
                    }
                    else
                    {
                        // bug-0679 R4: число или список через запятую — новый различимый текст, неизвестное имя — старый
                        if (valueElement.ValueKind == JsonValueKind.String)
                        {
                            string checkStateStr = (valueElement.GetString() ?? string.Empty).Trim();

                            if (checkStateStr.Length > 0 && (!char.IsLetter(checkStateStr[0]) || checkStateStr.Contains(',')))
                            {
                                throw new ArgumentException($"Parameter '{parameter.Name}' must be a single CheckState value, got '{valueElement.GetString()}'");
                            }
                        }

                        throw new ArgumentException($"Parameter '{parameter.Name}' requires a boolean or CheckState value");
                    }
                    break;

                case StrategyParameterType.DecimalCheckBox:
                    if (valueElement.ValueKind == JsonValueKind.Number && valueElement.TryGetDecimal(out decimal decimalCheckValue))
                    {
                        ((StrategyParameterDecimalCheckBox)parameter).ValueDecimal = decimalCheckValue;
                    }
                    else
                    {
                        throw new ArgumentException($"Parameter '{parameter.Name}' requires a decimal value");
                    }
                    break;

                default:
                    throw new InvalidOperationException($"Parameter type '{parameter.Type}' is not supported for setting");
            }
        }

        private object GetBotSources(JsonElement parameters)
        {
            OsTraderMaster master = GetMasterRequired();

            if (parameters.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Parameters must be an object");
            }

            if (!parameters.TryGetProperty("bot_id", out JsonElement botIdElement))
            {
                throw new ArgumentException("bot_id is required");
            }

            BotPanel bot = FindBot(master, botIdElement);
            List<object> sources = new List<object>();

            AddSources(sources, bot.TabsSimple, "Simple");
            AddSources(sources, bot.TabsScreener, "Screener");
            AddSources(sources, bot.TabsIndex, "Index");
            AddSources(sources, bot.TabsCluster, "Cluster");
            AddSources(sources, bot.TabsPair, "Pair");
            AddSources(sources, bot.TabsPolygon, "Polygon");
            AddSources(sources, bot.TabsNews, "News");

            return new { sources = sources, count = sources.Count };
        }

        private void AddSources<T>(List<object> sources, List<T> tabs, string type)
        {
            if (tabs == null)
            {
                return;
            }

            for (int i = 0; i < tabs.Count; i++)
            {
                T tab = tabs[i];
                string tabName = GetTabName(tab);
                sources.Add(new
                {
                    type = type,
                    name = tabName
                });
            }
        }

        private string GetTabName<T>(T tab)
        {
            if (tab == null)
            {
                return null;
            }

            System.Reflection.PropertyInfo property = typeof(T).GetProperty("TabName");
            if (property != null)
            {
                return property.GetValue(tab) as string;
            }

            return tab.ToString();
        }

        private object GetBotConfigTabSimple(JsonElement parameters)
        {
            OsTraderMaster master = GetMasterRequired();

            if (parameters.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Parameters must be an object");
            }

            if (!parameters.TryGetProperty("bot_id", out JsonElement botIdElement))
            {
                throw new ArgumentException("bot_id is required");
            }

            BotPanel bot = FindBot(master, botIdElement);

            if (!parameters.TryGetProperty("tab_name", out JsonElement tabNameElement)
                || tabNameElement.ValueKind != JsonValueKind.String)
            {
                throw new ArgumentException("tab_name is required");
            }

            string tabName = tabNameElement.GetString();
            BotTabSimple tab = FindBotTabSimple(bot, tabName);
            ConnectorCandles connector = tab.Connector;

            bool buildNonTradingCandles = false;
            if (connector.TimeFrameBuilder.CandleSeriesRealization is Simple simpleSeries)
            {
                buildNonTradingCandles = simpleSeries.BuildNonTradingCandles.ValueBool;
            }

            return new
            {
                server_type = connector.ServerType.ToString(),
                server_full_name = connector.ServerFullName,
                portfolio_name = connector.PortfolioName,
                emulator_is_on = connector.EmulatorIsOn,
                commission_type = connector.CommissionType.ToString(),
                commission_value = connector.CommissionValue,
                security_class = connector.SecurityClass,
                security_name = connector.SecurityName,
                events_is_on = connector.EventsIsOn,
                candle_market_data_type = connector.CandleMarketDataType.ToString(),
                candle_create_method_type = connector.CandleCreateMethodType,
                time_frame = connector.TimeFrame.ToString(),
                save_trades_in_candles = connector.SaveTradesInCandles,
                build_non_trading_candles = buildNonTradingCandles
            };
        }

        private object GetDataFreshness(JsonElement parameters)
        {
            OsTraderMaster master = GetMasterRequired();
            if (parameters.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Parameters must be an object");
            }
            if (!parameters.TryGetProperty("bot_id", out JsonElement botIdElement))
            {
                throw new ArgumentException("bot_id is required");
            }
            BotPanel bot = FindBot(master, botIdElement);

            List<BotTabSimple> tabs;
            if (parameters.TryGetProperty("tab_name", out JsonElement tabNameElement))
            {
                if (tabNameElement.ValueKind != JsonValueKind.String) { throw new ArgumentException("tab_name must be a string"); }
                tabs = new List<BotTabSimple> { FindBotTabSimple(bot, tabNameElement.GetString()) };
            }
            else
            {
                tabs = new List<BotTabSimple>();
                for (int i = 0; bot.TabsSimple != null && i < bot.TabsSimple.Count; i++)
                {
                    if (bot.TabsSimple[i] != null) { tabs.Add(bot.TabsSimple[i]); }
                }
            }

            List<object> result = new List<object>();
            foreach (BotTabSimple tab in tabs)
            {
                ConnectorCandles connector = tab.Connector;
                bool isConnected = tab.IsConnected;
                // Возраст мерим от ServerTime сервера напрямую: обёртка MarketTime даёт wall-Now без сервера, а у теневых авто-свойств ServerTime штамп не проставляется
                DateTime timeServer = connector?.MyServer?.ServerTime ?? DateTime.MinValue;
                // Live-лента AServer: читаем только под гейтом is_connected, иначе GetAllTradesToSecurity сыпет Error в лог движка
                List<Trade> trades = isConnected ? tab.Trades : null;
                Trade lastTrade = LastTradeSafe(trades);
                List<Candle> candles = tab.CandlesAll;
                Candle lastCandle = LastCandleSafe(candles);
                double? tickAge = AgeSeconds(timeServer, lastTrade?.Time);
                double? candleAge = AgeSeconds(timeServer, lastCandle?.TimeStart);
                double timeFrameSeconds = connector?.TimeFrameTimeSpan.TotalSeconds ?? 0;
                bool timeframeBased = connector != null && connector.TimeFrame != TimeFrame.Tick && timeFrameSeconds > 0;
                DataFreshnessVerdict verdict = ClassifyFreshness(isConnected, tab.IsNonTradePeriodInConnector, timeframeBased, timeFrameSeconds, tickAge, candleAge, out string reason);
                if (!isConnected && reason.Length == 0) { reason = "subscription not active"; }
                else if (verdict == DataFreshnessVerdict.NoData && timeServer <= DateTime.MinValue) { reason = "no server time stamp"; }
                result.Add(new
                {
                    tab_name = tab.TabName,
                    security_name = connector?.SecurityName,
                    security_class = connector?.SecurityClass,
                    server_status = tab.ServerStatus.ToString(),
                    is_connected = isConnected,
                    is_non_trade_period = tab.IsNonTradePeriodInConnector,
                    time_frame = connector?.TimeFrame.ToString(),
                    time_frame_seconds = timeFrameSeconds,
                    timeframe_based = timeframeBased,
                    candle_series = connector?.TimeFrameBuilder?.CandleSeriesRealization?.GetType().Name,
                    time_server = timeServer > DateTime.MinValue ? timeServer.ToString("O") : null,
                    trades_count = isConnected ? trades?.Count : (int?)null,
                    last_trade_time = lastTrade?.Time.ToString("O"),
                    last_trade_price = lastTrade?.Price,
                    last_trade_volume = lastTrade?.Volume,
                    candles_count = candles?.Count,
                    last_candle_time_start = lastCandle?.TimeStart.ToString("O"),
                    last_candle_state = lastCandle?.State.ToString(),
                    tick_age_seconds = tickAge,
                    candle_age_seconds = candleAge,
                    freshness = verdict switch { DataFreshnessVerdict.Disconnected => "disconnected", DataFreshnessVerdict.NoData => "no_data", DataFreshnessVerdict.Stale => "stale", _ => "fresh" },
                    reason = reason
                });
            }
            return new { bot_name = bot.NameStrategyUniq, tabs = result, count = result.Count };
        }

        private object SetBotConfigTabSimple(JsonElement parameters)
        {
            OsTraderMaster master = GetMasterRequired();

            if (parameters.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Parameters must be an object");
            }

            McpConfigPayloadValidator.Validate(parameters, "bot_set_config_tab_simple", SendLog);

            if (!parameters.TryGetProperty("bot_id", out JsonElement botIdElement))
            {
                throw new ArgumentException("bot_id is required");
            }

            BotPanel bot = FindBot(master, botIdElement);

            if (!parameters.TryGetProperty("tab_name", out JsonElement tabNameElement)
                || tabNameElement.ValueKind != JsonValueKind.String)
            {
                throw new ArgumentException("tab_name is required");
            }

            string tabName = tabNameElement.GetString();
            BotTabSimple tab = FindBotTabSimple(bot, tabName);

            if (MainWindow.GetDispatcher.CheckAccess())
            {
                ApplyBotConfigTabSimple(tab, parameters);
            }
            else
            {
                MainWindow.GetDispatcher.Invoke(() => ApplyBotConfigTabSimple(tab, parameters));
            }

            return GetBotConfigTabSimple(parameters);
        }

        private void ApplyBotConfigTabSimple(BotTabSimple tab, JsonElement parameters)
        {
            ConnectorCandles connector = tab.Connector;

            // Present enum fields are rejected via RequireEnumField(element, name) before the first mutation.
            if (parameters.TryGetProperty("server_type", out JsonElement serverTypeValidateElement))
            {
                RequireEnumField<ServerType>(serverTypeValidateElement, "server_type");
            }

            if (parameters.TryGetProperty("commission_type", out JsonElement commissionTypeValidateElement))
            {
                RequireEnumField<CommissionType>(commissionTypeValidateElement, "commission_type");
            }

            if (parameters.TryGetProperty("candle_market_data_type", out JsonElement candleMarketDataTypeValidateElement))
            {
                RequireEnumField<CandleMarketDataType>(candleMarketDataTypeValidateElement, "candle_market_data_type");
            }

            if (parameters.TryGetProperty("time_frame", out JsonElement timeFrameElement))
            {
                TimeFrame timeFrame = RequireEnumField<TimeFrame>(timeFrameElement, "time_frame");
                connector.TimeFrame = timeFrame;
            }

            if (parameters.TryGetProperty("server_type", out JsonElement serverTypeElement)
                && serverTypeElement.ValueKind == JsonValueKind.String
                && TryParseSingleServerType(serverTypeElement.GetString(), out ServerType serverType))
            {
                connector.ServerType = serverType;
            }

            if (parameters.TryGetProperty("server_full_name", out JsonElement serverFullNameElement)
                && serverFullNameElement.ValueKind == JsonValueKind.String)
            {
                connector.ServerFullName = serverFullNameElement.GetString();
            }

            if (parameters.TryGetProperty("portfolio_name", out JsonElement portfolioNameElement)
                && portfolioNameElement.ValueKind == JsonValueKind.String)
            {
                connector.PortfolioName = portfolioNameElement.GetString();
            }

            if (parameters.TryGetProperty("emulator_is_on", out JsonElement emulatorIsOnElement)
                && (emulatorIsOnElement.ValueKind == JsonValueKind.True || emulatorIsOnElement.ValueKind == JsonValueKind.False))
            {
                connector.EmulatorIsOn = emulatorIsOnElement.GetBoolean();
            }

            if (parameters.TryGetProperty("commission_type", out JsonElement commissionTypeElement)
                && commissionTypeElement.ValueKind == JsonValueKind.String
                && TryParseSingleEnumName<CommissionType>(commissionTypeElement.GetString(), true, out CommissionType commissionType))
            {
                // через вкладку: она пишет и в журнал (позиции и файл DealController.txt), и в коннектор;
                // запись только в коннектор не применялась к позициям и терялась после перезапуска
                tab.CommissionType = commissionType;
            }

            if (parameters.TryGetProperty("commission_value", out JsonElement commissionValueElement)
                && commissionValueElement.ValueKind == JsonValueKind.Number
                && commissionValueElement.TryGetDecimal(out decimal commissionValue))
            {
                tab.CommissionValue = commissionValue;   // см. выше
            }

            if (parameters.TryGetProperty("events_is_on", out JsonElement eventsIsOnElement)
                && (eventsIsOnElement.ValueKind == JsonValueKind.True || eventsIsOnElement.ValueKind == JsonValueKind.False))
            {
                connector.EventsIsOn = eventsIsOnElement.GetBoolean();
            }

            if (parameters.TryGetProperty("candle_market_data_type", out JsonElement candleMarketDataTypeElement)
                && candleMarketDataTypeElement.ValueKind == JsonValueKind.String
                && TryParseSingleEnumName<CandleMarketDataType>(candleMarketDataTypeElement.GetString(), true, out CandleMarketDataType candleMarketDataType))
            {
                connector.CandleMarketDataType = candleMarketDataType;
            }

            if (parameters.TryGetProperty("candle_create_method_type", out JsonElement candleCreateMethodTypeElement)
                && candleCreateMethodTypeElement.ValueKind == JsonValueKind.String)
            {
                connector.CandleCreateMethodType = candleCreateMethodTypeElement.GetString();
            }

            if (parameters.TryGetProperty("save_trades_in_candles", out JsonElement saveTradesElement)
                && (saveTradesElement.ValueKind == JsonValueKind.True || saveTradesElement.ValueKind == JsonValueKind.False))
            {
                connector.SaveTradesInCandles = saveTradesElement.GetBoolean();
            }

            if (parameters.TryGetProperty("build_non_trading_candles", out JsonElement buildNonTradingElement)
                && (buildNonTradingElement.ValueKind == JsonValueKind.True || buildNonTradingElement.ValueKind == JsonValueKind.False))
            {
                if (connector.TimeFrameBuilder.CandleSeriesRealization is Simple simpleSeries)
                {
                    simpleSeries.BuildNonTradingCandles.ValueBool = buildNonTradingElement.GetBoolean();
                }
            }

            if (parameters.TryGetProperty("security_class", out JsonElement securityClassElement)
                && securityClassElement.ValueKind == JsonValueKind.String)
            {
                connector.SecurityClass = securityClassElement.GetString();
            }

            if (parameters.TryGetProperty("security_name", out JsonElement securityNameElement)
                && securityNameElement.ValueKind == JsonValueKind.String)
            {
                connector.SecurityName = securityNameElement.GetString();
            }

            connector.TimeFrameBuilder.Save();
            connector.Save();

            // A full config apply must always restart the subscription; no-op setters give no other signal.
            connector.ReconnectHard();
        }

        private BotTabSimple FindBotTabSimple(BotPanel bot, string tabName)
        {
            if (bot.TabsSimple == null)
            {
                throw new InvalidOperationException($"Bot '{bot.NameStrategyUniq}' has no Simple tabs");
            }

            for (int i = 0; i < bot.TabsSimple.Count; i++)
            {
                if (bot.TabsSimple[i].TabName == tabName)
                {
                    return bot.TabsSimple[i];
                }
            }

            throw new ArgumentException($"Simple tab '{tabName}' not found in bot '{bot.NameStrategyUniq}'");
        }

        private object GetBotConfigTabScreener(JsonElement parameters)
        {
            OsTraderMaster master = GetMasterRequired();

            if (parameters.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Parameters must be an object");
            }

            if (!parameters.TryGetProperty("bot_id", out JsonElement botIdElement))
            {
                throw new ArgumentException("bot_id is required");
            }

            BotPanel bot = FindBot(master, botIdElement);

            if (!parameters.TryGetProperty("tab_name", out JsonElement tabNameElement)
                || tabNameElement.ValueKind != JsonValueKind.String)
            {
                throw new ArgumentException("tab_name is required");
            }

            string tabName = tabNameElement.GetString();
            BotTabScreener screener = FindBotTabScreener(bot, tabName);

            List<object> securities = new List<object>();
            if (screener.SecuritiesNames != null)
            {
                for (int i = 0; i < screener.SecuritiesNames.Count; i++)
                {
                    ActivatedSecurity sec = screener.SecuritiesNames[i];
                    securities.Add(new
                    {
                        name = sec.SecurityName,
                        class_name = sec.SecurityClass,
                        is_on = sec.IsOn
                    });
                }
            }

            return new
            {
                tab_name = screener.TabName,
                server_type = screener.ServerType.ToString(),
                server_name = screener.ServerName,
                portfolio_name = screener.PortfolioName,
                emulator_is_on = screener.EmulatorIsOn,
                candle_market_data_type = screener.CandleMarketDataType.ToString(),
                candle_create_method_type = screener.CandleCreateMethodType,
                commission_type = screener.CommissionType.ToString(),
                commission_value = screener.CommissionValue,
                save_trades_in_candles = screener.SaveTradesInCandles,
                time_frame = screener.TimeFrame.ToString(),
                securities_class = screener.SecuritiesClass,
                events_is_on = screener.EventsIsOn,
                candle_series_realization = screener.CandleSeriesRealization?.GetType().Name,
                securities = securities,
                tabs_count = screener.Tabs?.Count ?? 0
            };
        }

        private object SetBotConfigTabScreener(JsonElement parameters)
        {
            OsTraderMaster master = GetMasterRequired();

            if (parameters.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Parameters must be an object");
            }

            McpConfigPayloadValidator.Validate(parameters, "bot_set_config_tab_screener", SendLog);

            if (!parameters.TryGetProperty("bot_id", out JsonElement botIdElement))
            {
                throw new ArgumentException("bot_id is required");
            }

            BotPanel bot = FindBot(master, botIdElement);

            if (!parameters.TryGetProperty("tab_name", out JsonElement tabNameElement)
                || tabNameElement.ValueKind != JsonValueKind.String)
            {
                throw new ArgumentException("tab_name is required");
            }

            string tabName = tabNameElement.GetString();
            BotTabScreener screener = FindBotTabScreener(bot, tabName);

            if (MainWindow.GetDispatcher.CheckAccess())
            {
                ApplyBotConfigTabScreener(screener, parameters);
            }
            else
            {
                MainWindow.GetDispatcher.Invoke(() => ApplyBotConfigTabScreener(screener, parameters));
            }

            return GetBotConfigTabScreener(parameters);
        }

        private void ApplyBotConfigTabScreener(BotTabScreener screener, JsonElement parameters)
        {
            bool needReload = false;

            // Present enum fields are rejected via RequireEnumField(element, name) before the first mutation.
            if (parameters.TryGetProperty("server_type", out JsonElement serverTypeValidateElement))
            {
                RequireEnumField<ServerType>(serverTypeValidateElement, "server_type");
            }

            if (parameters.TryGetProperty("commission_type", out JsonElement commissionTypeValidateElement))
            {
                RequireEnumField<CommissionType>(commissionTypeValidateElement, "commission_type");
            }

            if (parameters.TryGetProperty("candle_market_data_type", out JsonElement candleMarketDataTypeValidateElement))
            {
                RequireEnumField<CandleMarketDataType>(candleMarketDataTypeValidateElement, "candle_market_data_type");
            }

            if (parameters.TryGetProperty("time_frame", out JsonElement timeFrameElement))
            {
                TimeFrame timeFrame = RequireEnumField<TimeFrame>(timeFrameElement, "time_frame");
                screener.TimeFrame = timeFrame;

                if (screener.CandleSeriesRealization != null)
                {
                    for (int i = 0; i < screener.CandleSeriesRealization.Parameters.Count; i++)
                    {
                        ICandleSeriesParameter param = screener.CandleSeriesRealization.Parameters[i];
                        if (param.SysName == "TimeFrame" && param.Type == CandlesParameterType.StringCollection)
                        {
                            ((CandlesParameterString)param).ValueString = timeFrame.ToString();
                        }
                    }
                }

                needReload = true;
            }

            if (parameters.TryGetProperty("server_type", out JsonElement serverTypeElement)
                && serverTypeElement.ValueKind == JsonValueKind.String
                && TryParseSingleServerType(serverTypeElement.GetString(), out ServerType serverType))
            {
                screener.ServerType = serverType;
                needReload = true;
            }

            if (parameters.TryGetProperty("server_name", out JsonElement serverNameElement)
                && serverNameElement.ValueKind == JsonValueKind.String)
            {
                screener.ServerName = serverNameElement.GetString();
                needReload = true;
            }

            if (parameters.TryGetProperty("portfolio_name", out JsonElement portfolioNameElement)
                && portfolioNameElement.ValueKind == JsonValueKind.String)
            {
                screener.PortfolioName = portfolioNameElement.GetString();
                needReload = true;
            }

            if (parameters.TryGetProperty("emulator_is_on", out JsonElement emulatorIsOnElement)
                && (emulatorIsOnElement.ValueKind == JsonValueKind.True || emulatorIsOnElement.ValueKind == JsonValueKind.False))
            {
                screener.EmulatorIsOn = emulatorIsOnElement.GetBoolean();
                needReload = true;
            }

            if (parameters.TryGetProperty("candle_market_data_type", out JsonElement candleMarketDataTypeElement)
                && candleMarketDataTypeElement.ValueKind == JsonValueKind.String
                && TryParseSingleEnumName<CandleMarketDataType>(candleMarketDataTypeElement.GetString(), true, out CandleMarketDataType candleMarketDataType))
            {
                screener.CandleMarketDataType = candleMarketDataType;
                needReload = true;
            }

            if (parameters.TryGetProperty("candle_create_method_type", out JsonElement candleCreateMethodTypeElement)
                && candleCreateMethodTypeElement.ValueKind == JsonValueKind.String)
            {
                screener.CandleCreateMethodType = candleCreateMethodTypeElement.GetString();
                needReload = true;
            }

            if (parameters.TryGetProperty("commission_type", out JsonElement commissionTypeElement)
                && commissionTypeElement.ValueKind == JsonValueKind.String
                && TryParseSingleEnumName<CommissionType>(commissionTypeElement.GetString(), true, out CommissionType commissionType))
            {
                screener.CommissionType = commissionType;
                needReload = true;
            }

            if (parameters.TryGetProperty("commission_value", out JsonElement commissionValueElement)
                && commissionValueElement.ValueKind == JsonValueKind.Number
                && commissionValueElement.TryGetDecimal(out decimal commissionValue))
            {
                screener.CommissionValue = commissionValue;
                needReload = true;
            }

            if (parameters.TryGetProperty("save_trades_in_candles", out JsonElement saveTradesElement)
                && (saveTradesElement.ValueKind == JsonValueKind.True || saveTradesElement.ValueKind == JsonValueKind.False))
            {
                screener.SaveTradesInCandles = saveTradesElement.GetBoolean();
                needReload = true;
            }

            if (parameters.TryGetProperty("events_is_on", out JsonElement eventsIsOnElement)
                && (eventsIsOnElement.ValueKind == JsonValueKind.True || eventsIsOnElement.ValueKind == JsonValueKind.False))
            {
                screener.EventsIsOn = eventsIsOnElement.GetBoolean();
                needReload = true;
            }

            if (parameters.TryGetProperty("securities_class", out JsonElement securitiesClassElement)
                && securitiesClassElement.ValueKind == JsonValueKind.String)
            {
                screener.SecuritiesClass = securitiesClassElement.GetString();
                needReload = true;
            }

            if (parameters.TryGetProperty("securities", out JsonElement securitiesElement)
                && securitiesElement.ValueKind == JsonValueKind.Array)
            {
                List<ActivatedSecurity> newSecurities = new List<ActivatedSecurity>();

                foreach (JsonElement secElement in securitiesElement.EnumerateArray())
                {
                    if (secElement.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }

                    ActivatedSecurity sec = new ActivatedSecurity();

                    if (secElement.TryGetProperty("name", out JsonElement nameElement)
                        && nameElement.ValueKind == JsonValueKind.String)
                    {
                        sec.SecurityName = nameElement.GetString();
                    }

                    if (secElement.TryGetProperty("class_name", out JsonElement classElement)
                        && classElement.ValueKind == JsonValueKind.String)
                    {
                        sec.SecurityClass = classElement.GetString();
                    }
                    else if (secElement.TryGetProperty("class", out JsonElement classAliasElement)
                        && classAliasElement.ValueKind == JsonValueKind.String)
                    {
                        sec.SecurityClass = classAliasElement.GetString();
                    }

                    if (secElement.TryGetProperty("is_on", out JsonElement isOnElement)
                        && (isOnElement.ValueKind == JsonValueKind.True || isOnElement.ValueKind == JsonValueKind.False))
                    {
                        sec.IsOn = isOnElement.GetBoolean();
                    }
                    else
                    {
                        sec.IsOn = true;
                    }

                    newSecurities.Add(sec);
                }

                screener.SecuritiesNames = newSecurities;
                needReload = true;
            }

            // без портфеля скринер не создаёт внутренние вкладки (TabsReadyToLoad).
            // в тестере портфель эмулируемый — GodMode
            if (string.IsNullOrEmpty(screener.PortfolioName))
            {
                screener.PortfolioName = "GodMode";
                needReload = true;
            }

            screener.SaveSettings();

            if (needReload)
            {
                // внутренние вкладки пересоздаём синхронно — иначе настройки
                // (комиссия и т.п.) не попадут в уже созданные вкладки.
                screener.NeedToReloadTabs = true;
                screener.TryReLoadTabs();
            }
        }

        private BotTabScreener FindBotTabScreener(BotPanel bot, string tabName)
        {
            List<BotTabScreener> screeners = bot.TabsScreener;

            if (screeners == null || screeners.Count == 0)
            {
                throw new InvalidOperationException($"Bot '{bot.NameStrategyUniq}' has no Screener tabs");
            }

            for (int i = 0; i < screeners.Count; i++)
            {
                if (screeners[i].TabName == tabName)
                {
                    return screeners[i];
                }
            }

            throw new ArgumentException($"Screener tab '{tabName}' not found in bot '{bot.NameStrategyUniq}'");
        }

        #endregion

        #region Position support

        private object GetBotPositionSupport(JsonElement parameters)
        {
            OsTraderMaster master = GetMasterRequired();

            if (parameters.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Parameters must be an object");
            }

            if (!parameters.TryGetProperty("bot_id", out JsonElement botIdElement))
            {
                throw new ArgumentException("bot_id is required");
            }

            BotPanel bot = FindBot(master, botIdElement);

            if (!parameters.TryGetProperty("tab_name", out JsonElement tabNameElement)
                || tabNameElement.ValueKind != JsonValueKind.String)
            {
                throw new ArgumentException("tab_name is required");
            }

            string tabName = tabNameElement.GetString();
            BotTabSimple tab = FindPositionSupportTab(bot, tabName, out BotTabScreener screener);

            return BuildPositionSupportResponse(tab.ManualPositionSupport);
        }

        private object SetBotPositionSupport(JsonElement parameters)
        {
            OsTraderMaster master = GetMasterRequired();

            if (parameters.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Parameters must be an object");
            }

            if (!parameters.TryGetProperty("bot_id", out JsonElement botIdElement))
            {
                throw new ArgumentException("bot_id is required");
            }

            BotPanel bot = FindBot(master, botIdElement);

            if (!parameters.TryGetProperty("tab_name", out JsonElement tabNameElement)
                || tabNameElement.ValueKind != JsonValueKind.String)
            {
                throw new ArgumentException("tab_name is required");
            }

            string tabName = tabNameElement.GetString();
            BotTabSimple tab = FindPositionSupportTab(bot, tabName, out BotTabScreener screener);

            if (MainWindow.GetDispatcher.CheckAccess())
            {
                ApplyBotPositionSupport(tab, screener, parameters);
            }
            else
            {
                MainWindow.GetDispatcher.Invoke(() => ApplyBotPositionSupport(tab, screener, parameters));
            }

            return GetBotPositionSupport(parameters);
        }

        private BotTabSimple FindPositionSupportTab(BotPanel bot, string tabName, out BotTabScreener screener)
        {
            screener = null;

            if (bot.TabsSimple != null)
            {
                for (int i = 0; i < bot.TabsSimple.Count; i++)
                {
                    if (bot.TabsSimple[i].TabName == tabName)
                    {
                        return bot.TabsSimple[i];
                    }
                }
            }

            if (bot.TabsScreener != null)
            {
                for (int i = 0; i < bot.TabsScreener.Count; i++)
                {
                    if (bot.TabsScreener[i].TabName == tabName)
                    {
                        screener = bot.TabsScreener[i];

                        if (screener.Tabs == null || screener.Tabs.Count == 0)
                        {
                            throw new InvalidOperationException(
                                $"Screener tab '{tabName}' in bot '{bot.NameStrategyUniq}' has no internal tabs yet. " +
                                "Configure the screener securities first (bot_set_config_tab_screener)");
                        }

                        return screener.Tabs[0];
                    }
                }
            }

            string unsupportedType = FindUnsupportedTabType(bot, tabName);

            if (unsupportedType != null)
            {
                throw new ArgumentException(
                    $"Tab '{tabName}' of type '{unsupportedType}' does not support position support. " +
                    "Supported tab types: Simple, Screener");
            }

            throw new ArgumentException($"Tab '{tabName}' not found in bot '{bot.NameStrategyUniq}'");
        }

        private string FindUnsupportedTabType(BotPanel bot, string tabName)
        {
            if (ContainsTabName(bot.TabsIndex, tabName))
            {
                return "Index";
            }

            if (ContainsTabName(bot.TabsCluster, tabName))
            {
                return "Cluster";
            }

            if (ContainsTabName(bot.TabsPair, tabName))
            {
                return "Pair";
            }

            if (ContainsTabName(bot.TabsPolygon, tabName))
            {
                return "Polygon";
            }

            if (ContainsTabName(bot.TabsNews, tabName))
            {
                return "News";
            }

            return null;
        }

        private bool ContainsTabName<T>(List<T> tabs, string tabName)
        {
            if (tabs == null)
            {
                return false;
            }

            for (int i = 0; i < tabs.Count; i++)
            {
                if (GetTabName(tabs[i]) == tabName)
                {
                    return true;
                }
            }

            return false;
        }

        private object BuildPositionSupportResponse(BotManualControl support)
        {
            return new
            {
                stop_is_on = support.StopIsOn,
                stop_distance = support.StopDistance,
                stop_slippage = support.StopSlippage,
                profit_is_on = support.ProfitIsOn,
                profit_distance = support.ProfitDistance,
                profit_slippage = support.ProfitSlippage,
                second_to_open_is_on = support.SecondToOpenIsOn,
                second_to_open = support.SecondToOpen.TotalSeconds,
                second_to_close_is_on = support.SecondToCloseIsOn,
                second_to_close = support.SecondToClose.TotalSeconds,
                setback_to_open_is_on = support.SetbackToOpenIsOn,
                setback_to_open_position = support.SetbackToOpenPosition,
                setback_to_close_is_on = support.SetbackToCloseIsOn,
                setback_to_close_position = support.SetbackToClosePosition,
                double_exit_is_on = support.DoubleExitIsOn,
                type_double_exit_order = support.TypeDoubleExitOrder.ToString(),
                double_exit_slippage = support.DoubleExitSlippage,
                values_type = support.ValuesType.ToString(),
                order_type_time = support.OrderTypeTime.ToString(),
                limits_maker_only = support.LimitsMakerOnly
            };
        }

        private void ApplyBotPositionSupport(BotTabSimple tab, BotTabScreener screener, JsonElement parameters)
        {
            BotManualControl support = tab.ManualPositionSupport;

            // Present enum fields are rejected via RequireEnumField(element, name) before the first mutation.
            if (parameters.TryGetProperty("type_double_exit_order", out JsonElement typeDoubleExitOrderValidateElement))
            {
                RequireEnumField<OrderPriceType>(typeDoubleExitOrderValidateElement, "type_double_exit_order");
            }

            if (parameters.TryGetProperty("values_type", out JsonElement valuesTypeValidateElement))
            {
                RequireEnumField<ManualControlValuesType>(valuesTypeValidateElement, "values_type");
            }

            if (parameters.TryGetProperty("order_type_time", out JsonElement orderTypeTimeValidateElement))
            {
                RequireEnumField<OrderTypeTime>(orderTypeTimeValidateElement, "order_type_time");
            }

            if (parameters.TryGetProperty("stop_is_on", out JsonElement stopIsOnElement)
                && (stopIsOnElement.ValueKind == JsonValueKind.True || stopIsOnElement.ValueKind == JsonValueKind.False))
            {
                support.StopIsOn = stopIsOnElement.GetBoolean();
            }

            if (parameters.TryGetProperty("stop_distance", out JsonElement stopDistanceElement)
                && stopDistanceElement.ValueKind == JsonValueKind.Number
                && stopDistanceElement.TryGetDecimal(out decimal stopDistance))
            {
                support.StopDistance = stopDistance;
            }

            if (parameters.TryGetProperty("stop_slippage", out JsonElement stopSlippageElement)
                && stopSlippageElement.ValueKind == JsonValueKind.Number
                && stopSlippageElement.TryGetDecimal(out decimal stopSlippage))
            {
                support.StopSlippage = stopSlippage;
            }

            if (parameters.TryGetProperty("profit_is_on", out JsonElement profitIsOnElement)
                && (profitIsOnElement.ValueKind == JsonValueKind.True || profitIsOnElement.ValueKind == JsonValueKind.False))
            {
                support.ProfitIsOn = profitIsOnElement.GetBoolean();
            }

            if (parameters.TryGetProperty("profit_distance", out JsonElement profitDistanceElement)
                && profitDistanceElement.ValueKind == JsonValueKind.Number
                && profitDistanceElement.TryGetDecimal(out decimal profitDistance))
            {
                support.ProfitDistance = profitDistance;
            }

            if (parameters.TryGetProperty("profit_slippage", out JsonElement profitSlippageElement)
                && profitSlippageElement.ValueKind == JsonValueKind.Number
                && profitSlippageElement.TryGetDecimal(out decimal profitSlippage))
            {
                support.ProfitSlippage = profitSlippage;
            }

            if (parameters.TryGetProperty("second_to_open_is_on", out JsonElement secondToOpenIsOnElement)
                && (secondToOpenIsOnElement.ValueKind == JsonValueKind.True || secondToOpenIsOnElement.ValueKind == JsonValueKind.False))
            {
                support.SecondToOpenIsOn = secondToOpenIsOnElement.GetBoolean();
            }

            if (parameters.TryGetProperty("second_to_open", out JsonElement secondToOpenElement)
                && secondToOpenElement.ValueKind == JsonValueKind.Number
                && secondToOpenElement.TryGetDouble(out double secondToOpen))
            {
                support.SecondToOpen = TimeSpan.FromSeconds(secondToOpen);
            }

            if (parameters.TryGetProperty("second_to_close_is_on", out JsonElement secondToCloseIsOnElement)
                && (secondToCloseIsOnElement.ValueKind == JsonValueKind.True || secondToCloseIsOnElement.ValueKind == JsonValueKind.False))
            {
                support.SecondToCloseIsOn = secondToCloseIsOnElement.GetBoolean();
            }

            if (parameters.TryGetProperty("second_to_close", out JsonElement secondToCloseElement)
                && secondToCloseElement.ValueKind == JsonValueKind.Number
                && secondToCloseElement.TryGetDouble(out double secondToClose))
            {
                support.SecondToClose = TimeSpan.FromSeconds(secondToClose);
            }

            if (parameters.TryGetProperty("setback_to_open_is_on", out JsonElement setbackToOpenIsOnElement)
                && (setbackToOpenIsOnElement.ValueKind == JsonValueKind.True || setbackToOpenIsOnElement.ValueKind == JsonValueKind.False))
            {
                support.SetbackToOpenIsOn = setbackToOpenIsOnElement.GetBoolean();
            }

            if (parameters.TryGetProperty("setback_to_open_position", out JsonElement setbackToOpenPositionElement)
                && setbackToOpenPositionElement.ValueKind == JsonValueKind.Number
                && setbackToOpenPositionElement.TryGetDecimal(out decimal setbackToOpenPosition))
            {
                support.SetbackToOpenPosition = setbackToOpenPosition;
            }

            if (parameters.TryGetProperty("setback_to_close_is_on", out JsonElement setbackToCloseIsOnElement)
                && (setbackToCloseIsOnElement.ValueKind == JsonValueKind.True || setbackToCloseIsOnElement.ValueKind == JsonValueKind.False))
            {
                support.SetbackToCloseIsOn = setbackToCloseIsOnElement.GetBoolean();
            }

            if (parameters.TryGetProperty("setback_to_close_position", out JsonElement setbackToClosePositionElement)
                && setbackToClosePositionElement.ValueKind == JsonValueKind.Number
                && setbackToClosePositionElement.TryGetDecimal(out decimal setbackToClosePosition))
            {
                support.SetbackToClosePosition = setbackToClosePosition;
            }

            if (parameters.TryGetProperty("double_exit_is_on", out JsonElement doubleExitIsOnElement)
                && (doubleExitIsOnElement.ValueKind == JsonValueKind.True || doubleExitIsOnElement.ValueKind == JsonValueKind.False))
            {
                support.DoubleExitIsOn = doubleExitIsOnElement.GetBoolean();
            }

            if (parameters.TryGetProperty("type_double_exit_order", out JsonElement typeDoubleExitOrderElement)
                && typeDoubleExitOrderElement.ValueKind == JsonValueKind.String
                && TryParseSingleEnumName<OrderPriceType>(typeDoubleExitOrderElement.GetString(), true, out OrderPriceType typeDoubleExitOrder))
            {
                support.TypeDoubleExitOrder = typeDoubleExitOrder;
            }

            if (parameters.TryGetProperty("double_exit_slippage", out JsonElement doubleExitSlippageElement)
                && doubleExitSlippageElement.ValueKind == JsonValueKind.Number
                && doubleExitSlippageElement.TryGetDecimal(out decimal doubleExitSlippage))
            {
                support.DoubleExitSlippage = doubleExitSlippage;
            }

            if (parameters.TryGetProperty("values_type", out JsonElement valuesTypeElement)
                && valuesTypeElement.ValueKind == JsonValueKind.String
                && TryParseSingleEnumName<ManualControlValuesType>(valuesTypeElement.GetString(), true, out ManualControlValuesType valuesType))
            {
                support.ValuesType = valuesType;
            }

            if (parameters.TryGetProperty("order_type_time", out JsonElement orderTypeTimeElement)
                && orderTypeTimeElement.ValueKind == JsonValueKind.String
                && TryParseSingleEnumName<OrderTypeTime>(orderTypeTimeElement.GetString(), true, out OrderTypeTime orderTypeTime))
            {
                support.OrderTypeTime = orderTypeTime;
            }

            if (parameters.TryGetProperty("limits_maker_only", out JsonElement limitsMakerOnlyElement)
                && (limitsMakerOnlyElement.ValueKind == JsonValueKind.True || limitsMakerOnlyElement.ValueKind == JsonValueKind.False))
            {
                support.LimitsMakerOnly = limitsMakerOnlyElement.GetBoolean();
            }

            support.Save();

            if (screener != null)
            {
                screener.SynchFirstTab();
            }
        }

        #endregion

        #region Grids

        private static readonly string[] _gridCreatorFieldNames = new[]
        {
            "grid_side", "first_price", "line_count_start", "type_step", "line_step",
            "step_multiplicator", "type_profit", "profit_step", "profit_multiplicator",
            "type_volume", "start_volume", "martingale_multiplicator", "trade_asset_in_portfolio"
        };

        private object GetBotGrid(JsonElement parameters)
        {
            OsTraderMaster master = GetMasterRequired();

            if (parameters.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Parameters must be an object");
            }

            if (!parameters.TryGetProperty("bot_id", out JsonElement botIdElement))
            {
                throw new ArgumentException("bot_id is required");
            }

            BotPanel bot = FindBot(master, botIdElement);
            string tabName = GetRequiredString(parameters, "tab_name");
            BotTabSimple tab = FindGridTab(bot, tabName);

            if (parameters.TryGetProperty("grid_number", out JsonElement gridNumberElement)
                && gridNumberElement.ValueKind == JsonValueKind.Number
                && gridNumberElement.TryGetInt32(out int gridNumber))
            {
                TradeGrid grid = FindGrid(tab, gridNumber);
                return BuildGridResponse(grid);
            }

            List<object> grids = new List<object>();
            TradeGrid[] snapshot = SnapshotGrids(tab);

            for (int i = 0; i < snapshot.Length; i++)
            {
                grids.Add(new
                {
                    number = snapshot[i].Number,
                    grid_type = snapshot[i].GridType.ToString(),
                    regime = snapshot[i].Regime.ToString(),
                    lines_count = snapshot[i].GridCreator.Lines.Count,
                    open_positions_count = snapshot[i].OpenPositionsCount
                });
            }

            return new { grids = grids, count = grids.Count };
        }

        private object CreateBotGrid(JsonElement parameters)
        {
            OsTraderMaster master = GetMasterRequired();

            if (parameters.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Parameters must be an object");
            }

            if (!parameters.TryGetProperty("bot_id", out JsonElement botIdElement))
            {
                throw new ArgumentException("bot_id is required");
            }

            BotPanel bot = FindBot(master, botIdElement);
            string tabName = GetRequiredString(parameters, "tab_name");
            BotTabSimple tab = FindGridTab(bot, tabName);

            // валидация обязательных полей до создания сетки,
            // т.к. штатная валидация CreateNewGridSafe завязана на модальные окна
            string gridTypeStr = GetRequiredString(parameters, "grid_type");

            if (!TryParseSingleEnumName<TradeGridPrimeType>(gridTypeStr, true, out TradeGridPrimeType gridType))
            {
                // bug-0679 R4: число или список через запятую — новый различимый текст, неизвестное имя — старый
                string trimmedGridType = (gridTypeStr ?? string.Empty).Trim();

                if (trimmedGridType.Length > 0 && (!char.IsLetter(trimmedGridType[0]) || trimmedGridType.Contains(',')))
                {
                    throw new ArgumentException($"Parameter 'grid_type' must be a single TradeGridPrimeType value, got '{gridTypeStr}'");
                }

                throw new ArgumentException($"Unknown grid_type '{gridTypeStr}'. Expected: MarketMaking, OpenPosition");
            }

            if (GetRequiredDecimal(parameters, "first_price") <= 0)
            {
                throw new ArgumentException("first_price must be greater than 0");
            }

            if (GetRequiredInt(parameters, "line_count_start") <= 0)
            {
                throw new ArgumentException("line_count_start must be greater than 0");
            }

            if (GetRequiredDecimal(parameters, "line_step") <= 0)
            {
                throw new ArgumentException("line_step must be greater than 0");
            }

            if (GetRequiredDecimal(parameters, "start_volume") <= 0)
            {
                throw new ArgumentException("start_volume must be greater than 0");
            }

            // Creator enums reject via RequireEnumField(element, name) before the grid exists.
            if (parameters.TryGetProperty("grid_side", out JsonElement gridSideValidateElement))
            {
                RequireEnumField<Side>(gridSideValidateElement, "grid_side");
            }

            if (parameters.TryGetProperty("type_step", out JsonElement typeStepValidateElement))
            {
                RequireEnumField<TradeGridValueType>(typeStepValidateElement, "type_step");
            }

            if (parameters.TryGetProperty("type_profit", out JsonElement typeProfitValidateElement))
            {
                RequireEnumField<TradeGridValueType>(typeProfitValidateElement, "type_profit");
            }

            if (parameters.TryGetProperty("type_volume", out JsonElement typeVolumeValidateElement))
            {
                RequireEnumField<TradeGridVolumeType>(typeVolumeValidateElement, "type_volume");
            }

            int gridNumber;

            if (MainWindow.GetDispatcher.CheckAccess())
            {
                gridNumber = CreateBotGridInternal(tab, gridType, parameters);
            }
            else
            {
                gridNumber = (int)MainWindow.GetDispatcher.Invoke(
                    new Func<BotTabSimple, TradeGridPrimeType, JsonElement, int>(CreateBotGridInternal),
                    tab, gridType, parameters);
            }

            return BuildGridResponse(FindGrid(tab, gridNumber));
        }

        private int CreateBotGridInternal(BotTabSimple tab, TradeGridPrimeType gridType, JsonElement parameters)
        {
            TradeGrid grid = tab.GridsMaster.CreateNewTradeGrid();
            grid.GridType = gridType;

            ApplyGridCreatorSettings(grid.GridCreator, parameters);

            grid.GridCreator.CreateNewGrid(tab, gridType);
            grid.Save();

            return grid.Number;
        }

        private object SetBotGridSettings(JsonElement parameters)
        {
            OsTraderMaster master = GetMasterRequired();

            if (parameters.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Parameters must be an object");
            }

            if (!parameters.TryGetProperty("bot_id", out JsonElement botIdElement))
            {
                throw new ArgumentException("bot_id is required");
            }

            BotPanel bot = FindBot(master, botIdElement);
            string tabName = GetRequiredString(parameters, "tab_name");
            BotTabSimple tab = FindGridTab(bot, tabName);
            int gridNumber = GetRequiredInt(parameters, "grid_number");
            TradeGrid grid = FindGrid(tab, gridNumber);

            if (grid.Regime != TradeGridRegime.Off && HasAnyField(parameters, _gridCreatorFieldNames))
            {
                throw new InvalidOperationException(
                    $"Grid creation settings can be changed only when regime is Off. Current regime: {grid.Regime}");
            }

            if (MainWindow.GetDispatcher.CheckAccess())
            {
                ApplyBotGridSettings(grid, parameters);
            }
            else
            {
                MainWindow.GetDispatcher.Invoke(() => ApplyBotGridSettings(grid, parameters));
            }

            return BuildGridResponse(FindGrid(tab, gridNumber));
        }

        private void ApplyBotGridSettings(TradeGrid grid, JsonElement parameters)
        {
            // Enum fields reject as a set via RequireEnumField(element, name); the live grid stays untouched.
            if (parameters.TryGetProperty("close_forced_regime_order_type", out JsonElement closeForcedValidateElement))
            {
                RequireEnumField<OrderPriceType>(closeForcedValidateElement, "close_forced_regime_order_type");
            }

            if (parameters.TryGetProperty("grid_side", out JsonElement gridSideValidateElement))
            {
                RequireEnumField<Side>(gridSideValidateElement, "grid_side");
            }

            if (parameters.TryGetProperty("type_step", out JsonElement typeStepValidateElement))
            {
                RequireEnumField<TradeGridValueType>(typeStepValidateElement, "type_step");
            }

            if (parameters.TryGetProperty("type_profit", out JsonElement typeProfitValidateElement))
            {
                RequireEnumField<TradeGridValueType>(typeProfitValidateElement, "type_profit");
            }

            if (parameters.TryGetProperty("type_volume", out JsonElement typeVolumeValidateElement))
            {
                RequireEnumField<TradeGridVolumeType>(typeVolumeValidateElement, "type_volume");
            }

            if (parameters.TryGetProperty("profit_regime", out JsonElement profitRegimeValidateElement))
            {
                RequireEnumField<OnOffRegime>(profitRegimeValidateElement, "profit_regime");
            }

            if (parameters.TryGetProperty("profit_value_type", out JsonElement profitValueTypeValidateElement))
            {
                RequireEnumField<TradeGridValueType>(profitValueTypeValidateElement, "profit_value_type");
            }

            if (parameters.TryGetProperty("stop_regime", out JsonElement stopRegimeValidateElement))
            {
                RequireEnumField<OnOffRegime>(stopRegimeValidateElement, "stop_regime");
            }

            if (parameters.TryGetProperty("stop_value_type", out JsonElement stopValueTypeValidateElement))
            {
                RequireEnumField<TradeGridValueType>(stopValueTypeValidateElement, "stop_value_type");
            }

            if (parameters.TryGetProperty("trail_stop_regime", out JsonElement trailStopRegimeValidateElement))
            {
                RequireEnumField<OnOffRegime>(trailStopRegimeValidateElement, "trail_stop_regime");
            }

            if (parameters.TryGetProperty("trail_stop_value_type", out JsonElement trailStopValueTypeValidateElement))
            {
                RequireEnumField<TradeGridValueType>(trailStopValueTypeValidateElement, "trail_stop_value_type");
            }

            ApplyBoolField(parameters, "auto_clear_journal_is_on", value => grid.AutoClearJournalIsOn = value);
            ApplyIntField(parameters, "max_close_positions_in_journal", value => grid.MaxClosePositionsInJournal = value);
            ApplyIntField(parameters, "max_open_orders_in_market", value => grid.MaxOpenOrdersInMarket = value);
            ApplyIntField(parameters, "max_close_orders_in_market", value => grid.MaxCloseOrdersInMarket = value);
            ApplyIntField(parameters, "delay_in_real", value => grid.DelayInReal = value);
            ApplyBoolField(parameters, "check_micro_volumes", value => grid.CheckMicroVolumes = value);
            ApplyDecimalField(parameters, "max_distance_to_orders_percent", value => grid.MaxDistanceToOrdersPercent = value);
            ApplyBoolField(parameters, "open_orders_maker_only", value => grid.OpenOrdersMakerOnly = value);
            ApplyEnumField<OrderPriceType>(parameters, "close_forced_regime_order_type", value => grid.CloseForcedRegimeOrderType = value);

            ApplyGridCreatorSettings(grid.GridCreator, parameters);
            ApplyGridStopAndProfit(grid.StopAndProfit, parameters);
            ApplyGridTrailingUp(grid.TrailingUp, parameters);

            grid.Save();
        }

        private object SetBotGridRegime(JsonElement parameters)
        {
            OsTraderMaster master = GetMasterRequired();

            if (parameters.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Parameters must be an object");
            }

            if (!parameters.TryGetProperty("bot_id", out JsonElement botIdElement))
            {
                throw new ArgumentException("bot_id is required");
            }

            BotPanel bot = FindBot(master, botIdElement);
            string tabName = GetRequiredString(parameters, "tab_name");
            BotTabSimple tab = FindGridTab(bot, tabName);
            int gridNumber = GetRequiredInt(parameters, "grid_number");
            TradeGrid grid = FindGrid(tab, gridNumber);

            string regimeStr = GetRequiredString(parameters, "regime");

            if (!TryParseSingleEnumName<TradeGridRegime>(regimeStr, true, out TradeGridRegime regime))
            {
                // bug-0679 R4: число или список через запятую — новый различимый текст, неизвестное имя — старый
                string trimmedRegime = (regimeStr ?? string.Empty).Trim();

                if (trimmedRegime.Length > 0 && (!char.IsLetter(trimmedRegime[0]) || trimmedRegime.Contains(',')))
                {
                    throw new ArgumentException($"Parameter 'regime' must be a single TradeGridRegime value, got '{regimeStr}'");
                }

                throw new ArgumentException(
                    $"Unknown regime '{regimeStr}'. Expected: On, Off, OffAndCancelOrders, CloseOnly, CloseForced");
            }

            if (MainWindow.GetDispatcher.CheckAccess())
            {
                ApplyBotGridRegime(grid, regime);
            }
            else
            {
                MainWindow.GetDispatcher.Invoke(() => ApplyBotGridRegime(grid, regime));
            }

            return new { number = gridNumber, regime = grid.Regime.ToString() };
        }

        private void ApplyBotGridRegime(TradeGrid grid, TradeGridRegime regime)
        {
            grid.Regime = regime;
            grid.Save();
        }

        private object DeleteBotGrid(JsonElement parameters)
        {
            OsTraderMaster master = GetMasterRequired();

            if (parameters.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Parameters must be an object");
            }

            if (!parameters.TryGetProperty("bot_id", out JsonElement botIdElement))
            {
                throw new ArgumentException("bot_id is required");
            }

            BotPanel bot = FindBot(master, botIdElement);
            string tabName = GetRequiredString(parameters, "tab_name");
            BotTabSimple tab = FindGridTab(bot, tabName);
            int gridNumber = GetRequiredInt(parameters, "grid_number");
            TradeGrid grid = FindGrid(tab, gridNumber);

            if (grid.HaveOpenPositionsByGrid || grid.HaveOrdersInMarketInGrid)
            {
                throw new InvalidOperationException(
                    $"Grid {gridNumber} has open positions or orders in market. " +
                    "Close them first (bot_grid_set_regime with CloseForced)");
            }

            bool deleted;

            if (MainWindow.GetDispatcher.CheckAccess())
            {
                deleted = tab.GridsMaster.DeleteGridByNumber(gridNumber);
            }
            else
            {
                deleted = (bool)MainWindow.GetDispatcher.Invoke(
                    new Func<int, bool>(tab.GridsMaster.DeleteGridByNumber), gridNumber);
            }

            if (!deleted)
            {
                throw new InvalidOperationException($"Grid {gridNumber} was not deleted");
            }

            return new { number = gridNumber, deleted = true };
        }

        private BotTabSimple FindGridTab(BotPanel bot, string tabName)
        {
            if (bot.TabsSimple != null)
            {
                for (int i = 0; i < bot.TabsSimple.Count; i++)
                {
                    if (bot.TabsSimple[i].TabName == tabName)
                    {
                        return bot.TabsSimple[i];
                    }
                }
            }

            if (bot.TabsScreener != null)
            {
                for (int i = 0; i < bot.TabsScreener.Count; i++)
                {
                    if (bot.TabsScreener[i].TabName == tabName)
                    {
                        throw new ArgumentException(
                            $"Tab '{tabName}' of type 'Screener' does not support grids directly. " +
                            "Grids are available on Simple tabs");
                    }
                }
            }

            string unsupportedType = FindUnsupportedTabType(bot, tabName);

            if (unsupportedType != null)
            {
                throw new ArgumentException(
                    $"Tab '{tabName}' of type '{unsupportedType}' does not support grids. " +
                    "Grids are available on Simple tabs");
            }

            throw new ArgumentException($"Tab '{tabName}' not found in bot '{bot.NameStrategyUniq}'");
        }

        private TradeGrid FindGrid(BotTabSimple tab, int gridNumber)
        {
            TradeGrid[] snapshot = SnapshotGrids(tab);

            for (int i = 0; i < snapshot.Length; i++)
            {
                if (snapshot[i].Number == gridNumber)
                {
                    return snapshot[i];
                }
            }

            throw new ArgumentException($"Grid number {gridNumber} not found in tab '{tab.TabName}'");
        }

        private TradeGrid[] SnapshotGrids(BotTabSimple tab)
        {
            try
            {
                if (tab.GridsMaster == null || tab.GridsMaster.TradeGrids == null)
                {
                    return new TradeGrid[0];
                }

                // список может меняться из UI-потока во время копирования
                return tab.GridsMaster.TradeGrids.ToArray();
            }
            catch
            {
                return new TradeGrid[0];
            }
        }

        private object BuildGridResponse(TradeGrid grid)
        {
            TradeGridLine[] lines;

            try
            {
                lines = grid.GridCreator.Lines.ToArray();
            }
            catch
            {
                lines = new TradeGridLine[0];
            }

            List<object> linesList = new List<object>();

            for (int i = 0; i < lines.Length; i++)
            {
                linesList.Add(new
                {
                    price_enter = lines[i].PriceEnter,
                    price_exit = lines[i].PriceExit,
                    volume = lines[i].Volume,
                    side = lines[i].Side.ToString(),
                    position_num = lines[i].PositionNum
                });
            }

            TradeGridCreator creator = grid.GridCreator;
            TradeGridStopAndProfit stopAndProfit = grid.StopAndProfit;
            TrailingUp trailingUp = grid.TrailingUp;

            return new
            {
                number = grid.Number,
                grid_type = grid.GridType.ToString(),
                regime = grid.Regime.ToString(),
                auto_clear_journal_is_on = grid.AutoClearJournalIsOn,
                max_close_positions_in_journal = grid.MaxClosePositionsInJournal,
                max_open_orders_in_market = grid.MaxOpenOrdersInMarket,
                max_close_orders_in_market = grid.MaxCloseOrdersInMarket,
                delay_in_real = grid.DelayInReal,
                check_micro_volumes = grid.CheckMicroVolumes,
                max_distance_to_orders_percent = grid.MaxDistanceToOrdersPercent,
                open_orders_maker_only = grid.OpenOrdersMakerOnly,
                close_forced_regime_order_type = grid.CloseForcedRegimeOrderType.ToString(),
                creator = new
                {
                    grid_side = creator.GridSide.ToString(),
                    first_price = creator.FirstPrice,
                    line_count_start = creator.LineCountStart,
                    type_step = creator.TypeStep.ToString(),
                    line_step = creator.LineStep,
                    step_multiplicator = creator.StepMultiplicator,
                    type_profit = creator.TypeProfit.ToString(),
                    profit_step = creator.ProfitStep,
                    profit_multiplicator = creator.ProfitMultiplicator,
                    type_volume = creator.TypeVolume.ToString(),
                    start_volume = creator.StartVolume,
                    martingale_multiplicator = creator.MartingaleMultiplicator,
                    trade_asset_in_portfolio = creator.TradeAssetInPortfolio
                },
                stop_and_profit = new
                {
                    profit_regime = stopAndProfit.ProfitRegime.ToString(),
                    profit_value_type = stopAndProfit.ProfitValueType.ToString(),
                    profit_value = stopAndProfit.ProfitValue,
                    stop_trading_after_profit = stopAndProfit.StopTradingAfterProfit,
                    stop_regime = stopAndProfit.StopRegime.ToString(),
                    stop_value_type = stopAndProfit.StopValueType.ToString(),
                    stop_value = stopAndProfit.StopValue,
                    trail_stop_regime = stopAndProfit.TrailStopRegime.ToString(),
                    trail_stop_value_type = stopAndProfit.TrailStopValueType.ToString(),
                    trail_stop_value = stopAndProfit.TrailStopValue
                },
                trailing_up = new
                {
                    trailing_up_is_on = trailingUp.TrailingUpIsOn,
                    trailing_up_step = trailingUp.TrailingUpStep,
                    trailing_up_limit = trailingUp.TrailingUpLimit,
                    trailing_up_can_move_exit_order = trailingUp.TrailingUpCanMoveExitOrder,
                    trailing_down_is_on = trailingUp.TrailingDownIsOn,
                    trailing_down_step = trailingUp.TrailingDownStep,
                    trailing_down_limit = trailingUp.TrailingDownLimit,
                    trailing_down_can_move_exit_order = trailingUp.TrailingDownCanMoveExitOrder
                },
                lines = linesList,
                lines_count = linesList.Count,
                open_positions_count = grid.OpenPositionsCount
            };
        }

        private void ApplyGridCreatorSettings(TradeGridCreator creator, JsonElement parameters)
        {
            // Present enum fields are rejected via RequireEnumField(element, name) before the first mutation.
            if (parameters.TryGetProperty("grid_side", out JsonElement gridSideValidateElement))
            {
                RequireEnumField<Side>(gridSideValidateElement, "grid_side");
            }

            if (parameters.TryGetProperty("type_step", out JsonElement typeStepValidateElement))
            {
                RequireEnumField<TradeGridValueType>(typeStepValidateElement, "type_step");
            }

            if (parameters.TryGetProperty("type_profit", out JsonElement typeProfitValidateElement))
            {
                RequireEnumField<TradeGridValueType>(typeProfitValidateElement, "type_profit");
            }

            if (parameters.TryGetProperty("type_volume", out JsonElement typeVolumeValidateElement))
            {
                RequireEnumField<TradeGridVolumeType>(typeVolumeValidateElement, "type_volume");
            }

            ApplyEnumField<Side>(parameters, "grid_side", value => creator.GridSide = value);
            ApplyDecimalField(parameters, "first_price", value => creator.FirstPrice = value);
            ApplyIntField(parameters, "line_count_start", value => creator.LineCountStart = value);
            ApplyEnumField<TradeGridValueType>(parameters, "type_step", value => creator.TypeStep = value);
            ApplyDecimalField(parameters, "line_step", value => creator.LineStep = value);
            ApplyDecimalField(parameters, "step_multiplicator", value => creator.StepMultiplicator = value);
            ApplyEnumField<TradeGridValueType>(parameters, "type_profit", value => creator.TypeProfit = value);
            ApplyDecimalField(parameters, "profit_step", value => creator.ProfitStep = value);
            ApplyDecimalField(parameters, "profit_multiplicator", value => creator.ProfitMultiplicator = value);
            ApplyEnumField<TradeGridVolumeType>(parameters, "type_volume", value => creator.TypeVolume = value);
            ApplyDecimalField(parameters, "start_volume", value => creator.StartVolume = value);
            ApplyDecimalField(parameters, "martingale_multiplicator", value => creator.MartingaleMultiplicator = value);

            if (parameters.TryGetProperty("trade_asset_in_portfolio", out JsonElement assetElement)
                && assetElement.ValueKind == JsonValueKind.String)
            {
                creator.TradeAssetInPortfolio = assetElement.GetString();
            }
        }

        private void ApplyGridStopAndProfit(TradeGridStopAndProfit stopAndProfit, JsonElement parameters)
        {
            // Present enum fields are rejected via RequireEnumField(element, name) before the first mutation.
            if (parameters.TryGetProperty("profit_regime", out JsonElement profitRegimeValidateElement))
            {
                RequireEnumField<OnOffRegime>(profitRegimeValidateElement, "profit_regime");
            }

            if (parameters.TryGetProperty("profit_value_type", out JsonElement profitValueTypeValidateElement))
            {
                RequireEnumField<TradeGridValueType>(profitValueTypeValidateElement, "profit_value_type");
            }

            if (parameters.TryGetProperty("stop_regime", out JsonElement stopRegimeValidateElement))
            {
                RequireEnumField<OnOffRegime>(stopRegimeValidateElement, "stop_regime");
            }

            if (parameters.TryGetProperty("stop_value_type", out JsonElement stopValueTypeValidateElement))
            {
                RequireEnumField<TradeGridValueType>(stopValueTypeValidateElement, "stop_value_type");
            }

            if (parameters.TryGetProperty("trail_stop_regime", out JsonElement trailStopRegimeValidateElement))
            {
                RequireEnumField<OnOffRegime>(trailStopRegimeValidateElement, "trail_stop_regime");
            }

            if (parameters.TryGetProperty("trail_stop_value_type", out JsonElement trailStopValueTypeValidateElement))
            {
                RequireEnumField<TradeGridValueType>(trailStopValueTypeValidateElement, "trail_stop_value_type");
            }

            ApplyEnumField<OnOffRegime>(parameters, "profit_regime", value => stopAndProfit.ProfitRegime = value);
            ApplyEnumField<TradeGridValueType>(parameters, "profit_value_type", value => stopAndProfit.ProfitValueType = value);
            ApplyDecimalField(parameters, "profit_value", value => stopAndProfit.ProfitValue = value);
            ApplyBoolField(parameters, "stop_trading_after_profit", value => stopAndProfit.StopTradingAfterProfit = value);
            ApplyEnumField<OnOffRegime>(parameters, "stop_regime", value => stopAndProfit.StopRegime = value);
            ApplyEnumField<TradeGridValueType>(parameters, "stop_value_type", value => stopAndProfit.StopValueType = value);
            ApplyDecimalField(parameters, "stop_value", value => stopAndProfit.StopValue = value);
            ApplyEnumField<OnOffRegime>(parameters, "trail_stop_regime", value => stopAndProfit.TrailStopRegime = value);
            ApplyEnumField<TradeGridValueType>(parameters, "trail_stop_value_type", value => stopAndProfit.TrailStopValueType = value);
            ApplyDecimalField(parameters, "trail_stop_value", value => stopAndProfit.TrailStopValue = value);
        }

        private void ApplyGridTrailingUp(TrailingUp trailingUp, JsonElement parameters)
        {
            ApplyBoolField(parameters, "trailing_up_is_on", value => trailingUp.TrailingUpIsOn = value);
            ApplyDecimalField(parameters, "trailing_up_step", value => trailingUp.TrailingUpStep = value);
            ApplyDecimalField(parameters, "trailing_up_limit", value => trailingUp.TrailingUpLimit = value);
            ApplyBoolField(parameters, "trailing_up_can_move_exit_order", value => trailingUp.TrailingUpCanMoveExitOrder = value);
            ApplyBoolField(parameters, "trailing_down_is_on", value => trailingUp.TrailingDownIsOn = value);
            ApplyDecimalField(parameters, "trailing_down_step", value => trailingUp.TrailingDownStep = value);
            ApplyDecimalField(parameters, "trailing_down_limit", value => trailingUp.TrailingDownLimit = value);
            ApplyBoolField(parameters, "trailing_down_can_move_exit_order", value => trailingUp.TrailingDownCanMoveExitOrder = value);
        }

        private bool HasAnyField(JsonElement parameters, string[] fieldNames)
        {
            for (int i = 0; i < fieldNames.Length; i++)
            {
                if (parameters.TryGetProperty(fieldNames[i], out _))
                {
                    return true;
                }
            }

            return false;
        }

        private string GetRequiredString(JsonElement parameters, string name)
        {
            if (!parameters.TryGetProperty(name, out JsonElement element)
                || element.ValueKind != JsonValueKind.String)
            {
                throw new ArgumentException($"{name} is required");
            }

            return element.GetString();
        }

        private decimal GetRequiredDecimal(JsonElement parameters, string name)
        {
            if (!parameters.TryGetProperty(name, out JsonElement element)
                || element.ValueKind != JsonValueKind.Number
                || !element.TryGetDecimal(out decimal value))
            {
                throw new ArgumentException($"{name} is required and must be a number");
            }

            return value;
        }

        private int GetRequiredInt(JsonElement parameters, string name)
        {
            if (!parameters.TryGetProperty(name, out JsonElement element)
                || element.ValueKind != JsonValueKind.Number
                || !element.TryGetInt32(out int value))
            {
                throw new ArgumentException($"{name} is required and must be an integer");
            }

            return value;
        }

        private void ApplyBoolField(JsonElement parameters, string name, Action<bool> apply)
        {
            if (parameters.TryGetProperty(name, out JsonElement element)
                && (element.ValueKind == JsonValueKind.True || element.ValueKind == JsonValueKind.False))
            {
                apply(element.GetBoolean());
            }
        }

        private void ApplyDecimalField(JsonElement parameters, string name, Action<decimal> apply)
        {
            if (parameters.TryGetProperty(name, out JsonElement element)
                && element.ValueKind == JsonValueKind.Number
                && element.TryGetDecimal(out decimal value))
            {
                apply(value);
            }
        }

        private void ApplyIntField(JsonElement parameters, string name, Action<int> apply)
        {
            if (parameters.TryGetProperty(name, out JsonElement element)
                && element.ValueKind == JsonValueKind.Number
                && element.TryGetInt32(out int value))
            {
                apply(value);
            }
        }

        /// <summary>
        /// bug-0679 (BUG-0677): одиночное имя enum на MCP-границе. Enum.TryParse сворачивает списки
        /// через запятую побитово и принимает числовые строки независимо от [Flags] — отвергаем;
        /// остаётся только определённое имя. Обрамляющие пробелы допустимы. Копии хелпера по MCP-
        /// модулям текстово идентичны (R2).
        /// </summary>
        private static bool TryParseSingleEnumName<T>(string s, bool ignoreCase, out T value) where T : struct, Enum
        {
            value = default(T);

            if (string.IsNullOrWhiteSpace(s))
            {
                return false;
            }

            string name = s.Trim();

            if (!char.IsLetter(name[0]) || name.Contains(','))
            {
                return false;
            }

            return Enum.TryParse(name, ignoreCase, out value) && Enum.IsDefined(typeof(T), value);
        }

        private T RequireEnumField<T>(JsonElement element, string name) where T : struct, Enum
        {
            // A string reports its value without JSON quotes; other kinds report raw JSON text.
            string raw = element.ValueKind == JsonValueKind.String ? element.GetString() : element.GetRawText();

            T parsed;
            if (element.ValueKind == JsonValueKind.String
                && TryParseSingleEnumName<T>(element.GetString(), true, out parsed))
            {
                return parsed;
            }

            if (raw.Length > 100)
            {
                raw = raw.Substring(0, 100);
            }

            string error = $"Invalid {name} '{raw}'. Allowed values: " + string.Join(", ", Enum.GetNames(typeof(T)));

            SendLog(error, LogMessageType.Error);

            throw new ArgumentException(error);
        }

        private void ApplyEnumField<TEnum>(JsonElement parameters, string name, Action<TEnum> apply) where TEnum : struct, Enum
        {
            if (parameters.TryGetProperty(name, out JsonElement element))
            {
                apply(RequireEnumField<TEnum>(element, name));
            }
        }

        // Одиночное определённое имя ServerType: Enum.TryParse молча сворачивает списки через запятую и принимает числовые строки
        private static bool TryParseSingleServerType(string typeName, out ServerType serverType)
        {
            serverType = default;

            if (string.IsNullOrWhiteSpace(typeName))
            {
                return false;
            }

            typeName = typeName.Trim(); // обрамляющие пробелы толерантны и раньше

            // Имена enum начинаются с буквы или '_'; цифра/знак = числовая строка, которую TryParse молча принимает
            return (char.IsLetter(typeName[0]) || typeName[0] == '_')
                && !typeName.Contains(',')
                && Enum.TryParse(typeName, true, out serverType)
                && Enum.IsDefined(typeof(ServerType), serverType);
        }

        #endregion

        #region Positions

        private object GetBotPositionOpen(JsonElement parameters)
        {
            OsTraderMaster master = GetMasterRequired();

            if (parameters.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Parameters must be an object");
            }

            if (!parameters.TryGetProperty("bot_id", out JsonElement botIdElement))
            {
                throw new ArgumentException("bot_id is required");
            }

            BotPanel bot = FindBot(master, botIdElement);
            string tabName = GetRequiredString(parameters, "tab_name");
            string securityName = GetOptionalString(parameters, "security_name", null);

            List<object> positions = new List<object>();
            BotTabScreener screener = FindScreenerTabOrNull(bot, tabName);

            if (screener != null && securityName == null)
            {
                // без security_name отдаём позиции всех внутренних вкладок скринера
                BotTabSimple[] tabs = SnapshotScreenerTabs(screener);

                for (int i = 0; i < tabs.Length; i++)
                {
                    AddOpenPositions(positions, tabs[i]);
                }
            }
            else
            {
                BotTabSimple tab = FindPositionTab(bot, tabName, securityName, false);
                AddOpenPositions(positions, tab);
            }

            return new { positions = positions, count = positions.Count };
        }

        private object OpenBotPositionAtMarket(JsonElement parameters)
        {
            OsTraderMaster master = GetMasterRequired();

            if (parameters.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Parameters must be an object");
            }

            if (!parameters.TryGetProperty("bot_id", out JsonElement botIdElement))
            {
                throw new ArgumentException("bot_id is required");
            }

            BotPanel bot = FindBot(master, botIdElement);
            string tabName = GetRequiredString(parameters, "tab_name");
            string securityName = GetOptionalString(parameters, "security_name", null);
            BotTabSimple tab = FindPositionTab(bot, tabName, securityName, true);

            string sideStr = GetRequiredString(parameters, "side");

            // bug-0679 R3: whitelist Buy/Sell остаётся поверх предиката; предикат отсекает числовые «0»/«1»,
            // которые раньше проходили whitelist как свёрнутое Buy/Sell. Текст ошибки прежний (R4).
            if (!TryParseSingleEnumName<Side>(sideStr, true, out Side side)
                || (side != Side.Buy && side != Side.Sell))
            {
                throw new ArgumentException($"Unknown side '{sideStr}'. Expected: Buy, Sell");
            }

            decimal volume = GetRequiredDecimal(parameters, "volume");

            if (volume <= 0)
            {
                throw new ArgumentException("volume must be greater than 0");
            }

            bool isFake = GetOptionalBool(parameters, "is_fake", false);
            decimal? price = GetOptionalPrice(parameters, isFake);

            Position position = InvokeOnUiThread(() => OpenPositionInternal(tab, side, volume, isFake, price));

            if (position == null)
            {
                throw new InvalidOperationException(
                    $"Position was not created on tab '{tab.TabName}'. " +
                    "Check the tab configuration (security, portfolio) and the robot log");
            }

            return BuildPositionResponse(position, tab);
        }

        private Position OpenPositionInternal(BotTabSimple tab, Side side, decimal volume, bool isFake, decimal? priceParam)
        {
            if (isFake)
            {
                decimal price = priceParam ?? ResolveLastPrice(tab);

                if (price <= 0)
                {
                    throw new InvalidOperationException(
                        $"No price available for fake open on tab '{tab.TabName}'. Pass the price parameter explicitly");
                }

                if (side == Side.Buy)
                {
                    return tab.BuyAtFake(volume, price, DateTime.Now);
                }

                return tab.SellAtFake(volume, price, DateTime.Now);
            }

            if (side == Side.Buy)
            {
                return tab.BuyAtMarket(volume);
            }

            return tab.SellAtMarket(volume);
        }

        private object CloseBotPositionAtMarket(JsonElement parameters)
        {
            OsTraderMaster master = GetMasterRequired();

            if (parameters.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Parameters must be an object");
            }

            if (!parameters.TryGetProperty("bot_id", out JsonElement botIdElement))
            {
                throw new ArgumentException("bot_id is required");
            }

            BotPanel bot = FindBot(master, botIdElement);
            string tabName = GetRequiredString(parameters, "tab_name");
            string securityName = GetOptionalString(parameters, "security_name", null);
            BotTabSimple tab = FindPositionTab(bot, tabName, securityName, true);

            int positionNumber = GetRequiredInt(parameters, "position_number");
            Position position = FindOpenPosition(tab, positionNumber);

            decimal volume = position.OpenVolume;

            if (parameters.TryGetProperty("volume", out _))
            {
                volume = GetRequiredDecimal(parameters, "volume");

                if (volume <= 0)
                {
                    throw new ArgumentException("volume must be greater than 0");
                }

                if (volume > position.OpenVolume)
                {
                    throw new ArgumentException(
                        $"volume {volume} exceeds open volume {position.OpenVolume} of position {positionNumber}");
                }
            }

            bool isFake = GetOptionalBool(parameters, "is_fake", false);
            decimal? price = GetOptionalPrice(parameters, isFake);

            InvokeOnUiThread(() => ClosePositionInternal(tab, position, volume, isFake, price));

            return new
            {
                position_number = positionNumber,
                closed_volume = volume,
                is_fake = isFake,
                state = position.State.ToString()
            };
        }

        private static T InvokeOnUiThread<T>(Func<T> function)
        {
            if (MainWindow.GetDispatcher.CheckAccess())
            {
                return function();
            }

            Exception error = null;
            T result = default;

            MainWindow.GetDispatcher.Invoke(new Action(delegate
            {
                try
                {
                    result = function();
                }
                // WPF swallows handled callback exceptions; capture and rethrow keeps the error for the caller.
                catch (Exception e)
                {
                    error = e;
                }
            }));

            if (error != null)
            {
                ExceptionDispatchInfo.Capture(error).Throw();
            }

            return result;
        }

        private static void InvokeOnUiThread(Action action)
        {
            if (MainWindow.GetDispatcher.CheckAccess())
            {
                action();
                return;
            }

            Exception error = null;

            MainWindow.GetDispatcher.Invoke(new Action(delegate
            {
                try
                {
                    action();
                }
                catch (Exception e)
                {
                    error = e;
                }
            }));

            if (error != null)
            {
                ExceptionDispatchInfo.Capture(error).Throw();
            }
        }

        private void ClosePositionInternal(BotTabSimple tab, Position position, decimal volume, bool isFake, decimal? priceParam)
        {
            if (isFake)
            {
                decimal price = priceParam ?? ResolveLastPrice(tab);

                if (price <= 0)
                {
                    throw new InvalidOperationException(
                        $"No price available for fake close on tab '{tab.TabName}'. Pass the price parameter explicitly");
                }

                tab.CloseAtFake(position, volume, price, DateTime.Now);
                return;
            }

            tab.CloseAtMarket(position, volume);
        }

        private BotTabSimple FindPositionTab(BotPanel bot, string tabName, string securityName, bool securityRequired)
        {
            if (bot.TabsSimple != null)
            {
                for (int i = 0; i < bot.TabsSimple.Count; i++)
                {
                    if (bot.TabsSimple[i].TabName == tabName)
                    {
                        BotTabSimple tab = bot.TabsSimple[i];

                        if (securityName != null
                            && tab.Connector != null
                            && !string.IsNullOrEmpty(tab.Connector.SecurityName)
                            && tab.Connector.SecurityName != securityName)
                        {
                            throw new ArgumentException(
                                $"Security mismatch: tab '{tabName}' trades '{tab.Connector.SecurityName}', not '{securityName}'");
                        }

                        return tab;
                    }
                }
            }

            BotTabScreener screener = FindScreenerTabOrNull(bot, tabName);

            if (screener != null)
            {
                if (securityName == null)
                {
                    if (securityRequired)
                    {
                        throw new ArgumentException(
                            $"security_name is required for Screener tabs. Available: {GetScreenerSecuritiesList(screener)}");
                    }

                    throw new ArgumentException(
                        $"Screener tab '{tabName}' has no single position tab. Pass security_name. Available: {GetScreenerSecuritiesList(screener)}");
                }

                BotTabSimple[] tabs = SnapshotScreenerTabs(screener);

                for (int i = 0; i < tabs.Length; i++)
                {
                    if (tabs[i].Connector != null
                        && tabs[i].Connector.SecurityName == securityName)
                    {
                        return tabs[i];
                    }
                }

                throw new ArgumentException(
                    $"Security '{securityName}' not found in screener tab '{tabName}'. Available: {GetScreenerSecuritiesList(screener)}");
            }

            string unsupportedType = FindUnsupportedTabType(bot, tabName);

            if (unsupportedType != null)
            {
                throw new ArgumentException(
                    $"Tab '{tabName}' of type '{unsupportedType}' does not support position operations. " +
                    "Supported tab types: Simple, Screener");
            }

            throw new ArgumentException($"Tab '{tabName}' not found in bot '{bot.NameStrategyUniq}'");
        }

        private BotTabScreener FindScreenerTabOrNull(BotPanel bot, string tabName)
        {
            if (bot.TabsScreener != null)
            {
                for (int i = 0; i < bot.TabsScreener.Count; i++)
                {
                    if (bot.TabsScreener[i].TabName == tabName)
                    {
                        return bot.TabsScreener[i];
                    }
                }
            }

            return null;
        }

        private BotTabSimple[] SnapshotScreenerTabs(BotTabScreener screener)
        {
            try
            {
                if (screener.Tabs == null)
                {
                    return new BotTabSimple[0];
                }

                return screener.Tabs.ToArray();
            }
            catch
            {
                return new BotTabSimple[0];
            }
        }

        private string GetScreenerSecuritiesList(BotTabScreener screener)
        {
            List<string> names = new List<string>();
            BotTabSimple[] tabs = SnapshotScreenerTabs(screener);

            for (int i = 0; i < tabs.Length; i++)
            {
                if (tabs[i].Connector != null
                    && !string.IsNullOrEmpty(tabs[i].Connector.SecurityName))
                {
                    names.Add(tabs[i].Connector.SecurityName);
                }
            }

            if (names.Count == 0)
            {
                return "(no internal tabs yet)";
            }

            return string.Join(", ", names);
        }

        private void AddOpenPositions(List<object> positions, BotTabSimple tab)
        {
            Position[] snapshot;

            try
            {
                snapshot = tab.PositionsOpenAll.ToArray();
            }
            catch
            {
                snapshot = new Position[0];
            }

            for (int i = 0; i < snapshot.Length; i++)
            {
                positions.Add(BuildPositionResponse(snapshot[i], tab));
            }
        }

        private object BuildPositionResponse(Position position, BotTabSimple tab)
        {
            return new
            {
                position_number = position.Number,
                security_name = tab.Connector != null ? tab.Connector.SecurityName : null,
                direction = position.Direction.ToString(),
                state = position.State.ToString(),
                open_volume = position.OpenVolume,
                entry_price = position.EntryPrice
            };
        }

        private Position FindOpenPosition(BotTabSimple tab, int positionNumber)
        {
            Position[] snapshot;

            try
            {
                snapshot = tab.PositionsOpenAll.ToArray();
            }
            catch
            {
                snapshot = new Position[0];
            }

            for (int i = 0; i < snapshot.Length; i++)
            {
                if (snapshot[i].Number == positionNumber)
                {
                    return snapshot[i];
                }
            }

            throw new ArgumentException($"Open position number {positionNumber} not found in tab '{tab.TabName}'");
        }

        private decimal ResolveLastPrice(BotTabSimple tab)
        {
            if (tab.PriceBestAsk > 0)
            {
                return tab.PriceBestAsk;
            }

            if (tab.PriceBestBid > 0)
            {
                return tab.PriceBestBid;
            }

            try
            {
                if (tab.CandlesAll != null && tab.CandlesAll.Count > 0)
                {
                    return tab.CandlesAll[^1].Close;
                }
            }
            catch
            {
                // свечи могут меняться во время чтения
            }

            return 0;
        }

        private string GetOptionalString(JsonElement parameters, string name, string defaultValue)
        {
            if (parameters.TryGetProperty(name, out JsonElement element)
                && element.ValueKind == JsonValueKind.String)
            {
                return element.GetString();
            }

            return defaultValue;
        }

        private bool GetOptionalBool(JsonElement parameters, string name, bool defaultValue)
        {
            if (parameters.TryGetProperty(name, out JsonElement element)
                && (element.ValueKind == JsonValueKind.True || element.ValueKind == JsonValueKind.False))
            {
                return element.GetBoolean();
            }

            return defaultValue;
        }

        private decimal? GetOptionalPrice(JsonElement parameters, bool isFake)
        {
            if (!parameters.TryGetProperty("price", out JsonElement priceElement))
            {
                return null;
            }

            if (!isFake)
            {
                throw new ArgumentException("price is allowed only with is_fake=true");
            }

            if (priceElement.ValueKind != JsonValueKind.Number
                || !priceElement.TryGetDecimal(out decimal price)
                || price <= 0)
            {
                throw new ArgumentException("price must be greater than 0");
            }

            return price;
        }

        #endregion

        #region Index tab configuration

        private object GetBotConfigTabIndex(JsonElement parameters)
        {
            OsTraderMaster master = GetMasterRequired();

            if (parameters.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Parameters must be an object");
            }

            if (!parameters.TryGetProperty("bot_id", out JsonElement botIdElement))
            {
                throw new ArgumentException("bot_id is required");
            }

            BotPanel bot = FindBot(master, botIdElement);

            if (!parameters.TryGetProperty("tab_name", out JsonElement tabNameElement)
                || tabNameElement.ValueKind != JsonValueKind.String)
            {
                throw new ArgumentException("tab_name is required");
            }

            string tabName = tabNameElement.GetString();
            BotTabIndex index = FindBotTabIndex(bot, tabName);

            ConnectorCandles first = null;
            if (index.Tabs != null && index.Tabs.Count > 0)
            {
                first = index.Tabs[0];
            }

            List<object> securities = new List<object>();
            if (index.Tabs != null)
            {
                for (int i = 0; i < index.Tabs.Count; i++)
                {
                    ConnectorCandles connector = index.Tabs[i];

                    if (string.IsNullOrEmpty(connector.SecurityName))
                    {
                        continue;
                    }

                    securities.Add(new
                    {
                        name = connector.SecurityName,
                        class_name = connector.SecurityClass,
                        is_on = true
                    });
                }
            }

            bool buildNonTradingCandles = false;
            if (first?.TimeFrameBuilder?.CandleSeriesRealization is Simple simpleSeries)
            {
                buildNonTradingCandles = simpleSeries.BuildNonTradingCandles.ValueBool;
            }

            return new
            {
                tab_name = index.TabName,
                server_type = first?.ServerType.ToString() ?? string.Empty,
                server_name = first?.ServerFullName ?? string.Empty,
                portfolio_name = first?.PortfolioName ?? string.Empty,
                emulator_is_on = first?.EmulatorIsOn ?? false,
                candle_market_data_type = first?.CandleMarketDataType.ToString() ?? string.Empty,
                candle_create_method_type = first?.CandleCreateMethodType ?? string.Empty,
                commission_type = first?.CommissionType.ToString() ?? string.Empty,
                commission_value = first?.CommissionValue ?? 0m,
                save_trades_in_candles = first?.SaveTradesInCandles ?? false,
                time_frame = first?.TimeFrame.ToString() ?? string.Empty,
                securities_class = first?.SecurityClass ?? string.Empty,
                events_is_on = index.EventsIsOn,
                candle_series_realization = first?.TimeFrameBuilder?.CandleSeriesRealization?.GetType().Name,
                build_non_trading_candles = buildNonTradingCandles,
                user_formula = index.UserFormula ?? string.Empty,
                calculation_depth = index.CalculationDepth,
                percent_normalization = index.PercentNormalization,
                auto_formula = GetIndexAutoFormulaConfig(index.AutoFormulaBuilder),
                securities = securities,
                tabs_count = index.Tabs?.Count ?? 0
            };
        }

        private object SetBotConfigTabIndex(JsonElement parameters)
        {
            OsTraderMaster master = GetMasterRequired();

            if (parameters.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Parameters must be an object");
            }

            McpConfigPayloadValidator.Validate(parameters, "bot_set_config_tab_index", SendLog);

            if (!parameters.TryGetProperty("bot_id", out JsonElement botIdElement))
            {
                throw new ArgumentException("bot_id is required");
            }

            BotPanel bot = FindBot(master, botIdElement);

            if (!parameters.TryGetProperty("tab_name", out JsonElement tabNameElement)
                || tabNameElement.ValueKind != JsonValueKind.String)
            {
                throw new ArgumentException("tab_name is required");
            }

            string tabName = tabNameElement.GetString();
            BotTabIndex index = FindBotTabIndex(bot, tabName);

            if (MainWindow.GetDispatcher.CheckAccess())
            {
                ApplyBotConfigTabIndex(index, bot, parameters);
            }
            else
            {
                MainWindow.GetDispatcher.Invoke(() => ApplyBotConfigTabIndex(index, bot, parameters));
            }

            return GetBotConfigTabIndex(parameters);
        }

        private void ApplyBotConfigTabIndex(BotTabIndex index, BotPanel bot, JsonElement parameters)
        {
            // Payload and auto_formula enums reject via RequireEnumField(element, name) before any mutation.
            if (parameters.TryGetProperty("server_type", out JsonElement serverTypeValidateElement))
            {
                RequireEnumField<ServerType>(serverTypeValidateElement, "server_type");
            }

            if (parameters.TryGetProperty("commission_type", out JsonElement commissionTypeValidateElement))
            {
                RequireEnumField<CommissionType>(commissionTypeValidateElement, "commission_type");
            }

            if (parameters.TryGetProperty("candle_market_data_type", out JsonElement candleMarketDataTypeValidateElement))
            {
                RequireEnumField<CandleMarketDataType>(candleMarketDataTypeValidateElement, "candle_market_data_type");
            }

            if (parameters.TryGetProperty("auto_formula", out JsonElement autoFormulaValidateElement)
                && autoFormulaValidateElement.ValueKind == JsonValueKind.Object)
            {
                if (autoFormulaValidateElement.TryGetProperty("regime", out JsonElement regimeValidateElement))
                {
                    RequireEnumField<IndexAutoFormulaBuilderRegime>(regimeValidateElement, "regime");
                }

                if (autoFormulaValidateElement.TryGetProperty("day_of_week", out JsonElement dayOfWeekValidateElement))
                {
                    RequireEnumField<DayOfWeek>(dayOfWeekValidateElement, "day_of_week");
                }

                if (autoFormulaValidateElement.TryGetProperty("sort_type", out JsonElement sortTypeValidateElement))
                {
                    RequireEnumField<SecuritySortType>(sortTypeValidateElement, "sort_type");
                }

                if (autoFormulaValidateElement.TryGetProperty("mult_type", out JsonElement multTypeValidateElement))
                {
                    RequireEnumField<IndexMultType>(multTypeValidateElement, "mult_type");
                }
            }

            // Validation runs before the first mutation, including the first-tab sync below.
            if (parameters.TryGetProperty("time_frame", out JsonElement timeFrameValidateElement))
            {
                RequireEnumField<TimeFrame>(timeFrameValidateElement, "time_frame");
            }

            MassSourcesCreator creator = index.Creator;

            if (creator == null)
            {
                creator = new MassSourcesCreator(bot.StartProgram);
            }

            if (index.Tabs != null && index.Tabs.Count > 0)
            {
                ConnectorCandles first = index.Tabs[0];
                creator.ServerType = first.ServerType;
                creator.ServerName = first.ServerFullName;
                creator.TimeFrame = first.TimeFrame;
                creator.EmulatorIsOn = first.EmulatorIsOn;
                creator.SecuritiesClass = first.SecurityClass;
                creator.PortfolioName = first.PortfolioName;
                creator.SaveTradesInCandles = first.SaveTradesInCandles;
                creator.CandleCreateMethodType = first.CandleCreateMethodType;
                creator.CandleMarketDataType = first.CandleMarketDataType;
                creator.CommissionType = first.CommissionType;
                creator.CommissionValue = first.CommissionValue;
                creator.CandleSeriesRealization.SetSaveString(first.TimeFrameBuilder.CandleSeriesRealization.GetSaveString());
            }

            bool needReload = false;

            if (parameters.TryGetProperty("server_type", out JsonElement serverTypeElement)
                && serverTypeElement.ValueKind == JsonValueKind.String
                && TryParseSingleServerType(serverTypeElement.GetString(), out ServerType serverType))
            {
                creator.ServerType = serverType;
                needReload = true;
            }

            if (parameters.TryGetProperty("server_name", out JsonElement serverNameElement)
                && serverNameElement.ValueKind == JsonValueKind.String)
            {
                creator.ServerName = serverNameElement.GetString();
                needReload = true;
            }

            if (parameters.TryGetProperty("portfolio_name", out JsonElement portfolioNameElement)
                && portfolioNameElement.ValueKind == JsonValueKind.String)
            {
                creator.PortfolioName = portfolioNameElement.GetString();
                needReload = true;
            }

            if (parameters.TryGetProperty("emulator_is_on", out JsonElement emulatorIsOnElement)
                && (emulatorIsOnElement.ValueKind == JsonValueKind.True || emulatorIsOnElement.ValueKind == JsonValueKind.False))
            {
                creator.EmulatorIsOn = emulatorIsOnElement.GetBoolean();
                needReload = true;
            }

            if (parameters.TryGetProperty("candle_market_data_type", out JsonElement candleMarketDataTypeElement)
                && candleMarketDataTypeElement.ValueKind == JsonValueKind.String
                && TryParseSingleEnumName<CandleMarketDataType>(candleMarketDataTypeElement.GetString(), true, out CandleMarketDataType candleMarketDataType))
            {
                creator.CandleMarketDataType = candleMarketDataType;
                needReload = true;
            }

            if (parameters.TryGetProperty("candle_create_method_type", out JsonElement candleCreateMethodTypeElement)
                && candleCreateMethodTypeElement.ValueKind == JsonValueKind.String)
            {
                creator.CandleCreateMethodType = candleCreateMethodTypeElement.GetString();
                needReload = true;
            }

            if (parameters.TryGetProperty("commission_type", out JsonElement commissionTypeElement)
                && commissionTypeElement.ValueKind == JsonValueKind.String
                && TryParseSingleEnumName<CommissionType>(commissionTypeElement.GetString(), true, out CommissionType commissionType))
            {
                creator.CommissionType = commissionType;
                needReload = true;
            }

            if (parameters.TryGetProperty("commission_value", out JsonElement commissionValueElement)
                && commissionValueElement.ValueKind == JsonValueKind.Number
                && commissionValueElement.TryGetDecimal(out decimal commissionValue))
            {
                creator.CommissionValue = commissionValue;
                needReload = true;
            }

            if (parameters.TryGetProperty("save_trades_in_candles", out JsonElement saveTradesElement)
                && (saveTradesElement.ValueKind == JsonValueKind.True || saveTradesElement.ValueKind == JsonValueKind.False))
            {
                creator.SaveTradesInCandles = saveTradesElement.GetBoolean();
                needReload = true;
            }

            if (parameters.TryGetProperty("securities_class", out JsonElement securitiesClassElement)
                && securitiesClassElement.ValueKind == JsonValueKind.String)
            {
                creator.SecuritiesClass = securitiesClassElement.GetString();
                needReload = true;
            }

            if (parameters.TryGetProperty("time_frame", out JsonElement timeFrameElement)
                && timeFrameElement.ValueKind == JsonValueKind.String
                && TryParseSingleEnumName<TimeFrame>(timeFrameElement.GetString(), true, out TimeFrame timeFrame))
            {
                creator.TimeFrame = timeFrame;
                needReload = true;
            }

            List<ActivatedSecurity> currentSecurities = new List<ActivatedSecurity>();
            if (index.Tabs != null)
            {
                for (int i = 0; i < index.Tabs.Count; i++)
                {
                    ConnectorCandles connector = index.Tabs[i];

                    if (string.IsNullOrEmpty(connector.SecurityName))
                    {
                        continue;
                    }

                    currentSecurities.Add(new ActivatedSecurity
                    {
                        SecurityName = connector.SecurityName,
                        SecurityClass = connector.SecurityClass,
                        IsOn = true
                    });
                }
            }

            List<ActivatedSecurity> newSecurities = currentSecurities;

            if (parameters.TryGetProperty("securities", out JsonElement securitiesElement)
                && securitiesElement.ValueKind == JsonValueKind.Array)
            {
                newSecurities = new List<ActivatedSecurity>();

                foreach (JsonElement secElement in securitiesElement.EnumerateArray())
                {
                    if (secElement.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }

                    ActivatedSecurity sec = new ActivatedSecurity();

                    if (secElement.TryGetProperty("name", out JsonElement nameElement)
                        && nameElement.ValueKind == JsonValueKind.String)
                    {
                        sec.SecurityName = nameElement.GetString();
                    }

                    if (secElement.TryGetProperty("class_name", out JsonElement classElement)
                        && classElement.ValueKind == JsonValueKind.String)
                    {
                        sec.SecurityClass = classElement.GetString();
                    }
                    else if (secElement.TryGetProperty("class", out JsonElement classAliasElement)
                        && classAliasElement.ValueKind == JsonValueKind.String)
                    {
                        sec.SecurityClass = classAliasElement.GetString();
                    }

                    if (secElement.TryGetProperty("is_on", out JsonElement isOnElement)
                        && (isOnElement.ValueKind == JsonValueKind.True || isOnElement.ValueKind == JsonValueKind.False))
                    {
                        sec.IsOn = isOnElement.GetBoolean();
                    }
                    else
                    {
                        sec.IsOn = true;
                    }

                    newSecurities.Add(sec);
                }

                needReload = true;
            }

            if (creator.CandleSeriesRealization != null)
            {
                for (int i = 0; i < creator.CandleSeriesRealization.Parameters.Count; i++)
                {
                    ICandleSeriesParameter param = creator.CandleSeriesRealization.Parameters[i];
                    if (param.SysName == "TimeFrame" && param.Type == CandlesParameterType.StringCollection)
                    {
                        ((CandlesParameterString)param).ValueString = creator.TimeFrame.ToString();
                    }
                }
            }

            index.Creator = creator;

            if (needReload)
            {
                index.SetNewSecuritiesList(newSecurities);
            }

            if (parameters.TryGetProperty("user_formula", out JsonElement userFormulaElement)
                && userFormulaElement.ValueKind == JsonValueKind.String)
            {
                index.UserFormula = userFormulaElement.GetString();
            }

            if (parameters.TryGetProperty("calculation_depth", out JsonElement calculationDepthElement)
                && calculationDepthElement.ValueKind == JsonValueKind.Number
                && calculationDepthElement.TryGetInt32(out int calculationDepth))
            {
                index.CalculationDepth = calculationDepth;

                if (IndexHasCandles(index))
                {
                    index.RebuildHard();
                }
            }

            if (parameters.TryGetProperty("percent_normalization", out JsonElement percentNormalizationElement)
                && (percentNormalizationElement.ValueKind == JsonValueKind.True || percentNormalizationElement.ValueKind == JsonValueKind.False))
            {
                index.PercentNormalization = percentNormalizationElement.GetBoolean();

                if (IndexHasCandles(index))
                {
                    index.RebuildHard();
                }
            }

            if (parameters.TryGetProperty("events_is_on", out JsonElement eventsIsOnElement)
                && (eventsIsOnElement.ValueKind == JsonValueKind.True || eventsIsOnElement.ValueKind == JsonValueKind.False))
            {
                index.EventsIsOn = eventsIsOnElement.GetBoolean();
            }

            if (parameters.TryGetProperty("auto_formula", out JsonElement autoFormulaElement)
                && autoFormulaElement.ValueKind == JsonValueKind.Object)
            {
                ApplyIndexAutoFormulaConfig(index.AutoFormulaBuilder, autoFormulaElement);
            }
        }

        private object GetIndexAutoFormulaConfig(IndexFormulaBuilder builder)
        {
            if (builder == null)
            {
                return new
                {
                    regime = "Off",
                    day_of_week = "Monday",
                    hour = 10,
                    sec_count = 5,
                    days_look_back = 20,
                    sort_type = "FirstInArray",
                    mult_type = "PriceWeighted",
                    write_log_on_rebuild = true
                };
            }

            return new
            {
                regime = builder.Regime.ToString(),
                day_of_week = builder.DayOfWeekToRebuildIndex.ToString(),
                hour = builder.HourInDayToRebuildIndex,
                sec_count = builder.IndexSecCount,
                days_look_back = builder.DaysLookBackInBuilding,
                sort_type = builder.IndexSortType.ToString(),
                mult_type = builder.IndexMultType.ToString(),
                write_log_on_rebuild = builder.WriteLogMessageOnRebuild
            };
        }

        private void ApplyIndexAutoFormulaConfig(IndexFormulaBuilder builder, JsonElement config)
        {
            if (builder == null || config.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            if (config.TryGetProperty("regime", out JsonElement regimeElement)
                && regimeElement.ValueKind == JsonValueKind.String
                && TryParseSingleEnumName<IndexAutoFormulaBuilderRegime>(regimeElement.GetString(), true, out IndexAutoFormulaBuilderRegime regime))
            {
                builder.Regime = regime;
            }

            if (config.TryGetProperty("day_of_week", out JsonElement dayOfWeekElement)
                && dayOfWeekElement.ValueKind == JsonValueKind.String
                && TryParseSingleEnumName<DayOfWeek>(dayOfWeekElement.GetString(), true, out DayOfWeek dayOfWeek))
            {
                builder.DayOfWeekToRebuildIndex = dayOfWeek;
            }

            if (config.TryGetProperty("hour", out JsonElement hourElement)
                && hourElement.ValueKind == JsonValueKind.Number
                && hourElement.TryGetInt32(out int hour))
            {
                builder.HourInDayToRebuildIndex = hour;
            }

            if (config.TryGetProperty("sec_count", out JsonElement secCountElement)
                && secCountElement.ValueKind == JsonValueKind.Number
                && secCountElement.TryGetInt32(out int secCount))
            {
                builder.IndexSecCount = secCount;
            }

            if (config.TryGetProperty("days_look_back", out JsonElement daysLookBackElement)
                && daysLookBackElement.ValueKind == JsonValueKind.Number
                && daysLookBackElement.TryGetInt32(out int daysLookBack))
            {
                builder.DaysLookBackInBuilding = daysLookBack;
            }

            if (config.TryGetProperty("sort_type", out JsonElement sortTypeElement)
                && sortTypeElement.ValueKind == JsonValueKind.String
                && TryParseSingleEnumName<SecuritySortType>(sortTypeElement.GetString(), true, out SecuritySortType sortType))
            {
                builder.IndexSortType = sortType;
            }

            if (config.TryGetProperty("mult_type", out JsonElement multTypeElement)
                && multTypeElement.ValueKind == JsonValueKind.String
                && TryParseSingleEnumName<IndexMultType>(multTypeElement.GetString(), true, out IndexMultType multType))
            {
                builder.IndexMultType = multType;
            }

            if (config.TryGetProperty("write_log_on_rebuild", out JsonElement writeLogElement)
                && (writeLogElement.ValueKind == JsonValueKind.True || writeLogElement.ValueKind == JsonValueKind.False))
            {
                builder.WriteLogMessageOnRebuild = writeLogElement.GetBoolean();
            }
        }

        private bool IndexHasCandles(BotTabIndex index)
        {
            if (index == null ||
                index.Tabs == null ||
                index.Tabs.Count <= 1)
            {
                return false;
            }

            for (int i = 0; i < index.Tabs.Count; i++)
            {
                if (index.Tabs[i] == null)
                {
                    return false;
                }

                List<Candle> candles = index.Tabs[i].Candles(true);

                if (candles == null || candles.Count == 0)
                {
                    return false;
                }
            }

            return true;
        }

        private BotTabIndex FindBotTabIndex(BotPanel bot, string tabName)
        {
            List<BotTabIndex> indices = bot.TabsIndex;

            if (indices == null || indices.Count == 0)
            {
                throw new InvalidOperationException($"Bot '{bot.NameStrategyUniq}' has no Index tabs");
            }

            for (int i = 0; i < indices.Count; i++)
            {
                if (indices[i].TabName == tabName)
                {
                    return indices[i];
                }
            }

            throw new ArgumentException($"Index tab '{tabName}' not found in bot '{bot.NameStrategyUniq}'");
        }

        #endregion

        #region Config tab pair

        private object GetBotConfigTabPair(JsonElement parameters)
        {
            OsTraderMaster master = GetMasterRequired();

            if (parameters.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Parameters must be an object");
            }

            if (!parameters.TryGetProperty("bot_id", out JsonElement botIdElement))
            {
                throw new ArgumentException("bot_id is required");
            }

            BotPanel bot = FindBot(master, botIdElement);

            if (!parameters.TryGetProperty("tab_name", out JsonElement tabNameElement)
                || tabNameElement.ValueKind != JsonValueKind.String)
            {
                throw new ArgumentException("tab_name is required");
            }

            BotTabPair tab = FindBotTabPair(bot, tabNameElement.GetString());

            List<object> pairs = new List<object>();
            for (int i = 0; i < tab.Pairs.Count; i++)
            {
                pairs.Add(BuildPairConfigNode(tab.Pairs[i]));
            }

            return new
            {
                tab_name = tab.TabName,
                type = "Pair",
                sec1_trade_regime = tab.Sec1TradeRegime.ToString(),
                sec2_trade_regime = tab.Sec2TradeRegime.ToString(),
                sec1_volume_type = tab.Sec1VolumeType.ToString(),
                sec2_volume_type = tab.Sec2VolumeType.ToString(),
                sec1_slippage_type = tab.Sec1SlippageType.ToString(),
                sec2_slippage_type = tab.Sec2SlippageType.ToString(),
                sec1_slippage = tab.Sec1Slippage,
                sec2_slippage = tab.Sec2Slippage,
                sec1_volume = tab.Sec1Volume,
                sec2_volume = tab.Sec2Volume,
                correlation_look_back = tab.CorrelationLookBack,
                cointegration_look_back = tab.CointegrationLookBack,
                cointegration_deviation = tab.CointegrationDeviation,
                auto_rebuild_correlation = tab.AutoRebuildCorrelation,
                auto_rebuild_cointegration = tab.AutoRebuildCointegration,
                events_is_on = tab.EventsIsOn,
                emulator_is_on = tab.EmulatorIsOn,
                pairs = pairs,
                count = pairs.Count
            };
        }

        private object SetBotConfigTabPair(JsonElement parameters)
        {
            OsTraderMaster master = GetMasterRequired();

            if (parameters.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Parameters must be an object");
            }

            // pair name is generated by the engine (TabName + number). pair_num is the only pair key
            if (parameters.TryGetProperty("pair_name", out _))
            {
                throw new ArgumentException("Unknown property 'pair_name'. Pair name is generated by the engine. Use 'pair_num' to edit an existing pair or 'create_pair': true to create a new one");
            }

            // pair_name gate stays first: its guidance would be buried by the generic rejection.
            McpConfigPayloadValidator.Validate(parameters, "bot_set_config_tab_pair", SendLog);

            if (!parameters.TryGetProperty("bot_id", out JsonElement botIdElement))
            {
                throw new ArgumentException("bot_id is required");
            }

            BotPanel bot = FindBot(master, botIdElement);

            if (!parameters.TryGetProperty("tab_name", out JsonElement tabNameElement)
                || tabNameElement.ValueKind != JsonValueKind.String)
            {
                throw new ArgumentException("tab_name is required");
            }

            string tabName = tabNameElement.GetString();
            BotTabPair tab = FindBotTabPair(bot, tabName);

            PairConfigReader reader = new PairConfigReader(parameters);

            bool hasPairNum = reader.Has("pair_num");
            bool createPair = reader.ReadBool("create_pair") == true;

            if (hasPairNum && createPair)
            {
                throw new ArgumentException("Specify only pair_num or create_pair, not both");
            }

            if (hasPairNum)
            {
                reader.ReadInt("pair_num", 0);
            }

            string[] prefixes = new string[] { "sec1_", "sec2_" };
            string[] legConnectionSuffixes = new string[]
            {
                "server_type", "server_full_name", "portfolio_name",
                "security_name", "security_class", "time_frame",
                "commission_type", "commission_value"
            };

            // the tab standard has no connector: leg connection fields need a concrete pair
            if (!hasPairNum && !createPair)
            {
                for (int leg = 0; leg < 2; leg++)
                {
                    for (int s = 0; s < legConnectionSuffixes.Length; s++)
                    {
                        if (reader.Has(prefixes[leg] + legConnectionSuffixes[s]))
                        {
                            throw new ArgumentException($"Field '{prefixes[leg] + legConnectionSuffixes[s]}' is set per pair. Specify 'pair_num' or 'create_pair'");
                        }
                    }
                }
            }

            // ConnectorCandles does not subscribe on Tester with events off, so the pair gets no data. Reject explicitly
            bool? eventsIsOn = reader.ReadBool("events_is_on");

            if (eventsIsOn == false && tab.StartProgram == StartProgram.IsTester)
            {
                throw new ArgumentException("events_is_on=false is not allowed for Tester robots: the events/candles subscription will not start and the pair receives no data. Keep events_is_on=true on Tester");
            }

            ValidatePairConfigFields(reader, prefixes);

            if (createPair)
            {
                // dedup before creation: state must stay untouched when the pair already trades
                string candidateName1 = reader.ReadString("sec1_security_name");
                string candidateName2 = reader.ReadString("sec2_security_name");

                if (candidateName1 != null && candidateName2 != null)
                {
                    TimeFrame candidateTf1 = reader.ReadEnum<TimeFrame>("sec1_time_frame") ?? default(TimeFrame);
                    TimeFrame candidateTf2 = reader.ReadEnum<TimeFrame>("sec2_time_frame") ?? candidateTf1;
                    ServerType candidateServerType = reader.ReadEnum<ServerType>("sec1_server_type") ?? default(ServerType);
                    string candidateServerName = reader.ReadString("sec1_server_full_name") ?? default;

                    if (HavePairConfigDuplicate(tab, candidateName1, candidateName2,
                        reader.ReadString("sec1_security_class"), reader.ReadString("sec2_security_class"),
                        candidateTf1, candidateTf2, candidateServerType, candidateServerName))
                    {
                        throw new ArgumentException($"Pair '{candidateName1}_|_{candidateName2}' already exists on tab '{tabName}'. Use 'pair_num' to edit the existing pair");
                    }
                }
            }

            // the tab and its connectors belong to the UI thread. Fall back to direct call when running headless (no Application)
            System.Windows.Threading.Dispatcher dispatcher =
                System.Windows.Application.Current == null
                    ? null : System.Windows.Application.Current.Dispatcher;

            if (dispatcher == null || dispatcher.CheckAccess())
            {
                ApplyBotConfigTabPair(tab, parameters);
            }
            else
            {
                dispatcher.Invoke(new Action(() => ApplyBotConfigTabPair(tab, parameters)));
            }

            return GetBotConfigTabPair(parameters);
        }

        private void ApplyBotConfigTabPair(BotTabPair tab, JsonElement parameters)
        {
            PairConfigReader reader = new PairConfigReader(parameters);

            bool createPair = reader.ReadBool("create_pair") == true;
            int? pairNum = reader.Has("pair_num") ? reader.ReadInt("pair_num", 0) : null;

            PairToTrade pair = null;

            if (createPair)
            {
                int countBefore = tab.Pairs.Count;
                tab.CreatePair();

                if (tab.Pairs.Count != countBefore + 1)
                {
                    throw new InvalidOperationException("create_pair failed: tab did not add a new pair");
                }

                pair = tab.Pairs[tab.Pairs.Count - 1];
            }
            else if (pairNum != null)
            {
                pair = FindBotPairByNum(tab, pairNum.Value);
            }

            string[] prefixes = new string[] { "sec1_", "sec2_" };

            if (pair == null)
            {
                ApplyPairStandardSettings(tab, reader, prefixes);
                return;
            }

            BotTabSimple[] legs = new BotTabSimple[] { pair.Tab1, pair.Tab2 };
            bool[] legChanged = new bool[2];

            for (int leg = 0; leg < 2; leg++)
            {
                ConnectorCandles connector = legs[leg].Connector;

                ServerType? serverType = reader.ReadEnum<ServerType>(prefixes[leg] + "server_type");
                if (serverType != null)
                {
                    connector.ServerType = serverType.Value;
                    legChanged[leg] = true;
                }

                string serverFullName = reader.ReadString(prefixes[leg] + "server_full_name");
                if (serverFullName != null)
                {
                    connector.ServerFullName = serverFullName;
                    legChanged[leg] = true;
                }

                string portfolioName = reader.ReadString(prefixes[leg] + "portfolio_name");
                if (portfolioName != null)
                {
                    connector.PortfolioName = portfolioName;
                    legChanged[leg] = true;
                }

                string securityClass = reader.ReadString(prefixes[leg] + "security_class");
                if (securityClass != null)
                {
                    connector.SecurityClass = securityClass;
                    legChanged[leg] = true;
                }

                string securityName = reader.ReadString(prefixes[leg] + "security_name");
                if (securityName != null)
                {
                    connector.SecurityName = securityName;
                    legChanged[leg] = true;
                }

                TimeFrame? timeFrame = reader.ReadEnum<TimeFrame>(prefixes[leg] + "time_frame");
                if (timeFrame != null)
                {
                    // single write through the connector: it proxies to TimeFrameBuilder and reconnects. Never write the builder directly
                    connector.TimeFrame = timeFrame.Value;
                    connector.TimeFrameBuilder.Save();
                    legChanged[leg] = true;
                }

                CommissionType? commissionType = reader.ReadEnum<CommissionType>(prefixes[leg] + "commission_type");
                if (commissionType != null)
                {
                    legs[leg].CommissionType = commissionType.Value;   // via the leg tab: writes the journal and the connector
                }

                decimal? commissionValue = reader.ReadDecimal(prefixes[leg] + "commission_value", 0, false);
                if (commissionValue != null)
                {
                    legs[leg].CommissionValue = commissionValue.Value;   // via the leg tab: writes the journal and the connector
                }
            }

            AssignPairNumericFields(pair, reader);

            bool? eventsIsOn = reader.ReadBool("events_is_on");
            if (eventsIsOn != null)
            {
                pair.EventsIsOn = eventsIsOn.Value;   // pair-level (F1): engine setter writes both legs and saves the pair
            }

            bool? emulatorIsOn = reader.ReadBool("emulator_is_on");
            if (emulatorIsOn != null)
            {
                pair.EmulatorIsOn = emulatorIsOn.Value;
            }

            pair.Save();

            for (int leg = 0; leg < 2; leg++)
            {
                if (legChanged[leg])
                {
                    legs[leg].Connector.Save();
                    legs[leg].Connector.ReconnectHard();
                }
            }
        }

        /// <summary>
        /// Set without a pair key = tab standard. Numbers/regimes/auto-rebuild are written to the
        /// standard and cascaded to existing pairs; flags cascade through the tab properties
        /// </summary>
        private void ApplyPairStandardSettings(BotTabPair tab, PairConfigReader reader, string[] prefixes)
        {
            bool standardChanged = false;

            PairTraderSecurityTradeRegime? regime1 = reader.ReadEnum<PairTraderSecurityTradeRegime>(prefixes[0] + "trade_regime");
            if (regime1 != null)
            {
                tab.Sec1TradeRegime = regime1.Value;
                standardChanged = true;
            }

            PairTraderSecurityTradeRegime? regime2 = reader.ReadEnum<PairTraderSecurityTradeRegime>(prefixes[1] + "trade_regime");
            if (regime2 != null)
            {
                tab.Sec2TradeRegime = regime2.Value;
                standardChanged = true;
            }

            PairTraderVolumeType? volumeType1 = reader.ReadEnum<PairTraderVolumeType>(prefixes[0] + "volume_type");
            if (volumeType1 != null)
            {
                tab.Sec1VolumeType = volumeType1.Value;
                standardChanged = true;
            }

            PairTraderVolumeType? volumeType2 = reader.ReadEnum<PairTraderVolumeType>(prefixes[1] + "volume_type");
            if (volumeType2 != null)
            {
                tab.Sec2VolumeType = volumeType2.Value;
                standardChanged = true;
            }

            PairTraderSlippageType? slippageType1 = reader.ReadEnum<PairTraderSlippageType>(prefixes[0] + "slippage_type");
            if (slippageType1 != null)
            {
                tab.Sec1SlippageType = slippageType1.Value;
                standardChanged = true;
            }

            PairTraderSlippageType? slippageType2 = reader.ReadEnum<PairTraderSlippageType>(prefixes[1] + "slippage_type");
            if (slippageType2 != null)
            {
                tab.Sec2SlippageType = slippageType2.Value;
                standardChanged = true;
            }

            decimal? slippage1 = reader.ReadDecimal(prefixes[0] + "slippage", 0, false);
            if (slippage1 != null)
            {
                tab.Sec1Slippage = slippage1.Value;
                standardChanged = true;
            }

            decimal? slippage2 = reader.ReadDecimal(prefixes[1] + "slippage", 0, false);
            if (slippage2 != null)
            {
                tab.Sec2Slippage = slippage2.Value;
                standardChanged = true;
            }

            decimal? volume1 = reader.ReadDecimal(prefixes[0] + "volume", 0, true);
            if (volume1 != null)
            {
                tab.Sec1Volume = volume1.Value;
                standardChanged = true;
            }

            decimal? volume2 = reader.ReadDecimal(prefixes[1] + "volume", 0, true);
            if (volume2 != null)
            {
                tab.Sec2Volume = volume2.Value;
                standardChanged = true;
            }

            int? correlationLookBack = reader.ReadInt("correlation_look_back", 2);
            if (correlationLookBack != null)
            {
                tab.CorrelationLookBack = correlationLookBack.Value;
                standardChanged = true;
            }

            int? cointegrationLookBack = reader.ReadInt("cointegration_look_back", 2);
            if (cointegrationLookBack != null)
            {
                tab.CointegrationLookBack = cointegrationLookBack.Value;
                standardChanged = true;
            }

            decimal? cointegrationDeviation = reader.ReadDecimal("cointegration_deviation", 0, true);
            if (cointegrationDeviation != null)
            {
                tab.CointegrationDeviation = cointegrationDeviation.Value;
                standardChanged = true;
            }

            bool? autoRebuildCorrelation = reader.ReadBool("auto_rebuild_correlation");
            if (autoRebuildCorrelation != null)
            {
                tab.AutoRebuildCorrelation = autoRebuildCorrelation.Value;
                standardChanged = true;
            }

            bool? autoRebuildCointegration = reader.ReadBool("auto_rebuild_cointegration");
            if (autoRebuildCointegration != null)
            {
                tab.AutoRebuildCointegration = autoRebuildCointegration.Value;
                standardChanged = true;
            }

            bool? emulatorIsOn = reader.ReadBool("emulator_is_on");
            if (emulatorIsOn != null)
            {
                tab.EmulatorIsOn = emulatorIsOn.Value;   // cascades to both legs of every pair and saves the standard
            }

            bool? eventsIsOn = reader.ReadBool("events_is_on");
            if (eventsIsOn != null)
            {
                tab.EventsIsOn = eventsIsOn.Value;   // false already rejected for Tester by SetBotConfigTabPair
            }

            if (standardChanged)
            {
                tab.ApplySettingsFromStandardToAll();
            }

            tab.SaveStandartSettings();
        }

        private void AssignPairNumericFields(PairToTrade pair, PairConfigReader reader)
        {
            PairTraderSecurityTradeRegime? regime1 = reader.ReadEnum<PairTraderSecurityTradeRegime>("sec1_trade_regime");
            if (regime1 != null)
            {
                pair.Sec1TradeRegime = regime1.Value;
            }

            PairTraderSecurityTradeRegime? regime2 = reader.ReadEnum<PairTraderSecurityTradeRegime>("sec2_trade_regime");
            if (regime2 != null)
            {
                pair.Sec2TradeRegime = regime2.Value;
            }

            PairTraderVolumeType? volumeType1 = reader.ReadEnum<PairTraderVolumeType>("sec1_volume_type");
            if (volumeType1 != null)
            {
                pair.Sec1VolumeType = volumeType1.Value;
            }

            PairTraderVolumeType? volumeType2 = reader.ReadEnum<PairTraderVolumeType>("sec2_volume_type");
            if (volumeType2 != null)
            {
                pair.Sec2VolumeType = volumeType2.Value;
            }

            PairTraderSlippageType? slippageType1 = reader.ReadEnum<PairTraderSlippageType>("sec1_slippage_type");
            if (slippageType1 != null)
            {
                pair.Sec1SlippageType = slippageType1.Value;
            }

            PairTraderSlippageType? slippageType2 = reader.ReadEnum<PairTraderSlippageType>("sec2_slippage_type");
            if (slippageType2 != null)
            {
                pair.Sec2SlippageType = slippageType2.Value;
            }

            decimal? slippage1 = reader.ReadDecimal("sec1_slippage", 0, false);
            if (slippage1 != null)
            {
                pair.Sec1Slippage = slippage1.Value;
            }

            decimal? slippage2 = reader.ReadDecimal("sec2_slippage", 0, false);
            if (slippage2 != null)
            {
                pair.Sec2Slippage = slippage2.Value;
            }

            decimal? volume1 = reader.ReadDecimal("sec1_volume", 0, true);
            if (volume1 != null)
            {
                pair.Sec1Volume = volume1.Value;
            }

            decimal? volume2 = reader.ReadDecimal("sec2_volume", 0, true);
            if (volume2 != null)
            {
                pair.Sec2Volume = volume2.Value;
            }

            int? correlationLookBack = reader.ReadInt("correlation_look_back", 2);
            if (correlationLookBack != null)
            {
                pair.CorrelationLookBack = correlationLookBack.Value;
            }

            int? cointegrationLookBack = reader.ReadInt("cointegration_look_back", 2);
            if (cointegrationLookBack != null)
            {
                pair.CointegrationLookBack = cointegrationLookBack.Value;
            }

            decimal? cointegrationDeviation = reader.ReadDecimal("cointegration_deviation", 0, true);
            if (cointegrationDeviation != null)
            {
                pair.CointegrationDeviation = cointegrationDeviation.Value;
            }

            bool? autoRebuildCorrelation = reader.ReadBool("auto_rebuild_correlation");
            if (autoRebuildCorrelation != null)
            {
                pair.AutoRebuildCorrelation = autoRebuildCorrelation.Value;
            }

            bool? autoRebuildCointegration = reader.ReadBool("auto_rebuild_cointegration");
            if (autoRebuildCointegration != null)
            {
                pair.AutoRebuildCointegration = autoRebuildCointegration.Value;
            }
        }

        /// <summary>
        /// Validation before any write: every provided field must parse and stay in range,
        /// otherwise the call throws and the state is untouched
        /// </summary>
        private void ValidatePairConfigFields(PairConfigReader reader, string[] prefixes)
        {
            for (int leg = 0; leg < 2; leg++)
            {
                reader.ReadEnum<ServerType>(prefixes[leg] + "server_type");
                reader.ReadString(prefixes[leg] + "server_full_name");
                reader.ReadString(prefixes[leg] + "portfolio_name");
                reader.ReadEnum<TimeFrame>(prefixes[leg] + "time_frame");
                reader.ReadEnum<CommissionType>(prefixes[leg] + "commission_type");
                reader.ReadDecimal(prefixes[leg] + "commission_value", 0, false);

                string securityClass = reader.ReadString(prefixes[leg] + "security_class");
                if (securityClass != null && securityClass.Trim().Length == 0)
                {
                    throw new ArgumentException($"{prefixes[leg]}security_class must not be empty");
                }

                string securityName = reader.ReadString(prefixes[leg] + "security_name");
                if (securityName != null && securityName.Trim().Length == 0)
                {
                    throw new ArgumentException($"{prefixes[leg]}security_name must not be empty");
                }

                if (securityClass != null && HasIllegalNameContent(securityClass))
                {
                    throw new ArgumentException($"{prefixes[leg]}security_class must not contain control characters or the '_|_' key separator");
                }

                if (securityName != null && HasIllegalNameContent(securityName))
                {
                    throw new ArgumentException($"{prefixes[leg]}security_name must not contain control characters or the '_|_' key separator");
                }
            }

            reader.ReadEnum<PairTraderSecurityTradeRegime>("sec1_trade_regime");
            reader.ReadEnum<PairTraderSecurityTradeRegime>("sec2_trade_regime");
            reader.ReadEnum<PairTraderVolumeType>("sec1_volume_type");
            reader.ReadEnum<PairTraderVolumeType>("sec2_volume_type");
            reader.ReadEnum<PairTraderSlippageType>("sec1_slippage_type");
            reader.ReadEnum<PairTraderSlippageType>("sec2_slippage_type");
            reader.ReadDecimal("sec1_slippage", 0, false);
            reader.ReadDecimal("sec2_slippage", 0, false);
            reader.ReadDecimal("sec1_volume", 0, true);
            reader.ReadDecimal("sec2_volume", 0, true);
            reader.ReadInt("correlation_look_back", 2);
            reader.ReadInt("cointegration_look_back", 2);
            reader.ReadDecimal("cointegration_deviation", 0, true);
            reader.ReadBool("auto_rebuild_correlation");
            reader.ReadBool("auto_rebuild_cointegration");
            reader.ReadBool("emulator_is_on");
        }

        /// <summary>
        /// security_key and CreatedPairs join names with the "_|_" separator; control characters
        /// break the line-based Engine\*.txt formats. Both must stay out of names and classes
        /// </summary>
        private static bool HasIllegalNameContent(string value)
        {
            if (value.IndexOf("_|_", StringComparison.Ordinal) >= 0)
            {
                return true;
            }

            for (int i = 0; i < value.Length; i++)
            {
                if (char.IsControl(value[i]))
                {
                    return true;
                }
            }

            return false;
        }

        private static object BuildPairConfigNode(PairToTrade pair)
        {
            ConnectorCandles leg1 = pair.Tab1.Connector;
            ConnectorCandles leg2 = pair.Tab2.Connector;

            // leg fields are read from the connector: Security stays null until the tester set is loaded, get must not fail
            return new
            {
                pair_num = pair.PairNum,
                pair_name = pair.Name,
                security_key = leg1.SecurityName + "_|_" + leg2.SecurityName,
                events_is_on = pair.EventsIsOn,
                emulator_is_on = pair.EmulatorIsOn,
                sec1_security_name = leg1.SecurityName,
                sec1_security_class = leg1.SecurityClass,
                sec1_time_frame = leg1.TimeFrame.ToString(),
                sec1_server_type = leg1.ServerType.ToString(),
                sec1_server_full_name = leg1.ServerFullName,
                sec1_portfolio_name = leg1.PortfolioName,
                sec1_commission_type = leg1.CommissionType.ToString(),
                sec1_commission_value = leg1.CommissionValue,
                sec2_security_name = leg2.SecurityName,
                sec2_security_class = leg2.SecurityClass,
                sec2_time_frame = leg2.TimeFrame.ToString(),
                sec2_server_type = leg2.ServerType.ToString(),
                sec2_server_full_name = leg2.ServerFullName,
                sec2_portfolio_name = leg2.PortfolioName,
                sec2_commission_type = leg2.CommissionType.ToString(),
                sec2_commission_value = leg2.CommissionValue,
                sec1_trade_regime = pair.Sec1TradeRegime.ToString(),
                sec2_trade_regime = pair.Sec2TradeRegime.ToString(),
                sec1_volume_type = pair.Sec1VolumeType.ToString(),
                sec2_volume_type = pair.Sec2VolumeType.ToString(),
                sec1_slippage_type = pair.Sec1SlippageType.ToString(),
                sec2_slippage_type = pair.Sec2SlippageType.ToString(),
                sec1_slippage = pair.Sec1Slippage,
                sec2_slippage = pair.Sec2Slippage,
                sec1_volume = pair.Sec1Volume,
                sec2_volume = pair.Sec2Volume,
                correlation_look_back = pair.CorrelationLookBack,
                cointegration_look_back = pair.CointegrationLookBack,
                cointegration_deviation = pair.CointegrationDeviation,
                auto_rebuild_correlation = pair.AutoRebuildCorrelation,
                auto_rebuild_cointegration = pair.AutoRebuildCointegration,
                correlation_last = pair.CorrelationLast,
                cointegration_last = pair.CointegrationLast
            };
        }

        /// <summary>
        /// Dedup for create_pair, mirrors BotTabPair.HaveThisPairInTrade but allows different
        /// security classes on the legs (engine check takes one class for both)
        /// </summary>
        private static bool HavePairConfigDuplicate(BotTabPair tab,
            string sec1, string sec2, string class1, string class2,
            TimeFrame timeFrame1, TimeFrame timeFrame2, ServerType serverType, string serverFullName)
        {
            if (class1 == class2
                && tab.HaveThisPairInTrade(sec1, sec2, class1, timeFrame1, serverType, serverFullName))
            {
                return true;
            }

            for (int i = 0; i < tab.Pairs.Count; i++)
            {
                ConnectorCandles leg1 = tab.Pairs[i].Tab1.Connector;
                ConnectorCandles leg2 = tab.Pairs[i].Tab2.Connector;

                bool sameOrder = sec1 == leg1.SecurityName && sec2 == leg2.SecurityName;
                bool swapped = sec1 == leg2.SecurityName && sec2 == leg1.SecurityName;

                if (!sameOrder && !swapped)
                {
                    continue;
                }

                bool timeFramesMatch =
                    (timeFrame1 == leg1.TimeFrame && timeFrame2 == leg2.TimeFrame)
                    || (timeFrame1 == leg2.TimeFrame && timeFrame2 == leg1.TimeFrame);

                if (!timeFramesMatch
                    || leg1.ServerType != serverType || leg2.ServerType != serverType
                    || !string.Equals(leg1.ServerFullName, serverFullName)
                    || !string.Equals(leg2.ServerFullName, serverFullName))
                {
                    continue;
                }

                bool classesMatch = class1 == null || class2 == null
                    || (class1 == leg1.SecurityClass && class2 == leg2.SecurityClass)
                    || (class1 == leg2.SecurityClass && class2 == leg1.SecurityClass);

                if (classesMatch)
                {
                    return true;
                }
            }

            return false;
        }

        private BotTabPair FindBotTabPair(BotPanel bot, string tabName)
        {
            if (bot.TabsPair == null)
            {
                throw new InvalidOperationException($"Bot '{bot.NameStrategyUniq}' has no Pair tabs");
            }

            for (int i = 0; i < bot.TabsPair.Count; i++)
            {
                if (bot.TabsPair[i].TabName == tabName)
                {
                    return bot.TabsPair[i];
                }
            }

            throw new ArgumentException($"Pair tab '{tabName}' not found in bot '{bot.NameStrategyUniq}'");
        }

        private static PairToTrade FindBotPairByNum(BotTabPair tab, int pairNum)
        {
            for (int i = 0; i < tab.Pairs.Count; i++)
            {
                if (tab.Pairs[i].PairNum == pairNum)
                {
                    return tab.Pairs[i];
                }
            }

            throw new ArgumentException($"Pair {pairNum} not found in tab '{tab.TabName}'");
        }

        /// <summary>
        /// Strict reader of optional set fields: wrong kind, unknown enum name or out-of-range
        /// value throws a named error before any state is touched
        /// </summary>
        private sealed class PairConfigReader
        {
            private readonly JsonElement _parameters;

            public PairConfigReader(JsonElement parameters)
            {
                _parameters = parameters;
            }

            public bool Has(string name)
            {
                return _parameters.TryGetProperty(name, out _);
            }

            public string ReadString(string name)
            {
                if (!_parameters.TryGetProperty(name, out JsonElement element))
                {
                    return null;
                }

                if (element.ValueKind != JsonValueKind.String)
                {
                    throw new ArgumentException($"{name} must be a string");
                }

                return element.GetString();
            }

            public bool? ReadBool(string name)
            {
                if (!_parameters.TryGetProperty(name, out JsonElement element))
                {
                    return null;
                }

                if (element.ValueKind != JsonValueKind.True && element.ValueKind != JsonValueKind.False)
                {
                    throw new ArgumentException($"{name} must be a boolean");
                }

                return element.GetBoolean();
            }

            public decimal? ReadDecimal(string name, decimal minimum, bool exclusive)
            {
                if (!_parameters.TryGetProperty(name, out JsonElement element))
                {
                    return null;
                }

                if (element.ValueKind != JsonValueKind.Number || !element.TryGetDecimal(out decimal value))
                {
                    throw new ArgumentException($"{name} must be a number");
                }

                if (exclusive ? value <= minimum : value < minimum)
                {
                    throw new ArgumentException($"Invalid {name} {value}. {name} must be {(exclusive ? "greater than" : "not less than")} {minimum}");
                }

                return value;
            }

            public int? ReadInt(string name, int minimum)
            {
                if (!_parameters.TryGetProperty(name, out JsonElement element))
                {
                    return null;
                }

                if (element.ValueKind != JsonValueKind.Number || !element.TryGetInt32(out int value))
                {
                    throw new ArgumentException($"{name} must be an integer");
                }

                if (value < minimum)
                {
                    throw new ArgumentException($"Invalid {name} {value}. {name} must be {minimum} or greater");
                }

                return value;
            }

            public T? ReadEnum<T>(string name) where T : struct
            {
                if (!_parameters.TryGetProperty(name, out JsonElement element))
                {
                    return null;
                }

                string text = element.ValueKind == JsonValueKind.String ? element.GetString() : null;

                // "+1" and " 1" parse as enum values (leading sign and whitespace are allowed by Enum.TryParse),
                // so only plain identifier-shaped member names are accepted
                T parsed;
                if (text != null && text.Length > 0 && char.IsLetter(text[0])
                    && text.All(c => char.IsLetterOrDigit(c) || c == '_')
                    && Enum.TryParse<T>(text, true, out parsed)
                    && Enum.IsDefined(typeof(T), parsed))
                {
                    return parsed;
                }

                throw new ArgumentException($"Invalid {name} '{element.GetRawText()}'. Allowed values: "
                    + string.Join(", ", Enum.GetNames(typeof(T))));
            }
        }

        #endregion

        #region Journal settings

        private object GetJournalSettings(JsonElement parameters)
        {
            OsTraderMaster master = GetMasterRequired();

            if (parameters.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Parameters must be an object");
            }

            string botName = ResolveOptionalBotName(master, parameters);

            List<JournalBotSetting> settings = LoadJournalSettings(master, botName);

            return new { robots = settings, count = settings.Count };
        }

        private object SetJournalSettings(JsonElement parameters)
        {
            OsTraderMaster master = GetMasterRequired();

            if (parameters.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Parameters must be an object");
            }

            string botName = ResolveOptionalBotName(master, parameters);

            if (!parameters.TryGetProperty("settings", out JsonElement settingsElement)
                || settingsElement.ValueKind != JsonValueKind.Array)
            {
                throw new ArgumentException("settings array is required");
            }

            List<JournalBotSetting> current = LoadJournalSettings(master, null);
            List<string> updated = new List<string>();

            foreach (JsonElement item in settingsElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                string name = ResolveOptionalBotName(master, item) ?? string.Empty;

                if (string.IsNullOrWhiteSpace(name))
                {
                    continue;
                }

                if (botName != null && name != botName)
                {
                    continue;
                }

                if (!BotWithNameExists(master, name))
                {
                    continue;
                }

                JournalBotSetting setting = current.Find(s => s.BotName == name);

                if (setting == null)
                {
                    setting = new JournalBotSetting
                    {
                        BotName = name,
                        Group = string.Empty,
                        Mult = 100m,
                        IsOn = true
                    };
                    current.Add(setting);
                }

                if (item.TryGetProperty("group", out JsonElement groupElement)
                    && groupElement.ValueKind == JsonValueKind.String)
                {
                    setting.Group = groupElement.GetString() ?? string.Empty;
                }

                if (item.TryGetProperty("mult", out JsonElement multElement)
                    && multElement.ValueKind == JsonValueKind.Number
                    && multElement.TryGetDecimal(out decimal mult))
                {
                    setting.Mult = mult;
                }

                if (item.TryGetProperty("is_on", out JsonElement isOnElement)
                    && (isOnElement.ValueKind == JsonValueKind.True || isOnElement.ValueKind == JsonValueKind.False))
                {
                    setting.IsOn = isOnElement.GetBoolean();
                }

                updated.Add(name);
            }

            SaveJournalSettings(master._startProgram, current);

            return new { updated = updated, updated_count = updated.Count };
        }

        private string ResolveOptionalBotName(OsTraderMaster master, JsonElement parameters)
        {
            if (parameters.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            string resolvedByName = null;
            if (parameters.TryGetProperty("bot_name", out JsonElement botNameElement)
                && botNameElement.ValueKind != JsonValueKind.Null)
            {
                if (botNameElement.ValueKind != JsonValueKind.String)
                {
                    throw new ArgumentException("bot_name must be a string");
                }

                string candidate = botNameElement.GetString() ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(candidate))
                {
                    if (!BotWithNameExists(master, candidate))
                    {
                        throw new ArgumentException($"Robot '{candidate}' not found");
                    }

                    resolvedByName = candidate;
                }
            }

            string resolvedById = null;
            if (parameters.TryGetProperty("bot_id", out JsonElement botIdElement)
                && botIdElement.ValueKind != JsonValueKind.Null)
            {
                if (botIdElement.ValueKind != JsonValueKind.String
                    || !string.IsNullOrWhiteSpace(botIdElement.GetString()))
                {
                    BotPanel bot = FindBot(master, botIdElement);
                    resolvedById = bot.NameStrategyUniq;
                }
            }

            if (resolvedByName != null && resolvedById != null && resolvedByName != resolvedById)
            {
                throw new ArgumentException(
                    $"Conflicting 'bot_name' ('{resolvedByName}') and 'bot_id' ('{resolvedById}') refer to different robots");
            }

            return resolvedByName ?? resolvedById;
        }

        private bool BotWithNameExists(OsTraderMaster master, string name)
        {
            if (master.PanelsArray == null)
            {
                return false;
            }

            for (int i = 0; i < master.PanelsArray.Count; i++)
            {
                if (master.PanelsArray[i].NameStrategyUniq == name)
                {
                    return true;
                }
            }

            return false;
        }

        private List<JournalBotSetting> LoadJournalSettings(OsTraderMaster master, string targetBotName)
        {
            string path = GetJournalSettingsPath(master._startProgram);
            List<JournalBotSetting> settings = new List<JournalBotSetting>();
            HashSet<string> processed = new HashSet<string>();

            if (master.PanelsArray != null)
            {
                for (int i = 0; i < master.PanelsArray.Count; i++)
                {
                    string name = master.PanelsArray[i].NameStrategyUniq;

                    if (targetBotName != null && name != targetBotName)
                    {
                        continue;
                    }

                    settings.Add(new JournalBotSetting
                    {
                        BotName = name,
                        Group = string.Empty,
                        Mult = 100m,
                        IsOn = true
                    });

                    processed.Add(name);
                }
            }

            if (File.Exists(path))
            {
                using (StreamReader reader = new StreamReader(path))
                {
                    while (!reader.EndOfStream)
                    {
                        string line = reader.ReadLine();

                        if (string.IsNullOrWhiteSpace(line))
                        {
                            continue;
                        }

                        string[] parts = line.Split('&');

                        if (parts.Length < 4)
                        {
                            continue;
                        }

                        string botName = parts[0];

                        if (targetBotName != null && botName != targetBotName)
                        {
                            continue;
                        }

                        if (!processed.Contains(botName))
                        {
                            continue;
                        }

                        JournalBotSetting setting = settings.Find(s => s.BotName == botName);

                        if (setting == null)
                        {
                            continue;
                        }

                        setting.Group = parts[1];

                        if (decimal.TryParse(parts[2], NumberStyles.Any, CultureInfo.InvariantCulture, out decimal mult))
                        {
                            setting.Mult = mult;
                        }

                        if (bool.TryParse(parts[3], out bool isOn))
                        {
                            setting.IsOn = isOn;
                        }
                    }
                }
            }

            return settings;
        }

        private void SaveJournalSettings(StartProgram startProgram, List<JournalBotSetting> settings)
        {
            string path = GetJournalSettingsPath(startProgram);
            string directory = Path.GetDirectoryName(path) ?? string.Empty;

            if (!string.IsNullOrWhiteSpace(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            using (StreamWriter writer = new StreamWriter(path, false))
            {
                for (int i = 0; i < settings.Count; i++)
                {
                    JournalBotSetting setting = settings[i];
                    writer.WriteLine($"{setting.BotName}&{setting.Group}&{setting.Mult.ToString(CultureInfo.InvariantCulture)}&{setting.IsOn}");
                }
            }
        }

        private string GetJournalSettingsPath(StartProgram startProgram)
        {
            return Path.Combine("Engine", $"{startProgram}JournalSettings.txt");
        }

        private class JournalBotSetting
        {
            [System.Text.Json.Serialization.JsonPropertyName("bot_name")]
            public string BotName { get; set; } = string.Empty;

            [System.Text.Json.Serialization.JsonPropertyName("group")]
            public string Group { get; set; } = string.Empty;

            [System.Text.Json.Serialization.JsonPropertyName("mult")]
            public decimal Mult { get; set; }

            [System.Text.Json.Serialization.JsonPropertyName("is_on")]
            public bool IsOn { get; set; }
        }

        #endregion

        #region Journal data

        private object GetJournalSummary(JsonElement parameters)
        {
            OsTraderMaster master = GetMasterRequired();
            string botName = ResolveOptionalBotName(master, parameters);

            List<Position> positions = GetPositions(master, botName, PositionSet.ClosedAndOpen);
            List<Position> deals = positions.FindAll(p => p.State != PositionStateType.OpeningFail);

            if (deals != null && deals.Count > 1)
            {
                deals = deals.OrderBy(p => p.TimeOpen).ToList();
            }

            decimal totalProfitAbs = 0;
            decimal totalProfitPercent = 0;
            DateTime periodStart = DateTime.MinValue;
            DateTime periodEnd = DateTime.MinValue;

            if (deals.Count > 0)
            {
                Position[] dealsArray = deals.ToArray();
                totalProfitAbs = PositionStatisticGenerator.GetAllProfitInAbsolute(dealsArray, false);
                totalProfitPercent = PositionStatisticGenerator.GetAllProfitPercent(dealsArray, false);

                periodStart = deals.Min(p => p.TimeOpen);
                periodEnd = deals.Max(p => p.TimeClose);
            }

            return new
            {
                total_profit_abs = totalProfitAbs,
                total_profit_percent = totalProfitPercent,
                period_start = periodStart == DateTime.MinValue ? null : periodStart.ToString("O"),
                period_end = periodEnd == DateTime.MinValue ? null : periodEnd.ToString("O")
            };
        }

        private object GetJournalEquity(JsonElement parameters)
        {
            OsTraderMaster master = GetMasterRequired();
            string botName = ResolveOptionalBotName(master, parameters);

            string chartType = GetOptionalString(parameters, "chart_type") ?? "DepositPercent";

            List<Position> positions = GetPositions(master, botName, PositionSet.ClosedAndOpen);
            List<Position> deals = positions.FindAll(p => p.State != PositionStateType.OpeningFail);
            deals = deals.OrderBy(p => p.TimeOpen).ToList();

            List<object> points = new List<object>();
            decimal cumulative = 0;

            for (int i = 0; i < deals.Count; i++)
            {
                Position pos = deals[i];
                decimal value = GetPositionProfitForChartType(pos, chartType);
                cumulative += value * (pos.MultToJournal / 100);

                DateTime time = pos.State == PositionStateType.Done ? pos.TimeClose : pos.TimeOpen;
                if (time == DateTime.MinValue)
                {
                    time = pos.TimeOpen;
                }

                points.Add(new { time = time.ToString("O"), value = cumulative });
            }

            return new { points = points, count = points.Count };
        }

        private object GetJournalStatistics(JsonElement parameters)
        {
            OsTraderMaster master = GetMasterRequired();
            string botName = ResolveOptionalBotName(master, parameters);

            string side = GetOptionalString(parameters, "side") ?? "All";

            List<Position> positions = GetPositions(master, botName, PositionSet.ClosedAndOpen);
            List<Position> deals = positions.FindAll(p => p.State != PositionStateType.OpeningFail);
            deals = FilterBySide(deals, side);

            if (deals != null && deals.Count > 1)
            {
                deals = deals.OrderBy(p => p.TimeOpen).ToList();
            }

            if (deals.Count == 0)
            {
                return new
                {
                    net_profit = 0m,
                    net_profit_percent = 0m,
                    deals_count = 0,
                    average_holding_time = "",
                    sharpe = 0m,
                    profit_factor = 0m,
                    recovery = 0m,
                    profitable_deals = 0,
                    losing_deals = 0,
                    max_drawdown_percent = 0m,
                    commission = 0m,
                    capital_utilization_percent = 0m
                };
            }

            Position[] dealsArray = deals.ToArray();

            return new
            {
                net_profit = PositionStatisticGenerator.GetAllProfitInAbsolute(dealsArray, false),
                net_profit_percent = Math.Round(PositionStatisticGenerator.GetAllProfitPercent(dealsArray, false), 4),
                deals_count = PositionStatisticGenerator.GetAllDealsCount(dealsArray),
                average_holding_time = PositionStatisticGenerator.GetAverageTimeOnPoses(dealsArray),
                sharpe = Math.Round(PositionStatisticGenerator.GetSharpRatio(dealsArray, 7), 4),
                profit_factor = Math.Round(PositionStatisticGenerator.GetProfitFactor(dealsArray), 4),
                recovery = Math.Round(PositionStatisticGenerator.GetRecovery(dealsArray), 4),
                profitable_deals = PositionStatisticGenerator.GetProfitDeal(dealsArray),
                losing_deals = deals.Count(p => p.State == PositionStateType.Done && !PositionStatisticGenerator.IsServiceDeal(p) && p.ProfitPortfolioAbs < 0),
                max_drawdown_percent = Math.Round(PositionStatisticGenerator.GetMaxDownPercent(dealsArray), 4),
                commission = Math.Round(PositionStatisticGenerator.GetCommissionAmount(dealsArray), 4),
                capital_utilization_percent = Math.Round(PositionStatisticGenerator.GetCapitalUtilizationPercent(dealsArray), 4)
            };
        }

        private object GetJournalDrawdown(JsonElement parameters)
        {
            OsTraderMaster master = GetMasterRequired();
            string botName = ResolveOptionalBotName(master, parameters);

            List<Position> positions = GetPositions(master, botName, PositionSet.ClosedAndOpen);
            List<Position> deals = positions.FindAll(p => p.State != PositionStateType.OpeningFail);
            deals = deals.OrderBy(p => p.TimeOpen).ToList();

            List<object> points = new List<object>();
            decimal cumulative = 0;
            decimal maxEquity = 0;

            for (int i = 0; i < deals.Count; i++)
            {
                Position pos = deals[i];
                cumulative += pos.ProfitPortfolioAbs * (pos.MultToJournal / 100);

                if (cumulative > maxEquity)
                {
                    maxEquity = cumulative;
                }

                decimal absolute = cumulative - maxEquity;
                decimal percent = maxEquity != 0 ? Math.Round((absolute / maxEquity) * 100, 6) : 0;

                DateTime time = pos.State == PositionStateType.Done ? pos.TimeClose : pos.TimeOpen;
                if (time == DateTime.MinValue)
                {
                    time = pos.TimeOpen;
                }

                points.Add(new
                {
                    time = time.ToString("O"),
                    absolute = absolute,
                    percent = percent
                });
            }

            return new { points = points, count = points.Count };
        }

        private object GetJournalVolume(JsonElement parameters)
        {
            OsTraderMaster master = GetMasterRequired();
            string botName = ResolveOptionalBotName(master, parameters);

            List<Position> positions = GetPositions(master, botName, PositionSet.ClosedAndOpen);
            List<Position> deals = positions.FindAll(p => p.State != PositionStateType.OpeningFail);

            if (deals != null && deals.Count > 1)
            {
                deals = deals.OrderBy(p => p.TimeOpen).ToList();
            }

            List<object> points = new List<object>();

            for (int i = 0; i < deals.Count; i++)
            {
                Position pos = deals[i];
                decimal volume = pos.MaxVolume;

                if (volume == 0)
                {
                    volume = pos.OpenVolume;
                }

                if (volume == 0)
                {
                    continue;
                }

                decimal volumeInMoney = volume * pos.EntryPrice;
                decimal leverage = pos.PortfolioValueOnOpenPosition != 0
                    ? Math.Round(volumeInMoney / pos.PortfolioValueOnOpenPosition, 2)
                    : 0;

                points.Add(new
                {
                    security_name = pos.SecurityName ?? string.Empty,
                    time = pos.TimeCreate.ToString("O"),
                    volume = volume,
                    leverage = leverage
                });
            }

            return new { points = points, count = points.Count };
        }

        private object GetJournalOpenPositions(JsonElement parameters)
        {
            OsTraderMaster master = GetMasterRequired();
            string botName = ResolveOptionalBotName(master, parameters);

            int limit = GetOptionalInt(parameters, "limit") ?? int.MaxValue;
            int offset = GetOptionalInt(parameters, "offset") ?? 0;

            List<Position> positions = GetPositions(master, botName, PositionSet.Open);
            positions = positions.OrderByDescending(p => p.TimeOpen).ToList();
            positions = ApplyPagination(positions, limit, offset);

            return new
            {
                positions = positions.Select(p => PositionToDto(p)).ToList(),
                count = positions.Count
            };
        }

        private object GetJournalClosedPositions(JsonElement parameters)
        {
            OsTraderMaster master = GetMasterRequired();
            string botName = ResolveOptionalBotName(master, parameters);

            bool includeFailed = GetOptionalBool(parameters, "include_failed") ?? false;
            int limit = GetOptionalInt(parameters, "limit") ?? int.MaxValue;
            int offset = GetOptionalInt(parameters, "offset") ?? 0;

            List<Position> positions = GetPositions(master, botName, PositionSet.Closed);

            if (!includeFailed)
            {
                positions = positions.FindAll(p => p.State == PositionStateType.Done);
            }

            positions = positions.OrderByDescending(p => p.TimeClose).ToList();
            positions = ApplyPagination(positions, limit, offset);

            return new
            {
                positions = positions.Select(p => PositionToDto(p)).ToList(),
                count = positions.Count
            };
        }

        #endregion

        #region Journal helpers

        private enum PositionSet
        {
            ClosedAndOpen,
            Open,
            Closed
        }

        private List<Position> GetPositions(OsTraderMaster master, string botName, PositionSet set)
        {
            List<Position> result = new List<Position>();

            if (master.PanelsArray == null)
            {
                return result;
            }

            for (int i = 0; i < master.PanelsArray.Count; i++)
            {
                BotPanel bot = master.PanelsArray[i];

                if (botName != null && bot.NameStrategyUniq != botName)
                {
                    continue;
                }

                List<JournalClass> journals = bot.GetJournals();

                if (journals == null)
                {
                    continue;
                }

                for (int j = 0; j < journals.Count; j++)
                {
                    JournalClass journal = journals[j];

                    if (journal == null)
                    {
                        continue;
                    }

                    switch (set)
                    {
                        case PositionSet.Open:
                            result.AddRange(journal.OpenPositions ?? new List<Position>());
                            break;
                        case PositionSet.Closed:
                            result.AddRange(journal.CloseAllPositions ?? new List<Position>());
                            break;
                        default:
                            result.AddRange(journal.AllPosition ?? new List<Position>());
                            break;
                    }
                }
            }

            return result;
        }

        private List<Position> FilterBySide(List<Position> positions, string side)
        {
            if (string.IsNullOrWhiteSpace(side)
                || side.Equals("All", StringComparison.OrdinalIgnoreCase))
            {
                return positions;
            }

            if (side.Equals("Long", StringComparison.OrdinalIgnoreCase))
            {
                return positions.FindAll(p => p.Direction == Side.Buy);
            }

            if (side.Equals("Short", StringComparison.OrdinalIgnoreCase))
            {
                return positions.FindAll(p => p.Direction == Side.Sell);
            }

            throw new ArgumentException($"Unknown side '{side}'. Use All, Long or Short.");
        }

        private decimal GetPositionProfitForChartType(Position pos, string chartType)
        {
            if (chartType.Equals("Percent1Contract", StringComparison.OrdinalIgnoreCase))
            {
                return pos.ProfitOperationPercent;
            }

            if (chartType.Equals("DepositPercent", StringComparison.OrdinalIgnoreCase))
            {
                return pos.ProfitPortfolioPercent;
            }

            return pos.ProfitPortfolioAbs;
        }

        private List<Position> ApplyPagination(List<Position> positions, int limit, int offset)
        {
            if (offset < 0)
            {
                offset = 0;
            }

            if (offset >= positions.Count)
            {
                return new List<Position>();
            }

            if (limit < 0)
            {
                limit = int.MaxValue;
            }

            int take = Math.Min(limit, positions.Count - offset);
            return positions.GetRange(offset, take);
        }

        private object PositionToDto(Position pos)
        {
            string direction = pos.Direction == Side.Buy ? "Long" : (pos.Direction == Side.Sell ? "Short" : "None");

            return new
            {
                number = pos.Number,
                bot_name = pos.NameBot ?? string.Empty,
                security_name = pos.SecurityName ?? string.Empty,
                direction = direction,
                state = pos.State.ToString(),
                open_time = pos.TimeOpen == DateTime.MinValue ? null : pos.TimeOpen.ToString("O"),
                close_time = pos.TimeClose == DateTime.MinValue ? null : pos.TimeClose.ToString("O"),
                entry_price = pos.EntryPrice,
                close_price = pos.ClosePrice,
                volume = pos.MaxVolume,
                open_volume = pos.OpenVolume,
                profit_abs = pos.ProfitPortfolioAbs,
                profit_percent = pos.ProfitPortfolioPercent,
                commission = pos.CommissionTotal()
            };
        }

        private string GetOptionalString(JsonElement parameters, string propertyName)
        {
            if (parameters.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            if (parameters.TryGetProperty(propertyName, out JsonElement element)
                && element.ValueKind == JsonValueKind.String)
            {
                string value = element.GetString() ?? string.Empty;
                return string.IsNullOrWhiteSpace(value) ? null : value;
            }

            return null;
        }

        private int? GetOptionalInt(JsonElement parameters, string propertyName)
        {
            if (parameters.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            if (parameters.TryGetProperty(propertyName, out JsonElement element)
                && element.ValueKind == JsonValueKind.Number
                && element.TryGetInt32(out int value))
            {
                return value;
            }

            return null;
        }

        private bool? GetOptionalBool(JsonElement parameters, string propertyName)
        {
            if (parameters.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            if (parameters.TryGetProperty(propertyName, out JsonElement element)
                && (element.ValueKind == JsonValueKind.True || element.ValueKind == JsonValueKind.False))
            {
                return element.GetBoolean();
            }

            return null;
        }

        #endregion

        private void SendLog(string message, LogMessageType type)
        {
            NewLogMessageEvent?.Invoke(message, type);
        }

        #region Bot log buffer

        private class BotLogEntry
        {
            public string Message;
            public string Type;
        }

        private class BotLogBuffer
        {
            public readonly List<BotLogEntry> Messages = new List<BotLogEntry>();
            public int Cursor;
            public readonly AutoResetEvent Signal = new AutoResetEvent(false);
            public Action<string, LogMessageType> Handler;
        }

        private void AttachBotLog(BotPanel bot)
        {
            if (bot == null)
            {
                return;
            }

            string botName = bot.NameStrategyUniq;

            Action<string, LogMessageType> handler = (message, type) => AppendBotLog(botName, message, type);

            lock (_botLogLocker)
            {
                if (_botLogBuffers.ContainsKey(botName))
                {
                    return;
                }

                BotLogBuffer buffer = new BotLogBuffer { Handler = handler };
                _botLogBuffers[botName] = buffer;

                bot.LogMessageEvent += handler;
            }
        }

        private void DetachBotLog(BotPanel bot)
        {
            if (bot == null)
            {
                return;
            }

            lock (_botLogLocker)
            {
                if (_botLogBuffers.TryGetValue(bot.NameStrategyUniq, out BotLogBuffer buffer))
                {
                    bot.LogMessageEvent -= buffer.Handler;
                    _botLogBuffers.Remove(bot.NameStrategyUniq);
                }
            }
        }

        private void AppendBotLog(string botName, string message, LogMessageType type)
        {
            lock (_botLogLocker)
            {
                if (_botLogBuffers.TryGetValue(botName, out BotLogBuffer buffer))
                {
                    buffer.Messages.Add(new BotLogEntry { Message = message, Type = type.ToString() });
                    buffer.Signal.Set();
                }
            }
        }

        private BotLogBuffer GetOrCreateBuffer(BotPanel bot)
        {
            string botName = bot.NameStrategyUniq;

            lock (_botLogLocker)
            {
                if (_botLogBuffers.TryGetValue(botName, out BotLogBuffer buffer))
                {
                    return buffer;
                }
            }

            AttachBotLog(bot);

            lock (_botLogLocker)
            {
                return _botLogBuffers[botName];
            }
        }

        private object WaitBotMessage(JsonElement parameters)
        {
            OsTraderMaster master = GetMasterRequired();

            if (parameters.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Parameters must be an object");
            }

            if (!parameters.TryGetProperty("bot_id", out JsonElement botIdElement))
            {
                throw new ArgumentException("bot_id is required");
            }

            if (!parameters.TryGetProperty("marker", out JsonElement markerElement)
                || markerElement.ValueKind != JsonValueKind.String
                || string.IsNullOrWhiteSpace(markerElement.GetString()))
            {
                throw new ArgumentException("marker is required and must be a non-empty string");
            }

            string marker = markerElement.GetString();

            int timeoutSeconds = 0;

            if (parameters.TryGetProperty("timeout_seconds", out JsonElement timeoutElement)
                && timeoutElement.ValueKind == JsonValueKind.Number
                && timeoutElement.TryGetInt32(out int timeout))
            {
                timeoutSeconds = Math.Max(0, timeout);
            }

            BotPanel bot = FindBot(master, botIdElement);
            BotLogBuffer buffer = GetOrCreateBuffer(bot);

            DateTime startedAt = DateTime.Now;

            while (true)
            {
                BotLogEntry found = null;
                int elapsed = (int)(DateTime.Now - startedAt).TotalSeconds;

                lock (_botLogLocker)
                {
                    for (int i = buffer.Cursor; i < buffer.Messages.Count; i++)
                    {
                        if (buffer.Messages[i].Message.IndexOf(marker, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            found = buffer.Messages[i];
                            buffer.Cursor = i + 1;
                            break;
                        }
                    }
                }

                if (found != null)
                {
                    return new
                    {
                        found = true,
                        message = found.Message,
                        type = found.Type,
                        elapsed_seconds = elapsed
                    };
                }

                if (timeoutSeconds > 0 && elapsed >= timeoutSeconds)
                {
                    return new
                    {
                        found = false,
                        timed_out = true,
                        elapsed_seconds = elapsed
                    };
                }

                if (timeoutSeconds > 0)
                {
                    buffer.Signal.WaitOne(TimeSpan.FromSeconds(timeoutSeconds - elapsed));
                }
                else
                {
                    buffer.Signal.WaitOne();
                }
            }
        }

        #endregion

        #region Data freshness

        private static double? AgeSeconds(DateTime serverTime, DateTime? eventTime)
        {
            if (serverTime <= DateTime.MinValue || eventTime == null || eventTime <= DateTime.MinValue) return null;
            double age = (serverTime - eventTime.Value).TotalSeconds;
            return age < 0 ? 0 : age;
        }

        private static DataFreshnessVerdict ClassifyFreshness(bool isConnected, bool isNonTradePeriod, bool timeframeBased,
            double timeFrameSeconds, double? tickAgeSeconds, double? candleAgeSeconds, out string reason)
        {
            reason = string.Empty;
            if (!isConnected) return DataFreshnessVerdict.Disconnected;
            if (tickAgeSeconds == null && candleAgeSeconds == null) return DataFreshnessVerdict.NoData;
            double threshold = timeframeBased ? Math.Max(2 * timeFrameSeconds, 30) : 60; // shortcut: порог = 2 пропущенных бара с floor 30с, для не-временных серий фикс. 60с; параметризация при жалобах
            DataFreshnessVerdict verdict = DataFreshnessVerdict.Fresh;
            if (tickAgeSeconds > threshold) { reason = $"no ticks for {tickAgeSeconds.Value:F0}s"; verdict = DataFreshnessVerdict.Stale; }
            else if (timeframeBased && candleAgeSeconds > threshold) { reason = $"last candle not advanced for {candleAgeSeconds.Value:F0}s"; verdict = DataFreshnessVerdict.Stale; }
            if (isNonTradePeriod) reason = reason.Length == 0 ? "non-trade" : reason + "; non-trade";
            return verdict;
        }

        private static Trade LastTradeSafe(List<Trade> trades)
        {
            // живой список AServer: только Count + последний индекс, без foreach/копирования; гонка индекса и null-элемент -> null
            try { return trades == null || trades.Count == 0 ? null : trades[trades.Count - 1]; }
            catch { return null; }
        }

        private static Candle LastCandleSafe(List<Candle> candles)
        {
            try { return candles == null || candles.Count == 0 ? null : candles[candles.Count - 1]; }
            catch { return null; }
        }

        #endregion
    }

    /// <summary>
    /// Verdict of bot_get_data_freshness for one Simple tab.
    /// </summary>
    internal enum DataFreshnessVerdict { Disconnected, NoData, Stale, Fresh }
}
