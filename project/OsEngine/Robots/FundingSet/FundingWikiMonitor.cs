/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

using System;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Windows.Forms.Integration;
using OsEngine.Entity;
using OsEngine.Language;
using OsEngine.Logging;
using OsEngine.Market;
using OsEngine.Market.FundingLayer;
using OsEngine.OsTrader.Panels;
using OsEngine.OsTrader.Panels.Attributes;
using OsEngine.OsTrader.Panels.Tab;
using OsEngine.Wiki;

namespace OsEngine.Robots.FundingSet
{
    [Bot("FundingWikiMonitor")]
    public class FundingWikiMonitor : BotPanel
    {
        private BotTabScreener _screenerTab;
        private StrategyParameterString _regime;
        private StrategyParameterInt _historyLength;
        private StrategyParameterString _fundingExchange;
        private StrategyParameterInt _historyDownloadDays;
        private StrategyParameterButton _downloadFundingHistory;
        private StrategyParameterString _autoUpdate;
        private StrategyParameterInt _autoUpdateInterval;
        private readonly FundingSecurityResolver _resolver = new FundingSecurityResolver();
        private WindowsFormsHost _hostTable;
        private DataGridView _tableDataGrid;
        private DateTime _lastTimeUpdateTable = DateTime.MinValue;
        private object _fundingRowsLocker = new object();
        private Dictionary<string, FundingWikiRowData> _fundingRows = new Dictionary<string, FundingWikiRowData>();
        private bool _autoUpdateInitialized;
        private DateTime _lastAutoUpdateSyncUtc = DateTime.MinValue;

        private class FundingWikiRowData
        {
            public string Key;

            public string SecurityName;

            public string SecurityClass;

            public string Exchange;

            public string PreviousFundingTime;

            public string NextFundingTime;

            public int? IntervalMinutes;

            public string CurrentFunding;

            public string LastFunding;

            public string AverageFunding;

            public int HistoryCount;
        }

        public FundingWikiMonitor(string name, StartProgram startProgram) : base(name, startProgram)
        {
            TabCreate(BotTabType.Screener);
            _screenerTab = TabsScreener[0];
            _screenerTab.CandleFinishedEvent += _screenerTab_CandleFinishedEvent;

            _regime = CreateParameter("Regime", "Off", new[] { "Off", "On" }, "Base");
            _fundingExchange = CreateParameter("Funding exchange", "Auto", new[] { "Auto", "MOEX", "Bybit", "Binance" }, "Funding");
            _historyLength = CreateParameter("History length", 30, 1, 500, 1, "Funding");
            _historyDownloadDays = CreateParameter("History download days", 10, 1, 3650, 1, "Funding");
            _downloadFundingHistory = CreateParameterButton("Download funding history", "Funding");
            _downloadFundingHistory.UserClickOnButtonEvent += _downloadFundingHistory_UserClickOnButtonEvent;

            _autoUpdate = CreateParameter("Auto update", "Off", new[] { "Off", "On" }, "Funding");
            _autoUpdateInterval = CreateParameter("Auto update interval min", 60, 1, 1440, 1, "Funding");

            ParamGuiSettings.Title = "Funding Wiki Monitor";
            ParamGuiSettings.Height = 800;
            ParamGuiSettings.Width = 1200;

            if (startProgram != StartProgram.IsOsOptimizer)
            {
                CustomTabToParametersUi customTab = ParamGuiSettings.CreateCustomTab(" Monitor ");
                CreateTable();
                customTab.AddChildren(_hostTable);
                Themes.ThemeManager.ThemeChangedEvent += FundingWikiMonitor_ThemeChangedEvent;
            }

            ParametrsChangeByUser += FundingWikiMonitor_ParametrsChangeByUser;
            DeleteEvent += FundingWikiMonitor_DeleteEvent;

            Description = OsLocalization.ConvertToLocString(
                "Eng:Read-only monitor of the local funding Wiki. Shows current and settled rates, funding times and history._" +
                "Ru:Монитор локальной Wiki фандинга без торговли. Показывает текущие и итоговые ставки, время фандинга и историю._");
        }

        #region Funding data

        private void FundingWikiMonitor_ParametrsChangeByUser()
        {
            _autoUpdateInitialized = true;
            _lastAutoUpdateSyncUtc = DateTime.UtcNow;
            ApplyAutoUpdate();
        }

        private void _downloadFundingHistory_UserClickOnButtonEvent()
        {
            try
            {
                bool started = StartHistoryDownload();

                if (started)
                {
                    SendNewLogMessage("Funding history download started", LogMessageType.System);
                }
                else if (FundingUpdateMaster.IsRunning)
                {
                    SendNewLogMessage("Funding history download is already active", LogMessageType.System);
                }
                else if (_screenerTab.Tabs == null || _screenerTab.Tabs.Count == 0)
                {
                    SendNewLogMessage("Funding history download was not started: no securities are selected", LogMessageType.Error);
                }
                else
                {
                    SendNewLogMessage("Funding history download was not started: no supported securities were resolved. Check Funding exchange and the selected security classes.", LogMessageType.Error);
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private bool StartHistoryDownload()
        {
            if (StartProgram == StartProgram.IsOsOptimizer)
            {
                return false;
            }

            try
            {
                if (_screenerTab.Tabs == null || _screenerTab.Tabs.Count == 0 || _historyDownloadDays.ValueInt < 1)
                {
                    return false;
                }

                DateTime to = DateTime.UtcNow;
                DateTime from = to.AddDays(-_historyDownloadDays.ValueInt);
                List<FundingUpdateRequest> requests = new List<FundingUpdateRequest>();
                HashSet<string> processed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                for (int i = 0; i < _screenerTab.Tabs.Count; i++)
                {
                    BotTabSimple tab = _screenerTab.Tabs[i];

                    if (tab == null || tab.Security == null)
                    {
                        continue;
                    }

                    string securityName = FundingSecurityResolver.NormalizeSecurityName(tab.Security.Name);
                    FundingExchange exchange = ResolveExchange(tab, securityName);

                    if (exchange == FundingExchange.None || string.IsNullOrEmpty(securityName))
                    {
                        continue;
                    }

                    string key = exchange + "|" + securityName;

                    if (processed.Add(key) == false)
                    {
                        continue;
                    }

                    requests.Add(new FundingUpdateRequest
                    {
                        Exchange = exchange,
                        SecurityName = securityName,
                        SecurityClass = tab.Security.NameClass,
                        Mode = FundingUpdateMode.Range,
                        From = from,
                        To = to,
                        IncludeCurrent = StartProgram == StartProgram.IsOsTrader
                    });
                }

                if (requests.Count == 0)
                {
                    return false;
                }

                return FundingUpdateMaster.Start(requests);
            }
            catch (Exception error)
            {
                SendNewLogMessage("Funding robot history download error: " + error, LogMessageType.Error);
                return false;
            }
        }

        private void _screenerTab_CandleFinishedEvent(List<Candle> candles, BotTabSimple tab)
        {
            try
            {
                EnsureAutoUpdate();

                if (_regime.ValueString == "Off"
                    || StartProgram == StartProgram.IsOsOptimizer
                    || tab.Security == null)
                {
                    return;
                }

                UpdateFundingData(tab);
                TryUpdateTable();
            }
            catch (Exception error)
            {
                SendNewLogMessage("FundingWikiMonitor error: " + error, LogMessageType.Error);
            }
        }

        private void EnsureAutoUpdate()
        {
            if (_autoUpdateInitialized
                && (_fundingExchange.ValueString != "Auto"
                    || _autoUpdate.ValueString == "Off"
                    || _lastAutoUpdateSyncUtc.AddMinutes(1) > DateTime.UtcNow))
            {
                return;
            }

            _autoUpdateInitialized = true;
            _lastAutoUpdateSyncUtc = DateTime.UtcNow;
            ApplyAutoUpdate();
        }

        private void ApplyAutoUpdate()
        {
            if (StartProgram == StartProgram.IsOsOptimizer)
            {
                return;
            }

            try
            {
                bool enabled = _autoUpdate.ValueString == "On";
                List<FundingExchange> exchanges = enabled
                    ? GetAutoUpdateExchanges()
                    : new List<FundingExchange>();
                FundingAutoUpdateMaster.SetRobotConfigs(NameStrategyUniq, exchanges,
                    enabled, _autoUpdateInterval.ValueInt);
            }
            catch (Exception error)
            {
                SendNewLogMessage("Funding robot auto-update config error: " + error, LogMessageType.Error);
            }
        }

        private List<FundingExchange> GetAutoUpdateExchanges()
        {
            List<FundingExchange> exchanges = new List<FundingExchange>();
            FundingExchange configured = ParseExchange(_fundingExchange.ValueString);

            if (configured != FundingExchange.None)
            {
                exchanges.Add(configured);
                return exchanges;
            }

            if (_screenerTab.Tabs == null)
            {
                return exchanges;
            }

            for (int i = 0; i < _screenerTab.Tabs.Count; i++)
            {
                BotTabSimple tab = _screenerTab.Tabs[i];

                if (tab == null || tab.Security == null)
                {
                    continue;
                }

                string securityName = FundingSecurityResolver.NormalizeSecurityName(tab.Security.Name);
                FundingExchange exchange = ResolveExchange(tab, securityName);

                if (exchange != FundingExchange.None && exchanges.Contains(exchange) == false)
                {
                    exchanges.Add(exchange);
                }
            }

            return exchanges;
        }

        private void RemoveAutoUpdate()
        {
            try
            {
                FundingAutoUpdateMaster.RemoveRobotConfig(NameStrategyUniq);
            }
            catch (Exception error)
            {
                SendNewLogMessage("Funding robot auto-update cleanup error: " + error, LogMessageType.Error);
            }
        }

        private static FundingExchange ParseExchange(string exchangeName)
        {
            if (exchangeName == "MOEX")
            {
                return FundingExchange.Moex;
            }

            if (exchangeName == "Bybit")
            {
                return FundingExchange.Bybit;
            }

            if (exchangeName == "Binance")
            {
                return FundingExchange.Binance;
            }

            if (exchangeName == "Auto")
            {
                return FundingExchange.None;
            }

            throw new ArgumentException("Unknown funding exchange: " + exchangeName);
        }

        #endregion

        #region Monitor logic

        private void CreateTable()
        {
            try
            {
                if (MainWindow.GetDispatcher.CheckAccess() == false)
                {
                    MainWindow.GetDispatcher.Invoke(new Action(CreateTable));
                    return;
                }

                _hostTable = new WindowsFormsHost();
                _tableDataGrid = DataGridFactory.GetDataGridView(DataGridViewSelectionMode.FullRowSelect,
                    DataGridViewAutoSizeRowsMode.AllCellsExceptHeaders);
                _tableDataGrid.ScrollBars = ScrollBars.Both;
                _tableDataGrid.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
                _tableDataGrid.ColumnHeadersDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                _tableDataGrid.RowsDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;

                string[] columns =
                {
                    "Name", "Class", "Exchange", "Previous Funding Time", "Next Funding Time",
                    "Interval Min", "Current Funding, %", "Last Funding, %", "Average Funding, %", "History Count"
                };

                DataGridViewTextBoxCell template = new DataGridViewTextBoxCell();
                template.Style = _tableDataGrid.DefaultCellStyle;
                template.Style.WrapMode = DataGridViewTriState.True;

                for (int i = 0; i < columns.Length; i++)
                {
                    DataGridViewColumn column = new DataGridViewColumn();
                    column.CellTemplate = template;
                    column.HeaderText = columns[i];
                    column.ReadOnly = true;
                    column.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
                    _tableDataGrid.Columns.Add(column);
                }

                _tableDataGrid.DataError += _tableDataGrid_DataError;
                _hostTable.Child = _tableDataGrid;
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void FundingWikiMonitor_ThemeChangedEvent()
        {
            try
            {
                if (_tableDataGrid == null)
                {
                    return;
                }

                WindowsFormsHost host = _hostTable;

                if (host != null)
                {
                    System.Windows.Threading.Dispatcher dispatcher = host.Dispatcher;

                    if (dispatcher != null && dispatcher.CheckAccess() == false)
                    {
                        dispatcher.Invoke(new Action(FundingWikiMonitor_ThemeChangedEvent));
                        return;
                    }
                }
                else if (_tableDataGrid.InvokeRequired)
                {
                    _tableDataGrid.Invoke(new Action(FundingWikiMonitor_ThemeChangedEvent));
                    return;
                }

                DataGridFactory.ApplyTheme(_tableDataGrid);
                _tableDataGrid.RowsDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;

                for (int i = 0; i < _tableDataGrid.Rows.Count; i++)
                {
                    ApplyRowTheme(_tableDataGrid.Rows[i]);
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void UpdateFundingData(BotTabSimple tab)
        {
            string securityName = FundingSecurityResolver.NormalizeSecurityName(tab.Security.Name);
            FundingExchange exchange = ResolveExchange(tab, securityName);

            if (exchange == FundingExchange.None)
            {
                return;
            }

            string exchangeName = ExchangeName(exchange);
            DateTime asOfUtc = GetAsOfUtc(tab, exchange);
            WikiFundingTimes times = WikiMaster.GetFundingTimes(securityName, exchangeName, asOfUtc, StartProgram);
            WikiFundingHistory history = WikiMaster.GetFundingHistory(securityName, exchangeName,
                null, asOfUtc, _historyLength.ValueInt);
            WikiFundingAverage average = WikiMaster.GetFundingAverageRate(securityName, exchangeName,
                _historyLength.ValueInt, 1, asOfUtc);
            decimal? current = WikiMaster.GetCurrentFundingRatePercent(securityName, exchangeName, StartProgram);

            FundingWikiRowData data = new FundingWikiRowData();
            data.Key = exchangeName + "|" + securityName;
            data.SecurityName = securityName;
            data.SecurityClass = tab.Security.NameClass;
            data.Exchange = exchangeName;
            data.PreviousFundingTime = FormatTime(times?.PreviousFundingTimeUtc);
            data.NextFundingTime = FormatTime(times?.NextFundingTimeUtc);
            data.IntervalMinutes = times?.FundingIntervalMinutes;
            data.CurrentFunding = FormatFundingPercent(current);
            data.LastFunding = FormatFundingPercent(GetLastFundingPercent(history));
            data.AverageFunding = FormatFundingPercent(average != null && average.has_value
                ? average.average_rate_percent
                : (decimal?)null);
            data.HistoryCount = history?.events == null ? 0 : history.events.Count;

            lock (_fundingRowsLocker)
            {
                _fundingRows[data.Key] = data;
            }
        }

        private void TryUpdateTable()
        {
            try
            {
                if (_tableDataGrid == null)
                {
                    return;
                }

                WindowsFormsHost host = _hostTable;

                if (host != null)
                {
                    System.Windows.Threading.Dispatcher dispatcher = host.Dispatcher;

                    if (dispatcher != null && dispatcher.CheckAccess() == false)
                    {
                        dispatcher.Invoke(new Action(TryUpdateTable));
                        return;
                    }
                }
                else if (_tableDataGrid.InvokeRequired)
                {
                    _tableDataGrid.Invoke(new Action(TryUpdateTable));
                    return;
                }

                if (StartProgram == StartProgram.IsOsTrader
                    && _lastTimeUpdateTable != DateTime.MinValue
                    && _lastTimeUpdateTable.AddSeconds(1) > DateTime.Now)
                {
                    return;
                }

                _lastTimeUpdateTable = DateTime.Now;

                Dictionary<string, FundingWikiRowData> rows;

                lock (_fundingRowsLocker)
                {
                    rows = new Dictionary<string, FundingWikiRowData>(_fundingRows);
                }

                bool rebuild = _tableDataGrid.Rows.Count != rows.Count;

                if (rebuild == false)
                {
                    for (int i = 0; i < _tableDataGrid.Rows.Count; i++)
                    {
                        object key = _tableDataGrid.Rows[i].Tag;

                        if (key == null || rows.ContainsKey(key.ToString()) == false)
                        {
                            rebuild = true;
                            break;
                        }
                    }
                }

                if (rebuild)
                {
                    _tableDataGrid.Rows.Clear();

                    foreach (KeyValuePair<string, FundingWikiRowData> pair in rows)
                    {
                        int rowIndex = EnsureRow(pair.Key);
                        SetRowData(_tableDataGrid.Rows[rowIndex], pair.Value);
                    }

                    return;
                }

                for (int i = 0; i < _tableDataGrid.Rows.Count; i++)
                {
                    DataGridViewRow row = _tableDataGrid.Rows[i];
                    FundingWikiRowData data = rows[row.Tag.ToString()];
                    SetRowData(row, data);
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private static void SetRowData(DataGridViewRow row, FundingWikiRowData data)
        {
            row.Tag = data.Key;
            SetCell(row, 0, data.SecurityName);
            SetCell(row, 1, data.SecurityClass);
            SetCell(row, 2, data.Exchange);
            SetCell(row, 3, data.PreviousFundingTime);
            SetCell(row, 4, data.NextFundingTime);
            SetCell(row, 5, data.IntervalMinutes);
            SetCell(row, 6, data.CurrentFunding);
            SetCell(row, 7, data.LastFunding);
            SetCell(row, 8, data.AverageFunding);
            SetCell(row, 9, data.HistoryCount);
        }

        private int EnsureRow(string key)
        {
            for (int i = 0; i < _tableDataGrid.Rows.Count; i++)
            {
                if (_tableDataGrid.Rows[i].Tag != null
                    && _tableDataGrid.Rows[i].Tag.ToString() == key)
                {
                    return i;
                }
            }

            DataGridViewRow row = new DataGridViewRow();

            for (int i = 0; i < _tableDataGrid.Columns.Count; i++)
            {
                DataGridViewTextBoxCell cell = new DataGridViewTextBoxCell();
                row.Cells.Add(cell);
                cell.ReadOnly = true;
            }

            ApplyRowTheme(row);
            row.Tag = key;
            int index = _tableDataGrid.Rows.Add(row);
            _tableDataGrid.Rows[index].Cells[0].Value = key;
            return index;
        }

        private void ApplyRowTheme(DataGridViewRow row)
        {
            DataGridViewCellStyle style = _tableDataGrid.RowsDefaultCellStyle;
            row.DefaultCellStyle = (DataGridViewCellStyle)style.Clone();

            for (int i = 0; i < row.Cells.Count; i++)
            {
                row.Cells[i].Style = (DataGridViewCellStyle)style.Clone();
            }
        }

        #endregion

        #region Helpers

        private FundingExchange ResolveExchange(BotTabSimple tab, string securityName)
        {
            if (tab.Connector != null && tab.Connector.MyServer != null)
            {
                if (tab.Connector.MyServer is OsEngine.Market.Servers.Tester.TesterServer testerServer)
                {
                    _resolver.EnsureSetLoaded(testerServer.SourceDataType == OsEngine.Market.Servers.Tester.TesterSourceDataType.Set
                        ? testerServer.ActiveSet : null);
                }
                else if (tab.Connector.MyServer is OsEngine.Market.Servers.Optimizer.OptimizerServer optimizerServer)
                {
                    _resolver.EnsureSetLoaded(optimizerServer.SourceDataType == OsEngine.Market.Servers.Tester.TesterSourceDataType.Set
                        ? optimizerServer.ActiveSet : null);
                }
            }

            ServerType serverType = tab.Connector == null ? ServerType.None : tab.Connector.ServerType;
            return _resolver.ResolveExchange(tab.Security.NameClass, securityName, _fundingExchange.ValueString, serverType);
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

            return string.Empty;
        }

        private static DateTime GetAsOfUtc(BotTabSimple tab, FundingExchange exchange)
        {
            DateTime serverTime = tab.TimeServerCurrent;

            if (serverTime == DateTime.MinValue)
            {
                return DateTime.UtcNow;
            }

            string timeZoneId = exchange == FundingExchange.Moex ? "Russian Standard Time" : "UTC";

            try
            {
                TimeZoneInfo timeZone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
                return TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(serverTime, DateTimeKind.Unspecified), timeZone);
            }
            catch
            {
                return DateTime.SpecifyKind(serverTime, DateTimeKind.Utc);
            }
        }

        private static string FormatTime(DateTimeOffset? value)
        {
            if (value == null)
            {
                return string.Empty;
            }

            return value.Value.ToString("yyyy-MM-dd HH:mm:ss");
        }

        private static string FormatFundingPercent(decimal? value)
        {
            if (value == null)
            {
                return string.Empty;
            }

            decimal rounded = decimal.Round(value.Value, 6, MidpointRounding.AwayFromZero);

            if (rounded == 0m)
            {
                return "0";
            }

            return rounded.ToString("0.######");
        }

        private static decimal? GetLastFundingPercent(WikiFundingHistory history)
        {
            if (history == null || history.events == null)
            {
                return null;
            }

            for (int i = history.events.Count - 1; i >= 0; i--)
            {
                WikiFundingEvent fundingEvent = history.events[i];

                if (fundingEvent == null || fundingEvent.funding_rate == null || fundingEvent.rate_type == "Special")
                {
                    continue;
                }

                return fundingEvent.funding_rate.Value * 100m;
            }

            return null;
        }

        private static void SetCell(DataGridViewRow row, int index, object value)
        {
            object newValue = value ?? string.Empty;
            object oldValue = row.Cells[index].Value;

            if (oldValue == null || oldValue.ToString() != newValue.ToString())
            {
                row.Cells[index].Value = newValue;
            }
        }

        private void _tableDataGrid_DataError(object sender, DataGridViewDataErrorEventArgs e)
        {
            SendNewLogMessage(e.Exception == null ? e.ToString() : e.Exception.ToString(), LogMessageType.Error);
        }

        #endregion

        #region Cleanup

        private void FundingWikiMonitor_DeleteEvent()
        {
            try
            {
                RemoveAutoUpdate();
                Themes.ThemeManager.ThemeChangedEvent -= FundingWikiMonitor_ThemeChangedEvent;

                if (_screenerTab != null)
                {
                    _screenerTab.CandleFinishedEvent -= _screenerTab_CandleFinishedEvent;
                }

                lock (_fundingRowsLocker)
                {
                    _fundingRows.Clear();
                }

                if (_tableDataGrid != null)
                {
                    _tableDataGrid.DataError -= _tableDataGrid_DataError;
                    DataGridFactory.ClearLinks(_tableDataGrid);
                    _tableDataGrid.Rows.Clear();
                    _tableDataGrid.Columns.Clear();
                    _tableDataGrid.Dispose();
                    _tableDataGrid = null;
                }

                if (_hostTable != null)
                {
                    _hostTable.Child = null;
                    _hostTable.Dispose();
                    _hostTable = null;
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        #endregion
    }
}
