/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using OsEngine.Entity;
using OsEngine.Logging;
using OsEngine.Market;
using OsEngine.Market.FundingLayer.Binance;
using OsEngine.Market.FundingLayer.Bybit;
using OsEngine.Market.FundingLayer.Moex;
using OsEngine.MCP.Json;
using OsEngine.MCP.Modules;

namespace OsEngine.Wiki
{
    /// <summary>
    /// Static access to Wiki reference data (securities and dividends) for trading robots.
    /// Wraps existing MCP API providers without duplicating their logic.
    /// All methods are safe: on error they return empty results instead of throwing.
    /// </summary>
    public static class WikiMaster
    {
        #region Fields

        private static readonly WikiDividendsApi DividendsApi = new WikiDividendsApi();
        private static readonly WikiSecuritiesApi SecuritiesApi = new WikiSecuritiesApi();
        private static readonly WikiFundingApi FundingApi = new WikiFundingApi();
        private const int FundingAverageMaxLimit = 5000;

        private static readonly object _updateLock = new object();
        private static bool _isUpdating;

        /// <summary>
        /// Returns true if dividend data update is currently in progress.
        /// </summary>
        public static bool IsUpdating => _isUpdating;

        private static readonly JsonSerializerOptions SerializerOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };

        #endregion

        #region Dividends

        /// <summary>
        /// Get dividend payments with registry close date on or before the reference date.
        /// Returns empty result on error.
        /// </summary>
        public static WikiDividendHistory GetDividendsHistory(string ticker, DateTime? date = null)
        {
            ticker = NormalizeTicker(ticker);

            try
            {
                Dictionary<string, object> parameters = new Dictionary<string, object>
                {
                    { "ticker", ticker },
                    { "refresh", false }
                };

                if (date.HasValue)
                {
                    parameters["date"] = date.Value.ToString("dd.MM.yyyy");
                }

                return CallDividendsApi<WikiDividendHistory>("wiki_dividends_get_history", parameters);
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage($"WikiMaster.GetDividendsHistory({ticker}) error: {error}", LogMessageType.Error);
                return new WikiDividendHistory
                {
                    ticker = ticker ?? string.Empty,
                    date = date.HasValue ? date.Value.ToString("dd.MM.yyyy") : DateTime.Today.ToString("dd.MM.yyyy"),
                    source = string.Empty,
                    last_updated = string.Empty,
                    historical = new List<WikiDividendRecord>(),
                    count = 0
                };
            }
        }

        /// <summary>
        /// Get the nearest future dividend registry close date on or after the reference date.
        /// Returns empty result on error.
        /// </summary>
        public static WikiDividendFuture GetDividendsFuture(string ticker, DateTime? date = null)
        {
            ticker = NormalizeTicker(ticker);

            try
            {
                Dictionary<string, object> parameters = new Dictionary<string, object>
                {
                    { "ticker", ticker },
                    { "refresh", false }
                };

                if (date.HasValue)
                {
                    parameters["date"] = date.Value.ToString("dd.MM.yyyy");
                }

                return CallDividendsApi<WikiDividendFuture>("wiki_dividends_get_future", parameters);
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage($"WikiMaster.GetDividendsFuture({ticker}) error: {error}", LogMessageType.Error);
                return new WikiDividendFuture
                {
                    ticker = ticker ?? string.Empty,
                    date = date.HasValue ? date.Value.ToString("dd.MM.yyyy") : DateTime.Today.ToString("dd.MM.yyyy"),
                    source = string.Empty,
                    last_updated = string.Empty,
                    future = null
                };
            }
        }

        /// <summary>
        /// Get the nearest past dividend registry close date on or before the reference date.
        /// Returns empty result on error.
        /// </summary>
        public static WikiDividendPast GetDividendsPast(string ticker, DateTime? date = null)
        {
            ticker = NormalizeTicker(ticker);

            try
            {
                Dictionary<string, object> parameters = new Dictionary<string, object>
                {
                    { "ticker", ticker },
                    { "refresh", false }
                };

                if (date.HasValue)
                {
                    parameters["date"] = date.Value.ToString("dd.MM.yyyy");
                }

                return CallDividendsApi<WikiDividendPast>("wiki_dividends_get_past", parameters);
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage($"WikiMaster.GetDividendsPast({ticker}) error: {error}", LogMessageType.Error);
                return new WikiDividendPast
                {
                    ticker = ticker ?? string.Empty,
                    date = date.HasValue ? date.Value.ToString("dd.MM.yyyy") : DateTime.Today.ToString("dd.MM.yyyy"),
                    source = string.Empty,
                    last_updated = string.Empty,
                    past = null
                };
            }
        }

        /// <summary>
        /// Search historical and future dividends by exact registry close date.
        /// Returns empty result on error.
        /// </summary>
        public static WikiDividendSearch SearchDividendsByDate(string ticker, DateTime date)
        {
            ticker = NormalizeTicker(ticker);

            try
            {
                Dictionary<string, object> parameters = new Dictionary<string, object>
                {
                    { "ticker", ticker },
                    { "date", date.ToString("dd.MM.yyyy") },
                    { "refresh", false }
                };

                return CallDividendsApi<WikiDividendSearch>("wiki_dividends_search_by_date", parameters);
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage($"WikiMaster.SearchDividendsByDate({ticker}, {date:dd.MM.yyyy}) error: {error}", LogMessageType.Error);
                return new WikiDividendSearch
                {
                    ticker = ticker ?? string.Empty,
                    date = date.ToString("dd.MM.yyyy"),
                    matches = new List<WikiDividendRecord>(),
                    count = 0
                };
            }
        }

        public static void UpdateDividendsBase()
        {
            lock (_updateLock)
            {
                if (_isUpdating)
                {
                    ServerMaster.SendNewLogMessage("Dividend data update is already in progress", LogMessageType.System);
                    return;
                }

                _isUpdating = true;
            }

            try
            {
                ServerMaster.SendNewLogMessage("Started updating dividend data", LogMessageType.System);

                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string updaterPath = FindDividendsUpdater(baseDir);

                if (!File.Exists(updaterPath))
                {
                    updaterPath = Path.GetFullPath(
                        Path.Combine(baseDir, "..", "..", "..", "Tests", "DividendsUpdater", "bin", "Debug", "net10.0-windows", "DividendsUpdater.exe"));
                }

                if (!File.Exists(updaterPath))
                {
                    ServerMaster.SendNewLogMessage("DividendsUpdater.exe not found", LogMessageType.Error);
                    return;
                }

                ProcessStartInfo startInfo = new ProcessStartInfo
                {
                    FileName = updaterPath,
                    UseShellExecute = false,
                    CreateNoWindow = false
                };

                using (Process process = Process.Start(startInfo))
                {
                    if (process == null)
                    {
                        ServerMaster.SendNewLogMessage("Failed to start DividendsUpdater", LogMessageType.Error);
                        return;
                    }

                    process.WaitForExit();

                    if (process.ExitCode != 0)
                    {
                        ServerMaster.SendNewLogMessage($"DividendsUpdater exited with code {process.ExitCode}", LogMessageType.Error);
                    }
                    else
                    {
                        WikiDividendsApi.ClearCache();
                        ServerMaster.SendNewLogMessage("Finished updating dividend data", LogMessageType.System);
                    }
                }
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage($"WikiMaster.UpdateDividendsBase error: {error}", LogMessageType.Error);
            }
            finally
            {
                _isUpdating = false;
            }
        }

        public static bool IsDividendsBaseStale(int maxAgeDays)
        {
            try
            {
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Wiki", "Dividends");

                if (!Directory.Exists(path))
                {
                    return true;
                }

                string[] files = Directory.GetFiles(path, "*.md");

                if (files.Length == 0)
                {
                    return true;
                }

                DateTime lastWrite = DateTime.MinValue;

                foreach (string file in files)
                {
                    DateTime writeTime = File.GetLastWriteTime(file);

                    if (writeTime > lastWrite)
                    {
                        lastWrite = writeTime;
                    }
                }

                return (DateTime.Now - lastWrite).TotalDays > maxAgeDays;
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage($"WikiMaster.IsDividendsBaseStale error: {error}", LogMessageType.Error);
                return false;
            }
        }

        private static string FindDividendsUpdater(string baseDir)
        {
            try
            {
                string localUpdater = Path.GetFullPath(Path.Combine(baseDir, "DividendsUpdater.exe"));

                if (File.Exists(localUpdater))
                {
                    return localUpdater;
                }

                string testsDir = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "Tests"));

                if (!Directory.Exists(testsDir))
                {
                    return string.Empty;
                }

                string[] files = Directory.GetFiles(testsDir, "DividendsUpdater.exe", SearchOption.AllDirectories);
                return files.Length > 0 ? files[0] : string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        #endregion

        #region Securities

        /// <summary>
        /// Get securities from MOEX ISS connector wiki.
        /// Returns empty result on error.
        /// </summary>
        public static WikiSecurityListResult GetSecuritiesMoexIss(string filter = null)
        {
            try
            {
                return CallSecuritiesApi("wiki_securities_moex_iss", filter, false);
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage($"WikiMaster.GetSecuritiesMoexIss({filter}) error: {error}", LogMessageType.Error);
                return new WikiSecurityListResult
                {
                    securities = new List<JsonElement>(),
                    count = 0,
                    connector = "MoexDataServer",
                    collected_at = null
                };
            }
        }

        /// <summary>
        /// Get securities from TInvest connector wiki.
        /// Returns empty result on error.
        /// </summary>
        public static WikiSecurityListResult GetSecuritiesTInvest(string filter = null)
        {
            try
            {
                return CallSecuritiesApi("wiki_securities_tinvest", filter, false);
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage($"WikiMaster.GetSecuritiesTInvest({filter}) error: {error}", LogMessageType.Error);
                return new WikiSecurityListResult
                {
                    securities = new List<JsonElement>(),
                    count = 0,
                    connector = "TInvest",
                    collected_at = null
                };
            }
        }

        /// <summary>
        /// Get securities from Alor connector wiki.
        /// Returns empty result on error.
        /// </summary>
        public static WikiSecurityListResult GetSecuritiesAlor(string filter = null)
        {
            try
            {
                return CallSecuritiesApi("wiki_securities_alor", filter, false);
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage($"WikiMaster.GetSecuritiesAlor({filter}) error: {error}", LogMessageType.Error);
                return new WikiSecurityListResult
                {
                    securities = new List<JsonElement>(),
                    count = 0,
                    connector = "Alor",
                    collected_at = null
                };
            }
        }

        /// <summary>
        /// Get securities from QScalp connector wiki.
        /// Returns empty result on error.
        /// </summary>
        public static WikiSecurityListResult GetSecuritiesQScalp(string filter = null)
        {
            try
            {
                return CallSecuritiesApi("wiki_securities_qscalp", filter, false);
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage($"WikiMaster.GetSecuritiesQScalp({filter}) error: {error}", LogMessageType.Error);
                return new WikiSecurityListResult
                {
                    securities = new List<JsonElement>(),
                    count = 0,
                    connector = "QscalpMarketDepth",
                    collected_at = null
                };
            }
        }

        /// <summary>
        /// Search securities across all connector wiki files by name, ticker or description.
        /// Returns empty result on error.
        /// </summary>
        public static WikiSecurityMappingResult GetSecuritiesMapping(string query, string connector = null, int? limit = null, bool exact = false)
        {
            try
            {
                Dictionary<string, object> parameters = new Dictionary<string, object>
                {
                    { "query", query },
                    { "exact", exact },
                    { "refresh", false }
                };

                if (!string.IsNullOrWhiteSpace(connector))
                {
                    parameters["connector"] = connector;
                }

                if (limit.HasValue)
                {
                    parameters["limit"] = limit.Value;
                }

                return CallSecuritiesApi<WikiSecurityMappingResult>("wiki_securities_mapping_info", parameters);
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage($"WikiMaster.GetSecuritiesMapping({query}) error: {error}", LogMessageType.Error);
                return new WikiSecurityMappingResult
                {
                    query = query ?? string.Empty,
                    total = 0,
                    results = new List<WikiSecurityMappingItem>()
                };
            }
        }

        #endregion

        #region Funding

        /// <summary>
        /// Get settled funding history of a security from the local base (Wiki/Funding).
        /// Returns an empty result on error.
        /// </summary>
        public static WikiFundingHistory GetFundingHistory(string securityName, string exchange, DateTime? dateFrom = null, DateTime? dateTo = null, int limit = 500)
        {
            securityName = NormalizeTicker(securityName);

            try
            {
                Dictionary<string, object> parameters = new Dictionary<string, object>
                {
                    { "security_name", securityName },
                    { "exchange", exchange },
                    { "limit", limit },
                    { "refresh", false }
                };

                if (dateFrom.HasValue)
                {
                    parameters["date_from"] = dateFrom.Value.ToString("O");
                }

                if (dateTo.HasValue)
                {
                    parameters["date_to"] = dateTo.Value.ToString("O");
                }

                return CallFundingApi<WikiFundingHistory>("wiki_funding_get_history", parameters);
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage($"WikiMaster.GetFundingHistory({securityName}, {exchange}) error: {error}", LogMessageType.Error);
                return new WikiFundingHistory
                {
                    exchange = exchange ?? string.Empty,
                    security_name = securityName ?? string.Empty,
                    currency = string.Empty,
                    count = 0,
                    events = new List<WikiFundingEvent>()
                };
            }
        }

        /// <summary>
        /// Computes the average settled funding rate over the last events of a security.
        /// Skips events without a rate (MOEX) and Binance "Special" events, and only considers
        /// events not later than asOfUtc. Returns has_value=false when there are fewer valid events
        /// than minCount. The rate is the raw stored rate (fraction, not percent).
        /// Считает среднюю settled-ставку фандинга по последним событиям инструмента. Пропускает события
        /// без ставки (MOEX) и Binance "Special", учитывает только события не позже asOfUtc.
        /// has_value=false при меньшем числе валидных событий, чем minCount. Ставка — сырая (доля, не процент).
        /// </summary>
        public static WikiFundingAverage GetFundingAverageRate(string securityName, string exchange, int count, int minCount, DateTime? asOfUtc = null)
        {
            securityName = NormalizeTicker(securityName);

            try
            {
                string root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Wiki", "Funding");

                if (string.Equals(exchange, "MOEX", StringComparison.OrdinalIgnoreCase))
                {
                    MoexFundingFile file = new MoexFundingStore(root).Load(securityName);
                    return CalculateFundingAverage(file?.Events, e => e.EventTimeUtc, e => e.FundingRate,
                        null, securityName, exchange, count, minCount, asOfUtc);
                }

                if (string.Equals(exchange, "Bybit", StringComparison.OrdinalIgnoreCase))
                {
                    BybitFundingFile file = new BybitFundingStore(root).Load(securityName);
                    return CalculateFundingAverage(file?.Events, e => e.EventTimeUtc, e => e.FundingRate,
                        null, securityName, exchange, count, minCount, asOfUtc);
                }

                if (string.Equals(exchange, "Binance", StringComparison.OrdinalIgnoreCase))
                {
                    BinanceFundingFile file = new BinanceFundingStore(root).Load(securityName);
                    return CalculateFundingAverage(file?.Events, e => e.EventTimeUtc, e => e.FundingRate,
                        e => e.RateType == "Special", securityName, exchange, count, minCount, asOfUtc);
                }

                return new WikiFundingAverage
                {
                    exchange = exchange ?? string.Empty,
                    security_name = securityName ?? string.Empty,
                    average_rate = 0,
                    average_rate_percent = 0,
                    count = 0,
                    has_value = false,
                    last_event_time_utc = string.Empty
                };
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage($"WikiMaster.GetFundingAverageRate({securityName}, {exchange}) error: {error}", LogMessageType.Error);
                return new WikiFundingAverage
                {
                    exchange = exchange ?? string.Empty,
                    security_name = securityName ?? string.Empty,
                    average_rate = 0,
                    average_rate_percent = 0,
                    count = 0,
                    has_value = false,
                    last_event_time_utc = string.Empty
                };
            }
        }

        public static WikiFundingTimes GetFundingTimes(string securityName, string exchange, DateTime asOfUtc, StartProgram startProgram)
        {
            securityName = NormalizeTicker(securityName);

            try
            {
                string root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Wiki", "Funding");

                if (string.Equals(exchange, "MOEX", StringComparison.OrdinalIgnoreCase))
                {
                    MoexFundingFile file = new MoexFundingStore(root).Load(securityName);

                    if (startProgram == StartProgram.IsOsTrader)
                    {
                        return ToLiveTimes(file?.PreviousFundingTimeUtc, file?.NextFundingTimeUtc, file?.FundingIntervalMinutes);
                    }

                    return CalculateHistoricalTimes(file?.Events, e => e.EventTimeUtc, asOfUtc);
                }

                if (string.Equals(exchange, "Bybit", StringComparison.OrdinalIgnoreCase))
                {
                    BybitFundingFile file = new BybitFundingStore(root).Load(securityName);

                    if (startProgram == StartProgram.IsOsTrader)
                    {
                        return ToLiveTimes(file?.PreviousFundingTimeUtc, file?.NextFundingTimeUtc, file?.FundingIntervalMinutes);
                    }

                    return CalculateHistoricalTimes(file?.Events, e => e.EventTimeUtc, asOfUtc);
                }

                if (string.Equals(exchange, "Binance", StringComparison.OrdinalIgnoreCase))
                {
                    BinanceFundingFile file = new BinanceFundingStore(root).Load(securityName);

                    if (startProgram == StartProgram.IsOsTrader)
                    {
                        return ToLiveTimes(file?.PreviousFundingTimeUtc, file?.NextFundingTimeUtc, file?.FundingIntervalMinutes);
                    }

                    return CalculateHistoricalTimes(file?.Events, e => e.EventTimeUtc, asOfUtc);
                }

                return new WikiFundingTimes();
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage($"WikiMaster.GetFundingTimes({securityName}, {exchange}) error: {error}", LogMessageType.Error);
                return new WikiFundingTimes();
            }
        }

        public static decimal? GetCurrentFundingRatePercent(string securityName, string exchange, StartProgram startProgram)
        {
            if (startProgram != StartProgram.IsOsTrader)
            {
                return null;
            }

            securityName = NormalizeTicker(securityName);

            try
            {
                string root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Wiki", "Funding");

                if (string.Equals(exchange, "MOEX", StringComparison.OrdinalIgnoreCase))
                {
                    return new MoexFundingStore(root).Load(securityName)?.CurrentFundingRatePercent;
                }

                if (string.Equals(exchange, "Bybit", StringComparison.OrdinalIgnoreCase))
                {
                    return new BybitFundingStore(root).Load(securityName)?.CurrentFundingRatePercent;
                }

                if (string.Equals(exchange, "Binance", StringComparison.OrdinalIgnoreCase))
                {
                    return new BinanceFundingStore(root).Load(securityName)?.CurrentFundingRatePercent;
                }

                return null;
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage($"WikiMaster.GetCurrentFundingRatePercent({securityName}, {exchange}) error: {error}", LogMessageType.Error);
                return null;
            }
        }

        private static WikiFundingTimes ToLiveTimes(DateTimeOffset? previous, DateTimeOffset? next, int? interval)
        {
            return new WikiFundingTimes
            {
                PreviousFundingTimeUtc = previous,
                NextFundingTimeUtc = next,
                FundingIntervalMinutes = interval
            };
        }

        private static WikiFundingTimes CalculateHistoricalTimes<T>(List<T> events,
            Func<T, DateTimeOffset> getEventTimeUtc, DateTime asOfUtc)
        {
            WikiFundingTimes result = new WikiFundingTimes();

            if (events == null || events.Count == 0)
            {
                return result;
            }

            DateTimeOffset asOf = new DateTimeOffset(DateTime.SpecifyKind(asOfUtc, DateTimeKind.Utc));

            // Events are stored sorted by EventTimeUtc (FundingUpdateService sorts before saving).
            // Binary search replaces copying and sorting the whole list on every call.
            int left = 0;
            int right = events.Count;

            while (left < right)
            {
                int mid = left + (right - left) / 2;

                if (getEventTimeUtc(events[mid]) <= asOf)
                {
                    left = mid + 1;
                }
                else
                {
                    right = mid;
                }
            }

            int firstAfterAsOf = left;
            DateTimeOffset firstTime = getEventTimeUtc(events[0]);
            DateTimeOffset lastTime = getEventTimeUtc(events[events.Count - 1]);

            if (firstAfterAsOf > 0)
            {
                result.PreviousFundingTimeUtc = getEventTimeUtc(events[firstAfterAsOf - 1]);
            }

            if (firstAfterAsOf < events.Count)
            {
                result.NextFundingTimeUtc = getEventTimeUtc(events[firstAfterAsOf]);
            }

            if (result.PreviousFundingTimeUtc != null && result.NextFundingTimeUtc != null)
            {
                result.FundingIntervalMinutes = PositiveMinutes(result.NextFundingTimeUtc.Value - result.PreviousFundingTimeUtc.Value);
            }
            else if (events.Count >= 2 && result.NextFundingTimeUtc == null)
            {
                result.FundingIntervalMinutes = PositiveMinutes(lastTime - getEventTimeUtc(events[events.Count - 2]));
            }
            else if (events.Count >= 2)
            {
                result.FundingIntervalMinutes = PositiveMinutes(getEventTimeUtc(events[1]) - firstTime);
            }

            return result;
        }

        private static int? PositiveMinutes(TimeSpan value)
        {
            if (value.TotalMinutes <= 0 || value.TotalMinutes > int.MaxValue)
            {
                return null;
            }

            return (int)Math.Round(value.TotalMinutes);
        }

        private static WikiFundingAverage CalculateFundingAverage<T>(List<T> events,
            Func<T, DateTimeOffset> getEventTimeUtc, Func<T, decimal?> getFundingRate,
            Func<T, bool> isSpecial, string securityName, string exchange,
            int count, int minCount, DateTime? asOfUtc) where T : class
        {
            WikiFundingAverage result = new WikiFundingAverage
            {
                exchange = exchange ?? string.Empty,
                security_name = securityName ?? string.Empty,
                average_rate = 0,
                average_rate_percent = 0,
                count = 0,
                has_value = false,
                last_event_time_utc = string.Empty
            };

            if (events == null || events.Count == 0)
            {
                return result;
            }

            DateTime? asOfValueUtc = asOfUtc.HasValue
                ? new DateTimeOffset(asOfUtc.Value).UtcDateTime
                : (DateTime?)null;
            int lastIndex = events.Count - 1;

            if (asOfValueUtc.HasValue)
            {
                int left = 0;
                int right = events.Count;

                while (left < right)
                {
                    int mid = left + (right - left) / 2;

                    if (getEventTimeUtc(events[mid]).UtcDateTime <= asOfValueUtc.Value)
                    {
                        left = mid + 1;
                    }
                    else
                    {
                        right = mid;
                    }
                }

                lastIndex = left - 1;

                if (lastIndex < 0)
                {
                    return result;
                }
            }

            int firstIndex = Math.Max(0, lastIndex + 1 - FundingAverageMaxLimit);
            int capacity = Math.Max(0, Math.Min(count, lastIndex - firstIndex + 1));
            List<decimal> values = new List<decimal>(capacity);
            int validCount = 0;
            string lastEventTimeUtc = string.Empty;

            for (int i = lastIndex; i >= firstIndex; i--)
            {
                T fundingEvent = events[i];

                if (fundingEvent == null)
                {
                    continue;
                }

                decimal? fundingRate = getFundingRate(fundingEvent);

                if (fundingRate == null)
                {
                    continue;
                }

                if (isSpecial != null && isSpecial(fundingEvent))
                {
                    continue;
                }

                if (validCount == 0)
                {
                    lastEventTimeUtc = getEventTimeUtc(fundingEvent).ToString("O");
                }

                validCount++;

                if (values.Count < count)
                {
                    values.Add(fundingRate.Value);
                }

                if (values.Count >= count && validCount >= minCount)
                {
                    break;
                }
            }

            if (validCount < minCount || values.Count == 0)
            {
                return result;
            }

            decimal sum = 0;

            for (int i = 0; i < values.Count; i++)
            {
                sum += values[i];
            }

            result.average_rate = sum / values.Count;
            result.average_rate_percent = result.average_rate * 100;
            result.count = values.Count;
            result.has_value = true;
            result.last_event_time_utc = lastEventTimeUtc;

            return result;
        }

        #endregion

        #region Private methods

        private static T CallDividendsApi<T>(string method, Dictionary<string, object> parameters)
        {
            McpJsonRpcResponse response = ExecuteApiCall(DividendsApi, method, parameters);
            return DeserializeResult<T>(response);
        }

        private static WikiSecurityListResult CallSecuritiesApi(string method, string filter, bool refresh)
        {
            Dictionary<string, object> parameters = new Dictionary<string, object>
            {
                { "refresh", refresh }
            };

            if (!string.IsNullOrWhiteSpace(filter))
            {
                parameters["filter"] = filter;
            }

            McpJsonRpcResponse response = ExecuteApiCall(SecuritiesApi, method, parameters);
            return DeserializeResult<WikiSecurityListResult>(response);
        }

        private static T CallSecuritiesApi<T>(string method, Dictionary<string, object> parameters)
        {
            McpJsonRpcResponse response = ExecuteApiCall(SecuritiesApi, method, parameters);
            return DeserializeResult<T>(response);
        }

        private static T CallFundingApi<T>(string method, Dictionary<string, object> parameters)
        {
            McpJsonRpcResponse response = ExecuteApiCall(FundingApi, method, parameters);
            return DeserializeResult<T>(response);
        }

        private static McpJsonRpcResponse ExecuteApiCall(WikiDividendsApi api, string method, Dictionary<string, object> parameters)
        {
            using JsonDocument document = JsonDocument.Parse(JsonSerializer.Serialize(parameters));

            McpJsonRpcRequest request = new McpJsonRpcRequest
            {
                JsonRpc = "2.0",
                Method = method,
                Params = document.RootElement,
                Id = Guid.NewGuid().ToString()
            };

            McpJsonRpcResponse response = api.Handle(request);

            if (response.Error != null)
            {
                throw new InvalidOperationException($"WikiMaster call '{method}' failed: {response.Error.Message}");
            }

            return response;
        }

        private static McpJsonRpcResponse ExecuteApiCall(WikiSecuritiesApi api, string method, Dictionary<string, object> parameters)
        {
            using JsonDocument document = JsonDocument.Parse(JsonSerializer.Serialize(parameters));

            McpJsonRpcRequest request = new McpJsonRpcRequest
            {
                JsonRpc = "2.0",
                Method = method,
                Params = document.RootElement,
                Id = Guid.NewGuid().ToString()
            };

            McpJsonRpcResponse response = api.Handle(request);

            if (response.Error != null)
            {
                throw new InvalidOperationException($"WikiMaster call '{method}' failed: {response.Error.Message}");
            }

            return response;
        }

        private static McpJsonRpcResponse ExecuteApiCall(WikiFundingApi api, string method, Dictionary<string, object> parameters)
        {
            using JsonDocument document = JsonDocument.Parse(JsonSerializer.Serialize(parameters));

            McpJsonRpcRequest request = new McpJsonRpcRequest
            {
                JsonRpc = "2.0",
                Method = method,
                Params = document.RootElement,
                Id = Guid.NewGuid().ToString()
            };

            McpJsonRpcResponse response = api.Handle(request);

            if (response.Error != null)
            {
                throw new InvalidOperationException($"WikiMaster call '{method}' failed: {response.Error.Message}");
            }

            return response;
        }

        private static string NormalizeTicker(string ticker)
        {
            if (string.IsNullOrWhiteSpace(ticker))
            {
                return string.Empty;
            }

            string normalized = ticker;

            if (normalized.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
            {
                normalized = normalized.Substring(0, normalized.Length - 4);
            }

            return normalized;
        }

        private static T DeserializeResult<T>(McpJsonRpcResponse response)
        {
            if (response.Result == null)
            {
                return default;
            }

            string json = JsonSerializer.Serialize(response.Result);
            return JsonSerializer.Deserialize<T>(json, SerializerOptions);
        }

        #endregion
    }

    #region Dividend models

    public class WikiDividendHistory
    {
        public string ticker { get; set; }
        public string date { get; set; }
        public string source { get; set; }
        public string last_updated { get; set; }
        public List<WikiDividendRecord> historical { get; set; }
        public int count { get; set; }
    }

    public class WikiDividendFuture
    {
        public string ticker { get; set; }
        public string date { get; set; }
        public string source { get; set; }
        public string last_updated { get; set; }
        public WikiDividendRecord future { get; set; }
    }

    public class WikiDividendPast
    {
        public string ticker { get; set; }
        public string date { get; set; }
        public string source { get; set; }
        public string last_updated { get; set; }
        public WikiDividendRecord past { get; set; }
    }

    public class WikiDividendSearch
    {
        public string ticker { get; set; }
        public string date { get; set; }
        public List<WikiDividendRecord> matches { get; set; }
        public int count { get; set; }
    }

    public class WikiDividendRecord
    {
        public int year { get; set; }
        public string registry_close_date { get; set; }
        public decimal dividend_amount { get; set; }
        public decimal dividend_yield { get; set; }
    }

    #endregion

    #region Funding models

    public class WikiFundingTimes
    {
        public DateTimeOffset? PreviousFundingTimeUtc { get; set; }

        public DateTimeOffset? NextFundingTimeUtc { get; set; }

        public int? FundingIntervalMinutes { get; set; }
    }

    public class WikiFundingHistory
    {
        public string exchange { get; set; }
        public string security_name { get; set; }
        public string currency { get; set; }
        public int count { get; set; }
        public List<WikiFundingEvent> events { get; set; }
    }

    public class WikiFundingEvent
    {
        public string event_time_utc { get; set; }
        public string trade_date { get; set; }
        public decimal swap_rate { get; set; }
        public decimal? settle_price { get; set; }
        public decimal? funding_rate { get; set; }
        public decimal? mark_price { get; set; }
        public string rate_type { get; set; }
    }

    public class WikiFundingAverage
    {
        public string exchange { get; set; }
        public string security_name { get; set; }
        public decimal average_rate { get; set; }
        public decimal average_rate_percent { get; set; }
        public int count { get; set; }
        public bool has_value { get; set; }
        public string last_event_time_utc { get; set; }
    }

    #endregion

    #region Security models

    public class WikiSecurityListResult
    {
        public List<JsonElement> securities { get; set; }
        public int count { get; set; }
        public string connector { get; set; }
        public string collected_at { get; set; }
    }

    public class WikiSecurityMappingResult
    {
        public string query { get; set; }
        public int total { get; set; }
        public List<WikiSecurityMappingItem> results { get; set; }
    }

    public class WikiSecurityMappingItem
    {
        public string connector { get; set; }
        public string connector_short { get; set; }
        public bool is_trading_supported { get; set; }
        public bool is_data_feed_supported { get; set; }
        public JsonElement security { get; set; }
    }

    #endregion
}
