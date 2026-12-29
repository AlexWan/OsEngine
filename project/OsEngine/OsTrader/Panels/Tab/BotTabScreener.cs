/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms.Integration;
using OsEngine.Entity;
using OsEngine.IndicatorMarketDepth;
using OsEngine.Indicators;
using OsEngine.Logging;
using OsEngine.Market;
using System.Windows.Forms;
using System.Threading;
using OsEngine.Robots.Engines;
using OsEngine.Language;
using OsEngine.Alerts;
using OsEngine.Market.Connectors;
using OsEngine.Candles.Series;
using OsEngine.Candles;
using OsEngine.Market.Servers;
using OsEngine.Candles.Factory;
using OsEngine.OsTrader.Panels.Tab.Internal;
using System.Drawing;
using OsEngine.Market.Servers.Tester;
using System.Threading.Tasks;
using OsEngine.Journal;

namespace OsEngine.OsTrader.Panels.Tab
{
    public class BotTabScreener : IIBotTab
    {
        #region Static part

        /// <summary>
        /// Activate grid drawing
        /// </summary>
        private static void StaticThreadActivation()
        {
            lock (_staticThreadLocker)
            {
                if (_staticThread != null)
                {
                    return;
                }

                _staticThread = new Thread(StaticThreadArea);
                _staticThread.Start();
            }
        }

        /// <summary>
        /// Screener tabs
        /// </summary>
        private static List<BotTabScreener> _screeners = new List<BotTabScreener>();

        private static readonly object _screenersListLocker = new object();  // bug-0654: static field guards static state, monitor must be process-wide

        /// <summary>
        /// Add a new tracking tab
        /// </summary>
        /// <param name="tab">screener tab</param>
        private static void AddNewTabToWatch(BotTabScreener tab)
        {
            lock (_screenersListLocker)
            {
                _screeners.Add(tab);
            }
        }

        /// <summary>
        /// Remove a tab from being followed
        /// </summary>
        /// <param name="tab">screener tab</param>
        private static void RemoveTabFromWatch(BotTabScreener tab)
        {
            lock (_screenersListLocker)
            {
                for (int i = 0; i < _screeners.Count; i++)
                {
                    if (_screeners[i].TabName == tab.TabName)
                    {
                        _screeners.RemoveAt(i);
                        return;
                    }
                }
            }
        }

        /// <summary>
        /// Blocker of multi-threaded access to the activation of the rendering of screeners
        /// </summary>
        private static object _staticThreadLocker = new object();

        /// <summary>
        /// Thread rendering screeners
        /// </summary>
        private static Thread _staticThread;

        /// <summary>
        /// Place of work for the thread that draws screeners
        /// </summary>
        private static void StaticThreadArea()
        {
            Thread.Sleep(3000);

            while (true)
            {
                if (MainWindow.ProccesIsWorked == false)
                {
                    return;
                }

                Thread.Sleep(500);

                try
                {
                    for (int i = 0; _screeners != null &&
                        _screeners.Count != 0 &&
                        i < _screeners.Count; i++)
                    {
                        BotTabScreener curScreener = _screeners[i];

                        if (curScreener._host != null)
                        {
                            // snapshot: PaintLastBidAsk runs on the screener worker while
                            // MCP TryReLoadTabs may mutate Tabs from another thread
                            List<BotTabSimple> tabsSnapshot = new List<BotTabSimple>();
                            curScreener.CopyTabsInto(tabsSnapshot);

                            for (int i2 = 0; i2 < tabsSnapshot.Count; i2++)
                            {
                                if(_screeners[i].LastTimeClick.AddSeconds(2) > DateTime.Now)
                                {
                                    continue;
                                }
                                PaintLastBidAsk(tabsSnapshot[i2], _screeners[i].SecuritiesDataGrid);
                            }
                        }

                        if (curScreener.ServerType != ServerType.Optimizer)
                        {
                            _screeners[i].TryLoadTabs();
                            _screeners[i].TryReLoadTabs();
                        }
                    }
                }
                catch
                {
                    // ignore
                }

            }
        }

        private static int CountTradingPositionsForDisplay(List<Position> positions)
        {
            int count = 0;

            if (positions == null)
            {
                return count;
            }

            for (int i = 0; i < positions.Count; i++)
            {
                if (BotPanel.IsTradingPositionForDisplay(positions[i]))
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>
        /// Draw the last ask, bid, last and number of positions
        /// </summary>
        public static void PaintLastBidAsk(BotTabSimple tab, DataGridView securitiesDataGrid)
        {
            if (securitiesDataGrid.InvokeRequired)
            {
                securitiesDataGrid.Invoke(new Action<BotTabSimple, DataGridView>(PaintLastBidAsk), tab, securitiesDataGrid);
                return;
            }

            try
            {
                if (tab.Connector == null
                || tab.Connector.SecurityName == null)
                {
                    return;
                }
                for (int i = 0; i < securitiesDataGrid.Rows.Count; i++)
                {
                    DataGridViewRow row = securitiesDataGrid.Rows[i];

                    if (row.Cells == null
                        || row.Cells.Count == 0
                        || row.Cells.Count < 4
                        || row.Cells[2].Value == null)
                    {
                        continue;
                    }

                    string secName = row.Cells[2].Value.ToString();

                    if (tab.Connector.SecurityName != secName)
                    {
                        continue;
                    }

                    decimal ask = tab.PriceBestAsk;
                    decimal bid = tab.PriceBestBid;

                    bool isOn = tab.EventsIsOn;

                    decimal last = 0;

                    int posCurr = CountTradingPositionsForDisplay(tab.PositionsOpenAll);
                    int posTotal = CountTradingPositionsForDisplay(tab.PositionsAll);

                    if (tab.CandlesAll != null && tab.CandlesAll.Count != 0)
                    {
                        last = tab.CandlesAll[tab.CandlesAll.Count - 1].Close;
                    }

                    string lastInStr = last.ToString();

                    if (row.Cells[3].Value == null ||
                        row.Cells[3].Value.ToString() != lastInStr)
                    {
                        row.Cells[3].Value = lastInStr;
                    }

                    string bidInStr = bid.ToString();

                    if (row.Cells[4].Value == null ||
                        row.Cells[4].Value.ToString() != bidInStr)
                    {
                        row.Cells[4].Value = bidInStr;
                    }

                    string askInStr = ask.ToString();

                    if (row.Cells[5].Value == null ||
                        row.Cells[5].Value.ToString() != askInStr)
                    {
                        row.Cells[5].Value = askInStr;
                    }

                    string curPoses = posCurr.ToString() + "/" + posTotal.ToString();

                    if (row.Cells[6].Value == null
                        || row.Cells[6].Value.ToString() != curPoses)
                    {
                        if (posCurr > 0)
                        {
                            row.Cells[6].Style.ForeColor = Color.Green;
                        }
                        else
                        {
                            row.Cells[6].Style.ForeColor = row.Cells[5].Style.ForeColor;
                        }

                        row.Cells[6].Value = curPoses;
                    }

                    if (row.Cells[7].Value == null
                        || row.Cells[7].Value.ToString() != isOn.ToString()
                        || (row.Cells[7].Value.ToString() == false.ToString() &&
                        row.Cells[7].Style.BackColor != Color.Orange)
                        || (row.Cells[7].Value.ToString() == true.ToString() &&
                        row.Cells[7].Style.BackColor != row.Cells[5].Style.BackColor))
                    {
                        if (isOn == false)
                        {
                            row.Cells[7].Style.BackColor = Color.Orange;
                            row.Cells[7].Style.SelectionBackColor = Color.Orange;
                        }
                        else
                        {
                            row.Cells[7].Style.BackColor = row.Cells[5].Style.BackColor;
                            row.Cells[7].Style.SelectionBackColor = row.Cells[5].Style.SelectionBackColor;
                        }

                        row.Cells[7].Value = isOn;
                    }
                }
            }
            catch (Exception error)
            {
                tab.SetNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        #endregion

        #region Service

        /// <summary>
        /// Tab for portfolio securities
        /// </summary>
        /// <param name="name">uniq name</param>
        /// <param name="startProgram">start program</param>
        public BotTabScreener(string name, StartProgram startProgram)
        {
            TabName = name;
            _startProgram = startProgram;
            Tabs = new List<BotTabSimple>();

            LoadSettings();
            CreateSecuritiesGrid();

            StaticThreadActivation();

            LoadIndicators();
            ReloadIndicatorsOnTabs();

            LoadMarketDepthIndicators();
            ReloadMarketDepthIndicatorsOnTabs();

            if (startProgram != StartProgram.IsOsOptimizer)
            {
                AddNewTabToWatch(this);
            }

            this.TabDeletedEvent += BotTabScreener_DeleteEvent;

            if (startProgram == StartProgram.IsTester)
            {
                List<IServer> servers = ServerMaster.GetServers();

                if (servers != null &&
                    servers.Count > 0
                    && servers[0].ServerType == ServerType.Tester)
                {
                    ((TesterServer)servers[0]).TestingStartEvent += BotTabScreener_TestingStartEvent;
                    ((TesterServer)servers[0]).TestingEndEvent += BotTabScreener_TestingEndEvent;
                    ((TesterServer)servers[0]).EndNextMinuteWithCandlesEvent += BotTabScreener_EndNextMinuteWithCandlesEvent;
                    ServerType = ServerType.Tester;
                    ServerName = ServerType.Tester.ToString();
                }
                else if (servers != null &&
                    servers.Count > 0
                    && servers[0].ServerType == ServerType.Optimizer)
                {
                    ServerType = ServerType.Optimizer;
                    ServerName = ServerType.Optimizer.ToString();
                }
            }
            else if (startProgram == StartProgram.IsOsOptimizer)
            {
                ServerType = ServerType.Optimizer;
                ServerName = ServerType.Optimizer.ToString();
            }
        }

        /// <summary>
        /// source type
        /// </summary>
        public BotTabType TabType
        {
            get
            {
                return BotTabType.Screener;
            }
        }

        /// <summary>
        /// Tab delete event handler
        /// </summary>
        private void BotTabScreener_DeleteEvent()
        {
            RemoveTabFromWatch(this);
        }

        /// <summary>
        /// Program that created the robot
        /// </summary>
        public StartProgram StartProgram
        {
            get { return _startProgram; }
        }
        private StartProgram _startProgram;

        /// <summary>
        /// Storage location for all simple tabs owned by the screener
        /// </summary>
        public List<BotTabSimple> Tabs = new List<BotTabSimple>();

        /// <summary>
        /// Blocker of multi-threaded access to Tabs: the screener worker and MCP mutate it,
        /// external readers must take an atomic snapshot via CopyTabsInto
        /// </summary>
        private readonly object _tabsLocker = new object();

        /// <summary>
        /// Atomic snapshot of Tabs into destination (for readers outside the screener)
        /// </summary>
        public void CopyTabsInto(List<BotTabSimple> destination)
        {
            if (destination == null)
            {
                return;
            }

            lock (_tabsLocker)
            {
                destination.AddRange(Tabs);
            }
        }

        /// <summary>
        /// True when any sub-tab owns open, opening or partially open positions. Snapshot via CopyTabsInto: the screener worker mutates Tabs concurrently
        /// </summary>
        public bool HaveOpenPositions()
        {
            List<BotTabSimple> snapshot = new List<BotTabSimple>();
            CopyTabsInto(snapshot);

            for (int i = 0; i < snapshot.Count; i++)
            {
                List<Position> openPositions = snapshot[i].PositionsOpenAll;

                if (openPositions != null && openPositions.Count > 0)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Unique robot name
        /// </summary>
        public string TabName { get; set; }

        /// <summary>
        /// Tab number
        /// </summary>
        public int TabNum { get; set; }

        /// <summary>
        /// custom name robot
        /// пользовательское имя робота
        /// </summary>
        public string NameStrategy
        {
            get
            {
                if (TabName.Contains("tab"))
                {
                    return TabName.Remove(TabName.LastIndexOf("tab"), TabName.Length - TabName.LastIndexOf("tab"));
                }
                return "";
            }
        }

        /// <summary>
        /// unique server number. Service data for the optimizer
        /// </summary>
        public int ServerUid;

        /// <summary>
        /// Time of the last update of the candle
        /// </summary>
        public DateTime LastTimeCandleUpdate { get; set; }

        /// <summary>
        /// Clear
        /// </summary>
        public void Clear()
        {
            LastTimeCandleUpdate = DateTime.MinValue;

            for (int i = 0; Tabs != null && i < Tabs.Count; i++)
            {
                Tabs[i].Clear();
            }
        }

        /// <summary>
        /// Save settings to a file
        /// </summary>
        private void SaveTabs()
        {
            if (_isDeleted)
            {
                return;
            }

            try
            {
                using (StreamWriter writer = new StreamWriter(EnginePaths.Get(TabName + @"ScreenerTabSet.txt"), false))
                {
                    string save = "";
                    for (int i = 0; i < Tabs.Count; i++)
                    {
                        save += Tabs[i].TabName + "#";
                        Tabs[i].Connector.Save();
                        Tabs[i].TimeFrameBuilder.Save();
                        Tabs[i].ManualPositionSupport.Save();
                    }
                    writer.WriteLine(save);

                    writer.Close();
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private bool _tabIsLoad = false;

        /// <summary>
        /// Whether the submission of events to the top is enabled or not
        /// </summary>
        public bool EventsIsOn
        {
            get
            {
                return _eventsIsOn;
            }
            set
            {
                if (_eventsIsOn == value)
                {
                    return;
                }

                _eventsIsOn = value;

                try
                {
                    for (int i = 0; i < Tabs.Count; i++)
                    {
                        Tabs[i].EventsIsOn = value;
                    }
                }
                catch
                {
                    // ignore
                }

                SaveSettings();
            }
        }

        private bool _eventsIsOn = true;

        /// <summary>
        /// Load settings from file
        /// </summary>
        public void TryLoadTabs()
        {
            if (!ServerMaster.HasActiveServers())
            {
                if (ServerType != ServerType.None)  //AVP so that the server autostart function works
                {
                    ServerMaster.SetServerToAutoConnection(ServerType, ServerName); //AVP
                }
            }

            if (_tabIsLoad == true)
            {
                return;
            }
            _tabIsLoad = true;

            if (!File.Exists(EnginePaths.Get(TabName + @"ScreenerTabSet.txt")))
            {
                return;
            }
            try
            {
                using (StreamReader reader = new StreamReader(EnginePaths.Get(TabName + @"ScreenerTabSet.txt")))
                {
                    string[] save2 = reader.ReadLine().Split('#');
                    for (int i = 0; i < save2.Length - 1; i++)
                    {
                        BotTabSimple newTab = new BotTabSimple(save2[i], _startProgram);
                        newTab.Connector.SaveTradesInCandles = false;

                        // lock only the list mutation; Subscribe/Update/Paint/raise stay outside (W-2)
                        lock (_tabsLocker)
                        {
                            Tabs.Add(newTab);
                        }
                        SubscribeOnTab(newTab);
                        UpdateTabSettings(newTab);
                        PaintNewRow();

                        if (NewTabCreateEvent != null)
                        {
                            NewTabCreateEvent(newTab);
                        }

                        if (NewTabCreateWithScreenerEvent != null)
                        {
                            NewTabCreateWithScreenerEvent(newTab, this);
                        }

                        if (Tabs.Count == 1)
                        {
                            Tabs[0].IndicatorManuallyCreateEvent += BotTabScreener_IndicatorManuallyCreateEvent;
                            Tabs[0].IndicatorManuallyDeleteEvent += BotTabScreener_IndicatorManuallyDeleteEvent;
                            Tabs[0].IndicatorUpdateEvent += BotTabScreener_IndicatorUpdateEvent;
                        }
                    }

                    reader.Close();
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }

            if (NeedToReloadTabs == false)
            {
                List<ActivatedSecurity> activeSecurities = SecuritiesNames.FindAll(s => s.IsOn);

                if (Tabs.Count != activeSecurities.Count)
                {
                    NeedToReloadTabs = true;
                }
                else
                {
                    for (int i = 0; i < activeSecurities.Count; i++)
                    {
                        bool found = false;

                        for (int i2 = 0; i2 < Tabs.Count; i2++)
                        {
                            if (Tabs[i2].Connector.SecurityName == activeSecurities[i].SecurityName
                                && Tabs[i2].Connector.SecurityClass == activeSecurities[i].SecurityClass)
                            {
                                found = true;
                                break;
                            }
                        }

                        if (found == false)
                        {
                            NeedToReloadTabs = true;
                            break;
                        }
                    }
                }
            }

            ReloadIndicatorsOnTabs();
            ReloadMarketDepthIndicatorsOnTabs();
            SetJournalsInPosViewer();
        }

        /// <summary>
        /// Save settings
        /// </summary>
        public void SaveSettings()
        {
            if (_isDeleted)
            {
                return;
            }

            if (_isLoadingSettings)
            {
                // LoadSettings assigns CandleCreateMethodType, whose setter saves: that would rewrite the file it is
                // still reading, before the securities are read. On Windows the open reader blocks the write; on
                // Linux it does not, and every start wiped the securities list from the file.
                return;
            }

            try
            {
                using (StreamWriter writer = new StreamWriter(EnginePaths.Get(TabName + @"ScreenerSet.txt"), false))
                {
                    writer.WriteLine(PortfolioName);
                    writer.WriteLine(SecuritiesClass);
                    writer.WriteLine(TimeFrame);
                    writer.WriteLine(ServerType + "&" + ServerName);
                    writer.WriteLine(_emulatorIsOn);
                    writer.WriteLine(CandleMarketDataType + "&" + MarketDepthBuildMaxSpread  + "&" + MarketDepthBuildMaxSpreadIsOn);
                    writer.WriteLine(CandleCreateMethodType);
                    writer.WriteLine(CommissionType);
                    writer.WriteLine(CommissionValue);
                    writer.WriteLine(SaveTradesInCandles);
                    writer.WriteLine(_eventsIsOn);

                    writer.WriteLine(CandleSeriesRealization.GetType().Name);
                    writer.WriteLine(CandleSeriesRealization.GetSaveString());

                    for (int i = 0; i < SecuritiesNames.Count; i++)
                    {
                        writer.WriteLine(SecuritiesNames[i].GetSaveStr());
                    }

                    writer.Close();
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Load settings
        /// </summary>
        private bool _isLoadingSettings;

        private bool _isDeleted;

        public void LoadSettings()
        {
            if (!File.Exists(EnginePaths.Get(TabName + @"ScreenerSet.txt")))
            {
                _candleCreateMethodType = "Simple";
                CandleSeriesRealization = CandleFactory.CreateCandleSeriesRealization("Simple");
                CandleSeriesRealization.Init(_startProgram);
                return;
            }

            _isLoadingSettings = true;

            try
            {
                using (StreamReader reader = new StreamReader(EnginePaths.Get(TabName + @"ScreenerSet.txt")))
                {
                    PortfolioName = reader.ReadLine();
                    SecuritiesClass = reader.ReadLine();

                    Enum.TryParse(reader.ReadLine(), out TimeFrame);

                    string server = reader.ReadLine();

                    Enum.TryParse(server.Split('&')[0], out ServerType);

                    if (server.Split('&').Length > 1)
                    {
                        ServerName = server.Split('&')[1];
                    }
                    else
                    {
                        ServerName = ServerType.ToString();
                    }

                    _emulatorIsOn = Convert.ToBoolean(reader.ReadLine());

                    string[] candleMarketDataType = reader.ReadLine().Split('&');

                    Enum.TryParse(candleMarketDataType[0], out CandleMarketDataType);

                    if(candleMarketDataType.Length > 1)
                    {
                        MarketDepthBuildMaxSpread = candleMarketDataType[1].ToDecimal();
                        MarketDepthBuildMaxSpreadIsOn = Convert.ToBoolean(candleMarketDataType[2]);
                    }

                    CandleCreateMethodType = reader.ReadLine();

                    try
                    {
                        Enum.TryParse(reader.ReadLine(), out CommissionType);
                        CommissionValue = reader.ReadLine().ToDecimal();
                        SaveTradesInCandles = Convert.ToBoolean(reader.ReadLine());
                        _eventsIsOn = Convert.ToBoolean(reader.ReadLine());

                        string seriesName = reader.ReadLine();
                        // The save line is read unconditionally: left unread it shifts the securities lines.
                        string seriesSave = reader.ReadLine();
                        ACandlesSeriesRealization next = CandleFactory.CreateCandleSeriesRealization(seriesName);
                        if (next == null)
                        {
                            // Factory returns null for an unknown name. Null must not replace the line 7 realization.
                            SendNewLogMessage("ScreenerSet.txt line 12: candle series realization \"" + seriesName + "\" not found by the factory. Realization from line 7 is kept.", LogMessageType.Error);
                        }
                        else
                        {
                            CandleSeriesRealization = next;
                            CandleSeriesRealization.Init(_startProgram);
                            CandleSeriesRealization.SetSaveString(seriesSave);
                        }
                    }
                    catch (Exception error)
                    {
                        SendNewLogMessage(error.ToString(), LogMessageType.Error);
                    }

                    if (CandleSeriesRealization == null)
                    {
                        // A loaded tab must never hold a null realization. Same fallback as the outer catch.
                        _candleCreateMethodType = "Simple";
                        CandleSeriesRealization = CandleFactory.CreateCandleSeriesRealization("Simple");
                        CandleSeriesRealization.Init(_startProgram);
                    }



                    while (reader.EndOfStream == false)
                    {
                        string str = reader.ReadLine();

                        if (string.IsNullOrEmpty(str))
                        {
                            continue;
                        }
                        ActivatedSecurity sec = new ActivatedSecurity();
                        sec.SetFromStr(str);
                        SecuritiesNames.Add(sec);
                    }

                    reader.Close();
                }
            }
            catch (Exception error)
            {
                // Recovery runs before logging: a throwing log subscriber must not skip the fallback
                _candleCreateMethodType = "Simple";
                CandleSeriesRealization = CandleFactory.CreateCandleSeriesRealization("Simple");
                CandleSeriesRealization.Init(_startProgram);
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
            finally
            {
                _isLoadingSettings = false;
            }
        }

        //// <summary>
        /// Remove tab and all child structures
        /// </summary>
        public void Delete()
        {
            // A live position must not be orphaned by the tab teardown. Refuse the delete until positions are closed
            if (_startProgram == StartProgram.IsOsTrader
                && HaveOpenPositions())
            {
                SendNewLogMessage(OsLocalization.Trader.Label790, LogMessageType.Error);
                CustomMessageBoxUi uiBlocked = new CustomMessageBoxUi(OsLocalization.Trader.Label790);
                uiBlocked.Show();
                return;
            }

            // tab deleted; late saves must not recreate its settings files
            _isDeleted = true;

            if (_ui != null)
            {
                _ui.Close();
            }

            if(_chartEngines != null
                && _chartEngines.Count > 0)
            {
                BotPanel[] panelsToPaint = _chartEngines.ToArray();

                for (int i = 0; i < panelsToPaint.Length; i++)
                {
                    panelsToPaint[i].CloseGui();
                }
            }

            for (int i = 0; Tabs != null && i < Tabs.Count; i++)
            {
                Tabs[i].Clear();
                Tabs[i].Delete();
            }

            try
            {
                if (File.Exists(EnginePaths.Get(TabName + @"ScreenerSet.txt")))
                {
                    File.Delete(EnginePaths.Get(TabName + @"ScreenerSet.txt"));
                }

                if (File.Exists(EnginePaths.Get(TabName + @"ScreenerTabSet.txt")))
                {
                    File.Delete(EnginePaths.Get(TabName + @"ScreenerTabSet.txt"));
                }

                if (File.Exists(EnginePaths.Get(TabName + @"ScreenerIndicators.txt")))
                {
                    File.Delete(EnginePaths.Get(TabName + @"ScreenerIndicators.txt"));
                }

                if (File.Exists(EnginePaths.Get(TabName + @"ScreenerMarketDepthIndicators.txt")))
                {
                    File.Delete(EnginePaths.Get(TabName + @"ScreenerMarketDepthIndicators.txt"));
                }
            }
            catch (Exception error)
            {
                SafeLog(error);
            }

            if (_positionViewer != null)
            {
                _positionViewer.UserSelectActionEvent -= _globalController_UserSelectActionEvent;
                _positionViewer.UserClickOnPositionShowBotInTableEvent -= _globalPositionViewer_UserClickOnPositionShowBotInTableEvent;
                _positionViewer.Delete();
            }

            if (_startProgram == StartProgram.IsTester)
            {
                List<IServer> servers = ServerMaster.GetServers();

                if (servers != null &&
                    servers.Count > 0
                    && servers[0].ServerType == ServerType.Tester)
                {
                    ((TesterServer)servers[0]).TestingStartEvent -= BotTabScreener_TestingStartEvent;
                    ((TesterServer)servers[0]).TestingEndEvent -= BotTabScreener_TestingEndEvent;
                    ((TesterServer)servers[0]).EndNextMinuteWithCandlesEvent -= BotTabScreener_EndNextMinuteWithCandlesEvent;
                }
            }

            if(_journalUi.Count > 0)
            {
                JournalUi2[] journals = _journalUi.ToArray();

                for (int i = 0;i < journals.Length;i++)
                {
                    journals[i].Close();
                }
                _journalUi = null;
            }

            if (TabDeletedEvent != null)
            {
                TabDeletedEvent();
            }
        }

        /// <summary>
        /// Get journal
        /// </summary>
        public List<Journal.Journal> GetJournals()
        {
            try
            {
                List<Journal.Journal> journals = new List<Journal.Journal>();

                // Tabs is mutated by the screener worker under _tabsLocker: snapshot via CopyTabsInto (BUG-0359)
                List<BotTabSimple> tabs = new List<BotTabSimple>();
                CopyTabsInto(tabs);

                for (int i = 0; i < tabs.Count; i++)
                {
                    Journal.Journal journal = tabs[i].GetJournal();
                    // A tab deleted by the worker after the snapshot has no journal. A null in this list breaks every consumer that enumerates it
                    if (journal != null)
                    {
                        journals.Add(journal);
                    }
                }

                return journals;
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
                return null;
            }
        }

        /// <summary>
        /// Whether the connector is connected to download data
        /// </summary>
        public bool IsConnected
        {
            get
            {
                // Tabs is mutated by the screener worker under _tabsLocker: snapshot via CopyTabsInto (BUG-0359)
                List<BotTabSimple> tabs = new List<BotTabSimple>();
                CopyTabsInto(tabs);

                if (tabs.Count == 0)
                {
                    return false;
                }

                for (int i2 = 0; i2 < tabs.Count; i2++)
                {
                    if (tabs[i2] == null
                        || tabs[i2].IsConnected == false)
                    {
                        return false;
                    }
                }

                return true;
            }
        }

        private void BotTabScreener_TestingEndEvent()
        {
            if (TestOverEvent != null)
            {
                try
                {
                    TestOverEvent();
                }
                catch (Exception error)
                {
                    SendNewLogMessage(error.ToString(), LogMessageType.Error);
                }
            }
        }

        private void BotTabScreener_TestingStartEvent()
        {
            if (TestStartEvent != null)
            {
                try
                {
                    TestStartEvent();
                }
                catch (Exception error)
                {
                    SendNewLogMessage(error.ToString(), LogMessageType.Error);
                }
            }
        }

        /// <summary>
        /// testing finished
        /// </summary>
        public event Action TestOverEvent;

        /// <summary>
        /// testing started
        /// </summary>
        public event Action TestStartEvent;

        #endregion

        #region Working with tabs

        /// <summary>
        /// Trade portfolio name
        /// </summary>
        public string PortfolioName;

        /// <summary>
        /// Class of papers in the screener
        /// </summary>
        public string SecuritiesClass;

        /// <summary>
        /// Names of securities added to the connection
        /// </summary>
        public List<ActivatedSecurity> SecuritiesNames = new List<ActivatedSecurity>();

        /// <summary>
        /// Timeframe
        /// </summary>
        public TimeFrame TimeFrame = TimeFrame.Min1;

        /// <summary>
        /// Server type
        /// </summary>
        public ServerType ServerType;

        /// <summary>
        /// Server name in multi-connect regime
        /// </summary>
        public string ServerName;

        /// <summary>
        /// Is the emulator enabled
        /// </summary>
        public bool EmulatorIsOn
        {
            get
            {
                return _emulatorIsOn;
            }
            set
            {
                if (_emulatorIsOn == value)
                {
                    return;
                }

                for (int i = 0; Tabs != null && i < Tabs.Count; i++)
                {
                    try
                    {
                        Tabs[i].EmulatorIsOn = value;
                    }
                    catch
                    {
                        // ignore. Не все вкладки запустились
                    }
                }

                _emulatorIsOn = value;
                SaveSettings();
            }
        }
        private bool _emulatorIsOn;

        /// <summary>
        /// Data type for calculating candles in a series of candles
        /// </summary>
        public CandleMarketDataType CandleMarketDataType;

        /// <summary>
        /// Method for creating candles
        /// </summary>
        public string CandleCreateMethodType
        {
            get
            {
                // A name unset by loading is synced with the restored realization on first read.
                if (_candleCreateMethodType == null && CandleSeriesRealization != null)
                {
                    _candleCreateMethodType = CandleSeriesRealization.GetType().Name;
                }

                return _candleCreateMethodType;
            }
            set
            {
                string newType = value;

                if (newType == _candleCreateMethodType)
                {
                    return;
                }

                // Create before destroying: a null factory result keeps the old realization and name.
                ACandlesSeriesRealization next = CandleFactory.CreateCandleSeriesRealization(newType);

                if (next == null)
                {
                    return;
                }

                if (CandleSeriesRealization != null)
                {
                    CandleSeriesRealization.Delete();
                }

                _candleCreateMethodType = newType;
                CandleSeriesRealization = next;
                CandleSeriesRealization.Init(_startProgram);

                SaveSettings();

            }
        }
        private string _candleCreateMethodType;

        /// <summary>
        /// Commission type for positions
        /// </summary>
        public CommissionType CommissionType;

        /// <summary>
        /// Commission amount
        /// </summary>
        public decimal CommissionValue;

        /// <summary>
        /// Whether it is necessary to save trades inside the candle they belong to
        /// </summary>
        public bool SaveTradesInCandles;

        public bool MarketDepthBuildMaxSpreadIsOn;

        public decimal MarketDepthBuildMaxSpread = 0.5m;

        public ACandlesSeriesRealization CandleSeriesRealization;

        public bool IsLoadTabs = false;

        public bool NeedToReloadTabs = false;

        /// <summary>
        /// Reload tabs
        /// </summary>
        public void TryReLoadTabs()
        {
            // called from the screener worker thread and from MCP; without the lock both
            // run "create missing tabs" at once and TryCreateTab adds the same security twice.
            // NeedToReloadTabs is re-checked inside, so the second caller exits after the first finishes
            // The lock serializes data work only (BUG-0335). Synchronous UI marshalling under it
            // deadlocks with the UI thread entering this method (Closed-callback in OptimizerUi):
            // the holder waits for the dispatcher, the dispatcher thread waits for the lock.
            // The UI plan is collected under the lock and executed outside it, in finally:
            // an aborted reload must not leave the grid stale.
            // Delta-2 (S1 FAIL): the plan covers every UI site reachable from the locked body -
            // deleted-tab Clear (chart/grid/alerts painters), connector Delete (settings-dialog
            // Close), the connector settings re-apply (synchronous reconnect marshal) and the
            // indicator reload (chart paint). Nothing UI is called under the lock.
            List<CandleEngine> chartsToClose = new List<CandleEngine>();
            List<BotTabSimple> tabsToClear = new List<BotTabSimple>();
            List<BotTabSimple> tabsToUpdate = new List<BotTabSimple>();
            bool needRepaint = false;
            bool indicatorsReload = false;

            try
            {
                lock (_reloadTabsLocker)
                {
                    TryReLoadTabsLocked(chartsToClose, tabsToClear, tabsToUpdate, ref needRepaint, ref indicatorsReload);
                }
            }
            finally
            {
                for (int i = 0; i < chartsToClose.Count; i++)
                {
                    chartsToClose[i].CloseGui();
                }

                // Deleted tabs are wiped here, not under the lock: Clear marshals synchronously
                // to painted chart/grids/alerts UI. Delete() carries the connector settings-dialog
                // Close - still a cross-thread call as on the base, deferral only removes it from
                // under the lock, that behaviour is not redesigned. The deferred Delete should not
                // wipe a recreated connector's settings file in the same pass: a dead tab's cause
                // (security gone or switched off) is never re-created here (TryCreateTab checks IsOn).
                // A cross-pass re-add inside the finally window can clobber Engine\<name>ConnectorPrime.txt;
                // it is a cache and self-heals on restart.
                for (int i = 0; i < tabsToClear.Count; i++)
                {
                    try
                    {
                        tabsToClear[i].Clear();
                        tabsToClear[i].Delete();
                    }
                    catch (Exception error)
                    {
                        SendNewLogMessage(error.ToString(), LogMessageType.Error);
                        NeedToReloadTabs = true; // the base aborted the pass and retried on the next tick, parity
                    }
                }

                // A concurrent reload may already own newer settings here - harmless, the next
                // reload re-applies them; no "lost update" is promised.
                for (int i = 0; i < tabsToUpdate.Count; i++)
                {
                    try
                    {
                        UpdateTabSettings(tabsToUpdate[i]);
                    }
                    catch (Exception error)
                    {
                        SendNewLogMessage(error.ToString(), LogMessageType.Error);
                        NeedToReloadTabs = true; // parity with the base abort
                    }
                }

                if (indicatorsReload)
                {
                    try
                    {
                        ReloadIndicatorsOnTabs();
                    }
                    catch (Exception error)
                    {
                        SendNewLogMessage(error.ToString(), LogMessageType.Error);
                        NeedToReloadTabs = true; // parity with the base abort (R-1)
                    }
                }

                if (needRepaint)
                {
                    // Residual risk: the repaint reads Tabs outside the lock and may catch a
                    // parallel reload. RePaintSecuritiesGrid swallows the torn pass, and the grid
                    // is re-stamped only when a later delete/create sets needRepaint; an
                    // update-only reload leaves the torn view until then. The deferred repaint
                    // also replaces append-only PaintNewRow on create: Rows.Clear repaints the
                    // whole grid, so selection is lost and an in-place On/Off edit is cancelled
                    // (columns ReadOnly=false :2037+); scroll is restored but flickers. Race class predates fix.
                    RePaintSecuritiesGrid();
                }
            }
        }

        private object _reloadTabsLocker = new object();

        // живой скринер-воркер (:140-144) дёргает TryReLoadTabs каждые 500 мс: Error о пропуске — только при смене причины
        private string _lastSkipReason = null;

        /// <param name="chartsToClose">chart windows to close after the lock is released (BUG-0335)</param>
        /// <param name="tabsToClear">tabs deleted in this pass, wiped and removed outside the lock (BUG-0335)</param>
        /// <param name="tabsToUpdate">tabs whose connector settings are (re-)applied outside the lock (BUG-0335)</param>
        /// <param name="needRepaint">set when the securities grid must be redrawn after the lock</param>
        /// <param name="indicatorsReload">set when the per-tab indicator reload must run after the lock (BUG-0335)</param>
        private void TryReLoadTabsLocked(List<CandleEngine> chartsToClose, List<BotTabSimple> tabsToClear,
            List<BotTabSimple> tabsToUpdate, ref bool needRepaint, ref bool indicatorsReload)
        {
            try
            {
                if (NeedToReloadTabs == false)
                {
                    return;
                }

                if (_tabIsLoad == false)
                {
                    if (_lastSkipReason != "tab load not finished")
                    {
                        _lastSkipReason = "tab load not finished";
                        SendNewLogMessage("Screener tabs reload skipped: tab load not finished", LogMessageType.Error);
                    }
                    return;
                }

                if (TabsReadyToLoad() == false
                    && Tabs.Count == 0)
                {
                    string reason = SecuritiesNames.Count == 0 ? "no securities"
                        : String.IsNullOrEmpty(PortfolioName) ? "no portfolio name"
                        : "server type is None";
                    if (_lastSkipReason != reason)
                    {
                        _lastSkipReason = reason;
                        SendNewLogMessage($"Screener tabs reload skipped: {reason}", LogMessageType.Error);
                    }
                    return;
                }

                // прошли гейты: следующая остановка на гейте — снова новость
                _lastSkipReason = null;

                // 1 remove unwanted tabs

                bool deleteSomeTabs = false;

                bool deadTabsKeptWarned = false;

                // F3: the deferred close in the caller's finally raises ChartClosedEvent on the UI
                // thread OUTSIDE this lock and RemoveAt's _chartEngines (RemoveAt :1748), so the live list
                // can shrink mid-loop for the next lock holder. Index a local snapshot; the base
                // serialized the close under the lock. No UI calls from this loop.
                CandleEngine[] chartEnginesSnapshot = _chartEngines == null ? null : _chartEngines.ToArray();
              
                for (int i = 0; i < Tabs.Count; i++)
                {
                    // BUG-0335 delta-2: settings are not applied here (the base applied them, the call
                    // marshals a synchronous reconnect - the S1 site). The alive verdict is taken on
                    // prospective values (settingsWillSync), so keep/dead stays 1:1 with the base.
                    // A dead tab is not queued at all: the base re-applied settings to it only to
                    // destroy it a line later, that reconnect was pure busywork.
                    if (TabIsAlive(SecuritiesNames, TimeFrame, Tabs[i], true) == false)
                    {
                        // A dead security is kept while its positions are open: deleting the tab would orphan them. The next reload extracts the tab once the positions are closed
                        List<Position> deadTabOpenPositions = Tabs[i].PositionsOpenAll;

                        if (deadTabOpenPositions != null && deadTabOpenPositions.Count > 0)
                        {
                            // The keep warning is logged once per reload run, not per dead tab
                            if (deadTabsKeptWarned == false)
                            {
                                deadTabsKeptWarned = true;
                                SendNewLogMessage(OsLocalization.Trader.Label791, LogMessageType.Warning);
                            }
                            continue;
                        }

                        string chartName = Tabs[i].TabName + "_Engine";

                        for (int i2 = 0; chartEnginesSnapshot != null && i2 < chartEnginesSnapshot.Length; i2++)
                        {
                            if (chartName == chartEnginesSnapshot[i2].NameStrategyUniq)
                            {
                                // closing and wiping are deferred to the plan outside the lock
                                // (BUG-0335), the engine itself stays in _chartEngines as before
                                chartsToClose.Add(chartEnginesSnapshot[i2]);
                                break;
                            }
                        }

                        tabsToClear.Add(Tabs[i]);
                        lock (_tabsLocker)
                        {
                            Tabs.RemoveAt(i);
                        }
                        i--;
                        deleteSomeTabs = true;
                    }
                    else
                    {
                        tabsToUpdate.Add(Tabs[i]);
                    }
                }

                if (deleteSomeTabs)
                {
                    needRepaint = true;
                }

                // 2 update data in tabs

                //for (int i = 0; i < Tabs.Count; i++)
                //{
                //    UpdateTabSettings(Tabs[i]);
                //}

                // 3 create missing tabs
                IsLoadTabs = true;
                for (int i = 0; i < SecuritiesNames.Count; i++)
                {
                    // TryCreateTab returns the created tab: no re-read of the just-added
                    // element through the live list (W-4b)
                    BotTabSimple createdTab = TryCreateTab(SecuritiesNames[i], TimeFrame, Tabs);

                    if (createdTab != null)
                    {
                        // BUG-0335 delta-2: the (re-)apply marshals; queued, the final pass runs it
                        // outside the lock. The raise below now sees the fresh tab before the full
                        // re-apply; current subscribers read the creation-time fields only (W-1).
                        tabsToUpdate.Add(createdTab);
                        needRepaint = true; // the row is drawn by the deferred plan (BUG-0335)

                        // W-1, contract for NewTabCreateEvent subscribers (the raise stays under the lock):
                        // data-only here holds for current subscribers: BotPanel :2158/:2200 go to
                        // journals, LoadTabToWatch :48-51 is an assignment. TestBotOption :262-266 /
                        // TestBotFunding :171-175 marshal to UI under the raise, and item (2) below
                        // IS their UI entry into this locker: MCP Apply parks the UI on this lock
                        // (live base S4 stack: Monitor.Enter <- TryReLoadTabs <- ApplyBotConfigTabScreener),
                        // so the AB-BA cycle stays closed for TestBot + MCP even on this fix. That is
                        // the accepted residual W-1: either the subscriber does not marshal, or the
                        // raise moves out of the lock. Not redesigned here.
                        // UI entries into this lock: (1) OptimizerUi Closed-callback :1907-12;
                        // (2) MCP config Apply*: RobotsApi.SetBotConfigTabScreener :2064-72 and
                        // OptimizerApi :1050-56 marshal to the UI thread (MainWindow.GetDispatcher,
                        // synchronous Invoke) and enter the lock ON the UI thread - with a non-UI
                        // holder (static worker :140-43) that freezes OsTrader, not only the optimizer.
                        // Both TryReLoadTabs and NewTabCreateEvent are public: a user robot with a
                        // UI-blocking handler under the raise can close the deadlock cycle again.
                        if (NewTabCreateEvent != null)
                        {
                            NewTabCreateEvent(createdTab);
                        }

                        if (NewTabCreateWithScreenerEvent != null)
                        {
                            NewTabCreateWithScreenerEvent(createdTab, this);
                        }
                    }
                }
                IsLoadTabs = false;
                // BUG-0335 delta-2: the reload paints indicators onto every already-painted chart
                // (synchronous marshals), so it runs in the deferred plan. Market-depth indicators
                // are data-only (verified: no marshals in the master), they stay.
                if (_indicators.Count > 0)
                {
                    indicatorsReload = true;
                }
                ReloadMarketDepthIndicatorsOnTabs();

                if (Tabs.Count != 0)
                {
                    Tabs[0].IndicatorManuallyCreateEvent -= BotTabScreener_IndicatorManuallyCreateEvent;
                    Tabs[0].IndicatorManuallyCreateEvent += BotTabScreener_IndicatorManuallyCreateEvent;

                    Tabs[0].IndicatorManuallyDeleteEvent -= BotTabScreener_IndicatorManuallyDeleteEvent;
                    Tabs[0].IndicatorManuallyDeleteEvent += BotTabScreener_IndicatorManuallyDeleteEvent;

                    Tabs[0].IndicatorUpdateEvent -= BotTabScreener_IndicatorUpdateEvent;
                    Tabs[0].IndicatorUpdateEvent += BotTabScreener_IndicatorUpdateEvent;
                }

                for (int i = 0; Tabs != null && i < Tabs.Count; i++)
                {
                    // BUG-0335 delta-2: re-apply is queued (the deletion loop already queued the
                    // survivors, this pass re-queues them: UpdateTabSettings is idempotent, the
                    // second run finds no difference and does not reconnect).
                    tabsToUpdate.Add(Tabs[i]);
                }

                SaveTabs();

                SetJournalsInPosViewer();

                NeedToReloadTabs = false;
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Update settings for tabs
        /// </summary>
        private void UpdateTabSettings(BotTabSimple tab)
        {
            bool haveNewSettings = false;

            if (tab.Connector.PortfolioName != PortfolioName)
            {
                tab.Connector.PortfolioName = PortfolioName;
                haveNewSettings = true;
            }

            if (tab.Connector.ServerType != ServerType)
            {
                tab.Connector.ServerType = ServerType;
                haveNewSettings = true;
            }

            if (tab.Connector.ServerFullName != ServerName)
            {
                tab.Connector.ServerFullName = ServerName;
                haveNewSettings = true;
            }

            if (tab.Connector.EmulatorIsOn != _emulatorIsOn)
            {
                tab.Connector.EmulatorIsOn = _emulatorIsOn;
                haveNewSettings = true;
            }

            if (tab.Connector.CandleMarketDataType != CandleMarketDataType)
            {
                tab.Connector.CandleMarketDataType = CandleMarketDataType;
                haveNewSettings = true;
            }

            if (tab.Connector.CandleCreateMethodType != CandleCreateMethodType)
            {
                tab.Connector.CandleCreateMethodType = CandleCreateMethodType;
                haveNewSettings = true;
            }

            if (tab.Connector.TimeFrame != this.TimeFrame)
            {
                tab.Connector.TimeFrame = this.TimeFrame;
                haveNewSettings = true;
            }

            if (tab.Connector.TimeFrameBuilder.CandleSeriesRealization.GetSaveString() != CandleSeriesRealization.GetSaveString())
            {
                tab.Connector.TimeFrameBuilder.CandleSeriesRealization.SetSaveString(CandleSeriesRealization.GetSaveString());
                haveNewSettings = true;
            }

            if (tab.Connector.SaveTradesInCandles != SaveTradesInCandles)
            {
                tab.Connector.SaveTradesInCandles = SaveTradesInCandles;
                haveNewSettings = true;
            }

            if (tab.Connector.CommissionType != CommissionType)
            {
                tab.Connector.CommissionType = CommissionType;
                haveNewSettings = true;
            }

            if (tab.Connector.CommissionValue != CommissionValue)
            {
                tab.Connector.CommissionValue = CommissionValue;
                haveNewSettings = true;
            }

            if (tab.CommissionType != CommissionType)
            {
                tab.CommissionType = CommissionType;
                haveNewSettings = true;
            }

            if (tab.CommissionValue != CommissionValue)
            {
                tab.CommissionValue = CommissionValue;
                haveNewSettings = true;
            }

            if (tab.Connector.ServerUid != ServerUid)
            {
                tab.Connector.ServerUid = ServerUid;
            }

            tab.TimeFrameBuilder.MarketDepthBuildMaxSpread = MarketDepthBuildMaxSpread;
            tab.TimeFrameBuilder.MarketDepthBuildMaxSpreadIsOn = MarketDepthBuildMaxSpreadIsOn;

            tab.IsCreatedByScreener = true;

            if (haveNewSettings)
            {
                tab.Connector.Save();
                tab.Connector.ReconnectHard();
            }
        }

        /// <summary>
        /// Try creating a tab with these options
        /// </summary>
        private BotTabSimple TryCreateTab(ActivatedSecurity sec, TimeFrame frame, List<BotTabSimple> curTabs)
        {
            if (sec.IsOn == false)
            {
                return null;
            }

            if (curTabs.Find(tab => tab.Connector.SecurityName == sec.SecurityName) != null)
            {
                return null;
            }

            string nameStart = curTabs.Count + " " + TabName;

            int numerator = 1;

            while (Tabs.Find(t => t.TabName == nameStart) != null)
            {
                nameStart = numerator + " " + TabName;
                numerator++;
            }

            BotTabSimple newTab = new BotTabSimple(nameStart, _startProgram);
            newTab.Connector.SecurityName = sec.SecurityName;
            newTab.Connector.SecurityClass = sec.SecurityClass;
            newTab.Connector.ServerUid = ServerUid;
            newTab.TimeFrameBuilder.TimeFrame = frame;
            newTab.Connector.PortfolioName = PortfolioName;
            newTab.Connector.ServerType = ServerType;
            newTab.Connector.ServerFullName = ServerName;
            newTab.Connector.EmulatorIsOn = _emulatorIsOn;
            newTab.Connector.CandleMarketDataType = CandleMarketDataType;
            newTab.Connector.CandleCreateMethodType = CandleCreateMethodType;
            newTab.Connector.TimeFrame = frame;
            newTab.Connector.TimeFrameBuilder.CandleSeriesRealization.SetSaveString(CandleSeriesRealization.GetSaveString());
            newTab.Connector.TimeFrameBuilder.CandleSeriesRealization.OnStateChange(CandleSeriesState.ParametersChange);
            newTab.Connector.TimeFrameBuilder.MarketDepthBuildMaxSpread = this.MarketDepthBuildMaxSpread;
            newTab.Connector.TimeFrameBuilder.MarketDepthBuildMaxSpreadIsOn = this.MarketDepthBuildMaxSpreadIsOn;
            newTab.Connector.SaveTradesInCandles = SaveTradesInCandles;
            newTab.Connector.EventsIsOn = _eventsIsOn;
            newTab.CommissionType = CommissionType;
            newTab.CommissionValue = CommissionValue;
            newTab.IsCreatedByScreener = true;

            lock (_tabsLocker)
            {
                curTabs.Add(newTab);
            }

            SubscribeOnTab(newTab);

            return newTab;
        }

        /// <summary>
        /// Check if the tab exists
        /// </summary>
        /// <summary>
        /// Alive verdict for a tab against the settings that will be applied to it (BUG-0335 delta-2):
        /// settingsWillSync means the connector re-apply runs later (deferred plan), so the checks
        /// comparing fields that the re-apply overwrites (ServerFullName, TimeFrame, candle series
        /// parameters) are evaluated as post-sync, i.e. always pass; no assignments are made here.
        /// The candle-series type check stays live: SetSaveString never changes the CLR type, and a
        /// type mismatch made the base verdict dead too.
        /// </summary>
        private bool TabIsAlive(List<ActivatedSecurity> securities, TimeFrame frame, BotTabSimple tab, bool settingsWillSync)
        {
            if (settingsWillSync == false
                && StartProgram == StartProgram.IsOsTrader)
            {
                if (tab.Connector.ServerFullName != ServerName)
                {
                    return false;
                }
            }

            // 1 проверка. Чтобы была бумага в торгах

            ActivatedSecurity sec = null;

            for (int i = 0; i < securities.Count; i++)
            {
                if (securities[i].SecurityName == tab.Connector.SecurityName
                    && securities[i].SecurityClass == tab.Connector.SecurityClass)
                {
                    sec = securities[i];
                    break;
                }
            }

            if (sec == null)
            {
                return false;
            }

            if (sec.IsOn == false)
            {
                return false;
            }

            if (settingsWillSync == false
                && tab.Connector.TimeFrame != frame)
            {
                return false;
            }

            // 2 проверка. На таймфрейм. 


            if (tab.TimeFrameBuilder.CandleSeriesRealization.GetType().Name
                != CandleSeriesRealization.GetType().Name)
            {
                return false;
            }

            if (settingsWillSync == false)
            {
                for (int i = 0; i < tab.TimeFrameBuilder.CandleSeriesRealization.Parameters.Count; i++)
                {
                    ICandleSeriesParameter paramInTab = tab.TimeFrameBuilder.CandleSeriesRealization.Parameters[i];
                    ICandleSeriesParameter paramInScreener = CandleSeriesRealization.Parameters[i];

                    if (paramInTab.Type == CandlesParameterType.StringCollection
                        && ((CandlesParameterString)paramInTab).ValueString != ((CandlesParameterString)paramInScreener).ValueString)
                    {
                        return false;
                    }
                    else if (paramInTab.Type == CandlesParameterType.Int
                        && ((CandlesParameterInt)paramInTab).ValueInt != ((CandlesParameterInt)paramInScreener).ValueInt)
                    {
                        return false;
                    }
                    else if (paramInTab.Type == CandlesParameterType.Bool
                        && ((CandlesParameterBool)paramInTab).ValueBool != ((CandlesParameterBool)paramInScreener).ValueBool)
                    {
                        return false;
                    }
                    else if (paramInTab.Type == CandlesParameterType.Decimal
                        && ((CandlesParameterDecimal)paramInTab).ValueDecimal != ((CandlesParameterDecimal)paramInScreener).ValueDecimal)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        /// <summary>
        /// Is it possible to create tabs now
        /// </summary>
        private bool TabsReadyToLoad()
        {
            if (SecuritiesNames.Count == 0)
            {
                return false;
            }

            if (String.IsNullOrEmpty(PortfolioName))
            {
                return false;
            }

            if (ServerType == ServerType.None)
            {
                return false;
            }

            return true;
        }

        /// <summary>
        /// Correct program removal of security from the screener
        /// </summary>
        public void RemoveTabBySecurityName(string securityName, string securityClass)
        {
            bool securityDeleted = false;

            for (int i = 0; i < SecuritiesNames.Count; i++)
            {
                if (SecuritiesNames[i].SecurityName == securityName
                    && SecuritiesNames[i].SecurityClass == securityClass)
                {
                    SecuritiesNames.RemoveAt(i);
                    securityDeleted = true;
                    i--;
                }
            }

            if (securityDeleted == true)
            {
                NeedToReloadTabs = true;
                SaveSettings();
            }
        }

        public BotManualControl ManualPositionSupportFromOptimizer;

        #endregion

        #region Drawing and working with the GUI

        /// <summary>
        /// Show GUI
        /// </summary>
        public void ShowDialog()
        {
            try
            {
                if (ServerMaster.GetServers() == null ||
                    ServerMaster.GetServers().Count == 0)
                {
                    AlertMessageSimpleUi uiMessage = new AlertMessageSimpleUi(OsLocalization.Market.Message1);
                    uiMessage.Show();
                    return;
                }

                if (StartProgram == StartProgram.IsTester)
                {
                    IServer server = ServerMaster.GetServers()[0];

                    if (server.Portfolios == null
                        ||
                        server.Portfolios.Count == 0)
                    {
                        return;
                    }
                }

                if (_ui == null)
                {
                    _ui = new BotTabScreenerUi(this);
                    _ui.LogMessageEvent += SendNewLogMessage;
                    _ui.Closed += _ui_Closed;
                    _ui.Show();
                }
                else
                {
                    if (_ui.WindowState == System.Windows.WindowState.Minimized)
                    {
                        _ui.WindowState = System.Windows.WindowState.Normal;
                    }

                    _ui.Activate();
                }
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void _ui_Closed(object sender, EventArgs e)
        {
            try
            {
                _ui.LogMessageEvent -= SendNewLogMessage;
                _ui.Closed -= _ui_Closed;
                _ui = null;

                if (DialogClosed != null)
                {
                    DialogClosed();
                }
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private BotTabScreenerUi _ui;

        public event Action DialogClosed;

        /// <summary>
        /// Things to call individual windows by tool
        /// </summary>
        List<CandleEngine> _chartEngines = new List<CandleEngine>();

        private GlobalPositionViewer _positionViewer;

        /// <summary>
        /// Show GUI
        /// </summary>
        public void ShowChart(int tabNum)
        {
            try
            {
                string botName = Tabs[tabNum].TabName + "_Engine";

                for (int i = 0; i < _chartEngines.Count; i++)
                {
                    if (_chartEngines[i].NameStrategyUniq == botName)
                    {
                        _chartEngines[i].ShowChartDialog();
                        return;
                    }
                }

                CandleEngine bot = new CandleEngine(botName, _startProgram);

                BotTabSimple myTab = Tabs[tabNum];

                //bot.TabCreate(BotTabType.Simple);
                bot.GetTabs().Clear();
                bot.GetTabs().Add(myTab);
                bot.TabsSimple[0] = myTab;
                bot.ActiveTab = myTab;

                bot.ChartClosedEvent += (string nameBot) =>
                {
                    try
                    {
                        for (int i = 0; i < _chartEngines.Count; i++)
                        {
                            if (_chartEngines[i].NameStrategyUniq == nameBot)
                            {
                                _chartEngines.RemoveAt(i);
                                break;
                            }
                        }
                    }
                    catch(Exception ex)
                    {
                        SendNewLogMessage(ex.ToString(), LogMessageType.Error);
                    }
                };

                _chartEngines.Add(bot);
                bot.ShowChartDialog();
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        public void ShowJournal(int tabNum)
        {
            try
            {
                BotTabSimple tab = Tabs[tabNum];

                string journalName =
                    "Journal2Ui_" + tab.TabName + tab.StartProgram.ToString();

                for (int i = 0; i < _journalUi.Count; i++)
                {
                    if (_journalUi[i].JournalName == journalName)
                    {
                        if (_journalUi[i].WindowState == System.Windows.WindowState.Minimized)
                        {
                            _journalUi[i].WindowState = System.Windows.WindowState.Normal;
                        }
                        _journalUi[i].Activate();
                        return;
                    }
                }

                List<BotPanelJournal> panelsJournal = new List<BotPanelJournal>();

                List<Journal.Journal> journals = new List<Journal.Journal>();
                Journal.Journal journal = tab.GetJournal();
                // Tab deleted by the worker after it was captured: keep null out of the journal window payload
                if (journal != null)
                {
                    journals.Add(journal);
                }

                BotPanelJournal botPanel = new BotPanelJournal();
                botPanel.BotName = tab.TabName;
                botPanel.BotClass = this.NameStrategy;

                botPanel._Tabs = new List<BotTabJournal>();

                for (int i2 = 0; journals != null && i2 < journals.Count; i2++)
                {
                    BotTabJournal botTabJournal = new BotTabJournal();
                    botTabJournal.TabNum = i2;
                    botTabJournal.Journal = journals[i2];
                    botPanel._Tabs.Add(botTabJournal);
                }

                panelsJournal.Add(botPanel);

                _journalUi.Add(new JournalUi2(panelsJournal, tab.StartProgram));
                _journalUi[_journalUi.Count - 1].Closed += _journalUi_Closed;
                _journalUi[_journalUi.Count - 1].LogMessageEvent += _journalUi_LogMessageEvent;
                _journalUi[_journalUi.Count - 1].Show();
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private List<JournalUi2> _journalUi = new List<JournalUi2>();

        private void _journalUi_LogMessageEvent(string message, LogMessageType type)
        {
            SendNewLogMessage(message, type);
        }

        private void _journalUi_Closed(object sender, EventArgs e)
        {
            try
            {
                if (_journalUi == null)
                {
                    return;
                }

                JournalUi2 myJournal = (JournalUi2)sender;

                for (int i = 0; i < _journalUi.Count; i++)
                {
                    if (_journalUi[i].JournalName == myJournal.JournalName)
                    {
                        _journalUi[i].Closed -= _journalUi_Closed;
                        _journalUi[i].LogMessageEvent -= _journalUi_LogMessageEvent;
                        _journalUi[i].IsErase = true;
                        _journalUi.RemoveAt(i);
                        break;
                    }
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// start drawing this robot
        /// </summary> 
        public void StartPaint(WindowsFormsHost host,
            WindowsFormsHost hostOpenDeals,
            WindowsFormsHost hostCloseDeals)
        {
            try
            {
                _host = host;
                RePaintSecuritiesGrid();

                if (_positionViewer == null)
                {
                    _positionViewer = new GlobalPositionViewer(StartProgram);
                    _positionViewer.LogMessageEvent += SendNewLogMessage;
                    _positionViewer.UserSelectActionEvent += _globalController_UserSelectActionEvent;
                    _positionViewer.UserClickOnPositionShowBotInTableEvent += _globalPositionViewer_UserClickOnPositionShowBotInTableEvent;

                }

                SetJournalsInPosViewer();
                _positionViewer.StartPaint(hostOpenDeals, hostCloseDeals);
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Stop drawing this robot
        /// </summary>
        public void StopPaint()
        {
            try
            {
                if (_host == null)
                {
                    return;
                }

                if (_host.Dispatcher.CheckAccess() == false)
                {
                    _host.Dispatcher.Invoke(new Action(StopPaint));
                    return;
                }

                if (_positionViewer != null)
                {
                    _positionViewer.StopPaint();
                }

                _host.Child = null;
                _host = null;
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void SetJournalsInPosViewer()
        {
            if (_startProgram == StartProgram.IsOsOptimizer)
            {
                return;
            }

            if (_positionViewer == null)
            {
                return;
            }

            try
            {
                List<Journal.Journal> journals = new List<Journal.Journal>();

                for (int i = 0; i < Tabs.Count; i++)
                {
                    if (Tabs[i] != null)
                    {
                        Journal.Journal journal = Tabs[i].GetJournal();
                        // A tab deleted by the worker after it was captured has no journal: a null here reaches the viewer worker unguarded
                        if (journal != null)
                        {
                            journals.Add(journal);
                        }
                    }
                }

                _positionViewer.ReplaceJournals(journals);
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Grid screener date
        /// </summary>
        public DataGridView SecuritiesDataGrid;

        /// <summary>
        /// Host where the screener grid is stored
        /// </summary>
        private WindowsFormsHost _host;

        /// <summary>
        /// Create table for screener
        /// </summary>
        private void CreateSecuritiesGrid()
        {
            // number, class, instrument code, last, bid and ask prices, number of positions, Chart

            DataGridView newGrid =
                DataGridFactory.GetDataGridView(DataGridViewSelectionMode.CellSelect, DataGridViewAutoSizeRowsMode.AllCells);

            newGrid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            newGrid.ScrollBars = ScrollBars.Vertical;
            DataGridViewCellStyle style = newGrid.DefaultCellStyle;

            DataGridViewTextBoxCell cell0 = new DataGridViewTextBoxCell();
            cell0.Style = style;

            DataGridViewColumn colum0 = new DataGridViewColumn();
            colum0.CellTemplate = cell0;
            colum0.HeaderText = "#";
            colum0.ReadOnly = true;
            colum0.AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells;
            newGrid.Columns.Add(colum0);

            DataGridViewColumn colum1 = new DataGridViewColumn();
            colum1.CellTemplate = cell0;
            colum1.HeaderText = OsLocalization.Trader.Label166;
            colum1.ReadOnly = true;
            colum1.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            newGrid.Columns.Add(colum1);

            DataGridViewColumn colum3 = new DataGridViewColumn();
            colum3.CellTemplate = cell0;
            colum3.HeaderText = OsLocalization.Trader.Label168;
            colum3.ReadOnly = true;
            colum3.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            newGrid.Columns.Add(colum3);

            DataGridViewColumn colum4 = new DataGridViewColumn();
            colum4.CellTemplate = cell0;
            colum4.HeaderText = "Last";
            colum4.ReadOnly = true;
            colum4.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            newGrid.Columns.Add(colum4);

            DataGridViewColumn colum5 = new DataGridViewColumn();
            colum5.CellTemplate = cell0;
            colum5.HeaderText = "Bid";
            colum5.ReadOnly = true;
            colum5.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            newGrid.Columns.Add(colum5);

            DataGridViewColumn colum6 = new DataGridViewColumn();
            colum6.CellTemplate = cell0;
            colum6.HeaderText = "Ask";
            colum6.ReadOnly = true;
            colum6.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            newGrid.Columns.Add(colum6);

            DataGridViewColumn colum7 = new DataGridViewColumn();
            colum7.CellTemplate = cell0;
            colum7.HeaderText = OsLocalization.Trader.Label186;
            colum7.ReadOnly = true;
            colum7.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            newGrid.Columns.Add(colum7);

            DataGridViewColumn colum8 = new DataGridViewColumn();
            colum8.CellTemplate = cell0;
            colum8.HeaderText = OsLocalization.Trader.Label184;
            colum8.ReadOnly = false;
            colum8.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
            colum8.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            newGrid.Columns.Add(colum8);

            DataGridViewButtonColumn colum9 = new DataGridViewButtonColumn();
            colum9.ReadOnly = false;
            colum9.Width = 70;
            newGrid.Columns.Add(colum9);

            DataGridViewButtonColumn colum10 = new DataGridViewButtonColumn();
            colum10.ReadOnly = false;
            colum10.Width = 70;
            newGrid.Columns.Add(colum10);

            DataGridViewButtonColumn colum11 = new DataGridViewButtonColumn();
            colum11.ReadOnly = false;
            colum11.Width = 70;
            newGrid.Columns.Add(colum11);

            SecuritiesDataGrid = newGrid;

            newGrid.Click += NewGrid_Click;
            SecuritiesDataGrid.DataError += SecuritiesDataGrid_DataError;
            SecuritiesDataGrid.CellBeginEdit += _grid_CellBeginEdit;
        }

        private void SecuritiesDataGrid_DataError(object sender, DataGridViewDataErrorEventArgs e)
        {
            SendNewLogMessage(e.ToString(), LogMessageType.Error);
        }

        private int _previousActiveRow;

        /// <summary>
        /// Click on table
        /// </summary>
        private void NewGrid_Click(object sender, EventArgs e)
        {
            try
            {
                MouseEventArgs mouse = (MouseEventArgs)e;

                if (mouse.Button == MouseButtons.Right)
                {
                    // refer to the creation of the settings window
                    CreateGridDialog(mouse);
                }
                if (mouse.Button == MouseButtons.Left)
                {
                    if (SecuritiesDataGrid.ContextMenuStrip != null)
                    {
                        SecuritiesDataGrid.ContextMenuStrip = null;
                    }

                    // send to watch the chart
                    if (SecuritiesDataGrid.SelectedCells == null ||
                        SecuritiesDataGrid.SelectedCells.Count == 0)
                    {
                        return;
                    }

                    int tabRow = SecuritiesDataGrid.SelectedCells[0].RowIndex;
                    int tabColumn = SecuritiesDataGrid.SelectedCells[0].ColumnIndex;

                    if(tabRow < 0 || tabRow >= Tabs.Count)
                    {
                        return;
                    }

                    if(tabColumn == 7)
                    {
                        return;
                    }

                    if (tabColumn == 8)
                    {
                        ShowChart(tabRow);
                        SecuritiesDataGrid.Rows[tabRow].Cells[0].Selected = true;
                    }
                    else if(tabColumn == 9)
                    { // журнал

                       ShowJournal(tabRow);
                    }
                    else if (tabColumn == 10)
                    { // удаление

                        string secName = Tabs[tabRow].Connector.SecurityName;
                        string secClass = Tabs[tabRow].Connector.SecurityClass;

                        AcceptDialogUi ui =
                            new AcceptDialogUi(
                                OsLocalization.Market.Label320 + "\n"
                                + secName + "  " + secClass);

                        ui.ShowDialog();

                        if (ui.UserAcceptAction == false)
                        {
                            return;
                        }

                        RemoveTabBySecurityName(secName, secClass);
                    }

                    if (_previousActiveRow < SecuritiesDataGrid.Rows.Count)
                    {
                        SecuritiesDataGrid.Rows[_previousActiveRow].DefaultCellStyle.ForeColor = Themes.ThemeManager.GetColorWinForms("GridTextColor");
                    }

                    SecuritiesDataGrid.Rows[tabRow].DefaultCellStyle.ForeColor = Themes.ThemeManager.GetColorWinForms("GridSelectionForeColor");
                    _previousActiveRow = tabRow;
                }
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Redraw the grid
        /// </summary>
        private void RePaintSecuritiesGrid()
        {
            try
            {
                if (_host == null)
                {
                    return;
                }

                if (_host.Dispatcher.CheckAccess() == false)
                {
                    _host.Dispatcher.Invoke(new Action(RePaintSecuritiesGrid));
                    return;
                }

                int showRow = SecuritiesDataGrid.FirstDisplayedScrollingRowIndex;

                SecuritiesDataGrid.Rows.Clear();

                for (int i = 0; i < Tabs.Count; i++)
                {
                    SecuritiesDataGrid.Rows.Add(GetRowFromTab(Tabs[i], i));
                    PaintLastBidAsk(Tabs[i], SecuritiesDataGrid);
                }

                if (_host != null)
                {
                    _host.Child = SecuritiesDataGrid;
                }

                if (showRow > 0 &&
                    showRow < SecuritiesDataGrid.Rows.Count)
                {
                    SecuritiesDataGrid.FirstDisplayedScrollingRowIndex = showRow;
                }
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Draw a new row
        /// </summary>
        private void PaintNewRow()
        {
            try
            {
                if (_host == null)
                {
                    return;
                }

                if (_host.Dispatcher.CheckAccess() == false)
                {
                    _host.Dispatcher.Invoke(new Action(PaintNewRow));
                    return;
                }

                SecuritiesDataGrid.Rows.Add(GetRowFromTab(Tabs[Tabs.Count - 1], Tabs.Count - 1));
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Take row by tab for grid
        /// </summary>
        private DataGridViewRow GetRowFromTab(BotTabSimple tab, int num)
        {
            // Num, Class, Type, Sec code, Last, Bid, Ask, Positions count, On/Off, Chart, Delete 

            DataGridViewRow nRow = new DataGridViewRow();

            nRow.Cells.Add(new DataGridViewTextBoxCell());
            nRow.Cells[0].Value = num;

            nRow.Cells.Add(new DataGridViewTextBoxCell());
            nRow.Cells[1].Value = tab.Connector.SecurityClass;

            nRow.Cells.Add(new DataGridViewTextBoxCell());
            nRow.Cells[2].Value = tab.Connector.SecurityName;

            nRow.Cells.Add(new DataGridViewTextBoxCell());

            nRow.Cells.Add(new DataGridViewTextBoxCell());

            nRow.Cells.Add(new DataGridViewTextBoxCell());
            nRow.Cells.Add(new DataGridViewTextBoxCell());

            nRow.Cells.Add(new DataGridViewCheckBoxCell());
            nRow.Cells[^1].Value = tab.EventsIsOn;
            nRow.Cells[^1].Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
            nRow.Cells[^1].ReadOnly = false;

            DataGridViewButtonCell button = new DataGridViewButtonCell();
            button.Value = OsLocalization.Trader.Label172;
            nRow.Cells.Add(button);

            DataGridViewButtonCell buttonJournal = new DataGridViewButtonCell();
            buttonJournal.Value = OsLocalization.Trader.Label40;
            nRow.Cells.Add(buttonJournal);

            DataGridViewButtonCell buttonDelete = new DataGridViewButtonCell();
            buttonDelete.Value = OsLocalization.Trader.Label470;
            nRow.Cells.Add(buttonDelete);

            return nRow;
        }

        /// <summary>
        /// Create settings popup for grid
        /// </summary>
        private void CreateGridDialog(MouseEventArgs mouse)
        {
            try
            {

                if (Tabs.Count == 0)
                {
                    return;
                }

                BotTabSimple tab = Tabs[0];

                System.Windows.Forms.ContextMenuStrip menu = tab.GetContextDialog();

                SecuritiesDataGrid.ContextMenuStrip = menu;

                SecuritiesDataGrid.ContextMenuStrip.Show(SecuritiesDataGrid, new System.Drawing.Point(mouse.X, mouse.Y));
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// The user clicked on the table with positions
        /// </summary>
        /// <param name="botTabName">The name of the tab that was active when the event was generated</param>
        private void _globalPositionViewer_UserClickOnPositionShowBotInTableEvent(string botTabName)
        {
            if (UserClickOnPositionShowBotInTableEvent != null)
            {
                UserClickOnPositionShowBotInTableEvent(botTabName);
            }
        }

        public event Action<string> UserClickOnPositionShowBotInTableEvent;

        public event Action<Position, SignalType> UserSelectActionEvent;

        /// <summary>
        /// The user has selected a position
        /// </summary>
        /// <param name="pos">position</param>
        /// <param name="signal">Action signal</param>
        private void _globalController_UserSelectActionEvent(Position pos, SignalType signal)
        {
            if (UserSelectActionEvent != null)
            {
                UserSelectActionEvent(pos, signal);
            }
        }

        #endregion

        #region On/Off checkBoxes

        private int _lastChangeRow;

        private int _lastChangeColumn;

        private void _grid_CellBeginEdit(object sender, DataGridViewCellCancelEventArgs e)
        {
            try
            {
                if (e.ColumnIndex < 3)
                {
                    return;
                }

                if (LastTimeClick.AddMilliseconds(500) > DateTime.Now)
                {
                    return;
                }
                LastTimeClick = DateTime.Now;

                _lastChangeRow = e.RowIndex;
                _lastChangeColumn = e.ColumnIndex;

                Task.Run(ChangeOnOffAwait);
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), Logging.LogMessageType.Error);
            }
        }

        public DateTime LastTimeClick = DateTime.MinValue;

        private async void ChangeOnOffAwait()
        {
            try
            {
                await Task.Delay(200);
                ChangeFocus();
                await Task.Delay(200);
                ChangeOnOff();
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void ChangeFocus()
        {
            try
            {
                if (SecuritiesDataGrid.InvokeRequired)
                {
                    SecuritiesDataGrid.Invoke(new Action(ChangeFocus));
                    return;
                }

                SecuritiesDataGrid.Rows[_lastChangeRow].Cells[0].Selected = true;
            }
            catch(Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void ChangeOnOff()
        {
            try
            {
                if (SecuritiesDataGrid.InvokeRequired)
                {
                    SecuritiesDataGrid.Invoke(new Action(ChangeOnOff));
                    return;
                }

                int coluIndex = _lastChangeColumn;
                int rowIndex = _lastChangeRow;

                int botsCount = 0;

                if (this.Tabs.Count != 0)
                {
                    botsCount = this.Tabs.Count;
                }

                if (coluIndex == 7 &&
                    rowIndex < botsCount &&
                    SecuritiesDataGrid.Rows[rowIndex].Cells[7].Value != null)
                {
                    string textInCell = SecuritiesDataGrid.Rows[rowIndex].Cells[7].Value.ToString();
                    bool isOn = Convert.ToBoolean(textInCell);

                    OnOffBot(rowIndex, isOn);
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void OnOffBot(int botNum, bool value)
        {
            BotTabSimple bot = this.Tabs[botNum];
            bot.EventsIsOn = value;
        }

        #endregion

        #region Position tracking settings

        public void ShowManualControlDialog()
        {
            try
            {
                if (Tabs.Count == 0)
                {
                    SendNewLogMessage(OsLocalization.Trader.Label231, LogMessageType.Error);
                    return;
                }

                Tabs[0].ShowManualControlDialog();
                SynchFirstTab();
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        #endregion

        #region Creating / deleting / storing indicators

        /// <summary>
        /// create indicator / 
        /// создать индикатор
        /// </summary>
        /// <param name="indicator">indicator / индикатор</param>
        /// <param name="nameArea">the name of the area on which it will be placed. Default: "Prime" / название области на которую он будет помещён. По умолчанию: "Prime"</param>
        /// <returns></returns>
        public void CreateCandleIndicator(int num, string type, List<string> param, string nameArea = "Prime")
        {
            try
            {

                if (_indicators.Find(ind => ind.Num == num) != null)
                {
                    NeedToReloadTabs = true;
                    return;
                }

                IndicatorOnTabs indicator = new IndicatorOnTabs();
                indicator.Num = num;
                indicator.Type = type;
                indicator.NameArea = nameArea;

                if (param != null)
                {
                    indicator.Parameters = param;
                }

                _indicators.Add(indicator);

                SaveIndicators();
                ReloadIndicatorsOnTabs();

            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// загрузить индикаторы
        /// </summary>
        private void LoadIndicators()
        {
            if (!File.Exists(EnginePaths.Get(TabName + @"ScreenerIndicators.txt")))
            {
                return;
            }
            try
            {
                using (StreamReader reader = new StreamReader(EnginePaths.Get(TabName + @"ScreenerIndicators.txt")))
                {
                    while (reader.EndOfStream == false)
                    {
                        string str = reader.ReadLine();

                        IndicatorOnTabs ind = new IndicatorOnTabs();
                        ind.SetFromStr(str);
                        _indicators.Add(ind);
                    }

                    reader.Close();
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// сохранить индикаторы
        /// </summary>
        private void SaveIndicators()
        {
            if (_isDeleted)
            {
                return;
            }

            try
            {
                using (StreamWriter writer = new StreamWriter(EnginePaths.Get(TabName + @"ScreenerIndicators.txt"), false))
                {
                    for (int i = 0; i < _indicators.Count; i++)
                    {
                        writer.WriteLine(_indicators[i].GetSaveStr());
                    }

                    writer.Close();
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// индикаторы на вкладках
        /// </summary>
        public List<IndicatorOnTabs> _indicators = new List<IndicatorOnTabs>();

        /// <summary>
        /// активировать индикаторы
        /// </summary>
        public void ReloadIndicatorsOnTabs()
        {
            for (int i = 0; i < _indicators.Count; i++)
            {
                CreateIndicatorOnTabs(_indicators[i]);
            }
        }

        public void UpdateIndicatorsParameters()
        {
            try
            {
                for (int i1 = 0; i1 < _indicators.Count; i1++)
                {
                    IndicatorOnTabs ind = (IndicatorOnTabs)_indicators[i1];

                    for (int i = 0; i < Tabs.Count; i++)
                    {
                        Aindicator newIndicator = IndicatorsFactory.CreateIndicatorByName(ind.Type, ind.Num + ind.Type + TabName, false);

                        // Null means the script is missing or failed to compile. Break skips the record on every tab.
                        if (newIndicator == null)
                        {
                            SendNewLogMessage("Error! Indicator '" + ind.Type + "' parameters not updated. Script not found or failed to compile. Indicator skipped on tab " + Tabs[i].TabName, LogMessageType.Error);
                            break;
                        }

                        newIndicator.CanDelete = ind.CanDelete;

                        try
                        {
                            if (ind.Parameters.Count == newIndicator.Parameters.Count)
                            {
                                if (ind.Parameters != null && ind.Parameters.Count != 0)
                                {
                                    for (int i2 = 0; i2 < ind.Parameters.Count; i2++)
                                    {
                                        if (newIndicator.Parameters[i2].Type == IndicatorParameterType.Int)
                                        {
                                            ((IndicatorParameterInt)newIndicator.Parameters[i2]).ValueInt = Convert.ToInt32(ind.Parameters[i2]);
                                        }
                                        if (newIndicator.Parameters[i2].Type == IndicatorParameterType.Decimal)
                                        {
                                            ((IndicatorParameterDecimal)newIndicator.Parameters[i2]).ValueDecimal = ind.Parameters[i2].ToDecimal();
                                        }
                                        if (newIndicator.Parameters[i2].Type == IndicatorParameterType.Bool)
                                        {
                                            ((IndicatorParameterBool)newIndicator.Parameters[i2]).ValueBool = Convert.ToBoolean(ind.Parameters[i2]);
                                        }
                                        if (newIndicator.Parameters[i2].Type == IndicatorParameterType.String)
                                        {
                                            ((IndicatorParameterString)newIndicator.Parameters[i2]).ValueString = ind.Parameters[i2];
                                        }
                                    }
                                }
                            }
                        }
                        catch (Exception error)
                        {
                            SendNewLogMessage(error.ToString(), LogMessageType.Error);
                        }

                        newIndicator = (Aindicator)Tabs[i].CreateCandleIndicator(newIndicator, ind.NameArea);

                        // CreateCandleIndicator returns null when the chart master is not initialised on this tab.
                        if (newIndicator == null)
                        {
                            continue;
                        }

                        newIndicator.CanDelete = ind.CanDelete;

                        try
                        {
                            bool parametersChanged = false;

                            if (ind.Parameters.Count == newIndicator.Parameters.Count)
                            {

                                if (ind.Parameters != null && ind.Parameters.Count != 0)
                                {
                                    for (int i2 = 0; i2 < ind.Parameters.Count; i2++)
                                    {
                                        if (newIndicator.Parameters[i2].Type == IndicatorParameterType.Int
                                            && ((IndicatorParameterInt)newIndicator.Parameters[i2]).ValueInt != Convert.ToInt32(ind.Parameters[i2]))
                                        {
                                            ((IndicatorParameterInt)newIndicator.Parameters[i2]).ValueInt = Convert.ToInt32(ind.Parameters[i2]);
                                            parametersChanged = true;
                                        }
                                        if (newIndicator.Parameters[i2].Type == IndicatorParameterType.Decimal
                                            && ((IndicatorParameterDecimal)newIndicator.Parameters[i2]).ValueDecimal != ind.Parameters[i2].ToDecimal())
                                        {
                                            ((IndicatorParameterDecimal)newIndicator.Parameters[i2]).ValueDecimal = ind.Parameters[i2].ToDecimal();
                                            parametersChanged = true;
                                        }
                                        if (newIndicator.Parameters[i2].Type == IndicatorParameterType.Bool
                                            && ((IndicatorParameterBool)newIndicator.Parameters[i2]).ValueBool != Convert.ToBoolean(ind.Parameters[i2]))
                                        {
                                            ((IndicatorParameterBool)newIndicator.Parameters[i2]).ValueBool = Convert.ToBoolean(ind.Parameters[i2]);
                                            parametersChanged = true;
                                        }
                                        if (newIndicator.Parameters[i2].Type == IndicatorParameterType.String
                                            && ((IndicatorParameterString)newIndicator.Parameters[i2]).ValueString != ind.Parameters[i2])
                                        {
                                            ((IndicatorParameterString)newIndicator.Parameters[i2]).ValueString = ind.Parameters[i2];
                                            parametersChanged = true;
                                        }
                                    }
                                }
                            }

                            if (parametersChanged)
                            {
                                newIndicator.Reload();
                                newIndicator.Save();
                            }
                        }
                        catch (Exception error)
                        {
                            SendNewLogMessage(error.ToString(), LogMessageType.Error);
                        }
                        newIndicator.Save();
                    }
                }

                SaveIndicators();
            }
            catch (Exception e)
            {
                SendNewLogMessage(e.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// создать индикатор для вкладок
        /// </summary>
        private void CreateIndicatorOnTabs(IndicatorOnTabs ind)
        {
            for (int i = 0; i < Tabs.Count; i++)
            {
                Aindicator newIndicator = IndicatorsFactory.CreateIndicatorByName(ind.Type, ind.Num + ind.Type + TabName, false);

                // CreateIndicatorByName returns null when the script is missing or fails to compile.
                if (newIndicator == null)
                {
                    SendNewLogMessage("Error! Indicator '" + ind.Type + "' on tab " + Tabs[i].TabName + " was not created. Script not found or failed to compile. Indicator skipped", LogMessageType.Error);
                    continue;
                }

                newIndicator.CanDelete = ind.CanDelete;

                try
                {
                    if (ind.Parameters.Count == newIndicator.Parameters.Count)
                    {
                        if (ind.Parameters != null && ind.Parameters.Count != 0)
                        {
                            for (int i2 = 0; i2 < ind.Parameters.Count; i2++)
                            {
                                if (newIndicator.Parameters[i2].Type == IndicatorParameterType.Int)
                                {
                                    ((IndicatorParameterInt)newIndicator.Parameters[i2]).ValueInt = Convert.ToInt32(ind.Parameters[i2]);
                                }
                                if (newIndicator.Parameters[i2].Type == IndicatorParameterType.Decimal)
                                {
                                    ((IndicatorParameterDecimal)newIndicator.Parameters[i2]).ValueDecimal = ind.Parameters[i2].ToDecimal();
                                }
                                if (newIndicator.Parameters[i2].Type == IndicatorParameterType.Bool)
                                {
                                    ((IndicatorParameterBool)newIndicator.Parameters[i2]).ValueBool = Convert.ToBoolean(ind.Parameters[i2]);
                                }
                                if (newIndicator.Parameters[i2].Type == IndicatorParameterType.String)
                                {
                                    ((IndicatorParameterString)newIndicator.Parameters[i2]).ValueString = ind.Parameters[i2];
                                }
                            }
                        }
                    }
                }
                catch (Exception error)
                {
                    SendNewLogMessage(error.ToString(), LogMessageType.Error);
                }

                newIndicator = (Aindicator)Tabs[i].CreateCandleIndicator(newIndicator, ind.NameArea);

                if(newIndicator == null)
                {
                    continue;
                }

                newIndicator.CanDelete = ind.CanDelete;
                newIndicator.Save();
            }
        }

        /// <summary>
        /// синхронизировать первую вкладку с остальными
        /// </summary>
        public void SynchFirstTab()
        {
            try
            {
                if (Tabs.Count <= 1)
                {
                    return;
                }

                BotTabSimple firstTab = Tabs[0];

                for (int i = 1; i < Tabs.Count; i++)
                {
                    SynchTabsIndicators(firstTab, Tabs[i]);
                }

                BotManualControl control = Tabs[0].ManualPositionSupport;

                int startIndex = 1;

                if (ManualPositionSupportFromOptimizer != null)
                {
                    control = ManualPositionSupportFromOptimizer;
                    startIndex = 0;
                }

                for (int i = startIndex; i < Tabs.Count; i++)
                {
                    SyncTabsManualPositionControl(control, Tabs[i]);
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void SyncTabsManualPositionControl(BotManualControl control, BotTabSimple second)
        {
            second.ManualPositionSupport.SecondToClose = control.SecondToClose;
            second.ManualPositionSupport.SecondToOpen = control.SecondToOpen;
            second.ManualPositionSupport.DoubleExitIsOn = control.DoubleExitIsOn;
            second.ManualPositionSupport.DoubleExitSlippage = control.DoubleExitSlippage;
            second.ManualPositionSupport.ProfitDistance = control.ProfitDistance;
            second.ManualPositionSupport.ProfitIsOn = control.ProfitIsOn;
            second.ManualPositionSupport.ProfitSlippage = control.ProfitSlippage;
            second.ManualPositionSupport.SecondToCloseIsOn = control.SecondToCloseIsOn;
            second.ManualPositionSupport.SecondToOpenIsOn = control.SecondToOpenIsOn;
            second.ManualPositionSupport.SetbackToCloseIsOn = control.SetbackToCloseIsOn;
            second.ManualPositionSupport.SetbackToClosePosition = control.SetbackToClosePosition;
            second.ManualPositionSupport.SetbackToOpenIsOn = control.SetbackToOpenIsOn;
            second.ManualPositionSupport.SetbackToOpenPosition = control.SetbackToOpenPosition;
            second.ManualPositionSupport.StopDistance = control.StopDistance;
            second.ManualPositionSupport.StopIsOn = control.StopIsOn;
            second.ManualPositionSupport.StopSlippage = control.StopSlippage;
            second.ManualPositionSupport.TypeDoubleExitOrder = control.TypeDoubleExitOrder;
            second.ManualPositionSupport.ValuesType = control.ValuesType;
            second.ManualPositionSupport.OrderTypeTime = control.OrderTypeTime;
            second.ManualPositionSupport.LimitsMakerOnly = control.LimitsMakerOnly;
            second.ManualPositionSupport.Save();
        }

        /// <summary>
        /// синхронизировать две вкладки
        /// </summary>
        private void SynchTabsIndicators(BotTabSimple first, BotTabSimple second)
        {
            List<IIndicator> indicatorsFirst = first.Indicators;

            // удаляем не нужные индикаторы

            for (int i = 0;
                second.Indicators != null
                && indicatorsFirst != null
                && indicatorsFirst.Count != 0
                && i < second.Indicators.Count;
                i++)
            {
                if (TryRemoveThisIndicator((Aindicator)second.Indicators[i], indicatorsFirst, second))
                {
                    i--;
                }
            }

            // проверяем чтобы были нужные индикаторы везде

            for (int i = 0; indicatorsFirst != null && i < indicatorsFirst.Count; i++)
            {
                TryCreateThisIndicator((Aindicator)indicatorsFirst[i], second.Indicators, second);
            }

            // синхронизируем настройки для индикаторов

            for (int i = 0; indicatorsFirst != null && i < indicatorsFirst.Count; i++)
            {
                Aindicator indFirst = (Aindicator)indicatorsFirst[i];
                Aindicator indSecond = (Aindicator)second.Indicators[i];

                if (SynchIndicatorsSettings(indFirst, indSecond))
                {
                    indSecond.Save();
                    indSecond.Reload();
                }
            }
        }

        /// <summary>
        /// попытаться удалить индикатор с вкладки если на первой его не существует
        /// </summary>
        private bool TryRemoveThisIndicator(Aindicator indSecond, List<IIndicator> indicatorsFirst, BotTabSimple tabsSecond)
        {
            // проверяем, существует ли индикатор в первом параметре у первой вкладки.
            // если не существует. Удаляем его

            string nameIndToRemove = indSecond.Name;

            if (indicatorsFirst.Find(ind => ind.Name == nameIndToRemove) != null)
            {
                return false;
            }

            // удаляем. Нет такого

            tabsSecond.DeleteCandleIndicator(indSecond);

            return true;
        }

        /// <summary>
        /// попытаться создать индикатор если на первой он есть, а на другой его ещё нет
        /// </summary>
        private void TryCreateThisIndicator(Aindicator indFirst, List<IIndicator> indicatorsSecond, BotTabSimple tabsSecond)
        {
            string nameIndToCreate = indFirst.Name;

            if (indicatorsSecond != null &&
                indicatorsSecond.Find(ind => ind.Name.Contains(nameIndToCreate)) != null)
            {
                return;
            }

            // создаём индикатор

            Aindicator newIndicator = IndicatorsFactory.CreateIndicatorByName(indFirst.GetType().Name, indFirst.Name, false);

            // CreateCandleIndicator throws on a null argument. The factory already logged the failure.
            if (newIndicator == null)
            {
                return;
            }

            newIndicator = (Aindicator)tabsSecond.CreateCandleIndicator(newIndicator, indFirst.NameArea);

            // CreateCandleIndicator returns null when the chart master is not initialised on this tab.
            if (newIndicator == null)
            {
                return;
            }

            newIndicator.Save();


        }

        /// <summary>
        /// синхронизировать настройки для индикатора
        /// </summary>
        private bool SynchIndicatorsSettings(Aindicator indFirst, Aindicator second)
        {
            bool isChange = false;

            if (second.CanDelete != indFirst.CanDelete)
            {
                second.CanDelete = indFirst.CanDelete;
                isChange = true;
            }

            for (int i = 0; i < indFirst.Parameters.Count; i++)
            {
                IndicatorParameter parameterFirst = indFirst.Parameters[i];
                IndicatorParameter parameterSecond = second.Parameters[i];

                if (parameterFirst.Type == IndicatorParameterType.String
                    &&
                    ((IndicatorParameterString)parameterSecond).ValueString != ((IndicatorParameterString)parameterFirst).ValueString)
                {
                    ((IndicatorParameterString)parameterSecond).ValueString = ((IndicatorParameterString)parameterFirst).ValueString;
                    isChange = true;
                }
                if (parameterFirst.Type == IndicatorParameterType.Bool &&
                    ((IndicatorParameterBool)parameterSecond).ValueBool != ((IndicatorParameterBool)parameterFirst).ValueBool)
                {
                    ((IndicatorParameterBool)parameterSecond).ValueBool = ((IndicatorParameterBool)parameterFirst).ValueBool;
                    isChange = true;
                }
                if (parameterFirst.Type == IndicatorParameterType.Decimal &&
                    ((IndicatorParameterDecimal)parameterSecond).ValueDecimal != ((IndicatorParameterDecimal)parameterFirst).ValueDecimal)
                {
                    ((IndicatorParameterDecimal)parameterSecond).ValueDecimal = ((IndicatorParameterDecimal)parameterFirst).ValueDecimal;
                    isChange = true;
                }
                if (parameterFirst.Type == IndicatorParameterType.Int &&
                    ((IndicatorParameterInt)parameterSecond).ValueInt != ((IndicatorParameterInt)parameterFirst).ValueInt)
                {
                    ((IndicatorParameterInt)parameterSecond).ValueInt = ((IndicatorParameterInt)parameterFirst).ValueInt;
                    isChange = true;
                }
            }

            for (int i = 0; i < indFirst.DataSeries.Count; i++)
            {
                IndicatorDataSeries parameterFirst = indFirst.DataSeries[i];
                IndicatorDataSeries parameterSecond = second.DataSeries[i];

                if (parameterFirst.ChartPaintType != parameterSecond.ChartPaintType)
                {
                    parameterSecond.ChartPaintType = parameterFirst.ChartPaintType;
                    isChange = true;
                }

                if (parameterFirst.Color != parameterSecond.Color)
                {
                    parameterSecond.Color = parameterFirst.Color;
                    isChange = true;
                }

                if (parameterFirst.IsPaint != parameterSecond.IsPaint)
                {
                    parameterSecond.IsPaint = parameterFirst.IsPaint;
                    isChange = true;
                }
            }

            return isChange;
        }

        private void BotTabScreener_IndicatorManuallyDeleteEvent(IIndicator indicator, BotTabSimple tab)
        {
            for (int i = 0; i < _indicators.Count; i++)
            {
                IndicatorOnTabs ind = _indicators[i];
                string name = ind.Num + ind.Type + TabName;

                if (indicator.Name == name)
                {
                    _indicators.RemoveAt(i);
                    SaveIndicators();
                    SynchFirstTab();
                    return;

                }
            }
        }

        private void BotTabScreener_IndicatorManuallyCreateEvent(IIndicator indicator, BotTabSimple tab)
        {
            if (Tabs.Count <= 1)
            {
                return;
            }

            if (Tabs[0].Indicators == null
                || Tabs[0].Indicators.Count == 0)
            {
                return;
            }

            bool oldIndicatorInArray = false;

            for (int i = 0; Tabs[0].Indicators != null && i < Tabs[0].Indicators.Count; i++)
            {
                try
                {
                    Aindicator ind = (Aindicator)Tabs[0].Indicators[i];
                }
                catch
                {
                    Tabs[0].DeleteCandleIndicator(Tabs[0].Indicators[i]);
                    i--;
                    oldIndicatorInArray = true;
                }
            }

            if (oldIndicatorInArray)
            {
                Tabs[0].SetNewLogMessage(OsLocalization.Trader.Label177, LogMessageType.Error);
                SynchFirstTab();
                SaveIndicators();
                return;
            }

            // Если появляется новый индикатор - надо: 
            // 1) Проверить чтобы это был индикатор из скриптов
            // 2) Удалить его.
            // 3) И создать такой же через меню создания индикаторов в скринере. Чтобы было правильное имя

            Aindicator indNew = (Aindicator)tab.Indicators[tab.Indicators.Count - 1];

            IndicatorParameter[] parameters = indNew.Parameters.ToArray();

            int indicatorsNow = tab.Indicators.Count;
            string indicatorType = indNew.GetType().Name;
            string area = indNew.NameArea;

            Tabs[0].DeleteCandleIndicator(indNew);
            CreateCandleIndicator(indicatorsNow, indicatorType, null, area);

            _indicators[_indicators.Count - 1].CanDelete = true;
            SaveIndicators();

            Aindicator indNew2 = (Aindicator)tab.Indicators[tab.Indicators.Count - 1];

            for (int i = 0; i < parameters.Length; i++)
            {
                indNew2.Parameters[i] = parameters[i];
            }

            indNew2.CanDelete = true;

            SynchFirstTab();
            SaveIndicators();
        }

        private void BotTabScreener_IndicatorUpdateEvent()
        {
            SynchFirstTab();
        }

        #endregion

        #region Creating / deleting / storing market depth indicators

        /// <summary>
        /// Создать стаканный индикатор для скринера.
        /// Индикатор создаётся на каждой вкладке скринера (по каждой бумаге).
        /// </summary>
        /// <param name="num">Номер индикатора (уникальный в рамках скринера).</param>
        /// <param name="type">Тип индикатора (имя класса, напр. "Spread", "Iceberg").</param>
        /// <param name="param">Параметры индикатора в порядке объявления (без HistoryDepth).</param>
        /// <param name="canDelete">Может ли пользователь удалить индикатор.</param>
        public void CreateMarketDepthIndicator(int num, string type, List<string> param, bool canDelete)
        {
            try
            {
                if (_marketDepthIndicators.Find(ind => ind.Num == num) != null)
                {
                    NeedToReloadTabs = true;
                    return;
                }

                IndicatorOnTabs indicator = new IndicatorOnTabs();
                indicator.Num = num;
                indicator.Type = type;
                indicator.NameArea = "";
                indicator.CanDelete = canDelete;

                if (param != null)
                {
                    indicator.Parameters = param;
                }

                _marketDepthIndicators.Add(indicator);

                SaveMarketDepthIndicators();
                ReloadMarketDepthIndicatorsOnTabs();
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void LoadMarketDepthIndicators()
        {
            if (!File.Exists(EnginePaths.Get(TabName + @"ScreenerMarketDepthIndicators.txt")))
            {
                return;
            }

            try
            {
                using (StreamReader reader = new StreamReader(EnginePaths.Get(TabName + @"ScreenerMarketDepthIndicators.txt")))
                {
                    while (reader.EndOfStream == false)
                    {
                        string str = reader.ReadLine();

                        IndicatorOnTabs ind = new IndicatorOnTabs();
                        ind.SetFromStr(str);
                        _marketDepthIndicators.Add(ind);
                    }

                    reader.Close();
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void SaveMarketDepthIndicators()
        {
            if (_isDeleted)
            {
                return;
            }

            try
            {
                using (StreamWriter writer = new StreamWriter(EnginePaths.Get(TabName + @"ScreenerMarketDepthIndicators.txt"), false))
                {
                    for (int i = 0; i < _marketDepthIndicators.Count; i++)
                    {
                        writer.WriteLine(_marketDepthIndicators[i].GetSaveStr());
                    }

                    writer.Close();
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Стаканные индикаторы скринера
        /// </summary>
        public List<IndicatorOnTabs> _marketDepthIndicators = new List<IndicatorOnTabs>();

        public void ReloadMarketDepthIndicatorsOnTabs()
        {
            for (int i = 0; i < _marketDepthIndicators.Count; i++)
            {
                CreateMarketDepthIndicatorOnTabs(_marketDepthIndicators[i]);
            }
        }

        private void CreateMarketDepthIndicatorOnTabs(IndicatorOnTabs ind)
        {
            for (int i = 0; i < Tabs.Count; i++)
            {
                string name = ind.Num + ind.Type + TabName;

                AMarketDepth newIndicator = Tabs[i].MarketDepthIndicators.CreateIndicator(ind.Type, name, ind.CanDelete);

                if (newIndicator == null)
                {
                    continue;
                }

                SetMarketDepthIndicatorParameters(newIndicator, ind.Parameters);

                newIndicator.Save();
            }
        }

        private void SetMarketDepthIndicatorParameters(AMarketDepth indicator, List<string> parameters)
        {
            if (parameters == null || parameters.Count == 0)
            {
                return;
            }

            List<IParameterMarketDepth> userParams = new List<IParameterMarketDepth>();

            for (int i = 0; i < indicator.Parameters.Count; i++)
            {
                if (indicator.Parameters[i].Name != "HistoryDepth")
                {
                    userParams.Add(indicator.Parameters[i]);
                }
            }

            if (parameters.Count != userParams.Count)
            {
                return;
            }

            for (int i = 0; i < userParams.Count; i++)
            {
                IParameterMarketDepth param = userParams[i];
                string value = parameters[i];

                if (param.Type == MarketDepthParameterType.Int)
                {
                    ((ParameterMarketDepthInt)param).ValueInt = Convert.ToInt32(value);
                }
                else if (param.Type == MarketDepthParameterType.Decimal)
                {
                    ((ParameterMarketDepthDecimal)param).ValueDecimal = value.ToDecimal();
                }
                else if (param.Type == MarketDepthParameterType.Bool)
                {
                    ((ParameterMarketDepthBool)param).ValueBool = Convert.ToBoolean(value);
                }
                else if (param.Type == MarketDepthParameterType.String)
                {
                    ((ParameterMarketDepthString)param).ValueString = value;
                }
            }
        }

        #endregion

        #region Log

        /// <summary>
        /// Send log message
        /// </summary>
        public void SendNewLogMessage(string message, LogMessageType type)
        {
            if (LogMessageEvent != null)
            {
                LogMessageEvent(message, type);
            }
            else if (type == LogMessageType.Error)
            {
                ServerMaster.SendNewLogMessage(message, LogMessageType.Error);
            }
        }

        // Teardown catch handlers stay non-throwing. A failing log pipeline is swallowed here.
        private void SafeLog(Exception error)
        {
            try
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
            catch (Exception logError)
            {
                System.Diagnostics.Debug.WriteLine(error + " | log delivery failed: " + logError);
            }
        }

        /// <summary>
        /// New log message event
        /// </summary>
        public event Action<string, LogMessageType> LogMessageEvent;

        #endregion

        #region External position management

        /// <summary>
        /// Close all market positions
        /// </summary>
        public void CloseAllPositionAtMarket()
        {
            try
            {
                if (Tabs == null)
                {
                    return;
                }

                for (int i = 0; i < Tabs.Count; i++)
                {
                    Tabs[i].CloseAllAtMarket();
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Get tab by position number
        /// </summary>
        /// <param name="positionNum">position number</param>
        public BotTabSimple GetTabWithThisPosition(int positionNum)
        {
            try
            {
                BotTabSimple tabWithPosition = null;

                for (int i = 0; i < Tabs.Count; i++)
                {
                    List<Position> posOnThisTab = Tabs[i].PositionsAll;

                    for (int i2 = 0; i2 < posOnThisTab.Count; i2++)
                    {
                        if (posOnThisTab[i2].Number == positionNum)
                        {
                            tabWithPosition = Tabs[i];
                        }
                    }

                    if (tabWithPosition != null)
                    {
                        break;
                    }
                }

                return tabWithPosition;
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
            return null;
        }

        /// <summary>
        /// All tab positions
        /// </summary>
        public List<Position> PositionsOpenAll
        {
            get
            {
                List<Position> positions = new List<Position>();

                for (int i = 0; i < Tabs.Count; i++)
                {
                    List<Position> curPoses = Tabs[i].PositionsOpenAll;

                    if (curPoses.Count != 0)
                    {
                        positions.AddRange(curPoses);
                    }
                }

                return positions;
            }
        }

        /// <summary>
        /// Number of sources with open or opening positions.
        /// </summary>
        public int SourceWithOpenPositionsCount
        {
            get
            {
                int result = 0;

                for (int i = 0; i < Tabs.Count; i++)
                {
                    List<Position> curPoses = Tabs[i].PositionsOpenAll;

                    if (curPoses.Count != 0)
                    {
                        result++;
                    }
                }

                return result;
            }
        }

        /// <summary>
        /// Number of sources with grids
        /// </summary>
        public int SourceWithGridsCount
        {
            get
            {
                int result = 0;

                for (int i = 0; i < Tabs.Count; i++)
                {
                    BotTabSimple tab = Tabs[i];

                    if (tab.GridsMaster.TradeGrids.Count != 0)
                    {
                        result++;
                    }
                }

                return result;
            }
        }

        #endregion

        #region Events

        /// <summary>
        /// Subscribe to events in the tab
        /// </summary>
        private void SubscribeOnTab(BotTabSimple tab)
        {
            tab.LogMessageEvent += LogMessageEvent;

            tab.CandleFinishedEvent += (List<Candle> candles) =>
            {
                if (CandleFinishedEvent != null && EventsIsOn)
                {
                    CandleFinishedEvent(candles, tab);
                }

                if (CandleFinishedWithScreenerEvent != null && EventsIsOn)
                {
                    CandleFinishedWithScreenerEvent(candles, tab, this);
                }

                SynchFinishCandlesMethod(candles, tab);
            };

            tab.CandleUpdateEvent += (List<Candle> candles) =>
            {
                if (CandleUpdateEvent != null && EventsIsOn)
                {
                    CandleUpdateEvent(candles, tab);
                }

                if (CandleUpdateWithScreenerEvent != null && EventsIsOn)
                {
                    CandleUpdateWithScreenerEvent(candles, tab, this);
                }
            };
            tab.NewTickEvent += (Trade trade) =>
            {
                if (NewTickEvent != null && EventsIsOn)
                {
                    NewTickEvent(trade, tab);
                }

                if (NewTickWithScreenerEvent != null && EventsIsOn)
                {
                    NewTickWithScreenerEvent(trade, tab, this);
                }
            };
            tab.MyTradeEvent += (MyTrade trade) =>
            {
                Action<MyTrade, BotTabSimple> handler = MyTradeEvent;
                if (handler != null && EventsIsOn)
                {
                    handler(trade, tab);
                }

                if (MyTradeWithScreenerEvent != null && EventsIsOn)
                {
                    MyTradeWithScreenerEvent(trade, tab, this);
                }
            };
            tab.MyTradeEvent += (MyTrade trade) =>
            {
                Action<MyTrade, BotTabSimple> handler = MyTradeEvent;
                if (handler != null && EventsIsOn)
                {
                    handler(trade, tab);
                }
            };
            tab.OrderUpdateEvent += (Order order) =>
            {
                if (OrderUpdateEvent != null && EventsIsOn)
                {
                    OrderUpdateEvent(order, tab);
                }

                if (OrderUpdateWithScreenerEvent != null && EventsIsOn)
                {
                    OrderUpdateWithScreenerEvent(order, tab, this);
                }
            };
            tab.MarketDepthUpdateEvent += (MarketDepth md) =>
            {
                if (MarketDepthUpdateEvent != null && EventsIsOn)
                {
                    MarketDepthUpdateEvent(md, tab);
                }

                if (MarketDepthUpdateWithScreenerEvent != null && EventsIsOn)
                {
                    MarketDepthUpdateWithScreenerEvent(md, tab, this);
                }
            };

            tab.BestBidAskChangeEvent += (decimal bid, decimal ask) =>
            {
                if (BestBidAskChangeEvent != null && EventsIsOn)
                {
                    BestBidAskChangeEvent(bid, ask, tab);
                }

                if (BestBidAskChangeWithScreenerEvent != null && EventsIsOn)
                {
                    BestBidAskChangeWithScreenerEvent(bid, ask, tab, this);
                }
            };

            tab.PositionClosingSuccesEvent += (Position pos) =>
            {
                if (PositionClosingSuccesEvent != null && EventsIsOn)
                {
                    PositionClosingSuccesEvent(pos, tab);
                }

                if (PositionClosingSuccesWithScreenerEvent != null && EventsIsOn)
                {
                    PositionClosingSuccesWithScreenerEvent(pos, tab, this);
                }
            };
            tab.PositionOpeningSuccesEvent += (Position pos) =>
            {
                if (PositionOpeningSuccesEvent != null && EventsIsOn)
                {
                    PositionOpeningSuccesEvent(pos, tab);
                }

                if (PositionOpeningSuccesWithScreenerEvent != null && EventsIsOn)
                {
                    PositionOpeningSuccesWithScreenerEvent(pos, tab, this);
                }
            };
            tab.PositionNetVolumeChangeEvent += (Position pos) =>
            {
                if (PositionNetVolumeChangeEvent != null && EventsIsOn)
                {
                    PositionNetVolumeChangeEvent(pos, tab);
                }

                if (PositionNetVolumeChangeWithScreenerEvent != null && EventsIsOn)
                {
                    PositionNetVolumeChangeWithScreenerEvent(pos, tab, this);
                }
            };
            tab.PositionOpeningFailEvent += (Position pos) =>
            {
                if (PositionOpeningFailEvent != null && EventsIsOn)
                {
                    PositionOpeningFailEvent(pos, tab);
                }

                if (PositionOpeningFailWithScreenerEvent != null && EventsIsOn)
                {
                    PositionOpeningFailWithScreenerEvent(pos, tab, this);
                }
            };
            tab.PositionClosingFailEvent += (Position pos) =>
            {
                if (PositionClosingFailEvent != null && EventsIsOn)
                {
                    PositionClosingFailEvent(pos, tab);
                }

                if (PositionClosingFailWithScreenerEvent != null && EventsIsOn)
                {
                    PositionClosingFailWithScreenerEvent(pos, tab, this);
                }
            };
            tab.PositionStopActivateEvent += (Position pos) =>
            {
                if (PositionStopActivateEvent != null && EventsIsOn)
                {
                    PositionStopActivateEvent(pos, tab);
                }

                if (PositionStopActivateWithScreenerEvent != null && EventsIsOn)
                {
                    PositionStopActivateWithScreenerEvent(pos, tab, this);
                }
            };
            tab.PositionProfitActivateEvent += (Position pos) =>
            {
                if (PositionProfitActivateEvent != null && EventsIsOn)
                {
                    PositionProfitActivateEvent(pos, tab);
                }

                if (PositionProfitActivateWithScreenerEvent != null && EventsIsOn)
                {
                    PositionProfitActivateWithScreenerEvent(pos, tab, this);
                }
            };
            tab.PositionBuyAtStopActivateEvent += (Position pos) =>
            {
                if (PositionBuyAtStopActivateEvent != null && EventsIsOn)
                {
                    PositionBuyAtStopActivateEvent(pos, tab);
                }

                if (PositionBuyAtStopActivateWithScreenerEvent != null && EventsIsOn)
                {
                    PositionBuyAtStopActivateWithScreenerEvent(pos, tab, this);
                }
            };
            tab.PositionSellAtStopActivateEvent += (Position pos) =>
            {
                if (PositionSellAtStopActivateEvent != null && EventsIsOn)
                {
                    PositionSellAtStopActivateEvent(pos, tab);
                }

                if (PositionSellAtStopActivateWithScreenerEvent != null && EventsIsOn)
                {
                    PositionSellAtStopActivateWithScreenerEvent(pos, tab, this);
                }
            };
        }

        /// <summary>
        /// New tab creation event
        /// </summary>
        public event Action<BotTabSimple> NewTabCreateEvent;

        /// <summary>
        /// New tab creation event. Screener is passed in the last parameter
        /// </summary>
        public event Action<BotTabSimple, BotTabScreener> NewTabCreateWithScreenerEvent;

        /// <summary>
        /// Last candle finished
        /// </summary>
        public event Action<List<Candle>, BotTabSimple> CandleFinishedEvent;

        /// <summary>
        /// Last candle update
        /// </summary>
        public event Action<List<Candle>, BotTabSimple> CandleUpdateEvent;

        /// <summary>
        /// New trades
        /// </summary>
        public event Action<Trade, BotTabSimple> NewTickEvent;

        /// <summary>
        /// My new trade event
        /// </summary>
        public event Action<MyTrade, BotTabSimple> MyTradeEvent;

        /// <summary>
        /// Updated order
        /// </summary>
        public event Action<Order, BotTabSimple> OrderUpdateEvent;

        /// <summary>
        /// New marketDepth
        /// </summary>
        public event Action<MarketDepth, BotTabSimple> MarketDepthUpdateEvent;

        /// <summary>
        /// Bid ask change
        /// </summary>
        public event Action<decimal, decimal, BotTabSimple> BestBidAskChangeEvent;

        /// <summary>
        /// Position successfully closed
        /// </summary>
        public event Action<Position, BotTabSimple> PositionClosingSuccesEvent;

        /// <summary>
        /// Position successfully opened
        /// </summary>
        public event Action<Position, BotTabSimple> PositionOpeningSuccesEvent;

        /// <summary>
        /// Open position volume has changed
        /// </summary>
        public event Action<Position, BotTabSimple> PositionNetVolumeChangeEvent;

        /// <summary>
        /// Opening position failed
        /// </summary>
        public event Action<Position, BotTabSimple> PositionOpeningFailEvent;

        /// <summary>
        /// Position closing failed
        /// </summary>
        public event Action<Position, BotTabSimple> PositionClosingFailEvent;

        /// <summary>
        /// A stop order is activated for the position
        /// </summary>
        public event Action<Position, BotTabSimple> PositionStopActivateEvent;

        /// <summary>
        /// A profit order is activated for the position
        /// </summary>
        public event Action<Position, BotTabSimple> PositionProfitActivateEvent;

        /// <summary>
        /// Stop order buy activated
        /// </summary>
        public event Action<Position, BotTabSimple> PositionBuyAtStopActivateEvent;

        /// <summary>
        /// Stop order sell activated
        /// </summary>
        public event Action<Position, BotTabSimple> PositionSellAtStopActivateEvent;

        /// <summary>
        /// Last candle finished. Screener is passed in the last parameter
        /// </summary>
        public event Action<List<Candle>, BotTabSimple, BotTabScreener> CandleFinishedWithScreenerEvent;

        /// <summary>
        /// Last candle update. Screener is passed in the last parameter
        /// </summary>
        public event Action<List<Candle>, BotTabSimple, BotTabScreener> CandleUpdateWithScreenerEvent;

        /// <summary>
        /// New trades. Screener is passed in the last parameter
        /// </summary>
        public event Action<Trade, BotTabSimple, BotTabScreener> NewTickWithScreenerEvent;

        /// <summary>
        /// My new trade event. Screener is passed in the last parameter
        /// </summary>
        public event Action<MyTrade, BotTabSimple, BotTabScreener> MyTradeWithScreenerEvent;

        /// <summary>
        /// Updated order. Screener is passed in the last parameter
        /// </summary>
        public event Action<Order, BotTabSimple, BotTabScreener> OrderUpdateWithScreenerEvent;

        /// <summary>
        /// New marketDepth. Screener is passed in the last parameter
        /// </summary>
        public event Action<MarketDepth, BotTabSimple, BotTabScreener> MarketDepthUpdateWithScreenerEvent;

        /// <summary>
        /// Bid ask change. Screener is passed in the last parameter
        /// </summary>
        public event Action<decimal, decimal, BotTabSimple, BotTabScreener> BestBidAskChangeWithScreenerEvent;

        /// <summary>
        /// Position successfully closed. Screener is passed in the last parameter
        /// </summary>
        public event Action<Position, BotTabSimple, BotTabScreener> PositionClosingSuccesWithScreenerEvent;

        /// <summary>
        /// Position successfully opened. Screener is passed in the last parameter
        /// </summary>
        public event Action<Position, BotTabSimple, BotTabScreener> PositionOpeningSuccesWithScreenerEvent;

        /// <summary>
        /// Open position volume has changed. Screener is passed in the last parameter
        /// </summary>
        public event Action<Position, BotTabSimple, BotTabScreener> PositionNetVolumeChangeWithScreenerEvent;

        /// <summary>
        /// Opening position failed. Screener is passed in the last parameter
        /// </summary>
        public event Action<Position, BotTabSimple, BotTabScreener> PositionOpeningFailWithScreenerEvent;

        /// <summary>
        /// Position closing failed. Screener is passed in the last parameter
        /// </summary>
        public event Action<Position, BotTabSimple, BotTabScreener> PositionClosingFailWithScreenerEvent;

        /// <summary>
        /// A stop order is activated for the position. Screener is passed in the last parameter
        /// </summary>
        public event Action<Position, BotTabSimple, BotTabScreener> PositionStopActivateWithScreenerEvent;

        /// <summary>
        /// A profit order is activated for the position. Screener is passed in the last parameter
        /// </summary>
        public event Action<Position, BotTabSimple, BotTabScreener> PositionProfitActivateWithScreenerEvent;

        /// <summary>
        /// Stop order buy activated. Screener is passed in the last parameter
        /// </summary>
        public event Action<Position, BotTabSimple, BotTabScreener> PositionBuyAtStopActivateWithScreenerEvent;

        /// <summary>
        /// Stop order sell activated. Screener is passed in the last parameter
        /// </summary>
        public event Action<Position, BotTabSimple, BotTabScreener> PositionSellAtStopActivateWithScreenerEvent;

        /// <summary>
        /// Source removed
        /// </summary>
        public event Action TabDeletedEvent;

        #endregion

        #region Synch finish candles Event

        private void BotTabScreener_EndNextMinuteWithCandlesEvent()
        {
            try
            {
                if (CandlesSyncFinishedEvent != null)
                {
                    CandlesSyncFinishedEvent(Tabs);
                }

                if (CandlesSyncFinishedWithScreenerEvent != null)
                {
                    CandlesSyncFinishedWithScreenerEvent(Tabs, this);
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void SynchFinishCandlesMethod(List<Candle> candles, BotTabSimple tab)
        {
            try
            {
                // это работает для реала только. В тестере другая схема, через завершение времени в котором были свечи
                // у скринера завершилась первая свеча в реале
                // высылаем поток, который через 2 секунды оповестит все внешние системы о том что свечи завершились

                if (StartProgram != StartProgram.IsOsTrader)
                {
                    return;
                }

                if (CandlesSyncFinishedEvent == null)
                {
                    return;
                }

                if (candles == null || candles.Count == 0)
                {
                    return;
                }

                DateTime candleTime = candles[^1].TimeStart;

                if (_lastTimeSendCandleSyncFinishedEvent == candleTime)
                {
                    return;
                }

                _lastTimeSendCandleSyncFinishedEvent = candleTime;

                Thread worker = new Thread(TrySendCandleSyncFinishedEventInReal);
                worker.Start();
                return;
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private DateTime _lastTimeSendCandleSyncFinishedEvent;

        private void TrySendCandleSyncFinishedEventInReal()
        {
            try
            {
                Thread.Sleep(2000);

                CandlesSyncFinishedEvent(Tabs);

                if (CandlesSyncFinishedWithScreenerEvent != null)
                {
                    CandlesSyncFinishedWithScreenerEvent(Tabs, this);
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Candles have finished for all screener sources.
        /// </summary>
        public event Action<List<BotTabSimple>> CandlesSyncFinishedEvent;

        /// <summary>
        /// Candles have finished for all screener sources. Screener is passed in the last parameter
        /// </summary>
        public event Action<List<BotTabSimple>, BotTabScreener> CandlesSyncFinishedWithScreenerEvent;

        #endregion

    }

    /// <summary>
    /// Class for storing indicators that should be on tabs
    /// </summary>
    public class IndicatorOnTabs
    {
        /// <summary>
        /// Indicator number
        /// </summary>
        public int Num;

        /// <summary>
        /// Indicator type
        /// </summary>
        public string Type;

        /// <summary>
        /// Area name on the chart
        /// </summary>
        public string NameArea;

        /// <summary>
        /// Parameters for the indicator
        /// </summary>
        public List<string> Parameters = new List<string>();

        /// <summary>
        /// Can the indicator be removed
        /// </summary>
        public bool CanDelete;

        /// <summary>
        /// Take the save string
        /// </summary>
        public string GetSaveStr()
        {
            string result = "";

            result += Type + "$" + NameArea + "$" + Num + "$" + CanDelete;

            for (int i = 0; Parameters != null && i < Parameters.Count; i++)
            {
                result += "$";

                result += Parameters[i];

            }

            return result;
        }

        /// <summary>
        /// Set class from save string
        /// </summary>
        public void SetFromStr(string saveStr)
        {
            string[] str = saveStr.Split('$');

            Type = str[0];
            NameArea = str[1];
            Num = Convert.ToInt32(str[2]);

            int startInd = 3;

            if (str.Length > 3)
            {
                CanDelete = Convert.ToBoolean(str[3]);
                startInd++;
            }

            Parameters = new List<string>();

            for (int i = startInd; i < str.Length; i++)
            {
                Parameters.Add(str[i]);
            }
        }

    }
}
