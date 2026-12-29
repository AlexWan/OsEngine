/*
 *Your rights to use the code are governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 *Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using OsEngine.Entity;
using OsEngine.Language;
using OsEngine.Logging;
using OsEngine.Market.Connectors;
using OsEngine.Market.FundingLayer;
using OsEngine.Market.Servers.Entity;
using OsEngine.OsData.BinaryEntity;
using OsEngine.OsTrader;
using OsEngine.OsTrader.Panels;
using OsEngine.OsTrader.Panels.Tab;
using OsEngine.OsTrader.Panels.Tab.Internal;
using OsEngine.Wiki;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using Newtonsoft.Json;

namespace OsEngine.Market.Servers.Tester
{
    public class TesterServer : IServer
    {
        #region Service and base settings

        private static readonly CultureInfo CultureInfo = CultureInfo.InvariantCulture;

        public TesterServer()
        {
            _portfolios = new List<Portfolio>();
            _logMaster = new Log("TesterServer", StartProgram.IsTester);
            _logMaster.Listen(this);
            _serverConnectStatus = ServerConnectStatus.Disconnect;
            ServerStatus = ServerConnectStatus.Disconnect;
            TesterRegime = TesterRegime.NotActive;
            _slippageToSimpleOrder = 0;
            _slippageToStopOrder = 0;
            StartPortfolio = 1000000;
            TypeTesterData = TesterDataType.Candle;
            Load();
            LoadClearingInfo();
            LoadNonTradePeriods();

            if (_activeSet != null)
            {
                _needToReloadSecurities = true;
            }

            // BUG-0485: the list must exist before the worker thread can reach CheckOrders
            OrdersActive = new List<Order>();

            if (_worker == null)
            {
                _worker = new Thread(WorkThreadArea);
                _worker.CurrentCulture = CultureInfo;
                _worker.IsBackground = true;
                _worker.Name = "TesterServerThread";
                _worker.Start();
            }

            _candleManager = new CandleManager(this, StartProgram.IsTester);
            _candleManager.CandleUpdateEvent += _candleManager_CandleUpdateEvent;
            _candleManager.LogMessageEvent += SendLogMessage;
            _candleManager.TypeTesterData = TypeTesterData;

            _candleSeriesTesterActivate = new List<SecurityTester>();
            DividendPayments = new List<DividendInfo>();
            _processedDividendKeys = new HashSet<string>();
            _pendingDividendPayments = new List<PendingDividendPayment>();

            _fundingAccrual = new FundingAccrual(
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Wiki", "Funding"),
                _fundingSettings, StartProgram.IsTester,
                () => SourceDataType == TesterSourceDataType.Set ? ActiveSet : null);
            _fundingAccrual.LogMessageEvent += SendLogMessage;
            _fundingAccrual.RecordsChangedEvent += _fundingAccrual_RecordsChangedEvent;

            MarginPayments = new List<ChargeInfo>();
            TaxPayments = new List<ChargeInfo>();
            LoadMarginAndTaxTables();

            CheckSet();
        }

        public ServerType ServerType
        {
            get { return ServerType.Tester; }
        }

        public string ServerNameAndPrefix
        {
            get
            {
                return ServerType.ToString();
            }
        }

        private TesterServerUi _ui;

        public void ShowDialog(int num = 0)
        {
            if (_ui == null)
            {
                _ui = new TesterServerUi(this, _logMaster);
                _ui.Show();
                _ui.Closing += _ui_Closing;
            }
            else
            {
                _ui.Focus();
            }

        }

        public bool GuiIsOpenFullSettings
        {
            get
            {
                return _guiIsOpenFullSettings;
            }
            set
            {
                if (_guiIsOpenFullSettings != value)
                {
                    _guiIsOpenFullSettings = value;
                    Save();
                }
            }
        }
        private bool _guiIsOpenFullSettings;

        private void _ui_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            _ui = null;
        }

        public bool RemoveTradesFromMemory
        {
            get
            {
                return _removeTradesFromMemory;
            }
            set
            {
                if (value == _removeTradesFromMemory)
                {
                    return;
                }

                _removeTradesFromMemory = value;
                Save();
            }
        }
        private bool _removeTradesFromMemory;

        public TesterDataType TypeTesterData
        {
            get { return _typeTesterData; }
            set
            {
                if (_typeTesterData == value)
                {
                    return;
                }

                if (_candleManager != null)
                {
                    _candleManager.Clear();
                    _candleManager.TypeTesterData = value;
                }
                _typeTesterData = value;
                Save();
                RequestSourceReload();
            }

        }
        private TesterDataType _typeTesterData;

        public bool DividendsIsOn
        {
            get { return _dividendsIsOn; }
            set 
            {  
                if(value == _dividendsIsOn)
                {
                    return;
                }

                _dividendsIsOn = value; 
                Save(); 
            }
        }
        private bool _dividendsIsOn;

        private FundingAccrual _fundingAccrual;

        private readonly FundingSettings _fundingSettings = new FundingSettings();

        public bool FundingMoexIsOn
        {
            get { return _fundingSettings.MoexIsOn; }
            set { if (value == _fundingSettings.MoexIsOn) return; _fundingSettings.MoexIsOn = value; Save(); }
        }

        public bool FundingBybitIsOn
        {
            get { return _fundingSettings.BybitIsOn; }
            set { if (value == _fundingSettings.BybitIsOn) return; _fundingSettings.BybitIsOn = value; Save(); }
        }

        public bool FundingBinanceIsOn
        {
            get { return _fundingSettings.BinanceIsOn; }
            set { if (value == _fundingSettings.BinanceIsOn) return; _fundingSettings.BinanceIsOn = value; Save(); }
        }

        public string FundingMoexTimeZoneId
        {
            get { return _fundingSettings.MoexTimeZoneId; }
            set { if (value == _fundingSettings.MoexTimeZoneId) return; _fundingSettings.MoexTimeZoneId = value; Save(); }
        }

        public string FundingBybitTimeZoneId
        {
            get { return _fundingSettings.BybitTimeZoneId; }
            set { if (value == _fundingSettings.BybitTimeZoneId) return; _fundingSettings.BybitTimeZoneId = value; Save(); }
        }

        public string FundingBinanceTimeZoneId
        {
            get { return _fundingSettings.BinanceTimeZoneId; }
            set { if (value == _fundingSettings.BinanceTimeZoneId) return; _fundingSettings.BinanceTimeZoneId = value; Save(); }
        }

        public List<DividendInfo> DividendPayments { get; private set; }

        private HashSet<string> _processedDividendKeys;

        private List<PendingDividendPayment> _pendingDividendPayments;

        private const int DividendsPaymentDelayDays = 7;

        public event Action DividendPaymentsChangedEvent;

        public string MarginRegime
        {
            get { return _marginRegime; }
            set
            {
                if (value == _marginRegime)
                {
                    return;
                }

                _marginRegime = value;
                Save();
            }
        }
        private string _marginRegime = "Off";

        public bool TaxesIsOn
        {
            get { return _taxesIsOn; }
            set
            {
                if (value == _taxesIsOn)
                {
                    return;
                }

                _taxesIsOn = value;
                Save();
            }
        }
        private bool _taxesIsOn;

        public List<ChargeInfo> MarginPayments { get; private set; }

        public List<ChargeInfo> TaxPayments { get; private set; }

        public event Action MarginPaymentsChangedEvent;

        public event Action TaxPaymentsChangedEvent;

        // Common dialogs change the process working directory; Tester config files must stay in the app folder.
        private static string EngineConfigPath(string fileName)
        {
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Engine", fileName);
        }

        private void Load()
        {
            if (!File.Exists(EngineConfigPath("TestServer.txt")))
            {
                return;
            }

            try
            {
                using (StreamReader reader = new StreamReader(EngineConfigPath("TestServer.txt")))
                {
                    _activeSet = reader.ReadLine();
                    _slippageToSimpleOrder = Convert.ToInt32(reader.ReadLine());
                    StartPortfolio = reader.ReadLine().ToDecimal();
                    Enum.TryParse(reader.ReadLine(), out _typeTesterData);
                    Enum.TryParse(reader.ReadLine(), out _sourceDataType);
                    _pathToFolder = reader.ReadLine();
                    _slippageToStopOrder = Convert.ToInt32(reader.ReadLine());
                    Enum.TryParse(reader.ReadLine(), out _orderExecutionType);
                    _profitMarketIsOn = Convert.ToBoolean(reader.ReadLine());
                    _guiIsOpenFullSettings = Convert.ToBoolean(reader.ReadLine());
                    _removeTradesFromMemory = Convert.ToBoolean(reader.ReadLine());

                    if(reader.EndOfStream == false)
                    {
                        _dividendsIsOn = Convert.ToBoolean(reader.ReadLine());
                    }

                    if (reader.EndOfStream == false)
                    {
                        _marginRegime = reader.ReadLine();
                    }

                    if (reader.EndOfStream == false)
                    {
                        _taxesIsOn = Convert.ToBoolean(reader.ReadLine());
                    }

                    if (reader.EndOfStream == false)
                    {
                        _fundingSettings.MoexIsOn = Convert.ToBoolean(reader.ReadLine());
                    }

                    if (reader.EndOfStream == false)
                    {
                        _fundingSettings.BybitIsOn = Convert.ToBoolean(reader.ReadLine());
                    }

                    if (reader.EndOfStream == false)
                    {
                        _fundingSettings.BinanceIsOn = Convert.ToBoolean(reader.ReadLine());
                    }

                    if (reader.EndOfStream == false)
                    {
                        _fundingSettings.MoexTimeZoneId = reader.ReadLine();
                    }

                    if (reader.EndOfStream == false)
                    {
                        _fundingSettings.BybitTimeZoneId = reader.ReadLine();
                    }

                    if (reader.EndOfStream == false)
                    {
                        _fundingSettings.BinanceTimeZoneId = reader.ReadLine();
                    }

                    if (reader.EndOfStream == false)
                    {
                        int marketSlippageSteps;
                        string marketSlippageLine = reader.ReadLine();
                        if (marketSlippageLine != null
                            && int.TryParse(marketSlippageLine.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out marketSlippageSteps)
                            && marketSlippageSteps >= 0)
                        {
                            _marketSlippageSteps = marketSlippageSteps;
                        }
                    }

                    reader.Close();
                }
            }
            catch (Exception error)
            {
                SendLogMessage(OsLocalization.ConvertToLocString("Eng:Failed to read Tester settings_Ru:Не удалось прочитать настройки тестера_") + ". Path: " + EngineConfigPath("TestServer.txt") + " " + error.Message, LogMessageType.Error);
            }

            // A persisted empty set name reads back as ''; null keeps the startup reload trigger honest.
            // Only Set is identified by the name; the empty name must not disarm the Folder start load.
            if (_sourceDataType == TesterSourceDataType.Set && _activeSet == string.Empty)
            {
                _activeSet = null;
            }
        }

        public void Save()
        {
            try
            {
                using (StreamWriter writer = new StreamWriter(EngineConfigPath("TestServer.txt"), false))
                {
                    writer.WriteLine(_activeSet);
                    writer.WriteLine(_slippageToSimpleOrder);
                    writer.WriteLine(StartPortfolio);
                    writer.WriteLine(_typeTesterData);
                    writer.WriteLine(_sourceDataType);
                    writer.WriteLine(_pathToFolder);
                    writer.WriteLine(_slippageToStopOrder);
                    writer.WriteLine(_orderExecutionType);
                    writer.WriteLine(_profitMarketIsOn);
                    writer.WriteLine(_guiIsOpenFullSettings);
                    writer.WriteLine(_removeTradesFromMemory);
                    writer.WriteLine(_dividendsIsOn);
                    writer.WriteLine(_marginRegime);
                    writer.WriteLine(_taxesIsOn);
                    writer.WriteLine(_fundingSettings.MoexIsOn);
                    writer.WriteLine(_fundingSettings.BybitIsOn);
                    writer.WriteLine(_fundingSettings.BinanceIsOn);
                    writer.WriteLine(_fundingSettings.MoexTimeZoneId);
                    writer.WriteLine(_fundingSettings.BybitTimeZoneId);
                    writer.WriteLine(_fundingSettings.BinanceTimeZoneId);
                    writer.WriteLine(_marketSlippageSteps);

                    writer.Close();
                }
            }
            catch (Exception error)
            {
                SendLogMessage(OsLocalization.ConvertToLocString("Eng:Failed to save Tester settings_Ru:Не удалось сохранить настройки тестера_") + ". Path: " + EngineConfigPath("TestServer.txt") + " " + error.Message, LogMessageType.Error);
            }
        }

        #region Margin and tax tables

        private Dictionary<int, List<ListTableSumm>> _marginTableSumm;

        private List<ListTablePeriods> _marginTablePercent;

        private List<ListTablePeriods> _taxTable;

        public Dictionary<int, List<ListTableSumm>> GetMarginTableSumm()
        {
            return _marginTableSumm;
        }

        public void SetMarginTableSumm(int year, List<ListTableSumm> list)
        {
            _marginTableSumm[year] = list;
            SaveMarginTableSumm();
        }

        public List<ListTablePeriods> GetMarginTablePercent()
        {
            return _marginTablePercent;
        }

        public void SetMarginTablePercent(List<ListTablePeriods> list)
        {
            _marginTablePercent = list;
            SaveMarginTablePercent();
        }

        public List<ListTablePeriods> GetTaxTable()
        {
            return _taxTable;
        }

        public void SetTaxTable(List<ListTablePeriods> list)
        {
            _taxTable = list;
            SaveTaxTable();
        }

        private void LoadMarginAndTaxTables()
        {
            _marginTableSumm = LoadTableFromFile<Dictionary<int, List<ListTableSumm>>>(EngineConfigPath("TesterServerMarginSumm.json"));

            if (_marginTableSumm == null
                || _marginTableSumm.Count == 0)
            {
                _marginTableSumm = GetDefaultMarginSummTable();
            }

            _marginTablePercent = LoadTableFromFile<List<ListTablePeriods>>(EngineConfigPath("TesterServerMarginPercent.json"));

            if (_marginTablePercent == null
                || _marginTablePercent.Count == 0)
            {
                _marginTablePercent = GetDefaultRateTable();
            }

            _taxTable = LoadTableFromFile<List<ListTablePeriods>>(EngineConfigPath("TesterServerTaxes.json"));

            if (_taxTable == null
                || _taxTable.Count == 0)
            {
                _taxTable = GetDefaultRateTable();
            }
        }

        private T LoadTableFromFile<T>(string fileName)
        {
            try
            {
                if (!File.Exists(fileName))
                {
                    return default(T);
                }

                string json = File.ReadAllText(fileName);
                return JsonConvert.DeserializeObject<T>(json);
            }
            catch (Exception error)
            {
                SendLogMessage(error.ToString(), LogMessageType.Error);
                return default(T);
            }
        }

        private void SaveTableToFile(string fileName, object table)
        {
            try
            {
                string json = JsonConvert.SerializeObject(table, Formatting.Indented);
                File.WriteAllText(fileName, json);
            }
            catch (Exception error)
            {
                SendLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void SaveMarginTableSumm()
        {
            SaveTableToFile(EngineConfigPath("TesterServerMarginSumm.json"), _marginTableSumm);
        }

        private void SaveMarginTablePercent()
        {
            SaveTableToFile(EngineConfigPath("TesterServerMarginPercent.json"), _marginTablePercent);
        }

        private void SaveTaxTable()
        {
            SaveTableToFile(EngineConfigPath("TesterServerTaxes.json"), _taxTable);
        }

        private List<ListTablePeriods> GetDefaultRateTable()
        {
            List<ListTablePeriods> list = new List<ListTablePeriods>();

            for (int i = 2000; i < 2031; i++)
            {
                list.Add(new ListTablePeriods() { Year = i, Rate = 13 });
            }

            return list;
        }

        private Dictionary<int, List<ListTableSumm>> GetDefaultMarginSummTable()
        {
            Dictionary<int, List<ListTableSumm>> result = new Dictionary<int, List<ListTableSumm>>();

            for (int year = 2000; year < 2031; year++)
            {
                result[year] = GetDefaultMarginSummToYear(year);
            }

            return result;
        }

        private List<ListTableSumm> GetDefaultMarginSummToYear(int year)
        {
            List<ListTableSumm> list = new List<ListTableSumm>();

            if (year >= 2024)
            {
                list.Add(new ListTableSumm() { Summ = 5000, TypeValue = TypeValueTableSumm.Absolute, Rate = 0 });
                list.Add(new ListTableSumm() { Summ = 50000, TypeValue = TypeValueTableSumm.Absolute, Rate = 45 });
                list.Add(new ListTableSumm() { Summ = 100000, TypeValue = TypeValueTableSumm.Absolute, Rate = 90 });
                list.Add(new ListTableSumm() { Summ = 250000, TypeValue = TypeValueTableSumm.Absolute, Rate = 215 });
                list.Add(new ListTableSumm() { Summ = 500000, TypeValue = TypeValueTableSumm.Absolute, Rate = 430 });
                list.Add(new ListTableSumm() { Summ = 1000000, TypeValue = TypeValueTableSumm.Absolute, Rate = 850 });
                list.Add(new ListTableSumm() { Summ = 2500000, TypeValue = TypeValueTableSumm.Absolute, Rate = 2100 });
                list.Add(new ListTableSumm() { Summ = 5000000, TypeValue = TypeValueTableSumm.Absolute, Rate = 4100 });
                list.Add(new ListTableSumm() { Summ = 10000000, TypeValue = TypeValueTableSumm.Absolute, Rate = 8000 });
                list.Add(new ListTableSumm() { Summ = 25000000, TypeValue = TypeValueTableSumm.Percent, Rate = 0.078m });
                list.Add(new ListTableSumm() { Summ = 50000000, TypeValue = TypeValueTableSumm.Percent, Rate = 0.075m });
                list.Add(new ListTableSumm() { Summ = 60000000, TypeValue = TypeValueTableSumm.Percent, Rate = 0.067m });
            }
            else
            {
                list.Add(new ListTableSumm() { Summ = 50000, TypeValue = TypeValueTableSumm.Absolute, Rate = 25 });
                list.Add(new ListTableSumm() { Summ = 100000, TypeValue = TypeValueTableSumm.Absolute, Rate = 45 });
                list.Add(new ListTableSumm() { Summ = 200000, TypeValue = TypeValueTableSumm.Absolute, Rate = 85 });
                list.Add(new ListTableSumm() { Summ = 300000, TypeValue = TypeValueTableSumm.Absolute, Rate = 115 });
                list.Add(new ListTableSumm() { Summ = 500000, TypeValue = TypeValueTableSumm.Absolute, Rate = 185 });
                list.Add(new ListTableSumm() { Summ = 1000000, TypeValue = TypeValueTableSumm.Absolute, Rate = 365 });
                list.Add(new ListTableSumm() { Summ = 2000000, TypeValue = TypeValueTableSumm.Absolute, Rate = 700 });
                list.Add(new ListTableSumm() { Summ = 5000000, TypeValue = TypeValueTableSumm.Absolute, Rate = 1700 });
                list.Add(new ListTableSumm() { Summ = 6000000, TypeValue = TypeValueTableSumm.Percent, Rate = 0.033m });
            }

            return list;
        }

        #endregion

        /// <summary> Period was normalised. Notice and Error are deduplicated separately: the notice must not hide the Error </summary>
        private bool _testPeriodNormalizedLogged;

        /// <summary> The period is rejected (Save, write, parse). Separate one-shot flag, see _testPeriodNormalizedLogged </summary>
        private bool _testPeriodErrorLogged;

        // Set TF rows the loaded data did not satisfy. Candle loaders fill it, the set-load tail drains it.
        private List<string> _unmetSetTfRows = new List<string>();

        // Last period requested over MCP. MinValue marks a field the request did not send.
        private DateTime _periodRequestStart;

        private DateTime _periodRequestEnd;

        private string _periodRequestSource;

        // Which source supplied the currently applied period. Empty means none was applied.
        private string _appliedPeriodSource = "";

        /// <summary>
        /// The problem with the test period is reported once per session. The reason: the period is loaded from the file by each data folder.
        /// Flags are separate for the normalisation notice and for the error: one message must not mute the other
        /// </summary>
        private void LogTestPeriodOnce(ref bool flag, string message, LogMessageType type)
        {
            if (flag)
            {
                return;
            }

            flag = true;

            SendLogMessage(message, type);
        }

        /// <summary>
        /// Bounds of loaded data are known. Inverted pair from LoadSecurities is not a bounds
        /// </summary>
        public bool HasTestPeriodBounds
        {
            get
            {
                return TimeMin != DateTime.MinValue && TimeMax != DateTime.MinValue && TimeMin <= TimeMax;
            }
        }

        // Placeholders of the test period. SaveSecurityTestSettings writes DateTime.MinValue/MaxValue.ToString(),
        // LoadSecurityTestSettings reads it back without fractional seconds, so after the round-trip the value is not
        // equal to the sentinel. Trading dates can not have year 0001 or 9999, so we detect the placeholder by the year
        static bool IsStartPlaceholder(DateTime time) => time.Year <= 1;

        static bool IsEndPlaceholder(DateTime time) => time.Year >= 9999;

        /// <summary>
        /// To bring the test period to a working state: placeholders of dates - bounds of data, the reversed pair - interchange,
        /// the period without intersection with the data - the whole data range. If the bounds of data are unknown,
        /// the period is not touched and is not invented: TestingStart will not let the test run without the start date
        /// </summary>
        /// <returns>true if the period is usable: the start is set and the end is not earlier than the start</returns>
        public bool NormalizeTestPeriod()
        {
            bool bounds_are_known = HasTestPeriodBounds;
            bool changed = false;

            if (IsStartPlaceholder(TimeStart) && bounds_are_known)
            {
                TimeStart = TimeMin;
                changed = true;
            }

            if ((TimeEnd == DateTime.MinValue || IsEndPlaceholder(TimeEnd)) && bounds_are_known)
            {
                TimeEnd = TimeMax;
                changed = true;
            }

            // dates from the file are swapped only when both are real dates. Placeholder is not the reverse order
            if (TimeStart != DateTime.MinValue &&
                TimeEnd != DateTime.MinValue &&
                !IsEndPlaceholder(TimeEnd) &&
                TimeEnd < TimeStart)
            {
                DateTime hold = TimeStart;
                TimeStart = TimeEnd;
                TimeEnd = hold;
                changed = true;
            }

            if (bounds_are_known)
            {
                // period without intersection with the data is nothing to test on it. Period sticking out of the data is normal:
                // the test starts from the first candle and stops when the data is over
                if (TimeEnd < TimeMin || TimeStart > TimeMax)
                {
                    TimeStart = TimeMin;
                    TimeEnd = TimeMax;
                    changed = true;
                }
            }

            if (changed)
            {
                _appliedPeriodSource = "data bounds";

                LogTestPeriodOnce(ref _testPeriodNormalizedLogged,
                    bounds_are_known
                    ? string.Format(OsLocalization.Market.Label377,
                        TimeMin.ToString(CultureInfo), TimeMax.ToString(CultureInfo))
                    : OsLocalization.Market.Label376,
                    LogMessageType.System);
            }

            return TimeStart != DateTime.MinValue && TimeEnd > TimeStart;
        }

        public void RecordTestPeriodRequest(DateTime start, DateTime end, string source)
        {
            _periodRequestStart = start;
            _periodRequestEnd = end;
            _periodRequestSource = source;
        }

        // A file written by the UI supersedes the last MCP period request: the file becomes the source.
        public void ClearTestPeriodRequest()
        {
            _periodRequestStart = DateTime.MinValue;
            _periodRequestEnd = DateTime.MinValue;
            _periodRequestSource = null;
        }

        private void LogTestPeriodDivergence()
        {
            if (!string.IsNullOrEmpty(_periodRequestSource))
            {
                bool startDiverged = _periodRequestStart != DateTime.MinValue && TimeStart != _periodRequestStart;
                bool endDiverged = _periodRequestEnd != DateTime.MinValue && TimeEnd != _periodRequestEnd;

                if (startDiverged || endDiverged)
                {
                    string requested = "";

                    if (_periodRequestStart != DateTime.MinValue)
                    {
                        requested += " Requested start: " + _periodRequestStart.ToString(CultureInfo);
                    }

                    if (_periodRequestEnd != DateTime.MinValue)
                    {
                        requested += " Requested end: " + _periodRequestEnd.ToString(CultureInfo);
                    }

                    SendLogMessage(OsLocalization.ConvertToLocString("Eng:Test period applied for this run_Ru:Для прогона применён период_")
                        + ". Applied: " + TimeStart.ToString(CultureInfo) + " - " + TimeEnd.ToString(CultureInfo)
                        + ". Source: " + _appliedPeriodSource + "." + requested, LogMessageType.System);
                }

                return;
            }

            // A window widened to the data bounds is already announced by the normalisation notice
            if (_appliedPeriodSource == "SecurityTestSettings.txt" &&
                HasTestPeriodBounds &&
                (TimeStart > TimeMin || TimeEnd < TimeMax))
            {
                SendLogMessage(OsLocalization.ConvertToLocString("Eng:Test period applied for this run_Ru:Для прогона применён период_")
                    + ". Applied: " + TimeStart.ToString(CultureInfo) + " - " + TimeEnd.ToString(CultureInfo)
                    + ". Source: " + _appliedPeriodSource
                    + ". Data bounds: " + TimeMin.ToString(CultureInfo) + " - " + TimeMax.ToString(CultureInfo), LogMessageType.System);
            }
        }

        public void SaveSecurityTestSettings()
        {
            // the period is written as it is. Placeholders and the reversed pair are garbage, the file is not touched
            if (IsStartPlaceholder(TimeStart) ||
                TimeEnd == DateTime.MinValue ||
                IsEndPlaceholder(TimeEnd) ||
                TimeEnd < TimeStart)
            {
                LogTestPeriodOnce(ref _testPeriodErrorLogged, OsLocalization.Market.Label376, LogMessageType.Error);
                return;
            }

            try
            {
                using (StreamWriter writer = new StreamWriter(GetSecurityTestSettingsPath(), false))
                {
                    writer.WriteLine(TimeStart.ToString(CultureInfo));
                    writer.WriteLine(TimeEnd.ToString(CultureInfo));
                }
            }
            catch (DirectoryNotFoundException error)
            {
                LogTestPeriodOnce(ref _testPeriodErrorLogged, OsLocalization.ConvertToLocString("Eng:Failed to save test period. Tester data folder not found_Ru:Не удалось сохранить период тестирования. Папка данных тестера не найдена_") + " " + error.Message, LogMessageType.Error);
            }
            catch (Exception error)
            {
                LogTestPeriodOnce(ref _testPeriodErrorLogged, OsLocalization.ConvertToLocString("Eng:Failed to save test period_Ru:Не удалось сохранить период тестирования_") + " " + error.Message, LogMessageType.Error);
            }
        }

        public void LoadSecurityTestSettings()
        {
            try
            {
                string pathToSettings = GetSecurityTestSettingsPath();
                if (!File.Exists(pathToSettings))
                {
                    return;
                }

                DateTime start = TimeStart;
                DateTime end = TimeEnd;

                using (StreamReader reader = new StreamReader(pathToSettings))
                {
                    string timeStart = reader.ReadLine();
                    if (timeStart != null)
                    {
                        start = Convert.ToDateTime(timeStart, CultureInfo);
                    }
                    string timeEnd = reader.ReadLine();
                    if (timeEnd != null)
                    {
                        end = Convert.ToDateTime(timeEnd, CultureInfo);
                    }
                }

                TimeStart = start;
                TimeEnd = end;
                _appliedPeriodSource = "SecurityTestSettings.txt";

                NormalizeTestPeriod();
            }
            catch (Exception error)
            {
                LogTestPeriodOnce(ref _testPeriodErrorLogged, error.ToString(), LogMessageType.Error);
            }
        }

        private string GetSecurityTestSettingsPath()
        {
            string pathToSettings;

            if (SourceDataType == TesterSourceDataType.Set)
            {
                if (string.IsNullOrWhiteSpace(_activeSet))
                {
                    return "";
                }
                pathToSettings = ResolveSetPath(_activeSet) + "\\SecurityTestSettings.txt";
            }
            else
            {
                if (string.IsNullOrWhiteSpace(_pathToFolder))
                {
                    return "";
                }
                pathToSettings = _pathToFolder + "\\SecurityTestSettings.txt";
            }

            return pathToSettings;
        }

        public static bool IsTesterServiceFile(string fileName)
        {
            return string.Equals(fileName, "SecurityTestSettings.txt", StringComparison.OrdinalIgnoreCase)
                || string.Equals(fileName, "SecuritiesSettings.txt", StringComparison.OrdinalIgnoreCase);
        }

        private string GetSecuritiesSettingsPath()
        {
            string pathToSettings;

            if (SourceDataType == TesterSourceDataType.Set)
            {
                if (string.IsNullOrWhiteSpace(_activeSet))
                {
                    return "";
                }
                pathToSettings = ResolveSetPath(_activeSet) + "\\SecuritiesSettings.txt";
            }
            else
            {
                if (string.IsNullOrWhiteSpace(_pathToFolder))
                {
                    return "";
                }
                pathToSettings = _pathToFolder + "\\SecuritiesSettings.txt";
            }

            return pathToSettings;
        }

        #endregion

        #region Server status

        public ServerConnectStatus ServerStatus
        {
            get { return _serverConnectStatus; }
            private set
            {
                if (value != _serverConnectStatus)
                {
                    _serverConnectStatus = value;
                    if (value == ServerConnectStatus.Connect)
                    {
                        // A fresh Connect session may explain each start rejection once again.
                        _startNullLogged = 0;
                    }
                    SendLogMessage(_serverConnectStatus + OsLocalization.Market.Message7, LogMessageType.Connect);
                    if (ConnectStatusChangeEvent != null)
                    {
                        ConnectStatusChangeEvent(_serverConnectStatus.ToString());
                    }
                }
            }
        }
        private ServerConnectStatus _serverConnectStatus;

        public event Action<string> ConnectStatusChangeEvent;

        public int CountDaysTickNeedToSave { get; set; }

        public bool NeedToSaveTicks { get; set; }

        #endregion

        #region Server time

        public DateTime ServerTime
        {
            get { return _serverTime; }

            private set
            {
                if (value > _serverTime)
                {
                    DateTime lastTime = _serverTime;
                    _serverTime = value;

                    if (_serverTime != lastTime &&
                        TimeServerChangeEvent != null)
                    {
                        TimeServerChangeEvent(_serverTime);
                    }
                }
            }
        }
        private DateTime _serverTime;

        public event Action<DateTime> TimeServerChangeEvent;

        #endregion

        #region Additional part from standard servers

        public void StartServer() { }

        public void StopServer() { }

        public DateTime LastStartServerTime { get; set; }

        #endregion

        #region Management

        private const int OrdersActiveLockTimeoutMs = 30000;

        public void TestingStart()
        {
            TryStartTesting();
        }

        internal bool TryStartTesting()
        {
            try
            {
                if (_lastStartSecurityTime.AddSeconds(5) > DateTime.Now)
                {
                    SendLogMessage(OsLocalization.Market.Message97, LogMessageType.Error);
                    return false;
                }

                // The period is checked before the pause write: a period refusal must leave a running session untouched
                // the period from the file can be stale against the data, we bring it in line before the start
                NormalizeTestPeriod();

                LogTestPeriodDivergence();

                if (TimeStart == DateTime.MinValue)
                {
                    SendLogMessage(OsLocalization.Market.Message47, LogMessageType.System);
                    return false;
                }

                // the end earlier than the start is not a period: it would stop the test on the first tick by the timer message
                if (TimeEnd <= TimeStart)
                {
                    SendLogMessage(OsLocalization.Market.Label376, LogMessageType.System);
                    return false;
                }

                // Fail before mutating TesterRegime, candles, portfolio or NumberGen if the active-orders lock is stuck.
                // A single stopwatch enforces the 30s total budget across the pre-check and final clear.
                System.Diagnostics.Stopwatch lockWaitWatch = System.Diagnostics.Stopwatch.StartNew();
                if (!TryWaitOrdersLockForStart(OrdersActiveLockTimeoutMs))
                {
                    SendLogMessage("Tester start timed out waiting for active orders", LogMessageType.Error);
                    return false;
                }
                lockWaitWatch.Stop();

                bool resumeFromPause;
                lock (_tabAccountsLock)
                {
                    resumeFromPause = TesterRegime != TesterRegime.NotActive;
                    TesterRegime = TesterRegime.Pause;
                }
                Thread.Sleep(200);
                _serverTime = DateTime.MinValue;
                TestingFastIsActivate = false;

                ServerMaster.ClearOrders();

                if (_candleSeriesTesterActivate != null)
                {
                    for (int i = 0; i < _candleSeriesTesterActivate.Count; i++)
                    {
                        _candleSeriesTesterActivate[i].Clear();
                    }
                }

                _candleSeriesTesterActivate = new List<SecurityTester>();

                int countSeriesInLastTest = _candleManager.ActiveSeriesCount;

                _candleManager.Clear();

                if (NeedToReconnectEvent != null)
                {
                    NeedToReconnectEvent();
                }

                int timeToWaitConnect = 100 + countSeriesInLastTest * 60;

                if (timeToWaitConnect > 10000)
                {
                    timeToWaitConnect = 10000;
                }

                if (timeToWaitConnect < 1000)
                {
                    timeToWaitConnect = 1000;
                }

                Thread.Sleep(timeToWaitConnect);

                // One-shot zero budget: only a count that never turned positive ends the wait early
                const int zeroSeriesBudgetMs = 3000;

                int lastActiveCount = -1;
                int stableMs = 0;
                int waitSeriesMs = 0;
                int zeroMs = 0;
                bool sawSeriesOnce = false;

                // ожидание «серий сколько в прошлом прогоне» невыполнимо,
                // когда набор подписок между прогонами сократился (BUG-0187):
                // ориентируемся на стабильность счётчика, потолок ожидания прежний
                while (stableMs < 3000
                       && waitSeriesMs < 120000)
                {
                    int currentCount = _candleManager.ActiveSeriesCount;

                    if (currentCount > 0)
                    {
                        sawSeriesOnce = true;

                        if (currentCount == lastActiveCount)
                        {
                            stableMs += 50;
                        }
                        else
                        {
                            lastActiveCount = currentCount;
                            stableMs = 0;
                        }
                    }
                    else if (!sawSeriesOnce)
                    {
                        zeroMs += 50;

                        if (zeroMs >= zeroSeriesBudgetMs)
                        {
                            break;
                        }
                    }
                    else
                    {
                        lastActiveCount = currentCount;
                        stableMs = 0;
                    }

                    Thread.Sleep(50);
                    waitSeriesMs += 50;
                }

                // A fresh read also catches the ceiling exit and the flapping that ended at zero
                if (_candleManager.ActiveSeriesCount == 0)
                {
                    SendLogMessage(OsLocalization.Market.Message38, LogMessageType.Error);
                    return false;
                }

                // The start notice is emitted once the run is committed and nothing above refused it
                SendLogMessage(OsLocalization.Market.Message35, LogMessageType.System);

                _allTrades = null;

                // The clock starts at the test start time. The seed is cut to the start of the start
                // minute: candle delivery matches TimeNow against the candle TimeStart, so a fractional
                // seed never equals an aligned candle. The dead zone is at most 59s and progress is clamped.
                DateTime timeStartSeed = new DateTime(TimeStart.Year, TimeStart.Month, TimeStart.Day,
                    TimeStart.Hour, TimeStart.Minute, 0);
                TimeNow = timeStartSeed;
                _firstLoadPending = true;

                if (_portfolios != null && _portfolios.Count != 0)
                {
                    _portfolios[0].ValueCurrent = StartPortfolio;
                    _portfolios[0].ValueBegin = StartPortfolio;
                    _portfolios[0].ValueBlocked = 0;
                    _portfolios[0].ClearPositionOnBoard();
                }

                ResetTabAccounts();

                ProfitArray = new List<decimal>();

                _dataIsActive = false;

                // the tester server is a reusable singleton: a stale gate from the previous run would suppress the event for the whole repeat run
                _timeLastEventNextMinute = DateTime.MinValue;

                if (resumeFromPause == false)
                {
                    NumberGen.ResetToZeroInTester();
                }

                // BUG-0485: TestingStart runs on its own start thread (TesterServerUi button spawns
                // a Thread :891; the MCP path goes through TesterApi), while the worker may still be
                // iterating the previous run's list
                _ordersEmitDepth++;
                try
                {
                    int remainingLockWaitMs = Math.Max(0, OrdersActiveLockTimeoutMs - (int)lockWaitWatch.ElapsedMilliseconds);
                    if (!TryClearOrdersForStart(remainingLockWaitMs))
                    {
                        TesterRegime = TesterRegime.NotActive;
                        SendLogMessage("Tester start timed out waiting for active orders", LogMessageType.Error);
                        return false;
                    }
                }
                finally
                {
                    _ordersEmitDepth--;
                    if (_ordersEmitDepth == 0)
                    {
                        DrainDeferredOrderEvents();
                    }
                }

                DividendPayments?.Clear();
                _processedDividendKeys?.Clear();
                _pendingDividendPayments?.Clear();
                _lastCheckDividendDay = DateTime.MinValue;

                MarginPayments?.Clear();
                TaxPayments?.Clear();
                _lastCheckMarginDay = DateTime.MinValue;
                _lastTaxYear = 0;

                _fundingAccrual?.Reset();

                Thread.Sleep(2000);

                if (TestingStartEvent != null)
                {
                    try
                    {
                        TestingStartEvent();
                    }
                    catch (Exception ex)
                    {
                        SendLogMessage(ex.ToString(), LogMessageType.Error);
                    }
                }

                TesterRegime = TesterRegime.Play;
                return true;
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);
                return false;
            }
        }

        internal bool TryWaitOrdersLockForStart(int timeoutMs)
        {
            bool lockTaken = false;
            try
            {
                Monitor.TryEnter(_ordersActiveLocker, timeoutMs, ref lockTaken);
                return lockTaken;
            }
            finally
            {
                if (lockTaken)
                {
                    Monitor.Exit(_ordersActiveLocker);
                }
            }
        }

        internal bool TryClearOrdersForStart(int timeoutMs)
        {
            bool lockTaken = false;
            try
            {
                Monitor.TryEnter(_ordersActiveLocker, timeoutMs, ref lockTaken);
                if (!lockTaken)
                {
                    return false;
                }

                OrdersActive.Clear();
                return true;
            }
            finally
            {
                if (lockTaken)
                {
                    Monitor.Exit(_ordersActiveLocker);
                }
            }
        }

        public bool IsAlreadyStarted;

        public void TestingFastOnOff()
        {
            try
            {
                if (TesterRegime == TesterRegime.NotActive)
                {
                    return;
                }
                if (_dataIsActive == false)
                {
                    return;
                }

                TesterRegime = TesterRegime.Play;

                if (TestingFastIsActivate == false)
                {
                    TestingFastIsActivate = true;
                }
                else
                {
                    TestingFastIsActivate = false;
                }

                // BUG-0485 rework round 4: called from under _ordersActiveLocker on the FF path
                // (CheckWaitOrdersRegime); the raise goes through the deferred queue (see TesterRegime)
                EmitOrderEventDelayed(() =>
                {
                    Action handler = TestingFastEvent;
                    if (handler != null)
                    {
                        handler();
                    }
                });
            }
            catch (Exception error)
            {
                SendLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        public bool TestingFastIsActivate;

        /// <summary>
        /// True when the tester has started receiving data (first candle/tick/depth).
        /// Fast-forward can only be enabled after this becomes true.
        /// </summary>
        public bool DataIsActive
        {
            get { return _dataIsActive; }
        }

        public void TestingPausePlay()
        {
            if (TesterRegime == TesterRegime.NotActive)
            {
                return;
            }
            if (TesterRegime == TesterRegime.Play)
            {
                TesterRegime = TesterRegime.Pause;
            }
            else
            {
                TesterRegime = TesterRegime.Play;
            }
        }

        public void TestingPlusOne()
        {
            if (TesterRegime == TesterRegime.NotActive)
            {
                return;
            }
            TesterRegime = TesterRegime.PlusOne;
        }

        public void ToNextPositionActionTestingFast()
        {
            if (TesterRegime == TesterRegime.NotActive)
            {
                return;
            }
            _waitSomeActionInPosition = true;

            if (TestingFastIsActivate == false)
            {
                TestingFastOnOff();
            }
        }

        private void CheckWaitOrdersRegime()
        {
            if (_waitSomeActionInPosition == true)
            {
                _waitSomeActionInPosition = false;

                if (TestingFastIsActivate == true)
                {
                    TestingFastOnOff();

                }
                TesterRegime = TesterRegime.Pause;
            }
        }

        public void ToDateTimeTestingFast(DateTime timeToGo)
        {
            if (TesterRegime == TesterRegime.NotActive)
            {
                return;
            }
            if (timeToGo < TimeNow)
            {
                return;
            }

            _timeWeAwaitToStopFastRegime = timeToGo;

            if (TestingFastIsActivate == false)
            {
                TestingFastOnOff();
            }
        }

        private void CheckGoTo()
        {
            if (_timeWeAwaitToStopFastRegime != DateTime.MinValue &&
               _timeWeAwaitToStopFastRegime < TimeNow)
            {
                _timeWeAwaitToStopFastRegime = DateTime.MinValue;

                if (TestingFastIsActivate)
                {
                    TestingFastOnOff();
                }

                TesterRegime = TesterRegime.Pause;
            }
        }

        private DateTime _timeWeAwaitToStopFastRegime;

        private bool _waitSomeActionInPosition;

        public event Action TestingStartEvent;

        public event Action TestingFastEvent;

        public event Action TestingEndEvent;

        public event Action TestingNewSecurityEvent;

        /// <summary>
        /// notify subscribers about the change of the testing period from outside the UI
        /// </summary>
        public void NotifyTestPeriodChanged()
        {
            try
            {
                if (TestingNewSecurityEvent != null)
                {
                    TestingNewSecurityEvent();
                }
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        #endregion

        #region Main thread work place

        private Thread _worker;

        private void WorkThreadArea()
        {
            Thread.Sleep(2000);

            while (true)
            {
                try
                {
                    if (_serverConnectStatus != ServerConnectStatus.Connect)
                    {
                        if (Securities != null && Securities.Count != 0)
                        {
                            ServerStatus = ServerConnectStatus.Connect;
                        }
                    }

                    if (_serverConnectStatus == ServerConnectStatus.Connect)
                    {
                        if (Securities == null || Securities.Count == 0)
                        {
                            ServerStatus = ServerConnectStatus.Disconnect;
                        }
                    }

                    if (_portfolios.Count == 0)
                    {
                        CreatePortfolio();
                    }

                    if (_needToReloadSecurities)
                    {
                        _needToReloadSecurities = false;
                        // A run started inside the reload window must wait for an explicit restart until the reload completes.
                        if (TesterRegime == TesterRegime.Play || TesterRegime == TesterRegime.PlusOne)
                        {
                            SendLogMessage(OsLocalization.ConvertToLocString("Eng:Pending data reload takes priority over the run. The run is stopped, restart the test after the reload_Ru:Ожидающая перезагрузка данных приоритетнее прогона. Прогон остановлен, перезапустите тест после перезагрузки_"), LogMessageType.System);
                        }
                        TesterRegime = TesterRegime.NotActive;
                        LoadSecurities();
                        // The Folder branch sets _dataIsReady with zero files, the count check gates the success line.
                        if (_dataIsReady && (Securities?.Count ?? 0) > 0)
                        {
                            SendLogMessage(OsLocalization.ConvertToLocString("Eng:Tester data reload is complete. Start the test_Ru:Перезагрузка данных Тестера завершена. Запустите тест_"), LogMessageType.System);
                        }
                        else
                        {
                            SendLogMessage(OsLocalization.ConvertToLocString("Eng:Tester data reload not completed. Settings are not applied, see log_Ru:Перезагрузка данных Тестера не завершена. Настройки не применились, см. журнал_"), LogMessageType.System);
                        }
                    }

                    if (TesterRegime == TesterRegime.Pause ||
                        TesterRegime == TesterRegime.NotActive)
                    {
                        Thread.Sleep(500);
                        continue;
                    }

                    if (!_dataIsReady)
                    {
                        SendLogMessage(OsLocalization.Market.Message48, LogMessageType.System);
                        TesterRegime = TesterRegime.NotActive;
                        continue;
                    }

                    if (TesterRegime == TesterRegime.PlusOne)
                    {
                        if (TesterRegime != TesterRegime.Pause)
                        {
                            LoadNextData();
                        }
                        CheckOrders();
                        continue;
                    }
                    else if (TesterRegime == TesterRegime.Play)
                    {
                        LoadNextData();
                        CheckOrders();
                        CheckDividends(TimeNow);
                        CheckMarginAndTaxes(TimeNow);
                        CheckFunding(TimeNow);
                    }
                }
                catch (Exception error)
                {
                    SendLogMessage(error.ToString(), LogMessageType.Error);
                    // Crash in test thread: finish the run once, otherwise it hangs in Play forever.
                    try
                    {
                        if (TesterRegime == TesterRegime.Play)
                        {
                            TesterRegime = TesterRegime.Pause;
                            SendLogMessage(OsLocalization.ConvertToLocString("Eng:Test stopped. Critical error in test thread_Ru:Тест остановлен. Критическая ошибка в потоке теста_"), LogMessageType.Error);
                            if (TestingEndEvent != null)
                            {
                                TestingEndEvent();
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        SendLogMessage(ex.ToString(), LogMessageType.Error);
                    }
                    Thread.Sleep(1000);
                }
            }
        }

        private TimeAddInTestType _timeAddType;

        private bool _dataIsActive;

        // The first tick after TestingStart must sample data at TimeStart itself:
        // advancing first would skip the candle sitting on the period start
        private bool _firstLoadPending;

        private bool _needToReloadSecurities;

        public TesterRegime TesterRegime
        {
            get { return _testerRegime; }
            set
            {
                if (_testerRegime == value)
                {
                    return;
                }
                _testerRegime = value;

                // BUG-0485 rework round 4: the fast-forward path reaches this setter under
                // _ordersActiveLocker (ExecuteOnBoardOrder -> CheckWaitOrdersRegime -> Pause, and
                // TestingFastOnOff -> Play). The field is written synchronously, so no worker logic
                // sees a change; the raise leaves the locker region via the deferred queue.
                TesterRegime regime = value;
                EmitOrderEventDelayed(() =>
                {
                    Action<TesterRegime> handler = TestRegimeChangeEvent;
                    if (handler != null)
                    {
                        handler(regime);
                    }
                });
            }
        }
        private TesterRegime _testerRegime;

        public event Action<TesterRegime> TestRegimeChangeEvent;

        private void CreatePortfolio()
        {

            Portfolio portfolio = new Portfolio();
            portfolio.Number = "GodMode";
            portfolio.ValueBegin = 1000000;
            portfolio.ValueBlocked = 0;
            portfolio.ValueCurrent = 1000000;
            portfolio.ServerUniqueName = ServerNameAndPrefix;
            ProfitArray = new List<decimal>();

            _portfolios = new List<Portfolio>();

            UpdatePortfolios(new[] { portfolio }.ToList());
        }

        private void TesterServer_NeedToCheckOrders()
        {
            CheckOrders();
        }

        private TimeSpan GetTimeSpan(StreamReader reader, TimeSpan firstInterval)
        {

            Candle lastCandle = null;

            // A non-positive first interval must not seed the minimum: the file gate needs Zero on EOF
            TimeSpan lastTimeSpan = firstInterval > TimeSpan.Zero ? firstInterval : TimeSpan.MaxValue;

            int counter = 0;

            while (true)
            {
                if (reader.EndOfStream)
                {
                    if (lastTimeSpan != TimeSpan.MaxValue)
                    {
                        return lastTimeSpan;
                    }
                    return TimeSpan.Zero;
                }

                if (lastCandle == null)
                {
                    lastCandle = new Candle();
                    lastCandle.SetCandleFromString(reader.ReadLine());
                    continue;
                }

                var currentCandle = new Candle();
                currentCandle.SetCandleFromString(reader.ReadLine());

                var currentTimeSpan = currentCandle.TimeStart - lastCandle.TimeStart;

                lastCandle = currentCandle;

                if (currentTimeSpan < lastTimeSpan)
                {
                    lastTimeSpan = currentTimeSpan;
                    continue;
                }

                if (currentTimeSpan == lastTimeSpan)
                {
                    counter++;
                }

                if (counter >= 100)
                {
                    return lastTimeSpan;
                }
            }
        }

        private void LoadNextData()
        {
            if (TimeNow > TimeEnd)
            {
                TesterRegime = TesterRegime.Pause;

                SendLogMessage(OsLocalization.Market.Message37, LogMessageType.System);
                if (TestingEndEvent != null)
                {
                    TestingEndEvent();
                }
                return;
            }

            if (_candleSeriesTesterActivate == null ||
                _candleSeriesTesterActivate.Count == 0)
            {
                TesterRegime = TesterRegime.Pause;

                SendLogMessage(OsLocalization.Market.Message38,
                    LogMessageType.System);
                if (TestingEndEvent != null)
                {
                    TestingEndEvent();
                }
                return;
            }

            // The first tick after start does not advance: the clock was seeded at TimeStart
            // and must deliver the data of the period start itself
            if (_firstLoadPending)
            {
                _firstLoadPending = false;
            }
            else if (_dataIsActive == false)
            {
                TimeNow = TimeNow.AddSeconds(1);
            }
            else if (_timeAddType == TimeAddInTestType.Millisecond)
            {
                TimeNow = TimeNow.AddMilliseconds(1);
            }
            else if (_timeAddType == TimeAddInTestType.Second)
            {
                TimeNow = TimeNow.AddSeconds(1);
            }
            else if (_timeAddType == TimeAddInTestType.Minute)
            {
                TimeNow = TimeNow.AddMinutes(1);
            }

            CheckGoTo();

            //_waitSomeActionInPosition;


            for (int i = 0; _candleSeriesTesterActivate != null && i < _candleSeriesTesterActivate.Count; i++)
            {
                _candleSeriesTesterActivate[i].Load(TimeNow);
            }

            // Every active candle file has reported EOF (SecurityTester.DataExhausted) while the clock
            // stays inside the period, so the timer stop is far ahead. Stop through the standard end
            // path: otherwise the run goes silent and burns the period doing nothing
            // Ticks and market depth keep their own end-of-data semantics and are not matched here
            if (_dataIsActive && AllCandleDataExhausted())
            {
                TesterRegime = TesterRegime.Pause;

                SendLogMessage(OsLocalization.ConvertToLocString(
                    "Eng:Test stopped. The tester data is exhausted before the end of the test period_Ru:Тест остановлен. Данные в тестере исчерпаны раньше конца периметра теста_"),
                    LogMessageType.System);

                if (TestingEndEvent != null)
                {
                    TestingEndEvent();
                }

                return;
            }

            if (EndNextMinuteWithCandlesEvent != null
                && _timeAddType == TimeAddInTestType.Minute
                && _timeLastCandle == TimeNow)
            {
                EndNextMinuteWithCandlesEvent();
            }

            // Sub-minute regimes (ticks, market depth, sub-minute candles): the old candle gate never fires there — no candle pipeline (ticks, depth) or candles built sub-minute so _timeLastCandle never matches the minute boundary. Raise the event once at each minute boundary; readiness criterion is delivered data.
            if (EndNextMinuteWithCandlesEvent != null
                && _timeAddType != TimeAddInTestType.Minute
                && _dataIsActive)
            {
                DateTime minuteNow = new DateTime(TimeNow.Year, TimeNow.Month, TimeNow.Day, TimeNow.Hour, TimeNow.Minute, 0);
                if (minuteNow > _timeLastEventNextMinute)
                {
                    _timeLastEventNextMinute = minuteNow;
                    EndNextMinuteWithCandlesEvent();
                }
            }
        }

        private DateTime _timeLastCandle;

        // True when every activated entry is a candle file with no data left ahead
        // of the running clock. Two seals count: the EOF flag from CheckCandles, and a per-security
        // data end strictly inside the period (the gate in CheckCandles then suppresses reads, so
        // the flag never appears). A mixed candle+tick run stays false on purpose: ticks report
        // neither seal and must run to the period stop
        private bool AllCandleDataExhausted()
        {
            List<SecurityTester> entries = _candleSeriesTesterActivate;

            if (entries == null || entries.Count == 0)
            {
                return false;
            }

            for (int i = 0; i < entries.Count; i++)
            {
                SecurityTester entry = entries[i];

                if (entry.DataType != SecurityTesterDataType.Candle)
                {
                    return false;
                }

                if (entry.DataExhausted)
                {
                    continue;
                }

                if (entry.TimeEnd != DateTime.MinValue &&
                    entry.TimeEnd < TimeEnd &&
                    TimeNow >= entry.TimeEnd)
                {
                    continue;
                }

                return false;
            }

            return true;
        }

        // True on any pause at data EOF: exhaustion stop and a manual pause after EOF read the same.
        public bool IsDataExhaustedPause
            => _dataIsActive && TesterRegime == TesterRegime.Pause && AllCandleDataExhausted();

        private DateTime _timeLastEventNextMinute;

        public event Action EndNextMinuteWithCandlesEvent;

        #endregion

        #region Orders 1. Check order execution

        private void CheckOrders()
        {
            // BUG-0485: worker-thread side of the OrdersActive contract. Re-entrancy is required:
            // on day rollover CheckRejectOrdersOnClearing calls CancelOnBoardOrder, which takes
            // the same locker. A foreign callback never runs under _ordersActiveLocker: events
            // raised inside the region are deferred to the region exit (EmitOrderEventDelayed).
            _ordersEmitDepth++;
            try
            {
                lock (_ordersActiveLocker)
                {
                    CheckOrdersLocked();
                }
            }
            finally
            {
                _ordersEmitDepth--;
                if (_ordersEmitDepth == 0)
                {
                    DrainDeferredOrderEvents();
                }
            }
        }

        private void CheckOrdersLocked()
        {
            if (OrdersActive.Count == 0)
            {
                return;
            }

            CheckRejectOrdersOnClearing(OrdersActive, ServerTime);

            for (int i = 0; i < OrdersActive.Count; i++)
            {
                Order order = OrdersActive[i];
                // check availability of securities on the market / проверяем наличие инструмента на рынке

                SecurityTester security = null;

                if (order.MySecurityInTester != null)
                {
                    security = order.MySecurityInTester;
                }
                else
                {
                    security = GetMySecurity(order);
                    order.MySecurityInTester = security;
                }

                if (security == null)
                {
                    continue;
                }

                if (security.DataType == SecurityTesterDataType.Tick)
                { // test with using ticks / прогон на тиках

                    List<Trade> lastTrades = security.LastTradeSeries;

                    // BUG-0492: in day lacunas (weekends, holidays, holes in the archive) the tick file
                    // yields nothing for the new day and LastTradeSeries keeps yesterday's trades; stops
                    // are executed on them. Freshness gate by TimeNow: ServerTime is frozen in a lacuna
                    // (written only on data arrival), so it cannot be the predicate.
                    if (lastTrades != null
                        && lastTrades.Count != 0
                        && lastTrades[lastTrades.Count - 1].Time.Date == TimeNow.Date
                        && CheckOrdersInTickTest(order, lastTrades[lastTrades.Count - 1], false, security.IsNewDayTrade))
                    {
                        i--;
                        break;
                    }
                }
                else if (security.DataType == SecurityTesterDataType.Candle)
                { // test with using candles / прогон на свечках
                    Candle lastCandle = security.LastCandle;

                    // no candle of this series arrived yet: leave price unfilled, execution takes it from the first candle
                    if (order.Price == 0 && lastCandle != null)
                    {
                        order.Price = lastCandle.Open;
                    }

                    if (CheckOrdersInCandleTest(order, lastCandle))
                    {
                        i--;
                    }
                }
                else if (security.DataType == SecurityTesterDataType.MarketDepth)
                {
                    // test using market data (Tick, MarketDepth) / тест с использованием рыночных данных (Тики, стакан)

                    if (order.MySecurityInTester.LastMarketDepth == null)
                    {
                        List<Trade> lastTrades = security.LastTradeSeries;

                        // BUG-0488: in day lacunas (weekends, holidays, holes in the archive) the file for
                        // the new day is not found and LastTradeSeries keeps yesterday's trades; stops are
                        // executed on them. Freshness gate by TimeNow: ServerTime is frozen in a lacuna
                        // (written only on data arrival), so it cannot be the predicate.
                        if (lastTrades != null
                            && lastTrades.Count != 0
                            && lastTrades[lastTrades.Count - 1].Time.Date == TimeNow.Date
                            && CheckOrdersInTickTest(order, lastTrades[lastTrades.Count - 1], false, security.IsNewDayTrade))
                        {
                            i--;
                            break;
                        }
                    }
                    else
                    {
                        // BUG-0488: same as with the trade series above: on the other side of the day
                        // boundary a stale depth must not execute orders (stops bypass price guards inside
                        // CheckOrdersInMarketDepthTest). Predicate and re-lookup trigger by date from TimeNow.
                        if (order.MySecurityInTester.LastMarketDepth.Time.Date != TimeNow.Date)
                        {
                            security = GetMySecurity(order);
                            order.MySecurityInTester = security;
                            if (security == null)
                            {
                                continue; // BUG-0476: re-lookup may return null (data-gate in GetMySecurity). Silent wait as the :1419 gate: cache is already wiped, next frame re-runs the initial lookup
                            }
                        }

                        if (security?.LastMarketDepth == null
                            || security.LastMarketDepth.Time.Date != TimeNow.Date)
                        {
                            continue;
                        }

                        MarketDepth depth = security.LastMarketDepth;

                        if (CheckOrdersInMarketDepthTest(order, depth))
                        {
                            i--;
                        }
                    }
                }
            }
        }

        // BUG-0485: mutates OrdersActive. Every call path (CheckOrders, worker loop and the
        // submission stop-fire) holds _ordersActiveLocker. New callers must lock around this call.
        private bool CheckOrdersInCandleTest(Order order, Candle lastCandle)
        {
            decimal minPrice = decimal.MaxValue;
            decimal maxPrice = 0;
            decimal openPrice = 0;
            DateTime time = ServerTime;

            if (lastCandle != null)
            {
                minPrice = lastCandle.Low;
                maxPrice = lastCandle.High;
                openPrice = lastCandle.Open;
                time = lastCandle.TimeStart;
            }

            if (time <= order.TimeCallBack
                && order.IsStopOrProfit != true)
            {
                //CanselOnBoardOrder(order);
                return false;
            }

            if (order.IsStopOrProfit)
            {
                if (lastCandle == null)
                {
                    // stop cannot trigger on a series without a single candle: silently wait for the first one
                    return false;
                }

                int slippage = 0;

                if (_slippageToStopOrder > 0)
                {
                    slippage = _slippageToStopOrder;
                }

                decimal realPrice = order.Price;

                if (order.Side == Side.Buy)
                {
                    if (minPrice > realPrice)
                    {
                        realPrice = lastCandle.Open;
                    }
                }
                if (order.Side == Side.Sell)
                {
                    if (maxPrice < realPrice)
                    {
                        realPrice = lastCandle.Open;
                    }
                }

                ExecuteOnBoardOrder(order, realPrice, time, slippage);

                for (int i = 0; i < OrdersActive.Count; i++)
                {
                    if (OrdersActive[i].NumberUser == order.NumberUser)
                    {
                        OrdersActive.RemoveAt(i);
                        break;
                    }
                }

                return true;
            }

            if (order.TypeOrder == OrderPriceType.Market)
            {
                if (lastCandle == null)
                {
                    // market fills on its own next candle; with none delivered yet - silent wait, as below for the same candle
                    return false;
                }

                if (order.TimeCreate >= lastCandle.TimeStart)
                {
                    return false;
                }

                decimal realPrice = lastCandle.Open;

                ExecuteOnBoardOrder(order, realPrice, time, MarketSlippageSteps);

                for (int i = 0; i < OrdersActive.Count; i++)
                {
                    if (OrdersActive[i].NumberUser == order.NumberUser)
                    {
                        OrdersActive.RemoveAt(i);
                        break;
                    }
                }

                return true;
            }

            // check whether the order passed / проверяем, прошёл ли ордер
            if (order.Side == Side.Buy)
            {
                if ((OrderExecutionType == OrderExecutionType.Intersection && order.Price > minPrice)
                    ||
                    (OrderExecutionType == OrderExecutionType.Touch && order.Price >= minPrice)
                    ||
                    (OrderExecutionType == OrderExecutionType.FiftyFifty &&
                    _lastOrderExecutionTypeInFiftyFiftyType == OrderExecutionType.Intersection &&
                    order.Price > minPrice)
                    ||
                    (OrderExecutionType == OrderExecutionType.FiftyFifty &&
                    _lastOrderExecutionTypeInFiftyFiftyType == OrderExecutionType.Touch &&
                    order.Price >= minPrice)
                    )
                {// execute / исполняем

                    decimal realPrice = order.Price;

                    if (realPrice > openPrice && order.IsStopOrProfit == false)
                    {
                        // if order is not quotation and put into the market / если заявка не котировачная и выставлена в рынок
                        realPrice = openPrice;
                    }
                    else if (order.IsStopOrProfit
                        && order.Price > maxPrice)
                    {
                        realPrice = maxPrice;
                    }

                    int slippage = 0;

                    if (order.IsStopOrProfit && _slippageToStopOrder > 0)
                    {
                        slippage = _slippageToStopOrder;
                    }
                    else if (order.IsStopOrProfit == false && _slippageToSimpleOrder > 0)
                    {
                        slippage = _slippageToSimpleOrder;
                    }

                    if (realPrice > maxPrice)
                    {
                        realPrice = maxPrice;
                    }

                    ExecuteOnBoardOrder(order, realPrice, time, slippage);

                    for (int i = 0; i < OrdersActive.Count; i++)
                    {
                        if (OrdersActive[i].NumberUser == order.NumberUser)
                        {
                            OrdersActive.RemoveAt(i);
                            break;
                        }
                    }

                    if (OrderExecutionType == OrderExecutionType.FiftyFifty)
                    {
                        if (_lastOrderExecutionTypeInFiftyFiftyType == OrderExecutionType.Touch)
                        { _lastOrderExecutionTypeInFiftyFiftyType = OrderExecutionType.Intersection; }
                        else
                        { _lastOrderExecutionTypeInFiftyFiftyType = OrderExecutionType.Touch; }
                    }

                    return true;
                }
            }

            if (order.Side == Side.Sell)
            {
                // Price==0 is a placeholder, not a quote: before the first candle maxPrice/minPrice stay
                // unpopulated (0 / decimal.MaxValue) and the Touch variants would execute at decimal.MaxValue
                // via the clamp below; the caller fills the price whenever a candle exists, so wait for one
                if (order.Price > 0
                    && ((OrderExecutionType == OrderExecutionType.Intersection && order.Price < maxPrice)
                    ||
                    (OrderExecutionType == OrderExecutionType.Touch && order.Price <= maxPrice)
                    ||
                    (OrderExecutionType == OrderExecutionType.FiftyFifty &&
                     _lastOrderExecutionTypeInFiftyFiftyType == OrderExecutionType.Intersection &&
                     order.Price < maxPrice)
                    ||
                    (OrderExecutionType == OrderExecutionType.FiftyFifty &&
                     _lastOrderExecutionTypeInFiftyFiftyType == OrderExecutionType.Touch &&
                     order.Price <= maxPrice)
                    ))
                {
                    // execute / исполняем
                    decimal realPrice = order.Price;

                    if (realPrice < openPrice && order.IsStopOrProfit == false)
                    {
                        // if order is not quotation and put into the market / если заявка не котировачная и выставлена в рынок
                        realPrice = openPrice;
                    }
                    else if (order.IsStopOrProfit && order.Price < minPrice)
                    {
                        realPrice = minPrice;
                    }

                    int slippage = 0;
                    if (order.IsStopOrProfit && _slippageToStopOrder > 0)
                    {
                        slippage = _slippageToStopOrder;
                    }
                    else if (order.IsStopOrProfit == false && _slippageToSimpleOrder > 0)
                    {
                        slippage = _slippageToSimpleOrder;
                    }

                    if (realPrice < minPrice)
                    {
                        realPrice = minPrice;
                    }

                    ExecuteOnBoardOrder(order, realPrice, time, slippage);

                    for (int i = 0; i < OrdersActive.Count; i++)
                    {
                        if (OrdersActive[i].NumberUser == order.NumberUser)
                        {
                            OrdersActive.RemoveAt(i);
                            break;
                        }
                    }

                    if (OrderExecutionType == OrderExecutionType.FiftyFifty)
                    {
                        if (_lastOrderExecutionTypeInFiftyFiftyType == OrderExecutionType.Touch)
                        { _lastOrderExecutionTypeInFiftyFiftyType = OrderExecutionType.Intersection; }
                        else
                        { _lastOrderExecutionTypeInFiftyFiftyType = OrderExecutionType.Touch; }
                    }

                    return true;
                }
            }

            // order didn't execute. check if it's time to recall / ордер не `исполнился. проверяем, не пора ли отзывать

            if (order.OrderTypeTime == OrderTypeTime.Specified)
            {
                if (order.TimeCallBack.Add(order.LifeTime) <= ServerTime)
                {
                    CancelOnBoardOrder(order);
                    return true;
                }
            }

            return false;
        }

        // BUG-0485: mutates OrdersActive. Every call path (CheckOrders, worker loop and the
        // submission stop-fire) holds _ordersActiveLocker. New callers must lock around this call.
        private bool CheckOrdersInTickTest(Order order, Trade lastTrade, bool firstTime, bool isNewDay)
        {
            SecurityTester security = null;

            if (order.MySecurityInTester != null)
            {
                security = order.MySecurityInTester;
            }
            else
            {
                security = SecuritiesTester.Find(tester => tester.Security.Name == order.SecurityNameCode);
                order.MySecurityInTester = security;
            }

            if (security == null)
            {
                return false;
            }

            if (order.IsStopOrProfit)
            {
                if (lastTrade == null)
                {
                    // stop cannot trigger on a series without a single tick: silently wait for the first one
                    return false;
                }
                int slippage = 0;
                if (_slippageToStopOrder > 0)
                {
                    slippage = _slippageToStopOrder;
                }
                decimal realPrice = order.Price;

                if (isNewDay == true)
                {
                    realPrice = lastTrade.Price;
                }

                ExecuteOnBoardOrder(order, realPrice, lastTrade.Time, slippage);

                for (int i = 0; i < OrdersActive.Count; i++)
                {
                    if (OrdersActive[i].NumberUser == order.NumberUser)
                    {
                        OrdersActive.RemoveAt(i);
                        break;
                    }
                }

                return true;
            }

            if (order.TypeOrder == OrderPriceType.Market)
            {
                if (order.TimeCreate > lastTrade.Time)
                {
                    return false;
                }

                int slippage = 0;
                if (_slippageToSimpleOrder > 0)
                {
                    slippage = _slippageToSimpleOrder;
                }

                decimal realPrice = lastTrade.Price;

                ExecuteOnBoardOrder(order, realPrice, lastTrade.Time, slippage);

                for (int i = 0; i < OrdersActive.Count; i++)
                {
                    if (OrdersActive[i].NumberUser == order.NumberUser)
                    {
                        OrdersActive.RemoveAt(i);
                        break;
                    }
                }

                return true;
            }

            // check whether the order passed/проверяем, прошёл ли ордер
            if (order.Side == Side.Buy)
            {
                if ((OrderExecutionType == OrderExecutionType.Intersection && order.Price > lastTrade.Price)
                   ||
                   (OrderExecutionType == OrderExecutionType.Touch && order.Price >= lastTrade.Price)
                   ||
                   (OrderExecutionType == OrderExecutionType.FiftyFifty &&
                   _lastOrderExecutionTypeInFiftyFiftyType == OrderExecutionType.Intersection &&
                   order.Price > lastTrade.Price)
                   ||
                   (OrderExecutionType == OrderExecutionType.FiftyFifty &&
                   _lastOrderExecutionTypeInFiftyFiftyType == OrderExecutionType.Touch &&
                   order.Price >= lastTrade.Price)
                   )
                {// execute/исполняем
                    int slippage = 0;

                    if (order.IsStopOrProfit && _slippageToStopOrder > 0)
                    {
                        slippage = _slippageToStopOrder;
                    }
                    else if (order.IsStopOrProfit == false && _slippageToSimpleOrder > 0)
                    {
                        slippage = _slippageToSimpleOrder;
                    }

                    decimal realPrice = order.Price;

                    if (isNewDay == true)
                    {
                        realPrice = lastTrade.Price;
                    }

                    ExecuteOnBoardOrder(order, realPrice, lastTrade.Time, slippage);

                    for (int i = 0; i < OrdersActive.Count; i++)
                    {
                        if (OrdersActive[i].NumberUser == order.NumberUser)
                        {
                            OrdersActive.RemoveAt(i);
                            break;
                        }
                    }

                    if (OrderExecutionType == OrderExecutionType.FiftyFifty)
                    {
                        if (_lastOrderExecutionTypeInFiftyFiftyType == OrderExecutionType.Touch)
                        { _lastOrderExecutionTypeInFiftyFiftyType = OrderExecutionType.Intersection; }
                        else
                        { _lastOrderExecutionTypeInFiftyFiftyType = OrderExecutionType.Touch; }
                    }

                    return true;
                }
            }

            if (order.Side == Side.Sell)
            {
                if ((OrderExecutionType == OrderExecutionType.Intersection && order.Price < lastTrade.Price)
                   ||
                   (OrderExecutionType == OrderExecutionType.Touch && order.Price <= lastTrade.Price)
                   ||
                   (OrderExecutionType == OrderExecutionType.FiftyFifty &&
                   _lastOrderExecutionTypeInFiftyFiftyType == OrderExecutionType.Intersection &&
                   order.Price < lastTrade.Price)
                   ||
                   (OrderExecutionType == OrderExecutionType.FiftyFifty &&
                   _lastOrderExecutionTypeInFiftyFiftyType == OrderExecutionType.Touch &&
                   order.Price <= lastTrade.Price)
                   )
                {// execute/исполняем
                    int slippage = 0;

                    if (order.IsStopOrProfit && _slippageToStopOrder > 0)
                    {
                        slippage = _slippageToStopOrder;
                    }
                    else if (order.IsStopOrProfit == false && _slippageToSimpleOrder > 0)
                    {
                        slippage = _slippageToSimpleOrder;
                    }

                    decimal realPrice = order.Price;

                    if (isNewDay == true)
                    {
                        realPrice = lastTrade.Price;
                    }

                    ExecuteOnBoardOrder(order, realPrice, lastTrade.Time, slippage);

                    for (int i = 0; i < OrdersActive.Count; i++)
                    {
                        if (OrdersActive[i].NumberUser == order.NumberUser)
                        {
                            OrdersActive.RemoveAt(i);
                            break;
                        }
                    }

                    if (OrderExecutionType == OrderExecutionType.FiftyFifty)
                    {
                        if (_lastOrderExecutionTypeInFiftyFiftyType == OrderExecutionType.Touch)
                        { _lastOrderExecutionTypeInFiftyFiftyType = OrderExecutionType.Intersection; }
                        else
                        { _lastOrderExecutionTypeInFiftyFiftyType = OrderExecutionType.Touch; }
                    }

                    return true;
                }
            }

            // order is not executed. check if it's time to recall / ордер не исполнился. проверяем, не пора ли отзывать

            if (order.OrderTypeTime == OrderTypeTime.Specified)
            {
                if (order.TimeCallBack.Add(order.LifeTime) <= ServerTime)
                {
                    CancelOnBoardOrder(order);
                    return true;
                }
            }
            return false;
        }

        // BUG-0485: mutates OrdersActive. Every call path (CheckOrders, worker loop and the
        // submission stop-fire) holds _ordersActiveLocker. New callers must lock around this call.
        private bool CheckOrdersInMarketDepthTest(Order order, MarketDepth lastMarketDepth)
        {
            if (lastMarketDepth == null)
            {
                return false;
            }

            if ((lastMarketDepth.Asks == null || (lastMarketDepth.Asks != null && lastMarketDepth.Asks.Count == 0)) ||
                 (lastMarketDepth.Bids == null || (lastMarketDepth.Bids != null && lastMarketDepth.Bids.Count == 0)))
            {
                return false;
            }

            decimal sellBestPrice = lastMarketDepth.Asks[0].Price.ToDecimal();
            decimal buyBestPrice = lastMarketDepth.Bids[0].Price.ToDecimal();

            DateTime time = lastMarketDepth.Time;

            if (time <= order.TimeCallBack && !order.IsStopOrProfit)
            {
                //CanselOnBoardOrder(order);
                return false;
            }

            if (order.IsStopOrProfit)
            {
                int slippage = 0;
                if (_slippageToStopOrder > 0)
                {
                    slippage = _slippageToStopOrder;
                }

                decimal realPrice = order.Price;
                ExecuteOnBoardOrder(order, realPrice, time, slippage);

                for (int i = 0; i < OrdersActive.Count; i++)
                {
                    if (OrdersActive[i].NumberUser == order.NumberUser)
                    {
                        OrdersActive.RemoveAt(i);
                        break;
                    }
                }

                return true;
            }

            if (order.TypeOrder == OrderPriceType.Market)
            {
                if (order.TimeCreate >= lastMarketDepth.Time)
                {
                    return false;
                }

                decimal realPrice = 0;

                if (order.Side == Side.Buy)
                {
                    realPrice = sellBestPrice;
                }
                else //if(order.Side == Side.Sell)
                {
                    realPrice = buyBestPrice;
                }

                int slippage = 0;
                if (_slippageToSimpleOrder > 0)
                {
                    slippage = _slippageToSimpleOrder;
                }

                ExecuteOnBoardOrder(order, realPrice, lastMarketDepth.Time, slippage);

                for (int i = 0; i < OrdersActive.Count; i++)
                {
                    if (OrdersActive[i].NumberUser == order.NumberUser)
                    {
                        OrdersActive.RemoveAt(i);
                        break;
                    }
                }

                return true;
            }

            // check whether the order passed / проверяем, прошёл ли ордер
            if (order.Side == Side.Buy)
            {
                if ((OrderExecutionType == OrderExecutionType.Intersection && order.Price > sellBestPrice)
                   ||
                   (OrderExecutionType == OrderExecutionType.Touch && order.Price >= sellBestPrice)
                   ||
                   (OrderExecutionType == OrderExecutionType.FiftyFifty &&
                   _lastOrderExecutionTypeInFiftyFiftyType == OrderExecutionType.Intersection &&
                   order.Price > sellBestPrice)
                   ||
                   (OrderExecutionType == OrderExecutionType.FiftyFifty &&
                   _lastOrderExecutionTypeInFiftyFiftyType == OrderExecutionType.Touch &&
                   order.Price >= sellBestPrice)
                   )
                {
                    decimal realPrice = order.Price;

                    if (realPrice > sellBestPrice)
                    {
                        realPrice = sellBestPrice;
                    }

                    int slippage = 0;

                    if (order.IsStopOrProfit && _slippageToStopOrder > 0)
                    {
                        slippage = _slippageToStopOrder;
                    }
                    else if (order.IsStopOrProfit == false && _slippageToSimpleOrder > 0)
                    {
                        slippage = _slippageToSimpleOrder;
                    }

                    ExecuteOnBoardOrder(order, realPrice, time, slippage);

                    for (int i = 0; i < OrdersActive.Count; i++)
                    {
                        if (OrdersActive[i].NumberUser == order.NumberUser)
                        {
                            OrdersActive.RemoveAt(i);
                            break;
                        }
                    }

                    if (OrderExecutionType == OrderExecutionType.FiftyFifty)
                    {
                        if (_lastOrderExecutionTypeInFiftyFiftyType == OrderExecutionType.Touch)
                        { _lastOrderExecutionTypeInFiftyFiftyType = OrderExecutionType.Intersection; }
                        else
                        { _lastOrderExecutionTypeInFiftyFiftyType = OrderExecutionType.Touch; }
                    }
                    return true;
                }
            }

            if (order.Side == Side.Sell)
            {
                if ((OrderExecutionType == OrderExecutionType.Intersection && order.Price < buyBestPrice)
                    ||
                    (OrderExecutionType == OrderExecutionType.Touch && order.Price <= buyBestPrice)
                    ||
                    (OrderExecutionType == OrderExecutionType.FiftyFifty &&
                     _lastOrderExecutionTypeInFiftyFiftyType == OrderExecutionType.Intersection &&
                     order.Price < buyBestPrice)
                    ||
                    (OrderExecutionType == OrderExecutionType.FiftyFifty &&
                     _lastOrderExecutionTypeInFiftyFiftyType == OrderExecutionType.Touch &&
                     order.Price <= buyBestPrice)
                    )
                {
                    // execute / исполняем
                    decimal realPrice = order.Price;

                    if (realPrice < buyBestPrice)
                    {
                        realPrice = buyBestPrice;
                    }

                    int slippage = 0;

                    if (order.IsStopOrProfit && _slippageToStopOrder > 0)
                    {
                        slippage = _slippageToStopOrder;
                    }
                    else if (order.IsStopOrProfit == false && _slippageToSimpleOrder > 0)
                    {
                        slippage = _slippageToSimpleOrder;
                    }

                    ExecuteOnBoardOrder(order, realPrice, time, slippage);

                    for (int i = 0; i < OrdersActive.Count; i++)
                    {
                        if (OrdersActive[i].NumberUser == order.NumberUser)
                        {
                            OrdersActive.RemoveAt(i);
                            break;
                        }
                    }

                    if (OrderExecutionType == OrderExecutionType.FiftyFifty)
                    {
                        if (_lastOrderExecutionTypeInFiftyFiftyType == OrderExecutionType.Touch)
                        { _lastOrderExecutionTypeInFiftyFiftyType = OrderExecutionType.Intersection; }
                        else
                        { _lastOrderExecutionTypeInFiftyFiftyType = OrderExecutionType.Touch; }
                    }
                    return true;
                }
            }

            // order didn't execute. check if it's time to recall / ордер не `исполнился. проверяем, не пора ли отзывать

            if (order.OrderTypeTime == OrderTypeTime.Specified)
            {
                if (order.TimeCallBack.Add(order.LifeTime) <= ServerTime)
                {
                    CancelOnBoardOrder(order);
                    return true;
                }
            }
            return false;
        }

        public OrderExecutionType OrderExecutionType
        {
            get { return _orderExecutionType; }
            set
            {
                _orderExecutionType = value;
                Save();
            }
        }
        private OrderExecutionType _orderExecutionType;

        private OrderExecutionType _lastOrderExecutionTypeInFiftyFiftyType;

        private int _marketSlippageSteps;

        public int MarketSlippageSteps
        {
            get { return _marketSlippageSteps; }
            set
            {
                if (value < 0 || value == _marketSlippageSteps)
                {
                    return;
                }

                _marketSlippageSteps = value;
                Save();
            }
        }

        public int SlippageToSimpleOrder
        {
            get { return _slippageToSimpleOrder; }
            set
            {
                _slippageToSimpleOrder = value;
                Save();
            }
        }
        private int _slippageToSimpleOrder;

        public int SlippageToStopOrder
        {
            get { return _slippageToStopOrder; }
            set
            {
                _slippageToStopOrder = value;
                Save();
            }
        }
        private int _slippageToStopOrder;

        #endregion

        #region Orders 2. Work with placing and cancellation of my orders

        private List<Order> OrdersActive;

        // BUG-0485: OrdersActive is shared between the test worker thread (CheckOrders, day-rollover
        // cancel storm) and foreign caller threads (ExecuteOrder / CancelOrder from non-gated user
        // strategy threads). Every access must hold this locker; Monitor is re-entrant by design.
        // Fan-out delegates (UI/painter order and trade handlers) are NEVER invoked while this locker
        // is held — see EmitOrderEventDelayed.
        private object _ordersActiveLocker = new object();

        // BUG-0485: the locker must never wrap a foreign callback: worker emit under the locker plus
        // a synchronous Dispatcher.Invoke subscriber (order painter :936) is an ABBA freeze on the UI
        // thread (master had no locker, so the class was created by the locking fix). The outermost
        // locker region on a thread counts in _ordersEmitDepth; delegate raises go through the queue
        // while depth > 0 and replay in FIFO order on the emitting thread once the region exits.
        // Per [ThreadStatic], so no cross-thread sharing and no lock on the queue itself.
        [ThreadStatic] private static int _ordersEmitDepth;

        [ThreadStatic] private static List<Action> _ordersEventsDeferred;

        private static void EmitOrderEventDelayed(Action emit)
        {
            if (_ordersEmitDepth == 0)
            {
                emit();
                return;
            }

            if (_ordersEventsDeferred == null)
            {
                _ordersEventsDeferred = new List<Action>();
            }

            _ordersEventsDeferred.Add(emit);
        }

        private static void DrainDeferredOrderEvents()
        {
            // detach-before-fire: a subscriber that re-enters emission cannot double-fire the batch;
            // an exception inside the region body still drains the queue (the call site is in finally),
            // an exception inside a handler aborts the rest of the batch as the inline fan-out does today
            List<Action> deferred = _ordersEventsDeferred;
            _ordersEventsDeferred = null;

            if (deferred == null)
            {
                return;
            }

            for (int i = 0; i < deferred.Count; i++)
            {
                deferred[i]();
            }
        }

        private int _iteratorNumbersOrders;

        private int _iteratorNumbersMyTrades;

        public void ExecuteOrder(Order order)
        {
            order.TimeCreate = ServerTime;

            if (order.PositionConditionType == OrderPositionConditionType.Open
                && OrderCanExecuteByNonTradePeriods(order) == false)
            {
                SendLogMessage("No trading period. Open order cancel", LogMessageType.System);
                FailedOperationOrder(order);
                return;
            }

            Order orderOnBoard = null;

            // BUG-0485: single lock region from the duplicate check through OrdersActive.Add, so
            // that the check -> Add window cannot be entered by a foreign thread with same NumberUser.
            // Gate rejections (FailedOperationOrder) raise at the region exit via the deferred queue.
            _ordersEmitDepth++;
            try
            {
                lock (_ordersActiveLocker)
                {
                    if (OrdersActive.Count != 0)
                    {
                        for (int i = 0; i < OrdersActive.Count; i++)
                        {
                            if (OrdersActive[i].NumberUser == order.NumberUser)
                            {
                                SendLogMessage(OsLocalization.Market.Message39, LogMessageType.Error);
                                FailedOperationOrder(order);
                                return;
                            }
                        }
                    }

                    if (ServerStatus == ServerConnectStatus.Disconnect)
                    {
                        SendLogMessage(OsLocalization.Market.Message40, LogMessageType.Error);
                        FailedOperationOrder(order);
                        return;
                    }

                    if (order.Volume <= 0)
                    {
                        SendLogMessage(OsLocalization.Market.Message42 + order.Volume, LogMessageType.Error);
                        FailedOperationOrder(order);
                        return;
                    }

                    if (string.IsNullOrWhiteSpace(order.PortfolioNumber))
                    {
                        SendLogMessage(OsLocalization.Market.Message43, LogMessageType.Error);
                        FailedOperationOrder(order);
                        return;
                    }

                    if (string.IsNullOrWhiteSpace(order.SecurityNameCode))
                    {
                        SendLogMessage(OsLocalization.Market.Message44, LogMessageType.Error);
                        FailedOperationOrder(order);
                        return;
                    }

                    orderOnBoard = new Order();
                    orderOnBoard.NumberMarket = _iteratorNumbersOrders++.ToString();
                    orderOnBoard.NumberUser = order.NumberUser;
                    orderOnBoard.PortfolioNumber = order.PortfolioNumber;
                    orderOnBoard.Price = order.Price;
                    orderOnBoard.SecurityNameCode = order.SecurityNameCode;
                    orderOnBoard.Side = order.Side;
                    orderOnBoard.State = OrderStateType.Active;
                    orderOnBoard.ServerType = order.ServerType;
                    orderOnBoard.TimeCallBack = ServerTime;
                    orderOnBoard.TimeCreate = ServerTime;
                    orderOnBoard.TypeOrder = order.TypeOrder;
                    orderOnBoard.Volume = order.Volume;
                    orderOnBoard.Comment = order.Comment;
                    orderOnBoard.LifeTime = order.LifeTime;
                    orderOnBoard.IsStopOrProfit = order.IsStopOrProfit;
                    orderOnBoard.TimeFrameInTester = order.TimeFrameInTester;
                    orderOnBoard.OrderTypeTime = order.OrderTypeTime;

                    OrdersActive.Add(orderOnBoard);
                }
            }
            finally
            {
                _ordersEmitDepth--;
                if (_ordersEmitDepth == 0)
                {
                    DrainDeferredOrderEvents();
                }
            }

            if (NewOrderIncomeEvent != null)
            {
                NewOrderIncomeEvent(orderOnBoard);
            }

            if (orderOnBoard.IsStopOrProfit)
            {
                SecurityTester security = null;

                if (order.MySecurityInTester != null)
                {
                    security = order.MySecurityInTester;
                }
                else
                {
                    security = GetMySecurity(order);
                    order.MySecurityInTester = security;
                }

                // BUG-0467: no data series for this stop — it could never be checked (CheckOrders skips
                // null-security forever): veto here, or it stays a phantom Active on the board. Fail is
                // terminal for the bot, same rejection path as the ExecuteOrder preamble (:2198-:2245).
                if (security == null)
                {
                    SendLogMessage("Stop order rejected. No test data series for security " + order.SecurityNameCode, LogMessageType.Error);
                    _ordersEmitDepth++;
                    try
                    {
                        lock (_ordersActiveLocker)
                        {
                            OrdersActive.Remove(orderOnBoard);
                        }
                    }
                    finally
                    {
                        _ordersEmitDepth--;
                        if (_ordersEmitDepth == 0)
                        {
                            DrainDeferredOrderEvents();
                        }
                    }
                    FailedOperationOrder(order);
                    return;
                }
                if (security.DataType == SecurityTesterDataType.Candle)
                { // testing with using candles / прогон на свечках
                    // BUG-0485: the candle-test scans and mutates OrdersActive. Keep test + removal
                    // atomic against foreign-thread Execute/Cancel
                    bool executedOnSubmission = false;
                    _ordersEmitDepth++;
                    try
                    {
                        lock (_ordersActiveLocker)
                        {
                            executedOnSubmission = CheckOrdersInCandleTest(orderOnBoard, security.LastCandle);

                            if (executedOnSubmission)
                            {
                                OrdersActive.Remove(orderOnBoard);
                            }
                        }
                    }
                    finally
                    {
                        _ordersEmitDepth--;
                        if (_ordersEmitDepth == 0)
                        {
                            DrainDeferredOrderEvents();
                        }
                    }
                }
                else if (security.DataType == SecurityTesterDataType.Tick)
                {
                    // BUG-0485: same as above: the tick-test scans and mutates OrdersActive
                    bool executedOnSubmission = false;
                    _ordersEmitDepth++;
                    try
                    {
                        lock (_ordersActiveLocker)
                        {
                            executedOnSubmission = CheckOrdersInTickTest(orderOnBoard, security.LastTrade, true, security.IsNewDayTrade);

                            if (executedOnSubmission)
                            {
                                OrdersActive.Remove(orderOnBoard);
                            }
                        }
                    }
                    finally
                    {
                        _ordersEmitDepth--;
                        if (_ordersEmitDepth == 0)
                        {
                            DrainDeferredOrderEvents();
                        }
                    }
                }
            }
        }

        private SecurityTester GetMySecurity(Order order)
        {
            SecurityTester security = null;

            if (TypeTesterData == TesterDataType.Candle)
            {
                for (int i = 0; i < _candleSeriesTesterActivate.Count; i++)
                {
                    if (_candleSeriesTesterActivate[i].Security.Name == order.SecurityNameCode
                        && _candleSeriesTesterActivate[i].TimeFrame == order.TimeFrameInTester)
                    {
                        security = _candleSeriesTesterActivate[i];
                        break;
                    }
                }

                if (security == null)
                {
                    security =
                         _candleSeriesTesterActivate.Find(
                             tester =>
                                 tester.Security.Name == order.SecurityNameCode
                                 &&
                                 (tester.LastCandle != null
                                 || tester.LastTradeSeries != null
                                 || tester.LastMarketDepth != null));
                }
            }
            else if (TypeTesterData == TesterDataType.MarketDepthAllCandleState || TypeTesterData == TesterDataType.MarketDepthOnlyReadyCandle)
            {
                for (int i = 0; i < _candleSeriesTesterActivate.Count; i++)
                {
                    SecurityTester testerSecurity = _candleSeriesTesterActivate[i];

                    if (testerSecurity.Security.Name == order.SecurityNameCode &&
                             (testerSecurity.LastCandle != null
                             || testerSecurity.LastTradeSeries != null
                             || testerSecurity.LastMarketDepth != null))
                    {
                        security = testerSecurity;
                        break;
                    }
                }
            }
            else
            {
                security =
                     _candleSeriesTesterActivate.Find(
                         tester =>
                             tester.Security.Name == order.SecurityNameCode
                             &&
                             (tester.LastCandle != null
                             || tester.LastTradeSeries != null
                             || tester.LastMarketDepth != null));
            }

            return security;
        }

        public void ChangeOrderPrice(Order order, decimal newPrice)
        {

        }

        public void CancelOrder(Order order)
        {
            if (ServerStatus == ServerConnectStatus.Disconnect)
            {
                SendLogMessage(OsLocalization.Market.Message45, LogMessageType.Error);
                FailedOperationOrder(order);
                return;
            }

            CancelOnBoardOrder(order);
        }

        public void CancelAllOrders()
        {

        }

        public event Action<Order> NewOrderIncomeEvent;

        public event Action<Order> CancelOrderFailEvent { add { } remove { } }

        #endregion

        #region Orders 3. Internal operations of the "exchange" on orders

        private void CancelOnBoardOrder(Order order)
        {
            Order orderToClose = null;

            // BUG-0485: lookup + removal atomic against the worker thread (see _ordersActiveLocker);
            // Message46/Fail above raise at the region exit, the Cancel event below is deferred when
            // this method re-enters from a locker region (day/session storm), direct at depth==0 so
            // UI-thread cancels keep their thread affinity
            _ordersEmitDepth++;
            try
            {
                lock (_ordersActiveLocker)
                {
                    if (OrdersActive.Count != 0)
                    {
                        for (int i = 0; i < OrdersActive.Count; i++)
                        {
                            if (OrdersActive[i].NumberUser == order.NumberUser)
                            {
                                orderToClose = OrdersActive[i];
                                // BUG-0485: first match wins, same idiom as the remove loop below
                                break;
                            }
                        }
                    }

                    if (orderToClose == null)
                    {
                        SendLogMessage(OsLocalization.Market.Message46, LogMessageType.Error);
                        FailedOperationOrder(order);
                        return;
                    }

                    for (int i = 0; i < OrdersActive.Count; i++)
                    {
                        if (OrdersActive[i].NumberUser == order.NumberUser)
                        {
                            OrdersActive.RemoveAt(i);
                            break;
                        }
                    }
                }
            }
            finally
            {
                _ordersEmitDepth--;
                if (_ordersEmitDepth == 0)
                {
                    DrainDeferredOrderEvents();
                }
            }

            orderToClose.State = OrderStateType.Cancel;

            EmitOrderEventDelayed(() =>
            {
                Action<Order> handler = NewOrderIncomeEvent;
                if (handler != null)
                {
                    handler(orderToClose);
                }
            });
        }

        private void FailedOperationOrder(Order order)
        {
            Order orderOnBoard = new Order();
            orderOnBoard.NumberMarket = _iteratorNumbersOrders++.ToString();
            orderOnBoard.NumberUser = order.NumberUser;
            orderOnBoard.PortfolioNumber = order.PortfolioNumber;
            orderOnBoard.Price = order.Price;
            orderOnBoard.SecurityNameCode = order.SecurityNameCode;
            orderOnBoard.Side = order.Side;
            orderOnBoard.State = OrderStateType.Fail;
            orderOnBoard.TimeCallBack = ServerTime;
            orderOnBoard.TimeCreate = order.TimeCreate;
            orderOnBoard.TypeOrder = order.TypeOrder;
            orderOnBoard.Volume = order.Volume;
            orderOnBoard.Comment = order.Comment;
            orderOnBoard.ServerType = order.ServerType;

            EmitOrderEventDelayed(() =>
            {
                Action<Order> handler = NewOrderIncomeEvent;
                if (handler != null)
                {
                    handler(orderOnBoard);
                }
            });
        }

        private void ExecuteOnBoardOrder(Order order, decimal price, DateTime time, int slippage)
        {
            decimal realPrice = price;

            if (order.Volume == order.VolumeExecute ||
                order.State == OrderStateType.Done)
            {
                return;
            }


            if (slippage != 0)
            {
                if (order.Side == Side.Buy)
                {
                    Security mySecurity = GetSecurityForName(order.SecurityNameCode, "");

                    if (mySecurity != null && mySecurity.PriceStep != 0)
                    {
                        realPrice += mySecurity.PriceStep * slippage;
                    }
                }

                if (order.Side == Side.Sell)
                {
                    Security mySecurity = GetSecurityForName(order.SecurityNameCode, "");

                    if (mySecurity != null && mySecurity.PriceStep != 0)
                    {
                        realPrice -= mySecurity.PriceStep * slippage;
                    }
                }
            }

            MyTrade trade = new MyTrade();
            trade.NumberOrderParent = order.NumberMarket;
            trade.NumberTrade = _iteratorNumbersMyTrades++.ToString();
            trade.SecurityNameCode = order.SecurityNameCode;
            trade.Volume = order.Volume;
            trade.Time = time;
            trade.Price = realPrice;
            trade.Side = order.Side;

            MyTradesIncome(trade);

            order.State = OrderStateType.Done;
            order.Price = realPrice;

            EmitOrderEventDelayed(() =>
            {
                Action<Order> handler = NewOrderIncomeEvent;
                if (handler != null)
                {
                    handler(order);
                }
            });

            ChangePosition(order);

            CheckWaitOrdersRegime();
        }

        #endregion

        #region My trades

        private void MyTradesIncome(MyTrade trade)
        {
            if (_myTrades == null)
            {
                _myTrades = new List<MyTrade>();
            }

            _myTrades.Add(trade);

            // BUG-0485: the trade record stays written inside the locker, the handler goes to the
            // deferred queue (see _ordersEmitDepth)
            EmitOrderEventDelayed(() =>
            {
                Action<MyTrade> handler = NewMyTradeEvent;
                if (handler != null)
                {
                    handler(trade);
                }
            });
        }

        private List<MyTrade> _myTrades;

        public List<MyTrade> MyTrades
        {
            get { return _myTrades; }
        }

        public event Action<MyTrade> NewMyTradeEvent;

        #endregion

        #region Clearing system 

        public List<OrderClearing> ClearingTimes = new List<OrderClearing>();

        public void SaveClearingInfo()
        {
            try
            {
                using (StreamWriter writer = new StreamWriter(EngineConfigPath("TestServerClearings.txt"), false))
                {
                    for (int i = 0; i < ClearingTimes.Count; i++)
                    {
                        writer.WriteLine(ClearingTimes[i].GetSaveString());
                    }

                    writer.Close();
                }
            }
            catch (Exception error)
            {
                SendLogMessage(OsLocalization.ConvertToLocString("Eng:Failed to save Tester settings_Ru:Не удалось сохранить настройки тестера_") + ". Path: " + EngineConfigPath("TestServerClearings.txt") + " " + error.Message, LogMessageType.Error);
            }
        }

        private void LoadClearingInfo()
        {
            if (!File.Exists(EngineConfigPath("TestServerClearings.txt")))
            {
                return;
            }

            try
            {
                using (StreamReader reader = new StreamReader(EngineConfigPath("TestServerClearings.txt")))
                {
                    while (reader.EndOfStream == false)
                    {
                        string str = reader.ReadLine();

                        if (str != "")
                        {
                            OrderClearing clearings = new OrderClearing();
                            clearings.SetFromString(str);
                            ClearingTimes.Add(clearings);
                        }
                    }

                    reader.Close();
                }
            }
            catch (Exception)
            {
                // ignored
            }
        }

        public void CreateNewClearing()
        {
            OrderClearing newClearing = new OrderClearing();

            newClearing.Time = new DateTime(2000, 1, 1, 19, 0, 0);
            ClearingTimes.Add(newClearing);
            SaveClearingInfo();
        }

        public void RemoveClearing(int num)
        {
            if (num > ClearingTimes.Count)
            {
                return;
            }

            ClearingTimes.RemoveAt(num);
            SaveClearingInfo();
        }

        private DateTime _lastCheckSessionOrdersTime;

        private DateTime _lastCheckDayOrdersTime;

        private void CheckRejectOrdersOnClearing(List<Order> orders, DateTime timeOnMarket)
        {
            if (orders.Count == 0)
            {
                return;
            }

            List<Order> dayLifeOrders = new List<Order>();

            for (int i = 0; i < orders.Count; i++)
            {
                if (orders[i].OrderTypeTime == OrderTypeTime.Day)
                {
                    dayLifeOrders.Add(orders[i]);
                }
            }

            if (ClearingTimes.Count != 0)
            {
                CheckOrderBySessionLife(dayLifeOrders, timeOnMarket);
            }
            else
            {
                CheckOrderByDayLife(dayLifeOrders, timeOnMarket);
            }
        }

        private void CheckOrderBySessionLife(List<Order> orders, DateTime timeOnMarket)
        {
            if (ClearingTimes.Count == 0
                || orders.Count == 0)
            {
                _lastCheckSessionOrdersTime = timeOnMarket;
                return;
            }

            for (int i = 0; i < ClearingTimes.Count; i++)
            {
                if (ClearingTimes[i].IsOn == false)
                {
                    continue;
                }

                if (_lastCheckSessionOrdersTime.TimeOfDay < ClearingTimes[i].Time.TimeOfDay
                    &&
                    timeOnMarket.TimeOfDay >= ClearingTimes[i].Time.TimeOfDay)
                {
                    Order[] ordersToCancel = orders.ToArray();

                    for (int j = 0; j < ordersToCancel.Length; j++)
                    {
                        CancelOnBoardOrder(ordersToCancel[j]);
                    }

                    _lastCheckSessionOrdersTime = timeOnMarket;
                    return;
                }
            }

            _lastCheckSessionOrdersTime = timeOnMarket;
        }

        private void CheckOrderByDayLife(List<Order> orders, DateTime timeOnMarket)
        {
            if (orders.Count == 0)
            {
                _lastCheckDayOrdersTime = timeOnMarket;
                return;
            }

            if (_lastCheckDayOrdersTime == DateTime.MinValue)
            {
                _lastCheckDayOrdersTime = timeOnMarket;
                return;
            }

            if (_lastCheckDayOrdersTime.Date != timeOnMarket.Date)
            {
                Order[] ordersToCancel = orders.ToArray();

                for (int j = 0; j < ordersToCancel.Length; j++)
                {
                    CancelOnBoardOrder(ordersToCancel[j]);
                }

                _lastCheckDayOrdersTime = timeOnMarket;
                return;
            }

            _lastCheckDayOrdersTime = timeOnMarket;
        }

        #endregion

        #region Non-trade periods

        public List<NonTradePeriod> NonTradePeriods = new List<NonTradePeriod>();

        public void SaveNonTradePeriods()
        {
            try
            {
                using (StreamWriter writer = new StreamWriter(EngineConfigPath("TestServerNonTradePeriods.txt"), false))
                {
                    for (int i = 0; i < NonTradePeriods.Count; i++)
                    {
                        writer.WriteLine(NonTradePeriods[i].GetSaveString());
                    }

                    writer.Close();
                }
            }
            catch (Exception error)
            {
                SendLogMessage(OsLocalization.ConvertToLocString("Eng:Failed to save Tester settings_Ru:Не удалось сохранить настройки тестера_") + ". Path: " + EngineConfigPath("TestServerNonTradePeriods.txt") + " " + error.Message, LogMessageType.Error);
            }
        }

        private void LoadNonTradePeriods()
        {
            if (!File.Exists(EngineConfigPath("TestServerNonTradePeriods.txt")))
            {
                return;
            }

            try
            {
                using (StreamReader reader = new StreamReader(EngineConfigPath("TestServerNonTradePeriods.txt")))
                {
                    while (reader.EndOfStream == false)
                    {
                        string str = reader.ReadLine();

                        if (str != "")
                        {
                            NonTradePeriod period = new NonTradePeriod();
                            period.SetFromString(str);
                            NonTradePeriods.Add(period);
                        }
                    }

                    reader.Close();
                }
            }
            catch (Exception)
            {
                // ignored
            }
        }

        public void CreateNewNonTradePeriod()
        {
            NonTradePeriod newClearing = new NonTradePeriod();

            NonTradePeriods.Add(newClearing);
            SaveNonTradePeriods();
        }

        public void RemoveNonTradePeriod(int num)
        {
            if (num > NonTradePeriods.Count)
            {
                return;
            }

            NonTradePeriods.RemoveAt(num);
            SaveNonTradePeriods();
        }

        public bool OrderCanExecuteByNonTradePeriods(Order order)
        {
            if (NonTradePeriods.Count == 0)
            {
                return true;
            }

            for (int i = 0; i < NonTradePeriods.Count; i++)
            {
                if (NonTradePeriods[i].IsOn == false)
                {
                    continue;
                }

                DateTime timeStart = NonTradePeriods[i].DateStart;
                DateTime timeEnd = NonTradePeriods[i].DateEnd;

                if (order.TimeCreate > timeStart
                    && order.TimeCreate < timeEnd)
                {
                    return false;
                }
            }

            return true;
        }

        #endregion

        #region Profits and losses of exchange

        public List<decimal> ProfitArray;

        public bool ProfitMarketIsOn
        {
            get { return _profitMarketIsOn; }
            set
            {
                _profitMarketIsOn = value;
                Save();
            }
        }
        private bool _profitMarketIsOn = true;

        public const string TabPortfolioPrefix = "TesterTab_";

        private readonly object _tabAccountsLock = new object();
        private Dictionary<string, decimal> _nextTabCapital = new Dictionary<string, decimal>(StringComparer.Ordinal);
        private Dictionary<string, Portfolio> _tabAccounts = new Dictionary<string, Portfolio>(StringComparer.Ordinal);

        internal Dictionary<string, decimal> NextTabCapital
        {
            get
            {
                lock (_tabAccountsLock)
                {
                    return new Dictionary<string, decimal>(_nextTabCapital, StringComparer.Ordinal);
                }
            }
        }

        internal static bool IsTabPortfolioName(string name)
        {
            return name != null && name.StartsWith(TabPortfolioPrefix, StringComparison.Ordinal);
        }

        internal Dictionary<string, decimal> GetTabBalances()
        {
            lock (_tabAccountsLock)
            {
                Dictionary<string, decimal> balances = new Dictionary<string, decimal>(StringComparer.Ordinal);
                foreach (KeyValuePair<string, Portfolio> pair in _tabAccounts)
                {
                    if (pair.Value != null)
                    {
                        balances[pair.Key] = pair.Value.ValueCurrent;
                    }
                }

                return balances;
            }
        }

        internal void ConfigureTabCapital(Dictionary<string, decimal> amounts)
        {
            if (amounts == null)
            {
                throw new ArgumentException("tab_capital must be an object");
            }

            Dictionary<string, decimal> copy = new Dictionary<string, decimal>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, decimal> pair in amounts)
            {
                if (string.IsNullOrWhiteSpace(pair.Key) || pair.Value <= 0)
                {
                    throw new ArgumentException("Expected positive capital for each tab");
                }

                copy[pair.Key] = pair.Value;
            }

            lock (_tabAccountsLock)
            {
                if (TesterRegime != TesterRegime.NotActive)
                {
                    throw new InvalidOperationException("Stop the tester before configuring tab capital");
                }

                _nextTabCapital = copy;
            }
        }

        internal void ResetTabAccounts()
        {
            lock (_tabAccountsLock)
            {
                if (_portfolios == null || _portfolios.Count == 0)
                {
                    _tabAccounts = new Dictionary<string, Portfolio>(StringComparer.Ordinal);
                    return;
                }

                string serverUniqueName = _portfolios[0].ServerUniqueName;
                Dictionary<string, Portfolio> accounts = new Dictionary<string, Portfolio>(StringComparer.Ordinal);
                foreach (KeyValuePair<string, decimal> pair in _nextTabCapital)
                {
                    Portfolio account = new Portfolio
                    {
                        Number = TabPortfolioPrefix + pair.Key,
                        ServerUniqueName = serverUniqueName,
                        ValueBegin = pair.Value,
                        ValueCurrent = pair.Value
                    };
                    account.ClearPositionOnBoard();
                    accounts[pair.Key] = account;
                }

                _tabAccounts = accounts;
            }
        }

        internal Portfolio AccountForTab(string tab)
        {
            if (tab == null)
            {
                return null;
            }

            lock (_tabAccountsLock)
            {
                if (_tabAccounts.TryGetValue(tab, out Portfolio result))
                {
                    return result;
                }
            }

            return null;
        }

        /// <summary>
        /// Adds profit or charge to the aggregate tester portfolio.
        /// Funding, dividends, margin and taxes use this overload and remain aggregate-only.
        /// </summary>
        public void AddProfit(decimal profit)
        {
            AddProfit(profit, null);
        }

        internal void AddProfit(decimal profit, string tab)
        {
            if (_profitMarketIsOn == false)
            {
                return;
            }

            if (_portfolios == null || _portfolios.Count == 0)
            {
                return;
            }

            lock (_tabAccountsLock)
            {
                if (tab != null && _tabAccounts.TryGetValue(tab, out Portfolio account))
                {
                    account.ValueCurrent += profit;
                }
            }

            _portfolios[0].ValueCurrent += profit;
            ProfitArray.Add(_portfolios[0].ValueCurrent);

            if (NewCurrentValue != null)
            {
                NewCurrentValue(_portfolios[0].ValueCurrent);
            }

            if (PortfoliosChangeEvent != null)
            {
                PortfoliosChangeEvent(_portfolios);
            }

        }

        public event Action<decimal> NewCurrentValue;

        #endregion

        #region Portfolios and positions on the exchange

        public decimal StartPortfolio
        {
            set
            {
                if (_startPortfolio == value)
                {
                    return;
                }
                _startPortfolio = value;

                if (_portfolios != null && _portfolios.Count != 0)
                {
                    _portfolios[0].ValueCurrent = StartPortfolio;
                    _portfolios[0].ValueBegin = StartPortfolio;
                    _portfolios[0].ValueBlocked = 0;

                    if (PortfoliosChangeEvent != null)
                    {
                        PortfoliosChangeEvent(_portfolios);
                    }
                }
            }
            get { return _startPortfolio; }
        }
        private decimal _startPortfolio;

        public List<Portfolio> Portfolios
        {
            get { return _portfolios; }
        }
        private List<Portfolio> _portfolios;

        private void ChangePosition(Order orderExecute)
        {
            if (orderExecute == null || _portfolios == null || _portfolios.Count == 0)
            {
                return;
            }

            lock (_tabAccountsLock)
            {
                if (IsTabPortfolioName(orderExecute.PortfolioNumber))
                {
                    string tabName = orderExecute.PortfolioNumber.Substring(TabPortfolioPrefix.Length);
                    if (_tabAccounts.TryGetValue(tabName, out Portfolio account)
                        && account != null
                        && account != _portfolios[0])
                    {
                        ChangePosition(account, orderExecute);
                    }
                }
            }

            ChangePosition(_portfolios[0], orderExecute);

            if (PortfoliosChangeEvent != null)
            {
                PortfoliosChangeEvent(_portfolios);
            }
        }

        private static void ChangePosition(Portfolio account, Order orderExecute)
        {
            List<PositionOnBoard> positions = account.GetPositionOnBoard();

            if (positions == null ||
                orderExecute == null)
            {
                return;
            }

            PositionOnBoard myPositioin =
                positions.Find(board => board.SecurityNameCode == orderExecute.SecurityNameCode);

            if (myPositioin == null)
            {
                myPositioin = new PositionOnBoard();
                myPositioin.SecurityNameCode = orderExecute.SecurityNameCode;
                myPositioin.PortfolioName = account.Number;
                myPositioin.ValueBegin = 0;
            }

            if (orderExecute.Side == Side.Buy)
            {
                myPositioin.ValueCurrent += orderExecute.Volume;
            }

            if (orderExecute.Side == Side.Sell)
            {
                myPositioin.ValueCurrent -= orderExecute.Volume;
            }

            account.SetNewPosition(myPositioin);
        }

        private void UpdatePortfolios(List<Portfolio> portfoliosNew)
        {

            _portfolios = portfoliosNew;

            if (PortfoliosChangeEvent != null)
            {
                PortfoliosChangeEvent(_portfolios);
            }
        }

        public Portfolio GetPortfolioForName(string name)
        {
            if (_portfolios == null)
            {
                return null;
            }

            if (IsTabPortfolioName(name))
            {
                return AccountForTab(name.Substring(TabPortfolioPrefix.Length));
            }

            return _portfolios.Find(portfolio => portfolio.Number == name);
        }

        public event Action<List<Portfolio>> PortfoliosChangeEvent;

        #endregion

        #region Funding

        public event Action FundingRecordsChangedEvent;

        public List<OsEngine.Market.FundingLayer.Shared.FundingAccrualRecord> GetFundingRecordsSnapshot()
        {
            if (_fundingAccrual == null)
            {
                return new List<OsEngine.Market.FundingLayer.Shared.FundingAccrualRecord>();
            }

            return _fundingAccrual.GetRecordsSnapshot();
        }

        private void _fundingAccrual_RecordsChangedEvent()
        {
            if (FundingRecordsChangedEvent != null)
            {
                FundingRecordsChangedEvent();
            }
        }

        private void CheckFunding(DateTime currentServerTime)
        {
            try
            {
                if (_fundingAccrual == null)
                {
                    return;
                }

                if (OsTraderMaster.Master == null || OsTraderMaster.Master.PanelsArray == null)
                {
                    return;
                }

                _fundingAccrual.Process(currentServerTime, OsTraderMaster.Master.PanelsArray, AddProfit);
            }
            catch (Exception error)
            {
                SendLogMessage("CheckFunding error: " + error, LogMessageType.Error);
            }
        }

        #endregion

        #region Dividends

        private DateTime _lastCheckDividendDay;

        private void CheckDividends(DateTime currentServerTime)
        {
            try
            {
                if (_dividendsIsOn == false)
                {
                    return;
                }

                if (_lastCheckDividendDay.Date == currentServerTime.Date)
                {
                    return;
                }

                _lastCheckDividendDay = currentServerTime;

                if(_lastCheckDividendDay.Day == 16
                    && _lastCheckDividendDay.Month == 6
                    && _lastCheckDividendDay.Year == 2020)
                {

                }

                ProcessPendingDividendPayments(currentServerTime);

                if (OsTraderMaster.Master == null
                    || OsTraderMaster.Master.PanelsArray == null
                    || OsTraderMaster.Master.PanelsArray.Count == 0)
                {
                    return;
                }

                // After normalization in DividendsUpdater, registry_close_date in Wiki
                // is the ex-dividend date (the day of the price gap) for all periods.

                List<BotPanel> bots = OsTraderMaster.Master.PanelsArray;
                Dictionary<string, WikiDividendRecord> tickerDividendRecordCache = new Dictionary<string, WikiDividendRecord>();

                for (int i = 0; i < bots.Count; i++)
                {
                    BotPanel bot = bots[i];

                    if (bot == null)
                    {
                        continue;
                    }

                    List<BotTabSimple> tabs = GetAllBotTabs(bot);

                    for (int i2 = 0; tabs != null && i2 < tabs.Count; i2++)
                    {
                        BotTabSimple tab = tabs[i2];

                        if (tab == null
                            || tab.Security == null
                            || tab.Portfolio == null
                            || tab.GetJournal() == null)
                        {
                            continue;
                        }

                        List<Position> positions = tab.PositionsOpenAll;

                        for (int i3 = 0; positions != null && i3 < positions.Count; i3++)
                        {
                            Position position = positions[i3];

                            if (position == null
                                || position.State != PositionStateType.Open
                                || string.IsNullOrWhiteSpace(position.SecurityName))
                            {
                                continue;
                            }

                            string ticker = position.SecurityName;

                            if (!tickerDividendRecordCache.TryGetValue(ticker, out WikiDividendRecord dividendRecord))
                            {
                                // The closest dividend whose T-1 date is today or in the past.
                                WikiDividendPast dividendPast = WikiMaster.GetDividendsPast(ticker, currentServerTime);
                                dividendRecord = dividendPast?.past;

                                tickerDividendRecordCache[ticker] = dividendRecord;
                            }

                            if (dividendRecord == null
                                || string.IsNullOrWhiteSpace(dividendRecord.registry_close_date))
                            {
                                continue;
                            }

                            if (!DateTime.TryParseExact(dividendRecord.registry_close_date, "dd.MM.yyyy",
                                CultureInfo, DateTimeStyles.None, out DateTime registryDate))
                            {
                                continue;
                            }

                            // In Wiki data registry_close_date is the T-1 date:
                            // the last day the position must be open to receive the dividend.
                            DateTime exDivDate = registryDate;

                            if (currentServerTime.Date <= exDivDate)
                            {
                                continue;
                            }

                            // Position must be opened on or before the T-1 date.
                            if (position.TimeOpen.Date > exDivDate)
                            {
                                continue;
                            }

                            string key = $"{bot.NameStrategyUniq}_{tab.TabName}_{position.Number}_{ticker}_{registryDate:dd.MM.yyyy}";

                            if (_processedDividendKeys.Contains(key))
                            {
                                continue;
                            }

                            decimal dividendSum = ProcessDividendForPosition(bot, tab, position, dividendRecord, currentServerTime);
                            _processedDividendKeys.Add(key);

                            if (dividendSum != 0)
                            {
                                _pendingDividendPayments.Add(new PendingDividendPayment
                                {
                                    Ticker = ticker,
                                    BotName = bot.NameStrategyUniq,
                                    RegistryCloseDate = exDivDate,
                                    PositionCreateDate = currentServerTime,
                                    ExpectedPaymentDate = exDivDate.AddDays(DividendsPaymentDelayDays),
                                    Volume = position.OpenVolume,
                                    Sum = dividendSum,
                                    DividendRecord = dividendRecord
                                });
                            }
                        }
                    }
                }
            }
            catch (Exception error)
            {
                SendLogMessage($"CheckDividends error: {error}", LogMessageType.Error);
            }
        }

        private List<BotTabSimple> GetAllBotTabs(BotPanel bot)
        {
            List<BotTabSimple> result = new List<BotTabSimple>();

            try
            {
                if (bot.TabsSimple != null)
                {
                    result.AddRange(bot.TabsSimple);
                }

                if (bot.TabsScreener != null)
                {
                    for (int i = 0; i < bot.TabsScreener.Count; i++)
                    {
                        BotTabScreener screener = bot.TabsScreener[i];

                        if (screener != null && screener.Tabs != null)
                        {
                            result.AddRange(screener.Tabs);
                        }
                    }
                }

                if (bot.TabsPair != null)
                {
                    for (int i = 0; i < bot.TabsPair.Count; i++)
                    {
                        BotTabPair pairTab = bot.TabsPair[i];

                        if (pairTab?.Pairs == null)
                        {
                            continue;
                        }

                        for (int i2 = 0; i2 < pairTab.Pairs.Count; i2++)
                        {
                            PairToTrade pair = pairTab.Pairs[i2];

                            if (pair?.Tab1 != null)
                            {
                                result.Add(pair.Tab1);
                            }

                            if (pair?.Tab2 != null)
                            {
                                result.Add(pair.Tab2);
                            }
                        }
                    }
                }
            }
            catch (Exception error)
            {
                SendLogMessage($"GetAllBotTabs error: {error}", LogMessageType.Error);
            }

            return result;
        }

        private decimal ProcessDividendForPosition(BotPanel bot, BotTabSimple tab, Position position,
            WikiDividendRecord dividendRecord, DateTime currentServerTime)
        {
            try
            {
                string ticker = position.SecurityName;

                if (string.IsNullOrWhiteSpace(ticker)
                    || dividendRecord == null)
                {
                    return 0m;
                }

                decimal currentPrice = tab.PriceBestAsk;

                if (currentPrice == 0)
                {
                    List<Candle> candles = tab.CandlesAll;

                    if (candles != null && candles.Count > 0)
                    {
                        currentPrice = candles[candles.Count - 1].Close;
                    }
                }

                if (currentPrice == 0)
                {
                    return 0m;
                }

                decimal baseVolume = position.OpenVolume;

                if (baseVolume == 0)
                {
                    return 0m;
                }

                decimal yield = dividendRecord.dividend_yield;

                if (yield == 0)
                {
                    return 0m;
                }

                decimal yieldAfterTax = Math.Round(yield * 0.87m, 6);

                decimal syntheticVolume = baseVolume;

                if (syntheticVolume == 0)
                {
                    return 0m;
                }

                CreateDividendPosition(bot, tab, position, currentPrice, syntheticVolume, yieldAfterTax, currentServerTime);

                decimal dividendSum = Math.Round(baseVolume * currentPrice * yieldAfterTax / 100, 2);

                if (position.Direction == Side.Sell)
                {// short pays the dividend: the sum goes to the cash leg with a minus
                    dividendSum = -dividendSum;
                }

                return dividendSum;
            }
            catch (Exception error)
            {
                SendLogMessage($"ProcessDividendForPosition error for {position.SecurityName}: {error}", LogMessageType.Error);
                return 0m;
            }
        }

        private void ProcessPendingDividendPayments(DateTime currentServerTime)
        {
            try
            {
                for (int i = _pendingDividendPayments.Count - 1; i >= 0; i--)
                {
                    PendingDividendPayment pending = _pendingDividendPayments[i];

                    if (currentServerTime.Date >= pending.ExpectedPaymentDate)
                    {
                        AddDividendToPortfolio(pending, currentServerTime);
                        _pendingDividendPayments.RemoveAt(i);
                    }
                }
            }
            catch (Exception error)
            {
                SendLogMessage($"ProcessPendingDividendPayments error: {error}", LogMessageType.Error);
            }
        }

        private void AddDividendToPortfolio(PendingDividendPayment pending, DateTime currentServerTime)
        {
            try
            {
                lock (DividendPayments)
                {
                    DividendPayments.Add(new DividendInfo
                    {
                        PaymentDate = currentServerTime,
                        PositionCreateDate = pending.PositionCreateDate,
                        SecurityName = pending.Ticker,
                        BotName = pending.BotName,
                        Volume = pending.Volume,
                        Sum = pending.Sum
                    });
                }

                this.AddProfit(pending.Sum);

                DividendPaymentsChangedEvent?.Invoke();
            }
            catch (Exception error)
            {
                SendLogMessage($"AddDividendToPortfolio error for {pending.Ticker}: {error}", LogMessageType.Error);
            }
        }

        private void CreateDividendPosition(BotPanel bot, BotTabSimple tab, Position position,
            decimal currentPrice, decimal syntheticVolume, decimal yield, DateTime currentServerTime)
        {
            try
            {
                string ticker = position.SecurityName;
                string syntheticSecurityName = ticker + "_divs";

                Security syntheticSecurity = new Security();
                syntheticSecurity.Name = syntheticSecurityName;
                syntheticSecurity.NameClass = tab.Security.NameClass;
                syntheticSecurity.Lot = tab.Security.Lot;
                syntheticSecurity.PriceStep = tab.Security.PriceStep;
                syntheticSecurity.PriceStepCost = tab.Security.PriceStepCost;
                syntheticSecurity.MarginBuy = tab.Security.MarginBuy;
                syntheticSecurity.MarginSell = tab.Security.MarginSell;

                Portfolio portfolio = tab.Portfolio;
                BotManualControl manualPositionSupport = tab.ManualPositionSupport;
                Journal.Journal journal = tab.GetJournal();
                // Tab deleted in parallel: the gate stands above CreatePosition to leave no half-made dividend position
                if (journal == null)
                {
                    SendLogMessage($"CreateDividendPosition for {position.SecurityName}: journal is deleted. Dividend skipped", LogMessageType.Error);
                    return;
                }

                PositionCreator dealCreator = new PositionCreator();
                OrderTypeTime orderTypeTime = manualPositionSupport.OrderTypeTime;
                bool makerOnly = manualPositionSupport.LimitsMakerOnly;
                TimeSpan timeLife = manualPositionSupport.SecondToOpen;

                decimal openPrice = currentPrice;
                decimal closePrice = Math.Round(currentPrice * (1 + yield / 100), 6);
                Side side = position.Direction;

                Position newDeal = dealCreator.CreatePosition(
                    bot.NameStrategyUniq, side, openPrice, syntheticVolume,
                    OrderPriceType.Limit, timeLife,
                    syntheticSecurity, portfolio, StartProgram.IsTester,
                    orderTypeTime, makerOnly);

                Order closeOrder;

                newDeal.NameBotClass = bot.GetNameStrategyType();
                newDeal.SecurityName = syntheticSecurityName;

                journal.SetNewDeal(newDeal);

                tab.OrderFakeExecute(newDeal.OpenOrders[0], currentServerTime);

                Position dividendPosition = tab.PositionsLast;

                if (dividendPosition == null)
                {
                    return;
                }

                closeOrder = dealCreator.CreateCloseOrderForDeal(
                    syntheticSecurity, dividendPosition, closePrice,
                    OrderPriceType.Limit, timeLife,
                    StartProgram.IsTester, orderTypeTime,
                    portfolio.ServerUniqueName, makerOnly);

                if (closeOrder == null)
                {
                    return;
                }

                closeOrder.PortfolioNumber = portfolio.Number;
                dividendPosition.AddNewCloseOrder(closeOrder);

                tab.OrderFakeExecute(closeOrder, currentServerTime);
            }
            catch (Exception error)
            {
                SendLogMessage($"CreateDividendPosition error for {position.SecurityName}: {error}", LogMessageType.Error);
            }
        }

        #endregion

        #region Margin and taxes

        private DateTime _lastCheckMarginDay;

        private int _lastTaxYear;

        private void CheckMarginAndTaxes(DateTime currentServerTime)
        {
            try
            {
                if (_lastCheckMarginDay.Date != currentServerTime.Date)
                {
                    DateTime dayToProcess = _lastCheckMarginDay;
                    _lastCheckMarginDay = currentServerTime;

                    if (dayToProcess != DateTime.MinValue)
                    {
                        CheckMargin(dayToProcess);
                    }
                }

                if (_lastTaxYear == 0)
                {
                    _lastTaxYear = currentServerTime.Year;
                }
                else if (currentServerTime.Year > _lastTaxYear)
                {
                    int yearToProcess = _lastTaxYear;
                    _lastTaxYear = currentServerTime.Year;

                    CheckTaxes(yearToProcess);
                }
            }
            catch (Exception error)
            {
                SendLogMessage($"CheckMarginAndTaxes error: {error}", LogMessageType.Error);
            }
        }

        private void CheckMargin(DateTime dayToProcess)
        {
            try
            {
                if (_marginRegime == "Off")
                {
                    return;
                }

                if (OsTraderMaster.Master == null
                    || OsTraderMaster.Master.PanelsArray == null
                    || OsTraderMaster.Master.PanelsArray.Count == 0)
                {
                    return;
                }

                List<BotPanel> bots = OsTraderMaster.Master.PanelsArray;

                for (int i = 0; i < bots.Count; i++)
                {
                    BotPanel bot = bots[i];

                    if (bot == null
                        || bot.OnOffEventsInTabs == false)
                    {
                        continue;
                    }

                    List<Journal.Journal> journals = bot.GetJournals();

                    if (journals == null)
                    {
                        continue;
                    }

                    decimal volumeLong = 0;
                    decimal volumeShort = 0;
                    decimal deposit = 0;
                    DateTime timeDeposit = DateTime.MinValue;

                    for (int j = 0; j < journals.Count; j++)
                    {
                        List<Position> openPositions = journals[j].OpenPositions;

                        for (int p = 0; p < openPositions.Count; p++)
                        {
                            Position position = openPositions[p];

                            Security security = null;

                            if (Securities != null)
                            {
                                security = Securities.Find(s => s.Name == position.SecurityName);
                            }

                            bool isFutures = security != null && security.SecurityType == SecurityType.Futures;
                            decimal marginRate = isFutures ? 0.2m : 1m;

                            if (position.Direction == Side.Buy)
                            {
                                if (position.Lots != 0)
                                {
                                    volumeLong += position.EntryPrice * position.OpenVolume * position.Lots * marginRate;
                                }
                                else
                                {
                                    volumeLong += position.EntryPrice * position.OpenVolume * marginRate;
                                }
                            }
                            else if (position.Direction == Side.Sell)
                            {
                                if (position.Lots != 0)
                                {
                                    volumeShort += position.EntryPrice * position.OpenVolume * position.Lots * marginRate;
                                }
                                else
                                {
                                    volumeShort += position.EntryPrice * position.OpenVolume * marginRate;
                                }
                            }

                            if (timeDeposit < position.TimeOpen)
                            {
                                deposit = position.PortfolioValueOnOpenPosition;
                                timeDeposit = position.TimeOpen;
                            }
                        }
                    }

                    decimal margin = volumeShort;

                    if (volumeLong > deposit)
                    {
                        margin += Math.Round(volumeLong - deposit, 2);
                    }

                    if (margin <= 0)
                    {
                        continue;
                    }

                    decimal commission = GetMarginCommission(margin, dayToProcess);

                    if (commission <= 0)
                    {
                        continue;
                    }

                    CreateChargePosition(bot, "Margin", commission,
                        new DateTime(dayToProcess.Year, dayToProcess.Month, dayToProcess.Day, 23, 59, 58));

                    lock (MarginPayments)
                    {
                        MarginPayments.Add(new ChargeInfo
                        {
                            Date = dayToProcess,
                            BotName = bot.NameStrategyUniq,
                            Sum = commission,
                            Comment = "Margin " + margin + " " + _marginRegime
                        });
                    }

                    AddProfit(-commission);

                    MarginPaymentsChangedEvent?.Invoke();
                }
            }
            catch (Exception error)
            {
                SendLogMessage($"CheckMargin error: {error}", LogMessageType.Error);
            }
        }

        private decimal GetMarginCommission(decimal margin, DateTime time)
        {
            try
            {
                if (_marginRegime == "Summ")
                {
                    List<ListTableSumm> list = null;

                    if (_marginTableSumm.TryGetValue(time.Year, out list) == false
                        || list == null
                        || list.Count == 0)
                    {
                        return 0;
                    }

                    decimal rate = 0;
                    TypeValueTableSumm typeValue = TypeValueTableSumm.Absolute;

                    for (int i = 0; i < list.Count; i++)
                    {
                        if (list[i].Summ > margin && i == 0)
                        {
                            rate = list[i].Rate;
                            typeValue = list[i].TypeValue;
                            break;
                        }

                        if (i > 0 && list[i - 1].Summ <= margin && list[i].Summ > margin)
                        {
                            rate = list[i].Rate;
                            typeValue = list[i].TypeValue;
                            break;
                        }

                        if (i == list.Count - 1)
                        {
                            rate = list[list.Count - 1].Rate;
                            typeValue = list[list.Count - 1].TypeValue;
                            break;
                        }
                    }

                    if (rate <= 0)
                    {
                        return 0;
                    }

                    decimal commission = rate;

                    if (typeValue == TypeValueTableSumm.Percent)
                    {
                        commission = Math.Round(margin * rate / 100, 2);
                    }

                    return commission;
                }
                else // Percent
                {
                    decimal rate = 0;

                    for (int i = 0; i < _marginTablePercent.Count; i++)
                    {
                        if (_marginTablePercent[i].Year == time.Year)
                        {
                            rate = _marginTablePercent[i].Rate / 100;
                        }
                    }

                    int daysInYear = 365;

                    if (time.Year % 4 == 0)
                    {
                        daysInYear = 366;
                    }

                    return Math.Round(rate / daysInYear * margin, 2);
                }
            }
            catch (Exception error)
            {
                SendLogMessage($"GetMarginCommission error: {error}", LogMessageType.Error);
                return 0;
            }
        }

        private void CheckTaxes(int year)
        {
            try
            {
                if (_taxesIsOn == false)
                {
                    return;
                }

                if (OsTraderMaster.Master == null
                    || OsTraderMaster.Master.PanelsArray == null
                    || OsTraderMaster.Master.PanelsArray.Count == 0)
                {
                    return;
                }

                decimal rate = 0;

                for (int i = 0; i < _taxTable.Count; i++)
                {
                    if (_taxTable[i].Year == year)
                    {
                        rate = _taxTable[i].Rate;
                    }
                }

                if (rate <= 0)
                {
                    return;
                }

                List<BotPanel> bots = OsTraderMaster.Master.PanelsArray;
                List<BotPanel> tradedBots = new List<BotPanel>();

                decimal profit = 0;
                decimal profitCommodity = 0;

                for (int i = 0; i < bots.Count; i++)
                {
                    BotPanel bot = bots[i];

                    if (bot == null
                        || bot.OnOffEventsInTabs == false)
                    {
                        continue;
                    }

                    List<Journal.Journal> journals = bot.GetJournals();

                    if (journals == null)
                    {
                        continue;
                    }

                    bool botTraded = false;

                    for (int j = 0; j < journals.Count; j++)
                    {
                        List<Position> closedPositions = journals[j].CloseAllPositions;

                        for (int p = 0; p < closedPositions.Count; p++)
                        {
                            Position position = closedPositions[p];

                            if (position.TimeClose.Year != year)
                            {
                                continue;
                            }

                            // дивиденды обложены при начислении, уплаченный налог базу не уменьшает
                            if (IsExcludedFromTaxBase(position))
                            {
                                continue;
                            }

                            botTraded = true;

                            if (IsCommodityFuture(position))
                            {
                                profitCommodity += position.ProfitPortfolioAbs;
                            }
                            else
                            {
                                profit += position.ProfitPortfolioAbs;
                            }
                        }
                    }

                    if (botTraded)
                    {
                        tradedBots.Add(bot);
                    }
                }

                decimal tax = 0;

                if (profit > 0)
                {
                    tax += Math.Round(profit * rate / 100, 2);
                }

                if (profitCommodity > 0)
                {
                    tax += Math.Round(profitCommodity * rate / 100, 2);
                }

                if (tax <= 0
                    || tradedBots.Count == 0)
                {
                    return;
                }

                // налог равномерно раскладываем между роботами, торговавшими в этом году
                decimal taxPerBot = Math.Round(tax / tradedBots.Count, 2);

                if (taxPerBot <= 0)
                {
                    return;
                }

                DateTime chargeTime = new DateTime(year, 12, 31, 23, 59, 58);

                for (int i = 0; i < tradedBots.Count; i++)
                {
                    CreateChargePosition(tradedBots[i], "Taxes", taxPerBot, chargeTime);

                    lock (TaxPayments)
                    {
                        TaxPayments.Add(new ChargeInfo
                        {
                            Date = chargeTime,
                            BotName = tradedBots[i].NameStrategyUniq,
                            Sum = taxPerBot,
                            Comment = "Year " + year + " rate " + rate + "%"
                        });
                    }

                    AddProfit(-taxPerBot);
                }

                TaxPaymentsChangedEvent?.Invoke();
            }
            catch (Exception error)
            {
                SendLogMessage($"CheckTaxes error: {error}", LogMessageType.Error);
            }
        }

        private bool IsExcludedFromTaxBase(Position position)
        {
            if (position == null
                || string.IsNullOrWhiteSpace(position.SecurityName))
            {
                return true;
            }

            if (position.SecurityName.EndsWith("_divs"))
            {
                return true;
            }

            if (position.SecurityName == "Taxes")
            {
                return true;
            }

            return false;
        }

        private bool IsCommodityFuture(Position position)
        {
            if (position == null
                || string.IsNullOrWhiteSpace(position.SecurityName))
            {
                return false;
            }

            Security security = null;

            if (Securities != null)
            {
                security = Securities.Find(s => s.Name == position.SecurityName);
            }

            if (security != null
                && security.SecurityType != SecurityType.Futures)
            {
                return false;
            }

            string[] prefixes = _commodityFuturesPrefixes.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);

            for (int i = 0; i < prefixes.Length; i++)
            {
                string prefix = prefixes[i].Trim();

                if (prefix.Length == 0)
                {
                    continue;
                }

                if (position.SecurityName.StartsWith(prefix, StringComparison.InvariantCultureIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private const string _commodityFuturesPrefixes = "GD,SV,BR,NG,PT,PD";

        private void CreateChargePosition(BotPanel bot, string securityName, decimal sum, DateTime chargeTime)
        {
            try
            {
                List<BotTabSimple> tabs = GetAllBotTabs(bot);

                if (tabs == null
                    || tabs.Count == 0)
                {
                    return;
                }

                BotTabSimple tab = tabs[0];

                Security security = new Security();
                security.Name = securityName;
                security.NameClass = "TestClass";

                Portfolio portfolio = tab.Portfolio;
                BotManualControl manualPositionSupport = tab.ManualPositionSupport;
                Journal.Journal journal = tab.GetJournal();
                // Tab deleted in parallel: the gate stands above CreatePosition to leave no half-made charge position
                if (journal == null)
                {
                    SendLogMessage("CreateChargePosition: journal is deleted. Charge skipped", LogMessageType.Error);
                    return;
                }

                PositionCreator dealCreator = new PositionCreator();

                // убыточная позиция: открытие дороже закрытия на величину списания
                Position newDeal = dealCreator.CreatePosition(
                    bot.NameStrategyUniq, Side.Buy, 2, sum,
                    OrderPriceType.Limit, manualPositionSupport.SecondToOpen,
                    security, portfolio, StartProgram.IsTester,
                    manualPositionSupport.OrderTypeTime,
                    manualPositionSupport.LimitsMakerOnly);

                newDeal.NameBotClass = bot.GetNameStrategyType();
                newDeal.SecurityName = securityName;

                journal.SetNewDeal(newDeal);

                tab.OrderFakeExecute(newDeal.OpenOrders[0], chargeTime);

                Position position = tab.PositionsLast;

                if (position == null)
                {
                    return;
                }

                Order closeOrder = dealCreator.CreateCloseOrderForDeal(
                    security, position, 1,
                    OrderPriceType.Limit, new TimeSpan(1, 1, 1, 1),
                    StartProgram.IsTester, manualPositionSupport.OrderTypeTime,
                    portfolio.ServerUniqueName, manualPositionSupport.LimitsMakerOnly);

                if (closeOrder == null)
                {
                    return;
                }

                closeOrder.PortfolioNumber = portfolio.Number;
                closeOrder.Volume = sum;

                position.AddNewCloseOrder(closeOrder);

                tab.OrderFakeExecute(closeOrder, chargeTime.AddSeconds(1));
            }
            catch (Exception error)
            {
                SendLogMessage($"CreateChargePosition error: {error}", LogMessageType.Error);
            }
        }

        #endregion

        #region Securities

        private List<Security> _securities;

        private readonly HashSet<string> _securitiesWithCompleteSpecSettings = new HashSet<string>(StringComparer.Ordinal);

        public List<Security> Securities
        {
            get { return _securities; }
        }

        /// <summary>
        /// True when the active set's SecuritiesSettings.txt provided a non-zero
        /// Lot, PriceStep and PriceStepCost for this security. When false, the
        /// loader may have inferred PriceStep/PriceStepCost from the data files.
        /// </summary>
        public bool HasCompleteSecuritySpecSettings(string securityName)
        {
            if (string.IsNullOrEmpty(securityName))
            {
                return false;
            }

            lock (_securitiesWithCompleteSpecSettings)
            {
                return _securitiesWithCompleteSpecSettings.Contains(securityName);
            }
        }

        public Security GetSecurityForName(string name, string secClass)
        {
            return FindRegisteredSecurity(name);
        }

        // Registration uses the OsData file name, so a bare requested name may match the .txt entry.
        private Security FindRegisteredSecurity(string requested)
        {
            if (requested == null
                || _securities == null)
            {
                return null;
            }

            Security exact = _securities.Find(security => security.Name == requested);

            if (exact != null)
            {
                return exact;
            }

            return _securities.Find(security => security.Name == requested + ".txt");
        }

        private void _candleManager_CandleUpdateEvent(CandleSeries series)
        {
            if (TesterRegime == TesterRegime.PlusOne)
            {
                TesterRegime = TesterRegime.Pause;
            }

            // write last tick time in server time / перегружаем последним временем тика время сервера
            ServerTime = series.CandlesAll[series.CandlesAll.Count - 1].TimeStart;

            if (NewCandleIncomeEvent != null)
            {
                NewCandleIncomeEvent(series);
            }
        }

        public event Action<List<Security>> SecuritiesChangeEvent;

        private void RaiseSecuritiesChangeEvent()
        {
            try
            {
                if (SecuritiesChangeEvent != null)
                {
                    SecuritiesChangeEvent(_securities);
                }
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        public void ShowSecuritiesDialog()
        {
            SecuritiesUi ui = new SecuritiesUi(this);
            ui.ShowDialog();
        }

        #endregion

        #region Storage of additional security data: GO, Multipliers, Lots

        private readonly object _missingSpecFieldsLocker = new object();

        private readonly Dictionary<string, string> _missingSpecFields = new Dictionary<string, string>();

        internal Dictionary<string, string> GetMissingSpecFields()
        {
            lock (_missingSpecFieldsLocker)
            {
                return new Dictionary<string, string>(_missingSpecFields);
            }
        }

        private void SetToSecuritiesDopSettings()
        {
            lock (_securitiesWithCompleteSpecSettings)
            {
                _securitiesWithCompleteSpecSettings.Clear();
            }

            string pathToSecuritySettings = GetSecuritiesSettingsPath();

            lock (_missingSpecFieldsLocker)
            {
                _missingSpecFields.Clear();
            }
            List<string[]> array = LoadSecurityDopSettings(pathToSecuritySettings);

            for (int i = 0; array != null && i < array.Count; i++)
            {
                List<Security> secuAll = Securities.FindAll(s => s.Name == array[i][0]);

                if (secuAll != null && secuAll.Count != 0)
                {
                    for (int i2 = 0; i2 < secuAll.Count; i2++)
                    {
                        Security secu = secuAll[i2];

                        decimal lot = array[i][1].ToDecimal();
                        decimal go = array[i][2].ToDecimal();
                        decimal priceStepCost = array[i][3].ToDecimal();
                        decimal priceStep = array[i][4].ToDecimal();
                        decimal goSell = 0;
                        DateTime expiration = DateTime.MinValue;
                        decimal minVolume = 0;
                        decimal volumeStep = 0;

                        int volDecimals = 0;

                        List<string> missing = new List<string>();
                        if (lot <= 0) missing.Add("Lot");
                        if (priceStep <= 0) missing.Add("PriceStep");
                        if (priceStepCost <= 0) missing.Add("PriceStepCost");
                        lock (_missingSpecFieldsLocker)
                        {
                            _missingSpecFields[secu.Name] = string.Join(", ", missing);
                        }

                        if (array[i].Length > 5)
                        {
                            volDecimals = Convert.ToInt32(array[i][5]);
                        }

                        if (array[i].Length > 6)
                        {
                            goSell = Convert.ToDecimal(array[i][6]);
                        }

                        if (array[i].Length > 7)
                        {
                            secu.Expiration = Convert.ToDateTime(array[i][7]);
                        }

                        if (array[i].Length > 8)
                        {
                            minVolume = array[i][8].ToDecimal();
                        }

                        if (array[i].Length > 9)
                        {
                            volumeStep = array[i][9].ToDecimal();
                        }

                        if (array[i].Length > 10)
                        {
                            Enum.TryParse(array[i][10], out SecurityType securityType);
                            secu.SecurityType = securityType;
                        }

                        if (lot != 0)
                        {
                            secu.Lot = lot;
                        }

                        if (go != 0)
                        {
                            secu.MarginBuy = go;
                        }

                        if (priceStepCost != 0)
                        {
                            secu.PriceStepCost = priceStepCost;
                        }

                        if (priceStep != 0)
                        {
                            secu.PriceStep = priceStep;
                        }

                        secu.DecimalsVolume = volDecimals;

                        if (goSell != 0)
                        {
                            secu.MarginSell = goSell;
                        }

                        if (minVolume != 0)
                        {
                            secu.MinTradeAmount = minVolume;
                        }

                        if (volumeStep != 0)
                        {
                            secu.VolumeStep = volumeStep;
                        }

                        if (lot != 0 && priceStepCost != 0 && priceStep != 0)
                        {
                            lock (_securitiesWithCompleteSpecSettings)
                            {
                                _securitiesWithCompleteSpecSettings.Add(secu.Name);
                            }
                        }
                    }
                }
            }

            for (int i = 0; i < Securities.Count; i++)
            {
                Security etalonSecurity = Securities[i];

                for (int j = 0; j < SecuritiesTester.Count; j++)
                {
                    Security currentSecurity = SecuritiesTester[j].Security;
                    if (currentSecurity.Name == etalonSecurity.Name
                        && currentSecurity.NameClass == etalonSecurity.NameClass)
                    {
                        currentSecurity.LoadFromString(etalonSecurity.GetSaveStr());
                    }
                }
            }

            ReportIncompleteSecuritySpecs();
        }

        private void ReportIncompleteSecuritySpecs()
        {
            if (SecuritiesTester == null || SecuritiesTester.Count == 0)
            {
                return;
            }

            List<string> incomplete = new List<string>();

            for (int i = 0; i < SecuritiesTester.Count; i++)
            {
                Security security = SecuritiesTester[i]?.Security;

                if (security == null || string.IsNullOrEmpty(security.Name))
                {
                    continue;
                }

                bool complete;

                lock (_securitiesWithCompleteSpecSettings)
                {
                    complete = _securitiesWithCompleteSpecSettings.Contains(security.Name);
                }

                if (complete == false)
                {
                    incomplete.Add(security.Name + " (lot=" + security.Lot.ToString(CultureInfo.InvariantCulture)
                        + ", priceStep=" + security.PriceStep.ToString(CultureInfo.InvariantCulture)
                        + ", priceStepCost=" + security.PriceStepCost.ToString(CultureInfo.InvariantCulture) + ")");
                }
            }

            if (incomplete.Count == 0)
            {
                return;
            }

            int shown = Math.Min(incomplete.Count, 10);
            string details = string.Join("; ", incomplete.Take(shown));

            if (incomplete.Count > shown)
            {
                details += "; +" + (incomplete.Count - shown).ToString(CultureInfo.InvariantCulture) + " more";
            }

            SendLogMessage("Tester security specification is incomplete for " + incomplete.Count.ToString(CultureInfo.InvariantCulture)
                + " security(ies); PriceStep/PriceStepCost may have been inferred from data. Add rows to SecuritiesSettings.txt: " + details,
                LogMessageType.System);
        }

        private List<string[]> LoadSecurityDopSettings(string path)
        {
            if (SecuritiesTester.Count == 0)
            {
                return null;
            }

            if (!File.Exists(path))
            {
                return null;
            }
            try
            {
                using (StreamReader reader = new StreamReader(path))
                {
                    List<string[]> array = new List<string[]>();

                    while (!reader.EndOfStream)
                    {
                        string[] set = reader.ReadLine().Split('$');
                        array.Add(set);
                    }

                    reader.Close();
                    return array;
                }
            }
            catch (Exception)
            {
                // send to the log / отправить в лог
            }
            return null;
        }

        public void SaveSecurityDopSettings(Security securityToSave)
        {
            if (SecuritiesTester.Count == 0)
            {
                return;
            }

            for (int i = 0; i < Securities.Count; i++)
            {
                if (Securities[i].Name == securityToSave.Name)
                {
                    Securities[i].LoadFromString(securityToSave.GetSaveStr());
                }
            }

            for (int i = 0; i < SecuritiesTester.Count; i++)
            {
                if (SecuritiesTester[i].Security.Name == securityToSave.Name)
                {
                    SecuritiesTester[i].Security.LoadFromString(securityToSave.GetSaveStr());
                }
            }

            string pathToSettings = GetSecuritiesSettingsPath();

            List<string[]> saves = LoadSecurityDopSettings(pathToSettings);

            if (saves == null)
            {
                saves = new List<string[]>();
            }

            CultureInfo culture = CultureInfo;

            for (int i = 0; i < saves.Count; i++)
            { // delete the same / удаляем совпадающие

                if (saves[i][0] == securityToSave.Name)
                {
                    saves.RemoveAt(i);
                    i--;
                }
            }

            if (saves.Count == 0)
            {
                saves.Add(new[]
                {
                    securityToSave.Name,
                    securityToSave.Lot.ToString(culture),
                    securityToSave.MarginBuy.ToString(culture),
                    securityToSave.PriceStepCost.ToString(culture),
                    securityToSave.PriceStep.ToString(culture),
                    securityToSave.DecimalsVolume.ToString(culture),
                    securityToSave.MarginSell.ToString(culture),
                    securityToSave.Expiration.ToString(culture),
                    securityToSave.MinTradeAmount.ToString(culture),
                    securityToSave.VolumeStep.ToString(culture),
                    securityToSave.SecurityType.ToString()
                });
            }

            bool isInArray = false;

            for (int i = 0; i < saves.Count; i++)
            {
                if (saves[i][0] == securityToSave.Name)
                {
                    isInArray = true;
                }
            }

            if (isInArray == false)
            {
                saves.Add(new[]
                {
                    securityToSave.Name,
                    securityToSave.Lot.ToString(culture),
                    securityToSave.MarginBuy.ToString(culture),
                    securityToSave.PriceStepCost.ToString(culture),
                    securityToSave.PriceStep.ToString(culture),
                    securityToSave.DecimalsVolume.ToString(culture),
                    securityToSave.MarginSell.ToString(culture),
                    securityToSave.Expiration.ToString(culture),
                    securityToSave.MinTradeAmount.ToString(culture),
                    securityToSave.VolumeStep.ToString(culture),
                    securityToSave.SecurityType.ToString()
                });
            }

            try
            {
                using (StreamWriter writer = new StreamWriter(pathToSettings, false))
                {
                    // name, lot, GO, price step, cost of price step / Имя, Лот, ГО, Цена шага, стоимость цены шага
                    for (int i = 0; i < saves.Count; i++)
                    {
                        writer.WriteLine(
                            saves[i][0] + "$" +
                            saves[i][1] + "$" +
                            saves[i][2] + "$" +
                            saves[i][3] + "$" +
                            saves[i][4] + "$" +
                            saves[i][5] + "$" +
                            saves[i][6] + "$" +
                            saves[i][7] + "$" +
                            saves[i][8] + "$" +
                            saves[i][9] + "$" +
                            saves[i][10]
                            );
                    }

                    writer.Close();
                }
            }
            catch (Exception)
            {
                // send to the log / отправить в лог
            }
        }

        #endregion

        #region Get securities data from file system

        public TesterSourceDataType SourceDataType
        {
            get { return _sourceDataType; }
            set
            {
                if (value == _sourceDataType)
                {
                    return;
                }

                _sourceDataType = value;
                RequestSourceReload();
            }
        }
        private TesterSourceDataType _sourceDataType;

        private List<string> _sets;
        public List<string> Sets
        {
            get
            {
                return _sets;
            }
            private set
            {
                _sets = value;
            }
        }

        private void CheckSet()
        {
            string dataRoot = ResolveSetPath(@"Data");

            if (!Directory.Exists(dataRoot))
            {
                Directory.CreateDirectory(dataRoot);
            }

            string[] folders = Directory.GetDirectories(dataRoot + @"\");

            if (folders.Length == 0)
            {
                SendLogMessage(OsLocalization.Market.Message25, LogMessageType.System);
            }

            List<string> sets = new List<string>();

            for (int i = 0; i < folders.Length; i++)
            {
                string folderName = Path.GetFileName(folders[i]);

                if (folderName.StartsWith("Set_") == false)
                {
                    continue;
                }

                string setName = folderName.Substring("Set_".Length);

                if (string.IsNullOrWhiteSpace(setName))
                {
                    continue;
                }

                sets.Add(setName);
                SendLogMessage(OsLocalization.Market.Label244 + ": " + setName, LogMessageType.System);
            }

            if (sets.Count == 0)
            {
                SendLogMessage(OsLocalization.Market.Message25, LogMessageType.System);
            }
            Sets = sets;
        }

        public void SetNewSet(string setName)
        {
            string newSet = @"Data" + @"\" + @"Set_" + setName;
            if (newSet == _activeSet)
            {
                return;
            }

            SendLogMessage(OsLocalization.Market.Message27 + setName, LogMessageType.System);
            _activeSet = newSet;

            if (_sourceDataType == TesterSourceDataType.Set)
            {
                RequestSourceReload();
            }
            Save();
        }

        public void SetFolderPath(string folderPath)
        {
            if (string.IsNullOrWhiteSpace(folderPath))
            {
                return;
            }

            if (_pathToFolder == folderPath)
            {
                return;
            }

            SendLogMessage(OsLocalization.Market.Message27 + folderPath, LogMessageType.System);
            _pathToFolder = folderPath;

            if (_sourceDataType == TesterSourceDataType.Folder)
            {
                RequestSourceReload();
            }
            Save();
        }

        public void ReloadSecurities()
        {
            SendLogMessage(OsLocalization.ConvertToLocString("Eng:Tester data source reload_Ru:Перезагрузка источника данных_")
                + (TesterRegime == TesterRegime.Play || TesterRegime == TesterRegime.PlusOne
                    ? OsLocalization.ConvertToLocString("Eng:. Current run is stopped. Restart the test to continue_Ru:. Текущий прогон остановлен. Для продолжения перезапустите тест_")
                    : ""),
                LogMessageType.System);

            // clear all data and disconnect / чистим все данные, отключаемся
            TesterRegime = TesterRegime.NotActive;
            _dataIsReady = false;
            ServerStatus = ServerConnectStatus.Disconnect;
            _securities = null;
            SecuritiesTester = null;
            _candleManager.Clear();
            _candleSeriesTesterActivate = new List<SecurityTester>();
            Save();

            // update / обновляем

            _needToReloadSecurities = true;

            if (NeedToReconnectEvent != null)
            {
                NeedToReconnectEvent();
            }
        }

        internal readonly object SourceConfigurationLocker = new object();
        private volatile bool _sourceReloadDeferred;
        private volatile bool _sourceReloadPending;

        private void RequestSourceReload()
        {
            if (_sourceReloadDeferred)
            {
                _sourceReloadPending = true;
                return;
            }

            ReloadSecurities();
        }

        internal void BeginSourceConfiguration()
        {
            // A concurrent UI setter can race the open window; its reload request is bounded to End.
            _sourceReloadDeferred = true;
        }

        internal void EndSourceConfiguration()
        {
            // UI race possible, consequences bounded; End always reloads pending once.
            bool pending = _sourceReloadPending;
            _sourceReloadDeferred = false;
            _sourceReloadPending = false;

            if (pending)
            {
                ReloadSecurities();
            }
        }

        public string PathToFolder
        {
            get { return _pathToFolder; }
        }
        private string _pathToFolder;

        public void ShowPathSenderDialog()
        {
            if (TesterRegime == TesterRegime.Play)
            {
                TesterRegime = TesterRegime.Pause;
            }

            System.Windows.Forms.FolderBrowserDialog myDialog = new System.Windows.Forms.FolderBrowserDialog();

            if (string.IsNullOrWhiteSpace(_pathToFolder))
            {
                myDialog.SelectedPath = _pathToFolder;
            }

            myDialog.ShowDialog();

            if (myDialog.SelectedPath != "" &&
                _pathToFolder != myDialog.SelectedPath) // если хоть что-то выбрано
            {
                _pathToFolder = myDialog.SelectedPath;
                if (_sourceDataType == TesterSourceDataType.Folder)
                {
                    ReloadSecurities();
                }
            }
        }

        // Relative set paths belong to the application folder: common dialogs can mutate the process CWD.
        private static string ResolveSetPath(string configured)
        {
            if (string.IsNullOrWhiteSpace(configured) || Path.IsPathRooted(configured))
            {
                return configured;
            }

            return Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, configured));
        }

        private void LoadSecurities()
        {
            string resolvedSetPath = ResolveSetPath(_activeSet);

            if (_sourceDataType == TesterSourceDataType.Set)
            {
                if (string.IsNullOrWhiteSpace(_activeSet))
                {
                    // An unselected set is an incomplete configuration, so this reports System not Error.
                    SendLogMessage(OsLocalization.ConvertToLocString("Eng:Tester data set is not selected. Select a set in Tester settings_Ru:Набор данных Тестера не выбран. Выберите набор в настройках Тестера_"), LogMessageType.System);
                    return;
                }

                if (!Directory.Exists(resolvedSetPath))
                {
                    // A missing set ends the reload once with this Error, no retry spam.
                    // ConvertToLocString splits on ':' and '_', so the path is concatenated outside it.
                    SendLogMessage(OsLocalization.ConvertToLocString("Eng:Tester data set folder not found_Ru:Папка набора данных тестера не найдена_")
                        + ". Path: " + resolvedSetPath, LogMessageType.Error);
                    return;
                }
            }
            else if (_sourceDataType == TesterSourceDataType.Folder)
            {
                if (string.IsNullOrWhiteSpace(_pathToFolder))
                {
                    // An unselected folder is an incomplete configuration, so this reports System not Error.
                    SendLogMessage(OsLocalization.ConvertToLocString("Eng:Tester data folder is not selected. Select a folder in Tester settings_Ru:Папка данных тестера не выбрана. Выберите папку в настройках Тестера_"), LogMessageType.System);
                    return;
                }

                if (!Directory.Exists(_pathToFolder))
                {
                    // A missing folder ends the reload once with this Error, no retry spam.
                    SendLogMessage(OsLocalization.ConvertToLocString("Eng:Tester data folder not found_Ru:Папка данных тестера не найдена_")
                        + ". Path: " + _pathToFolder, LogMessageType.Error);
                    return;
                }
            }

            TimeMax = DateTime.MinValue;
            TimeEnd = DateTime.MaxValue;
            TimeMin = DateTime.MaxValue;
            TimeStart = DateTime.MinValue;
            TimeNow = DateTime.MinValue;

            _unmetSetTfRows = new List<string>();
            _appliedPeriodSource = "";

            if (_sourceDataType == TesterSourceDataType.Set)
            { // Hercules data sets/сеты данных Геркулеса
                string[] directories = Directory.GetDirectories(resolvedSetPath);

                if (directories.Length == 0)
                {
                    SendLogMessage(OsLocalization.Market.Message28, LogMessageType.System);
                    return;
                }

                for (int i = 0; i < directories.Length; i++)
                {
                    LoadSecurity(directories[i]);
                }

                _dataIsReady = true;
            }
            else // if (_sourceDataType == TesterSourceDataType.Folder)
            { // simple files from folder/простые файлы из папки

                string[] files = Directory.GetFiles(_pathToFolder);

                if (files.Length == 0)
                {
                    SendLogMessage(OsLocalization.Market.Message49, LogMessageType.Error);
                }

                LoadCandleFromFolder(_pathToFolder);
                LoadTickFromFolder(_pathToFolder);
                LoadMarketDepthFromFolder(_pathToFolder);
                _dataIsReady = true;
            }

            // data was not loaded: the inverted pair of bounds is not a range, for the UI the bounds are simply unknown
            if (TimeMin > TimeMax)
            {
                TimeMin = DateTime.MinValue;
                TimeMax = DateTime.MinValue;
            }

            // Loaders stamp the period with archive bounds; the settings file keeps the user window
            LoadSecurityTestSettings();

            NormalizeTestPeriod();

            LoadSetSecuritiesTimeFrameSettings();

            for (int i = 0; i < _unmetSetTfRows.Count; i++)
            {
                SendLogMessage(OsLocalization.ConvertToLocString("Eng:Set time frame row is not satisfied by loaded data_Ru:Строка ТФ набора не удовлетворена загруженными данными_")
                    + ". " + _unmetSetTfRows[i], LogMessageType.System);
            }
        }

        private void LoadSecurity(string path)
        {
            string[] directories = Directory.GetDirectories(path);

            if (directories.Length == 0)
            {
                return;
            }

            for (int i = 0; i < directories.Length; i++)
            {
                string name = Path.GetFileName(directories[i]);

                if (name == "MarketDepth")
                {
                    LoadMarketDepthFromFolder(directories[i]);
                }
                else if (name == "Tick")
                {
                    LoadTickFromFolder(directories[i]);
                }
                else
                {
                    LoadCandleFromFolder(directories[i]);
                }
            }
        }

        // A file starting with a documented OsEngine tick row belongs to the tick loader, so the candle loaders skip it silently
        public static bool IsOsEngineTickRow(string row)
        {
            if (string.IsNullOrWhiteSpace(row))
            {
                return false;
            }

            string[] sIn = row.Split(',');

            if (sIn.Length >= 6 && (sIn[5] == "C" || sIn[5] == "S"))
            {
                return true;
            }

            if (sIn.Length >= 5 && (string.Equals(sIn[4], "Buy", StringComparison.OrdinalIgnoreCase)
                || string.Equals(sIn[4], "Sell", StringComparison.OrdinalIgnoreCase)
                || string.Equals(sIn[4], "None", StringComparison.OrdinalIgnoreCase)
                || string.Equals(sIn[4], "Unknown", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            if (sIn.Length == 4)
            {
                for (int i = 0; i < 4; i++)
                {
                    if (!decimal.TryParse(sIn[i], NumberStyles.Float, CultureInfo.InvariantCulture, out _))
                    {
                        return false;
                    }
                }

                return true;
            }

            return false;
        }

        private void LoadCandleFromFolder(string folderName)
        {

            string[] files = Directory.GetFiles(folderName);

            if (files.Length == 0)
            {
                return;
            }

            List<SecurityTester> security = new List<SecurityTester>();

            for (int i = 0; i < files.Length; i++)
            {
                if (IsTesterServiceFile(Path.GetFileName(files[i])))
                {
                    continue;
                }

                security.Add(new SecurityTester());
                security[security.Count - 1].FileAddress = files[i];
                security[security.Count - 1].NewCandleEvent += TesterServer_NewCandleEvent;
                security[security.Count - 1].NewTradesEvent += TesterServer_NewTradesEvent;
                security[security.Count - 1].NewMarketDepthEvent += TesterServer_NewMarketDepthEvent;
                security[security.Count - 1].LogMessageEvent += TesterServer_LogMessageEvent;
                security[security.Count - 1].NeedToCheckOrders += TesterServer_NeedToCheckOrders;

                string name = files[i].Split('\\')[files[i].Split('\\').Length - 1];

                security[security.Count - 1].Security = new Security();
                security[security.Count - 1].Security.Name = name;
                security[security.Count - 1].Security.Lot = 1;
                security[security.Count - 1].Security.NameClass = "TestClass";
                security[security.Count - 1].Security.MarginBuy = 0;
                security[security.Count - 1].Security.MarginSell = 0;
                security[security.Count - 1].Security.PriceStepCost = 1;
                security[security.Count - 1].Security.PriceStep = 1;
                // timeframe / тф
                // price step / шаг цены
                // begin / начало
                // end / конец

                StreamReader reader = new StreamReader(files[i]);

                // candles / свечи: 20110111,100000,19577.00000,19655.00000,19533.00000,19585.00000,2752
                // ticks ver.1 / тики 1 вар: 20150401,100000,86160.000000000,2
                // ticks ver.2 / тики 2 вар: 20151006,040529,3010,5,Buy/Sell/Unknown

                string firstRowInFile = reader.ReadLine();

                if (string.IsNullOrEmpty(firstRowInFile))
                {
                    SendLogMessage(OsLocalization.ConvertToLocString("Eng:The first record in the file is empty. The file is rejected_Ru:Первая запись в файле пуста. Файл отклонён_") + " " + files[i], LogMessageType.System);
                    security.Remove(security[security.Count - 1]);
                    reader.Close();
                    continue;
                }

                if (IsOsEngineTickRow(firstRowInFile))
                {
                    security.Remove(security[security.Count - 1]);
                    reader.Close();
                    continue;
                }

                try
                {
                    // check whether candles are in the file / смотрим свечи ли в файле
                    Candle candle = new Candle();
                    candle.SetCandleFromString(firstRowInFile);
                    // candles are in the file. We look at which ones / в файле свечи. Смотрим какие именно

                    security[security.Count - 1].TimeStart = candle.TimeStart;

                    Candle candle2 = new Candle();
                    // The second row may be absent: the span gate below rejects such a file
                    string secondRowInFile = reader.ReadLine();
                    TimeSpan firstInterval = TimeSpan.Zero;
                    if (secondRowInFile != null)
                    {
                        candle2.SetCandleFromString(secondRowInFile);
                        firstInterval = candle2.TimeStart - candle.TimeStart;
                    }

                    security[security.Count - 1].DataType = SecurityTesterDataType.Candle;

                    TimeSpan timeFrameSpan = GetTimeSpan(reader, firstInterval);
                    if (timeFrameSpan == TimeSpan.Zero)
                    {
                        SendLogMessage(OsLocalization.ConvertToLocString(
                            "Eng:Too few measurable intervals in the file. The file is rejected_Ru:В файле недостаточно измеримых интервалов. Файл отклонён_")
                            + " " + files[i], LogMessageType.System);
                        security.Remove(security[security.Count - 1]);
                        continue;
                    }

                    security[security.Count - 1].TimeFrameSpan = timeFrameSpan;
                    security[security.Count - 1].TimeFrame = GetTimeFrame(timeFrameSpan);

                    TimeFrame measuredFrame = security[security.Count - 1].TimeFrame;
                    TimeFrame expectedFrame;
                    // The folder name is a TF contract only for Set source; the measured TF keeps driving the load
                    if (_sourceDataType == TesterSourceDataType.Set &&
                        Enum.TryParse(Path.GetFileName(folderName), out expectedFrame) &&
                        measuredFrame != expectedFrame)
                    {
                        SendLogMessage(OsLocalization.ConvertToLocString("Eng:Time frame of the set folder does not match the measured time frame of the file. Data is loaded with the measured time frame_Ru:ТФ папки набора не совпадает с измеренным ТФ файла. Данные загружаются с измеренным ТФ_")
                            + " File: " + files[i] + ". Expected: " + expectedFrame + ". Measured: " + measuredFrame, LogMessageType.System);

                        if (_unmetSetTfRows != null)
                        {
                            _unmetSetTfRows.Add(Path.GetFileName(Path.GetDirectoryName(folderName)) + "\\" + expectedFrame
                                + ": file " + Path.GetFileName(files[i]) + " measured " + measuredFrame);
                        }
                    }

                    // step price / шаг цены

                    decimal minPriceStep = decimal.MaxValue;
                    int countFive = 0;

                    CultureInfo culture = CultureInfo;

                    for (int i2 = 0; i2 < 20; i2++)
                    {
                        if (reader.EndOfStream == true)
                        {
                            reader.Close();
                            reader = new StreamReader(files[i]);

                            if (reader.EndOfStream == true)
                            {
                                break;
                            }

                            continue;
                        }

                        Candle candleN = new Candle();
                        candleN.SetCandleFromString(reader.ReadLine());

                        decimal openD = (decimal)Convert.ToDouble(candleN.Open);
                        decimal highD = (decimal)Convert.ToDouble(candleN.High);
                        decimal lowD = (decimal)Convert.ToDouble(candleN.Low);
                        decimal closeD = (decimal)Convert.ToDouble(candleN.Close);

                        string open = openD.ToString().Replace(",", ".");
                        string high = highD.ToString().Replace(",", ".");
                        string low = lowD.ToString().Replace(",", ".");
                        string close = closeD.ToString().Replace(",", ".");

                        if (open.Split('.').Length > 1 ||
                            high.Split('.').Length > 1 ||
                            low.Split('.').Length > 1 ||
                            close.Split('.').Length > 1)
                        {
                            // if the real part takes place / если имеет место вещественная часть
                            int length = 1;

                            if (open.Split('.').Length > 1 &&
                                open.Split('.')[1].Length > length)
                            {
                                length = open.Split('.')[1].Length;
                            }

                            if (high.Split('.').Length > 1 &&
                                high.Split('.')[1].Length > length)
                            {
                                length = high.Split('.')[1].Length;
                            }

                            if (low.Split('.').Length > 1 &&
                                low.Split('.')[1].Length > length)
                            {
                                length = low.Split('.')[1].Length;
                            }

                            if (close.Split('.').Length > 1 &&
                                close.Split('.')[1].Length > length)
                            {
                                length = close.Split('.')[1].Length;
                            }

                            if (length == 1 && minPriceStep > 0.1m)
                            {
                                minPriceStep = 0.1m;
                            }
                            if (length == 2 && minPriceStep > 0.01m)
                            {
                                minPriceStep = 0.01m;
                            }
                            if (length == 3 && minPriceStep > 0.001m)
                            {
                                minPriceStep = 0.001m;
                            }
                            if (length == 4 && minPriceStep > 0.0001m)
                            {
                                minPriceStep = 0.0001m;
                            }
                            if (length == 5 && minPriceStep > 0.00001m)
                            {
                                minPriceStep = 0.00001m;
                            }
                            if (length == 6 && minPriceStep > 0.000001m)
                            {
                                minPriceStep = 0.000001m;
                            }
                            if (length == 7 && minPriceStep > 0.0000001m)
                            {
                                minPriceStep = 0.0000001m;
                            }
                            if (length == 8 && minPriceStep > 0.00000001m)
                            {
                                minPriceStep = 0.00000001m;
                            }
                            if (length == 9 && minPriceStep > 0.000000001m)
                            {
                                minPriceStep = 0.000000001m;
                            }
                        }
                        else
                        {
                            // if the real part doesn't take place / если вещественной части нет
                            int length = 1;

                            for (int i3 = open.Length - 1; open.ToString(culture)[i3] == '0'; i3--)
                            {
                                length = length * 10;
                            }

                            int lengthLow = 1;

                            for (int i3 = low.Length - 1; low[i3] == '0'; i3--)
                            {
                                lengthLow = lengthLow * 10;

                                if (length > lengthLow)
                                {
                                    length = lengthLow;
                                }
                            }

                            int lengthHigh = 1;

                            for (int i3 = high.Length - 1; high[i3] == '0'; i3--)
                            {
                                lengthHigh = lengthHigh * 10;

                                if (length > lengthHigh)
                                {
                                    length = lengthHigh;
                                }
                            }

                            int lengthClose = 1;

                            for (int i3 = close.Length - 1; close[i3] == '0'; i3--)
                            {
                                lengthClose = lengthClose * 10;

                                if (length > lengthClose)
                                {
                                    length = lengthClose;
                                }
                            }
                            if (minPriceStep > length)
                            {
                                minPriceStep = length;
                            }

                            if (minPriceStep == 1 &&
                                openD % 5 == 0 && highD % 5 == 0 &&
                                closeD % 5 == 0 && lowD % 5 == 0)
                            {
                                countFive++;
                            }
                        }
                    }

                    if (minPriceStep == 1 &&
                        countFive == 20)
                    {
                        minPriceStep = 5;
                    }

                    security[security.Count - 1].Security.PriceStep = minPriceStep;
                    security[security.Count - 1].Security.PriceStepCost = minPriceStep;

                    // last data / последняя дата

                    // The header and price scans above can leave this reader at EOF
                    // (short files) or mid-file (reopens in the price loop). Rewind and scan the whole
                    // file: otherwise the first row is silently used as the last one, TimeEnd becomes
                    // the time of the first candle and the candle gate in CheckCandles kills every
                    // later tick
                    reader.DiscardBufferedData();
                    reader.BaseStream.Seek(0, SeekOrigin.Begin);

                    string lastString = null;

                    while (!reader.EndOfStream)
                    {
                        string curStr = reader.ReadLine();

                        if (string.IsNullOrEmpty(curStr))
                        {
                            continue;
                        }
                        lastString = curStr;
                    }

                    if (lastString == null)
                    {
                        // No last record established: reject the file with a log line
                        SendLogMessage(OsLocalization.ConvertToLocString(
                            "Eng:The last record was not found in the file. The file is rejected_Ru:Последняя запись в файле не найдена. Файл отклонён_")
                            + " " + files[i], LogMessageType.System);
                        security.Remove(security[security.Count - 1]);
                        continue;
                    }

                    Candle candle3 = new Candle();
                    candle3.SetCandleFromString(lastString);
                    security[security.Count - 1].TimeEnd = candle3.TimeStart;
                    security[security.Count - 1].Security.Expiration = candle3.TimeStart;

                    // Records in descending order make TimeEnd earlier than TimeStart;
                    // such a period silently delivers nothing, the file is not data in this shape
                    if (security[security.Count - 1].TimeEnd < security[security.Count - 1].TimeStart)
                    {
                        SendLogMessage(OsLocalization.ConvertToLocString(
                            "Eng:The file records go in descending time. TimeEnd is before TimeStart. The file is rejected_Ru:Записи в файле идут в порядке убывания времени. TimeEnd раньше TimeStart. Файл отклонён_")
                            + " " + files[i], LogMessageType.System);
                        security.Remove(security[security.Count - 1]);
                        continue;
                    }

                    continue;
                }
                catch (Exception error)
                {
                    SendLogMessage(OsLocalization.ConvertToLocString("Eng:The file was not loaded and is rejected by the Tester_Ru:Файл не загружен и отклонён Тестером_") + " " + files[i] + " " + error.GetType().Name + " " + error.Message, LogMessageType.System);
                    security.Remove(security[security.Count - 1]);
                }
                finally
                {
                    reader.Close();
                }
            }

            // save securities 
            // сохраняем бумаги

            if (security == null ||
                security.Count == 0)
            {
                // The gate is only reachable with files present; an empty folder returned earlier.
                SendLogMessage(OsLocalization.ConvertToLocString(
                    "Eng:All files in the folder were rejected. No candle securities loaded_Ru:Все файлы в папке отклонены. Свечные бумаги не загружены_")
                    + ". Folder " + folderName + ". Files " + files.Length + ", loaded 0", LogMessageType.System);

                TimeFrame rejectedFolderFrame;
                if (_sourceDataType == TesterSourceDataType.Set &&
                    _unmetSetTfRows != null &&
                    Enum.TryParse(Path.GetFileName(folderName), out rejectedFolderFrame))
                {
                    _unmetSetTfRows.Add(Path.GetFileName(Path.GetDirectoryName(folderName)) + "\\" + rejectedFolderFrame
                        + ": no candle data accepted");
                }

                return;
            }

            if (_securities == null)
            {
                _securities = new List<Security>();
            }

            if (SecuritiesTester == null)
            {
                SecuritiesTester = new List<SecurityTester>();
            }

            for (int i = 0; i < security.Count; i++)
            {
                if (_securities.Find(security1 => security1.Name == security[i].Security.Name) == null)
                {
                    _securities.Add(security[i].Security);
                }

                SecuritiesTester.Add(security[i]);
            }

            // count the time
            // считаем время

            if (SecuritiesTester.Count != 0)
            {
                for (int i = 0; i < SecuritiesTester.Count; i++)
                {
                    if ((TimeMin == DateTime.MinValue && SecuritiesTester[i].TimeStart != DateTime.MinValue) ||
                        (SecuritiesTester[i].TimeStart != DateTime.MinValue && SecuritiesTester[i].TimeStart < TimeMin))
                    {
                        TimeMin = SecuritiesTester[i].TimeStart;
                        TimeStart = SecuritiesTester[i].TimeStart;
                        TimeNow = SecuritiesTester[i].TimeStart;
                    }
                    if (SecuritiesTester[i].TimeEnd != DateTime.MinValue &&
                        SecuritiesTester[i].TimeEnd > TimeMax)
                    {
                        TimeMax = SecuritiesTester[i].TimeEnd;
                        TimeEnd = SecuritiesTester[i].TimeEnd;
                    }
                }
            }

            // check in tester file data on the presence of multipliers and GO for securities
            // проверяем в файле тестера данные о наличии мультипликаторов и ГО для бумаг

            SetToSecuritiesDopSettings();
            LoadSecurityTestSettings();

            if (TestingNewSecurityEvent != null)
            {
                TestingNewSecurityEvent();
            }

            RaiseSecuritiesChangeEvent();
        }

        // Four decimal OHLC fields mean candle shape; tick side tokens are never decimal.
        public static bool IsOsEngineCandleRow(string row)
        {
            if (string.IsNullOrWhiteSpace(row))
            {
                return false;
            }

            string[] fields = row.Split(',');

            if (fields.Length < 6)
            {
                return false;
            }

            if (string.Equals(fields[4], "None", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(fields[4], "Buy", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(fields[4], "Sell", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(fields[4], "Unknown", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            decimal parsed;

            for (int i = 2; i <= 5; i++)
            {
                if (!decimal.TryParse(fields[i], NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
                {
                    return false;
                }
            }

            return true;
        }

        private void LoadTickFromFolder(string folderName)
        {
            string[] files = Directory.GetFiles(folderName);

            if (files.Length == 0)
            {
                return;
            }

            List<SecurityTester> security = new List<SecurityTester>();

            for (int i = 0; i < files.Length; i++)
            {
                if (IsTesterServiceFile(Path.GetFileName(files[i])))
                {
                    continue;
                }

                security.Add(new SecurityTester());
                security[security.Count - 1].FileAddress = files[i];
                security[security.Count - 1].NewCandleEvent += TesterServer_NewCandleEvent;
                security[security.Count - 1].NewTradesEvent += TesterServer_NewTradesEvent;
                security[security.Count - 1].NewMarketDepthEvent += TesterServer_NewMarketDepthEvent;
                security[security.Count - 1].LogMessageEvent += TesterServer_LogMessageEvent;
                security[security.Count - 1].NeedToCheckOrders += TesterServer_NeedToCheckOrders;

                string name = files[i].Split('\\')[files[i].Split('\\').Length - 1];

                security[security.Count - 1].Security = new Security();
                security[security.Count - 1].Security.Name = name;
                security[security.Count - 1].Security.Lot = 1;
                security[security.Count - 1].Security.NameClass = "TestClass";
                security[security.Count - 1].Security.MarginBuy = 0;
                security[security.Count - 1].Security.MarginSell = 0;
                security[security.Count - 1].Security.PriceStepCost = 1;
                security[security.Count - 1].Security.PriceStep = 1;
                // timeframe / тф
                // price step / шаг цены
                // begin / начало
                // end / конец

                StreamReader reader = new StreamReader(files[i]);

                // candles / свечи: 20110111,100000,19577.00000,19655.00000,19533.00000,19585.00000,2752
                // ticks ver.1 / тики 1 вар: 20150401,100000,86160.000000000,2
                // ticks ver.2 / тики 2 вар: 20151006,040529,3010,5,Buy/Sell/Unknown

                string firstRowInFile = reader.ReadLine();
                // The last record must be established by the reads below, otherwise the file is rejected
                string lastString2 = null;

                // The shared parser returns silently on blank rows, so the loader owns rejection of empty files.
                if (string.IsNullOrWhiteSpace(firstRowInFile))
                {
                    reader.Close();
                    security.Remove(security[security.Count - 1]);
                    SendLogMessage(OsLocalization.ConvertToLocString(
                        "Eng:The tick file is rejected. The first line is empty. The security is not loaded_Ru:Тиковый файл отклонён. Первая строка пуста. Бумага не загружена_")
                        + " " + files[i], LogMessageType.Error);
                    continue;
                }

                if (IsOsEngineCandleRow(firstRowInFile))
                {
                    // Candle shape means another loader owns the file, so no rejection log here.
                    security.Remove(security[security.Count - 1]);
                    reader.Close();
                    continue;
                }

                try
                {
                    // check whether ticks are in the file / смотрим тики ли в файле
                    Trade trade = new Trade();
                    trade.SetTradeFromString(firstRowInFile);
                    // ticks are in the file / в файле тики

                    security[security.Count - 1].TimeStart = trade.Time;
                    security[security.Count - 1].DataType = SecurityTesterDataType.Tick;

                    // Rewind to the file start so the reads below track the last
                    // record for every file size, including files shorter than the price-step loop
                    reader.DiscardBufferedData();
                    reader.BaseStream.Seek(0, SeekOrigin.Begin);

                    // price step / шаг цены

                    decimal minPriceStep = decimal.MaxValue;
                    int countFive = 0;

                    CultureInfo culture = CultureInfo;

                    int countOfTrades = 0;

                    for (int i2 = 0; i2 < 5000; i2++)
                    {
                        if (reader.EndOfStream == true)
                        {
                            break;
                        }

                        string curStr = reader.ReadLine();

                        if (string.IsNullOrWhiteSpace(curStr))
                        {
                            continue;
                        }

                        lastString2 = curStr;

                        Trade tradeN = new Trade();
                        tradeN.SetTradeFromString(lastString2);

                        countOfTrades++;

                        decimal open = (decimal)Convert.ToDouble(tradeN.Price);

                        if (open.ToString(culture).Split('.').Length > 1)
                        {
                            // if the real part takes place / если имеет место вещественная часть
                            int length = 1;

                            if (open.ToString(culture).Split('.').Length > 1 &&
                                open.ToString(culture).Split('.')[1].Length > length)
                            {
                                length = open.ToString(culture).Split('.')[1].Length;
                            }


                            if (length == 1 && minPriceStep > 0.1m)
                            {
                                minPriceStep = 0.1m;
                            }
                            if (length == 2 && minPriceStep > 0.01m)
                            {
                                minPriceStep = 0.01m;
                            }
                            if (length == 3 && minPriceStep > 0.001m)
                            {
                                minPriceStep = 0.001m;
                            }
                            if (length == 4 && minPriceStep > 0.0001m)
                            {
                                minPriceStep = 0.0001m;
                            }
                            if (length == 5 && minPriceStep > 0.00001m)
                            {
                                minPriceStep = 0.00001m;
                            }
                            if (length == 6 && minPriceStep > 0.000001m)
                            {
                                minPriceStep = 0.000001m;
                            }
                            if (length == 7 && minPriceStep > 0.0000001m)
                            {
                                minPriceStep = 0.0000001m;
                            }
                            if (length == 8 && minPriceStep > 0.00000001m)
                            {
                                minPriceStep = 0.00000001m;
                            }
                            if (length == 9 && minPriceStep > 0.000000001m)
                            {
                                minPriceStep = 0.000000001m;
                            }
                        }
                        else
                        {
                            // if the real part doesn't take place / если вещественной части нет
                            int length = 1;

                            for (int i3 = open.ToString(culture).Length - 1; i3 >= 0 && open.ToString(culture)[i3] == '0'; i3--)
                            {
                                length = length * 10;
                            }

                            if (minPriceStep > length)
                            {
                                minPriceStep = length;
                            }

                            if (length == 1 &&
                                open % 5 == 0)
                            {
                                countFive++;
                            }
                        }
                    }

                    if (minPriceStep == 1 &&
                        countFive == countOfTrades)
                    {
                        minPriceStep = 5;
                    }

                    security[security.Count - 1].Security.PriceStep = minPriceStep;
                    security[security.Count - 1].Security.PriceStepCost = minPriceStep;

                    // last data / последняя дата


                    while (!reader.EndOfStream)
                    {
                        string lastRowInFile = reader.ReadLine();

                        if (string.IsNullOrWhiteSpace(lastRowInFile))
                        {
                            continue;
                        }

                        lastString2 = lastRowInFile;
                    }

                    if (lastString2 == null)
                    {
                        // Same rule as the candle loader: no last record
                        // established means reject with a log
                        SendLogMessage(OsLocalization.ConvertToLocString(
                            "Eng:The last record was not found in the file. The file is rejected_Ru:Последняя запись в файле не найдена. Файл отклонён_")
                            + " " + files[i], LogMessageType.System);
                        security.Remove(security[security.Count - 1]);
                        reader.Close();
                        continue;
                    }

                    Trade trade2 = new Trade();
                    trade2.SetTradeFromString(lastString2);
                    security[security.Count - 1].TimeEnd = trade2.Time;
                    security[security.Count - 1].Security.Expiration = trade2.Time;

                    // Descending records make an empty period, reject as candles do
                    if (trade2.Time < security[security.Count - 1].TimeStart)
                    {
                        SendLogMessage(OsLocalization.ConvertToLocString(
                            "Eng:The file records go in descending time. TimeEnd is before TimeStart. The file is rejected_Ru:Записи в файле идут в порядке убывания времени. TimeEnd раньше TimeStart. Файл отклонён_")
                            + " " + files[i], LogMessageType.System);
                        security.Remove(security[security.Count - 1]);
                        reader.Close();
                        continue;
                    }
                }
                catch (Exception error)
                {
                    SendLogMessage(OsLocalization.ConvertToLocString("Eng:The file was not loaded and is rejected by the Tester_Ru:Файл не загружен и отклонён Тестером_") + " " + files[i] + " " + error.GetType().Name + " " + error.Message, LogMessageType.System);
                    security.Remove(security[security.Count - 1]);
                }
                finally
                {
                    reader.Close();
                }
            }

            // save securities / сохраняем бумаги

            if (security.Count == 0)
            {
                return;
            }

            if (_securities == null)
            {
                _securities = new List<Security>();
            }

            if (SecuritiesTester == null)
            {
                SecuritiesTester = new List<SecurityTester>();
            }

            for (int i = 0; i < security.Count; i++)
            {
                if (_securities.Find(security1 => security1.Name == security[i].Security.Name) == null)
                {
                    _securities.Add(security[i].Security);
                }
                SecuritiesTester.Add(security[i]);
            }

            // count the time / считаем время 

            if (SecuritiesTester.Count != 0)
            {
                for (int i = 0; i < SecuritiesTester.Count; i++)
                {
                    if ((TimeMin == DateTime.MinValue && SecuritiesTester[i].TimeStart != DateTime.MinValue) ||
                        (SecuritiesTester[i].TimeStart != DateTime.MinValue && SecuritiesTester[i].TimeStart < TimeMin))
                    {
                        TimeMin = SecuritiesTester[i].TimeStart;
                        TimeStart = SecuritiesTester[i].TimeStart;
                        TimeNow = SecuritiesTester[i].TimeStart;
                    }
                    if (SecuritiesTester[i].TimeEnd != DateTime.MinValue &&
                        SecuritiesTester[i].TimeEnd > TimeMax)
                    {
                        TimeMax = SecuritiesTester[i].TimeEnd;
                        TimeEnd = SecuritiesTester[i].TimeEnd;
                    }
                }
            }

            // check in the tester file data on the presence of multipliers and GO for securities
            // проверяем в файле тестера данные о наличии мультипликаторов и ГО для бумаг

            SetToSecuritiesDopSettings();

            if (TestingNewSecurityEvent != null)
            {
                TestingNewSecurityEvent();
            }

            RaiseSecuritiesChangeEvent();
        }

        private void LoadMarketDepthFromFolder(string folderName)
        {
            string[] files = Directory.GetFiles(folderName);

            if (files.Length == 0)
            {
                return;
            }

            List<SecurityTester> security = new List<SecurityTester>();

            string startFile = "";
            string endFile = "";

            for (int i = 0; i < files.Length; i++)
            {
                if (IsTesterServiceFile(Path.GetFileName(files[i])))
                {
                    continue;
                }

                // timeframe / тф
                // price step / шаг цены
                // begin / начало
                // end / конец

                string fileName = files[i].Split('\\')[files[i].Split('\\').Length - 1];
                string[] parts = fileName.Split('.');
                if (parts.Length < 3) continue;
                string fileDateTimeString = parts[parts.Length - 3];

                if (DateTime.TryParseExact(fileDateTimeString, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime mainFileDate) == false)
                {
                    continue;
                }

                if (startFile == "")
                {
                    startFile = files[i];
                }

                if (endFile == "")
                {
                    endFile = files[i];
                }

                string startFileName = startFile.Split('\\')[startFile.Split('\\').Length - 1];
                string[] partsStartFileName = startFileName.Split('.');
                if (partsStartFileName.Length < 3) continue;
                string startFileDateTimeString = partsStartFileName[partsStartFileName.Length - 3];

                string endFileName = endFile.Split('\\')[endFile.Split('\\').Length - 1];
                string[] partsEndFileName = endFileName.Split('.');
                if (partsEndFileName.Length < 3) continue;
                string endFileDateTimeString = partsEndFileName[partsEndFileName.Length - 3];

                if (DateTime.TryParseExact(endFileDateTimeString, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime endFileDateTime) == false)
                {
                    continue;
                }

                if (DateTime.TryParseExact(startFileDateTimeString, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime startFileDateTime) == false)
                {
                    continue;
                }

                if (mainFileDate <= startFileDateTime)
                {
                    startFile = files[i];
                }
                else if (mainFileDate >= endFileDateTime)
                {
                    endFile = files[i];
                }
                else continue;

                SecurityTester securityTester = new SecurityTester();

                string name = string.Join(".", fileName.Split('.').Reverse().Skip(3).Reverse());

                securityTester.FileAddress = files[i];
                securityTester.FileAddresses.Add(files[i]);

                securityTester.Security = new Security();
                securityTester.Security.Name = name;
                securityTester.Security.Lot = 1;
                securityTester.Security.NameClass = "TestClass";
                securityTester.Security.MarginBuy = 0;
                securityTester.Security.MarginSell = 0;
                securityTester.Security.PriceStepCost = 1;
                securityTester.Security.PriceStep = 1;
                securityTester.DataType = SecurityTesterDataType.MarketDepth;

                bool inArray = false;
                for (int i2 = 0; i2 < security.Count; i2++)
                {
                    SecurityTester securityInArray = security[i2];
                    if (securityInArray.Security.Name == securityTester.Security.Name)
                    {
                        securityInArray.FileAddresses.Add(securityTester.FileAddress);

                        inArray = true;
                        break;
                    }
                }

                if (inArray == false)
                {
                    securityTester.NewCandleEvent += TesterServer_NewCandleEvent;
                    securityTester.LogMessageEvent += TesterServer_LogMessageEvent;
                    securityTester.NewMarketDepthEvent += TesterServer_NewMarketDepthEvent;
                    securityTester.NeedToCheckOrders += TesterServer_NeedToCheckOrders;
                    securityTester.NewTradesEvent += TesterServer_NewTradesEvent;
                    security.Add(securityTester);
                }
            }

            for (int i = 0; i < security.Count; i++)
            {
                string startfileName = startFile.Split('\\')[startFile.Split('\\').Length - 1];
                string nameStartFile = string.Join(".", startfileName.Split('.').Reverse().Skip(3).Reverse());

                SecurityTester securityTester = security[i];

                if (nameStartFile == securityTester.Security.Name)
                {
                    ReadFile(startFile, ref securityTester);
                }

                DateTime startTime = securityTester.TimeStart;

                string endFileName = endFile.Split('\\')[endFile.Split('\\').Length - 1];
                string nameEndFile = string.Join(".", endFileName.Split('.').Reverse().Skip(3).Reverse());

                if (nameEndFile == securityTester.Security.Name)
                {
                    ReadFile(endFile, ref securityTester);
                }

                security[i].TimeStart = startTime;
                security[i].TimeEnd = securityTester.TimeEnd;
            }

            // save securities
            // сохраняем бумаги

            if (security == null ||
                security.Count == 0)
            {
                return;
            }

            if (_securities == null)
            {
                _securities = new List<Security>();
            }

            if (SecuritiesTester == null)
            {
                SecuritiesTester = new List<SecurityTester>();
            }

            for (int i = 0; i < security.Count; i++)
            {
                if (_securities.Find(security1 => security1.Name == security[i].Security.Name) == null)
                {
                    _securities.Add(security[i].Security);
                }
                SecuritiesTester.Add(security[i]);
            }

            // count the time
            // считаем время 

            if (SecuritiesTester.Count != 0)
            {
                for (int i = 0; i < SecuritiesTester.Count; i++)
                {
                    if ((TimeMin == DateTime.MinValue && SecuritiesTester[i].TimeStart != DateTime.MinValue) ||
                        (SecuritiesTester[i].TimeStart != DateTime.MinValue && SecuritiesTester[i].TimeStart < TimeMin))
                    {
                        TimeMin = SecuritiesTester[i].TimeStart;
                        TimeStart = SecuritiesTester[i].TimeStart;
                        TimeNow = SecuritiesTester[i].TimeStart;
                    }
                    if (SecuritiesTester[i].TimeEnd != DateTime.MinValue &&
                        SecuritiesTester[i].TimeEnd > TimeMax)
                    {
                        TimeMax = SecuritiesTester[i].TimeEnd;
                        TimeEnd = SecuritiesTester[i].TimeEnd;
                    }
                }
            }

            // check in the tester file data on the presence of multipliers and GO for securities
            // проверяем в файле тестера данные о наличии мультипликаторов и ГО для бумаг

            SetToSecuritiesDopSettings();

            if (TestingNewSecurityEvent != null)
            {
                TestingNewSecurityEvent();
            }

            RaiseSecuritiesChangeEvent();
        }

        private void ReadFile(string file, ref SecurityTester securityTester)
        {
            string fileName = file.Split('\\')[file.Split('\\').Length - 1];
            string[] parts = fileName.Split('.');
            if (parts.Length < 3) return;
            string fileType = parts[parts.Length - 2];

            using (FileStream fs = File.OpenRead(file))
            {
                try
                {
                    byte[] prefix = Encoding.UTF8.GetBytes("QScalp History Data");

                    Stream stream = GetDataStream(fs, prefix);

                    if (stream == null) throw new InvalidDataException("prefix_not_qscalp: " + fileName);

                    string securityName = "";

                    if (fileType == "Quotes")
                    {
                        DataBinaryReader dataReader = new DataBinaryReader(stream);
                        long lastMilliseconds = 0;

                        if (ReadFileHeader(stream, dataReader, ref securityTester, ref lastMilliseconds) == false) throw new InvalidDataException("header_invalid: " + fileName);

                        int streamCount = dataReader.ReadByte();
                        if (streamCount != 1) throw new InvalidDataException("stream_count_mismatch: " + fileName);

                        StreamType streamType = (StreamType)dataReader.ReadByte();
                        if (streamType != StreamType.Quotes) throw new InvalidDataException("stream_type_mismatch: " + fileName);

                        securityName = dataReader.ReadString();

                        if (GetPriceStep(ref securityTester, securityName) == false) throw new InvalidDataException("price_step_invalid: " + fileName);

                        ReadQuotesFile(dataReader, ref securityTester, ref lastMilliseconds);
                    }
                    else if (fileType == "Deals")
                    {
                        DataBinaryReader dataReader = new DataBinaryReader(stream);
                        DealsStream dealsStream = new DealsStream();
                        long lastMilliseconds = 0;

                        if (ReadFileHeader(stream, dataReader, ref securityTester, ref lastMilliseconds) == false) throw new InvalidDataException("header_invalid: " + fileName);

                        int streamCount = dataReader.ReadByte();
                        if (streamCount != 1) throw new InvalidDataException("stream_count_mismatch: " + fileName);

                        StreamType streamType = (StreamType)dataReader.ReadByte();
                        if (streamType != StreamType.Deals) throw new InvalidDataException("stream_type_mismatch: " + fileName);

                        securityName = dataReader.ReadString();

                        if (GetPriceStep(ref securityTester, securityName) == false) throw new InvalidDataException("price_step_invalid: " + fileName);

                        ReadDealsFile(dealsStream, dataReader, ref securityTester, ref lastMilliseconds);
                    }
                    else if (fileType == "Both")
                    {
                        DataBinaryReader dataReader = new DataBinaryReader(stream);
                        long lastMilliseconds = 0;

                        if (ReadFileHeader(stream, dataReader, ref securityTester, ref lastMilliseconds) == false) throw new InvalidDataException("header_invalid: " + fileName);

                        int streamCount = dataReader.ReadByte();
                        if (streamCount != 2) throw new InvalidDataException("stream_count_mismatch: " + fileName);

                        StreamType streamType0 = (StreamType)dataReader.ReadByte();
                        securityName = streamType0 == StreamType.Messages ? null : dataReader.ReadString();

                        StreamType streamType1 = (StreamType)dataReader.ReadByte();
                        string dealsSecurityName = streamType1 == StreamType.Messages ? null : dataReader.ReadString();

                        if (streamType0 != StreamType.Quotes || streamType1 != StreamType.Deals) throw new InvalidDataException("stream_type_mismatch: " + fileName);

                        if (GetPriceStep(ref securityTester, securityName) == false) throw new InvalidDataException("price_step_invalid: " + fileName);

                        ReadBothFile(dataReader, ref securityTester, ref lastMilliseconds);
                    }
                    else throw new InvalidDataException("file_type_unknown: " + fileName);
                }
                catch (Exception error)
                {
                    SendLogMessage(OsLocalization.ConvertToLocString("Eng:The binary tester file was not loaded and is rejected_Ru:Бинарный файл тестера не загружен и отклонён_") + " " + fileName + " " + file + " " + error.GetType().Name + " " + error.Message, LogMessageType.Error);
                    return;
                }
            }
        }

        private bool ReadFileHeader(Stream stream, DataBinaryReader dataReader, ref SecurityTester securityTester, ref long lastMilliseconds)
        {
            int version = stream.ReadByte();

            if (version != 4) return false;

            string appName = dataReader.ReadString();
            string comment = dataReader.ReadString();

            if (comment != "")
            {
                string[] volumeSplit = comment.Split(':');

                decimal volumeStep = 1;

                if (volumeSplit.Length == 2)
                {
                    if (volumeSplit[0] == "VolumeStep")
                    {
                        string normalized = volumeSplit[1].Replace(',', '.');
                        if (decimal.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out volumeStep))
                        {
                            securityTester.Security.VolumeStep = volumeStep;
                        }
                    }
                }
            }

            if (securityTester.Security.VolumeStep == 0)
                securityTester.Security.VolumeStep = 1;

            DateTime time = new DateTime(dataReader.ReadInt64(), DateTimeKind.Utc);
            lastMilliseconds = TimeManager.GetTimeStampMillisecondsFromStartTime(time);

            return true;
        }

        private bool GetPriceStep(ref SecurityTester securityTester, string securityName)
        {
            string[] step = securityName.Split(':');

            double priceStep = 1;
            if (step.Length == 5)
            {
                if (double.TryParse(step[4].Replace(',', '.'), NumberStyles.Float, NumberFormatInfo.InvariantInfo, out priceStep))
                {
                    securityTester.Security.PriceStep = (decimal)priceStep;
                    securityTester.Security.PriceStepCost = (decimal)priceStep;
                }
                else
                {
                    return false;
                }
            }
            else
            {
                return false;
            }

            return true;
        }

        private void ReadDealsFile(DealsStream dealsStream, DataBinaryReader binaryReader, ref SecurityTester security, ref long lastMilliseconds)
        {
            lastMilliseconds = binaryReader.ReadGrowing(lastMilliseconds);
            DateTime frameTime = TimeManager.GetDateTimeFromStartTimeMilliseconds(lastMilliseconds);
            Trade trade = dealsStream.Read(binaryReader, security.Security.PriceStep, security.Security.VolumeStep);

            security.TimeStart = frameTime;
            security.DataType = SecurityTesterDataType.MarketDepth;

            try
            {
                while (true)
                {
                    lastMilliseconds = binaryReader.ReadGrowing(lastMilliseconds);
                    frameTime = TimeManager.GetDateTimeFromStartTimeMilliseconds(lastMilliseconds);
                    dealsStream.Read(binaryReader, security.Security.PriceStep, security.Security.VolumeStep);
                }
            }
            catch
            {
                //ignore
            }

            security.TimeEnd = frameTime;
            security.Security.Expiration = frameTime;
        }

        private void ReadQuotesFile(DataBinaryReader dataReader, ref SecurityTester security, ref long lastMilliseconds)
        {
            MarketDepth marketDepth = new MarketDepth();

            lastMilliseconds = dataReader.ReadGrowing(lastMilliseconds);
            marketDepth.Time = TimeManager.GetDateTimeFromStartTimeMilliseconds(lastMilliseconds);
            marketDepth.SetMarketDepthFromBinaryFile(dataReader, security.Security.PriceStep, security.Security.VolumeStep, lastMilliseconds);

            security.TimeStart = marketDepth.Time;
            security.DataType = SecurityTesterDataType.MarketDepth;

            try
            {
                while (true)
                {
                    lastMilliseconds = dataReader.ReadGrowing(lastMilliseconds);
                    marketDepth.Time = TimeManager.GetDateTimeFromStartTimeMilliseconds(lastMilliseconds);

                    marketDepth.SetMarketDepthFromBinaryFile(dataReader, security.Security.PriceStep, security.Security.VolumeStep, lastMilliseconds);
                    lastMilliseconds = TimeManager.GetTimeStampMillisecondsFromStartTime(marketDepth.Time);
                }
            }
            catch (EndOfStreamException)
            {
                //ignore
            }

            DateTime lastDateTime = TimeManager.GetDateTimeFromStartTimeMilliseconds(lastMilliseconds);
            security.TimeEnd = lastDateTime;
            security.Security.Expiration = lastDateTime;
        }

        private void ReadBothFile(DataBinaryReader dataReader, ref SecurityTester security, ref long lastMilliseconds)
        {
            DealsStream dealsStream = new DealsStream();
            long dealsLastMilliseconds = 0;
            long dealsLastId = 0;

            DateTime timeStart = DateTime.MinValue;
            DateTime timeEnd = DateTime.MinValue;
            bool first = true;

            try
            {
                while (true)
                {
                    lastMilliseconds = dataReader.ReadGrowing(lastMilliseconds);
                    byte streamIndex = dataReader.ReadByte();

                    DateTime frameTime = TimeManager.GetDateTimeFromStartTimeMilliseconds(lastMilliseconds);

                    if (first)
                    {
                        timeStart = frameTime;
                        first = false;
                    }

                    timeEnd = frameTime;

                    if (streamIndex == 0)
                    {
                        long count = dataReader.ReadLeb128();
                        for (long i = 0; i < count; i++)
                        {
                            dataReader.ReadLeb128();
                            dataReader.ReadLeb128();
                        }
                    }
                    else
                    {
                        byte flags = dataReader.ReadByte();

                        if ((flags & (byte)DealFlags.DateTime) != 0) dealsLastMilliseconds = dataReader.ReadGrowing(dealsLastMilliseconds);
                        if ((flags & (byte)DealFlags.Id) != 0) dealsLastId = dataReader.ReadGrowing(dealsLastId);
                        if ((flags & (byte)DealFlags.OrderId) != 0) dataReader.ReadLeb128();
                        if ((flags & (byte)DealFlags.Price) != 0) dataReader.ReadLeb128();
                        if ((flags & (byte)DealFlags.Volume) != 0) dataReader.ReadLeb128();
                        if ((flags & (byte)DealFlags.OI) != 0) dataReader.ReadLeb128();
                    }
                }
            }
            catch (EndOfStreamException)
            {
                // ignore
            }

            security.TimeStart = timeStart;
            security.TimeEnd = timeEnd;
            security.DataType = SecurityTesterDataType.MarketDepth;
            security.Security.Expiration = timeEnd;
        }

        private bool CheckPrefix(Stream stream, byte[] buffer, byte[] prefix)
        {
            int length = stream.Read(buffer, 0, buffer.Length);
            if (length != prefix.Length)
                return false;

            for (int i = 0; i < buffer.Length; i++)
                if (buffer[i] != prefix[i])
                    return false;

            return true;
        }

        private Stream GetDataStream(FileStream fs, byte[] prefix)
        {
            byte[] buffer = new byte[prefix.Length];

            if (CheckPrefix(fs, buffer, prefix))
                return fs;

            Stream stream = null;

            try
            {
                fs.Position = 0;
                stream = new GZipStream(fs, CompressionMode.Decompress, true);

                if (CheckPrefix(stream, buffer, prefix))
                    return stream;
            }
            catch { }

            if (stream != null)
            {
                stream.Dispose();
                stream = null;
            }

            try
            {
                fs.Position = 0;
                stream = new DeflateStream(fs, CompressionMode.Decompress, true);

                if (CheckPrefix(stream, buffer, prefix))
                    return stream;
            }
            catch { }

            if (stream != null)
            {
                stream.Dispose();
                stream = null;
            }

            return null;
        }

        #endregion

        #region Subscribe securities to robots

        private List<SecurityTester> _candleSeriesTesterActivate;

        private CandleManager _candleManager;

        private object _starterLocker = new object();

        // A start rejection is explained once per reason per Connect session. Connect reset is unlocked.
        private const int StartNullEmptyName = 1;
        private const int StartNullNotConnected = 2;
        private const int StartNullListsMissing = 4;
        private const int StartNullSecurityUnknown = 8;
        private const int StartNullFixtureMissing = 16;

        private int _startNullLogged;

        private void LogStartNullBranch(int reasonBit, string message)
        {
            if ((_startNullLogged & reasonBit) != 0)
            {
                return;
            }
            _startNullLogged |= reasonBit;
            SendLogMessage(message, LogMessageType.System);
        }

        private DateTime _lastStartSecurityTime;

        // TestingStart rejects starts within five seconds of a subscription; the MCP path waits it out.
        public DateTime LastStartSecurityTime
        {
            get { return _lastStartSecurityTime; }
        }

        public CandleSeries StartThisSecurity(string securityName, TimeFrameBuilder timeFrameBuilder, string securityClass)
        {
            lock (_starterLocker)
            {
                if (securityName == "")
                {
                    LogStartNullBranch(StartNullEmptyName, "Tester start rejected: empty security name");
                    return null;
                }

                // need to start the server if it is still disabled / надо запустить сервер если он ещё отключен
                if (ServerStatus != ServerConnectStatus.Connect)
                {
                    LogStartNullBranch(StartNullNotConnected, "Tester start rejected: server is not connected");
                    return null;
                }

                if (_securities == null || _portfolios == null)
                {
                    LogStartNullBranch(StartNullListsMissing, "Tester start rejected: securities or portfolios are not loaded");
                    return null;
                }

                Security security = FindRegisteredSecurity(securityName);

                if (security == null)
                {
                    LogStartNullBranch(StartNullSecurityUnknown, "Tester start rejected: security " + securityName + " is not registered");
                    return null;
                }

                // Series activation below matches the registered name, not the requested one.
                securityName = security.Name;

                // find security / находим бумагу

                if (TypeTesterData == TesterDataType.TickAllCandleState ||
                    TypeTesterData == TesterDataType.TickOnlyReadyCandle)
                {
                    timeFrameBuilder.CandleMarketDataType = CandleMarketDataType.Tick;
                }
                else if (TypeTesterData == TesterDataType.MarketDepthAllCandleState
                    || TypeTesterData == TesterDataType.MarketDepthOnlyReadyCandle)
                {
                    timeFrameBuilder.CandleMarketDataType = CandleMarketDataType.MarketDepth;
                }

                // start security for unloading / запускаем бумагу на выгрузку

                if ((TypeTesterData == TesterDataType.TickOnlyReadyCandle
                    || TypeTesterData == TesterDataType.TickAllCandleState)
                    &&
                    timeFrameBuilder.CandleMarketDataType == CandleMarketDataType.Tick)
                {
                    if (_candleSeriesTesterActivate.Find(tester => tester.Security.Name == securityName &&
                                                                   tester.DataType == SecurityTesterDataType.Tick) == null)
                    {
                        if (SecuritiesTester != null &&
                            SecuritiesTester.Find(tester => tester.Security.Name == securityName &&
                                                            tester.DataType == SecurityTesterDataType.Tick) != null)
                        {
                            _candleSeriesTesterActivate.Add(
                                    SecuritiesTester.Find(tester => tester.Security.Name == securityName &&
                                           tester.DataType == SecurityTesterDataType.Tick));
                        }
                        else if (SecuritiesTester != null && SecuritiesTester.Find(tester => tester.Security.Name == securityName &&
                            tester.DataType == SecurityTesterDataType.MarketDepth) != null)
                        {
                            _candleSeriesTesterActivate.Add(
                                    SecuritiesTester.Find(tester => tester.Security.Name == securityName &&
                                           tester.DataType == SecurityTesterDataType.MarketDepth));
                        }
                        else
                        { // there is nothing to run the series / нечем запускать серию
                            return null;
                        }
                    }
                }
                else if (TypeTesterData == TesterDataType.MarketDepthAllCandleState
                    || TypeTesterData == TesterDataType.MarketDepthOnlyReadyCandle)
                {
                    if (_candleSeriesTesterActivate == null) return null;

                    TimeSpan time = GetTimeFrameInSpan(timeFrameBuilder.TimeFrame);

                    for (int i = 0; i < _candleSeriesTesterActivate.Count; i++)
                    {
                        SecurityTester securityTester = _candleSeriesTesterActivate[i];

                        if (securityTester.Security.Name == securityName &&
                            securityTester.DataType == SecurityTesterDataType.MarketDepth &&
                            securityTester.TimeFrameSpan == time)
                        {
                            return null;
                        }
                    }

                    if (SecuritiesTester == null) return null;

                    for (int i = 0; i < SecuritiesTester.Count; i++)
                    {
                        SecurityTester securityTester = SecuritiesTester[i];

                        if (securityTester.Security.Name == securityName
                            && securityTester.DataType == SecurityTesterDataType.MarketDepth)
                        {
                            _candleSeriesTesterActivate.Add(securityTester);
                        }
                    }
                }
                else if (TypeTesterData == TesterDataType.Candle)
                {
                    TimeSpan time = GetTimeFrameInSpan(timeFrameBuilder.TimeFrame);
                    if (_candleSeriesTesterActivate.Find(tester => tester.Security.Name == securityName &&
                                                                   tester.DataType == SecurityTesterDataType.Candle &&
                                                                   tester.TimeFrameSpan == time) == null)
                    {
                        if (SecuritiesTester == null ||
                            (SecuritiesTester.Find(tester => tester.Security.Name == securityName &&
                                                            tester.DataType == SecurityTesterDataType.Candle &&
                                                            tester.TimeFrameSpan == time) == null))
                        {
                            LogStartNullBranch(StartNullFixtureMissing, "Tester start rejected: no candle fixture data for " + securityName + " " + timeFrameBuilder.TimeFrame);
                            return null;
                        }

                        _candleSeriesTesterActivate.Add(
                            SecuritiesTester.Find(tester => tester.Security.Name == securityName &&
                                                            tester.DataType == SecurityTesterDataType.Candle &&
                                                            tester.TimeFrameSpan == time));
                    }
                }

                CandleSeries series = new CandleSeries(timeFrameBuilder, security, StartProgram.IsTester);

                _candleManager.StartSeries(series);

                SendLogMessage(OsLocalization.Market.Message14 + series.Security.Name +
                               OsLocalization.Market.Message15 + series.TimeFrame +
                               OsLocalization.Market.Message16, LogMessageType.System);

                _lastStartSecurityTime = DateTime.Now;

                if (LoadSecurityEvent != null)
                {
                    LoadSecurityEvent();
                }

                if (_candleSeriesTesterActivate.Count > 1)
                {
                    _candleSeriesTesterActivate = _candleSeriesTesterActivate.OrderBy(x => x.Security.Name).ToList();
                }

                return series;
            }
        }

        public List<Candle> GetCandleDataToSecurity(string securityName, string securityClass, TimeFrameBuilder timeFrameBuilder,
            DateTime startTime, DateTime endTime, DateTime actualTime, bool needToUpdate)
        {
            return null;
        }

        public List<Trade> GetTickDataToSecurity(string securityName, string securityClass, DateTime startTime, DateTime endTime, DateTime actualTime, bool needToUpdete)
        {
            return null;
        }

        private TimeSpan GetTimeFrameInSpan(TimeFrame frame)
        {
            TimeSpan result = new TimeSpan(0, 0, 1, 0);

            if (frame == TimeFrame.Day)
            {
                result = new TimeSpan(1, 0, 0, 0);
            }
            if (frame == TimeFrame.Hour1)
            {
                result = new TimeSpan(0, 1, 0, 0);
            }
            if (frame == TimeFrame.Hour2)
            {
                result = new TimeSpan(0, 2, 0, 0);
            }
            if (frame == TimeFrame.Hour4)
            {
                result = new TimeSpan(0, 4, 0, 0);
            }
            if (frame == TimeFrame.Min1)
            {
                result = new TimeSpan(0, 0, 1, 0);
            }
            if (frame == TimeFrame.Min10)
            {
                result = new TimeSpan(0, 0, 10, 0);
            }
            if (frame == TimeFrame.Min15)
            {
                result = new TimeSpan(0, 0, 15, 0);
            }
            if (frame == TimeFrame.Min2)
            {
                result = new TimeSpan(0, 0, 2, 0);
            }
            if (frame == TimeFrame.Min20)
            {
                result = new TimeSpan(0, 0, 20, 0);
            }
            if (frame == TimeFrame.Min30)
            {
                result = new TimeSpan(0, 0, 30, 0);
            }
            if (frame == TimeFrame.Min5)
            {
                result = new TimeSpan(0, 0, 5, 0);
            }
            if (frame == TimeFrame.Sec1)
            {
                result = new TimeSpan(0, 0, 0, 1);
            }
            if (frame == TimeFrame.Sec10)
            {
                result = new TimeSpan(0, 0, 0, 10);
            }
            if (frame == TimeFrame.Sec15)
            {
                result = new TimeSpan(0, 0, 0, 15);
            }
            if (frame == TimeFrame.Sec2)
            {
                result = new TimeSpan(0, 0, 0, 2);
            }
            if (frame == TimeFrame.Sec20)
            {
                result = new TimeSpan(0, 0, 0, 20);
            }
            if (frame == TimeFrame.Sec30)
            {
                result = new TimeSpan(0, 0, 0, 30);
            }
            if (frame == TimeFrame.Sec5)
            {
                result = new TimeSpan(0, 0, 0, 5);
            }

            return result;
        }

        private TimeFrame GetTimeFrame(TimeSpan frameSpan)
        {
            TimeFrame timeFrame = TimeFrame.Min1;

            if (frameSpan == new TimeSpan(0, 0, 0, 1))
            {
                timeFrame = TimeFrame.Sec1;
            }
            else if (frameSpan == new TimeSpan(0, 0, 0, 2))
            {
                timeFrame = TimeFrame.Sec2;
            }
            else if (frameSpan == new TimeSpan(0, 0, 0, 5))
            {
                timeFrame = TimeFrame.Sec5;
            }
            else if (frameSpan == new TimeSpan(0, 0, 0, 10))
            {
                timeFrame = TimeFrame.Sec10;
            }
            else if (frameSpan == new TimeSpan(0, 0, 0, 15))
            {
                timeFrame = TimeFrame.Sec15;
            }
            else if (frameSpan == new TimeSpan(0, 0, 0, 20))
            {
                timeFrame = TimeFrame.Sec20;
            }
            else if (frameSpan == new TimeSpan(0, 0, 0, 30))
            {
                timeFrame = TimeFrame.Sec30;
            }
            else if (frameSpan == new TimeSpan(0, 0, 1, 0))
            {
                timeFrame = TimeFrame.Min1;
            }
            else if (frameSpan == new TimeSpan(0, 0, 2, 0))
            {
                timeFrame = TimeFrame.Min2;
            }
            else if (frameSpan == new TimeSpan(0, 0, 5, 0))
            {
                timeFrame = TimeFrame.Min5;
            }
            else if (frameSpan == new TimeSpan(0, 0, 10, 0))
            {
                timeFrame = TimeFrame.Min10;
            }
            else if (frameSpan == new TimeSpan(0, 0, 15, 0))
            {
                timeFrame = TimeFrame.Min15;
            }
            else if (frameSpan == new TimeSpan(0, 0, 20, 0))
            {
                timeFrame = TimeFrame.Min20;
            }
            else if (frameSpan == new TimeSpan(0, 0, 30, 0))
            {
                timeFrame = TimeFrame.Min30;
            }
            else if (frameSpan == new TimeSpan(0, 1, 0, 0))
            {
                timeFrame = TimeFrame.Hour1;
            }
            else if (frameSpan == new TimeSpan(0, 2, 0, 0))
            {
                timeFrame = TimeFrame.Hour2;
            }
            else if (frameSpan == new TimeSpan(0, 4, 0, 0))
            {
                timeFrame = TimeFrame.Hour4;
            }
            else if (frameSpan == new TimeSpan(1, 0, 0, 0))
            {
                timeFrame = TimeFrame.Day;
            }

            if (timeFrame == TimeFrame.Min1 && frameSpan != new TimeSpan(0, 0, 1, 0))
            {
                SendLogMessage(OsLocalization.ConvertToLocString(
                    "Eng:The measured interval does not match a known time frame. Min1 is substituted_Ru:Измеренный интервал не сопоставлен с известным ТФ. Подставлен Min1_")
                    + " " + frameSpan, LogMessageType.System);
            }

            return timeFrame;
        }

        public void StopThisSecurity(CandleSeries series)
        {
            if (series != null)
            {
                _candleManager.StopSeries(series);
            }
        }

        public bool SubscribeNews()
        {
            return false;
        }

        public event Action<OptionMarketData> NewAdditionalMarketDataEvent { add { } remove { } }

        public event Action<News> NewsEvent { add { } remove { } }

        public event Action NeedToReconnectEvent;

        public event Action LoadSecurityEvent;

        #endregion

        #region Synchronizer 

        private string _activeSet;
        public string ActiveSet
        {
            get { return _activeSet; }
        }

        public DateTime TimeMin;

        public DateTime TimeMax;

        public DateTime TimeStart;

        public DateTime TimeEnd;

        public DateTime TimeNow;

        public bool DataIsReady
        {
            get
            {
                return _dataIsReady;
            }
        }

        private bool _dataIsReady;

        public List<SecurityTester> SecuritiesTester;

        // Registrations carry the OsData file extension while configs may omit it; the gate must match both forms.
        private static bool SecurityNamesMatch(string configName, string registeredName)
        {
            if (configName == registeredName)
            {
                return true;
            }

            return TrimTxtSuffix(configName) == TrimTxtSuffix(registeredName);
        }

        private static string TrimTxtSuffix(string name)
        {
            if (name != null && name.Length > 4 && name.EndsWith(".txt", StringComparison.Ordinal))
            {
                return name.Substring(0, name.Length - 4);
            }

            return name;
        }

        public void SynchSecurities(List<BotPanel> bots)
        {
            if (bots == null || bots.Count == 0 ||
              SecuritiesTester == null || SecuritiesTester.Count == 0)
            {
                return;
            }

            List<string> namesSecurity = new List<string>();

            for (int i = 0; i < bots.Count; i++)
            {
                List<BotTabSimple> currentTabs = bots[i].TabsSimple;

                for (int i2 = 0; currentTabs != null && i2 < currentTabs.Count; i2++)
                {
                    // Name comes from the connector's configured security (may be not resolved yet at test start)
                    ConnectorCandles connector = currentTabs[i2].Connector;

                    if (connector != null && !string.IsNullOrWhiteSpace(connector.SecurityName))
                    {
                        namesSecurity.Add(connector.SecurityName);
                    }
                }
            }

            for (int i = 0; i < bots.Count; i++)
            {
                List<BotTabPair> currentTabs = bots[i].TabsPair;

                for (int i2 = 0; currentTabs != null && i2 < currentTabs.Count; i2++)
                {
                    // snapshot before iterating: GetPairsSnapshot() takes the tab's pairs locker, so this
                    // is serialized with the external mutators (UI or tester-init, CreatePair/DeletePair/
                    // Delete) and a concurrent Add can no longer tear it; null = tab deleted by Delete()
                    PairToTrade[] pairsArray = currentTabs[i2].GetPairsSnapshot();

                    if (pairsArray == null)
                    {
                        // tab deleted on the real removal path (BotPanel.Delete -> Delete(), tab still in the list
                        // snapshot until removed). BotTabPair.Delete() sets Pairs = null; skip, other tabs keep syncing
                        continue;
                    }

                    for (int i3 = 0; i3 < pairsArray.Length; i3++)
                    {
                        PairToTrade pair = pairsArray[i3];

                        if (pair == null)
                        {
                            // kept as a cheap defence: the snapshot now comes from GetPairsSnapshot() under
                            // the tab's pairs locker, serialized with every external mutator, so the torn null cell
                            // (net10 ToArray two _size reads + Clear) can no longer be produced on this path.
                            // A direct write to the public Pairs field outside the locker would reopen it
                            continue;
                        }

                        // Leg names come from the connectors' configured securities
                        // (leg Security may be not resolved yet at the moment of synchronisation)
                        ConnectorCandles leg1 = pair.Tab1.Connector;
                        ConnectorCandles leg2 = pair.Tab2.Connector;

                        if (leg1 != null && !string.IsNullOrWhiteSpace(leg1.SecurityName))
                        {
                            namesSecurity.Add(leg1.SecurityName);
                        }
                        if (leg2 != null && !string.IsNullOrWhiteSpace(leg2.SecurityName))
                        {
                            namesSecurity.Add(leg2.SecurityName);
                        }
                    }
                }
            }

            for (int i = 0; i < bots.Count; i++)
            {
                List<BotTabScreener> currentTabs = bots[i].TabsScreener;

                for (int i2 = 0; currentTabs != null && i2 < currentTabs.Count; i2++)
                {
                    List<string> secs = new List<string>();

                    for (int i3 = 0; i3 < currentTabs[i2].SecuritiesNames.Count; i3++)
                    {
                        if (string.IsNullOrEmpty(currentTabs[i2].SecuritiesNames[i3].SecurityName))
                        {
                            continue;
                        }
                        secs.Add(currentTabs[i2].SecuritiesNames[i3].SecurityName);
                    }

                    if (secs.Count == 0)
                    {
                        continue;
                    }

                    namesSecurity.AddRange(secs);
                }
            }

            for (int i = 0; i < bots.Count; i++)
            {
                List<BotTabCluster> currentTabs = bots[i].TabsCluster;

                for (int i2 = 0; currentTabs != null && i2 < currentTabs.Count; i2++)
                {
                    namesSecurity.Add(currentTabs[i2].CandleConnector.SecurityName);
                }
            }

            for (int i = 0; i < bots.Count; i++)
            {
                List<BotTabIndex> currentTabsSpread = bots[i].TabsIndex;

                for (int i2 = 0; currentTabsSpread != null && i2 < currentTabsSpread.Count; i2++)
                {
                    BotTabIndex index = currentTabsSpread[i2];

                    for (int i3 = 0; index.Tabs != null && i3 < index.Tabs.Count; i3++)
                    {
                        ConnectorCandles currentConnector = index.Tabs[i3];

                        if (!string.IsNullOrWhiteSpace(currentConnector.SecurityName))
                        {
                            namesSecurity.Add(currentConnector.SecurityName);
                        }
                    }

                }
            }

            for (int i = 0; i < SecuritiesTester.Count; i++)
            {
                if (namesSecurity.Find(name => SecurityNamesMatch(name, SecuritiesTester[i].Security.Name)) == null)
                {
                    SecuritiesTester[i].IsActive = false;
                }
                else
                {
                    SecuritiesTester[i].IsActive = true;
                }
            }

            if (TypeTesterData == TesterDataType.TickAllCandleState ||
                TypeTesterData == TesterDataType.TickOnlyReadyCandle)
            {
                _timeAddType = TimeAddInTestType.Second;
            }
            else if (TypeTesterData == TesterDataType.MarketDepthAllCandleState ||
                     TypeTesterData == TesterDataType.MarketDepthOnlyReadyCandle)
            {
                _timeAddType = TimeAddInTestType.Millisecond;
            }
            else if (TypeTesterData == TesterDataType.Candle)
            {

                if (SecuritiesTester.Find(name => name.TimeFrameSpan < new TimeSpan(0, 0, 1, 0)) == null)
                {
                    _timeAddType = TimeAddInTestType.Minute;
                }
                else
                {
                    _timeAddType = TimeAddInTestType.Second;
                }
            }
        }

        public void SaveSetSecuritiesTimeFrameSettings()
        {
            string fileName = "";
            try
            {
                fileName = EngineConfigPath("TestServerSecuritiesTf")
                    + _sourceDataType.ToString()
                    + TypeTesterData.ToString();

                if (_sourceDataType == TesterSourceDataType.Set)
                {
                    if (string.IsNullOrEmpty(_activeSet))
                    {
                        return;
                    }
                    fileName += _activeSet.RemoveExcessFromSecurityName();
                }
                else if (_sourceDataType == TesterSourceDataType.Folder)
                {
                    if (string.IsNullOrEmpty(_pathToFolder))
                    {
                        return;
                    }
                    fileName += _pathToFolder.RemoveExcessFromSecurityName();
                }

                fileName += ".txt";

                using (StreamWriter writer = new StreamWriter(fileName, false))
                {
                    for (int i = 0; i < SecuritiesTester.Count; i++)
                    {
                        writer.WriteLine(SecuritiesTester[i].Security.Name + "#" + SecuritiesTester[i].TimeFrame);
                    }

                    writer.Close();
                }
            }
            catch (Exception error)
            {
                SendLogMessage(OsLocalization.ConvertToLocString("Eng:Failed to save Tester settings_Ru:Не удалось сохранить настройки тестера_") + ". Path: " + fileName + " " + error.Message, LogMessageType.Error);
            }
        }

        internal static Dictionary<string, string[]> CandleFrames(List<SecurityTester> items)
        {
            Dictionary<string, SortedDictionary<TimeSpan, string>> grouped =
                new Dictionary<string, SortedDictionary<TimeSpan, string>>(StringComparer.Ordinal);

            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    SecurityTester item = items[i];
                    if (item == null
                        || item.DataType != SecurityTesterDataType.Candle
                        || item.Security == null
                        || string.IsNullOrEmpty(item.Security.Name))
                    {
                        continue;
                    }

                    SortedDictionary<TimeSpan, string> frames;
                    if (!grouped.TryGetValue(item.Security.Name, out frames))
                    {
                        frames = new SortedDictionary<TimeSpan, string>();
                        grouped[item.Security.Name] = frames;
                    }

                    if (!frames.ContainsKey(item.TimeFrameSpan))
                    {
                        frames[item.TimeFrameSpan] = item.TimeFrame.ToString();
                    }
                }
            }

            Dictionary<string, string[]> result = new Dictionary<string, string[]>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, SortedDictionary<TimeSpan, string>> pair in grouped)
            {
                string[] names = new string[pair.Value.Count];
                pair.Value.Values.CopyTo(names, 0);
                result[pair.Key] = names;
            }

            return result;
        }

        private void LoadSetSecuritiesTimeFrameSettings()
        {
            string fileName = EngineConfigPath("TestServerSecuritiesTf")
                  + _sourceDataType.ToString()
                  + TypeTesterData.ToString();

            if (_sourceDataType == TesterSourceDataType.Set)
            {
                if (string.IsNullOrEmpty(_activeSet))
                {
                    return;
                }
                fileName += _activeSet.RemoveExcessFromSecurityName();
            }
            else if (_sourceDataType == TesterSourceDataType.Folder)
            {
                if (string.IsNullOrEmpty(_pathToFolder))
                {
                    return;
                }
                fileName += _pathToFolder.RemoveExcessFromSecurityName();
            }

            fileName += ".txt";

            if (!File.Exists(fileName))
            {
                return;
            }

            try
            {
                Dictionary<string, string[]> nativeFrames = CandleFrames(SecuritiesTester);

                using (StreamReader reader = new StreamReader(fileName))
                {
                    for (int i = 0; i < SecuritiesTester.Count; i++)
                    {
                        if (reader.EndOfStream == true)
                        {
                            return;
                        }

                        string line = reader.ReadLine();
                        if (line == null)
                        {
                            return;
                        }

                        string[] security = line.Split('#');
                        if (security.Length < 2)
                        {
                            return;
                        }

                        SecurityTester tester = SecuritiesTester[i];
                        if (tester == null || tester.Security == null || !string.Equals(tester.Security.Name, security[0], StringComparison.Ordinal))
                        {
                            return;
                        }

                        string[] frames;
                        if (tester.Security.Name != null
                            && nativeFrames.TryGetValue(tester.Security.Name, out frames)
                            && frames.Length > 1)
                        {
                            // Keep native per-file TimeFrame/TimeFrameSpan pairs when one instrument has multiple candle series.
                            continue;
                        }

                        TimeFrame frame;

                        if (Enum.TryParse(security[1], out frame))
                        {
                            tester.TimeFrame = frame;
                        }
                    }

                    reader.Close();
                }
            }
            catch
            {
                // ignored
            }

        }

        #endregion

        #region Candles

        private void TesterServer_NewCandleEvent(Candle candle, string nameSecurity, TimeSpan timeFrame)
        {
            ServerTime = candle.TimeStart;

            _timeLastCandle = candle.TimeStart;

            if (_dataIsActive == false)
            {
                _dataIsActive = true;
            }

            if (NewBidAskIncomeEvent != null)
            {
                NewBidAskIncomeEvent((decimal)candle.Close, (decimal)candle.Close, GetSecurityForName(nameSecurity, ""));
            }

            _candleManager.SetNewCandleInSeries(candle, nameSecurity, timeFrame);

        }

        public List<Candle> GetLastCandleHistory(Security security, TimeFrameBuilder timeFrameBuilder, int candleCount)
        {
            return null;
        }

        public event Action<CandleSeries> NewCandleIncomeEvent;

        #endregion

        #region Market depth 

        void TesterServer_NewMarketDepthEvent(MarketDepth marketDepth)
        {
            if (_dataIsActive == false)
            {
                _dataIsActive = true;
            }

            if (marketDepth == null) return;

            ServerTime = marketDepth.Time;

            if (NewMarketDepthEvent != null)
            {
                NewMarketDepthEvent(marketDepth);
            }
        }

        public event Action<MarketDepth> NewMarketDepthEvent;

        #endregion

        #region All trades table

        private void TesterServer_NewTradesEvent(List<Trade> tradesNew)
        {
            if (_dataIsActive == false)
            {
                _dataIsActive = true;
            }

            if (_allTrades == null)
            {
                _allTrades = new List<Trade>[1];
                _allTrades[0] = new List<Trade>(tradesNew);
            }
            else
            {// sort trades by storages / сортируем сделки по хранилищам

                for (int indTrade = 0; indTrade < tradesNew.Count; indTrade++)
                {
                    Trade trade = tradesNew[indTrade];
                    bool isSave = false;
                    for (int i = 0; i < _allTrades.Length; i++)
                    {
                        if (_allTrades[i] != null && _allTrades[i].Count != 0 &&
                            _allTrades[i][0].SecurityNameCode == trade.SecurityNameCode &&
                            _allTrades[i][0].TimeFrameInTester == trade.TimeFrameInTester)
                        { // if there is already a storage for this instrument, save it/ если для этого инструметна уже есть хранилище, сохраняем и всё
                            isSave = true;
                            if (_allTrades[i][0].Time > trade.Time)
                            {
                                break;
                            }
                            _allTrades[i].Add(trade);
                            break;
                        }
                    }
                    if (isSave == false)
                    { // there is no storage for instrument / хранилища для инструмента нет
                        List<Trade>[] allTradesNew = new List<Trade>[_allTrades.Length + 1];
                        for (int i = 0; i < _allTrades.Length; i++)
                        {
                            allTradesNew[i] = _allTrades[i];
                        }
                        allTradesNew[allTradesNew.Length - 1] = new List<Trade>();
                        allTradesNew[allTradesNew.Length - 1].Add(trade);
                        _allTrades = allTradesNew;
                    }
                }
            }

            if (_typeTesterData != TesterDataType.TickAllCandleState &&
                _typeTesterData != TesterDataType.TickOnlyReadyCandle)
            {
                for (int i = 0; i < _allTrades.Length; i++)
                {
                    List<Trade> curTrades = _allTrades[i];

                    if (curTrades != null &&
                        curTrades.Count > 100)
                    {
                        curTrades = curTrades.GetRange(curTrades.Count - 100, 100);
                        _allTrades[i] = curTrades;
                    }
                }
            }

            ServerTime = tradesNew[tradesNew.Count - 1].Time;

            if (NewTradeEvent != null)
            {
                for (int i = 0; i < _allTrades.Length; i++)
                {
                    List<Trade> trades = _allTrades[i];

                    if (tradesNew[0].SecurityNameCode == trades[0].SecurityNameCode
                        && tradesNew[0].TimeFrameInTester == trades[0].TimeFrameInTester)
                    {
                        if (_removeTradesFromMemory
                            && trades.Count > 1000)
                        {
                            _allTrades[i] = _allTrades[i].GetRange(trades.Count - 1000, 1000);
                            trades = _allTrades[i];
                        }

                        break;
                    }
                }

                for (int i = 0; i < tradesNew.Count; i++)
                {
                    NewTradeEvent(tradesNew[i]);
                }
            }

            if (NewBidAskIncomeEvent != null)
            {
                NewBidAskIncomeEvent((decimal)tradesNew[tradesNew.Count - 1].Price, (decimal)tradesNew[tradesNew.Count - 1].Price, GetSecurityForName(tradesNew[tradesNew.Count - 1].SecurityNameCode, ""));
            }
        }

        private List<Trade>[] _allTrades;

        public List<Trade>[] AllTrades { get { return _allTrades; } }

        public List<Trade> GetAllTradesToSecurity(Security security)
        {
            if (security == null)
            {
                return null;
            }

            for (int i = 0; _allTrades != null && i < _allTrades.Length; i++)
            {
                if (_allTrades[i] != null && _allTrades[i].Count != 0 &&
                    _allTrades[i][0].SecurityNameCode == security.Name)
                {
                    return _allTrades[i];
                }
            }
            return null;
        }

        public event Action<Trade> NewTradeEvent;

        public event Action<decimal, decimal, Security> NewBidAskIncomeEvent;

        #endregion

        #region Log

        void TesterServer_LogMessageEvent(string logMessage)
        {
            SendLogMessage(logMessage, LogMessageType.Error);
        }

        public void SendLogMessage(string message, LogMessageType type)
        {
            try
            {
                LogMessageEvent?.Invoke(message, type);
            }
            catch (Exception error)
            {
                ReportLogSubscriberFailure(error);
            }
        }

        // One notice per instance: the channel must not flood while a subscriber keeps throwing.
        private bool _logSubscriberFailureReported;

        private void ReportLogSubscriberFailure(Exception error)
        {
            if (_logSubscriberFailureReported)
            {
                return;
            }
            _logSubscriberFailureReported = true;
            string notice = OsLocalization.ConvertToLocString("Eng:A log message subscriber failed_Ru:Подписчик сообщений журнала завершился ошибкой_")
                + " " + error.GetType().Name + " " + error.Message;
            try
            {
                ServerMaster.SendNewLogMessage(notice, LogMessageType.Error);
            }
            catch (Exception channelError)
            {
                // Trace is the dead-channel sink. The notice already carries the root cause.
                System.Diagnostics.Trace.WriteLine(notice + " " + channelError.GetType().Name);
            }
        }

        private Log _logMaster;

        public event Action<string, LogMessageType> LogMessageEvent;

        public event Action<Funding> FundingUpdateEvent { add { } remove { } }

        public event Action<SecurityVolumes> Volume24hUpdateEvent { add { } remove { } }
        public event Action<Funding> NewFundingEvent { add { } remove { } }
        public event Action<SecurityVolumes> NewVolume24hUpdateEvent { add { } remove { } }

        public decimal GetLeverage(Security security)
        {
            return 0;
        }

        public void SetLeverage(Security security, decimal leverage)
        {

        }

        public List<string> GetQshHistoryFileToSecurity(string securityName, string securityClass, DateTime startTime, DateTime endTime, DateTime actualTime, bool needToUpdete)
        {
            return null;
        }

        List<SecurityLeverageData> IServer.ListLeverageData => null;

        #endregion
    }

    /// <summary>
	/// Tester security. Encapsulates test data and data upload methods.
    /// </summary>
    public class SecurityTester
    {
        #region Candles

        // parsing candle files

        private Candle _lastCandle;

        // Candle file lines read since the reader opened, rejected and null lines included
        private long _candleLineNo;

        // Blank candle lines rejected; not reset in Clear, the anti-flood scheme continues across runs
        private long _rejectedBlankCandleLines;

        // Rejections since the reader opened, drives the anti-flood log scheme
        private int _rejectedBlankCandleLinesFromOpen;

        public Candle LastCandle
        {
            get { return _lastCandle; }
            set { _lastCandle = value; }
        }

        private void CheckCandles(DateTime now)
        {
            // No rewind at EndOfStream: it would replay the finished file from the start on every
            // later tick, and the run would read the first records again as fresh ones.
            // A repeat run re-creates the reader in Clear()
            if (_reader == null)
            {
                _reader = new StreamReader(FileAddress);
                _candleLineNo = 0;
                _rejectedBlankCandleLinesFromOpen = 0;
            }

            if (DataExhausted)
            {
                return;
            }

            if (now > TimeEnd ||
                now < TimeStart)
            {
                return;
            }

            if (LastCandle != null &&
                LastCandle.TimeStart > now)
            {
                return;
            }

            if (LastCandle != null &&
                LastCandle.TimeStart == now)
            {
                List<Trade> lastTradesSeries = new List<Trade>();

                lastTradesSeries.Add(new Trade()
                {
                    Price = LastCandle.Open,
                    Volume = 1,
                    Side = Side.Sell,
                    Time = LastCandle.TimeStart,
                    SecurityNameCode = Security.Name,
                    TimeFrameInTester = TimeFrame,
                    IdInTester = _tradesId++
                });

                lastTradesSeries.Add(new Trade()
                {
                    Price = LastCandle.High,
                    Volume = 1,
                    Side = Side.Buy,
                    Time = LastCandle.TimeStart,
                    SecurityNameCode = Security.Name,
                    TimeFrameInTester = TimeFrame,
                    IdInTester = _tradesId++
                });

                lastTradesSeries.Add(new Trade()
                {
                    Price = LastCandle.Low,
                    Volume = 1,
                    Side = Side.Sell,
                    Time = LastCandle.TimeStart,
                    SecurityNameCode = Security.Name,
                    TimeFrameInTester = TimeFrame,
                    IdInTester = _tradesId++
                });

                lastTradesSeries.Add(new Trade()
                {
                    Price = LastCandle.Close,
                    Volume = 1,
                    Side = Side.Sell,
                    Time = LastCandle.TimeStart,
                    SecurityNameCode = Security.Name,
                    TimeFrameInTester = TimeFrame,
                    IdInTester = _tradesId++
                });

                if (NewTradesEvent != null)
                {
                    NewTradesEvent(lastTradesSeries);
                }

                if (NewCandleEvent != null)
                {
                    NewCandleEvent(LastCandle, Security.Name, TimeFrameSpan);
                }

                return;
            }

            while (LastCandle == null ||
                LastCandle.TimeStart < now)
            {
                string nextRow = _reader.ReadLine();
                _candleLineNo++;

                // Null first: IsNullOrWhiteSpace(null) is true, blank-first would spin on continue past EOF
                if (nextRow == null)
                {
                    // EOF ahead of the period is the data boundary, not bad data: end the run without a reject log
                    MarkDataExhausted();
                    return;
                }

                if (string.IsNullOrWhiteSpace(nextRow))
                {
                    RejectBlankCandleLine();
                    continue;
                }

                LastCandle = new Candle();
                LastCandle.SetCandleFromString(nextRow);
            }

            if (LastCandle.TimeStart <= now)
            {
                List<Trade> lastTradesSeries = new List<Trade>();

                lastTradesSeries.Add(new Trade()
                {
                    Price = LastCandle.Open,
                    Volume = 1,
                    Side = Side.Sell,
                    Time = LastCandle.TimeStart,
                    SecurityNameCode = Security.Name,
                    TimeFrameInTester = TimeFrame,
                    IdInTester = _tradesId++
                });

                lastTradesSeries.Add(new Trade()
                {
                    Price = LastCandle.High,
                    Volume = 1,
                    Side = Side.Buy,
                    Time = LastCandle.TimeStart,
                    SecurityNameCode = Security.Name,
                    TimeFrameInTester = TimeFrame,
                    IdInTester = _tradesId++
                });

                lastTradesSeries.Add(new Trade()
                {
                    Price = LastCandle.Low,
                    Volume = 1,
                    Side = Side.Sell,
                    Time = LastCandle.TimeStart,
                    SecurityNameCode = Security.Name,
                    TimeFrameInTester = TimeFrame,
                    IdInTester = _tradesId++
                });

                lastTradesSeries.Add(new Trade()
                {
                    Price = LastCandle.Close,
                    Volume = 1,
                    Side = Side.Sell,
                    Time = LastCandle.TimeStart,
                    SecurityNameCode = Security.Name,
                    TimeFrameInTester = TimeFrame,
                    IdInTester = _tradesId++
                });

                if (NewTradesEvent != null)
                {
                    NewTradesEvent(lastTradesSeries);
                }

                if (NewCandleEvent != null)
                {
                    NewCandleEvent(LastCandle, Security.Name, TimeFrameSpan);
                }

            }
        }

        private void RejectBlankCandleLine()
        {
            _rejectedBlankCandleLines++;
            _rejectedBlankCandleLinesFromOpen++;

            if (_rejectedBlankCandleLinesFromOpen <= 10 || _rejectedBlankCandleLinesFromOpen % 100 == 0)
            {
                SendLogMessage(OsLocalization.ConvertToLocString("Eng:Empty or whitespace line in candle file. The line is rejected_Ru:Пустая или пробельная строка в свечном файле. Строка отклонена_")
                    + " " + FileAddress + ":" + _candleLineNo);
            }
        }

        public event Action<Candle, string, TimeSpan> NewCandleEvent;

        #endregion

        #region Tick

        public Trade LastTrade;

        public List<Trade> LastTradeSeries;

        private string _lastString;

        private long _tradesId;

        // ReadLine не отдаёт номера строк, ведём сами. Инкремент на каждом
        // чтении, включая отклонённые строки и null на EOF, — иначе номер в отклон-записи врёт
        private long _tickLineNo;

        // Число отклонённых пустых/whitespace строк за тест, включая не залогированные
        // анти-флудом. Сброс только в Clear()
        private long _rejectedBlankLines;

        // Отклонения от текущего открытия ридера — база анти-флуд лимитера:
        // первые 10 пишутся в лог индивидуально, далее каждый сотый
        private int _rejectedBlankLinesFromOpen;

        public bool IsNewDayTrade;

        public DateTime LastTradeTime;

        public event Action<List<Trade>> NewTradesEvent;

        public event Action NeedToCheckOrders;

        private void CheckTrades(DateTime now)
        {
            if (_reader == null || (_reader.EndOfStream && LastTrade == null))
            {
                _reader = new StreamReader(FileAddress);
                // Новое открытие файла — нумерация строк и база анти-флуда начинаются заново
                _tickLineNo = 0;
                _rejectedBlankLinesFromOpen = 0;
            }
            if (now > TimeEnd ||
                now < TimeStart)
            {
                return;
            }

            if (LastTrade != null &&
                LastTrade.Time.AddMilliseconds(-LastTrade.Time.Millisecond) > now)
            {
                return;
            }

            // swing the first second if / качаем первую секунду если 

            if (LastTrade == null)
            {
                _lastString = _reader.ReadLine();
                _tickLineNo++;
                LastTrade = new Trade();
                // Пустая первая строка отклоняется, но плейсхолдер LastTrade остаётся —
                // перемотка первой секунды ниже допишет в него реальный тик (самоизлечение
                // сохранено), призрачный тик в доставку не пойдёт
                if (string.IsNullOrWhiteSpace(_lastString))
                {
                    RejectBlankTickLine();
                }
                else
                {
                    LastTrade.SetTradeFromString(_lastString);
                    LastTrade.SecurityNameCode = Security.Name;
                    LastTrade.IdInTester = _tradesId++;
                }
            }

            while (_reader != null && !_reader.EndOfStream &&
                   LastTrade.Time.AddMilliseconds(-LastTrade.Time.Millisecond) < now)
            {
                _lastString = _reader.ReadLine();
                _tickLineNo++;
                if (string.IsNullOrWhiteSpace(_lastString))
                {
                    RejectBlankTickLine();
                    continue;
                }
                LastTrade.SetTradeFromString(_lastString);
                LastTrade.SecurityNameCode = Security.Name;
                LastTrade.IdInTester = _tradesId++;
            }

            if (LastTrade.Time.AddMilliseconds(-LastTrade.Time.Millisecond) > now)
            {
                return;
            }

            // here we have the first trade in the current second / здесь имеем первый трейд в текущей секунде

            List<Trade> lastTradesSeries = new List<Trade>();

            if (LastTrade != null
                && LastTrade.Time == now)
            {
                lastTradesSeries.Add(LastTrade);
            }

            while (_reader != null && !_reader.EndOfStream)
            {
                _lastString = _reader.ReadLine();
                _tickLineNo++;
                // Пустая/whitespace строка отклоняется до парсера — Trade не создаётся,
                // серия не загрязняется, IdInTester не расходуется, NeedToCheckOrders на
                // призраке не вызывается
                if (string.IsNullOrWhiteSpace(_lastString))
                {
                    RejectBlankTickLine();
                    continue;
                }
                Trade tradeN = new Trade() { SecurityNameCode = Security.Name };
                tradeN.SetTradeFromString(_lastString);
                tradeN.IdInTester = _tradesId++;

                if (tradeN.Time.AddMilliseconds(-tradeN.Time.Millisecond) <= now)
                {
                    lastTradesSeries.Add(tradeN);
                }
                else
                {
                    LastTrade = tradeN;
                    break;
                }
            }

            if (LastTradeTime != DateTime.MinValue
                && lastTradesSeries.Count > 0
                && LastTradeTime.Date < lastTradesSeries[0].Time.Date)
            {
                IsNewDayTrade = true;
            }
            else
            {
                IsNewDayTrade = false;
            }

            for (int i = 0; i < lastTradesSeries.Count; i++)
            {
                List<Trade> trades = new List<Trade>() { lastTradesSeries[i] };
                LastTradeSeries = trades;
                NeedToCheckOrders();
                NewTradesEvent(trades);
            }

            if (lastTradesSeries.Count > 0)
            {
                LastTradeTime = lastTradesSeries[^1].Time;
            }
        }

        /// <summary>
        /// Отклонение пустой/whitespace строки тикового файла. Призрак
        /// Time=MinValue/Price=0/Volume=0 из молчаливого return Trade.SetTradeFromString
        /// не должен попадать в NewTradesEvent
        /// </summary>
        private void RejectBlankTickLine()
        {
            _rejectedBlankLines++;
            _rejectedBlankLinesFromOpen++;
            // анти-флуд: сначала инкремент, потом проверка. При обратном порядке лишняя
            // запись на 1-м отклонении (0 % 100) и сдвиг меток на 11/101/201
            if (_rejectedBlankLinesFromOpen <= 10 || _rejectedBlankLinesFromOpen % 100 == 0)
            {
                // Тип Error приходит форвардом TesterServer_LogMessageEvent: контракт события
                // Action<string> тип не перевозит
                SendLogMessage(OsLocalization.ConvertToLocString("Eng:Empty or whitespace line in tick file. The line is rejected_Ru:Пустая или пробельная строка в тиковом файле. Строка отклонена_")
                    + " " + FileAddress + ":" + _tickLineNo);
            }
        }

        #endregion

        #region MarketDepth

        public event Action<MarketDepth> NewMarketDepthEvent;

        public MarketDepth LastMarketDepth;

        private long _lastMilliseconds = 0;

        private bool _isFirstFrame = true;

        private int _pendingStreamType = -1;

        private string CurrentStreamType;

        private DateTime LastDateTime = DateTime.MinValue;

        private DateTime _currentFileDate = DateTime.MinValue;

        private void CheckMarketDepth(DateTime now)
        {
            if (now > TimeEnd)
            {
                OffStreamMarketDepth();

                return;
            }
            else if (now < TimeStart)
            {
                OffStreamMarketDepth();

                return;
            }

            if (_currentFileDate != DateTime.MinValue && _currentFileDate.Date > now.Date)
            {
                return;
            }

            if (LastDateTime == DateTime.MinValue || LastDateTime.Date != now.Date)
            {
                OffStreamMarketDepth();

                if (FileAddresses.Count == 0) return;

                string marketDepthFile = FindFileForDate(now);

                if (marketDepthFile == null) return;

                if (CurrentStreamType == "Quotes")
                {
                    LastMarketDepth = null;

                    CreateMarketDepthStreams(marketDepthFile);
                    ReadFirstFrameMarketDepth(now);
                }
                else if (CurrentStreamType == "Deals")
                {
                    LastTrade = null;

                    CreateMarketDepthStreams(marketDepthFile);
                    ReadFirstFrameTick(now);
                }
                else if (CurrentStreamType == "Both")
                {
                    LastMarketDepth = null;
                    LastTrade = null;

                    CreateMarketDepthStreams(marketDepthFile);
                    ReadFirstFrameBoth(now);
                }
                else return;
            }
            else
            {
                if (CurrentStreamType == "Quotes")
                {
                    ReadQuotesFile(now);
                }
                else if (CurrentStreamType == "Deals")
                {
                    ReadDealsFile(now);
                }
                else if (CurrentStreamType == "Both")
                {
                    ReadBothFile(now);
                }
                else return;
            }
        }

        private string FindFileForDate(DateTime targetDate)
        {
            for (int i = 0; i < FileAddresses.Count; i++)
            {
                string file = FileAddresses[i];
                string[] parts = file.Split('.');

                if (parts.Length < 3) continue;

                string dateString = parts[parts.Length - 3];
                string currentFileType = parts[parts.Length - 2];

                if (currentFileType == "Quotes")
                {
                    CurrentStreamType = "Quotes";
                }
                else if (currentFileType == "Deals")
                {
                    CurrentStreamType = "Deals";
                }
                else if (currentFileType == "Both")
                {
                    CurrentStreamType = "Both";
                }
                else continue;

                if (DateTime.TryParseExact(dateString, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime fileDate))
                {
                    if (fileDate == targetDate.Date)
                    {
                        _currentFileDate = fileDate.Date;
                        return file;
                    }
                }
            }

            int targetIndex = -1;
            for (int i = 0; i < FileAddresses.Count; i++)
            {
                string file = FileAddresses[i];
                string[] parts = file.Split('.');

                if (parts.Length < 3) continue;

                string dateString = parts[parts.Length - 3];
                string currentFileType = parts[parts.Length - 2];

                if (currentFileType == "Quotes")
                {
                    CurrentStreamType = "Quotes";
                }
                else if (currentFileType == "Deals")
                {
                    CurrentStreamType = "Deals";
                }
                else if (currentFileType == "Both")
                {
                    CurrentStreamType = "Both";
                }
                else continue;

                if (DateTime.TryParseExact(dateString, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime fileDate))
                {
                    if (targetIndex == i)
                    {
                        _currentFileDate = fileDate.Date;
                        break;
                    }

                    if (fileDate == LastDateTime.Date)
                    {
                        targetIndex = i + 1;
                    }
                }
            }

            return null;
        }

        private void CreateMarketDepthStreams(string filePath)
        {
            OffStreamMarketDepth();
            InitializeStream(filePath, out _streamMarketDepth, out _binaryReaderMarketDepth);

            if (_dealsStream == null)
            {
                _dealsStream = new DealsStream();
            }
        }

        private void InitializeStream(string filePath, out Stream dataStream, out DataBinaryReader reader)
        {
            dataStream = null;
            reader = null;

            byte[] prefix = Encoding.UTF8.GetBytes("QScalp History Data");
            FileStream fs = File.OpenRead(filePath);
            dataStream = GetDataStream(fs, prefix);

            if (dataStream != null)
            {
                reader = new DataBinaryReader(dataStream);
            }
        }

        private void ReadFirstFrameTick(DateTime now)
        {
            if (!ReadStreamHeader(_binaryReaderMarketDepth, ref _lastMilliseconds)) return;

            int streamCount = _binaryReaderMarketDepth.ReadByte();
            if (streamCount != 1) return;

            StreamType streamType = (StreamType)_binaryReaderMarketDepth.ReadByte();
            if (streamType != StreamType.Deals) return;
            string securityName = _binaryReaderMarketDepth.ReadString();

            LastTradeSeries = new List<Trade>();

            ReadDealsFile(now);
        }

        private void ReadFirstFrameMarketDepth(DateTime now)
        {
            if (!ReadStreamHeader(_binaryReaderMarketDepth, ref _lastMilliseconds)) return;

            int streamCount = _binaryReaderMarketDepth.ReadByte();
            if (streamCount != 1) return;

            StreamType streamType = (StreamType)_binaryReaderMarketDepth.ReadByte();
            if (streamType != StreamType.Quotes) return;
            string securityName = _binaryReaderMarketDepth.ReadString();

            LastMarketDepth = new MarketDepth();

            ReadQuotesFile(now);
        }

        private void ReadFirstFrameBoth(DateTime now)
        {
            if (!ReadStreamHeader(_binaryReaderMarketDepth, ref _lastMilliseconds)) return;

            int streamCount = _binaryReaderMarketDepth.ReadByte();
            if (streamCount != 2) return;

            StreamType streamType0 = (StreamType)_binaryReaderMarketDepth.ReadByte();
            string securityName0 = streamType0 == StreamType.Messages ? null : _binaryReaderMarketDepth.ReadString();

            StreamType streamType1 = (StreamType)_binaryReaderMarketDepth.ReadByte();
            string securityName1 = streamType1 == StreamType.Messages ? null : _binaryReaderMarketDepth.ReadString();

            if (streamType0 != StreamType.Quotes || streamType1 != StreamType.Deals) return;

            LastMarketDepth = new MarketDepth();
            LastTrade = null;
            _pendingStreamType = -1;

            ReadBothFile(now);
        }

        private bool ReadStreamHeader(DataBinaryReader reader, ref long lastTimeStamp)
        {
            int version = reader.BaseStream.ReadByte();
            if (version != 4) return false;

            string appName = reader.ReadString();
            string comment = reader.ReadString();
            ParseVolumeStepFromComment(comment);

            DateTime time = new DateTime(reader.ReadInt64(), DateTimeKind.Utc);
            lastTimeStamp = TimeManager.GetTimeStampMillisecondsFromStartTime(time);

            return true;
        }

        private void ParseVolumeStepFromComment(string comment)
        {
            if (string.IsNullOrEmpty(comment))
            {
                if (Security.VolumeStep == 0) Security.VolumeStep = 1;
                return;
            }

            string[] volumeSplit = comment.Split(':');
            if (volumeSplit.Length == 2 && volumeSplit[0] == "VolumeStep")
            {
                string normalized = volumeSplit[1].Replace(',', '.');
                if (decimal.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal volumeStep))
                {
                    Security.VolumeStep = volumeStep;
                }
            }

            if (Security.VolumeStep == 0) Security.VolumeStep = 1;
        }

        private void ReadDealsFile(DateTime now)
        {
            try
            {
                List<Trade> lastTradesSeries = new List<Trade>();

                while (true)
                {
                    if (_dealsStream == null || _binaryReaderMarketDepth == null)
                    {
                        return;
                    }

                    Trade trade = new Trade();

                    if (_isFirstFrame && LastTrade != null && LastTrade.Time <= now)
                    {
                        lastTradesSeries.Add(LastTrade);
                    }
                    else if (LastTrade != null && LastTrade.Time > now)
                    {
                        return;
                    }
                    else if (LastTrade != null && LastTrade.Time == now)
                    {
                        lastTradesSeries.Add(LastTrade);
                        LastTradeSeries = lastTradesSeries;
                        NewTradesEvent(lastTradesSeries);
                        this.NeedToCheckOrders();

                        lastTradesSeries = new List<Trade>();
                    }

                    _lastMilliseconds = _binaryReaderMarketDepth.ReadGrowing(_lastMilliseconds);

                    trade = _dealsStream.Read(_binaryReaderMarketDepth, Security.PriceStep, Security.VolumeStep);
                    if (trade.Time == DateTime.MinValue)
                        trade.Time = TimeManager.GetDateTimeFromStartTimeMilliseconds(_lastMilliseconds);
                    trade.SecurityNameCode = Security.Name;
                    trade.IdInTester = ++_tradesId;

                    LastTrade = trade;
                    LastDateTime = trade.Time;
                    LastTradeTime = trade.Time;

                    if (_isFirstFrame)
                    {
                        if (trade.Time <= now)
                        {
                            continue;
                        }
                        else
                        {
                            if (NewTradesEvent != null && lastTradesSeries.Count > 0)
                            {
                                LastTradeSeries = lastTradesSeries;
                                NewTradesEvent(lastTradesSeries);
                                this.NeedToCheckOrders();

                                _isFirstFrame = false;
                            }

                            break;
                        }
                    }

                    if (trade.Time == now)
                    {
                        continue;
                    }
                }
            }
            catch (EndOfStreamException)
            {
                OffStreamMarketDepth();
            }
            catch (Exception)
            {
                return;
            }
        }

        private void ReadQuotesFile(DateTime now)
        {
            try
            {
                while (true)
                {
                    if (_dealsStream == null || _binaryReaderMarketDepth == null) return;

                    if (LastMarketDepth == null) return;

                    if (LastMarketDepth.Time > now)
                    {
                        return;
                    }
                    else if (LastMarketDepth.Time == now)
                    {
                        if (NewMarketDepthEvent != null)
                        {
                            NewMarketDepthEvent(LastMarketDepth);
                        }
                    }

                    _lastMilliseconds = _binaryReaderMarketDepth.ReadGrowing(_lastMilliseconds);
                    LastMarketDepth.Time = TimeManager.GetDateTimeFromStartTimeMilliseconds(_lastMilliseconds);
                    LastDateTime = LastMarketDepth.Time;

                    LastMarketDepth.SetMarketDepthFromBinaryFile(_binaryReaderMarketDepth, Security.PriceStep, Security.VolumeStep, _lastMilliseconds);
                    _lastMilliseconds = TimeManager.GetTimeStampMillisecondsFromStartTime(LastMarketDepth.Time);
                    LastMarketDepth.SecurityNameCode = Security.Name;

                    if (_isFirstFrame)
                    {
                        if (LastMarketDepth.Time < now)
                        {
                            if (NewMarketDepthEvent != null)
                            {
                                NewMarketDepthEvent(LastMarketDepth);
                            }

                            _isFirstFrame = false;

                            continue;
                        }
                    }

                    if (LastMarketDepth.Time != now)
                    {
                        return;
                    }

                    if (NewMarketDepthEvent != null)
                    {
                        NewMarketDepthEvent(LastMarketDepth);

                        this.NeedToCheckOrders();
                    }
                }
            }
            catch (EndOfStreamException)
            {
                OffStreamMarketDepth();
            }
            catch (Exception)
            {
                return;
            }
        }

        private void ReadBothFile(DateTime now)
        {
            try
            {
                while (true)
                {
                    if (_dealsStream == null || _binaryReaderMarketDepth == null) return;

                    if (_pendingStreamType == 0)
                    {
                        if (LastMarketDepth == null) return;

                        if (LastMarketDepth.Time > now) return;

                        if (NewMarketDepthEvent != null)
                        {
                            NewMarketDepthEvent(LastMarketDepth);
                            this.NeedToCheckOrders();
                        }
                    }
                    else if (_pendingStreamType == 1)
                    {
                        if (LastTrade == null) return;

                        if (LastTrade.Time > now) return;

                        LastTradeSeries = new List<Trade> { LastTrade };

                        if (NewTradesEvent != null)
                        {
                            NewTradesEvent(LastTradeSeries);
                            this.NeedToCheckOrders();
                        }
                    }

                    _pendingStreamType = -1;

                    _lastMilliseconds = _binaryReaderMarketDepth.ReadGrowing(_lastMilliseconds);
                    byte streamIndex = _binaryReaderMarketDepth.ReadByte();

                    if (streamIndex == 0)
                    {
                        LastMarketDepth.Time = TimeManager.GetDateTimeFromStartTimeMilliseconds(_lastMilliseconds);
                        LastDateTime = LastMarketDepth.Time;

                        LastMarketDepth.SetMarketDepthFromBinaryFile(_binaryReaderMarketDepth, Security.PriceStep, Security.VolumeStep, _lastMilliseconds);

                        LastMarketDepth.SecurityNameCode = Security.Name;

                        _pendingStreamType = 0;
                    }
                    else
                    {
                        Trade trade = _dealsStream.Read(_binaryReaderMarketDepth, Security.PriceStep, Security.VolumeStep);

                        if (trade.Time == DateTime.MinValue)
                        {
                            trade.Time = TimeManager.GetDateTimeFromStartTimeMilliseconds(_lastMilliseconds);
                        }

                        trade.SecurityNameCode = Security.Name;
                        trade.IdInTester = ++_tradesId;

                        LastTrade = trade;
                        LastDateTime = trade.Time;
                        LastTradeTime = trade.Time;

                        _pendingStreamType = 1;
                    }
                }
            }
            catch (EndOfStreamException)
            {
                OffStreamMarketDepth();
            }
            catch (Exception)
            {
                return;
            }
        }

        private void OffStreamMarketDepth()
        {
            if (_streamMarketDepth != null)
            {
                _streamMarketDepth.Dispose();
                _streamMarketDepth = null;
            }

            if (_binaryReaderMarketDepth != null)
            {
                _binaryReaderMarketDepth.Dispose();
                _binaryReaderMarketDepth = null;
            }

            if (_dealsStream != null)
            {
                _dealsStream = null;
            }
        }

        public Stream GetDataStream(FileStream fs, byte[] prefix)
        {
            byte[] buffer = new byte[prefix.Length];

            if (CheckPrefix(fs, buffer, prefix))
                return fs;

            Stream stream = null;

            try
            {
                fs.Position = 0;
                stream = new GZipStream(fs, CompressionMode.Decompress, true);

                if (CheckPrefix(stream, buffer, prefix))
                    return stream;
            }
            catch { }

            if (stream != null)
            {
                stream.Dispose();
                stream = null;
            }

            try
            {
                fs.Position = 0;
                stream = new DeflateStream(fs, CompressionMode.Decompress, true);

                if (CheckPrefix(stream, buffer, prefix))
                    return stream;
            }
            catch { }

            if (stream != null)
            {
                stream.Dispose();
                stream = null;
            }

            return null;
        }

        private bool CheckPrefix(Stream stream, byte[] buffer, byte[] prefix)
        {
            if (stream.Read(buffer, 0, buffer.Length) != prefix.Length)
                return false;

            for (int i = 0; i < buffer.Length; i++)
                if (buffer[i] != prefix[i])
                    return false;

            return true;
        }

        #endregion

        #region Fields

        public string FileAddress;

        public Security Security;

        public List<string> FileAddresses = new List<string>();

        public DateTime TimeStart;

        public DateTime TimeEnd;

        public SecurityTesterDataType DataType;

        public TimeSpan TimeFrameSpan;

        public TimeFrame TimeFrame
        {
            get { return _timeFrame; }
            set
            {
                if (value == _timeFrame)
                {
                    return;
                }
                _timeFrame = value;

                if (value == TimeFrame.Sec1)
                {
                    TimeFrameSpan = new TimeSpan(0, 0, 0, 1);
                }
                else if (value == TimeFrame.Sec2)
                {
                    TimeFrameSpan = new TimeSpan(0, 0, 0, 2);
                }
                else if (value == TimeFrame.Sec5)
                {
                    TimeFrameSpan = new TimeSpan(0, 0, 0, 5);
                }
                else if (value == TimeFrame.Sec10)
                {
                    TimeFrameSpan = new TimeSpan(0, 0, 0, 10);
                }
                else if (value == TimeFrame.Sec15)
                {
                    TimeFrameSpan = new TimeSpan(0, 0, 0, 15);
                }
                else if (value == TimeFrame.Sec20)
                {
                    TimeFrameSpan = new TimeSpan(0, 0, 0, 20);
                }
                else if (value == TimeFrame.Sec30)
                {
                    TimeFrameSpan = new TimeSpan(0, 0, 0, 30);
                }
                else if (value == TimeFrame.Min1)
                {
                    TimeFrameSpan = new TimeSpan(0, 0, 1, 0);
                }
                else if (value == TimeFrame.Min2)
                {
                    TimeFrameSpan = new TimeSpan(0, 0, 2, 0);
                }
                else if (value == TimeFrame.Min3)
                {
                    TimeFrameSpan = new TimeSpan(0, 0, 3, 0);
                }
                else if (value == TimeFrame.Min5)
                {
                    TimeFrameSpan = new TimeSpan(0, 0, 5, 0);
                }
                else if (value == TimeFrame.Min10)
                {
                    TimeFrameSpan = new TimeSpan(0, 0, 10, 0);
                }
                else if (value == TimeFrame.Min15)
                {
                    TimeFrameSpan = new TimeSpan(0, 0, 15, 0);
                }
                else if (value == TimeFrame.Min20)
                {
                    TimeFrameSpan = new TimeSpan(0, 0, 20, 0);
                }
                else if (value == TimeFrame.Min30)
                {
                    TimeFrameSpan = new TimeSpan(0, 0, 30, 0);
                }
                else if (value == TimeFrame.Min45)
                {
                    TimeFrameSpan = new TimeSpan(0, 0, 45, 0);
                }
                else if (value == TimeFrame.Hour1)
                {
                    TimeFrameSpan = new TimeSpan(0, 1, 0, 0);
                }
                else if (value == TimeFrame.Hour2)
                {
                    TimeFrameSpan = new TimeSpan(0, 2, 0, 0);
                }
                else if (value == TimeFrame.Hour4)
                {
                    TimeFrameSpan = new TimeSpan(0, 4, 0, 0);
                }
                else if (value == TimeFrame.Day)
                {
                    TimeFrameSpan = new TimeSpan(0, 24, 0, 0);
                }
            }
        }

        TimeFrame _timeFrame;

        #endregion

        #region Data upload management

        public bool IsActive;

        private StreamReader _reader;

        // The candle file reached EOF while the test period was still running.
        // The flag lets LoadNextData stop the run as finished
        public bool DataExhausted;

        private void MarkDataExhausted()
        {
            if (DataExhausted)
            {
                return;
            }

            DataExhausted = true;

            SendLogMessage(OsLocalization.ConvertToLocString(
                "Eng:The data file is exhausted for_Ru:Данные файла исчерпаны для_") + Security.Name);
        }

        private DealsStream _dealsStream;

        private DataBinaryReader _binaryReaderMarketDepth;

        private Stream _streamMarketDepth;

        public void Clear()
        {
            try
            {
                OffStreamMarketDepth();

                _reader = new StreamReader(FileAddress);
                _dealsStream = null;
                LastDateTime = DateTime.MinValue;
                LastCandle = null;
                DataExhausted = false;
                CurrentStreamType = "";
                _currentFileDate = DateTime.MinValue;
                LastTrade = null;
                LastMarketDepth = null;
                _isFirstFrame = true;
                _pendingStreamType = -1;
                _tradesId = 0;
                // Счётчики отклонённых строк сбрасываются только здесь,
                // Start()/RestartServer их не трогают
                _tickLineNo = 0;
                _rejectedBlankLines = 0;
                _rejectedBlankLinesFromOpen = 0;
            }
            catch (Exception errror)
            {
                SendLogMessage(errror.ToString());
            }
        }

        public void Load(DateTime now)
        {
            if (IsActive == false)
            {
                return;
            }
            if (DataType == SecurityTesterDataType.Tick)
            {
                CheckTrades(now);
            }
            else if (DataType == SecurityTesterDataType.Candle)
            {
                CheckCandles(now);
            }
            else if (DataType == SecurityTesterDataType.MarketDepth)
            {
                CheckMarketDepth(now);
            }
        }

        #endregion

        #region Log

        private void SendLogMessage(string message)
        {
            try
            {
                LogMessageEvent?.Invoke(message);
            }
            catch (Exception error)
            {
                ReportLogSubscriberFailure(error);
            }
        }

        // One notice per instance: the channel must not flood while a subscriber keeps throwing.
        private bool _logSubscriberFailureReported;

        private void ReportLogSubscriberFailure(Exception error)
        {
            if (_logSubscriberFailureReported)
            {
                return;
            }
            _logSubscriberFailureReported = true;
            string notice = OsLocalization.ConvertToLocString("Eng:A log message subscriber failed_Ru:Подписчик сообщений журнала завершился ошибкой_")
                + " " + error.GetType().Name + " " + error.Message;
            try
            {
                ServerMaster.SendNewLogMessage(notice, LogMessageType.Error);
            }
            catch (Exception channelError)
            {
                // Trace is the dead-channel sink. The notice already carries the root cause.
                System.Diagnostics.Trace.WriteLine(notice + " " + channelError.GetType().Name);
            }
        }

        public event Action<string> LogMessageEvent;

        #endregion

    }

    /// <summary>
	/// Data storage type
    /// </summary>
    public enum TesterSourceDataType
    {
        Set,

        Folder
    }

    /// <summary>
	/// Current operation mode of the tester
    /// </summary>
    public enum TesterRegime
    {
        NotActive,

        Pause,

        Play,

        PlusOne,
    }

    /// <summary>
	/// Type of data translation from the tester
    /// </summary>
    public enum TesterDataType
    {
        Candle,

        TickAllCandleState,

        TickOnlyReadyCandle,

        MarketDepthAllCandleState,

        MarketDepthOnlyReadyCandle,

        Unknown
    }

    /// <summary>
	/// Type of data stored
    /// </summary>
    public enum SecurityTesterDataType
    {
        Candle,

        Tick,

        MarketDepth
    }

    /// <summary>
	/// Time step in the synchronizer
    /// </summary>
    public enum TimeAddInTestType
    {
        FiveMinute,

        Minute,

        Second,

        Millisecond
    }

    /// <summary>
	/// type of limit order execution
    /// </summary>
    public enum OrderExecutionType
    {
        Touch,

        Intersection,

        FiftyFifty
    }

    /// <summary>
    /// Clearing for limit orders
    /// </summary>
    public class OrderClearing
    {
        public DateTime Time;

        public bool IsOn;

        public string GetSaveString()
        {
            string result = "";

            result += Time.ToString(CultureInfo.InvariantCulture) + "$";
            result += IsOn;

            return result;
        }

        public void SetFromString(string str)
        {
            string[] strings = str.Split('$');

            Time = Convert.ToDateTime(strings[0], CultureInfo.InvariantCulture);
            IsOn = Convert.ToBoolean(strings[1]);
        }
    }

    /// <summary>
    /// Period with NO new positions and NO new open orders in tester
    /// </summary>
    public class NonTradePeriod
    {
        public DateTime DateStart;

        public DateTime DateEnd;

        public bool IsOn;

        public string GetSaveString()
        {
            string result = "";

            result += DateStart.ToString(CultureInfo.InvariantCulture) + "$";
            result += DateEnd.ToString(CultureInfo.InvariantCulture) + "$";
            result += IsOn;

            return result;
        }

        public void SetFromString(string str)
        {
            string[] strings = str.Split('$');

            DateStart = Convert.ToDateTime(strings[0], CultureInfo.InvariantCulture);
            DateEnd = Convert.ToDateTime(strings[1], CultureInfo.InvariantCulture);
            IsOn = Convert.ToBoolean(strings[2]);
        }
    }

    internal class PendingDividendPayment
    {
        public string Ticker;
        public string BotName;
        public DateTime RegistryCloseDate;
        public DateTime PositionCreateDate;
        public DateTime ExpectedPaymentDate;
        public decimal Volume;
        public decimal Sum;
        public WikiDividendRecord DividendRecord;
    }

}