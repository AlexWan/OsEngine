using Newtonsoft.Json;
using OsEngine.Entity;
using OsEngine.Logging;
using OsEngine.Market.Servers.Entity;
using OsEngine.Market.Servers.OKXData.Entity;
using RestSharp;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;


namespace OsEngine.Market.Servers.OKXData
{
    public class OKXDataServer : AServer
    {
        public OKXDataServer()
        {
            OKXDataServerRealization realization = new OKXDataServerRealization();
            ServerRealization = realization;
            NeedToHideParameters = true;
        }
    }

    public class OKXDataServerRealization : IServerRealization
    {
        #region 1 Constructor, Status, Connection

        public OKXDataServerRealization()
        {
            ServerStatus = ServerConnectStatus.Disconnect;

            if (!Directory.Exists(_tempDirectory))
            {
                Directory.CreateDirectory(_tempDirectory);
            }
        }

        private WebProxy _myProxy;

        public void Connect(WebProxy proxy)
        {
            _myProxy = proxy;

            string startUrl = "https://www.okx.com/historical-data";

            HttpResponseMessage response = _httpClient.GetAsync(startUrl).Result;

            if (response.StatusCode == HttpStatusCode.OK)
            {
                ServerStatus = ServerConnectStatus.Connect;
                ConnectEvent?.Invoke();
            }
            else
            {
                SendLogMessage($"Connect server error: {response.StatusCode}", LogMessageType.Error);
            }

            response.Dispose();
        }

        public void Dispose()
        {
            CleanTempFiles();

            if (ServerStatus != ServerConnectStatus.Disconnect)
            {
                ServerStatus = ServerConnectStatus.Disconnect;
                DisconnectEvent?.Invoke();
            }
        }

        private void CleanTempFiles()
        {
            try
            {
                string[] files = Directory.GetFiles(_tempDirectory);

                if (files.Length > 0)
                {
                    for (int i = 0; i < files.Length; i++)
                    {
                        File.Delete(files[i]);
                    }
                }
            }
            catch (Exception ex)
            {
                SendLogMessage($"Error cleaning temp files: {ex.Message}", LogMessageType.Error);
            }
        }

        public ServerType ServerType
        {
            get { return ServerType.OKXData; }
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

        private HttpClient _httpClient = new HttpClient();

        private string _baseUrl = "https://www.okx.com";

        public RateGate _rateGateCandles = new RateGate(1, TimeSpan.FromMilliseconds(100));

        private string _tempDirectory = @"Data\Temp\OKXDataTempFiles\";

        #endregion

        #region 3 Securities

        List<Security> _securities = new List<Security>();

        public void GetSecurities()
        {
            SendLogMessage("Downloading the list of securities...", LogMessageType.System);

            try
            {
                SecurityRespOkxData securityResponseFutures = GetFuturesSecurities();
                SecurityRespOkxData securityResponseSpot = GetSpotSecurities();
                securityResponseFutures.data.AddRange(securityResponseSpot.data);

                UpdatePairs(securityResponseFutures);
            }
            catch (Exception error)
            {
                if (error.Message.Equals("Unexpected character encountered while parsing value: <. Path '', line 0, position 0."))
                {
                    SendLogMessage("service is unavailable", LogMessageType.Error);
                    return;
                }

                SendLogMessage($"{error.Message} {error.StackTrace}", LogMessageType.Error);
            }

            if (_securities.Count > 0)
            {
                SendLogMessage($"{_securities.Count} securities loaded", LogMessageType.System);
            }

            SecurityEvent?.Invoke(_securities);
        }

        private SecurityRespOkxData GetFuturesSecurities()
        {
            try
            {
                RestRequest requestRest = new RestRequest("/api/v5/public/instruments?instType=SWAP", Method.GET);
                RestClient client = new RestClient(_baseUrl);

                if (_myProxy != null)
                {
                    client.Proxy = _myProxy;
                }

                IRestResponse response = client.Execute(requestRest);

                if (response.StatusCode != HttpStatusCode.OK)
                {
                    // RestSharp.Execute не бросает сетевые сбои, а кладёт их в ErrorMessage/ErrorException — иначе в логе нет причины отказа
                    string err = response.ErrorException == null
                        ? response.ErrorMessage
                        : response.ErrorException.GetType().Name + ": " + response.ErrorException.Message;

                    SendLogMessage($"GetFuturesSecurities - {response.Content}. Error: {err}. Url: {_baseUrl}/api/v5/public/instruments?instType=SWAP", LogMessageType.Error);
                }

                SecurityRespOkxData securityResponse = JsonConvert.DeserializeAnonymousType(response.Content, new SecurityRespOkxData());

                return securityResponse;
            }
            catch (Exception error)
            {
                SendLogMessage($"{error.Message} {error.StackTrace}", LogMessageType.Error);
                return null;
            }
        }

        private SecurityRespOkxData GetSpotSecurities()
        {
            try
            {
                RestRequest requestRest = new RestRequest("/api/v5/public/instruments?instType=SPOT", Method.GET);
                RestClient client = new RestClient(_baseUrl);

                if (_myProxy != null)
                {
                    client.Proxy = _myProxy;
                }

                IRestResponse response = client.Execute(requestRest);

                if (response.StatusCode != HttpStatusCode.OK)
                {
                    string err = response.ErrorException == null
                        ? response.ErrorMessage
                        : response.ErrorException.GetType().Name + ": " + response.ErrorException.Message;

                    SendLogMessage($"GetSpotSecurities - {response.Content}. Error: {err}. Url: {_baseUrl}/api/v5/public/instruments?instType=SPOT", LogMessageType.Error);
                }

                SecurityRespOkxData securityResponse = JsonConvert.DeserializeAnonymousType(response.Content, new SecurityRespOkxData());

                return securityResponse;
            }
            catch (Exception error)
            {
                SendLogMessage($"{error.Message} {error.StackTrace}", LogMessageType.Error);
                return null;
            }
        }

        private void UpdatePairs(SecurityRespOkxData securityResponse)
        {
            // Publish only a fully parsed list: repeated GetSecurities must not append duplicates,
            // and a failed response must not leak partial data. Reassign, not Clear: the AServer
            // wrapper can hold the published list by reference (AServer.cs SecurityEvent fast path).
            List<Security> filled = new List<Security>();

            for (int i = 0; i < securityResponse.data.Count; i++)
            {
                OkxSecurityData item = securityResponse.data[i];

                Security security = new Security();

                SecurityType securityType = SecurityType.CurrencyPair;

                if (item.instType.Equals("SWAP"))
                {
                    securityType = SecurityType.Futures;
                }
                else if (item.instType.Equals("OPTION"))
                {
                    continue;
                }

                security.Name = item.instId;
                security.NameFull = item.instId;

                if (item.lotSz == string.Empty)
                {
                    continue;
                }

                security.Lot = item.lotSz.ToDecimal();
                string volStep = item.minSz.Replace(',', '.');

                if (volStep != null
                        && volStep.Length > 0 &&
                        volStep.Split('.').Length > 1)
                {
                    security.DecimalsVolume = volStep.Split('.')[1].Length;
                }

                security.MinTradeAmountType = MinTradeAmountType.Contract;
                security.MinTradeAmount = item.minSz.ToDecimal();
                security.VolumeStep = item.lotSz.ToDecimal();


                if (securityType == SecurityType.CurrencyPair)
                {
                    security.NameClass = "SPOT_" + item.quoteCcy;
                }

                if (securityType == SecurityType.Futures)
                {
                    if (item.instId.Contains("-USD-"))
                    {
                        security.NameClass = "FUT_PERP_USD";
                    }
                    else
                    {
                        security.NameClass = "FUT_PERP_" + item.settleCcy;
                    }

                    security.Lot = item.ctVal.ToDecimal();
                }

                security.Exchange = ServerType.OKX.ToString();
                security.NameId = item.instId;
                security.SecurityType = securityType;
                security.PriceStep = item.tickSz.ToDecimal();
                security.PriceStepCost = security.PriceStep;

                if (security.PriceStep < 1)
                {
                    string prStep = security.PriceStep.ToString(CultureInfo.InvariantCulture);
                    security.Decimals = Convert.ToString(prStep).Split('.')[1].Split('1')[0].Length + 1;
                }
                else
                {
                    security.Decimals = 0;
                }

                security.State = SecurityStateType.Activ;

                // The Expiration field is used to store the listing date.
                security.Expiration = DateTimeOffset.FromUnixTimeMilliseconds(Convert.ToInt64(item.listTime)).DateTime;

                filled.Add(security);
            }

            if (filled.Count > 0)
            {
                _securities = filled;
            }
            else
            {
                SendLogMessage("UpdatePairs: empty response, old securities table is kept", LogMessageType.System);
            }

            SecurityEvent?.Invoke(_securities);
        }

        public event Action<List<Security>> SecurityEvent;
        #endregion

        #region 4 Portfolios

        private List<Portfolio> _myPortfolios = new List<Portfolio>();

        public void GetPortfolios()
        {
            Portfolio newPortfolio = new Portfolio();
            newPortfolio.Number = "OKXData Virtual Portfolio";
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
            startTime = DateTime.SpecifyKind(startTime, DateTimeKind.Utc);
            endTime = DateTime.SpecifyKind(endTime, DateTimeKind.Utc);
            actualTime = DateTime.SpecifyKind(actualTime, DateTimeKind.Utc);

            if (timeFrameBuilder.TimeFrame == TimeFrame.Min2
               || timeFrameBuilder.TimeFrame == TimeFrame.Min10)
            {
                return null;
            }

            if (actualTime > endTime)
            {
                return null;
            }

            if (startTime > endTime)
            {
                return null;
            }

            if (endTime > DateTime.UtcNow)
            {
                endTime = DateTime.UtcNow;
            }

            if (startTime < security.Expiration)
            {
                startTime = security.Expiration;

                SendLogMessage($"Listing time by {security.Name} started {startTime}", LogMessageType.System);
            }

            int CountCandlesNeedToLoad = GetCountCandlesFromTimeInterval(startTime, endTime, timeFrameBuilder.TimeFrameTimeSpan);

            List<Candle> candles = GetCandleDataHistory(security.Name, timeFrameBuilder.TimeFrameTimeSpan, CountCandlesNeedToLoad, TimeManager.GetTimeStampMilliSecondsToDateTime(endTime));

            for (int i = 0; i < candles.Count; i++)
            {
                if (candles[i].TimeStart > endTime)
                {
                    candles.RemoveAt(i);
                    i--;
                }
            }

            for (int i = 1; i < candles.Count; i++)
            {
                if (candles[i - 1].TimeStart == candles[i].TimeStart)
                {
                    candles.RemoveAt(i);
                    i--;
                }
            }

            return candles;
        }

        private int GetCountCandlesFromTimeInterval(DateTime startTime, DateTime endTime, TimeSpan timeFrameSpan)
        {
            TimeSpan timeSpanInterval = endTime - startTime;

            if (timeFrameSpan.Hours != 0)
            {
                return Convert.ToInt32(timeSpanInterval.TotalHours / timeFrameSpan.Hours);
            }
            else if (timeFrameSpan.Days != 0)
            {
                return Convert.ToInt32(timeSpanInterval.TotalDays / timeFrameSpan.Days);
            }
            else
            {
                return Convert.ToInt32(timeSpanInterval.TotalMinutes / timeFrameSpan.Minutes);
            }
        }

        public List<Candle> GetCandleDataHistory(string nameSec, TimeSpan tf, int NumberCandlesToLoad, long DataEnd)
        {
            OkxCandlesResponce securityResponse = GetResponseDataCandles(nameSec, tf, NumberCandlesToLoad, DataEnd);

            List<Candle> candles = new List<Candle>();

            ConvertCandles(securityResponse, candles);

            candles.Reverse();

            return candles;
        }

        private OkxCandlesResponce GetResponseDataCandles(string nameSec, TimeSpan tf, int NumberCandlesToLoad, long DataEnd)
        {
            try
            {
                string bar = GetStringBar(tf);

                OkxCandlesResponce candlesResponse = new OkxCandlesResponce();
                candlesResponse.data = new List<List<string>>();

                do
                {
                    _rateGateCandles.WaitToProceed();

                    int limit = NumberCandlesToLoad;

                    if (NumberCandlesToLoad > 300)
                    {
                        limit = 300;
                    }

                    string after = $"&after={Convert.ToString(DataEnd)}";

                    if (candlesResponse.data.Count != 0)
                    {
                        after = $"&after={candlesResponse.data[candlesResponse.data.Count - 1][0]}";
                    }

                    string url = _baseUrl + $"/api/v5/market/history-candles?instId={nameSec}&bar={bar}&limit={limit}" + after;

                    RestClient client = new RestClient(url);
                    RestRequest request = new RestRequest(Method.GET);
                    IRestResponse Response = client.Execute(request);

                    if (Response.StatusCode == HttpStatusCode.OK)
                    {
                        candlesResponse.data.AddRange(JsonConvert.DeserializeAnonymousType(Response.Content, new OkxCandlesResponce()).data);
                    }
                    else
                    {
                        // RestSharp.Execute не бросает сетевые сбои, а кладёт их в ErrorMessage/ErrorException — иначе в логе нет причины отказа
                        string err = Response.ErrorException == null
                            ? Response.ErrorMessage
                            : Response.ErrorException.GetType().Name + ": " + Response.ErrorException.Message;

                        SendLogMessage($"GetResponseDataCandles - {Response.Content}. Error: {err}. Url: {url}", LogMessageType.Error);
                    }

                    NumberCandlesToLoad -= limit;

                } while (NumberCandlesToLoad > 0);

                return candlesResponse;
            }
            catch (Exception error)
            {
                SendLogMessage($"{error.Message} {error.StackTrace}", LogMessageType.Error);
            }

            return null;
        }

        private string GetStringBar(TimeSpan tf)
        {
            try
            {
                if (tf.Hours != 0)
                {
                    return $"{tf.Hours}H";
                }
                if (tf.Minutes != 0)
                {
                    return $"{tf.Minutes}m";
                }
                if (tf.Days != 0)
                {
                    return $"{tf.Days}D";
                }
            }
            catch (Exception error)
            {
                SendLogMessage($"{error.Message} {error.StackTrace}", LogMessageType.Error);
            }

            return String.Empty;
        }

        private void ConvertCandles(OkxCandlesResponce candlesResponse, List<Candle> candles)
        {
            for (int j = 0; j < candlesResponse.data.Count; j++)
            {
                Candle candle = new Candle();
                try
                {
                    candle.TimeStart = TimeManager.GetDateTimeFromTimeStamp(Convert.ToInt64(candlesResponse.data[j][0]));

                    candle.Open = candlesResponse.data[j][1].ToDecimal();
                    candle.High = candlesResponse.data[j][2].ToDecimal();
                    candle.Low = candlesResponse.data[j][3].ToDecimal();
                    candle.Close = candlesResponse.data[j][4].ToDecimal();
                    candle.Volume = candlesResponse.data[j][5].ToDecimal();

                    candles.Add(candle);
                }
                catch (Exception error)
                {
                    SendLogMessage($"{error.Message} {error.StackTrace}", LogMessageType.Error);
                }
            }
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

            // trades are available until 16:00 yesterday
            if (endTime > DateTime.UtcNow.AddDays(-1))
            {
                endTime = DateTime.UtcNow.AddDays(-1);
            }

            if (startTime < security.Expiration)
            {
                startTime = security.Expiration;

                SendLogMessage($"Listing time by {security.Name} started {startTime}", LogMessageType.System);
            }

            if (startTime > endTime)
            {
                return null;
            }

            try
            {
                // https://static.okx.com/cdn/okex/traderecords/trades/daily/20250410/ETC-USDT-SWAP-trades-2025-04-10.zip

                DateTime startLoop = startTime;

                while (startLoop <= endTime)
                {
                    string date1 = startLoop.ToString("yyyyMMdd");

                    string date2 = startLoop.ToString("yyyy-MM-dd");

                    string path = $"https://static.okx.com/cdn/okex/traderecords/trades/daily/{date1}/{security.Name}-trades-{date2}.zip";

                    string zipArchivePath = DownloadZipArchive(path);

                    if (zipArchivePath != null)
                    {
                        string csvFilePath = GetSCVFileFromArchive(zipArchivePath);

                        trades.AddRange(ParseCsvFileToTrades(csvFilePath, security.Name));

                        SendLogMessage($"Load data. File: " + path, LogMessageType.System);
                    }
                    else
                    {
                        SendLogMessage($"No data. File: " + path, LogMessageType.System);
                    }

                    startLoop = startLoop.AddDays(1);
                }

                trades.Sort(new TradeComparer());

                if (trades.Count == 0)
                    return null;
                else
                    return trades;
            }
            catch (Exception error)
            {
                SendLogMessage($"Trades data downloading error: {error}", LogMessageType.Error);
                CleanTempFiles();
                return null;
            }
        }

        private List<Trade> ParseCsvFileToTrades(string csvFilePath, string secName)
        {
            string[] lines = File.ReadAllLines(csvFilePath);

            List<Trade> trades = new List<Trade>(Math.Max(0, lines.Length - 1));

            CultureInfo culture = CultureInfo.InvariantCulture;

            // instrument_name/trade_id/side/price/size/created_time
            // ETC-USDT-SWAP,156678173,sell,14.21,0.19,1744214402712

            // Columns are located by the header, not by position: OKX added the "source"
            // column to daily trade dumps (run141), and the positional parser was cutting
            // it into created_time. Unknown columns are ignored.
            string header = lines.Length > 0 ? lines[0] : string.Empty;

            string[] headerColumns = header.Split(',');

            Dictionary<string, int> columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            for (int c = 0; c < headerColumns.Length; c++)
            {
                string columnName = headerColumns[c].Trim();

                // First occurrence wins: a duplicated column name must not move the index to the tail
                if (!columns.ContainsKey(columnName))
                {
                    columns[columnName] = c;
                }
            }

            // instrument_name is not used: secName comes from the parameter
            string[] required = new string[] { "trade_id", "side", "price", "size", "created_time" };

            int[] fieldIdx = new int[required.Length];

            int requiredMaxIdx = -1;

            for (int c = 0; c < required.Length; c++)
            {
                if (!columns.TryGetValue(required[c], out fieldIdx[c]))
                {
                    SendLogMessage($"Required CSV column {required[c]} missing, file skipped. Header: {header}", LogMessageType.Error);
                    CleanTempFiles();
                    return trades;
                }

                if (fieldIdx[c] > requiredMaxIdx)
                {
                    requiredMaxIdx = fieldIdx[c];
                }
            }

            // One slot per header column, at least 6; the old parser fixed 6 columns = 5 commas
            Span<int> commas = new int[Math.Max(6, headerColumns.Length)];

            int skippedRows = 0;

            for (int i = 1; i < lines.Length; i++)
            {
                ReadOnlySpan<char> line = lines[i].AsSpan();

                int commaCount = 0;

                for (int j = 0; j < line.Length && commaCount < commas.Length; j++)
                {
                    if (line[j] == ',')
                    {
                        commas[commaCount++] = j;
                    }
                }

                if (commaCount < requiredMaxIdx) continue;

                // The row ends without further commas: the right boundary of the last field is the end of the row
                for (int j = commaCount; j <= requiredMaxIdx; j++)
                {
                    commas[j] = line.Length;
                }

                Trade trade = new Trade();

                // One broken line must not drop the whole file, as in ConvertCandles
                try
                {
                    int idField = fieldIdx[0];
                    int idLeft = idField == 0 ? 0 : commas[idField - 1] + 1;
                    trade.Id = line.Slice(idLeft, commas[idField] - idLeft).ToString();

                    int sideField = fieldIdx[1];
                    trade.Side = line[sideField == 0 ? 0 : commas[sideField - 1] + 1] == 'b' ? Side.Buy : Side.Sell;

                    int priceField = fieldIdx[2];
                    int priceLeft = priceField == 0 ? 0 : commas[priceField - 1] + 1;
                    trade.Price = decimal.Parse(line.Slice(priceLeft, commas[priceField] - priceLeft), NumberStyles.Any, culture);

                    int sizeField = fieldIdx[3];
                    int sizeLeft = sizeField == 0 ? 0 : commas[sizeField - 1] + 1;
                    trade.Volume = Math.Abs(decimal.Parse(line.Slice(sizeLeft, commas[sizeField] - sizeLeft), NumberStyles.Any, culture));

                    // The right boundary is the next comma; end of the row only if the column is really the last
                    int timeField = fieldIdx[4];
                    int timeLeft = timeField == 0 ? 0 : commas[timeField - 1] + 1;
                    trade.Time = DateTimeOffset.FromUnixTimeMilliseconds(long.Parse(line.Slice(timeLeft, commas[timeField] - timeLeft))).DateTime;

                    trade.MicroSeconds = 0;
                    trade.SecurityNameCode = secName;

                    trades.Add(trade);
                }
                catch (Exception error)
                {
                    // Storm guard (lesson 0173): only the first 10 broken rows go to the log, then a single summary after the loop
                    skippedRows++;

                    if (skippedRows <= 10)
                    {
                        SendLogMessage($"Trade row {i} skipped. {error.Message} {error.StackTrace}", LogMessageType.Error);
                    }
                }
            }

            if (skippedRows > 0)
            {
                SendLogMessage($"Trade rows skipped: {skippedRows}", LogMessageType.Error);
            }

            CleanTempFiles();

            return trades;
        }

        private string DownloadZipArchive(string path)
        {
            try
            {
                string tempZipPath = _tempDirectory + Path.GetRandomFileName();

                using (HttpResponseMessage response = _httpClient.GetAsync(path).GetAwaiter().GetResult())
                {
                    response.EnsureSuccessStatusCode();

                    using (Stream contentStream = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult())

                    using (FileStream fileStream = new FileStream(tempZipPath, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        contentStream.CopyTo(fileStream);
                    }
                }

                return tempZipPath;
            }
            catch (Exception ex)
            {
                SendLogMessage("Сouldn't upload zip archive.\n" + ex.Message, LogMessageType.System);
                return null;
            }
        }

        private string GetSCVFileFromArchive(string tempZipPath)
        {
            string extractPath = _tempDirectory;

            SafeExtractZip(tempZipPath, extractPath);

            // search first CSV file in archive
            string[] csvFiles = Directory.GetFiles(extractPath, "*.csv");

            if (csvFiles.Length == 0)
            {
                SendLogMessage("The CSV file was not found in the archive", LogMessageType.Error);
                return null;
            }
            else
            {
                string csvFilePath = csvFiles[0];
                return csvFilePath;
            }
        }

        private void SafeExtractZip(string zipPath, string extractPath)
        {
            try
            {
                if (!File.Exists(zipPath))
                    SendLogMessage("ZIP not found", LogMessageType.Error);

                if (new FileInfo(zipPath).Length == 0)
                    SendLogMessage("ZIP is empty", LogMessageType.Error);

                // trying to open the archive for verification
                using (ZipArchive archive = ZipFile.OpenRead(zipPath))
                {
                    archive.ExtractToDirectory(extractPath);
                    return;
                }
            }
            catch (InvalidDataException ex)
            {
                SendLogMessage($"Couldn't extract archive\n" + ex, LogMessageType.Error);

                File.Delete(zipPath);
            }
        }

        #endregion

        #region 6 Log

        private void SendLogMessage(string message, LogMessageType messageType)
        {
            Action<string, LogMessageType> handler = LogMessageEvent;
            if (handler == null)
            {
                return;
            }

            try
            {
                handler(message, messageType);
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage(BuildLogParkLine(message, messageType, error), LogMessageType.Error);
            }
        }

        private const string LogParkConnectorName = "OKXData";

        private static string BuildLogParkLine(string message, LogMessageType type, Exception error)
        {
            string line = "[LogPark] " + LogParkConnectorName + " | " + type + " | " + message + " | subscriber failure: " + error;
            return line.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ');
        }

        public event Action<string, LogMessageType> LogMessageEvent;
        #endregion

        #region 7 Unused methods

        public void Subscribe(Security security) { }

        public void SendOrder(Order order) { }

        public void CancelAllOrders() { }

        public void CancelAllOrdersToSecurity(Security security) { }

        public bool CancelOrder(Order order) { return false; }

        public void ChangeOrderPrice(Order order, decimal newPrice) { }

        public void GetAllActivOrders() { }

        public OrderStateType GetOrderStatus(Order order) { return OrderStateType.None; }

        public bool SubscribeNews() { return false; }

        public List<Order> GetActiveOrders(int startIndex, int count) { return null; }

        public List<Order> GetHistoricalOrders(int startIndex, int count) { return null; }

        public List<Candle> GetLastCandleHistory(Security security, TimeFrameBuilder timeFrameBuilder, int candleCount) { return null; }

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
