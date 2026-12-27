/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Threading;
using OsEngine.Logging;
using OsEngine.Market.FundingLayer;
using OsEngine.Market.FundingLayer.Binance;
using OsEngine.Market.FundingLayer.Bybit;
using OsEngine.Market.FundingLayer.Moex;
using OsEngine.Market.FundingLayer.Sources;
using OsEngine.MCP.Json;

namespace OsEngine.MCP.Modules
{
    /// <summary>
    /// MCP API handlers for the funding wiki base (Wiki/Funding): status, history, instrument list and download.
    /// Mirror of WikiDividendsApi: self-contained over FundingLayer, does not depend on TesterServer.
    /// Обработчики MCP API вики-базы фандинга (Wiki/Funding): статус, история, список инструментов и скачивание.
    /// Зеркало WikiDividendsApi: самодостаточен поверх FundingLayer, не зависит от TesterServer.
    /// </summary>
    public class WikiFundingApi : IMcpToolProvider
    {
        #region Fields

        private const int DefaultLimit = 500;

        private const int MaxLimit = 5000;

        private readonly string _fundingRoot;

        private readonly IFundingHttpTransport _transport;

        #endregion

        #region Events

        public event Action<string, LogMessageType> NewLogMessageEvent;

        #endregion

        #region Constructors

        public WikiFundingApi() : this(null, null)
        {
        }

        public WikiFundingApi(string fundingRoot, IFundingHttpTransport transport)
        {
            _fundingRoot = fundingRoot;
            _transport = transport;
        }

        #endregion

        #region IMcpToolProvider

        public List<McpTool> GetTools()
        {
            return new List<McpTool>
            {
                new McpTool
                {
                    Name = "wiki_funding_get_database_status",
                    Description = "Get the local funding base status (Wiki/Funding): folder, security count, missing-rate count and security names per exchange",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            exchange = new { type = "string", description = "MOEX, Bybit or Binance (default: all three)" },
                            refresh = new { type = "boolean", description = "Force reload from disk (clear store cache)" }
                        },
                        required = new string[0]
                    }
                },
                new McpTool
                {
                    Name = "wiki_funding_get_history",
                    Description = "Read settled funding events of a security from the local base (Wiki/Funding), no network",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            security_name = new { type = "string", description = "Security name as stored (e.g. GAZPF, BTCUSDT.P)" },
                            exchange = new { type = "string", description = "MOEX, Bybit or Binance" },
                            date_from = new { type = "string", description = "ISO start (optional)" },
                            date_to = new { type = "string", description = "ISO end (optional)" },
                            limit = new { type = "integer", description = "Last N events (default 500, max 5000)" },
                            refresh = new { type = "boolean", description = "Force reload from disk" }
                        },
                        required = new[] { "security_name", "exchange" }
                    }
                },
                new McpTool
                {
                    Name = "wiki_funding_get_available_instruments",
                    Description = "Get the full list of linear perpetual futures available on an exchange (public HTTP API)",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            exchange = new { type = "string", description = "MOEX, Bybit or Binance" },
                            filter = new { type = "string", description = "Case-insensitive substring filter" }
                        },
                        required = new[] { "exchange" }
                    }
                },
                new McpTool
                {
                    Name = "wiki_funding_download_start",
                    Description = "Start a background funding download into Wiki/Funding (Incremental / Range / Full)",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            exchange = new { type = "string", description = "MOEX, Bybit or Binance" },
                            securities = new { type = "array", description = "Security names to download" },
                            all = new { type = "boolean", description = "Download all perpetuals of the exchange (alternative to securities)" },
                            mode = new { type = "string", description = "Incremental (default), Range or Full" },
                            date_from = new { type = "string", description = "ISO start, required for Range" },
                            date_to = new { type = "string", description = "ISO end, required for Range" }
                        },
                        required = new[] { "exchange" }
                    }
                },
                new McpTool
                {
                    Name = "wiki_funding_download_status",
                    Description = "Progress and result of the running funding download",
                    InputSchema = new { type = "object", properties = new { }, required = new string[0] }
                },
                new McpTool
                {
                    Name = "wiki_funding_download_cancel",
                    Description = "Cancel the running funding download",
                    InputSchema = new { type = "object", properties = new { }, required = new string[0] }
                },
                new McpTool
                {
                    Name = "wiki_funding_autoupdate_get_config",
                    Description = "Get the funding auto-update configuration per exchange (enabled, interval minutes, running state, last run)",
                    InputSchema = new { type = "object", properties = new { }, required = new string[0] }
                },
                new McpTool
                {
                    Name = "wiki_funding_autoupdate_set_config",
                    Description = "Set the funding auto-update configuration for one exchange. enabled and interval_minutes are optional",
                    InputSchema = new
                    {
                        type = "object",
                        properties = new
                        {
                            exchange = new { type = "string", description = "MOEX, Bybit or Binance (required)" },
                            enabled = new { type = "boolean", description = "Enable or disable auto-update" },
                            interval_minutes = new { type = "integer", description = "Interval between runs in minutes (minimum 1)" }
                        },
                        required = new[] { "exchange" }
                    }
                }
            };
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
                    case "wiki_funding_get_database_status":
                        response.Result = GetDatabaseStatus(request.Params);
                        break;

                    case "wiki_funding_get_history":
                        response.Result = GetHistory(request.Params);
                        break;

                    case "wiki_funding_get_available_instruments":
                        response.Result = GetAvailableInstruments(request.Params);
                        break;

                    case "wiki_funding_download_start":
                        response.Result = DownloadStart(request.Params);
                        break;

                    case "wiki_funding_download_status":
                        response.Result = DownloadStatus();
                        break;

                    case "wiki_funding_download_cancel":
                        response.Result = DownloadCancel();
                        break;

                    case "wiki_funding_autoupdate_get_config":
                        response.Result = GetAutoUpdateConfig();
                        break;

                    case "wiki_funding_autoupdate_set_config":
                        response.Result = SetAutoUpdateConfig(request.Params);
                        break;

                    default:
                        response.Error = new McpJsonRpcError
                        {
                            Code = -32601,
                            Message = $"Method '{request.Method}' not found in wiki funding API"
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

        #endregion

        #region Database status

        private object GetDatabaseStatus(JsonElement parameters)
        {
            string exchangeStr = GetStringParameter(parameters, "exchange");
            bool refresh = GetBoolParameter(parameters, "refresh");

            List<FundingExchange> exchanges = new List<FundingExchange>();

            if (string.IsNullOrWhiteSpace(exchangeStr) || exchangeStr == "Auto")
            {
                exchanges.Add(FundingExchange.Moex);
                exchanges.Add(FundingExchange.Bybit);
                exchanges.Add(FundingExchange.Binance);
            }
            else
            {
                FundingExchange parsed = ParseExchange(exchangeStr);

                if (parsed == FundingExchange.None)
                {
                    throw new ArgumentException($"Unknown exchange '{exchangeStr}'. Expected: MOEX, Bybit, Binance");
                }

                exchanges.Add(parsed);
            }

            string root = ResolveRoot();
            List<object> result = new List<object>();

            for (int i = 0; i < exchanges.Count; i++)
            {
                result.Add(BuildExchangeStatus(exchanges[i], root, refresh));
            }

            return new { exchanges = result };
        }

        private object BuildExchangeStatus(FundingExchange exchange, string root, bool refresh)
        {
            if (exchange == FundingExchange.Moex)
            {
                MoexFundingStore store = new MoexFundingStore(root);

                if (refresh)
                {
                    store.ClearCache();
                }

                List<string> names = store.GetSecurityNames();
                int missing = 0;

                for (int i = 0; i < names.Count; i++)
                {
                    MoexFundingFile file = store.Load(names[i]);

                    if (file == null || file.Events == null)
                    {
                        continue;
                    }

                    for (int e = 0; e < file.Events.Count; e++)
                    {
                        if (file.Events[e] != null && file.Events[e].FundingRate == null)
                        {
                            missing++;
                        }
                    }
                }

                return new
                {
                    exchange = ExchangeName(exchange),
                    folder_path = store.DirectoryPath,
                    security_count = names.Count,
                    missing_rate_count = missing,
                    securities = names
                };
            }

            if (exchange == FundingExchange.Bybit)
            {
                BybitFundingStore store = new BybitFundingStore(root);

                if (refresh)
                {
                    store.ClearCache();
                }

                List<string> names = store.GetSecurityNames();

                return new
                {
                    exchange = ExchangeName(exchange),
                    folder_path = store.DirectoryPath,
                    security_count = names.Count,
                    missing_rate_count = 0,
                    securities = names
                };
            }

            BinanceFundingStore binanceStore = new BinanceFundingStore(root);

            if (refresh)
            {
                binanceStore.ClearCache();
            }

            List<string> binanceNames = binanceStore.GetSecurityNames();

            return new
            {
                exchange = ExchangeName(exchange),
                folder_path = binanceStore.DirectoryPath,
                security_count = binanceNames.Count,
                missing_rate_count = 0,
                securities = binanceNames
            };
        }

        #endregion

        #region History

        private object GetHistory(JsonElement parameters)
        {
            string name = GetStringParameter(parameters, "security_name");
            string exchangeStr = GetStringParameter(parameters, "exchange");

            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("Parameter 'security_name' is required");
            }

            if (string.IsNullOrWhiteSpace(exchangeStr))
            {
                throw new ArgumentException("Parameter 'exchange' is required");
            }

            FundingExchange exchange = ParseExchange(exchangeStr);

            if (exchange == FundingExchange.None)
            {
                throw new ArgumentException($"Unknown exchange '{exchangeStr}'. Expected: MOEX, Bybit, Binance");
            }

            DateTime? from = ParseDateTimeParameter(parameters, "date_from");
            DateTime? to = ParseDateTimeParameter(parameters, "date_to");
            int limit = GetIntParameter(parameters, "limit", DefaultLimit);
            bool refresh = GetBoolParameter(parameters, "refresh");

            if (limit < 1)
            {
                limit = DefaultLimit;
            }

            if (limit > MaxLimit)
            {
                limit = MaxLimit;
            }

            string normalizedName = FundingSecurityResolver.NormalizeSecurityName(name);
            string root = ResolveRoot();

            if (exchange == FundingExchange.Moex)
            {
                return BuildMoexHistory(root, normalizedName, from, to, limit, refresh);
            }

            if (exchange == FundingExchange.Bybit)
            {
                return BuildBybitHistory(root, normalizedName, from, to, limit, refresh);
            }

            return BuildBinanceHistory(root, normalizedName, from, to, limit, refresh);
        }

        private object BuildMoexHistory(string root, string name, DateTime? from, DateTime? to, int limit, bool refresh)
        {
            MoexFundingStore store = new MoexFundingStore(root);

            if (refresh)
            {
                store.ClearCache();
            }

            MoexFundingFile file = store.Load(name);
            List<object> tail = new List<object>();

            if (file != null && file.Events != null)
            {
                // Events are sorted ascending: collect only the last limit matching events
                // scanning backwards instead of building DTOs for the whole history.
                for (int i = file.Events.Count - 1; i >= 0 && tail.Count < limit; i--)
                {
                    MoexFundingEvent fundingEvent = file.Events[i];

                    if (fundingEvent == null)
                    {
                        continue;
                    }

                    if (to != null && fundingEvent.EventTimeUtc.UtcDateTime > to.Value)
                    {
                        continue;
                    }

                    if (from != null && fundingEvent.EventTimeUtc.UtcDateTime < from.Value)
                    {
                        break;
                    }

                    tail.Add(new
                    {
                        event_time_utc = fundingEvent.EventTimeUtc.ToString("O"),
                        trade_date = fundingEvent.TradeDate,
                        swap_rate = fundingEvent.SwapRate,
                        settle_price = fundingEvent.SettlePrice,
                        funding_rate = fundingEvent.FundingRate,
                        mark_price = (decimal?)null,
                        rate_type = (string)null
                    });
                }
            }

            tail.Reverse();

            return new
            {
                exchange = ExchangeName(FundingExchange.Moex),
                security_name = name,
                currency = file == null || string.IsNullOrWhiteSpace(file.Currency) ? "RUB" : file.Currency,
                count = tail.Count,
                events = tail
            };
        }

        private object BuildBybitHistory(string root, string name, DateTime? from, DateTime? to, int limit, bool refresh)
        {
            BybitFundingStore store = new BybitFundingStore(root);

            if (refresh)
            {
                store.ClearCache();
            }

            BybitFundingFile file = store.Load(name);
            List<object> tail = new List<object>();

            if (file != null && file.Events != null)
            {
                // Events are sorted ascending: collect only the last limit matching events
                // scanning backwards instead of building DTOs for the whole history.
                for (int i = file.Events.Count - 1; i >= 0 && tail.Count < limit; i--)
                {
                    BybitFundingEvent fundingEvent = file.Events[i];

                    if (fundingEvent == null)
                    {
                        continue;
                    }

                    if (to != null && fundingEvent.EventTimeUtc.UtcDateTime > to.Value)
                    {
                        continue;
                    }

                    if (from != null && fundingEvent.EventTimeUtc.UtcDateTime < from.Value)
                    {
                        break;
                    }

                    tail.Add(new
                    {
                        event_time_utc = fundingEvent.EventTimeUtc.ToString("O"),
                        trade_date = (string)null,
                        swap_rate = 0m,
                        settle_price = (decimal?)null,
                        funding_rate = fundingEvent.FundingRate,
                        mark_price = fundingEvent.MarkPrice,
                        rate_type = (string)null
                    });
                }
            }

            tail.Reverse();

            return new
            {
                exchange = ExchangeName(FundingExchange.Bybit),
                security_name = name,
                currency = file == null || string.IsNullOrWhiteSpace(file.Currency) ? "USDT" : file.Currency,
                count = tail.Count,
                events = tail
            };
        }

        private object BuildBinanceHistory(string root, string name, DateTime? from, DateTime? to, int limit, bool refresh)
        {
            BinanceFundingStore store = new BinanceFundingStore(root);

            if (refresh)
            {
                store.ClearCache();
            }

            BinanceFundingFile file = store.Load(name);
            List<object> tail = new List<object>();

            if (file != null && file.Events != null)
            {
                // Events are sorted ascending: collect only the last limit matching events
                // scanning backwards instead of building DTOs for the whole history.
                for (int i = file.Events.Count - 1; i >= 0 && tail.Count < limit; i--)
                {
                    BinanceFundingEvent fundingEvent = file.Events[i];

                    if (fundingEvent == null)
                    {
                        continue;
                    }

                    if (to != null && fundingEvent.EventTimeUtc.UtcDateTime > to.Value)
                    {
                        continue;
                    }

                    if (from != null && fundingEvent.EventTimeUtc.UtcDateTime < from.Value)
                    {
                        break;
                    }

                    tail.Add(new
                    {
                        event_time_utc = fundingEvent.EventTimeUtc.ToString("O"),
                        trade_date = (string)null,
                        swap_rate = 0m,
                        settle_price = (decimal?)null,
                        funding_rate = fundingEvent.FundingRate,
                        mark_price = fundingEvent.MarkPrice,
                        rate_type = fundingEvent.RateType
                    });
                }
            }

            tail.Reverse();

            return new
            {
                exchange = ExchangeName(FundingExchange.Binance),
                security_name = name,
                currency = file == null || string.IsNullOrWhiteSpace(file.Currency) ? "USDT" : file.Currency,
                count = tail.Count,
                events = tail
            };
        }

        #endregion

        #region Instruments

        private object GetAvailableInstruments(JsonElement parameters)
        {
            string exchangeStr = GetStringParameter(parameters, "exchange");

            if (string.IsNullOrWhiteSpace(exchangeStr))
            {
                throw new ArgumentException("Parameter 'exchange' is required");
            }

            FundingExchange exchange = ParseExchange(exchangeStr);

            if (exchange == FundingExchange.None)
            {
                throw new ArgumentException($"Unknown exchange '{exchangeStr}'. Expected: MOEX, Bybit, Binance");
            }

            string filter = GetStringParameter(parameters, "filter");

            IFundingHttpTransport transport = ResolveTransport();
            List<FundingInstrumentInfo> all = new FundingInstrumentSource(transport).GetPerpetuals(exchange, CancellationToken.None);
            List<string> names = new List<string>();

            for (int i = 0; i < all.Count; i++)
            {
                if (all[i] == null || string.IsNullOrEmpty(all[i].Name))
                {
                    continue;
                }

                if (string.IsNullOrEmpty(filter) || all[i].Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    names.Add(all[i].Name);
                }
            }

            return new
            {
                exchange = ExchangeName(exchange),
                count = names.Count,
                instruments = names
            };
        }

        #endregion

        #region Download

        private object DownloadStart(JsonElement parameters)
        {
            ValidateDownloadStartPayload(parameters);
            string exchangeStr = GetStringParameter(parameters, "exchange");

            if (string.IsNullOrWhiteSpace(exchangeStr))
            {
                throw new ArgumentException("Parameter 'exchange' is required");
            }

            FundingExchange exchange = ParseExchange(exchangeStr);

            if (exchange == FundingExchange.None)
            {
                throw new ArgumentException($"Unknown exchange '{exchangeStr}'. Expected: MOEX, Bybit, Binance");
            }

            string modeStr = GetStringParameter(parameters, "mode");
            FundingUpdateMode mode = FundingUpdateMode.Incremental;

            if (string.Equals(modeStr, "Full", StringComparison.OrdinalIgnoreCase))
            {
                mode = FundingUpdateMode.Full;
            }
            else if (string.Equals(modeStr, "Range", StringComparison.OrdinalIgnoreCase))
            {
                mode = FundingUpdateMode.Range;
            }
            else if (string.Equals(modeStr, "Incremental", StringComparison.OrdinalIgnoreCase) == false
                && string.IsNullOrWhiteSpace(modeStr) == false)
            {
                throw new ArgumentException($"Unknown mode '{modeStr}'. Expected: Incremental, Range, Full");
            }

            DateTime? from = ParseDateTimeParameter(parameters, "date_from");
            DateTime? to = ParseDateTimeParameter(parameters, "date_to");

            if (mode == FundingUpdateMode.Range && (from == null || to == null))
            {
                throw new ArgumentException("date_from and date_to are required for Range mode");
            }

            if (from.HasValue && to.HasValue && from.Value > to.Value)
            {
                throw new ArgumentException("date_from must be less than or equal to date_to");
            }

            List<string> securities = GetStringArrayParameter(parameters, "securities");
            bool all = GetBoolParameter(parameters, "all");

            if (all)
            {
                IFundingHttpTransport transport = ResolveTransport();
                List<FundingInstrumentInfo> instruments = new FundingInstrumentSource(transport).GetPerpetuals(exchange, CancellationToken.None);
                securities = new List<string>();

                for (int i = 0; i < instruments.Count; i++)
                {
                    if (instruments[i] != null && string.IsNullOrEmpty(instruments[i].Name) == false)
                    {
                        securities.Add(instruments[i].Name);
                    }
                }
            }

            if (securities == null || securities.Count == 0)
            {
                throw new ArgumentException("Provide 'securities' array or 'all: true'");
            }

            if (FundingUpdateMaster.IsRunning)
            {
                throw new ArgumentException("Funding download is already running");
            }

            List<FundingUpdateRequest> requests = new List<FundingUpdateRequest>();

            for (int i = 0; i < securities.Count; i++)
            {
                requests.Add(new FundingUpdateRequest
                {
                    Exchange = exchange,
                    SecurityName = securities[i],
                    SecurityClass = "",
                    Mode = mode,
                    From = from,
                    To = to
                });
            }

            bool started = FundingUpdateMaster.Start(requests);

            if (started == false)
            {
                throw new ArgumentException("Funding download is already running");
            }

            return new
            {
                started = true,
                exchange = ExchangeName(exchange),
                mode = mode.ToString(),
                total = requests.Count,
                securities = securities
            };
        }

        private object DownloadStatus()
        {
            FundingUpdateResult last = FundingUpdateMaster.LastResult;
            int done = FundingUpdateMaster.Done;
            int total = FundingUpdateMaster.Total;
            int percent = total == 0 ? 0 : (int)((long)done * 100 / total);

            List<string> noData = new List<string>();

            if (last != null && last.NoData != null)
            {
                noData.AddRange(last.NoData);
            }

            FundingExchange currentExchange = FundingUpdateMaster.CurrentExchange;

            return new
            {
                is_running = FundingUpdateMaster.IsRunning,
                cancel_requested = FundingUpdateMaster.CancelRequested,
                exchange = currentExchange == FundingExchange.None ? null : ExchangeName(currentExchange),
                done = done,
                total = total,
                percent = percent,
                inserted = last == null ? 0 : last.Inserted,
                updated = last == null ? 0 : last.Updated,
                no_data = noData,
                success = last == null ? false : last.Success
            };
        }

        private object DownloadCancel()
        {
            bool wasRunning = FundingUpdateMaster.IsRunning;
            FundingUpdateMaster.Cancel();

            return new
            {
                cancel_requested = true,
                was_running = wasRunning
            };
        }

        #endregion

        #region Auto-update

        private object GetAutoUpdateConfig()
        {
            return new
            {
                moex = BuildExchangeAutoUpdateConfig(FundingExchange.Moex),
                bybit = BuildExchangeAutoUpdateConfig(FundingExchange.Bybit),
                binance = BuildExchangeAutoUpdateConfig(FundingExchange.Binance)
            };
        }

        private object BuildExchangeAutoUpdateConfig(FundingExchange exchange)
        {
            FundingUpdateResult lastResult = FundingAutoUpdateMaster.GetLastResult(exchange);
            DateTime? lastRunUtc = FundingAutoUpdateMaster.GetLastRunUtc(exchange);

            return new
            {
                exchange = ExchangeName(exchange),
                enabled = FundingAutoUpdateMaster.IsEnabled(exchange),
                interval_minutes = FundingAutoUpdateMaster.GetIntervalMinutes(exchange),
                is_running = FundingAutoUpdateMaster.IsRunning(exchange),
                last_run_utc = lastRunUtc.HasValue ? lastRunUtc.Value.ToString("O") : null,
                last_inserted = lastResult == null ? 0 : lastResult.Inserted,
                last_updated = lastResult == null ? 0 : lastResult.Updated,
                last_success = lastResult == null ? false : lastResult.Success
            };
        }

        private object SetAutoUpdateConfig(JsonElement parameters)
        {
            string exchangeStr = GetStringParameter(parameters, "exchange");

            if (string.IsNullOrWhiteSpace(exchangeStr))
            {
                throw new ArgumentException("Parameter 'exchange' is required");
            }

            FundingExchange exchange = ParseExchange(exchangeStr);

            if (exchange == FundingExchange.None)
            {
                throw new ArgumentException($"Unknown exchange '{exchangeStr}'. Expected: MOEX, Bybit, Binance");
            }

            bool? enabled = GetNullableBoolParameter(parameters, "enabled");
            int? interval = GetNullableIntParameter(parameters, "interval_minutes");

            bool newEnabled = enabled.HasValue ? enabled.Value : FundingAutoUpdateMaster.IsEnabled(exchange);
            int newInterval = interval.HasValue ? interval.Value : FundingAutoUpdateMaster.GetIntervalMinutes(exchange);

            if (newInterval < 1)
            {
                throw new ArgumentException("interval_minutes must be at least 1");
            }

            FundingAutoUpdateMaster.SetConfig(exchange, newEnabled, newInterval);

            return GetAutoUpdateConfig();
        }

        #endregion

        #region Helpers

        private static void ValidateDownloadStartPayload(JsonElement parameters)
        {
            if (parameters.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Parameters must be an object");
            }

            ValidateDownloadStringProperty(parameters, "exchange");
            ValidateDownloadStringProperty(parameters, "mode");
            ValidateDownloadStringProperty(parameters, "date_from");
            ValidateDownloadStringProperty(parameters, "date_to");

            if (parameters.TryGetProperty("all", out JsonElement allElement)
                && allElement.ValueKind != JsonValueKind.True
                && allElement.ValueKind != JsonValueKind.False)
            {
                throw new ArgumentException("Parameter 'all' must be a boolean");
            }

            if (parameters.TryGetProperty("securities", out JsonElement securitiesElement))
            {
                if (securitiesElement.ValueKind != JsonValueKind.Array)
                {
                    throw new ArgumentException("Parameter 'securities' must be an array of strings");
                }

                foreach (JsonElement item in securitiesElement.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.String)
                    {
                        throw new ArgumentException("Parameter 'securities' must be an array of strings");
                    }
                }
            }
        }

        private static void ValidateDownloadStringProperty(JsonElement parameters, string name)
        {
            if (parameters.TryGetProperty(name, out JsonElement element)
                && element.ValueKind != JsonValueKind.String)
            {
                throw new ArgumentException("Parameter '" + name + "' must be a string");
            }
        }

        private string ResolveRoot()
        {
            if (string.IsNullOrWhiteSpace(_fundingRoot))
            {
                return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Wiki", "Funding");
            }

            return _fundingRoot;
        }

        private IFundingHttpTransport ResolveTransport()
        {
            return _transport ?? new FundingHttpTransport();
        }

        private static string ExchangeName(FundingExchange exchange)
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

        private static FundingExchange ParseExchange(string value)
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

        private static string GetStringParameter(JsonElement parameters, string name)
        {
            if (parameters.ValueKind == JsonValueKind.Object
                && parameters.TryGetProperty(name, out JsonElement element)
                && element.ValueKind == JsonValueKind.String)
            {
                return element.GetString();
            }

            return string.Empty;
        }

        private static bool GetBoolParameter(JsonElement parameters, string name)
        {
            if (parameters.ValueKind == JsonValueKind.Object
                && parameters.TryGetProperty(name, out JsonElement element)
                && (element.ValueKind == JsonValueKind.True || element.ValueKind == JsonValueKind.False))
            {
                return element.GetBoolean();
            }

            return false;
        }

        private static int GetIntParameter(JsonElement parameters, string name, int defaultValue)
        {
            if (parameters.ValueKind == JsonValueKind.Object
                && parameters.TryGetProperty(name, out JsonElement element)
                && element.ValueKind == JsonValueKind.Number
                && element.TryGetInt32(out int value))
            {
                return value;
            }

            return defaultValue;
        }

        private static bool? GetNullableBoolParameter(JsonElement parameters, string name)
        {
            if (parameters.ValueKind == JsonValueKind.Object
                && parameters.TryGetProperty(name, out JsonElement element)
                && (element.ValueKind == JsonValueKind.True || element.ValueKind == JsonValueKind.False))
            {
                return element.GetBoolean();
            }

            return null;
        }

        private static int? GetNullableIntParameter(JsonElement parameters, string name)
        {
            if (parameters.ValueKind == JsonValueKind.Object
                && parameters.TryGetProperty(name, out JsonElement element)
                && element.ValueKind == JsonValueKind.Number
                && element.TryGetInt32(out int value))
            {
                return value;
            }

            return null;
        }

        private static List<string> GetStringArrayParameter(JsonElement parameters, string name)
        {
            if (parameters.ValueKind != JsonValueKind.Object
                || parameters.TryGetProperty(name, out JsonElement element) == false
                || element.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            List<string> result = new List<string>();

            foreach (JsonElement item in element.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String)
                {
                    result.Add(item.GetString());
                }
            }

            return result;
        }

        private static DateTime? ParseDateTimeParameter(JsonElement parameters, string name)
        {
            if (parameters.ValueKind != JsonValueKind.Object
                || parameters.TryGetProperty(name, out JsonElement element) == false
                || element.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            string value = element.GetString();

            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            DateTimeOffset offset;

            if (DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out offset))
            {
                return offset.UtcDateTime;
            }

            DateTime parsed;

            if (DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out parsed))
            {
                return parsed;
            }

            throw new ArgumentException($"Invalid date '{value}'");
        }

        #endregion
    }
}
