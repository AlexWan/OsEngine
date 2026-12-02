/*
 *Your rights to use the code are governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 *Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using Newtonsoft.Json;
using OsEngine.Entity;
using OsEngine.Logging;
using OsEngine.Market.Servers.BybitData.Entity;
using OsEngine.Market.Servers.Entity;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;


namespace OsEngine.Market.Servers.BybitData
{
    internal class BybitDataServer : AServer
    {
        public BybitDataServer()
        {
            BybitDataServerRealization realization = new BybitDataServerRealization();
            ServerRealization = realization;
            NeedToHideParameters = true;
        }
    }

    public class BybitDataServerRealization : IServerRealization
    {
        #region 1 Constructor, Status, Connection

        private const string TempRoot = @"Data\Temp\BybitDataTempFiles\";

        private static readonly TimeSpan StaleRunAge = TimeSpan.FromMinutes(60);

        // BUG-0733: every transport wait below is bounded. Static mutable, NOT readonly: .NET 10 reflection
        // refuses initonly static fields (FieldAccessException, proven by RED pin P0), and the loopback
        // stall-robot stand must override these caps to seconds. Production assigns them at type init only.
        private static TimeSpan HttpHeadTimeout = TimeSpan.FromSeconds(30);
        private static TimeSpan DownloadTimeout = TimeSpan.FromMinutes(10);
        private static TimeSpan GateTimeout = TimeSpan.FromSeconds(30);

        public BybitDataServerRealization()
        {
            ServerStatus = ServerConnectStatus.Disconnect;

            if (!Directory.Exists(TempRoot))
            {
                Directory.CreateDirectory(TempRoot);
            }
            else
            {
                PurgeStaleRuns();
            }
        }

        // leftover run_* folders from interrupted runs, older than StaleRunAge.
        // younger run_* may belong to a live run of another instance - skip.
        // never throws: runs from ctor before LogMessageEvent is wired (B1 review-20261109-001)
        private void PurgeStaleRuns()
        {
            try
            {
                foreach (string dir in Directory.GetDirectories(TempRoot, "run_*"))
                {
                    string[] files = Directory.GetFiles(dir, "*.*", SearchOption.AllDirectories);

                    DateTime newest;
                    if (files.Length == 0)
                    {
                        newest = Directory.GetLastWriteTime(dir);
                    }
                    else
                    {
                        newest = File.GetLastWriteTime(files[0]);
                        foreach (string file in files)
                        {
                            DateTime writeTime = File.GetLastWriteTime(file);
                            if (writeTime > newest)
                            {
                                newest = writeTime;
                            }
                        }
                    }

                    if (DateTime.Now - newest <= StaleRunAge)
                    {
                        continue;
                    }

                    try
                    {
                        Directory.Delete(dir, true);
                    }
                    catch (IOException ex)
                    {
                        SendLogMessage("Purge skipped busy run_ folder: " + Path.GetFileName(dir) + " " + ex.Message, LogMessageType.System);
                    }
                }
            }
            catch (Exception ex)
            {
                // UnauthorizedAccessException (read-only files inside run_), DirectoryNotFoundException
                // (race of two purges) — purge never breaks server construction, skip round only
                SendLogMessage("Purge aborted: " + ex.Message, LogMessageType.System);
            }
        }

        public void Connect(WebProxy proxy)
        {
            ConfigureHttpClientForString();

            // BUG-0733: bounded probe. Was an unguarded .Result: a transport throw escaped Connect
            // and broke the reconnect cycle of the host.
            try
            {
                using CancellationTokenSource cts = new CancellationTokenSource(HttpHeadTimeout);
                using HttpResponseMessage response = _httpClient.GetAsync(_mainFtpUrl, cts.Token).GetAwaiter().GetResult();

                if (response.StatusCode == HttpStatusCode.OK)
                {

                    ServerStatus = ServerConnectStatus.Connect;
                    ConnectEvent?.Invoke();
                }
                else
                {
                    SendLogMessage($"Connect server error: {response.StatusCode}", LogMessageType.Error);
                }
            }
            catch (Exception ex)
            {
                // No ConnectEvent emulation on failure: state stays Disconnect, host reconnects.
                SendLogMessage("Connect server error: " + ex.Message, LogMessageType.Error);
            }
        }

        public void Dispose()
        {
            if (ServerStatus != ServerConnectStatus.Disconnect)
            {
                ServerStatus = ServerConnectStatus.Disconnect;
                DisconnectEvent?.Invoke();
            }
        }

        public ServerType ServerType
        {
            get { return ServerType.BybitData; }
        }

        public ServerConnectStatus ServerStatus { get; set; }

        public event Action ConnectEvent;

        public event Action DisconnectEvent;

        public event Action ForceCheckOrdersAfterReconnectEvent { add { } remove { } }

        public bool IsCompletelyDeleted { get; set; }

        #endregion

        #region 2 Properties

        public DateTime ServerTime { get; set; }

        public List<IServerParameter> ServerParameters { get; set; }

        private readonly HttpClient _httpClient = new HttpClient(new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        });

        private string _mainFtpUrl = "https://public.bybit.com/";

        #endregion

        #region 3 Securities

        List<Security> _securities = new List<Security>();

        // reload не должен дописывать в список дубли — это бесконечная память; ключ тройной
        // (NameId|Name|NameClass), как матчит слияние бумаг в AServer
        private readonly HashSet<string> _knownSecurityKeys = new HashSet<string>();

        private static string SecurityKey(Security security)
        {
            return security.NameId + "|" + security.Name + "|" + security.NameClass;
        }

        public void GetSecurities()
        {
            SendLogMessage("Downloading the list of securities...", LogMessageType.System);

            // набор ключей перестраивается от текущего списка на каждом входе, чтобы
            // повторная загрузка не добавляла дубли
            _knownSecurityKeys.Clear();

            for (int i = 0; i < _securities.Count; i++)
            {
                _knownSecurityKeys.Add(SecurityKey(_securities[i]));
            }

            string[] secCategories = { "spot", "linear", "inverse" };

            for (int i = 0; i < secCategories.Length; i++)
            {
                GetSecuritiesByCategory(secCategories[i]);
            }

            if (_securities.Count > 0)
            {
                SendLogMessage($"{_securities.Count} securities loaded", LogMessageType.System);
            }

            SecurityEvent?.Invoke(_securities);
        }

        private void GetSecuritiesByCategory(string category)
        {
            try
            {
                Dictionary<string, object> parametrs = new Dictionary<string, object>();
                parametrs.Add("limit", "1000");
                parametrs.Add("category", category);

                // BUG-0578: итерация по nextPageCursor до пустого курсора. Первый запрос — без cursor.
                int pageCount = 0;
                const int MaxPages = 20;
                HashSet<string> seenCursors = new HashSet<string>();
                string nextCursor = "";

                while (true)
                {
                    if (pageCount > 0)
                    {
                        parametrs["cursor"] = nextCursor;
                    }
                    pageCount++;

                    HttpResponseMessage responseMessage = CreatePublicQuery(parametrs, HttpMethod.Get, "/v5/market/instruments-info");
                    if (responseMessage == null)
                    {
                        SendLogMessage($"Securities error. category={category}, page={pageCount}: no http response", LogMessageType.Error);
                        break;
                    }
                    // BUG-0733: CT overload replaces bare .Result, bounded at HttpHeadTimeout
                    using CancellationTokenSource cts = new CancellationTokenSource(HttpHeadTimeout);
                    string response_msg = responseMessage.Content.ReadAsStringAsync(cts.Token).GetAwaiter().GetResult();

                    // BUG-0578 постоянные page-логи: пагинация и любая обрезка должны быть видны в логе движка
                    SendLogMessage($"Securities page category={category} http={(int)responseMessage.StatusCode} bytes={response_msg.Length} request_no={pageCount}", LogMessageType.System);

                    if (responseMessage.StatusCode != HttpStatusCode.OK)
                    {
                        SendLogMessage($"Securities error. category={category}, page={pageCount}. Code: {responseMessage.StatusCode} || msg: {response_msg}", LogMessageType.Error);
                        break;
                    }

                    ByBitDataResponse<ListSymbols> responseSymbols = JsonConvert.DeserializeObject<ByBitDataResponse<ListSymbols>>(response_msg);
                    if (responseSymbols == null)
                    {
                        SendLogMessage($"Securities error. category={category}, page={pageCount}: response body is not a valid envelope", LogMessageType.Error);
                        break;
                    }
                    if (responseSymbols.retCode != "0" || responseSymbols.retMsg != "OK")
                    {
                        SendLogMessage($"Securities downloading error. category={category}, page={pageCount}. Code: {responseSymbols.retCode}\n"
                            + $"Message: {responseSymbols.retMsg}", LogMessageType.Error);
                        break;
                    }
                    if (responseSymbols.result == null || responseSymbols.result.list == null)
                    {
                        SendLogMessage($"Securities error. category={category}, page={pageCount}: result is null or list is null in envelope", LogMessageType.Error);
                        break;
                    }

                    string pageCursorRaw = responseSymbols.result.nextPageCursor;
                    string pageCursor = pageCursorRaw ?? "";
                    string cursorState = pageCursorRaw == null
                        ? "NULL"
                        : pageCursor.Length == 0 ? "EMPTY" : $"NONEMPTY len={pageCursorRaw.Length}";
                    SendLogMessage($"Securities page category={category} request_no={pageCount} list_count={responseSymbols.result.list.Count} cursor={cursorState}", LogMessageType.System);

                    if (pageCursor.Length > 0 && seenCursors.Contains(pageCursor))
                    {
                        SendLogMessage($"Securities pagination error. category={category}: API repeated cursor at page={pageCount}. Duplicate page not loaded, loaded pages kept", LogMessageType.Error);
                        break;
                    }

                    ConvertSecurities(responseSymbols, category);

                    SendLogMessage($"Securities page category={category} request_no={pageCount} added, total_loaded={_securities.Count}", LogMessageType.System);

                    if (pageCursor.Length == 0)
                    {
                        break;
                    }
                    if (pageCount >= MaxPages)
                    {
                        SendLogMessage($"Securities pagination error. category={category}: page cap {MaxPages} reached, cursor still set. Loaded pages kept", LogMessageType.Error);
                        break;
                    }
                    seenCursors.Add(pageCursor);
                    nextCursor = pageCursor;
                }

                SendLogMessage($"Securities category={category}: pages={pageCount}, total_loaded={_securities.Count}", LogMessageType.System);
            }
            catch (Exception ex)
            {
                SendLogMessage($"Securities request error. {ex.Message} {ex.StackTrace}", LogMessageType.Error);
            }
        }

        private void ConvertSecurities(ByBitDataResponse<ListSymbols> symbols, string category)
        {
            try
            {
                int fixedTrading = 0;   // FIX-0578
                int fixedAdded = 0;     // FIX-0578
                int fixedSkipped = 0;   // FIX-0578
                int fixedVisited = 0;   // FIX-0578: real loop iterations, not list.Count echo
                int fixedStepPrice = 0; // FIX-0578: real non-zero step counts on added securities
                int fixedStepCost = 0;  // FIX-0578
                int fixedStepVol = 0;   // FIX-0578
                List<string> fixedSkipLoges = new List<string>(); // FIX-0578: emitted after the loop (bulk-skip spam guard)

                // FIX-0578: was "Count - 1" — the last instrument of every category was dropped
                for (int i = 0; i < symbols.result.list.Count; i++)
                {
                    Symbol oneSec = symbols.result.list[i];
                    fixedVisited++;

                    if (oneSec.status.ToLower() == "trading")
                    {
                        fixedTrading++;

                        // FIX-0578 (M1): nested filter objects can be null and step strings can be
                        // empty or malformed. Bad data must skip THIS symbol with its name logged and
                        // continue the loop: the outer try/catch would abort the whole category.
                        // qtyStep absent (spot) falls back to basePrecision; qtyStep present but empty is bad data, no fallback (by TZ).
                        string tickSize = oneSec.priceFilter?.tickSize;
                        string qtyStep = oneSec.lotSizeFilter?.qtyStep;
                        string basePrecision = oneSec.lotSizeFilter?.basePrecision;

                        bool tickOk = TryParseStep(tickSize, out decimal priceStep);
                        bool volOk = TryParseStep(qtyStep != null ? qtyStep : basePrecision, out decimal volumeStep);

                        if (!tickOk || !volOk)
                        {
                            fixedSkipped++;
                            fixedSkipLoges.Add($"FIX-0578 skip {oneSec.symbol}: tickSize={FmtStep(tickSize)} qtyStep={FmtStep(qtyStep)} basePrecision={FmtStep(basePrecision)}");
                            continue;
                        }

                        Security security = new Security();
                        security.NameFull = oneSec.symbol;

                        if (category == "linear"
                            || category == "inverse")
                        {
                            security.SecurityType = SecurityType.Futures;
                        }
                        else
                        {
                            security.SecurityType = SecurityType.CurrencyPair;
                        }

                        if (category == "spot")
                        {
                            security.Name = oneSec.symbol;
                            security.NameId = oneSec.symbol;
                            security.NameClass = "Spot_" + oneSec.quoteCoin;
                        }
                        else if (category == "linear")
                        {
                            security.Name = oneSec.symbol + ".P";
                            security.NameId = oneSec.symbol + ".P";

                            if (security.NameFull.EndsWith("PERP"))
                            {
                                security.NameClass = oneSec.contractType + "_USDC";
                            }
                            else
                            {
                                security.NameClass = oneSec.contractType;
                            }

                        }
                        else if (category == "inverse")
                        {
                            security.Name = oneSec.symbol + ".I";
                            security.NameId = oneSec.symbol + ".I";
                            security.NameClass = oneSec.contractType;
                        }
                        else
                        {
                            security.NameClass = oneSec.contractType;
                        }

                        // FIX-0578: real steps from instruments-info (was hardcoded 0, VolumeStep unset).
                        // Linear contract in OsEngine is 1 base unit (Lot=1), so one price step costs one tickSize.
                        security.PriceStep = priceStep;
                        security.PriceStepCost = priceStep;
                        security.VolumeStep = volumeStep;
                        security.State = SecurityStateType.Activ;
                        security.Exchange = ServerType.Bybit.ToString();
                        security.Lot = 1;

                        if (!_knownSecurityKeys.Add(SecurityKey(security)))
                        {
                            continue; // дубль из предыдущего цикла загрузки
                        }

                        _securities.Add(security);
                        fixedAdded++;
                        fixedStepPrice += security.PriceStep > 0 ? 1 : 0;
                        fixedStepCost += security.PriceStepCost > 0 ? 1 : 0;
                        fixedStepVol += security.VolumeStep > 0 ? 1 : 0;
                    }
                }

                // FIX-0578: skip log entries are emitted after the loop — N bad symbols must not spam mid-loop
                for (int s = 0; s < fixedSkipLoges.Count; s++)
                {
                    SendLogMessage(fixedSkipLoges[s], LogMessageType.System);
                }

                // FIX-0578: retest-readable evidence per category — visited is the real iteration counter (off-by-one gone)
                SendLogMessage($"FIX-0578 counters category={category} list.Count={symbols.result.list.Count} visited={fixedVisited} trading={fixedTrading} added={fixedAdded} skipped={fixedSkipped}",
                    LogMessageType.System);
                // FIX-0578: step counts read back from Security fields of added securities (real, not the added counter)
                SendLogMessage($"FIX-0578 steps category={category} priceStep_nonzero={fixedStepPrice} priceStepCost_nonzero={fixedStepCost} volumeStep_nonzero={fixedStepVol}",
                    LogMessageType.System);
            }
            catch (Exception ex)
            {
                SendLogMessage($"Securities convert error. {ex.Message} {ex.StackTrace}", LogMessageType.Error);
            }
        }

        // FIX-0578: Bybit returns steps as strings; missing/empty/zero/malformed => false (caller skips the symbol with its name logged)
        private static bool TryParseStep(string value, out decimal step)
        {
            step = 0;
            return decimal.TryParse(value, System.Globalization.NumberStyles.Float,
                       System.Globalization.CultureInfo.InvariantCulture, out step)
                && step > 0;
        }

        // FIX-0578: distinguishes absent key from empty string in skip logs
        private static string FmtStep(string value)
        {
            if (value == null)
            {
                return "<absent>";
            }
            if (value.Length == 0)
            {
                return "''";
            }
            return "'" + value + "'";
        }

        public event Action<List<Security>> SecurityEvent;

        #endregion

        #region 4 Portfolios

        private List<Portfolio> _myPortfolios = new List<Portfolio>();

        public void GetPortfolios()
        {
            Portfolio newPortfolio = new Portfolio();
            newPortfolio.Number = "BybitData Virtual Portfolio";
            newPortfolio.ValueCurrent = 1;
            _myPortfolios.Add(newPortfolio);

            if (_myPortfolios.Count != 0)
            {
                PortfolioEvent?.Invoke(_myPortfolios);
            }
        }

        public event Action<List<Portfolio>> PortfolioEvent;
        #endregion

        #region 5 Data

        public List<Candle> GetCandleDataToSecurity(Security security, TimeFrameBuilder timeFrameBuilder, DateTime startTime, DateTime endTime, DateTime actualTime)
        {
            try
            {
                if (actualTime < startTime || actualTime > endTime)
                {
                    return null;
                }

                string category = "spot";

                if (security.Name.EndsWith(".P"))
                {
                    category = "linear";
                }
                else if (security.Name.EndsWith(".I"))
                {
                    category = "inverse";
                }

                Dictionary<string, object> parametrs = new Dictionary<string, object>();
                parametrs["category"] = category;
                parametrs["symbol"] = security.Name.Split('.')[0];
                parametrs["interval"] = timeFrameBuilder.TimeFrameTimeSpan.TotalMinutes.ToString();
                parametrs["limit"] = 1000;
                parametrs["start"] = TimeManager.GetTimeStampMilliSecondsToDateTime(startTime);
                parametrs["end"] = TimeManager.GetTimeStampMilliSecondsToDateTime(endTime);

                List<Candle> candles = new List<Candle>();

                do
                {
                    HttpResponseMessage responseMessage = RequestCandleHistoryWithRetries(parametrs, "/v5/market/kline");

                    if (responseMessage == null)
                    {
                        // BUG-0733 A1: single refusal from CreatePublicQuery (timeout / gate). Break keeps collected
                        // candles = partial series; this Error is the mandatory truncation signature - a cut
                        // page must not look like a complete load.
                        SendLogMessage($"Candle History error. No http response. symbol={security.Name}. Series truncated, loaded pages kept", LogMessageType.Error);
                        break;
                    }

                    using CancellationTokenSource cts = new CancellationTokenSource(HttpHeadTimeout);
                    string response_msg = responseMessage.Content.ReadAsStringAsync(cts.Token).GetAwaiter().GetResult();

                    if (responseMessage.StatusCode != HttpStatusCode.OK)
                    {
                        if (responseMessage.StatusCode != 0)
                        {
                            SendLogMessage($"Candle History error. Code: {responseMessage.StatusCode} || msg: {responseMessage.Content}", LogMessageType.Error);
                        }

                        break;
                    }

                    List<Candle> newCandles = GetListCandles(response_msg);

                    if (newCandles != null && newCandles.Count > 0)
                    {
                        candles.InsertRange(0, newCandles);

                        if (candles[0].TimeStart > startTime)
                        {
                            parametrs["end"] = TimeManager.GetTimeStampMilliSecondsToDateTime(candles[0].TimeStart.AddMinutes(timeFrameBuilder.TimeFrameTimeSpan.TotalMinutes * -1));
                        }
                        else
                        {
                            return candles;
                        }
                    }
                    else
                    {
                        break;
                    }

                } while (true);

                if (candles.Count > 0)
                {
                    return candles;
                }
            }
            catch (Exception ex)
            {
                SendLogMessage($"Candles request error. {ex.Message} {ex.StackTrace}", LogMessageType.Error);
            }

            return null;
        }

        private HttpResponseMessage RequestCandleHistoryWithRetries(Dictionary<string, object> parameters, string uri)
        {
            HttpResponseMessage responseMessage = null;

            for (int i = 0; i < 3; i++)
            {
                responseMessage = CreatePublicQuery(parameters, HttpMethod.Get, "/v5/market/kline");

                if (responseMessage == null)
                {
                    // BUG-0733 A1: null = transport timeout or gate refusal (CreatePublicQuery already logged it).
                    // Break WITHOUT the sleep-retry: a gate timeout is not 10006, 3x(timeout+sleep) would
                    // re-create the quasi-hang this fix removes.
                    break;
                }

                using CancellationTokenSource cts = new CancellationTokenSource(HttpHeadTimeout);
                string response_msg = responseMessage.Content.ReadAsStringAsync(cts.Token).GetAwaiter().GetResult();

                if (responseMessage.Content != null
                    && !response_msg.Contains("\"retCode\":10006"))
                {
                    break;
                }

                //SendLogMessage($"Rate limit exceeded (10006) for {uri}", LogMessageType.Error);
                Thread.Sleep(1000);
            }

            return responseMessage;
        }

        private List<Candle> GetListCandles(string candlesQuery)
        {
            List<Candle> candles = new List<Candle>();

            try
            {
                BybitDataCandlesResponse<List<string>> response = JsonConvert.DeserializeObject<BybitDataCandlesResponse<List<string>>>(candlesQuery);

                if (response != null
                        && response.retCode == "0"
                        && response.retMsg == "OK")
                {
                    for (int i = 0; i < response.result.list.Count; i++)
                    {
                        List<string> oneSec = response.result.list[i];

                        Candle candle = new Candle();

                        candle.TimeStart = DateTimeOffset.FromUnixTimeMilliseconds(long.Parse(oneSec[0].ToString())).UtcDateTime;
                        candle.Open = oneSec[1].ToString().ToDecimal();
                        candle.High = oneSec[2].ToString().ToDecimal();
                        candle.Low = oneSec[3].ToString().ToDecimal();
                        candle.Close = oneSec[4].ToString().ToDecimal();
                        candle.Volume = oneSec[5].ToString().ToDecimal();
                        candle.State = CandleState.Finished;

                        candles.Add(candle);
                    }

                    candles.Reverse();
                }
                else
                {
                    SendLogMessage($"GetListCandles>. Candles error. Code: {response.retCode}\n"
                            + $"Message: {response.retMsg}", LogMessageType.Error);
                }
            }
            catch (Exception ex)
            {
                SendLogMessage($"GetListCandles>. Candles request error. {ex.Message} {ex.StackTrace}", LogMessageType.Error);
                return new List<Candle>();
            }
            return candles;
        }

        public List<Trade> GetTickDataToSecurity(Security security, DateTime startTime, DateTime endTime, DateTime actualTime)
        {
            if (ServerStatus != ServerConnectStatus.Connect)
            {
                return null;
            }

            if (actualTime > endTime)
            {
                return null;
            }

            List<Trade> trades = new List<Trade>();

            string secGroup = "";

            if (security.SecurityType == SecurityType.CurrencyPair)
            {
                secGroup = "spot/";
            }
            else
            {
                secGroup = "trading/";
            }

            string runDir = null;

            try
            {
                runDir = TempRoot + "run_" + Path.GetRandomFileName() + @"\";
                Directory.CreateDirectory(runDir);

                (List<string> archivesNames, DateTime earliest, DateTime latest) = ParseFilesByDate($"{_mainFtpUrl}{secGroup}{security.NameFull}/", startTime, endTime);

                if (archivesNames != null && (earliest != DateTime.MinValue || latest != DateTime.MinValue))
                {
                    string aboutDataMsg = string.Empty;

                    if (startTime < earliest)
                    {
                        startTime = earliest;

                        aboutDataMsg = $"The data on the {security.Name} starts from {earliest.ToShortDateString()} \n";
                    }

                    if (endTime > latest)
                    {
                        endTime = latest;

                        aboutDataMsg += $"The data on the {security.Name} ends on {latest.ToShortDateString()}";
                    }

                    if (aboutDataMsg != string.Empty)
                    {
                        SendLogMessage(aboutDataMsg, LogMessageType.System);
                    }
                }
                else
                {
                    SendLogMessage($"Error in getting the data period.", LogMessageType.Error);
                    return null;
                }

                for (int i = 0; i < archivesNames.Count; i++)
                {
                    string archivePath = $"{_mainFtpUrl}{secGroup}{security.NameFull}/{archivesNames[i]}";

                    string gzipArchivePath = DownloadGZipArchive(archivePath, runDir);

                    if (gzipArchivePath != null)
                    {
                        string csvFilePath = GetSCVFileFromArchive(gzipArchivePath, runDir);

                        if (csvFilePath == null)
                        {
                            SendLogMessage("Trades data downloading error: csv file path was null", LogMessageType.Error);
                            continue;
                        }

                        trades.AddRange(ParseCsvFileToTrades(csvFilePath, security));

                        SendLogMessage($"Load data. File: " + archivesNames[i], LogMessageType.System);

                        // B2 review-20261109-001: own files die per archive — temp peak O(1 archive), not O(range)
                        try
                        {
                            if (File.Exists(gzipArchivePath))
                            {
                                File.Delete(gzipArchivePath);
                            }
                        }
                        catch (Exception ex)
                        {
                            SendLogMessage("Per-archive gz cleanup skipped: " + ex.Message, LogMessageType.System);
                        }

                        try
                        {
                            if (File.Exists(csvFilePath))
                            {
                                File.Delete(csvFilePath);
                            }
                        }
                        catch (Exception ex)
                        {
                            SendLogMessage("Per-archive csv cleanup skipped: " + ex.Message, LogMessageType.System);
                        }
                    }
                    else
                    {
                        // BUG-0733: was System. A skipped day is now a signed failure (bounded download refusal,
                        // single attempt), the per-archive Error above carries the transport reason.
                        SendLogMessage($"No data. File: " + archivesNames[i], LogMessageType.Error);
                    }
                }

                if (trades.Count == 0)
                {
                    return null;
                }

                trades.Sort(CompareTradesByTime);

                return trades;
            }
            catch (Exception error)
            {
                SendLogMessage($"Trades data downloading error: {error}", LogMessageType.Error);
                return null;
            }
            finally
            {
                // insurance cleanup: per-archive deletes cover the normal path; this runs on exception, null-returns and empty result
                if (runDir != null)
                {
                    try
                    {
                        Directory.Delete(runDir, true);
                    }
                    catch (IOException ex)
                    {
                        SendLogMessage("Run temp folder cleanup failed (file busy): " + Path.GetFileName(runDir) + " " + ex.Message, LogMessageType.System);
                    }
                    catch (Exception ex)
                    {
                        SendLogMessage("Run temp folder cleanup error: " + ex, LogMessageType.Error);
                    }
                }
            }
        }

        private string DownloadGZipArchive(string path, string runDir)
        {
            try
            {
                string tempGzipPath = runDir + Path.GetRandomFileName();

                ConfigureHttpClientForFile();

                // BUG-0733: HeadersRead + streamed copy under one hard cap (DownloadTimeout). The old form
                // buffered the whole archive in RAM and CopyTo had no bound at all: a stalled body hung
                // the tick-loading thread forever. A cut transfer leaves a partial gz in runDir - the day
                // is skipped by the caller (one attempt per archive per run), the file dies in the purge.
                using CancellationTokenSource cts = new CancellationTokenSource(DownloadTimeout);

                using (HttpResponseMessage response = _httpClient.GetAsync(path, HttpCompletionOption.ResponseHeadersRead, cts.Token).GetAwaiter().GetResult())
                {
                    response.EnsureSuccessStatusCode();

                    using (Stream contentStream = response.Content.ReadAsStreamAsync(cts.Token).GetAwaiter().GetResult())

                    using (FileStream fileStream = new FileStream(tempGzipPath, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        contentStream.CopyToAsync(fileStream, 81920, cts.Token).GetAwaiter().GetResult();
                    }
                }

                return tempGzipPath;
            }
            catch (Exception ex)
            {
                SendLogMessage($"Couldn't upload zip archive. File: {Path.GetFileName(path)}\n" + ex, LogMessageType.Error);
                return null;
            }
        }

        private string GetSCVFileFromArchive(string tempGzipPath, string runDir)
        {
            ExtractGZip(tempGzipPath, runDir);

            // known deterministic path — never enumerate the folder (a leftover from another run must not be read)
            string csvFilePath = runDir + Path.GetFileName(tempGzipPath) + ".csv";

            if (!File.Exists(csvFilePath) || new FileInfo(csvFilePath).Length == 0)
            {
                SendLogMessage("The CSV file was not found in the archive", LogMessageType.Error);
                return null;
            }

            return csvFilePath;
        }

        public void ExtractGZip(string gzPath, string extractPath)
        {
            // csv name is derived from the archive — caller knows the path without enumerating the folder
            string csvFilePath = extractPath + Path.GetFileName(gzPath) + ".csv";

            try
            {
                using (FileStream originalFileStream = new FileStream(gzPath, FileMode.Open))
                using (FileStream decompressedFileStream = File.Create(csvFilePath))
                using (GZipStream decompressionStream = new GZipStream(originalFileStream, CompressionMode.Decompress))
                {
                    decompressionStream.CopyTo(decompressedFileStream);
                }
            }
            catch (Exception ex)
            {
                SendLogMessage($"Couldn't extract archive\n" + ex, LogMessageType.Error);

                // remove gz and the partial csv BEFORE the caller checks it; a throw here must not kill the run
                try
                {
                    if (File.Exists(gzPath))
                    {
                        File.Delete(gzPath);
                    }
                }
                catch (Exception deleteError)
                {
                    SendLogMessage("Couldn't delete broken archive: " + deleteError.Message, LogMessageType.System);
                }

                try
                {
                    if (File.Exists(csvFilePath))
                    {
                        File.Delete(csvFilePath);
                    }
                }
                catch (Exception deleteError)
                {
                    SendLogMessage("Couldn't delete partial csv after extraction failure: " + deleteError.Message, LogMessageType.System);
                }
            }
        }

        private (List<string>, DateTime, DateTime) ParseFilesByDate(string url, DateTime startTime, DateTime endTime)
        {
            ConfigureHttpClientForString();

            // BUG-0733: bounded listing fetch. Throw propagates to GetTickDataToSecurity (catch logs,
            // finally purges runDir); the day-skip path of the caller stays as is, one attempt per listing.
            string html;
            try
            {
                using CancellationTokenSource cts = new CancellationTokenSource(HttpHeadTimeout);
                html = _httpClient.GetStringAsync(url, cts.Token).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                SendLogMessage($"directory listing failed/timed out: {url} {ex.Message}", LogMessageType.Error);
                throw;
            }

            Regex regex = new Regex(@"<a href=""([^""]+)"">([^<]+)</a>");
            MatchCollection matches = regex.Matches(html);

            List<string> dailyFiles = new List<string>();
            List<DateTime> allDailyDates = new List<DateTime>();

            for (int i = 0; i < matches.Count; i++)
            {
                Match match = matches[i];
                if (match.Groups.Count < 3) continue;

                string fileName = match.Groups[1].Value;

                if (IsMonthlyFile(fileName))
                    continue;

                DateTime? date = ExtractDateFromFileName(fileName);
                if (date.HasValue)
                {
                    allDailyDates.Add(date.Value);

                    if (date.Value.Date >= startTime.Date && date.Value.Date <= endTime.Date)
                    {
                        dailyFiles.Add(fileName);
                    }
                }
            }

            if (allDailyDates.Count == 0)
            {
                return (new List<string>(), DateTime.MinValue, DateTime.MinValue);
            }

            DateTime earliestDate = allDailyDates[0];
            DateTime latestDate = allDailyDates[0];

            for (int i = 1; i < allDailyDates.Count; i++)
            {
                if (allDailyDates[i] < earliestDate)
                    earliestDate = allDailyDates[i];

                if (allDailyDates[i] > latestDate)
                    latestDate = allDailyDates[i];
            }

            return (dailyFiles, earliestDate, latestDate);
        }

        private bool IsMonthlyFile(string fileName)
        {
            Regex monthlyPattern = new Regex(@".*-\d{4}-\d{2}\.(csv\.gz|csv)");
            return monthlyPattern.IsMatch(fileName);
        }

        private DateTime? ExtractDateFromFileName(string fileName)
        {
            // ADAUSDT2021-03-18.csv.gz
            Regex datePattern = new Regex(@".*?(\d{4}-\d{2}-\d{2})\.");
            Match match = datePattern.Match(fileName);

            if (match.Success && match.Groups.Count > 1)
            {
                if (DateTime.TryParse(match.Groups[1].Value, out DateTime date))
                {
                    return date;
                }
            }

            return null;
        }

        private List<Trade> ParseCsvFileToTrades(string csvFilePath, Security security)
        {
            // SPOT day: id,timestamp,price,volume,side,rpi
            //  1,1756771201583,0.000009461,18057687,buy,0

            // FUT_Delivery: timestamp,symbol,side,size,price,tickDirection,trdMatchID,grossValue,homeNotional,foreignNotional
            //1741910443.7357,BTC-14MAR25,Buy,0.001,81095.00,MinusTick,26bb8b97-1991-503f-b2c2-f4e8d0b94721,8.1095e+09,0.001,81.095

            // fUT_USDT: timestamp,symbol,side,size,price,tickDirection,trdMatchID,grossValue,homeNotional,foreignNotional,RPI
            // 1756771201.5983,ATOMUSDT,Buy,0.1,4.393,PlusTick,5e580a5e-b412-5c7b-bb94-edef31ee0d0c,4.393e+07,0.1,0.4393,0

            List<Trade> trades = new List<Trade>();

            string[] lines = File.ReadAllLines(csvFilePath);

            int skippedTradesLines = 0;
            bool firstSkipLogged = false;

            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].Trim().Length == 0)
                    continue;

                if (char.IsLetter(lines[i][0]))
                    continue;

                string[] tradeParts = lines[i].Split(',', StringSplitOptions.RemoveEmptyEntries);

                bool isSpot = security.SecurityType == SecurityType.CurrencyPair;

                // short row would IndexOutOfRange below — skip with one log per file + counter
                if ((isSpot && tradeParts.Length < 5) || (!isSpot && tradeParts.Length < 7))
                {
                    skippedTradesLines++;
                    if (!firstSkipLogged)
                    {
                        SendLogMessage($"Skipping malformed trade line #{i} in {Path.GetFileName(csvFilePath)}", LogMessageType.Error);
                        firstSkipLogged = true;
                    }
                    continue;
                }

                Trade trade = new Trade();

                if (isSpot)
                {
                    string newId = DateTime.UtcNow.Ticks.ToString();

                    trade.Time = DateTimeOffset.FromUnixTimeMilliseconds(long.Parse(tradeParts[1])).DateTime;
                    trade.Price = tradeParts[2].ToDecimal();
                    trade.MicroSeconds = 0;
                    trade.Id = newId + tradeParts[0];
                    trade.Volume = Math.Abs(tradeParts[3].ToDecimal());
                    trade.SecurityNameCode = security.Name;
                    trade.Side = tradeParts[4] == "sell" ? Side.Sell : Side.Buy;
                }
                else
                {
                    trade.Time = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(long.Parse(tradeParts[0].Split('.')[0]));
                    trade.Price = tradeParts[4].ToDecimal();
                    trade.MicroSeconds = 0;
                    trade.Id = tradeParts[6].Split('-')[^1];
                    trade.Volume = Math.Abs(tradeParts[3].ToDecimal());
                    trade.SecurityNameCode = security.Name;
                    trade.Side = tradeParts[2] == "Sell" ? Side.Sell : Side.Buy;
                }

                trades.Add(trade);
            }

            if (skippedTradesLines > 0)
            {
                SendLogMessage($"Skipped {skippedTradesLines} malformed/short trade lines in {Path.GetFileName(csvFilePath)}", LogMessageType.System);
            }

            // no folder cleanup here — own files are deleted per archive by the caller, run-folder finally is insurance
            return trades;
        }

        private int CompareTradesByTime(Trade x, Trade y)
        {
            return x.Time.CompareTo(y.Time);
        }

        #endregion

        #region Queries

        private RateGate _rateGate = new RateGate(1, TimeSpan.FromMilliseconds(200));

        private string _restUrl = "https://api.bybit.com";

        // bug-0654: static turnstile for rate gate (was interned literal shared with Bybit; split in PR1, process-wide per class kept).
        private static readonly object _httpClientLocker = new object();

        private HttpResponseMessage CreatePublicQuery(Dictionary<string, object> parameters, HttpMethod httpMethod, string uri)
        {
            bool gatePassed;

            lock (_httpClientLocker)
            {
                // BUG-0733: bounded gate wait. Was WaitToProceed() = Infinite on a static monitor: one stuck
                // token blocked every CreatePublicQuery caller in the process (the H-B amplifier).
                gatePassed = _rateGate.WaitToProceed(GateTimeout);
            }

            if (!gatePassed)
            {
                // Single refusal upward, NO retry loop (TZ v2 A6): a gate timeout is not a rate-limit echo,
                // hammering the exchange would only amplify 10006.
                SendLogMessage($"CreatePublicQuery: rate gate timeout {(int)GateTimeout.TotalMilliseconds}ms, request dropped. {uri}", LogMessageType.Error);
                return null;
            }

            try
            {
                string jsonPayload = parameters.Count > 0 ? GenerateQueryString(parameters) : "";

                HttpRequestMessage request = new HttpRequestMessage(httpMethod, _restUrl + uri + $"?{jsonPayload}");

                using CancellationTokenSource cts = new CancellationTokenSource(HttpHeadTimeout);
                HttpResponseMessage response = _httpClient?.SendAsync(request, cts.Token).GetAwaiter().GetResult();

                if (response == null)
                {
                    return null;
                }

                return response;
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.Message, LogMessageType.Error);
                return null;
            }
        }

        private string GenerateQueryString(Dictionary<string, object> parameters)
        {
            List<string> pairs = new List<string>();
            string[] keysArray = new string[parameters.Count];
            parameters.Keys.CopyTo(keysArray, 0);

            for (int i = 0; i < keysArray.Length; i++)
            {
                string key = keysArray[i];
                pairs.Add($"{key}={parameters[key]}");
            }

            string res = string.Join("&", pairs);

            return res;
        }

        private void ConfigureHttpClientForString()
        {
            _httpClient.DefaultRequestHeaders.Clear();

            _httpClient.DefaultRequestHeaders.Add("Accept", "*/*");
            _httpClient.DefaultRequestHeaders.Add("Accept-Encoding", "gzip, deflate, br, zstd");
            _httpClient.DefaultRequestHeaders.Add("Accept-Language", "ru-RU,ru;q=0.9,en-US;q=0.8,en;q=0.7");
            _httpClient.DefaultRequestHeaders.Add("Priority", "u=1, i");
            _httpClient.DefaultRequestHeaders.Add("Referer", "https://www.bybit.com/derivatives/en/history-data");
            _httpClient.DefaultRequestHeaders.Add("Sec-Ch-Ua", "\"Not;A=Brand\";v=\"99\", \"Google Chrome\";v=\"139\", \"Chromium\";v=\"139\"");
            _httpClient.DefaultRequestHeaders.Add("Sec-Ch-Ua-Mobile", "?0");
            _httpClient.DefaultRequestHeaders.Add("Sec-Ch-Ua-Platform", "\"Windows\"");
            _httpClient.DefaultRequestHeaders.Add("Sec-Fetch-Dest", "empty");
            _httpClient.DefaultRequestHeaders.Add("Sec-Fetch-Mode", "cors");
            _httpClient.DefaultRequestHeaders.Add("Sec-Fetch-Site", "same-origin");
            _httpClient.DefaultRequestHeaders.Add("Sec-Fetch-User", "?1");
            _httpClient.DefaultRequestHeaders.Add("Upgrade-insecure-requests", "1");
            _httpClient.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/139.0.0.0 Safari/537.36");
            _httpClient.DefaultRequestHeaders.Add("X-Kl-Saas-Ajax-Request", "Ajax_Request");
        }

        private void ConfigureHttpClientForFile()
        {
            _httpClient.DefaultRequestHeaders.Clear();

            _httpClient.DefaultRequestHeaders.Add("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,image/avif,image/webp,image/ap");
            _httpClient.DefaultRequestHeaders.Add("Accept-Encoding", "gzip, deflate, br, zstd");
            _httpClient.DefaultRequestHeaders.Add("Accept-Language", "ru-RU,ru;q=0.9,en-US;q=0.8,en;q=0.7");
            _httpClient.DefaultRequestHeaders.Add("Cache-control", "max-age=0");
            _httpClient.DefaultRequestHeaders.Add("Priority", "u=0, i");
            _httpClient.DefaultRequestHeaders.Add("Sec-Ch-Ua", "\"Not_A Brand\";v=\"9\", \"Chromium\";v=\"139\", \"Google Chrome\";v=\"139\"");
            _httpClient.DefaultRequestHeaders.Add("Sec-Ch-Ua-Mobile", "?0");
            _httpClient.DefaultRequestHeaders.Add("Sec-Ch-Ua-Platform", "\"Windows\"");
            _httpClient.DefaultRequestHeaders.Add("Sec-Fetch-Dest", "document");
            _httpClient.DefaultRequestHeaders.Add("Sec-Fetch-Mode", "navigate");
            _httpClient.DefaultRequestHeaders.Add("Sec-Fetch-Site", "none");
            _httpClient.DefaultRequestHeaders.Add("Sec-Fetch-User", "?1");
            _httpClient.DefaultRequestHeaders.Add("Upgrade-insecure-requests", "1");
            _httpClient.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
        }

        #endregion

        #region 6 Log

        private void SendLogMessage(string message, LogMessageType messageType)
        {
            // ctor purge logs before AServer wires the event (registration happens after ctor) — guard like AServer.SendLogMessage
            LogMessageEvent?.Invoke(message, messageType);
        }

        public event Action<string, LogMessageType> LogMessageEvent;
        #endregion

        #region 7 Unused methods

        public List<Candle> GetLastCandleHistory(Security security, TimeFrameBuilder timeFrameBuilder, int candleCount)
        {
            return null;
        }

        public void Subscribe(Security security)
        {

        }

        public void SendOrder(Order order)
        {

        }

        public void CancelAllOrders()
        {

        }

        public void CancelAllOrdersToSecurity(Security security)
        {

        }

        public bool CancelOrder(Order order)
        {
            return false;
        }

        public void ChangeOrderPrice(Order order, decimal newPrice)
        {

        }

        public void GetAllActivOrders()
        {

        }

        public OrderStateType GetOrderStatus(Order order)
        {
            return OrderStateType.None;
        }

        public bool SubscribeNews()
        {
            return false;
        }

        public List<Order> GetActiveOrders(int startIndex, int count)
        {
            return null;
        }

        public List<Order> GetHistoricalOrders(int startIndex, int count)
        {
            return null;
        }

        public event Action<News> NewsEvent { add { } remove { } }
        public event Action<MarketDepth> MarketDepthEvent { add { } remove { } }
        public event Action<Trade> NewTradesEvent { add { } remove { } }
        public event Action<Order> MyOrderEvent { add { } remove { } }
        public event Action<MyTrade> MyTradeEvent { add { } remove { } }
        public event Action<OptionMarketDataForConnector> AdditionalMarketDataEvent { add { } remove { } }
        public event Action<Funding> FundingUpdateEvent { add { } remove { } }
        public event Action<SecurityVolumes> Volume24hUpdateEvent { add { } remove { } }

        public void SetLeverage(Security security, decimal leverage) { }

        #endregion

    }
}
