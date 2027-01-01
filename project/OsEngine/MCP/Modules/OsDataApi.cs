/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using OsEngine.Entity;
using OsEngine.Logging;
using OsEngine.Market;
using OsEngine.Market.Servers;
using OsEngine.MCP.Json;
using OsEngine.OsData;

namespace OsEngine.MCP.Modules
{
    /// <summary>
    /// MCP API module for OsData market data management.
    /// Publishes load-completed events via SSE and will expose data_* tools.
    /// </summary>
    public class OsDataApi : IMcpToolProvider
    {
        #region Fields

        private readonly Action<string, object> _publishEvent;
        private readonly Func<OsDataMaster> _getOsDataMaster;

        #endregion

        #region Events

        public event Action<string, LogMessageType> NewLogMessageEvent;

        #endregion

        #region Constructors

        public OsDataApi(Action<string, object> publishEvent, Func<OsDataMaster> getOsDataMaster)
        {
            _publishEvent = publishEvent;
            _getOsDataMaster = getOsDataMaster;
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
                    case "data_get_sets":
                        response.Result = GetSets();
                        break;

                    case "data_create_set":
                        response.Result = CreateSet(request.Params);
                        break;

                    case "data_delete_set":
                        response.Result = DeleteSet(request.Params);
                        break;

                    case "data_set_settings_get":
                        response.Result = GetSetSettings(request.Params);
                        break;

                    case "data_set_settings_set":
                        response.Result = SetSetSettings(request.Params);
                        break;

                    case "data_set_securities_get":
                        response.Result = GetSetSecurities(request.Params);
                        break;

                    case "data_set_securities_add":
                        response.Result = AddSetSecurities(request.Params);
                        break;

                    case "data_set_securities_remove":
                        response.Result = RemoveSetSecurities(request.Params);
                        break;

                    case "data_set_on":
                        response.Result = SetSetRegime(request.Params, DataSetState.On);
                        break;

                    case "data_set_off":
                        response.Result = SetSetRegime(request.Params, DataSetState.Off);
                        break;

                    case "data_get_set_status":
                        response.Result = GetSetStatus(request.Params);
                        break;

                    case "data_get_security_status":
                        response.Result = GetSecurityStatus(request.Params);
                        break;

                    default:
                        response.Error = new McpJsonRpcError
                        {
                            Code = -32601,
                            Message = $"Method '{request.Method}' is not implemented in OsData module"
                        };
                        break;
                }
            }
            catch (Exception ex)
            {
                SendLog(ex.ToString(), LogMessageType.Error);

                response.Error = new McpJsonRpcError
                {
                    Code = -32603,
                    Message = $"OsData method '{request.Method}' failed: {ex.Message}"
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
                    Name = "data_get_sets",
                    Description = "Get list of existing OsData sets",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new { },
                        required = new string[0]
                    }
                },
                new McpTool
                {
                    Name = "data_create_set",
                    Description = "Create a new OsData set",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            name = new { type = "string", description = "Set name. 'Set_' prefix is added automatically if missing" },
                            source = new { type = "string", description = "Server type name, e.g. Finam, MoexDataServer, Binance" },
                            source_name = new { type = "string", description = "Active server instance name prefix" },
                            timeframes = new
                            {
                                type = "array",
                                items = new { type = "string" },
                                description = "Timeframes to load, e.g. Min5, Hour1, Day. Use 'MarketDepthHistory' for historical market depth (QscalpMarketDepth only)"
                            },
                            date_from = new { type = "string", description = "Load start date in ISO 8601 format" },
                            date_to = new { type = "string", description = "Load end date in ISO 8601 format" },
                            regime = new { type = "string", description = "On or Off. Default Off: loading does not start automatically. Use data_set_on / data_set_off later" }
                        },
                        required = new[] { "name", "source", "source_name", "timeframes", "date_from", "date_to" }
                    }
                },
                new McpTool
                {
                    Name = "data_delete_set",
                    Description = "Delete an OsData set",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            name = new { type = "string", description = "Set name to delete" }
                        },
                        required = new[] { "name" }
                    }
                },
                new McpTool
                {
                    Name = "data_set_settings_get",
                    Description = "Get settings of an OsData set",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            name = new { type = "string", description = "Set name" }
                        },
                        required = new[] { "name" }
                    }
                },
                new McpTool
                {
                    Name = "data_set_settings_set",
                    Description = "Update settings of an OsData set (partial update). Changes apply immediately. Editing the set Settings.txt file on disk while the engine is running has no effect until restart; change settings through this tool or data_set_on / data_set_off",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            name = new { type = "string", description = "Set name" },
                            settings = new
                            {
                                type = "object",
                                properties = new
                                {
                                    regime = new { type = "string", description = "On or Off" },
                                    timeframes = new
                                    {
                                        type = "array",
                                        items = new { type = "string" },
                                        description = "Timeframes to load, e.g. Min5, Hour1, Day. Use 'MarketDepthHistory' for historical market depth (QscalpMarketDepth only)"
                                    },
                                    date_from = new { type = "string", description = "Load start date in ISO 8601 format" },
                                    date_to = new { type = "string", description = "Load end date in ISO 8601 format" },
                                    market_depth_depth = new { type = "integer", description = "Market depth depth" }
                                }
                            }
                        },
                        required = new[] { "name", "settings" }
                    }
                },
                new McpTool
                {
                    Name = "data_set_securities_get",
                    Description = "Get securities of an OsData set",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            name = new { type = "string", description = "Set name" }
                        },
                        required = new[] { "name" }
                    }
                },
                new McpTool
                {
                    Name = "data_set_securities_add",
                    Description = "Add securities to an OsData set",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            name = new { type = "string", description = "Set name" },
                            securities = new
                            {
                                type = "array",
                                items = new
                                {
                                    type = "object",
                                    properties = new
                                    {
                                        name = new { type = "string", description = "Security ticker" },
                                        id = new { type = "string", description = "Security ID (optional, uses name if not set)" },
                                        @class = new { type = "string", description = "Security class (optional)" },
                                        exchange = new { type = "string", description = "Exchange (optional)" }
                                    },
                                    required = new[] { "name" }
                                }
                            }
                        },
                        required = new[] { "name", "securities" }
                    }
                },
                new McpTool
                {
                    Name = "data_set_securities_remove",
                    Description = "Remove securities from an OsData set",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            name = new { type = "string", description = "Set name" },
                            securities = new
                            {
                                type = "array",
                                items = new { type = "string" },
                                description = "List of security names to remove"
                            }
                        },
                        required = new[] { "name", "securities" }
                    }
                },
                new McpTool
                {
                    Name = "data_set_on",
                    Description = "Turn an OsData set on (start loading)",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            name = new { type = "string", description = "Set name" }
                        },
                        required = new[] { "name" }
                    }
                },
                new McpTool
                {
                    Name = "data_set_off",
                    Description = "Turn an OsData set off (stop loading)",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            name = new { type = "string", description = "Set name" }
                        },
                        required = new[] { "name" }
                    }
                },
                new McpTool
                {
                    Name = "data_get_set_status",
                    Description = "Get aggregated status and percent load of an OsData set",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            name = new { type = "string", description = "Set name" }
                        },
                        required = new[] { "name" }
                    }
                },
                new McpTool
                {
                    Name = "data_get_security_status",
                    Description = "Get status of a specific security/timeframe in an OsData set",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            name = new { type = "string", description = "Set name" },
                            security = new { type = "string", description = "Security name" },
                            timeframe = new { type = "string", description = "Timeframe, e.g. Min1 or MarketDepthHistory" }
                        },
                        required = new[] { "name", "security", "timeframe" }
                    }
                }
            };
        }

        #region Private methods

        private object GetSets()
        {
            OsDataMaster master = GetOsDataMaster();

            if (master == null)
            {
                return new McpJsonRpcError
                {
                    Code = -32001,
                    Message = "OsData mode is not open"
                };
            }

            List<object> result = new List<object>();

            try
            {
                if (master.Sets != null)
                {
                    for (int i = 0; i < master.Sets.Count; i++)
                    {
                        OsDataSet set = master.Sets[i];

                        if (set == null ||
                            string.IsNullOrEmpty(set.SetName))
                        {
                            continue;
                        }

                        List<string> securities = new List<string>();

                        if (set.SecuritiesLoad != null)
                        {
                            for (int j = 0; j < set.SecuritiesLoad.Count; j++)
                            {
                                SecurityToLoad security = set.SecuritiesLoad[j];

                                if (security != null &&
                                    !string.IsNullOrEmpty(security.SecName))
                                {
                                    securities.Add(security.SecName);
                                }
                            }
                        }

                        result.Add(new
                        {
                            name = set.SetName,
                            regime = set.BaseSettings.Regime.ToString(),
                            source = set.BaseSettings.Source.ToString(),
                            source_name = set.BaseSettings.SourceName,
                            percent_load = set.PercentLoad(),
                            securities_count = securities.Count,
                            securities = securities
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                SendLog(ex.ToString(), LogMessageType.Error);

                return new McpJsonRpcError
                {
                    Code = -32603,
                    Message = $"Failed to get OsData sets: {ex.Message}"
                };
            }

            return result;
        }

        private object CreateSet(JsonElement parameters)
        {
            OsDataMaster master = GetOsDataMaster();

            if (master == null)
            {
                return new McpJsonRpcError
                {
                    Code = -32001,
                    Message = "OsData mode is not open"
                };
            }

            try
            {
                string name = ParseRequiredString(parameters, "name");
                string sourceName = ParseRequiredString(parameters, "source");
                string serverInstanceName = ParseRequiredString(parameters, "source_name");
                ParsedTimeFrames parsed = ParseTimeFrames(parameters, "timeframes");
                DateTime dateFrom = ParseDateTime(parameters, "date_from");
                DateTime dateTo = ParseDateTime(parameters, "date_to");

                DataSetState regime = DataSetState.Off;

                // Create rejects a malformed regime; data_set_settings_set silently skips a non-string regime.
                if (parameters.TryGetProperty("regime", out JsonElement regimeElement)
                    && regimeElement.ValueKind != JsonValueKind.Null)
                {
                    string regimeRaw = regimeElement.ToString();

                    if (regimeElement.ValueKind != JsonValueKind.String)
                    {
                        throw new ArgumentException($"Parameter 'regime' must be a single DataSetState value, got '{regimeRaw}'");
                    }

                    string regimeStr = regimeElement.GetString();

                    if (!TryParseSingleEnumName<DataSetState>(regimeStr, true, out regime))
                    {
                        string trimmedRegime = (regimeStr ?? string.Empty).Trim();

                        if (trimmedRegime.Length > 0 && (!char.IsLetter(trimmedRegime[0]) || trimmedRegime.Contains(',')))
                        {
                            throw new ArgumentException($"Parameter 'regime' must be a single DataSetState value, got '{regimeStr}'");
                        }

                        throw new ArgumentException($"Unknown regime '{regimeStr}'");
                    }
                }

                // одиночное определённое имя: Enum.TryParse молча сворачивает списки через запятую и числовые строки
                string serverTypeName = sourceName.Trim();

                if (!(char.IsLetter(serverTypeName[0]) || serverTypeName[0] == '_')
                    || serverTypeName.Contains(',')
                    || !Enum.TryParse<ServerType>(serverTypeName, true, out ServerType source)
                    || !Enum.IsDefined(typeof(ServerType), source))
                {
                    return new McpJsonRpcError
                    {
                        Code = -32602,
                        Message = $"Unknown server type '{sourceName}'"
                    };
                }

                IServerPermission permission = ServerMaster.GetServerPermission(source);
                ValidateMarketDepthMode(parsed, permission);

                OsDataSet set = master.CreateSet(name, source, serverInstanceName, parsed.TimeFrames, dateFrom, dateTo);

                bool regimeOn = regime == DataSetState.On;

                if (parsed.MarketDepthHistory || regimeOn)
                {
                    bool marketDepthHistoryOn = parsed.MarketDepthHistory;

                    return master.UpdateSetSettings(set.SetName, s =>
                    {
                        if (marketDepthHistoryOn)
                        {
                            s.TfMarketDepthHistIsOn = true;
                        }

                        if (regimeOn)
                        {
                            s.Regime = DataSetState.On;
                        }
                    })
                        ? BuildCreateSetResult(set)
                        : new McpJsonRpcError
                        {
                            Code = -32603,
                            Message = $"Created set '{set.SetName}' lost before its settings were applied"
                        };
                }

                return BuildCreateSetResult(set);
            }
            catch (ArgumentException ex)
            {
                SendLog(ex.ToString(), LogMessageType.Error);

                return new McpJsonRpcError
                {
                    Code = -32602,
                    Message = ex.Message
                };
            }
            catch (Exception ex)
            {
                SendLog(ex.ToString(), LogMessageType.Error);

                return new McpJsonRpcError
                {
                    Code = -32603,
                    Message = $"Failed to create OsData set: {ex.Message}"
                };
            }
        }

        private object BuildCreateSetResult(OsDataSet set)
        {
            return new
            {
                name = set.SetName,
                regime = set.BaseSettings.Regime.ToString(),
                source = set.BaseSettings.Source.ToString(),
                source_name = set.BaseSettings.SourceName,
                timeframes = ToApiTimeFrames(set.BaseSettings),
                date_from = set.BaseSettings.TimeStart,
                date_to = set.BaseSettings.TimeEnd
            };
        }

        private object DeleteSet(JsonElement parameters)
        {
            OsDataMaster master = GetOsDataMaster();

            if (master == null)
            {
                return new McpJsonRpcError
                {
                    Code = -32001,
                    Message = "OsData mode is not open"
                };
            }

            try
            {
                string name = ParseRequiredString(parameters, "name");
                bool deleted = master.DeleteSet(name);

                if (!deleted)
                {
                    return new McpJsonRpcError
                    {
                        Code = -32602,
                        Message = $"Set '{name}' not found"
                    };
                }

                string setName = name.StartsWith("Set_", StringComparison.InvariantCultureIgnoreCase)
                    ? name
                    : "Set_" + name;

                return new
                {
                    name = setName,
                    deleted = true
                };
            }
            catch (ArgumentException ex)
            {
                SendLog(ex.ToString(), LogMessageType.Error);

                return new McpJsonRpcError
                {
                    Code = -32602,
                    Message = ex.Message
                };
            }
            catch (Exception ex)
            {
                SendLog(ex.ToString(), LogMessageType.Error);

                return new McpJsonRpcError
                {
                    Code = -32603,
                    Message = $"Failed to delete OsData set: {ex.Message}"
                };
            }
        }

        private object GetSetSettings(JsonElement parameters)
        {
            OsDataMaster master = GetOsDataMaster();

            if (master == null)
            {
                return new McpJsonRpcError
                {
                    Code = -32001,
                    Message = "OsData mode is not open"
                };
            }

            try
            {
                string name = ParseRequiredString(parameters, "name");
                OsDataSet set = master.GetSet(name);

                if (set == null)
                {
                    return new McpJsonRpcError
                    {
                        Code = -32602,
                        Message = $"Set '{name}' not found"
                    };
                }

                return new
                {
                    name = set.SetName,
                    regime = set.BaseSettings.Regime.ToString(),
                    source = set.BaseSettings.Source.ToString(),
                    source_name = set.BaseSettings.SourceName,
                    timeframes = ToApiTimeFrames(set.BaseSettings),
                    date_from = set.BaseSettings.TimeStart,
                    date_to = set.BaseSettings.TimeEnd,
                    market_depth_depth = set.BaseSettings.MarketDepthDepth
                };
            }
            catch (ArgumentException ex)
            {
                SendLog(ex.ToString(), LogMessageType.Error);

                return new McpJsonRpcError
                {
                    Code = -32602,
                    Message = ex.Message
                };
            }
            catch (Exception ex)
            {
                SendLog(ex.ToString(), LogMessageType.Error);

                return new McpJsonRpcError
                {
                    Code = -32603,
                    Message = $"Failed to get OsData set settings: {ex.Message}"
                };
            }
        }

        private object SetSetSettings(JsonElement parameters)
        {
            OsDataMaster master = GetOsDataMaster();

            if (master == null)
            {
                return new McpJsonRpcError
                {
                    Code = -32001,
                    Message = "OsData mode is not open"
                };
            }

            try
            {
                string name = ParseRequiredString(parameters, "name");

                if (parameters.ValueKind != JsonValueKind.Object
                    || !parameters.TryGetProperty("settings", out JsonElement settingsElement)
                    || settingsElement.ValueKind != JsonValueKind.Object)
                {
                    return new McpJsonRpcError
                    {
                        Code = -32602,
                        Message = "Parameter 'settings' is required and must be an object"
                    };
                }

                OsDataSet set = master.GetSet(name);

                if (set == null)
                {
                    return new McpJsonRpcError
                    {
                        Code = -32602,
                        Message = $"Set '{name}' not found"
                    };
                }

                IServerPermission permission = ServerMaster.GetServerPermission(set.BaseSettings.Source);

                bool updated = master.UpdateSetSettings(name, settings =>
                {
                    if (settingsElement.TryGetProperty("regime", out JsonElement regimeElement)
                        && regimeElement.ValueKind == JsonValueKind.String)
                    {
                        string regimeStr = regimeElement.GetString();

                        if (!TryParseSingleEnumName<DataSetState>(regimeStr, true, out DataSetState regime))
                        {
                            // bug-0679 R4: число или список через запятую — новый различимый текст, неизвестное имя — старый
                            string trimmedRegime = (regimeStr ?? string.Empty).Trim();

                            if (trimmedRegime.Length > 0 && (!char.IsLetter(trimmedRegime[0]) || trimmedRegime.Contains(',')))
                            {
                                throw new ArgumentException($"Parameter 'regime' must be a single DataSetState value, got '{regimeStr}'");
                            }

                            throw new ArgumentException($"Unknown regime '{regimeStr}'");
                        }

                        settings.Regime = regime;
                    }

                    if (settingsElement.TryGetProperty("timeframes", out JsonElement timeframesElement))
                    {
                        ParsedTimeFrames parsed = ParseTimeFrames(timeframesElement);

                        for (int i = 0; i < parsed.TimeFrames.Count; i++)
                        {
                            if (permission != null &&
                                !OsDataMaster.IsTimeFrameSupportedByServer(parsed.TimeFrames[i], permission))
                            {
                                throw new ArgumentException($"Timeframe '{parsed.TimeFrames[i]}' is not supported by server '{settings.Source}'");
                            }
                        }

                        ValidateMarketDepthMode(parsed, permission);

                        OsDataMaster.ResetAllTimeFrameFlags(settings);

                        for (int i = 0; i < parsed.TimeFrames.Count; i++)
                        {
                            OsDataMaster.SetTimeFrameFlag(settings, parsed.TimeFrames[i], true);
                        }

                        settings.TfMarketDepthHistIsOn = parsed.MarketDepthHistory;
                    }

                    if (settingsElement.TryGetProperty("date_from", out JsonElement dateFromElement)
                        && dateFromElement.ValueKind == JsonValueKind.String)
                    {
                        settings.TimeStart = ParseDateTime(dateFromElement);
                    }

                    if (settingsElement.TryGetProperty("date_to", out JsonElement dateToElement)
                        && dateToElement.ValueKind == JsonValueKind.String)
                    {
                        settings.TimeEnd = ParseDateTime(dateToElement);
                    }

                    if (settingsElement.TryGetProperty("market_depth_depth", out JsonElement depthElement)
                        && depthElement.ValueKind == JsonValueKind.Number)
                    {
                        settings.MarketDepthDepth = depthElement.GetInt32();
                    }

                    if (settings.TimeStart > settings.TimeEnd)
                    {
                        throw new ArgumentException("Date from must be less than or equal to date to");
                    }
                });

                if (!updated)
                {
                    return new McpJsonRpcError
                    {
                        Code = -32602,
                        Message = $"Set '{name}' not found"
                    };
                }

                return new
                {
                    name = set.SetName,
                    updated = true
                };
            }
            catch (ArgumentException ex)
            {
                SendLog(ex.ToString(), LogMessageType.Error);

                return new McpJsonRpcError
                {
                    Code = -32602,
                    Message = ex.Message
                };
            }
            catch (Exception ex)
            {
                SendLog(ex.ToString(), LogMessageType.Error);

                return new McpJsonRpcError
                {
                    Code = -32603,
                    Message = $"Failed to update OsData set settings: {ex.Message}"
                };
            }
        }

        private object GetSetSecurities(JsonElement parameters)
        {
            OsDataMaster master = GetOsDataMaster();

            if (master == null)
            {
                return new McpJsonRpcError
                {
                    Code = -32001,
                    Message = "OsData mode is not open"
                };
            }

            try
            {
                string name = ParseRequiredString(parameters, "name");
                OsDataSet set = master.GetSet(name);

                if (set == null)
                {
                    return new McpJsonRpcError
                    {
                        Code = -32602,
                        Message = $"Set '{name}' not found"
                    };
                }

                List<object> result = new List<object>();

                if (set.SecuritiesLoad != null)
                {
                    for (int i = 0; i < set.SecuritiesLoad.Count; i++)
                    {
                        SecurityToLoad security = set.SecuritiesLoad[i];

                        if (security == null)
                        {
                            continue;
                        }

                        result.Add(new
                        {
                            name = security.SecName,
                            id = security.SecId,
                            @class = security.SecClass,
                            exchange = security.SecExchange,
                            price_step = security.PriceStep,
                            volume_step = security.VolumeStep
                        });
                    }
                }

                return result;
            }
            catch (ArgumentException ex)
            {
                SendLog(ex.ToString(), LogMessageType.Error);

                return new McpJsonRpcError
                {
                    Code = -32602,
                    Message = ex.Message
                };
            }
            catch (Exception ex)
            {
                SendLog(ex.ToString(), LogMessageType.Error);

                return new McpJsonRpcError
                {
                    Code = -32603,
                    Message = $"Failed to get set securities: {ex.Message}"
                };
            }
        }

        private object AddSetSecurities(JsonElement parameters)
        {
            OsDataMaster master = GetOsDataMaster();

            if (master == null)
            {
                SendLog("OsData data_set_securities_add rejected: OsData mode is not open.", LogMessageType.Error);

                return new McpJsonRpcError
                {
                    Code = -32001,
                    Message = "OsData mode is not open"
                };
            }

            try
            {
                string name = ParseRequiredString(parameters, "name");
                OsDataSet set = master.GetSet(name);

                if (set == null)
                {
                    SendLog($"data_set_securities_add rejected: set '{name}' not found.", LogMessageType.Error);

                    return new McpJsonRpcError
                    {
                        Code = -32602,
                        Message = $"Set '{name}' not found"
                    };
                }

                List<SecurityInput> inputs = ParseSecurityInputList(parameters);

                if (inputs.Count == 0)
                {
                    SendLog($"data_set_securities_add rejected: set '{name}' input securities array is empty.", LogMessageType.Error);

                    return new McpJsonRpcError
                    {
                        Code = -32602,
                        Message = "Parameter 'securities' must contain at least one security"
                    };
                }

                IServer server = set.GetSourceServer();

                if (server == null)
                {
                    SendLog($"data_set_securities_add rejected: set '{set.SetName}' source server '{set.BaseSettings.Source}' not found (requested {inputs.Count} securities).", LogMessageType.Error);

                    return new McpJsonRpcError
                    {
                        Code = -32603,
                        Message = $"Source server for set '{set.SetName}' not found"
                    };
                }

                // -32603 stays for client compatibility: retry guidance is carried by the message text.
                if (server.Securities == null)
                {
                    SendLog($"data_set_securities_add rejected: set '{set.SetName}' server '{server.ServerType}' securities list is null, not initialized (requested {inputs.Count} securities).", LogMessageType.Error);

                    return new McpJsonRpcError
                    {
                        Code = -32603,
                        Message = $"Source server '{server.ServerType}' securities list is not initialized; retry after the server finishes starting"
                    };
                }

                if (server.Securities.Count == 0)
                {
                    SendLog($"data_set_securities_add rejected: set '{set.SetName}' server '{server.ServerType}' securities list is empty, possibly still loading (requested {inputs.Count} securities).", LogMessageType.Error);

                    return new McpJsonRpcError
                    {
                        Code = -32603,
                        Message = $"Source server '{server.ServerType}' securities list is empty, possibly still loading; retry after securities download"
                    };
                }

                List<Security> securitiesToAdd = new List<Security>();

                for (int i = 0; i < inputs.Count; i++)
                {
                    SecurityInput input = inputs[i];
                    Security match = FindSecurityMatch(server.Securities, input);

                    if (match == null)
                    {
                        SendLog($"data_set_securities_add rejected: set '{set.SetName}' security '{input.Name}' not found on server '{server.ServerType}' (requested {inputs.Count} securities).", LogMessageType.Error);

                        return new McpJsonRpcError
                        {
                            Code = -32602,
                            Message = $"Security '{input.Name}' not found on server '{server.ServerType}'"
                        };
                    }

                    securitiesToAdd.Add(match);
                }

                int addedCount = set.AddSecurities(securitiesToAdd);

                return new
                {
                    name = set.SetName,
                    added_count = addedCount
                };
            }
            catch (ArgumentException ex)
            {
                SendLog(ex.ToString(), LogMessageType.Error);

                return new McpJsonRpcError
                {
                    Code = -32602,
                    Message = ex.Message
                };
            }
            catch (Exception ex)
            {
                SendLog(ex.ToString(), LogMessageType.Error);

                return new McpJsonRpcError
                {
                    Code = -32603,
                    Message = $"Failed to add set securities: {ex.Message}"
                };
            }
        }

        private object RemoveSetSecurities(JsonElement parameters)
        {
            OsDataMaster master = GetOsDataMaster();

            if (master == null)
            {
                return new McpJsonRpcError
                {
                    Code = -32001,
                    Message = "OsData mode is not open"
                };
            }

            try
            {
                string name = ParseRequiredString(parameters, "name");
                OsDataSet set = master.GetSet(name);

                if (set == null)
                {
                    return new McpJsonRpcError
                    {
                        Code = -32602,
                        Message = $"Set '{name}' not found"
                    };
                }

                if (parameters.ValueKind != JsonValueKind.Object
                    || !parameters.TryGetProperty("securities", out JsonElement securitiesElement)
                    || securitiesElement.ValueKind != JsonValueKind.Array)
                {
                    return new McpJsonRpcError
                    {
                        Code = -32602,
                        Message = "Parameter 'securities' is required and must be an array of strings"
                    };
                }

                List<string> names = new List<string>();

                foreach (JsonElement item in securitiesElement.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.String)
                    {
                        throw new ArgumentException("Securities to remove must contain only strings");
                    }

                    names.Add(item.GetString());
                }

                int removedCount = set.RemoveSecurities(names);

                return new
                {
                    name = set.SetName,
                    removed_count = removedCount
                };
            }
            catch (ArgumentException ex)
            {
                SendLog(ex.ToString(), LogMessageType.Error);

                return new McpJsonRpcError
                {
                    Code = -32602,
                    Message = ex.Message
                };
            }
            catch (Exception ex)
            {
                SendLog(ex.ToString(), LogMessageType.Error);

                return new McpJsonRpcError
                {
                    Code = -32603,
                    Message = $"Failed to remove set securities: {ex.Message}"
                };
            }
        }

        private List<SecurityInput> ParseSecurityInputList(JsonElement parameters)
        {
            if (parameters.ValueKind != JsonValueKind.Object
                || !parameters.TryGetProperty("securities", out JsonElement securitiesElement)
                || securitiesElement.ValueKind != JsonValueKind.Array)
            {
                throw new ArgumentException("Parameter 'securities' is required and must be an array of objects");
            }

            List<SecurityInput> result = new List<SecurityInput>();

            foreach (JsonElement item in securitiesElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                {
                    throw new ArgumentException("Securities must contain only objects");
                }

                if (!item.TryGetProperty("name", out JsonElement nameElement)
                    || nameElement.ValueKind != JsonValueKind.String)
                {
                    throw new ArgumentException("Each security must have a 'name' string");
                }

                SecurityInput input = new SecurityInput
                {
                    Name = nameElement.GetString()
                };

                if (item.TryGetProperty("id", out JsonElement idElement)
                    && idElement.ValueKind == JsonValueKind.String)
                {
                    input.Id = idElement.GetString();
                }

                if (item.TryGetProperty("class", out JsonElement classElement)
                    && classElement.ValueKind == JsonValueKind.String)
                {
                    input.Class = classElement.GetString();
                }

                if (item.TryGetProperty("exchange", out JsonElement exchangeElement)
                    && exchangeElement.ValueKind == JsonValueKind.String)
                {
                    input.Exchange = exchangeElement.GetString();
                }

                result.Add(input);
            }

            return result;
        }

        private Security FindSecurityMatch(List<Security> securities, SecurityInput input)
        {
            for (int i = 0; i < securities.Count; i++)
            {
                Security security = securities[i];

                if (security == null)
                {
                    continue;
                }

                if (!string.Equals(security.Name, input.Name, StringComparison.InvariantCultureIgnoreCase))
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(input.Class)
                    && !string.Equals(security.NameClass, input.Class, StringComparison.InvariantCultureIgnoreCase))
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(input.Exchange)
                    && !string.Equals(security.Exchange, input.Exchange, StringComparison.InvariantCultureIgnoreCase))
                {
                    continue;
                }

                return security;
            }

            return null;
        }

        private string ParseRequiredString(JsonElement parameters, string propertyName)
        {
            if (parameters.ValueKind != JsonValueKind.Object
                || !parameters.TryGetProperty(propertyName, out JsonElement element)
                || element.ValueKind != JsonValueKind.String)
            {
                throw new ArgumentException($"Parameter '{propertyName}' is required and must be a string");
            }

            string value = element.GetString();

            if (string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException($"Parameter '{propertyName}' cannot be empty");
            }

            return value;
        }

        private const string MarketDepthHistoryName = "MarketDepthHistory";

        private struct ParsedTimeFrames
        {
            public List<TimeFrame> TimeFrames;
            public bool MarketDepthLive;
            public bool MarketDepthHistory;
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

        private ParsedTimeFrames ParseTimeFrames(JsonElement parameters, string propertyName)
        {
            if (parameters.ValueKind != JsonValueKind.Object
                || !parameters.TryGetProperty(propertyName, out JsonElement element)
                || element.ValueKind != JsonValueKind.Array)
            {
                throw new ArgumentException($"Parameter '{propertyName}' is required and must be an array of strings");
            }

            return ParseTimeFrames(element);
        }

        private ParsedTimeFrames ParseTimeFrames(JsonElement element)
        {
            if (element.ValueKind != JsonValueKind.Array)
            {
                throw new ArgumentException("Timeframes must be an array of strings");
            }

            ParsedTimeFrames result = new ParsedTimeFrames
            {
                TimeFrames = new List<TimeFrame>()
            };

            foreach (JsonElement item in element.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String)
                {
                    throw new ArgumentException("Timeframes must contain only strings");
                }

                string timeFrameName = item.GetString();

                if (string.Equals(timeFrameName, MarketDepthHistoryName, StringComparison.OrdinalIgnoreCase))
                {
                    result.MarketDepthHistory = true;
                    result.TimeFrames.Add(TimeFrame.MarketDepth);
                    continue;
                }

                if (!TryParseSingleEnumName<TimeFrame>(timeFrameName, true, out TimeFrame timeFrame))
                {
                    // bug-0679 R4: число или список через запятую — новый различимый текст, неизвестное имя — старый
                    string trimmedTimeFrame = (timeFrameName ?? string.Empty).Trim();

                    if (trimmedTimeFrame.Length > 0 && (!char.IsLetter(trimmedTimeFrame[0]) || trimmedTimeFrame.Contains(',')))
                    {
                        throw new ArgumentException($"Parameter 'timeframes' must be a single timeframe value, got '{timeFrameName}'");
                    }

                    throw new ArgumentException($"Unknown timeframe '{timeFrameName}'");
                }

                if (timeFrame == TimeFrame.MarketDepth)
                {
                    result.MarketDepthLive = true;
                }

                result.TimeFrames.Add(timeFrame);
            }

            if (result.MarketDepthLive && result.MarketDepthHistory)
            {
                throw new ArgumentException($"Timeframes '{TimeFrame.MarketDepth}' and '{MarketDepthHistoryName}' are mutually exclusive");
            }

            return result;
        }

        private List<string> ToApiTimeFrames(SettingsToLoadSecurity settings)
        {
            List<TimeFrame> frames = OsDataMaster.GetActiveTimeFrames(settings);
            List<string> result = new List<string>(frames.Count);

            for (int i = 0; i < frames.Count; i++)
            {
                if (frames[i] == TimeFrame.MarketDepth && settings.TfMarketDepthHistIsOn)
                {
                    result.Add(MarketDepthHistoryName);
                }
                else
                {
                    result.Add(frames[i].ToString());
                }
            }

            return result;
        }

        private void ValidateMarketDepthMode(ParsedTimeFrames parsed, IServerPermission permission)
        {
            if (permission == null)
            {
                return;
            }

            if (parsed.MarketDepthLive && !permission.DataFeedTfMarketDepthCanLoad)
            {
                throw new ArgumentException($"Live market depth ('{TimeFrame.MarketDepth}') is not supported by this server");
            }

            if (parsed.MarketDepthHistory && !permission.DataFeedTfMarketDepthHistoryCanLoad)
            {
                throw new ArgumentException($"Market depth history ('{MarketDepthHistoryName}') is not supported by this server");
            }
        }

        private DateTime ParseDateTime(JsonElement parameters, string propertyName)
        {
            string value = ParseRequiredString(parameters, propertyName);

            if (!DateTime.TryParse(value, CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind | DateTimeStyles.AllowWhiteSpaces, out DateTime result))
            {
                throw new ArgumentException($"Parameter '{propertyName}' must be a valid date/time string");
            }

            return result;
        }

        private DateTime ParseDateTime(JsonElement element)
        {
            if (element.ValueKind != JsonValueKind.String)
            {
                throw new ArgumentException("Date value must be a string");
            }

            string value = element.GetString();

            if (!DateTime.TryParse(value, CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind | DateTimeStyles.AllowWhiteSpaces, out DateTime result))
            {
                throw new ArgumentException("Date value must be a valid date/time string");
            }

            return result;
        }

        private object SetSetRegime(JsonElement parameters, DataSetState regime)
        {
            OsDataMaster master = GetOsDataMaster();

            if (master == null)
            {
                return new McpJsonRpcError
                {
                    Code = -32001,
                    Message = "OsData mode is not open"
                };
            }

            try
            {
                string name = ParseRequiredString(parameters, "name");
                OsDataSet set = master.GetSet(name);

                if (set == null)
                {
                    return new McpJsonRpcError
                    {
                        Code = -32602,
                        Message = $"Set '{name}' not found"
                    };
                }

                bool updated = master.UpdateSetSettings(name, settings =>
                {
                    settings.Regime = regime;
                });

                if (!updated)
                {
                    return new McpJsonRpcError
                    {
                        Code = -32602,
                        Message = $"Set '{name}' not found"
                    };
                }

                return new
                {
                    name = set.SetName,
                    regime = regime.ToString()
                };
            }
            catch (ArgumentException ex)
            {
                SendLog(ex.ToString(), LogMessageType.Error);

                return new McpJsonRpcError
                {
                    Code = -32602,
                    Message = ex.Message
                };
            }
            catch (Exception ex)
            {
                SendLog(ex.ToString(), LogMessageType.Error);

                return new McpJsonRpcError
                {
                    Code = -32603,
                    Message = $"Failed to set set regime: {ex.Message}"
                };
            }
        }

        private object GetSetStatus(JsonElement parameters)
        {
            OsDataMaster master = GetOsDataMaster();

            if (master == null)
            {
                return new McpJsonRpcError
                {
                    Code = -32001,
                    Message = "OsData mode is not open"
                };
            }

            try
            {
                string name = ParseRequiredString(parameters, "name");
                OsDataSet set = master.GetSet(name);

                if (set == null)
                {
                    return new McpJsonRpcError
                    {
                        Code = -32602,
                        Message = $"Set '{name}' not found"
                    };
                }

                return new
                {
                    name = set.SetName,
                    regime = set.BaseSettings.Regime.ToString(),
                    status = set.GetAggregateStatus().ToString(),
                    percent_load = set.PercentLoad(),
                    finished = set.IsLoadFinished(),
                    incomplete_loaders = IncompleteLoaders(set.SecuritiesLoad)
                };
            }
            catch (ArgumentException ex)
            {
                SendLog(ex.ToString(), LogMessageType.Error);

                return new McpJsonRpcError
                {
                    Code = -32602,
                    Message = ex.Message
                };
            }
            catch (Exception ex)
            {
                SendLog(ex.ToString(), LogMessageType.Error);

                return new McpJsonRpcError
                {
                    Code = -32603,
                    Message = $"Failed to get set status: {ex.Message}"
                };
            }
        }

        private object GetSecurityStatus(JsonElement parameters)
        {
            OsDataMaster master = GetOsDataMaster();

            if (master == null)
            {
                return new McpJsonRpcError
                {
                    Code = -32001,
                    Message = "OsData mode is not open"
                };
            }

            try
            {
                string name = ParseRequiredString(parameters, "name");
                string securityName = ParseRequiredString(parameters, "security");
                string timeFrameName = ParseRequiredString(parameters, "timeframe");

                TimeFrame timeFrame;

                if (string.Equals(timeFrameName, MarketDepthHistoryName, StringComparison.OrdinalIgnoreCase))
                {
                    timeFrame = TimeFrame.MarketDepth;
                }
                else if (!TryParseSingleEnumName<TimeFrame>(timeFrameName, true, out timeFrame))
                {
                    // bug-0679 R4: число или список через запятую — новый различимый текст, неизвестное имя — старый
                    string trimmedTimeFrame = (timeFrameName ?? string.Empty).Trim();

                    if (trimmedTimeFrame.Length > 0 && (!char.IsLetter(trimmedTimeFrame[0]) || trimmedTimeFrame.Contains(',')))
                    {
                        return new McpJsonRpcError
                        {
                            Code = -32602,
                            Message = $"Parameter 'timeframe' must be a single timeframe value, got '{timeFrameName}'"
                        };
                    }

                    return new McpJsonRpcError
                    {
                        Code = -32602,
                        Message = $"Unknown timeframe '{timeFrameName}'"
                    };
                }

                OsDataSet set = master.GetSet(name);

                if (set == null)
                {
                    return new McpJsonRpcError
                    {
                        Code = -32602,
                        Message = $"Set '{name}' not found"
                    };
                }

                if (set.SecuritiesLoad == null || set.SecuritiesLoad.Count == 0)
                {
                    return new McpJsonRpcError
                    {
                        Code = -32602,
                        Message = $"Set '{set.SetName}' has no securities"
                    };
                }

                SecurityToLoad security = null;

                for (int i = 0; i < set.SecuritiesLoad.Count; i++)
                {
                    if (set.SecuritiesLoad[i] != null &&
                        set.SecuritiesLoad[i].SecName == securityName)
                    {
                        security = set.SecuritiesLoad[i];
                        break;
                    }
                }

                if (security == null)
                {
                    return new McpJsonRpcError
                    {
                        Code = -32602,
                        Message = $"Security '{securityName}' not found in set '{set.SetName}'"
                    };
                }

                if (security.SecLoaders == null || security.SecLoaders.Count == 0)
                {
                    return new McpJsonRpcError
                    {
                        Code = -32602,
                        Message = $"Security '{securityName}' has no loaders in set '{set.SetName}'"
                    };
                }

                SecurityTfLoader loader = null;

                for (int i = 0; i < security.SecLoaders.Count; i++)
                {
                    if (security.SecLoaders[i] != null &&
                        security.SecLoaders[i].TimeFrame == timeFrame)
                    {
                        loader = security.SecLoaders[i];
                        break;
                    }
                }

                if (loader == null)
                {
                    return new McpJsonRpcError
                    {
                        Code = -32602,
                        Message = $"Timeframe '{timeFrameName}' not found for security '{securityName}' in set '{set.SetName}'"
                    };
                }

                return new
                {
                    name = set.SetName,
                    security = securityName,
                    timeframe = timeFrame == TimeFrame.MarketDepth && loader.MDType == MarketDepthsLoaderType.History
                        ? MarketDepthHistoryName
                        : timeFrame.ToString(),
                    time_start = loader.TimeStart,
                    time_end = loader.TimeEnd,
                    objects_count = loader.Objects(),
                    percent_load = loader.PercentLoad(),
                    pieces = PieceProgress(loader.DataPies),
                    status = loader.Status.ToString()
                };
            }
            catch (ArgumentException ex)
            {
                SendLog(ex.ToString(), LogMessageType.Error);

                return new McpJsonRpcError
                {
                    Code = -32602,
                    Message = ex.Message
                };
            }
            catch (Exception ex)
            {
                SendLog(ex.ToString(), LogMessageType.Error);

                return new McpJsonRpcError
                {
                    Code = -32603,
                    Message = $"Failed to get security status: {ex.Message}"
                };
            }
        }

        private class SecurityInput
        {
            public string Name;
            public string Id;
            public string Class;
            public string Exchange;
        }

        private OsDataMaster GetOsDataMaster()
        {
            try
            {
                return _getOsDataMaster?.Invoke();
            }
            catch (Exception ex)
            {
                SendLog(ex.ToString(), LogMessageType.Error);
                return null;
            }
        }

        #endregion

        /// <summary>
        /// Attaches event handlers to the current OsData master.
        /// Call when OsData mode is opened.
        /// </summary>
        public void AttachToMaster()
        {
            try
            {
                DetachFromMaster();

                OsDataMaster master = _getOsDataMaster?.Invoke();

                if (master == null)
                {
                    return;
                }

                master.SetLoadCompletedEvent += Master_SetLoadCompletedEvent;
                master.SecurityLoadCompletedEvent += Master_SecurityLoadCompletedEvent;
            }
            catch (Exception ex)
            {
                SendLog(ex.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Detaches event handlers from the previous OsData master.
        /// Call when OsData mode is closed.
        /// </summary>
        public void DetachFromMaster()
        {
            try
            {
                OsDataMaster master = _getOsDataMaster?.Invoke();

                if (master == null)
                {
                    return;
                }

                master.SetLoadCompletedEvent -= Master_SetLoadCompletedEvent;
                master.SecurityLoadCompletedEvent -= Master_SecurityLoadCompletedEvent;
            }
            catch (Exception ex)
            {
                SendLog(ex.ToString(), LogMessageType.Error);
            }
        }

        #endregion

        #region Event handlers

        internal static object PieceProgress(List<DataPie> pieces)
        {
            DataPie[] snapshot = pieces == null ? Array.Empty<DataPie>() : pieces.ToArray();
            int loaded = 0;
            List<object> pending = new List<object>();
            foreach (DataPie piece in snapshot)
            {
                if (piece != null && piece.Status == DataPieStatus.Load)
                {
                    loaded++;
                }
                else if (piece != null && pending.Count < 10)
                {
                    pending.Add(new { start = piece.Start, end = piece.End, attempts = piece.CountTriesToLoadSet, status = piece.Status.ToString() });
                }
            }

            return new { total = snapshot.Length, loaded, missing = snapshot.Length - loaded, first_missing = pending };
        }

        private static List<object> IncompleteLoaders(List<SecurityToLoad> securities)
        {
            List<object> result = new List<object>();
            if (securities == null) return result;
            foreach (SecurityToLoad security in securities.ToArray())
            {
                if (security?.SecLoaders == null) continue;
                foreach (SecurityTfLoader loader in security.SecLoaders.ToArray())
                {
                    if (loader == null) continue;
                    if (loader.DataPies != null && loader.DataPies.Count > 0 &&
                        loader.LoadedPieces() == loader.DataPies.Count) continue;
                    result.Add(new
                    {
                        security = security.SecName,
                        timeframe = loader.TimeFrame.ToString(),
                        status = loader.Status.ToString(),
                        pieces = PieceProgress(loader.DataPies)
                    });
                }
            }
            return result;
        }

        private void Master_SetLoadCompletedEvent(string setName, decimal percentLoad)
        {
            try
            {
                _publishEvent?.Invoke("data_set_load_completed_event", new
                {
                    name = setName,
                    percent_load = percentLoad
                });
            }
            catch (Exception ex)
            {
                SendLog(ex.ToString(), LogMessageType.Error);
            }
        }

        private void Master_SecurityLoadCompletedEvent(string setName, string securityName, TimeFrame timeFrame, decimal percentLoad)
        {
            try
            {
                _publishEvent?.Invoke("data_set_security_load_completed_event", new
                {
                    name = setName,
                    security = securityName,
                    timeframe = timeFrame.ToString(),
                    percent_load = percentLoad
                });
            }
            catch (Exception ex)
            {
                SendLog(ex.ToString(), LogMessageType.Error);
            }
        }

        #endregion

        #region Logging

        private void SendLog(string message, LogMessageType type)
        {
            NewLogMessageEvent?.Invoke(message, type);
        }

        #endregion
    }
}
