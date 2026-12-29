/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using OsEngine.Entity;
using OsEngine.Logging;
using OsEngine.Market;
using OsEngine.Market.Servers;
using OsEngine.Market.Servers.Tester;
using OsEngine.Market.FundingLayer;
using OsEngine.Market.FundingLayer.Shared;
using OsEngine.Journal.Internal;
using OsEngine.MCP.Json;
using OsEngine.OsTrader;
using OsEngine.OsTrader.Panels;
using OsEngine.OsTrader.Panels.Tab;
using OsEngine.OsTrader.Panels.Tab.Internal;
using JournalClass = OsEngine.Journal.Journal;

namespace OsEngine.MCP.Modules
{
    /// <summary>
    /// MCP API module for Tester configuration and execution control.
    /// </summary>
    public class TesterApi : IMcpToolProvider
    {
        #region Fields

        private readonly Action<string, object> _publishEvent;
        private TesterServer _subscribedServer;
        private TesterRegime _lastPublishedRegime;
        private DateTime _lastProgressEventTime = DateTime.MinValue;
        private readonly object _subscriptionLocker = new object();
        private readonly object _equityLocker = new object();
        private readonly List<EquityPoint> _equityCurve = new List<EquityPoint>();
        private readonly Dictionary<string, decimal> _lastClosePrices = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        private DateTime _lastEquityDate = DateTime.MinValue;
        private long _equityRunId;

        #endregion

        #region Events

        public event Action<string, LogMessageType> NewLogMessageEvent;

        #endregion

        #region Constructors

        public TesterApi(Action<string, object> publishEvent)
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
                    case "tester_data_get_config":
                        response.Result = GetDataConfig();
                        break;

                    case "tester_data_get_available_sets":
                        response.Result = GetAvailableSets();
                        break;

                    case "tester_get_securities":
                        response.Result = GetTesterSecurities(request.Params);
                        break;

                    case "tester_data_set_config":
                        response.Result = SetDataConfig(request.Params);
                        break;

                    case "tester_execution_get_config":
                        response.Result = GetExecutionConfig();
                        break;

                    case "tester_execution_set_config":
                        response.Result = SetExecutionConfig(request.Params);
                        break;

                    case "tester_portfolio_get_config":
                        response.Result = GetPortfolioConfig();
                        break;

                    case "tester_portfolio_set_config":
                        response.Result = SetPortfolioConfig(request.Params);
                        break;

                    case "tester_charges_get_config":
                        response.Result = GetChargesConfig();
                        break;

                    case "tester_charges_set_config":
                        response.Result = SetChargesConfig(request.Params);
                        break;

                    case "tester_funding_get_config":
                        response.Result = GetFundingConfig();
                        break;

                    case "tester_funding_set_config":
                        response.Result = SetFundingConfig(request.Params);
                        break;

                    case "tester_funding_get_records":
                        response.Result = GetFundingRecords(request.Params);
                        break;

                    case "tester_start":
                        response.Result = StartTesting(request.Params);
                        break;

                    case "tester_pause":
                        response.Result = PauseTesting();
                        break;

                    case "tester_fast_forward":
                        response.Result = FastForwardTesting();
                        break;

                    case "tester_step_forward":
                        response.Result = StepForwardTesting();
                        break;

                    case "tester_stop":
                        response.Result = StopTesting();
                        break;

                    case "tester_get_status":
                        response.Result = GetTesterStatus();
                        break;

                    case "tester_get_report":
                        response.Result = GetReport();
                        break;

                    default:
                        response.Error = new McpJsonRpcError
                        {
                            Code = -32601,
                            Message = $"Method '{request.Method}' not found in tester API"
                        };
                        break;
                }
            }
            catch (ArgumentException error)
            {
                response.Error = new McpJsonRpcError
                {
                    Code = -32602,
                    Message = error.Message
                };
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
            List<McpTool> tools = new List<McpTool>
            {
                new McpTool
                {
                    Name = "tester_data_get_config",
                    Description = "Get tester data configuration",
                    InputSchema = new { type = "object", properties = new { }, required = new string[0] }
                },
                new McpTool
                {
                    Name = "tester_data_get_available_sets",
                    Description = "Get list of available OsData sets for tester",
                    InputSchema = new { type = "object", properties = new { }, required = new string[0] }
                },
                new McpTool
                {
                    Name = "tester_get_securities",
                    Description = "Get securities loaded in the tester server with their specification (lot, price_step, price_step_cost, volume_step, min_trade_amount, decimals, security_type, margins, spec_is_complete)",
                    InputSchema = new { type = "object", properties = new { }, required = new string[0] }
                },
                new McpTool
                {
                    Name = "tester_data_set_config",
                    Description = "Set tester data configuration. Not while testing is running",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            source_type = new { type = "string", description = "Set or Folder" },
                            set_name = new { type = "string" },
                            folder_path = new { type = "string" },
                            type_tester_data = new { type = "string", description = "Candle, TickAllCandleState, TickOnlyReadyCandle, MarketDepthAllCandleState, MarketDepthOnlyReadyCandle" },
                            date_from = new { type = "string", format = "date-time" },
                            date_to = new { type = "string", format = "date-time" },
                            delete_trades_from_memory = new { type = "boolean" }
                        },
                        required = new string[0]
                    }
                },
                new McpTool
                {
                    Name = "tester_execution_get_config",
                    Description = "Get tester order execution configuration",
                    InputSchema = new { type = "object", properties = new { }, required = new string[0] }
                },
                new McpTool
                {
                    Name = "tester_execution_set_config",
                    Description = "Set tester order execution configuration",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            market_slippage_steps = new { type = "integer", minimum = 0 },
                            slippage_to_simple_order = new { type = "integer" },
                            slippage_to_stop_order = new { type = "integer" },
                            order_execution_type = new { type = "string", description = "Limit order execution mode: Touch, Intersection, FiftyFifty" },
                            non_trade_periods = new { type = "array" }
                        },
                        required = new string[0]
                    }
                },
                new McpTool
                {
                    Name = "tester_portfolio_get_config",
                    Description = "Get tester portfolio configuration",
                    InputSchema = new { type = "object", properties = new { }, required = new string[0] }
                },
                new McpTool
                {
                    Name = "tester_portfolio_set_config",
                    Description = "Set tester portfolio configuration",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            start_portfolio = new { type = "number" },
                            portfolio_calculation_enabled = new { type = "boolean" }
                        },
                        required = new string[0]
                    }
                },
                new McpTool
                {
                    Name = "tester_charges_get_config",
                    Description = "Get tester charges configuration (dividends, taxes, margin)",
                    InputSchema = new { type = "object", properties = new { }, required = new string[0] }
                },
                new McpTool
                {
                    Name = "tester_charges_set_config",
                    Description = "Set tester charges configuration (dividends, taxes, margin)",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            dividends_is_on = new { type = "boolean" },
                            taxes_is_on = new { type = "boolean" },
                            margin_regime = new { type = "string", description = "Off, Summ, Percent" }
                        },
                        required = new string[0]
                    }
                },
                new McpTool
                {
                    Name = "tester_funding_get_config",
                    Description = "Get tester funding configuration (MOEX, Bybit, Binance: enable flags and time zones)",
                    InputSchema = new { type = "object", properties = new { }, required = new string[0] }
                },
                new McpTool
                {
                    Name = "tester_funding_set_config",
                    Description = "Set tester funding configuration. All fields are optional",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            moex_is_on = new { type = "boolean" },
                            bybit_is_on = new { type = "boolean" },
                            binance_is_on = new { type = "boolean" },
                            moex_time_zone = new { type = "string", description = "Russian Standard Time or UTC" },
                            bybit_time_zone = new { type = "string", description = "Russian Standard Time or UTC" },
                            binance_time_zone = new { type = "string", description = "Russian Standard Time or UTC" }
                        },
                        required = new string[0]
                    }
                },
                new McpTool
                {
                    Name = "tester_funding_get_records",
                    Description = "Get funding accrual records of the current test run (filters by exchange, security and bot, pagination, total sum by filter)",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            exchange = new { type = "string", description = "MOEX, Bybit or Binance" },
                            security_name = new { type = "string" },
                            bot_name = new { type = "string" },
                            limit = new { type = "integer", description = "1..1000, default 100" },
                            offset = new { type = "integer", description = "default 0" }
                        },
                        required = new string[0]
                    }
                },
                new McpTool
                {
                    Name = "tester_start",
                    Description = "Start tester",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            strict_specs = SpecValidation.Schema,
                            fast_forward = new { type = "boolean", description = "Enable fast forward immediately after start" }
                        },
                        required = new string[0]
                    }
                },
                new McpTool
                {
                    Name = "tester_pause",
                    Description = "Pause tester",
                    InputSchema = new { type = "object", properties = new { }, required = new string[0] }
                },
                new McpTool
                {
                    Name = "tester_fast_forward",
                    Description = "Toggle tester fast forward mode",
                    InputSchema = new { type = "object", properties = new { }, required = new string[0] }
                },
                new McpTool
                {
                    Name = "tester_step_forward",
                    Description = "Execute one step forward (PlusOne)",
                    InputSchema = new { type = "object", properties = new { }, required = new string[0] }
                },
                new McpTool
                {
                    Name = "tester_stop",
                    Description = "Stop tester",
                    InputSchema = new { type = "object", properties = new { }, required = new string[0] }
                },
                new McpTool
                {
                    Name = "tester_get_status",
                    Description = "Get tester status: regime, current time, start/end time, fast forward, data_exhausted (true on any pause at data EOF)",
                    InputSchema = new { type = "object", properties = new { }, required = new string[0] }
                },
                new McpTool
                {
                    Name = "tester_get_report",
                    Description = "Get full test run report: date, robots with parameters and sources, data set, tester settings, overall statistics, per-robot results, positions, cash flows (taxes, margin, dividends, funding), and daily mark-to-market equity_curve",
                    InputSchema = new { type = "object", properties = new { }, required = new string[0] }
                }
            };

            return tools;
        }

        #endregion

        #region Private methods

        private TesterServer GetTesterServer()
        {
            List<IServer> servers = ServerMaster.GetServers();
            if (servers == null)
            {
                return null;
            }

            for (int i = 0; i < servers.Count; i++)
            {
                if (servers[i] is TesterServer testerServer)
                {
                    return testerServer;
                }
            }

            return null;
        }

        private TesterServer GetTesterServerRequired()
        {
            TesterServer server = GetTesterServer();
            if (server == null)
            {
                throw new InvalidOperationException("Tester server is not available. Open tester mode first.");
            }
            return server;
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

        #region Data configuration

        private object GetAvailableSets()
        {
            TesterServer server = GetTesterServerRequired();

            List<string> sets = server.Sets;

            if (sets == null)
            {
                return new List<string>();
            }

            return new List<string>(sets);
        }

        private object GetTesterSecurities(JsonElement parameters)
        {
            TesterServer server = GetTesterServerRequired();

            List<object> securities = new List<object>();
            Dictionary<string, string[]> frames = TesterServer.CandleFrames(server.SecuritiesTester);

            if (server.Securities != null)
            {
                for (int i = 0; i < server.Securities.Count; i++)
                {
                    Security security = server.Securities[i];
                    if (security == null)
                    {
                        continue;
                    }

                    string[] candleTimeFrames;
                    if (security.Name == null || !frames.TryGetValue(security.Name, out candleTimeFrames))
                    {
                        candleTimeFrames = new string[0];
                    }

                    securities.Add(new
                    {
                        name = security.Name,
                        candle_time_frames = candleTimeFrames,
                        class_name = security.NameClass,
                        lot = security.Lot,
                        price_step = security.PriceStep,
                        price_step_cost = security.PriceStepCost,
                        volume_step = security.VolumeStep,
                        min_trade_amount = security.MinTradeAmount,
                        min_notional = security.MinNotional,
                        decimals = security.Decimals,
                        decimals_volume = security.DecimalsVolume,
                        security_type = security.SecurityType.ToString(),
                        margin_buy = security.MarginBuy,
                        margin_sell = security.MarginSell,
                        spec_is_complete = server.HasCompleteSecuritySpecSettings(security.Name)
                    });
                }
            }

            return new { securities = securities, count = securities.Count };
        }

        private object GetDataConfig()
        {
            TesterServer server = GetTesterServerRequired();

            string sourceType = server.SourceDataType.ToString();
            string setName = server.SourceDataType == TesterSourceDataType.Set
                ? GetSetDisplayName(server.ActiveSet)
                : null;
            string folderPath = server.SourceDataType == TesterSourceDataType.Folder
                ? server.PathToFolder
                : null;

            return new
            {
                source_type = sourceType,
                set_name = setName,
                folder_path = folderPath,
                type_tester_data = server.TypeTesterData.ToString(),
                date_from = server.TimeStart.ToString("O"),
                date_to = server.TimeEnd.ToString("O"),
                delete_trades_from_memory = server.RemoveTradesFromMemory
            };
        }

        private object SetDataConfig(JsonElement parameters)
        {
            TesterServer server = GetTesterServerRequired();

            if (parameters.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Parameters must be an object");
            }

            McpConfigPayloadValidator.Validate(parameters, "tester_data_set_config", SendLog);

            // Source enums reject via RequireEnumField(element, name) before the reload window.
            if (parameters.TryGetProperty("source_type", out JsonElement sourceTypeValidateElement))
            {
                RequireEnumField<TesterSourceDataType>(sourceTypeValidateElement, "source_type");
            }

            if (parameters.TryGetProperty("type_tester_data", out JsonElement typeTesterDataValidateElement))
            {
                RequireEnumField<TesterDataType>(typeTesterDataValidateElement, "type_tester_data");
            }

            EnsureNoSourceReconfigurationWhileRunning(parameters, server);

            lock (server.SourceConfigurationLocker)
            {
                // A run can start between the entry gate and the locker: re-check before opening the reload window.
                EnsureNoSourceReconfigurationWhileRunning(parameters, server);

                server.BeginSourceConfiguration();

                try
                {
                    if (parameters.TryGetProperty("source_type", out JsonElement sourceTypeElement)
                        && sourceTypeElement.ValueKind == JsonValueKind.String
                        && TryParseSingleEnumName<TesterSourceDataType>(sourceTypeElement.GetString(), true, out TesterSourceDataType sourceType))
                    {
                        server.SourceDataType = sourceType;
                    }

                    if (parameters.TryGetProperty("set_name", out JsonElement setNameElement)
                        && setNameElement.ValueKind == JsonValueKind.String)
                    {
                        string setName = setNameElement.GetString();
                        if (!string.IsNullOrWhiteSpace(setName))
                        {
                            server.SetNewSet(setName);
                        }
                    }

                    if (parameters.TryGetProperty("folder_path", out JsonElement folderPathElement)
                        && folderPathElement.ValueKind == JsonValueKind.String)
                    {
                        string folderPath = folderPathElement.GetString();
                        if (!string.IsNullOrWhiteSpace(folderPath))
                        {
                            server.SetFolderPath(folderPath);
                        }
                    }

                    if (parameters.TryGetProperty("type_tester_data", out JsonElement typeTesterDataElement)
                        && typeTesterDataElement.ValueKind == JsonValueKind.String
                        && TryParseSingleEnumName<TesterDataType>(typeTesterDataElement.GetString(), true, out TesterDataType typeTesterData))
                    {
                        server.TypeTesterData = typeTesterData;
                    }
                }
                finally
                {
                    server.EndSourceConfiguration();
                }
            }

            // StartTesting publishes Play without taking the locker: re-check right before the date writes
            if (parameters.TryGetProperty("date_from", out _) || parameters.TryGetProperty("date_to", out _))
            {
                EnsureNoSourceReconfigurationWhileRunning(parameters, server);
            }

            bool datesChanged = false;

            DateTime requestedStart = DateTime.MinValue;
            DateTime requestedEnd = DateTime.MinValue;

            if (parameters.TryGetProperty("date_from", out JsonElement dateFromElement)
                && dateFromElement.ValueKind == JsonValueKind.String
                && DateTime.TryParse(dateFromElement.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime dateFrom))
            {
                server.TimeStart = dateFrom;
                requestedStart = dateFrom;
                datesChanged = true;
            }

            if (parameters.TryGetProperty("date_to", out JsonElement dateToElement)
                && dateToElement.ValueKind == JsonValueKind.String
                && DateTime.TryParse(dateToElement.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime dateTo))
            {
                server.TimeEnd = dateTo;
                requestedEnd = dateTo;
                datesChanged = true;
            }

            if (datesChanged)
            {
                // the period from the API is checked against the data, so that file, memory and UI show the same period
                server.NormalizeTestPeriod();
                server.SaveSecurityTestSettings();
                server.NotifyTestPeriodChanged();
                server.RecordTestPeriodRequest(requestedStart, requestedEnd, "MCP params_set");
            }

            if (parameters.TryGetProperty("delete_trades_from_memory", out JsonElement deleteTradesElement)
                && (deleteTradesElement.ValueKind == JsonValueKind.True || deleteTradesElement.ValueKind == JsonValueKind.False))
            {
                server.RemoveTradesFromMemory = deleteTradesElement.GetBoolean();
            }

            return GetDataConfig();
        }

        private static void EnsureNoSourceReconfigurationWhileRunning(JsonElement parameters, TesterServer server)
        {
            // Each gated field ends in the deferred reload that kills a running test (TypeTesterData too).
            if (!parameters.TryGetProperty("source_type", out _)
                && !parameters.TryGetProperty("set_name", out _)
                && !parameters.TryGetProperty("folder_path", out _)
                && !parameters.TryGetProperty("type_tester_data", out _)
                && !parameters.TryGetProperty("date_from", out _)
                && !parameters.TryGetProperty("date_to", out _))
            {
                return;
            }

            if (server.TesterRegime == TesterRegime.Play || server.TesterRegime == TesterRegime.PlusOne)
            {
                throw new InvalidOperationException(
                    "Testing is running. Stop the testing before data source reconfiguration");
            }
        }

        private string GetSetDisplayName(string activeSet)
        {
            if (string.IsNullOrWhiteSpace(activeSet))
            {
                return null;
            }

            const string prefix = @"Set_";
            int index = activeSet.LastIndexOf(prefix);
            if (index >= 0)
            {
                return activeSet.Substring(index + prefix.Length);
            }

            return activeSet;
        }

        #endregion

        #region Execution configuration

        private object GetExecutionConfig()
        {
            TesterServer server = GetTesterServerRequired();

            List<object> periods = new List<object>();
            if (server.NonTradePeriods != null)
            {
                for (int i = 0; i < server.NonTradePeriods.Count; i++)
                {
                    NonTradePeriod period = server.NonTradePeriods[i];
                    periods.Add(new
                    {
                        date_start = period.DateStart.ToString("O"),
                        date_end = period.DateEnd.ToString("O"),
                        is_on = period.IsOn
                    });
                }
            }

            return new
            {
                market_slippage_steps = server.MarketSlippageSteps,
                slippage_to_simple_order = server.SlippageToSimpleOrder,
                slippage_to_stop_order = server.SlippageToStopOrder,
                order_execution_type = server.OrderExecutionType.ToString(),
                non_trade_periods = periods
            };
        }

        private object SetExecutionConfig(JsonElement parameters)
        {
            TesterServer server = GetTesterServerRequired();

            if (parameters.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Parameters must be an object");
            }

            McpConfigPayloadValidator.Validate(parameters, "tester_execution_set_config", SendLog);

            bool hasOrderExecutionType = false;
            OrderExecutionType parsedOrderExecutionType = default(OrderExecutionType);

            int marketSlippageSteps = 0;
            JsonElement marketSlippageElement;
            bool hasMarketSlippage = parameters.TryGetProperty("market_slippage_steps", out marketSlippageElement);
            if (hasMarketSlippage
                && (marketSlippageElement.ValueKind != JsonValueKind.Number
                    || !marketSlippageElement.TryGetInt32(out marketSlippageSteps)
                    || marketSlippageSteps < 0))
            {
                throw new ArgumentException("market_slippage_steps must be a non-negative integer");
            }

            if (parameters.TryGetProperty("order_execution_type", out JsonElement orderExecutionTypeElement)
                && orderExecutionTypeElement.ValueKind != JsonValueKind.Null)
            {
                string rawOrderExecutionType = orderExecutionTypeElement.ValueKind == JsonValueKind.String
                    ? orderExecutionTypeElement.GetString()
                    : null;

                if (!TryParseSingleEnumName<OrderExecutionType>(rawOrderExecutionType, true, out parsedOrderExecutionType))
                {
                    string allowedValues = string.Join(", ", Enum.GetNames(typeof(OrderExecutionType)));
                    throw new ArgumentException($"Invalid order_execution_type '{orderExecutionTypeElement}'. Expected one of: {allowedValues}");
                }

                hasOrderExecutionType = true;
            }

            if (hasMarketSlippage)
            {
                server.MarketSlippageSteps = marketSlippageSteps;
            }

            if (parameters.TryGetProperty("slippage_to_simple_order", out JsonElement slippageSimpleElement)
                && slippageSimpleElement.ValueKind == JsonValueKind.Number
                && slippageSimpleElement.TryGetInt32(out int slippageSimple))
            {
                server.SlippageToSimpleOrder = slippageSimple;
            }

            if (parameters.TryGetProperty("slippage_to_stop_order", out JsonElement slippageStopElement)
                && slippageStopElement.ValueKind == JsonValueKind.Number
                && slippageStopElement.TryGetInt32(out int slippageStop))
            {
                server.SlippageToStopOrder = slippageStop;
            }

            if (hasOrderExecutionType)
            {
                server.OrderExecutionType = parsedOrderExecutionType;
            }

            if (parameters.TryGetProperty("non_trade_periods", out JsonElement nonTradePeriodsElement)
                && nonTradePeriodsElement.ValueKind == JsonValueKind.Array)
            {
                List<NonTradePeriod> periods = new List<NonTradePeriod>();

                foreach (JsonElement periodElement in nonTradePeriodsElement.EnumerateArray())
                {
                    if (periodElement.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }

                    NonTradePeriod period = new NonTradePeriod();

                    if (periodElement.TryGetProperty("date_start", out JsonElement dateStartElement)
                        && dateStartElement.ValueKind == JsonValueKind.String
                        && DateTime.TryParse(dateStartElement.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime dateStart))
                    {
                        period.DateStart = dateStart;
                    }

                    if (periodElement.TryGetProperty("date_end", out JsonElement dateEndElement)
                        && dateEndElement.ValueKind == JsonValueKind.String
                        && DateTime.TryParse(dateEndElement.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime dateEnd))
                    {
                        period.DateEnd = dateEnd;
                    }

                    if (periodElement.TryGetProperty("is_on", out JsonElement isOnElement)
                        && (isOnElement.ValueKind == JsonValueKind.True || isOnElement.ValueKind == JsonValueKind.False))
                    {
                        period.IsOn = isOnElement.GetBoolean();
                    }

                    periods.Add(period);
                }

                server.NonTradePeriods = periods;
                server.SaveNonTradePeriods();
            }

            return GetExecutionConfig();
        }

        #endregion

        #region Run control and status

        // Ceiling for the tester readiness wait in StartTesting; the worker load has a fixed head start.
        private const int ReadyWaitTimeoutSeconds = 60;

        // MCP dispatches every request on its own task; two overlapping starts would call TestingStart twice and reset the running test again.
        private static int _startTestingInFlight;

        private object StartTesting(JsonElement parameters)
        {
            if (System.Threading.Interlocked.CompareExchange(ref _startTestingInFlight, 1, 0) != 0)
            {
                throw new InvalidOperationException("tester_start is already in progress.");
            }

            try
            {
                return StartTestingOnce(parameters);
            }
            finally
            {
                System.Threading.Interlocked.Exchange(ref _startTestingInFlight, 0);
            }
        }

        private object StartTestingOnce(JsonElement parameters)
        {
            // Validate the parameter type before readiness/subscription waits.
            bool strictSpecs = SpecValidation.Enabled(parameters);

            TesterServer server = GetTesterServerRequired();
            EnsureSubscribed(server);

            bool enableFastForward = false;
            if (parameters.ValueKind == JsonValueKind.Object
                && parameters.TryGetProperty("fast_forward", out JsonElement fastForwardElement)
                && (fastForwardElement.ValueKind == JsonValueKind.True || fastForwardElement.ValueKind == JsonValueKind.False))
            {
                enableFastForward = fastForwardElement.GetBoolean();
            }

            // Subscriptions only start once the tester worker has promoted the server and loaded securities.
            // TestingStart answers Message97 while a subscription is younger than five seconds, so the wait covers that settling too.
            DateTime readyDeadline = DateTime.Now.AddSeconds(ReadyWaitTimeoutSeconds);

            while (server.ServerStatus != ServerConnectStatus.Connect
                || server.Securities == null
                || server.Securities.Count == 0
                || server.LastStartSecurityTime.AddSeconds(5) > DateTime.Now)
            {
                if (DateTime.Now >= readyDeadline)
                {
                    throw new InvalidOperationException(
                        $"Tester server is not ready for testing within {ReadyWaitTimeoutSeconds} seconds. Status: {server.ServerStatus}, securities: {server.Securities?.Count ?? 0}, last security start: {server.LastStartSecurityTime:O}.");
                }

                System.Threading.Thread.Sleep(50);
            }
            // Validate only after the readiness gate has populated the securities.
            if (strictSpecs)
            {
                List<string> errors = SpecValidation.Errors(server.Securities, server.GetMissingSpecFields());
                if (errors.Count > 0) throw new InvalidOperationException(string.Join("; ", errors));
            }

            if (!server.TryStartTesting())
            {
                throw new InvalidOperationException("Tester start failed. Check the test period, subscriptions and tester log before retrying.");
            }

            if (enableFastForward && server.TesterRegime == TesterRegime.Play)
            {
                // TestingFastOnOff не срабатывает, пока тестер не получил первый бар
                // (DataIsActive == false). Ждём начала потока данных и только потом включаем fast-forward.
                DateTime deadline = DateTime.Now.AddSeconds(10);

                while (DateTime.Now < deadline && server.DataIsActive == false)
                {
                    System.Threading.Thread.Sleep(200);
                }

                if (server.DataIsActive && server.TestingFastIsActivate == false)
                {
                    server.TestingFastOnOff();
                }
            }

            return GetTesterStatus();
        }

        private object PauseTesting()
        {
            TesterServer server = GetTesterServerRequired();
            EnsureSubscribed(server);

            if (server.TesterRegime == TesterRegime.Play)
            {
                server.TesterRegime = TesterRegime.Pause;
            }

            return GetTesterStatus();
        }

        private object FastForwardTesting()
        {
            TesterServer server = GetTesterServerRequired();
            EnsureSubscribed(server);

            server.TestingFastOnOff();

            return GetTesterStatus();
        }

        private object StepForwardTesting()
        {
            TesterServer server = GetTesterServerRequired();
            EnsureSubscribed(server);

            server.TestingPlusOne();

            return GetTesterStatus();
        }

        private object StopTesting()
        {
            TesterServer server = GetTesterServerRequired();
            EnsureSubscribed(server);

            server.TestingFastIsActivate = false;
            server.TesterRegime = TesterRegime.NotActive;

            return GetTesterStatus();
        }

        private object GetTesterStatus()
        {
            TesterServer server = GetTesterServerRequired();
            EnsureSubscribed(server);

            double progressPercent = CalcProgressPercent(server);

            return new
            {
                regime = server.TesterRegime.ToString(),
                time_now = server.TimeNow.ToString("O"),
                time_start = server.TimeStart.ToString("O"),
                time_end = server.TimeEnd.ToString("O"),
                fast_forward = server.TestingFastIsActivate,
                is_already_started = server.IsAlreadyStarted,
                progress_percent = progressPercent,
                data_exhausted = server.IsDataExhaustedPause
            };
        }

        // One progress formula for the status and the tester.test.progress event,
        // clamped to [0;100]: outside the test period the raw ratio leaves that range
        private static double CalcProgressPercent(TesterServer server)
        {
            if (server.TimeEnd <= server.TimeStart)
            {
                return 0;
            }

            long totalTicks = server.TimeEnd.Ticks - server.TimeStart.Ticks;
            long currentTicks = server.TimeNow.Ticks - server.TimeStart.Ticks;
            double progressPercent = Math.Round((currentTicks * 100.0) / totalTicks, 2);

            if (progressPercent < 0)
            {
                return 0;
            }

            if (progressPercent > 100)
            {
                return 100;
            }

            return progressPercent;
        }

        private void EnsureSubscribed(TesterServer server)
        {
            if (server == null)
            {
                return;
            }

            lock (_subscriptionLocker)
            {
                if (_subscribedServer == server)
                {
                    return;
                }

                if (_subscribedServer != null)
                {
                    _subscribedServer.TestingStartEvent -= Server_TestingStartEvent;
                    _subscribedServer.TestingEndEvent -= Server_TestingEndEvent;
                    _subscribedServer.TestRegimeChangeEvent -= Server_TestRegimeChangeEvent;
                    _subscribedServer.NewCandleIncomeEvent -= Server_NewCandleIncomeEvent;
                }

                _subscribedServer = server;
                _lastPublishedRegime = server.TesterRegime;

                _subscribedServer.TestingStartEvent += Server_TestingStartEvent;
                _subscribedServer.TestingEndEvent += Server_TestingEndEvent;
                _subscribedServer.TestRegimeChangeEvent += Server_TestRegimeChangeEvent;
                _subscribedServer.NewCandleIncomeEvent += Server_NewCandleIncomeEvent;
            }
        }

        private void Server_TestingStartEvent()
        {
            TesterServer server = _subscribedServer;
            _lastPublishedRegime = server?.TesterRegime ?? TesterRegime.NotActive;
            ResetEquityCurve(server);
            PublishEvent("tester.test.started", new { time = server?.TimeNow });
        }

        private void Server_TestingEndEvent()
        {
            TesterServer server = _subscribedServer;
            _lastPublishedRegime = server?.TesterRegime ?? TesterRegime.NotActive;
            if (server != null)
            {
                DateTime endDate;
                long runId;
                lock (_equityLocker)
                {
                    endDate = _lastEquityDate > DateTime.MinValue ? _lastEquityDate : server.TimeNow.Date;
                    runId = _equityRunId;
                }

                RecordEquitySnapshot(server, endDate, runId);
            }
            PublishEvent("tester.test.finished", new { time = server?.TimeNow });
        }

        private void Server_TestRegimeChangeEvent(TesterRegime regime)
        {
            if (_lastPublishedRegime == TesterRegime.Play && regime == TesterRegime.Pause)
            {
                PublishEvent("tester.test.paused", new { regime = regime.ToString(), time = _subscribedServer?.TimeNow });
            }
            else if (_lastPublishedRegime == TesterRegime.Pause && regime == TesterRegime.Play)
            {
                PublishEvent("tester.test.resumed", new { regime = regime.ToString(), time = _subscribedServer?.TimeNow });
            }
            else if ((_lastPublishedRegime == TesterRegime.Play || _lastPublishedRegime == TesterRegime.Pause)
                && regime == TesterRegime.NotActive)
            {
                PublishEvent("tester.test.stopped", new { regime = regime.ToString(), time = _subscribedServer?.TimeNow });
            }

            _lastPublishedRegime = regime;
        }

        private void Server_NewCandleIncomeEvent(CandleSeries series)
        {
            TesterServer server = _subscribedServer;
            if (server == null)
            {
                return;
            }

            if (server.TesterRegime != TesterRegime.Play && server.TesterRegime != TesterRegime.PlusOne)
            {
                return;
            }

            OnCandleForEquityCurve(server, series);

            DateTime now = DateTime.Now;
            if ((now - _lastProgressEventTime).TotalSeconds < 1)
            {
                return;
            }

            _lastProgressEventTime = now;

            double progressPercent = CalcProgressPercent(server);

            PublishEvent("tester.test.progress", new
            {
                time = server.TimeNow,
                progress_percent = progressPercent
            });
        }

        private void PublishEvent(string eventName, object payload)
        {
            try
            {
                _publishEvent?.Invoke(eventName, payload);
            }
            catch
            {
                // ignore event publishing errors
            }
        }

        #endregion

        #region Portfolio configuration

        private object GetPortfolioConfig()
        {
            TesterServer server = GetTesterServerRequired();

            return new
            {
                start_portfolio = server.StartPortfolio,
                portfolio_calculation_enabled = server.ProfitMarketIsOn
            };
        }

        private object SetPortfolioConfig(JsonElement parameters)
        {
            TesterServer server = GetTesterServerRequired();

            if (parameters.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Parameters must be an object");
            }

            McpConfigPayloadValidator.Validate(parameters, "tester_portfolio_set_config", SendLog);

            bool portfolioChanged = false;

            if (parameters.TryGetProperty("start_portfolio", out JsonElement startPortfolioElement)
                && startPortfolioElement.ValueKind == JsonValueKind.Number
                && startPortfolioElement.TryGetDecimal(out decimal startPortfolio))
            {
                server.StartPortfolio = startPortfolio;
                portfolioChanged = true;
            }

            if (parameters.TryGetProperty("portfolio_calculation_enabled", out JsonElement portfolioCalcElement)
                && (portfolioCalcElement.ValueKind == JsonValueKind.True || portfolioCalcElement.ValueKind == JsonValueKind.False))
            {
                server.ProfitMarketIsOn = portfolioCalcElement.GetBoolean();
            }

            if (portfolioChanged)
            {
                server.Save();
            }

            return GetPortfolioConfig();
        }

        #endregion

        #region Charges configuration

        private object GetChargesConfig()
        {
            TesterServer server = GetTesterServerRequired();

            return new
            {
                dividends_is_on = server.DividendsIsOn,
                taxes_is_on = server.TaxesIsOn,
                margin_regime = server.MarginRegime
            };
        }

        private object SetChargesConfig(JsonElement parameters)
        {
            TesterServer server = GetTesterServerRequired();

            if (parameters.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Parameters must be an object");
            }

            McpConfigPayloadValidator.Validate(parameters, "tester_charges_set_config", SendLog);

            if (parameters.TryGetProperty("dividends_is_on", out JsonElement dividendsElement)
                && (dividendsElement.ValueKind == JsonValueKind.True || dividendsElement.ValueKind == JsonValueKind.False))
            {
                server.DividendsIsOn = dividendsElement.GetBoolean();
            }

            if (parameters.TryGetProperty("taxes_is_on", out JsonElement taxesElement)
                && (taxesElement.ValueKind == JsonValueKind.True || taxesElement.ValueKind == JsonValueKind.False))
            {
                server.TaxesIsOn = taxesElement.GetBoolean();
            }

            if (parameters.TryGetProperty("margin_regime", out JsonElement marginElement)
                && marginElement.ValueKind == JsonValueKind.String)
            {
                server.MarginRegime = marginElement.GetString();
            }

            return GetChargesConfig();
        }

        #endregion

        #region Funding

        private object GetFundingConfig()
        {
            TesterServer server = GetTesterServerRequired();

            return new
            {
                moex_is_on = server.FundingMoexIsOn,
                bybit_is_on = server.FundingBybitIsOn,
                binance_is_on = server.FundingBinanceIsOn,
                moex_time_zone = server.FundingMoexTimeZoneId,
                bybit_time_zone = server.FundingBybitTimeZoneId,
                binance_time_zone = server.FundingBinanceTimeZoneId
            };
        }

        private object SetFundingConfig(JsonElement parameters)
        {
            if (parameters.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Parameters must be an object");
            }

            McpConfigPayloadValidator.Validate(parameters, "tester_funding_set_config", SendLog);

            TesterServer server = GetTesterServerRequired();
            bool moexIsOn = server.FundingMoexIsOn;
            bool bybitIsOn = server.FundingBybitIsOn;
            bool binanceIsOn = server.FundingBinanceIsOn;
            string moexTimeZone = server.FundingMoexTimeZoneId;
            string bybitTimeZone = server.FundingBybitTimeZoneId;
            string binanceTimeZone = server.FundingBinanceTimeZoneId;

            if (parameters.TryGetProperty("moex_is_on", out JsonElement moexOn))
            {
                moexIsOn = moexOn.GetBoolean();
            }

            if (parameters.TryGetProperty("bybit_is_on", out JsonElement bybitOn))
            {
                bybitIsOn = bybitOn.GetBoolean();
            }

            if (parameters.TryGetProperty("binance_is_on", out JsonElement binanceOn))
            {
                binanceIsOn = binanceOn.GetBoolean();
            }

            if (parameters.TryGetProperty("moex_time_zone", out JsonElement moexTz))
            {
                moexTimeZone = ValidateFundingTimeZone(moexTz.GetString());
            }

            if (parameters.TryGetProperty("bybit_time_zone", out JsonElement bybitTz))
            {
                bybitTimeZone = ValidateFundingTimeZone(bybitTz.GetString());
            }

            if (parameters.TryGetProperty("binance_time_zone", out JsonElement binanceTz))
            {
                binanceTimeZone = ValidateFundingTimeZone(binanceTz.GetString());
            }

            server.FundingMoexIsOn = moexIsOn;
            server.FundingBybitIsOn = bybitIsOn;
            server.FundingBinanceIsOn = binanceIsOn;
            server.FundingMoexTimeZoneId = moexTimeZone;
            server.FundingBybitTimeZoneId = bybitTimeZone;
            server.FundingBinanceTimeZoneId = binanceTimeZone;

            return GetFundingConfig();
        }

        private object GetFundingRecords(JsonElement parameters)
        {
            TesterServer server = GetTesterServerRequired();

            List<FundingAccrualRecord> all = server.GetFundingRecordsSnapshot();

            FundingExchange exchangeFilter = FundingExchange.None;

            if (parameters.ValueKind == JsonValueKind.Object
                && parameters.TryGetProperty("exchange", out JsonElement exchangeElement))
            {
                if (exchangeElement.ValueKind != JsonValueKind.String)
                {
                    throw new ArgumentException("Parameter 'exchange' must be a string");
                }

                string exchangeValue = exchangeElement.GetString();

                if (string.IsNullOrWhiteSpace(exchangeValue) == false)
                {
                    exchangeFilter = ParseFundingExchange(exchangeValue);

                    if (exchangeFilter == FundingExchange.None)
                    {
                        throw new ArgumentException($"Unknown exchange '{exchangeValue}'. Expected: MOEX, Bybit, Binance");
                    }
                }
            }

            string securityFilter = null;

            if (parameters.ValueKind == JsonValueKind.Object
                && parameters.TryGetProperty("security_name", out JsonElement securityElement)
                && securityElement.ValueKind == JsonValueKind.String)
            {
                securityFilter = FundingSecurityResolver.NormalizeSecurityName(securityElement.GetString());
            }

            string botFilter = null;

            if (parameters.ValueKind == JsonValueKind.Object
                && parameters.TryGetProperty("bot_name", out JsonElement botElement)
                && botElement.ValueKind == JsonValueKind.String)
            {
                botFilter = botElement.GetString();
            }

            int limit = 100;

            if (parameters.ValueKind == JsonValueKind.Object
                && parameters.TryGetProperty("limit", out JsonElement limitElement)
                && limitElement.ValueKind == JsonValueKind.Number
                && limitElement.TryGetInt32(out int limitValue))
            {
                limit = limitValue;
            }

            if (limit < 1)
            {
                limit = 100;
            }

            if (limit > 1000)
            {
                limit = 1000;
            }

            int offset = 0;

            if (parameters.ValueKind == JsonValueKind.Object
                && parameters.TryGetProperty("offset", out JsonElement offsetElement)
                && offsetElement.ValueKind == JsonValueKind.Number
                && offsetElement.TryGetInt32(out int offsetValue))
            {
                offset = offsetValue;
            }

            if (offset < 0)
            {
                offset = 0;
            }

            List<FundingAccrualRecord> filtered = new List<FundingAccrualRecord>();

            for (int i = all.Count - 1; i >= 0; i--)
            {
                FundingAccrualRecord record = all[i];

                if (exchangeFilter != FundingExchange.None && record.Exchange != exchangeFilter)
                {
                    continue;
                }

                if (string.IsNullOrEmpty(securityFilter) == false && record.SecurityName != securityFilter)
                {
                    continue;
                }

                if (string.IsNullOrEmpty(botFilter) == false && record.BotName != botFilter)
                {
                    continue;
                }

                filtered.Add(record);
            }

            decimal sum = 0;

            for (int i = 0; i < filtered.Count; i++)
            {
                sum += filtered[i].Amount;
            }

            List<object> page = new List<object>();
            int end = Math.Min(offset + limit, filtered.Count);

            for (int i = offset; i < end; i++)
            {
                page.Add(ToFundingRecordDto(filtered[i]));
            }

            return new
            {
                filtered_count = filtered.Count,
                filtered_sum = sum,
                currency = filtered.Count > 0 ? filtered[0].Currency : string.Empty,
                offset = offset,
                limit = limit,
                total_pages = filtered.Count == 0 ? 1 : (filtered.Count + limit - 1) / limit,
                records = page
            };
        }

        private static object ToFundingRecordDto(FundingAccrualRecord record)
        {
            return new
            {
                sequence = record.Sequence,
                event_time = record.EventTime.ToString("O"),
                exchange = FundingExchangeName(record.Exchange),
                security_name = record.SecurityName,
                bot_name = record.BotName,
                direction = record.Direction.ToString(),
                volume = record.Volume,
                price = record.Price,
                rate = record.Rate,
                swap_rate = record.SwapRate,
                amount = record.Amount,
                currency = record.Currency
            };
        }

        private static string ValidateFundingTimeZone(string timeZoneId)
        {
            if (timeZoneId == FundingTimeZoneHelper.MskTimeZoneId || timeZoneId == FundingTimeZoneHelper.UtcTimeZoneId)
            {
                return timeZoneId;
            }

            throw new ArgumentException($"Unknown time_zone '{timeZoneId}'. Expected: Russian Standard Time, UTC");
        }

        private static string FundingExchangeName(FundingExchange exchange)
        {
            if (exchange == FundingExchange.Moex)
            {
                return "MOEX";
            }

            if (exchange == FundingExchange.Bybit)
            {
                return "Bybit";
            }

            if (exchange == FundingExchange.Binance)
            {
                return "Binance";
            }

            return "None";
        }

        private static FundingExchange ParseFundingExchange(string value)
        {
            if (string.Equals(value, "MOEX", StringComparison.OrdinalIgnoreCase))
            {
                return FundingExchange.Moex;
            }

            if (string.Equals(value, "Bybit", StringComparison.OrdinalIgnoreCase))
            {
                return FundingExchange.Bybit;
            }

            if (string.Equals(value, "Binance", StringComparison.OrdinalIgnoreCase))
            {
                return FundingExchange.Binance;
            }

            return FundingExchange.None;
        }

        #endregion

        #region Report

        private object GetReport()
        {
            TesterServer server = GetTesterServerRequired();

            List<BotPanel> bots = new List<BotPanel>();
            if (OsTraderMaster.Master != null && OsTraderMaster.Master.PanelsArray != null)
            {
                bots = OsTraderMaster.Master.PanelsArray;
            }

            return new
            {
                date = DateTime.Now.ToString("yyyy-MM-dd"),
                robots = BuildRobots(bots),
                data_set = BuildDataSet(server),
                tester_settings = BuildTesterSettings(server),
                statistics_full = ComputeStats(CollectAllPositions(bots)),
                robot_results = BuildRobotResults(bots),
                positions = BuildPositions(bots),
                cash_flows = BuildCashFlows(server),
                equity_curve = BuildEquityCurve()
            };
        }

        private List<object> BuildRobots(List<BotPanel> bots)
        {
            List<object> result = new List<object>();

            for (int i = 0; i < bots.Count; i++)
            {
                BotPanel bot = bots[i];
                if (bot == null)
                {
                    continue;
                }

                List<object> parameters = new List<object>();
                if (bot.Parameters != null)
                {
                    for (int j = 0; j < bot.Parameters.Count; j++)
                    {
                        parameters.Add(SerializeParameter(bot.Parameters[j]));
                    }
                }

                List<object> sources = new List<object>();

                if (bot.TabsSimple != null)
                {
                    for (int j = 0; j < bot.TabsSimple.Count; j++)
                    {
                        sources.Add(BuildSimpleSource(bot.TabsSimple[j]));
                    }
                }

                if (bot.TabsScreener != null)
                {
                    for (int j = 0; j < bot.TabsScreener.Count; j++)
                    {
                        sources.Add(BuildScreenerSource(bot.TabsScreener[j]));
                    }
                }

                if (bot.TabsPair != null)
                {
                    for (int j = 0; j < bot.TabsPair.Count; j++)
                    {
                        sources.Add(BuildPairSource(bot.TabsPair[j]));
                    }
                }

                result.Add(new
                {
                    name = bot.NameStrategyUniq,
                    parameters = parameters,
                    sources = sources
                });
            }

            return result;
        }

        private object BuildSimpleSource(BotTabSimple tab)
        {
            return new
            {
                security = tab.Security?.Name ?? string.Empty,
                timeframe = tab.TimeFrameBuilder?.TimeFrame.ToString() ?? string.Empty,
                portfolio = tab.Portfolio?.Number ?? string.Empty,
                commission_type = tab.CommissionType.ToString(),
                commission_value = tab.CommissionValue,
                position_support = BuildPositionSupport(tab.ManualPositionSupport)
            };
        }

        private object BuildScreenerSource(BotTabScreener tab)
        {
            List<object> securities = new List<object>();
            if (tab.SecuritiesNames != null)
            {
                for (int i = 0; i < tab.SecuritiesNames.Count; i++)
                {
                    securities.Add(tab.SecuritiesNames[i]?.SecurityName ?? string.Empty);
                }
            }

            return new
            {
                securities = securities,
                timeframe = tab.TimeFrame.ToString(),
                portfolio = tab.PortfolioName,
                commission_type = tab.CommissionType.ToString(),
                commission_value = tab.CommissionValue
            };
        }

        private object BuildPairSource(BotTabPair tab)
        {
            List<string> securities = new List<string>();

            if (tab.Pairs != null)
            {
                for (int i = 0; i < tab.Pairs.Count; i++)
                {
                    string first = tab.Pairs[i]?.Tab1?.Security?.Name ?? string.Empty;
                    string second = tab.Pairs[i]?.Tab2?.Security?.Name ?? string.Empty;
                    securities.Add(first + "/" + second);
                }
            }

            return new { securities = securities };
        }

        private object BuildPositionSupport(BotManualControl support)
        {
            if (support == null)
            {
                return null;
            }

            return new
            {
                stop_is_on = support.StopIsOn,
                profit_is_on = support.ProfitIsOn
            };
        }

        private object BuildDataSet(TesterServer server)
        {
            string setName = server.SourceDataType == TesterSourceDataType.Set
                ? GetSetDisplayName(server.ActiveSet)
                : null;

            List<object> securities = new List<object>();
            if (server.Securities != null)
            {
                for (int i = 0; i < server.Securities.Count; i++)
                {
                    securities.Add(server.Securities[i]?.Name ?? string.Empty);
                }
            }

            return new
            {
                name = setName,
                securities = securities
            };
        }

        private object BuildTesterSettings(TesterServer server)
        {
            return new
            {
                time_start = server.TimeStart.ToString("O"),
                time_end = server.TimeEnd.ToString("O"),
                order_execution_type = server.OrderExecutionType.ToString(),
                market_slippage_steps = server.MarketSlippageSteps,
                slippage_to_simple_order = server.SlippageToSimpleOrder,
                slippage_to_stop_order = server.SlippageToStopOrder,
                margin_trading = server.ProfitMarketIsOn,
                start_portfolio = server.StartPortfolio
            };
        }

        private List<Position> CollectAllPositions(List<BotPanel> bots)
        {
            List<Position> result = new List<Position>();

            for (int i = 0; i < bots.Count; i++)
            {
                List<JournalClass> journals = bots[i].GetJournals();
                if (journals == null)
                {
                    continue;
                }

                for (int j = 0; j < journals.Count; j++)
                {
                    if (journals[j]?.AllPosition != null)
                    {
                        result.AddRange(journals[j].AllPosition);
                    }
                }
            }

            return result;
        }

        private Dictionary<string, object> ComputeStats(List<Position> positions)
        {
            Dictionary<string, object> stats = new Dictionary<string, object>
            {
                ["profit_abs"] = 0m,
                ["profit_percent"] = 0m,
                ["trades"] = 0,
                ["profit_factor"] = 0m,
                ["recovery"] = 0m,
                ["payoff_ratio"] = 0m,
                ["sharpe_ratio"] = 0m,
                ["max_drawdown"] = 0m,
                ["commission"] = 0m,
                ["winning_trades"] = 0,
                ["winning_trades_percent"] = 0m,
                ["average_profit"] = 0m,
                ["average_profit_percent"] = 0m,
                ["average_holding_time"] = null,
                ["capital_utilization_percent"] = 0m
            };

            if (positions != null && positions.Count > 0)
            {
                List<Position> deals = positions.FindAll(p => p.State != PositionStateType.OpeningFail);

                if (deals.Count > 1)
                {
                    deals = deals.OrderBy(p => p.TimeOpen).ToList();
                }

                Position[] dealsArray = deals.ToArray();

                stats["profit_abs"] = PositionStatisticGenerator.GetAllProfitInAbsolute(dealsArray, false);
                stats["profit_percent"] = Math.Round(PositionStatisticGenerator.GetAllProfitPercent(dealsArray, false), 4);
                stats["trades"] = PositionStatisticGenerator.GetAllDealsCount(dealsArray);
                stats["profit_factor"] = Math.Round(PositionStatisticGenerator.GetProfitFactor(dealsArray), 4);
                stats["recovery"] = Math.Round(PositionStatisticGenerator.GetRecovery(dealsArray), 4);
                stats["payoff_ratio"] = Math.Round(PositionStatisticGenerator.GetPayOffRatio(dealsArray), 4);
                stats["sharpe_ratio"] = Math.Round(PositionStatisticGenerator.GetSharpRatio(dealsArray, 7), 4);
                stats["max_drawdown"] = Math.Round(PositionStatisticGenerator.GetMaxDownPercent(dealsArray), 4);
                stats["commission"] = Math.Round(PositionStatisticGenerator.GetCommissionAmount(dealsArray), 4);
                stats["winning_trades"] = PositionStatisticGenerator.GetProfitDeal(dealsArray);
                stats["winning_trades_percent"] = Math.Round(PositionStatisticGenerator.GetProfitDialPercent(dealsArray), 4);
                stats["average_profit"] = Math.Round(PositionStatisticGenerator.GetMiddleProfitInAbsolute(dealsArray), 4);
                stats["average_profit_percent"] = Math.Round(PositionStatisticGenerator.GetMiddleProfitInPercentOneContract(dealsArray), 4);
                stats["average_holding_time"] = PositionStatisticGenerator.GetAverageTimeOnPoses(dealsArray);
                stats["capital_utilization_percent"] = Math.Round(PositionStatisticGenerator.GetCapitalUtilizationPercent(dealsArray), 4);
            }

            return stats;
        }

        private List<object> BuildRobotResults(List<BotPanel> bots)
        {
            List<object> result = new List<object>();

            for (int i = 0; i < bots.Count; i++)
            {
                BotPanel bot = bots[i];

                List<Position> positions = new List<Position>();
                List<JournalClass> journals = bot.GetJournals();
                if (journals != null)
                {
                    for (int j = 0; j < journals.Count; j++)
                    {
                        if (journals[j]?.AllPosition != null)
                        {
                            positions.AddRange(journals[j].AllPosition);
                        }
                    }
                }

                Dictionary<string, object> item = ComputeStats(positions);
                item["robot"] = bot.NameStrategyUniq;
                result.Add(item);
            }

            return result;
        }

        private List<object> BuildPositions(List<BotPanel> bots)
        {
            List<object> result = new List<object>();
            List<Position> positions = CollectAllPositions(bots);

            for (int i = 0; i < positions.Count; i++)
            {
                result.Add(PositionToDto(positions[i]));
            }

            return result;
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
                profit_abs = pos.ProfitPortfolioAbs,
                profit_percent = pos.ProfitPortfolioPercent,
                commission = pos.CommissionTotal()
            };
        }

        private List<object> BuildCashFlows(TesterServer server)
        {
            List<object> result = new List<object>();

            if (server.DividendPayments != null)
            {
                for (int i = 0; i < server.DividendPayments.Count; i++)
                {
                    DividendInfo dividend = server.DividendPayments[i];
                    result.Add(new
                    {
                        type = "dividend",
                        time = dividend.PaymentDate.ToString("O"),
                        bot_name = dividend.BotName,
                        security_name = dividend.SecurityName,
                        volume = dividend.Volume,
                        amount = dividend.Sum
                    });
                }
            }

            if (server.MarginPayments != null)
            {
                for (int i = 0; i < server.MarginPayments.Count; i++)
                {
                    ChargeInfo charge = server.MarginPayments[i];
                    result.Add(new
                    {
                        type = "margin",
                        time = charge.Date.ToString("O"),
                        bot_name = charge.BotName,
                        amount = charge.Sum,
                        comment = charge.Comment
                    });
                }
            }

            if (server.TaxPayments != null)
            {
                for (int i = 0; i < server.TaxPayments.Count; i++)
                {
                    ChargeInfo charge = server.TaxPayments[i];
                    result.Add(new
                    {
                        type = "tax",
                        time = charge.Date.ToString("O"),
                        bot_name = charge.BotName,
                        amount = charge.Sum,
                        comment = charge.Comment
                    });
                }
            }

            List<FundingAccrualRecord> fundingRecords = server.GetFundingRecordsSnapshot();

            if (fundingRecords != null)
            {
                for (int i = 0; i < fundingRecords.Count; i++)
                {
                    FundingAccrualRecord record = fundingRecords[i];
                    result.Add(new
                    {
                        type = "funding",
                        time = record.EventTime.ToString("O"),
                        bot_name = record.BotName,
                        security_name = record.SecurityName,
                        exchange = FundingExchangeName(record.Exchange),
                        direction = record.Direction.ToString(),
                        volume = record.Volume,
                        price = record.Price,
                        rate = record.Rate,
                        amount = record.Amount,
                        currency = record.Currency
                    });
                }
            }

            return result;
        }

        private object SerializeParameter(IIStrategyParameter param)
        {
            string value = null;

            switch (param.Type)
            {
                case StrategyParameterType.Int:
                    value = ((StrategyParameterInt)param).ValueInt.ToString();
                    break;
                case StrategyParameterType.Decimal:
                    value = ((StrategyParameterDecimal)param).ValueDecimal.ToString();
                    break;
                case StrategyParameterType.String:
                    value = ((StrategyParameterString)param).ValueString;
                    break;
                case StrategyParameterType.Bool:
                    value = ((StrategyParameterBool)param).ValueBool.ToString();
                    break;
                case StrategyParameterType.TimeOfDay:
                    value = ((StrategyParameterTimeOfDay)param).Value.ToString();
                    break;
                case StrategyParameterType.CheckBox:
                    value = ((StrategyParameterCheckBox)param).CheckState.ToString();
                    break;
                case StrategyParameterType.DecimalCheckBox:
                    value = ((StrategyParameterDecimalCheckBox)param).ValueDecimal.ToString();
                    break;
                default:
                    value = null;
                    break;
            }

            return new
            {
                name = param.Name,
                type = param.Type.ToString(),
                value = value
            };
        }

        #endregion

        #region Equity curve

        private sealed class EquityPoint
        {
            public string Date;
            public decimal RealizedEquity;
            public decimal UnrealizedPnl;
            public decimal Equity;
            public int OpenPositions;
        }

        private void ResetEquityCurve(TesterServer server)
        {
            long runId;
            DateTime startDate = server != null && server.TimeNow > DateTime.MinValue
                ? server.TimeNow.Date
                : DateTime.MinValue;

            lock (_equityLocker)
            {
                _equityRunId++;
                runId = _equityRunId;
                _equityCurve.Clear();
                _lastClosePrices.Clear();
                _lastEquityDate = startDate;
            }

            if (startDate > DateTime.MinValue)
            {
                RecordEquitySnapshot(server, startDate, runId);
            }
        }

        private static string NormalizeSecurityKey(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return string.Empty;
            }

            if (name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
            {
                return name.Substring(0, name.Length - 4);
            }

            return name;
        }

        private void OnCandleForEquityCurve(TesterServer server, CandleSeries series)
        {
            try
            {
                if (server == null)
                {
                    return;
                }

                DateTime currentDate = server.TimeNow.Date;
                DateTime dateToFlush = DateTime.MinValue;
                long runId;

                // Flush previous day's closing snapshot before overwriting _lastClosePrices with new day's candle.
                lock (_equityLocker)
                {
                    runId = _equityRunId;
                    if (currentDate > DateTime.MinValue
                        && _lastEquityDate > DateTime.MinValue
                        && currentDate > _lastEquityDate)
                    {
                        dateToFlush = _lastEquityDate;
                        _lastEquityDate = currentDate;
                    }
                    else if (currentDate > DateTime.MinValue && _lastEquityDate == DateTime.MinValue)
                    {
                        _lastEquityDate = currentDate;
                    }
                }

                if (dateToFlush > DateTime.MinValue)
                {
                    RecordEquitySnapshot(server, dateToFlush, runId);
                }

                UpdateLastClosePrice(series, runId);
            }
            catch (Exception error)
            {
                SendLog(error.ToString(), LogMessageType.Error);
            }
        }

        private void UpdateLastClosePrice(CandleSeries series, long expectedRunId)
        {
            try
            {
                if (series == null || series.Security == null || string.IsNullOrEmpty(series.Security.Name))
                {
                    return;
                }

                // Use CandlesAll[^1] (O(1)) instead of CandlesOnlyReady, which copies the entire history list.
                List<Candle> candles = series.CandlesAll;
                if (candles == null || candles.Count == 0)
                {
                    return;
                }

                Candle last = candles[candles.Count - 1];
                if (last == null || last.Close <= 0m)
                {
                    return;
                }

                string key = NormalizeSecurityKey(series.Security.Name);
                lock (_equityLocker)
                {
                    if (_equityRunId != expectedRunId)
                    {
                        return;
                    }

                    _lastClosePrices[key] = last.Close;
                }
            }
            catch (Exception error)
            {
                SendLog(error.ToString(), LogMessageType.Error);
            }
        }

        private static List<Position> CollectAllPositionsSafe()
        {
            List<Position> result = new List<Position>();

            if (OsTraderMaster.Master == null || OsTraderMaster.Master.PanelsArray == null)
            {
                return result;
            }

            BotPanel[] botsSnapshot = OsTraderMaster.Master.PanelsArray.ToArray();
            for (int i = 0; i < botsSnapshot.Length; i++)
            {
                BotPanel bot = botsSnapshot[i];
                if (bot == null)
                {
                    continue;
                }

                List<JournalClass> journals = bot.GetJournals();
                if (journals == null)
                {
                    continue;
                }

                JournalClass[] journalsSnapshot = journals.ToArray();
                for (int j = 0; j < journalsSnapshot.Length; j++)
                {
                    List<Position> posList = journalsSnapshot[j]?.AllPosition;
                    if (posList == null)
                    {
                        continue;
                    }

                    Position[] posSnapshot = posList.ToArray();
                    for (int k = 0; k < posSnapshot.Length; k++)
                    {
                        if (posSnapshot[k] != null)
                        {
                            result.Add(posSnapshot[k]);
                        }
                    }
                }
            }

            return result;
        }

        private void RecordEquitySnapshot(TesterServer server, DateTime date, long expectedRunId)
        {
            try
            {
                if (server == null || date <= DateTime.MinValue)
                {
                    return;
                }

                List<Position> allPositions = CollectAllPositionsSafe();
                decimal realizedEquity = ComputeRealizedEquity(server, allPositions);

                Dictionary<string, decimal> priceSnapshot;
                lock (_equityLocker)
                {
                    if (_equityRunId != expectedRunId)
                    {
                        return;
                    }

                    priceSnapshot = new Dictionary<string, decimal>(_lastClosePrices, StringComparer.OrdinalIgnoreCase);
                }

                int openPositions;
                decimal unrealizedPnl = ComputeUnrealizedPnl(server, allPositions, priceSnapshot, out openPositions);
                decimal equity = realizedEquity + unrealizedPnl;
                string dateKey = date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

                lock (_equityLocker)
                {
                    if (_equityRunId != expectedRunId)
                    {
                        return;
                    }

                    int lastIndex = _equityCurve.Count - 1;
                    if (lastIndex >= 0 && string.Equals(_equityCurve[lastIndex].Date, dateKey, StringComparison.Ordinal))
                    {
                        EquityPoint existing = _equityCurve[lastIndex];
                        existing.RealizedEquity = realizedEquity;
                        existing.UnrealizedPnl = unrealizedPnl;
                        existing.Equity = equity;
                        existing.OpenPositions = openPositions;
                        return;
                    }

                    int matchIndex = -1;
                    for (int i = 0; i < _equityCurve.Count; i++)
                    {
                        if (string.Equals(_equityCurve[i].Date, dateKey, StringComparison.Ordinal))
                        {
                            matchIndex = i;
                            break;
                        }
                    }

                    if (matchIndex >= 0)
                    {
                        EquityPoint existing = _equityCurve[matchIndex];
                        existing.RealizedEquity = realizedEquity;
                        existing.UnrealizedPnl = unrealizedPnl;
                        existing.Equity = equity;
                        existing.OpenPositions = openPositions;
                        return;
                    }

                    _equityCurve.Add(new EquityPoint
                    {
                        Date = dateKey,
                        RealizedEquity = realizedEquity,
                        UnrealizedPnl = unrealizedPnl,
                        Equity = equity,
                        OpenPositions = openPositions
                    });
                }
            }
            catch (Exception error)
            {
                SendLog(error.ToString(), LogMessageType.Error);
            }
        }

        private static decimal ComputeRealizedEquity(TesterServer server, List<Position> allPositions)
        {
            if (server.ProfitMarketIsOn && server.Portfolios != null && server.Portfolios.Count > 0 && server.Portfolios[0] != null)
            {
                return server.Portfolios[0].ValueCurrent;
            }

            decimal realized = server.StartPortfolio;
            for (int i = 0; i < allPositions.Count; i++)
            {
                Position pos = allPositions[i];
                if (pos == null)
                {
                    continue;
                }

                if (pos.State == PositionStateType.Done || pos.State == PositionStateType.ClosingSurplus)
                {
                    realized += pos.ProfitPortfolioAbs;
                }
            }

            return realized;
        }

        private static decimal ComputeUnrealizedPnl(
            TesterServer server,
            List<Position> allPositions,
            Dictionary<string, decimal> lastClosePrices,
            out int openPositions)
        {
            openPositions = 0;
            decimal total = 0m;

            for (int i = 0; i < allPositions.Count; i++)
            {
                Position pos = allPositions[i];
                if (pos == null || pos.OpenVolume <= 0m)
                {
                    continue;
                }

                if (pos.State == PositionStateType.Done
                    || pos.State == PositionStateType.OpeningFail
                    || pos.State == PositionStateType.ClosingSurplus
                    || pos.State == PositionStateType.Deleted)
                {
                    continue;
                }

                openPositions++;

                if (pos.EntryPrice <= 0m || string.IsNullOrEmpty(pos.SecurityName))
                {
                    continue;
                }

                decimal sign = pos.Direction == Side.Buy ? 1m : (pos.Direction == Side.Sell ? -1m : 0m);
                if (sign == 0m)
                {
                    continue;
                }

                string key = NormalizeSecurityKey(pos.SecurityName);
                decimal markPrice;
                if (lastClosePrices.TryGetValue(key, out markPrice) == false || markPrice <= 0m)
                {
                    continue;
                }

                decimal lots = pos.Lots > 0m ? pos.Lots : 1m;
                decimal priceStep = pos.PriceStep;
                decimal priceStepCost = pos.PriceStepCost;

                if (priceStep <= 0m || priceStepCost <= 0m)
                {
                    Security sec = server.GetSecurityForName(pos.SecurityName, string.Empty);
                    if (sec != null)
                    {
                        if (pos.Lots <= 0m && sec.Lot > 0m)
                        {
                            lots = sec.Lot;
                        }

                        if (priceStep <= 0m)
                        {
                            priceStep = sec.PriceStep;
                        }

                        if (priceStepCost <= 0m)
                        {
                            priceStepCost = sec.PriceStepCost;
                        }
                    }
                }

                if (priceStep <= 0m || priceStepCost <= 0m)
                {
                    continue;
                }

                decimal multiplier = lots * (priceStepCost / priceStep);
                decimal openPart = (markPrice - pos.EntryPrice) * sign * pos.OpenVolume * multiplier;

                // Include already-closed portion of partially closed positions so equity stays continuous at final close.
                decimal closedVolume = pos.MaxVolume - pos.OpenVolume;
                decimal closedPart = 0m;
                if (closedVolume > 0m && pos.ClosePrice > 0m)
                {
                    closedPart = (pos.ClosePrice - pos.EntryPrice) * sign * closedVolume * multiplier;
                }

                total += openPart + closedPart - pos.CommissionTotal();
            }

            return total;
        }

        private List<object> BuildEquityCurve()
        {
            List<object> result = new List<object>();

            lock (_equityLocker)
            {
                for (int i = 0; i < _equityCurve.Count; i++)
                {
                    EquityPoint point = _equityCurve[i];
                    result.Add(new
                    {
                        date = point.Date,
                        realized_equity = point.RealizedEquity,
                        unrealized_pnl = point.UnrealizedPnl,
                        equity = point.Equity,
                        open_positions = point.OpenPositions
                    });
                }
            }

            return result;
        }

        #endregion

        private void SendLog(string message, LogMessageType type)
        {
            NewLogMessageEvent?.Invoke(message, type);
        }

        #endregion
    }
}
