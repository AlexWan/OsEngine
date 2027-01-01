/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using OsEngine.Alerts;
using OsEngine.Attributes;
using OsEngine.Entity;
using OsEngine.Journal;
using OsEngine.Journal.Internal;
using OsEngine.Language;
using OsEngine.Logging;
using OsEngine.Market;
using OsEngine.Market.Servers;
using OsEngine.Market.Servers.Tester;
using OsEngine.OsTrader.Panels.Tab;
using OsEngine.OsTrader.RiskManager;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms.Integration;
using System.Windows.Shapes;

namespace OsEngine.OsTrader.Panels
{
    /// <summary>
    /// types of sources for the robot 
    /// </summary>
    public enum BotTabType
    {
        /// <summary>
        /// source for trading one security
        /// </summary>
        Simple,

        /// <summary>
        /// source for index creation
        /// </summary>
        Index,

        /// <summary>
        /// source for creating and displaying a cluster chart
        /// </summary>
        Cluster,

        /// <summary>
        /// source for trading multiple securities
        /// </summary>
        Screener,

        /// <summary>
        ///  source for trading pairs
        /// </summary>
        Pair,

        /// <summary>
        /// source for trading currency arbitrage
        /// </summary>
        Polygon,

        /// <summary>
        ///  source for the news feed
        /// </summary>
        News,

        /// <summary>
        /// source for options trading
        /// </summary>
        Options
    }

    /// <summary>
    /// parent for all robots in the program
    /// </summary>
    public abstract class BotPanel
    {
        #region Service

        protected BotPanel(string name, StartProgram startProgram)
        {
            NameStrategyUniq = name;
            StartProgram = startProgram;

            ReloadTab();

            _riskManager = new RiskManager.RiskManager(NameStrategyUniq, startProgram);
            _riskManager.RiskManagerAlarmEvent += _riskManager_RiskManagerAlarmEvent;

            Log = new Log(name, startProgram);
            Log.Listen(this);

            ParamGuiSettings = new ParamGuiSettings();
            ParamGuiSettings.LogMessageEvent += SendNewLogMessage;

            OsTraderMaster.CriticalErrorEvent += OsTraderMaster_CriticalErrorEvent;

            AttributeInitializer attributeInitializer = new(this);
            attributeInitializer.InitAttributes();
        }

        private void OsTraderMaster_CriticalErrorEvent()
        {
            new Thread(() =>
            {
                Thread.Sleep(20000);
                try
                {
                    if (CriticalErrorEvent != null)
                    {
                        CriticalErrorEvent(CriticalErrorHandler.ErrorMessage);
                    }

                }
                catch (Exception error)
                {
                    SendNewLogMessage(error.Message, LogMessageType.Error);
                }
            }).Start();

        }

        protected event Action<string> CriticalErrorEvent;

        public void Clear()
        {
            try
            {
                List<IIBotTab> tabsSnapshot = GetBotTabsSnapshot();

                if (tabsSnapshot.Count == 0)
                {
                    return;
                }

                for (int i = 0; i < tabsSnapshot.Count; i++)
                {
                    // BUG-0696: one failing tab must not leave the rest uncleaned
                    try
                    {
                        tabsSnapshot[i].Clear();
                    }
                    catch (Exception error)
                    {
                        SafeLogError("BotPanel " + NameStrategyUniq + " Clear failed on tab[" + i + "] "
                            + tabsSnapshot[i].TabType + " " + tabsSnapshot[i].TabName + ": " + error.ToString());
                    }
                }
            }
            catch (Exception error)
            {
                SafeLogError(error.ToString());
            }
            finally
            {
                try
                {
                    Log?.Clear();
                }
                catch (Exception error)
                {
                    // BUG-0696 (OdTS A3): Clear() must not throw outward from finally
                    SafeLogError(error.ToString());
                }
            }
        }

        /// <summary>
        /// Tabs captured by MarkDeleting or DeleteUi and replayed in TeardownHeavy
        /// </summary>
        private List<IIBotTab> _tabsToDelete;

        /// <summary>
        /// Delete-in-progress latch. The second concurrent delete of the same panel must be a no-op: a parallel
        /// second teardown would double connector, journal and risk-manager disposal
        /// </summary>
        private int _deleteStarted;

        /// <summary>
        /// Latches the delete-in-progress flag. Returns false when deletion of this panel has already started
        /// </summary>
        public bool TryBeginDelete()
        {
            return System.Threading.Interlocked.CompareExchange(ref _deleteStarted, 1, 0) == 0;
        }

        /// <summary>
        /// First deletion step from any thread: the flag plus detaching silences inbound feeds
        /// so no handler can re-enter the teardown while the UI segment runs
        /// </summary>
        public void MarkDeleting()
        {
            try
            {
                OsTraderMaster.CriticalErrorEvent -= OsTraderMaster_CriticalErrorEvent;

                if (_riskManager != null)
                {
                    _riskManager.RiskManagerAlarmEvent -= _riskManager_RiskManagerAlarmEvent;
                }

                List<IIBotTab> tabsSnapshot = GetBotTabsSnapshot();

                for (int i = 0; i < tabsSnapshot.Count; i++)
                {
                    try
                    {
                        if (tabsSnapshot[i] is BotTabSimple simpleTab)
                        {
                            simpleTab.DetachServerEvents();
                        }
                    }
                    catch (Exception error)
                    {
                        SafeLogError("BotPanel " + NameStrategyUniq + " MarkDeleting detach failed on tab[" + i + "] "
                            + tabsSnapshot[i].TabType + " " + tabsSnapshot[i].TabName + ": " + error.ToString());
                    }
                }

                _tabsToDelete = tabsSnapshot;
            }
            catch (Exception error)
            {
                SafeLogError(error.ToString());
            }
        }

        public void Delete()
        {
            DeleteUi();
            TeardownHeavy();
        }

        /// <summary>
        /// UI-thread segment of deletion: window close, paint stop, Clear and interop teardown of the tabs
        /// </summary>
        public void DeleteUi()
        {
            try
            {
                try
                {
                    _chartUi?.Close();
                }
                catch
                {
                    // ignore
                }

                try
                {
                    _journalUi?.Close();
                }
                catch
                {
                    // ignore
                }

                OsTraderMaster.CriticalErrorEvent -= OsTraderMaster_CriticalErrorEvent;

                List<IIBotTab> tabsSnapshot = _tabsToDelete ?? GetBotTabsSnapshot();
                _tabsToDelete = tabsSnapshot;

                for (int i = 0; i < tabsSnapshot.Count; i++)
                {
                    // BUG-0696: three phase guards per tab — a throw in one phase must not
                    // skip the next phases of this same tab (zombie tab, 0693 fallout)
                    try
                    {
                        try
                        {
                            tabsSnapshot[i].StopPaint();
                        }
                        catch (Exception error)
                        {
                            SafeLogError("BotPanel " + NameStrategyUniq + " Delete StopPaint failed on tab[" + i + "] "
                                + tabsSnapshot[i].TabType + " " + tabsSnapshot[i].TabName + ": " + error.ToString());
                        }

                        try
                        {
                            tabsSnapshot[i].Clear();
                        }
                        catch (Exception error)
                        {
                            SafeLogError("BotPanel " + NameStrategyUniq + " Delete Clear failed on tab[" + i + "] "
                                + tabsSnapshot[i].TabType + " " + tabsSnapshot[i].TabName + ": " + error.ToString());
                        }

                        try
                        {
                            // simple tabs split UI and heavy teardown; screener tabs keep the single-pass Delete
                            if (tabsSnapshot[i] is BotTabSimple simpleTab)
                            {
                                simpleTab.DeleteUi();
                            }
                            else
                            {
                                tabsSnapshot[i].Delete();
                            }
                        }
                        catch (Exception error)
                        {
                            SafeLogError("BotPanel " + NameStrategyUniq + " Delete Delete failed on tab[" + i + "] "
                                + tabsSnapshot[i].TabType + " " + tabsSnapshot[i].TabName + ": " + error.ToString());
                        }
                    }
                    finally
                    {
                        // unsubscription in finally: it runs even when a phase threw
                        tabsSnapshot[i].LogMessageEvent -= SendNewLogMessage;

                        if (tabsSnapshot[i].TabType == BotTabType.Screener)
                        {
                            ((BotTabScreener)tabsSnapshot[i]).NewTabCreateEvent -= BotPanel_NewTabCreateEvent;
                        }
                    }
                }

                lock (_botTabsLocker)
                {
                    if (_botTabs != null)
                    {
                        _botTabs.Clear();
                    }

                    _botTabs = null;
                }

                if (_tabBotTab != null)
                {
                    _tabBotTab.SelectionChanged -= _tabBotTab_SelectionChanged;
                    _tabBotTab = null;
                }

                _gridChart = null;
                _hostChart = null;
                _hostGlass = null;
                _hostOpenDeals = null;
                _hostCloseDeals = null;
                _rectangle = null;
                _hostAlerts = null;
                _textBoxLimitPrice = null;
                _gridChartControlPanel = null;
                _tabControlControl = null;
            }
            catch (Exception error)
            {
                SafeLogError(error.ToString());
            }
        }

        /// <summary>
        /// Worker-thread segment of deletion: tab heavy parts, risk manager, files and the final event
        /// </summary>
        public void TeardownHeavy()
        {
            try
            {
                List<IIBotTab> tabsSnapshot = _tabsToDelete ?? GetBotTabsSnapshot();

                for (int i = 0; i < tabsSnapshot.Count; i++)
                {
                    if (tabsSnapshot[i] is BotTabSimple simpleTab)
                    {
                        try
                        {
                            simpleTab.TeardownHeavy();
                        }
                        catch (Exception error)
                        {
                            SafeLogError("BotPanel " + NameStrategyUniq + " Delete TeardownHeavy failed on tab[" + i + "] "
                                + simpleTab.TabType + " " + simpleTab.TabName + ": " + error.ToString());
                        }
                    }
                }

                _tabsToDelete = null;

                if (_riskManager != null)
                {
                    _riskManager.RiskManagerAlarmEvent -= _riskManager_RiskManagerAlarmEvent;
                    _riskManager.Delete();
                    _riskManager = null;
                }

                // BUG-0696: guard on the WHOLE block — a throw in File.Delete must not
                // skip Log.Delete below (unsubscribe + null go first, order kept)
                try
                {
                    if (ParamGuiSettings != null)
                    {
                        ParamGuiSettings.LogMessageEvent -= SendNewLogMessage;
                        ParamGuiSettings = null;

                        if (File.Exists(EnginePaths.Get(NameStrategyUniq + @"Parametrs.txt")))
                        {
                            File.Delete(EnginePaths.Get(NameStrategyUniq + @"Parametrs.txt"));
                        }
                    }
                }
                catch (Exception error)
                {
                    SafeLogError(error.ToString());
                }

                try
                {
                    if (Log != null)
                    {
                        Log.Delete();
                    }
                }
                catch (Exception error)
                {
                    SafeLogError(error.ToString());
                }
                Log = null;

                try
                {
                    if (Parameters != null)
                    {
                        for (int i = 0; i < Parameters.Count; i++)
                        {
                            Parameters[i].ValueChange -= Parameter_ValueChange;
                        }

                        Parameters.Clear();
                    }
                }
                catch (Exception error)
                {
                    SafeLogError(error.ToString());
                }
                Parameters = null;

                if (DeleteEvent != null)
                {
                    try
                    {
                        DeleteEvent();
                    }
                    catch (Exception ex)
                    {
                        SafeLogError(ex.ToString());
                    }
                }
            }
            catch (Exception error)
            {
                SafeLogError(error.ToString());
            }
        }

        #endregion

        #region Settings and Properties

        /// <summary>
        /// unique robot name
        /// </summary>
        public string NameStrategyUniq;

        /// <summary>
        /// bot class name
        /// </summary>
        public virtual string GetNameStrategyType() => GetType().Name;

        /// <summary>
        /// file name if it is a robot from the file system
        /// </summary>
        public string FileName;

        /// <summary>
        /// the name the user wants to see in the interface
        /// </summary>
        public string PublicName;

        /// <summary>
        /// internal key of the base robot group
        /// </summary>
        public const string BaseGroupName = "Base";

        /// <summary>
        /// the group to which the robot belongs in the bots list. Base group by default
        /// </summary>
        public string BotGroup = BaseGroupName;

        /// <summary>
        /// the program that launched the robot. Tester  Robot  Optimizer
        /// </summary>
        public StartProgram StartProgram;

        /// <summary>
        /// indicates if the robot is an included script
        /// </summary>
        public bool IsScript;

        /// <summary>
        /// a description of the robot's operating logic. Displayed in the menu for selecting a robot to create
        /// </summary>
        public string Description;

        /// <summary>
        /// take logs panel  
        /// </summary>
        public List<Journal.Journal> GetJournals()
        {
            List<Journal.Journal> journals = new List<Journal.Journal>();

            List<IIBotTab> tabsSnapshot = GetBotTabsSnapshot();

            for (int i = 0; i < tabsSnapshot.Count; i++)
            {
                IIBotTab tab = tabsSnapshot[i];

                if (tab.TabType == BotTabType.Simple)
                {
                    Journal.Journal journal = ((BotTabSimple)tab).GetJournal();
                    // A tab deleted in parallel has no journal. A null in this list breaks every
                    // consumer that enumerates it (RiskManager, tester/optimizer status, GPV)
                    if (journal != null)
                    {
                        journals.Add(journal);
                    }
                }
                else if (tab.TabType == BotTabType.Screener)
                {
                    List<Journal.Journal> journalsOnTab = ((BotTabScreener)tab).GetJournals();

                    if (journalsOnTab == null ||
                        journalsOnTab.Count == 0)
                    {
                        continue;
                    }

                    journals.AddRange(journalsOnTab);
                }
                else if (tab.TabType == BotTabType.Pair)
                {
                    List<Journal.Journal> journalsOnTab = ((BotTabPair)tab).GetJournals();

                    if (journalsOnTab == null ||
                        journalsOnTab.Count == 0)
                    {
                        continue;
                    }

                    journals.AddRange(journalsOnTab);
                }
                else if (tab.TabType == BotTabType.Polygon)
                {
                    List<Journal.Journal> journalsOnTab = ((BotTabPolygon)tab).GetJournals();

                    if (journalsOnTab == null ||
                        journalsOnTab.Count == 0)
                    {
                        continue;
                    }

                    journals.AddRange(journalsOnTab);
                }
            }

            return journals;
        }

        /// <summary>
        /// has the robot connected to the exchange of all tabs
        /// </summary>
        public bool IsConnected
        {
            get
            {
                // Getters return a NEW snapshot per call: re-invoking them on Count/[i]
                // is a refetch race, so each one is fetched once (BUG-0359)
                List<BotTabSimple> simpleTabs = TabsSimple;
                List<BotTabScreener> screenerTabs = TabsScreener;
                List<BotTabIndex> indexTabs = TabsIndex;

                for (int i = 0; simpleTabs != null && i < simpleTabs.Count; i++)
                {
                    if (StartProgram == StartProgram.IsOsTrader)
                    {
                        if (simpleTabs[i].IsConnected == false)
                        {
                            return false;
                        }
                    }
                    else
                    {
                        if (string.IsNullOrEmpty(simpleTabs[i].Connector.SecurityName) == false
                          && simpleTabs[i].IsConnected == false)
                        {
                            return false;
                        }
                    }
                }

                for (int i = 0; screenerTabs != null && i < screenerTabs.Count; i++)
                {
                    if (StartProgram == StartProgram.IsOsTrader)
                    {
                        if (screenerTabs[i].IsConnected == false)
                        {
                            return false;
                        }
                    }
                    else
                    {
                        if (screenerTabs[i].SecuritiesNames != null
                         && screenerTabs[i].SecuritiesNames.Count > 0
                         && screenerTabs[i].IsConnected == false)
                        {
                            return false;
                        }
                    }
                }

                for (int i = 0; indexTabs != null && i < indexTabs.Count; i++)
                {
                    if (StartProgram == StartProgram.IsOsTrader)
                    {
                        if (indexTabs[i].IsConnected == false)
                        {
                            return false;
                        }
                    }
                    else
                    {
                        if (indexTabs[i].Tabs != null
                        && indexTabs[i].Tabs.Count > 0
                        && indexTabs[i].IsConnected == false)
                        {
                            return false;
                        }
                    }
                }

                if (simpleTabs == null
                    && indexTabs == null
                    && screenerTabs == null)
                {
                    return false;
                }

                return true;
            }
        }

        public List<Security> GetSecuritiesInTradeSources()
        {
            try
            {
                List<IIBotTab> tabsSnapshot = GetBotTabsSnapshot();

                if (tabsSnapshot.Count == 0)
                {
                    return null;
                }

                List<Security> securities = new List<Security>();

                for (int i = 0; i < tabsSnapshot.Count; i++)
                {
                    if (tabsSnapshot[i].TabType == BotTabType.Simple)
                    {
                        BotTabSimple tab = (BotTabSimple)tabsSnapshot[i];

                        if (tab.Security != null)
                        {
                            securities.Add(tab.Security);
                        }
                    }
                    if (tabsSnapshot[i].TabType == BotTabType.Screener)
                    {
                        BotTabScreener tab = (BotTabScreener)tabsSnapshot[i];

                        // .Tabs is mutated under _tabsLocker: snapshot via CopyTabsInto (2100 contract)
                        List<BotTabSimple> tabs = new List<BotTabSimple>();
                        tab.CopyTabsInto(tabs);

                        for (int j = 0; j < tabs.Count; j++)
                        {
                            if (tabs[j].Security != null)
                            {
                                securities.Add(tabs[j].Security);
                            }
                        }
                    }
                }

                return securities;
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }

            return null;
        }

        public List<Position> GetPositionsBySecurity(Security security)
        {
            List<Position> result = new List<Position>();

            List<Position> openPoses = OpenPositions;

            for (int i = 0; i < openPoses.Count; i++)
            {
                Position position = openPoses[i];

                string nameInPosition = position.SecurityName.Replace(" TestPaper", "");

                if (nameInPosition == security.Name
                    || nameInPosition == security.Name + "_LONG"
                    || nameInPosition == security.Name + "_SHORT"
                    || nameInPosition == security.Name + "_Long"
                    || nameInPosition == security.Name + "_Short"
                    || nameInPosition == security.Name + "_long"
                    || nameInPosition == security.Name + "_short"
                    )
                {
                    result.Add(position);
                }
            }

            return result;
        }

        public Portfolio GetFirstPortfolio()
        {
            Portfolio portfolio = null;

            List<IIBotTab> tabsSnapshot = GetBotTabsSnapshot();

            for (int i = 0; i < tabsSnapshot.Count; i++)
            {
                IIBotTab tab = tabsSnapshot[i];

                if (tab.TabType == BotTabType.Simple)
                {
                    BotTabSimple simple = (BotTabSimple)tab;

                    if (simple.Portfolio != null)
                    {
                        portfolio = simple.Portfolio;
                        break;
                    }
                }
                else if (tab.TabType == BotTabType.Screener)
                {
                    BotTabScreener screener = (BotTabScreener)tab;

                    // .Tabs is mutated under _tabsLocker: snapshot via CopyTabsInto (2100 contract)
                    List<BotTabSimple> screenerTabs = new List<BotTabSimple>();
                    screener.CopyTabsInto(screenerTabs);

                    for (int j = 0; j < screenerTabs.Count; j++)
                    {
                        if (screenerTabs[j].Portfolio != null)
                        {
                            portfolio = screenerTabs[j].Portfolio;
                            break;
                        }
                    }

                    if (portfolio != null)
                    {
                        break;
                    }
                }
                else if (tab.TabType == BotTabType.Pair)
                {
                    BotTabPair pair = (BotTabPair)tab;

                    List<PairToTrade> pairs = pair.Pairs;

                    if (pairs != null)
                    {
                        for (int j = 0; j < pairs.Count; j++)
                        {
                            if (pairs[j].Tab1.Portfolio != null)
                            {
                                portfolio = pairs[j].Tab1.Portfolio;
                                break;
                            }
                            if (pairs[j].Tab2.Portfolio != null)
                            {
                                portfolio = pairs[j].Tab2.Portfolio;
                                break;
                            }
                        }
                    }

                    if (portfolio != null)
                    {
                        break;
                    }
                }
            }

            return portfolio;
        }

        #endregion

        #region Chart and GUI

        /// <summary>
        /// start drawing this robot
        /// </summary> 
        public void StartPaint(Grid gridChart, WindowsFormsHost hostChart, WindowsFormsHost glass,
            WindowsFormsHost hostOpenDeals, WindowsFormsHost hostCloseDeals,
            WindowsFormsHost boxLog, Rectangle rectangle, WindowsFormsHost hostAlerts,
            TabControl tabBotTab, TextBox textBoxLimitPrice, Grid gridChartControlPanel,
            TextBox textBoxVolume, TabControl tabControlControl, WindowsFormsHost hostGrids)
        {
            if (_isPainting)
            {
                return;
            }

            _gridChart = gridChart;
            _tabBotTab = tabBotTab;
            _hostChart = hostChart;
            _hostGlass = glass;
            _hostOpenDeals = hostOpenDeals;
            _hostCloseDeals = hostCloseDeals;
            _rectangle = rectangle;
            _hostAlerts = hostAlerts;
            _textBoxLimitPrice = textBoxLimitPrice;
            _gridChartControlPanel = gridChartControlPanel;
            _textBoxVolume = textBoxVolume;
            _tabControlControl = tabControlControl;

            if (_tabControlControl != null)
            {
                _tabControlControl.SelectionChanged += _tabControlControl_SelectionChanged;
            }

            _hostGrids = hostGrids;

            try
            {
                if (_tabBotTab == null)
                {
                    return;
                }

                if (!_tabBotTab.Dispatcher.CheckAccess())
                {
                    _tabBotTab.Dispatcher.Invoke(new Action<Grid, WindowsFormsHost, WindowsFormsHost, WindowsFormsHost,
                    WindowsFormsHost, WindowsFormsHost, Rectangle, WindowsFormsHost, TabControl, TextBox,
                    Grid, TextBox, TabControl, WindowsFormsHost>
                    (StartPaint), gridChart, hostChart, glass, hostOpenDeals, hostCloseDeals,
                    boxLog, rectangle, hostAlerts, tabBotTab, textBoxLimitPrice,
                    gridChartControlPanel, textBoxVolume, tabControlControl, hostGrids);
                    return;
                }

                Log.StartPaint(boxLog);

                _isPainting = true;

                ReloadTab();

                if (ActiveTab != null)
                {
                    ChangeActiveTab(ActiveTab.TabNum);
                }
                else
                {
                    if (_tabBotTab != null
                        && _tabBotTab.Items.Count != 0
                        && _tabBotTab.SelectedItem != null)
                    {
                        ChangeActiveTab(_tabBotTab.SelectedIndex);
                    }
                    else if (_tabBotTab != null
                             && _tabBotTab.Items.Count != 0
                             && _tabBotTab.SelectedItem == null)
                    {
                        ChangeActiveTab(0);
                    }
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// stop drawing this robot
        /// </summary>
        public void StopPaint()
        {
            if (_isPainting == false)
            {
                return;
            }
            try
            {
                if (!_tabBotTab.Dispatcher.CheckAccess())
                {
                    _tabBotTab.Dispatcher.Invoke(StopPaint);
                    return;
                }

                List<IIBotTab> tabsSnapshot = GetBotTabsSnapshot();

                for (int i = 0; i < tabsSnapshot.Count; i++)
                {
                    tabsSnapshot[i].StopPaint();
                }

                try
                {
                    Log.StopPaint();
                }
                catch (Exception error)
                {
                    LogMessageEvent?.Invoke(error.ToString(), LogMessageType.Error);
                }

                if (_tabBotTab != null)
                {
                    _tabBotTab.SelectionChanged -= _tabBotTab_SelectionChanged;
                }

                _tabBotTab = null;
                _hostChart = null;
                _hostGlass = null;
                _hostOpenDeals = null;
                _hostCloseDeals = null;
                _rectangle = null;
                _hostAlerts = null;
                _textBoxLimitPrice = null;
                _gridChartControlPanel = null;
                _textBoxVolume = null;
                _hostGrids = null;

                if (_tabControlControl != null)
                {
                    _tabControlControl.SelectionChanged -= _tabControlControl_SelectionChanged;
                    _tabControlControl = null;
                }

                _isPainting = false;
                ReloadTab();
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private bool _isPainting;

        public void MoveChartToTheRight()
        {
            if (ActiveTab is BotTabSimple botTab)
            {
                botTab.MoveChartToTheRight();
            }
        }

        private Grid _gridChart;
        private WindowsFormsHost _hostChart;
        private WindowsFormsHost _hostGlass;
        private WindowsFormsHost _hostOpenDeals;
        private WindowsFormsHost _hostCloseDeals;
        private Rectangle _rectangle;
        private WindowsFormsHost _hostAlerts;
        private TextBox _textBoxLimitPrice;
        private TextBox _textBoxVolume;
        private Grid _gridChartControlPanel;
        private TabControl _tabControlControl;
        private WindowsFormsHost _hostGrids;

        /// <summary>
        /// show the chart window with deals
        /// </summary>
        public BotPanelChartUi ShowChartDialog()
        {
            if (_chartUi == null)
            {
                // 1 отключаем тестирование на время, если это тестер

                bool testerIsStoped = false;

                if (StartProgram == StartProgram.IsTester)
                {
                    List<IServer> servers = ServerMaster.GetServers();

                    if (servers != null
                        && servers.Count > 0
                        && servers[0].ServerType == ServerType.Tester)
                    {
                        TesterServer tester = (TesterServer)servers[0];

                        if(tester.TesterRegime == TesterRegime.Play)
                        {
                            tester.TesterRegime = TesterRegime.Pause;
                            testerIsStoped = true;
                        }
                    }
                }

                // 2 создаём и открываем чарт

                _chartUi = new BotPanelChartUi(this);
                _chartUi.Show();
                _chartUi.Closed += _chartUi_Closed;

                // 3 запускаем тестер дальше

                if (StartProgram == StartProgram.IsTester
                    && testerIsStoped == true)
                {
                    Thread starter = new Thread(PlayTesterAfterPause);
                    starter.Start();
                }
            }
            else
            {
                if (_chartUi.WindowState == WindowState.Minimized)
                {
                    _chartUi.WindowState = WindowState.Normal;
                }
                _chartUi.Activate();
                _chartUi.Focus();
            }

            return _chartUi;
        }

        private void PlayTesterAfterPause()
        {
            try
            {
                Thread.Sleep(1000);

                List<IServer> servers = ServerMaster.GetServers();

                if (servers != null
                    && servers.Count > 0
                    && servers[0].ServerType == ServerType.Tester)
                {
                    TesterServer tester = (TesterServer)servers[0];
                    tester.TesterRegime = TesterRegime.Play;
                }

            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        public BotPanelChartUi _chartUi;

        public void CloseGui()
        {
            try
            {
                if (_chartUi == null)
                {
                    return;
                }

                if (_chartUi.Dispatcher.CheckAccess() == false)
                {
                    _chartUi.Dispatcher.Invoke(CloseGui);
                    return;
                }

                _chartUi.Close();
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void _chartUi_Closed(object sender, EventArgs e)
        {
            _chartUi.Closed -= _chartUi_Closed;
            _chartUi = null;

            ChartClosedEvent?.Invoke(this.NameStrategyUniq);
        }

        public event Action<string> ChartClosedEvent;

        #endregion

        #region Journal by this bot

        private JournalUi2 _journalUi;

        public void ShowJournalDialog()
        {
            try
            {
                if (_journalUi != null)
                {
                    if (_journalUi.WindowState == System.Windows.WindowState.Minimized)
                    {
                        _journalUi.WindowState = System.Windows.WindowState.Normal;
                    }

                    _journalUi.Activate();
                    return;
                }

                List<BotPanelJournal> panelsJournal = new List<BotPanelJournal>();

                List<Journal.Journal> journals = this.GetJournals();

                BotPanelJournal botPanel = new BotPanelJournal();
                botPanel.BotName = this.NameStrategyUniq;
                botPanel.BotClass = this.GetNameStrategyType();

                botPanel._Tabs = new List<BotTabJournal>();

                for (int i2 = 0; journals != null && i2 < journals.Count; i2++)
                {
                    BotTabJournal botTabJournal = new BotTabJournal();
                    botTabJournal.TabNum = i2;
                    botTabJournal.Journal = journals[i2];
                    botPanel._Tabs.Add(botTabJournal);
                }

                panelsJournal.Add(botPanel);

                _journalUi = new JournalUi2(panelsJournal, this.StartProgram);
                _journalUi.Closed += _journalUi_Closed;
                _journalUi.LogMessageEvent += _journalUi_LogMessageEvent;
                _journalUi.Show();
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void _journalUi_LogMessageEvent(string message, LogMessageType type)
        {
            try
            {
                SendNewLogMessage(message, type);
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void _journalUi_Closed(object sender, EventArgs e)
        {
            try
            {
                _journalUi.Closed -= _journalUi_Closed;
                _journalUi.LogMessageEvent -= _journalUi_LogMessageEvent;
                _journalUi.IsErase = true;
                _journalUi = null;
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        #endregion

        #region Statistic

        /// <summary>
        /// total profit
        /// </summary>
        public decimal TotalProfitInPercent
        {
            get
            {
                try
                {
                    List<Journal.Journal> journals = GetJournals();

                    if (journals == null ||
                        journals.Count == 0)
                    {
                        return 0;
                    }

                    decimal result = 0;

                    for (int i = 0; i < journals.Count; i++)
                    {
                        if (journals[i].AllPosition == null ||
                            journals[i].AllPosition.Count == 0)
                        {
                            continue;
                        }

                        List<Position> positions = journals[i].AllPosition.FindAll((
    position => position.State != PositionStateType.OpeningFail
    && position.EntryPrice != 0 && position.ClosePrice != 0));

                        result += PositionStatisticGenerator.GetAllProfitPercent(positions.ToArray(), false);
                    }
                    return result;
                }
                catch (Exception error)
                {
                    SendNewLogMessage(error.ToString(), LogMessageType.Error);
                    return 0;
                }
            }
        }

        /// <summary>
        /// total profit absolute
        /// </summary>
        public decimal TotalProfitAbs
        {
            get
            {
                try
                {
                    List<Journal.Journal> journals = GetJournals();

                    if (journals == null ||
                        journals.Count == 0)
                    {
                        return 0;
                    }

                    decimal result = 0;

                    for (int i = 0; i < journals.Count; i++)
                    {
                        if (journals[i].AllPosition == null ||
                            journals[i].AllPosition.Count == 0)
                        {
                            continue;
                        }

                        List<Position> positions = journals[i].AllPosition.FindAll((
    position => position.State != PositionStateType.OpeningFail
    && position.EntryPrice != 0 && position.ClosePrice != 0));

                        result += PositionStatisticGenerator.GetAllProfitInAbsolute(positions.ToArray(), false);
                    }
                    return result;
                }
                catch (Exception error)
                {
                    SendNewLogMessage(error.ToString(), LogMessageType.Error);
                    return 0;
                }
            }
        }

        /// <summary>
        /// average profit from the transaction
        /// </summary>
        public decimal MiddleProfitInPercent
        {
            get
            {
                try
                {
                    List<Journal.Journal> journals = GetJournals();

                    if (journals == null ||
                        journals.Count == 0)
                    {
                        return 0;
                    }

                    decimal result = 0;

                    for (int i = 0; i < journals.Count; i++)
                    {
                        if (journals[i].AllPosition == null ||
                            journals[i].AllPosition.Count == 0)
                        {
                            continue;
                        }

                        List<Position> positions = journals[i].AllPosition.FindAll((
                        position => position.State != PositionStateType.OpeningFail
                        && position.EntryPrice != 0 && position.ClosePrice != 0));

                        result += PositionStatisticGenerator.GetMiddleProfitInPercentOneContract(positions.ToArray());
                    }
                    return result;
                }
                catch (Exception error)
                {
                    SendNewLogMessage(error.ToString(), LogMessageType.Error);
                    return 0;
                }
            }
        }

        /// <summary>
        /// profit factor
        /// </summary>
        public decimal ProfitFactor
        {
            get
            {
                try
                {
                    List<Journal.Journal> journals = GetJournals();

                    if (journals == null ||
                        journals.Count == 0)
                    {
                        return 0;
                    }

                    decimal result = 0;

                    for (int i = 0; i < journals.Count; i++)
                    {
                        if (journals[i].AllPosition == null ||
                            journals[i].AllPosition.Count == 0)
                        {
                            continue;
                        }
                        result += PositionStatisticGenerator.GetProfitFactor(journals[i].AllPosition.ToArray());
                    }
                    return result;
                }
                catch (Exception error)
                {
                    SendNewLogMessage(error.ToString(), LogMessageType.Error);
                    return 0;
                }
            }
        }

        /// <summary>
        /// maximum drawdown
        /// </summary>
        public decimal MaxDrawDown
        {
            get
            {
                try
                {
                    List<Journal.Journal> journals = GetJournals();

                    if (journals == null ||
                        journals.Count == 0)
                    {
                        return 0;
                    }

                    decimal result = 0;

                    for (int i = 0; i < journals.Count; i++)
                    {
                        if (journals[i].AllPosition == null ||
                            journals[i].AllPosition.Count == 0)
                        {
                            continue;
                        }
                        result += PositionStatisticGenerator.GetMaxDownPercent(journals[i].AllPosition.ToArray());
                    }
                    return result;
                }
                catch (Exception error)
                {
                    SendNewLogMessage(error.ToString(), LogMessageType.Error);
                    return 0;
                }
            }
        }

        /// <summary>
        /// profit position count
        /// </summary>
        public decimal WinPositionPercent
        {
            get
            {
                try
                {
                    List<Journal.Journal> journals = GetJournals();

                    if (journals == null ||
                        journals.Count == 0)
                    {
                        return 0;
                    }

                    decimal winPoses = 0;

                    decimal allPoses = 0;

                    for (int i = 0; i < journals.Count; i++)
                    {
                        if (journals[i].AllPosition == null ||
                            journals[i].AllPosition.Count == 0)
                        {
                            continue;
                        }

                        allPoses += journals[i].AllPosition.Count;
                        List<Position> winPositions = journals[i].AllPosition.FindAll(pos => pos.ProfitOperationAbs > 0);
                        winPoses += (winPositions.Count);
                    }
                    return winPoses / allPoses;
                }
                catch (Exception error)
                {
                    SendNewLogMessage(error.ToString(), LogMessageType.Error);
                    return 0;
                }
            }
        }

        /// <summary>
        /// Для таблиц с количеством позиций: только реальные торговые позиции,
        /// без служебной синтетики, налогов, маржи и неуспешных попыток открытия.
        /// </summary>
        internal static bool IsTradingPositionForDisplay(Position position)
        {
            if (position == null
                || position.State == PositionStateType.OpeningFail
                || PositionStatisticGenerator.IsServiceDeal(position))
            {
                return false;
            }

            return string.IsNullOrEmpty(position.SecurityName)
                || position.SecurityName.EndsWith("_divs", StringComparison.Ordinal) == false;
        }

        /// <summary>
        /// the number of positions at the tabs of the robot
        /// </summary>
        public int PositionsCount
        {
            get
            {

                List<Journal.Journal> journals = GetJournals();

                if (journals == null ||
                    journals.Count == 0)
                {
                    return 0;
                }

                List<Position> pos = new List<Position>();

                for (int i = 0; i < journals.Count; i++)
                {
                    if (journals[i] == null)
                    {
                        continue;
                    }
                    if (journals[i].OpenPositions == null ||
                        journals[i].OpenPositions.Count == 0)
                    {
                        continue;
                    }
                    pos.AddRange(journals[i].OpenPositions);
                }
                return pos.Count;
            }
        }

        /// <summary>
        /// the number of all positions at the tabs of the robot
        /// </summary>
        public int AllPositionsCount
        {
            get
            {
                List<Journal.Journal> journals = GetJournals();

                if (journals == null || journals.Count == 0)
                {
                    return 0;
                }

                List<Position> pos = new List<Position>();

                for (int i = 0; i < journals.Count; i++)
                {
                    if (journals[i] == null)
                    {
                        continue;
                    }
                    if (journals[i].AllPosition == null || journals[i].AllPosition.Count == 0)
                    {
                        continue;
                    }

                    List<Position> allPositionOpen = new List<Position>();

                    for (int i2 = 0; i2 < journals[i].AllPosition.Count; i2++)
                    {
                        Position position = journals[i].AllPosition[i2];

                        if (position == null)
                        {
                            continue;
                        }

                        if (position.State == PositionStateType.OpeningFail)
                        {
                            continue;
                        }
                        allPositionOpen.Add(position);
                    }

                    if (allPositionOpen == null || allPositionOpen.Count == 0)
                    {
                        continue;
                    }

                    pos.AddRange(allPositionOpen);
                }
                return pos.Count;
            }
        }

        /// <summary>
        /// open positions on robot sources
        /// </summary>
        public List<Position> OpenPositions
        {
            get
            {
                List<Position> result = new List<Position>();

                List<Journal.Journal> journals = GetJournals();

                if (journals == null ||
                    journals.Count == 0)
                {
                    return result;
                }

                for (int i = 0; i < journals.Count; i++)
                {
                    if (journals[i] == null)
                    {
                        continue;
                    }
                    if (journals[i].OpenPositions == null ||
                        journals[i].OpenPositions.Count == 0)
                    {
                        continue;
                    }
                    result.AddRange(journals[i].OpenPositions);
                }
                return result;
            }
        }

        /// <summary>
        /// number of long positions on the robot tabs
        /// </summary>
        public int AllPositionsLongCount
        {
            get
            {
                List<Journal.Journal> journals = GetJournals();

                if (journals == null
                    || journals.Count == 0)
                {
                    return 0;
                }

                List<Position> pos = new List<Position>();

                for (int i = 0; i < journals.Count; i++)
                {
                    if (journals[i] == null)
                    {
                        continue;
                    }
                    if (journals[i].OpenAllLongPositions == null
                        || journals[i].OpenAllLongPositions.Count == 0)
                    {
                        continue;
                    }
                    pos.AddRange(journals[i].OpenAllLongPositions);
                }
                return pos.Count;
            }
        }

        /// <summary>
        /// number of short positions on the robot tabs
        /// </summary>
        public int AllPositionsShortCount
        {
            get
            {
                List<Journal.Journal> journals = GetJournals();

                if (journals == null
                    || journals.Count == 0)
                {
                    return 0;
                }

                List<Position> pos = new List<Position>();

                for (int i = 0; i < journals.Count; i++)
                {
                    if (journals[i] == null)
                    {
                        continue;
                    }
                    if (journals[i].OpenAllShortPositions == null
                        || journals[i].OpenAllShortPositions.Count == 0)
                    {
                        continue;
                    }
                    pos.AddRange(journals[i].OpenAllShortPositions);
                }
                return pos.Count;
            }
        }

        #endregion

        #region Parameters

        /// <summary>
        /// show parameter settings window
        /// </summary>
        public void ShowParameterDialog()
        {
            if (Parameters == null ||
                Parameters.Count == 0)
            {
                CustomMessageBoxUi ui = new CustomMessageBoxUi(OsLocalization.Trader.Label51);
                ui.ShowDialog();
                return;
            }

            if (_parametersUi == null)
            {
                _parametersUi = new StrategyParametersUi(Parameters, ParamGuiSettings, this);
                _parametersUi.Show();
                _parametersUi.Closing += _parametersUi_Closing;
            }
            else
            {
                if (_parametersUi.WindowState == WindowState.Minimized)
                {
                    _parametersUi.WindowState = WindowState.Normal;
                }

                _parametersUi.Activate();
            }
        }

        private void _parametersUi_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            _parametersUi.Closing -= _parametersUi_Closing;
            _parametersUi = null;
        }

        /// <summary>
        /// parameters window
        /// </summary>
        private StrategyParametersUi _parametersUi;

        /// <summary>
        /// close the options window
        /// </summary>
        public void CloseParameterDialog() => _parametersUi?.Close();

        /// <summary>
        /// Whether the parameter window is open for display. True - is open
        /// </summary>
        public bool ParamGuiIsOpen => _parametersUi != null;

        /// <summary>       
        /// Gui Settings
        /// </summary>
        public ParamGuiSettings ParamGuiSettings;

        /// <summary>
        /// create a Decimal type parameter
        /// </summary>
        /// <param name="name">parameter name </param>
        /// <param name="value">default value </param>
        /// <param name="start">first value </param>
        /// <param name="stop">last value </param>
        /// <param name="step">value step </param>
        /// <param name="tabName">name of the tab in the parameter window </param>
        public StrategyParameterDecimal CreateParameter(string name, decimal value, decimal start, decimal stop, decimal step, string tabControlName = null)
        {
            StrategyParameterDecimal newParameter = new StrategyParameterDecimal(name, value, start, stop, step, tabControlName);

            if (Parameters.Find(p => p.Name == name) != null)
            {
                throw new Exception(OsLocalization.Trader.Label52);
            }

            return (StrategyParameterDecimal)LoadParameterValues(newParameter);
        }

        /// <summary>
        /// create a TimeOfDay type parameter
        /// </summary>
        /// <param name="name">parameter name </param>
        /// <param name="value">default value </param>
        /// <param name="start">first value </param>
        /// <param name="stop">last value </param>
        /// <param name="step">value step </param>
        public StrategyParameterTimeOfDay CreateParameterTimeOfDay(string name, int hour, int minute, int second, int millisecond, string tabControlName = null)
        {
            StrategyParameterTimeOfDay newParameter =
                new StrategyParameterTimeOfDay(name, hour, minute, second, millisecond, tabControlName);

            if (Parameters.Find(p => p.Name == name) != null)
            {
                throw new Exception(OsLocalization.Trader.Label52);
            }

            return (StrategyParameterTimeOfDay)LoadParameterValues(newParameter);
        }

        /// <summary>
        /// create int parameter
        /// </summary>
        /// <param name="name">parameter name </param>
        /// <param name="value">default value </param>
        /// <param name="start">first value </param>
        /// <param name="stop">last value </param>
        /// <param name="step">value step </param>
        public StrategyParameterInt CreateParameter(string name, int value, int start, int stop, int step, string tabControlName = null)
        {
            StrategyParameterInt newParameter = new StrategyParameterInt(name, value, start, stop, step, tabControlName);

            if (Parameters.Find(p => p.Name == name) != null)
            {
                throw new Exception(OsLocalization.Trader.Label52);
            }

            return (StrategyParameterInt)LoadParameterValues(newParameter);
        }

        /// <summary>
        /// create string parameter
        /// </summary>
        /// <param name="name">parameter name </param>
        /// <param name="value">default value </param>
        /// <param name="collection">values </param>
        public StrategyParameterString CreateParameter(string name, string value, string[] collection, string tabControlName = null)
        {
            if (Parameters.Find(p => p.Name == name) != null)
            {
                throw new Exception(OsLocalization.Trader.Label52);
            }

            bool isInArray = false;

            for (int i = 0; i < collection.Length; i++)
            {
                if (collection[i] == value)
                {
                    isInArray = true;
                    break;
                }
            }

            if (isInArray == false)
            {
                List<string> col = collection.ToList();
                col.Add(value);
                collection = col.ToArray();
            }

            StrategyParameterString newParameter = new StrategyParameterString(name, value, collection.ToList(), tabControlName);

            StrategyParameterString paramFromFileSys = (StrategyParameterString)LoadParameterValues(newParameter);

            if (paramFromFileSys.ValuesString != null &&
                collection != null)
            {// проверяем, чтобы программист не изменил названия для коллекции
                if (paramFromFileSys.ValuesString.Count != collection.Length)
                {
                    paramFromFileSys.ValuesString = collection.ToList();
                }
                else
                {
                    for (int i = 0; i < collection.Length; i++)
                    {
                        if (collection[i] != paramFromFileSys.ValuesString[i])
                        {
                            paramFromFileSys.ValuesString = collection.ToList();
                            break;
                        }
                    }
                }
            }

            return paramFromFileSys;
        }

        /// <summary>
        /// create string parameter 
        /// </summary>
        /// <param name="name">parameter name </param>
        /// <param name="value">default value </param>
        public StrategyParameterString CreateParameter(string name, string value, string tabControlName = null)
        {
            StrategyParameterString newParameter = new StrategyParameterString(name, value, tabControlName);

            if (Parameters.Find(p => p.Name == name) != null)
            {
                throw new Exception(OsLocalization.Trader.Label52);
            }

            return (StrategyParameterString)LoadParameterValues(newParameter);
        }

        /// <summary>
        /// create bool type parameter 
        /// </summary>
        /// <param name="name">parameter name </param>
        /// <param name="value">default value </param>
        public StrategyParameterBool CreateParameter(string name, bool value, string tabControlName = null)
        {
            StrategyParameterBool newParameter = new StrategyParameterBool(name, value, tabControlName);

            if (Parameters.Find(p => p.Name == name) != null)
            {
                throw new Exception(OsLocalization.Trader.Label52);
            }

            return (StrategyParameterBool)LoadParameterValues(newParameter);
        }

        /// <summary>
        /// create button type parameter
        /// </summary>
        /// <param name="buttonLabel">label for button</param>
        public StrategyParameterButton CreateParameterButton(string buttonLabel, string tabControlName = null)
        {
            StrategyParameterButton newParameter = new StrategyParameterButton(buttonLabel, tabControlName);

            if (Parameters.Find(p => p.Name == buttonLabel) != null)
            {
                throw new Exception(OsLocalization.Trader.Label52);
            }

            return (StrategyParameterButton)LoadParameterValues(newParameter);
        }

        /// <summary>
        /// create checkbox type parameter
        /// </summary>
        public StrategyParameterCheckBox CreateParameterCheckBox(string checkBoxLabel, bool isChecked, string tabControlName = null)
        {
            StrategyParameterCheckBox newParameter = new StrategyParameterCheckBox(checkBoxLabel, isChecked, tabControlName);

            if (Parameters.Find(p => p.Name == checkBoxLabel) != null)
            {
                throw new Exception(OsLocalization.Trader.Label52);
            }

            return (StrategyParameterCheckBox)LoadParameterValues(newParameter);
        }

        /// <summary>
        /// create a Decimal type parameter with CheckBox
        /// </summary>
        public StrategyParameterDecimalCheckBox CreateParameterDecimalCheckBox(string name, decimal value, decimal start, decimal stop, decimal step, bool isChecked, string tabControlName = null)
        {
            StrategyParameterDecimalCheckBox newParameter = new StrategyParameterDecimalCheckBox(name, value, start, stop, step, isChecked, tabControlName);

            if (Parameters.Find(p => p.Name == name) != null)
            {
                throw new Exception(OsLocalization.Trader.Label52);
            }

            return (StrategyParameterDecimalCheckBox)LoadParameterValues(newParameter);
        }

        /// <summary>
        /// create label type parameter
        /// </summary>
        public StrategyParameterLabel CreateParameterLabel(string name, string label, string value, int rowHeight, int textHeight, System.Drawing.Color color, string tabControlName = null)
        {
            StrategyParameterLabel newParameter = new StrategyParameterLabel(name, label, value, rowHeight, textHeight, color, tabControlName);

            if (Parameters.Find(p => p.Name == name) != null)
            {
                throw new Exception(OsLocalization.Trader.Label52);
            }

            return (StrategyParameterLabel)LoadParameterValues(newParameter);
        }

        private DateTime _lastParamLoadTime = DateTime.MinValue;

        /// <summary>
        /// load parameter settings
        /// </summary>
        /// <param name="newParameter">setting parameter you want to load </param>
        private IIStrategyParameter LoadParameterValues(IIStrategyParameter newParameter)
        {
            if (StartProgram != StartProgram.IsOsOptimizer)
            {
                _lastParamLoadTime = DateTime.Now;
                GetValueParameterSaveByUser(newParameter);
            }

            newParameter.ValueChange += Parameter_ValueChange;

            Parameters.Add(newParameter);

            return newParameter;
        }

        /// <summary>
        /// load parameter settings from file
        /// </summary>
        private void GetValueParameterSaveByUser(IIStrategyParameter parameter)
        {
            if (!File.Exists(EnginePaths.Get(NameStrategyUniq + @"Parametrs.txt")))
            {
                return;
            }
            try
            {
                using (StreamReader reader = new StreamReader(EnginePaths.Get(NameStrategyUniq + @"Parametrs.txt")))
                {
                    while (!reader.EndOfStream)
                    {
                        string[] save = reader.ReadLine().Split('#');

                        if (save[0] == parameter.Name)
                        {
                            parameter.LoadParamFromString(save);
                        }
                    }
                    reader.Close();
                }
            }
            catch (Exception error)
            {
                LogMessageEvent?.Invoke(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// the list of options available in the panel
        /// </summary>
        public List<IIStrategyParameter> Parameters { get; private set; } = new();

        /// <summary>
        /// parameter has changed settings
        /// </summary>
        private void Parameter_ValueChange()
        {
            if (StartProgram != StartProgram.IsOsOptimizer)
            {
                SaveParameters();
            }

            try
            {
                if (ParametrsChangeByUser != null)
                {
                    ParametrsChangeByUser();
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// save parameter values
        /// </summary>
        public void SaveParameters(bool force = false)
        {
            if (!force && _lastParamLoadTime.AddSeconds(3) > DateTime.Now)
            {
                return;
            }

            if (Parameters == null ||
                Parameters.Count == 0)
            {
                return;
            }
            try
            {
                using (StreamWriter writer = new StreamWriter(EnginePaths.Get(NameStrategyUniq + @"Parametrs.txt"), false)
                    )
                {
                    for (int i = 0; i < Parameters.Count; i++)
                    {
                        writer.WriteLine(Parameters[i].GetStringToSave());
                    }

                    writer.Close();
                }
            }
            catch (Exception error)
            {
                LogMessageEvent?.Invoke(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// parameter has changed state
        /// </summary>
        public event Action ParametrsChangeByUser;

        #endregion

        #region Risk manager

        /// <summary>
        /// risk manager
        /// </summary>
        private RiskManager.RiskManager _riskManager;

        /// <summary>
        /// an alert came from a risk manager
        /// </summary>
        void _riskManager_RiskManagerAlarmEvent(RiskManagerReactionType reactionType)
        {
            try
            {
                if (reactionType == RiskManagerReactionType.CloseAndOff)
                {
                    CloseAndOffAllToMarket();
                }
                else if (reactionType == RiskManagerReactionType.ShowDialog)
                {
                    string message = OsLocalization.Trader.Label53;
                    ShowMessageInNewThread(message);
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// draw a window with a message in a new thread
        /// </summary>
        private void ShowMessageInNewThread(string message)
        {
            try
            {
                if (!MainWindow.GetDispatcher.CheckAccess())
                {
                    MainWindow.GetDispatcher.Invoke(new Action<string>(ShowMessageInNewThread), message);
                    return;
                }

                AlertMessageSimpleUi ui = new AlertMessageSimpleUi(message);
                ui.Show();
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// emergency closing of all positions. And Off robots
        /// </summary>
        public void CloseAndOffAllToMarket()
        {
            try
            {
                string message = OsLocalization.Trader.Label54 + NameStrategyUniq;
                ShowMessageInNewThread(message);

                // snapshot is empty when tabs are gone: quiet no-op instead of NRE into the log
                List<IIBotTab> tabsSnapshot = GetBotTabsSnapshot();

                for (int i = 0; i < tabsSnapshot.Count; i++)
                {
                    if (tabsSnapshot[i] is BotTabSimple bot)
                    {
                        bot.CloseAllAtMarket();
                        bot.EventsIsOn = false;

                        if (bot.Connector.ServerType == ServerType.Tester)
                        {
                            List<IServer> allServers = ServerMaster.GetServers();
                            TesterServer testServer = (TesterServer)allServers.Find(server => server.ServerType == ServerType.Tester);
                            testServer.TesterRegime = TesterRegime.Pause;
                        }

                    }
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// emergency closing of all positions
        /// </summary>
        public void CloseAllToMarket()
        {
            try
            {
                // empty snapshot after Delete(): quiet no-op instead of NRE into the log
                List<IIBotTab> tabsSnapshot = GetBotTabsSnapshot();

                for (int i = 0; i < tabsSnapshot.Count; i++)
                {
                    if (tabsSnapshot[i] is BotTabSimple bot)
                    {
                        bot.CloseAllAtMarket();
                    }
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        public void UpdateJournalsInRiskManager()
        {
            try
            {
                if (_riskManager == null)
                {
                    return;
                }
                _riskManager.ClearJournals();

                List<Journal.Journal> journals = this.GetJournals();

                for (int i2 = 0; journals != null && i2 < journals.Count; i2++)
                {
                    _riskManager.SetNewJournal(journals[i2]);
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        #endregion

        #region Tab management

        /// <summary>
        /// tabbed tabs
        /// </summary>
        private List<IIBotTab> _botTabs;

        /// <summary>
        /// Blocker of multi-threaded access to _botTabs: UI mutates it (TabCreate/TabDelete),
        /// type-filtered getters are read from screener worker and MCP paths
        /// </summary>
        private readonly object _botTabsLocker = new object();

        /// <summary>
        /// Atomic snapshot of _botTabs for readers outside the locker: a lockless Count/[i]
        /// walk tears against the cross-thread mutator (MCP calls TabCreate/TabDelete under
        /// _botTabsLocker; the screener NewTabCreateEvent chain is a reader, not a mutator).
        /// Not a full mutator barrier: GetTabs() hands out the live list and BotTabOptions :1389 /
        /// BotTabScreener :1777 Clear/Add through it unlocked (synthetic CandleEngine bots,
        /// confined to the UI thread today) - a hole in the invariant. Snapshot writes are
        /// silent no-ops (bot.TabsSimple[0] = tab at :1391/:1779).
        /// </summary>
        private List<IIBotTab> GetBotTabsSnapshot()
        {
            lock (_botTabsLocker)
            {
                if (_botTabs == null)
                {
                    return new List<IIBotTab>();
                }

                return new List<IIBotTab>(_botTabs);
            }
        }

        /// <summary>
        /// get all tabs
        /// </summary>
        public List<IIBotTab> GetTabs() => _botTabs;

        /// <summary>
        /// active tab
        /// </summary>
        public IIBotTab ActiveTab;

        /// <summary>
        /// control which tabs are located
        /// </summary>
        private TabControl _tabBotTab;

        /// <summary>
        /// open tab number
        /// </summary>
        public int ActiveTabNumber
        {
            get
            {
                try
                {
                    if (ActiveTab == null
                        || _tabBotTab == null
                        || _tabBotTab.Items == null
                        || _tabBotTab.Items.Count == 0)
                    {
                        return -1;
                    }
                    if (_tabBotTab.SelectedItem != null)
                    {
                        return Convert.ToInt32(_tabBotTab.SelectedItem.ToString());
                    }
                    return 0;
                }
                catch (Exception error)
                {
                    SendNewLogMessage(error.ToString(), LogMessageType.Error);
                }
                return 0;
            }
        }

        /// <summary> 
        /// trade tabs 
        /// </summary>
        public List<BotTabSimple> TabsSimple
        {
            get
            {
                lock (_botTabsLocker)
                {
                    return _botTabs != null
                        ? _botTabs.OfType<BotTabSimple>().ToList()
                        : new();
                }
            }
        }

        /// <summary>
        /// index tabs
        /// </summary>
        public List<BotTabIndex> TabsIndex
        {
            get
            {
                lock (_botTabsLocker)
                {
                    return _botTabs != null
                        ? _botTabs.OfType<BotTabIndex>().ToList()
                        : new();
                }
            }
        }

        /// <summary>
        /// clustered tabs
        /// </summary>
        public List<BotTabCluster> TabsCluster
        {
            get
            {
                lock (_botTabsLocker)
                {
                    return _botTabs != null
                        ? _botTabs.OfType<BotTabCluster>().ToList()
                        : new();
                }
            }
        }

        /// <summary>
        /// pair tabs
        /// </summary>
        public List<BotTabPair> TabsPair
        {
            get
            {
                lock (_botTabsLocker)
                {
                    return _botTabs != null
                        ? _botTabs.OfType<BotTabPair>().ToList()
                        : new();
                }
            }
        }

        /// <summary>
        /// screener tabs
        /// </summary>
        public List<BotTabScreener> TabsScreener
        {
            get
            {
                lock (_botTabsLocker)
                {
                    return _botTabs != null
                        ? _botTabs.OfType<BotTabScreener>().ToList()
                        : new();
                }
            }
        }

        /// <summary>
        /// polygon tabs
        /// </summary>
        public List<BotTabPolygon> TabsPolygon
        {
            get
            {
                lock (_botTabsLocker)
                {
                    return _botTabs != null
                        ? _botTabs.OfType<BotTabPolygon>().ToList()
                        : new();
                }
            }
        }

        /// <summary>
        /// news tabs
        /// </summary>
        public List<BotTabNews> TabsNews
        {
            get
            {
                lock (_botTabsLocker)
                {
                    return _botTabs != null
                        ? _botTabs.OfType<BotTabNews>().ToList()
                        : new();
                }
            }
        }

        public DateTime TimeServer
        {
            get
            {
                DateTime result = DateTime.MinValue;

                // snapshots only: this getter runs on bot/MCP threads while UI and screener
                // workers mutate the tab lists
                List<BotTabSimple> simpleTabs = TabsSimple;
                for (int i = 0; i < simpleTabs.Count; i++)
                {
                    if (simpleTabs[i].IsConnected == false)
                    {
                        continue;
                    }

                    if (simpleTabs[i].TimeServerCurrent > result)
                    {
                        result = simpleTabs[i].TimeServerCurrent;
                    }
                }

                List<BotTabScreener> screenerTabs = TabsScreener;
                for (int i = 0; i < screenerTabs.Count; i++)
                {
                    List<BotTabSimple> screenerTabsSnapshot = new List<BotTabSimple>();
                    screenerTabs[i].CopyTabsInto(screenerTabsSnapshot);

                    for (int j = 0; j < screenerTabsSnapshot.Count; j++)
                    {
                        BotTabSimple tab = screenerTabsSnapshot[j];

                        if (tab.IsConnected == false)
                        {
                            continue;
                        }

                        if (tab.TimeServerCurrent > result)
                        {
                            result = tab.TimeServerCurrent;
                        }
                    }
                }

                return result;
            }
        }

        /// <summary>
        /// user toggled tabs
        /// </summary>
        private void _tabBotTab_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            try
            {
                if (_tabBotTab != null && _tabBotTab.Items.Count != 0)
                {
                    ChangeActiveTab(_tabBotTab.SelectedIndex);
                }

            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void _tabControlControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            try
            {
                if (ActiveTab == null)
                {
                    return;
                }

                if (_tabControlControl == null)
                {
                    return;
                }

                if (ActiveTab.TabType == BotTabType.Simple)
                {
                    ((BotTabSimple)ActiveTab).SelectedControlTab = _tabControlControl.SelectedIndex;
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// create tab
        /// </summary>
        public IIBotTab TabCreate(BotTabType tabType)
        {
            try
            {
                if (ValidateTabCreation(out int number, out string nameTab) == false)
                    return null;

                IIBotTab newTab;

                if (tabType == BotTabType.Simple)
                {
                    newTab = new BotTabSimple(nameTab, StartProgram);

                    string nameClass = this.GetType().Name;

                    ((BotTabSimple)newTab).BotClassName = nameClass;
                }
                else if (tabType == BotTabType.Index)
                {
                    newTab = new BotTabIndex(nameTab, StartProgram);
                }
                else if (tabType == BotTabType.Cluster)
                {
                    newTab = new BotTabCluster(nameTab, StartProgram);
                }
                else if (tabType == BotTabType.Pair)
                {
                    newTab = new BotTabPair(nameTab, StartProgram);

                    ((BotTabPair)newTab).UserSelectActionEvent += UserSetPositionAction;
                }
                else if (tabType == BotTabType.Polygon)
                {
                    newTab = new BotTabPolygon(nameTab, StartProgram);
                }
                else if (tabType == BotTabType.News)
                {
                    newTab = new BotTabNews(nameTab, StartProgram);
                }
                else if (tabType == BotTabType.Screener)
                {
                    newTab = new BotTabScreener(nameTab, StartProgram);

                    ((BotTabScreener)newTab).UserSelectActionEvent += UserSetPositionAction;
                    ((BotTabScreener)newTab).NewTabCreateEvent += (tab) => NewTabCreateEvent?.Invoke();
                }
                else if (tabType == BotTabType.Options)
                {
                    newTab = new BotTabOptions(nameTab, StartProgram);
                }
                else
                {
                    return null;
                }

                ActivateTab(newTab);
                return newTab;
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
                return null;
            }
        }

        public T TabCreate<T>() where T : IIBotTab
        {
            try
            {
                if (ValidateTabCreation(out int number, out string nameTab) == false)
                    return default(T);

                var constructor = typeof(T).GetConstructor(new[] { typeof(string), typeof(StartProgram) });

                if (constructor == null)
                    throw new InvalidOperationException($"Type {typeof(T)} does not have a public constructor with parameters (string, StartProgram).");

                T newTab = (T)Activator.CreateInstance(typeof(T), nameTab, StartProgram);

                if (newTab is BotTabPair botTabPair)
                {
                    botTabPair.UserSelectActionEvent += UserSetPositionAction;
                }
                else if (newTab is BotTabScreener botTabScreener)
                {
                    botTabScreener.UserSelectActionEvent += UserSetPositionAction;
                    botTabScreener.NewTabCreateEvent += (tab) => NewTabCreateEvent?.Invoke();
                }

                ActivateTab(newTab);
                return newTab;
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
                return default(T);
            }
        }

        private void ActivateTab(IIBotTab newTab)
        {
            // Add and the resulting index must be atomic: TabNum/ChangeActiveTab below
            // must not observe a list shrunk by a concurrent TabDelete
            int tabIndex;
            lock (_botTabsLocker)
            {
                _botTabs.Add(newTab);
                tabIndex = _botTabs.Count - 1;
            }

            newTab.LogMessageEvent += SendNewLogMessage;
            newTab.TabNum = tabIndex;

            ChangeActiveTab(tabIndex);
            ReloadTab();

            NewTabCreateEvent?.Invoke();

            UpdateJournalsInRiskManager();

            if (newTab.TabType == BotTabType.Screener)
            {
                ((BotTabScreener)newTab).NewTabCreateEvent += BotPanel_NewTabCreateEvent;
            }
        }

        private void BotPanel_NewTabCreateEvent(BotTabSimple newSource)
        {
            UpdateJournalsInRiskManager();
        }

        private bool ValidateTabCreation(out int number, out string nameTab)
        {
            number = 0;

            // One snapshot: Count and Find on the live list tear or silently go stale
            // against concurrent Add/Remove (net10 List.Find: SILENT-loss, not IOE)
            List<IIBotTab> tabsSnapshot = GetBotTabsSnapshot();

            number = tabsSnapshot.Count;

            nameTab = $"{NameStrategyUniq}tab{number}";

            string name = nameTab;

            if (tabsSnapshot.Find(strategy => strategy.TabName == name) != null)
            {
                return false;
            }

            if (_botTabs == null)
            {
                lock (_botTabsLocker)
                {
                    if (_botTabs == null)
                    {
                        _botTabs = new List<IIBotTab>();
                    }
                }
            }

            return true;
        }

        /// <summary>
        /// delete active tab
        /// </summary>
        public void TabDelete()
        {
            try
            {
                IIBotTab delTab = ActiveTab;

                if (delTab == null)
                {
                    return;
                }

                delTab.Delete();

                lock (_botTabsLocker)
                {
                    _botTabs.Remove(delTab);
                }

                if (GetBotTabsSnapshot().Count != 0)
                {
                    ChangeActiveTab(0);
                }

                ReloadTab();

                NewTabCreateEvent?.Invoke();
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// delete tab for num
        /// </summary>
        public void TabDelete(int index)
        {
            try
            {
                if (ActiveTab == null)
                {
                    return;
                }

                IIBotTab delTab;
                lock (_botTabsLocker)
                {
                    if (_botTabs == null || index >= _botTabs.Count)
                    {
                        return;
                    }

                    delTab = _botTabs[index];
                }

                delTab.Delete();

                lock (_botTabsLocker)
                {
                    _botTabs.RemoveAt(index);
                }
                if (GetBotTabsSnapshot().Count != 0)
                {
                    ChangeActiveTab(0);
                }

                ReloadTab();

                NewTabCreateEvent?.Invoke();
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// set new active tab
        /// </summary>
        private void ChangeActiveTab(int tabNumber)
        {
            try
            {
                if (!_isPainting)
                {
                    return;
                }

                if (!_tabBotTab.Dispatcher.CheckAccess())
                {
                    _tabBotTab.Dispatcher.Invoke(new Action<int>(ChangeActiveTab), tabNumber);
                    return;
                }

                if (ActiveTab != null)
                {
                    ActiveTab.StopPaint();
                }

                List<IIBotTab> tabsSnapshot = GetBotTabsSnapshot();

                if (tabsSnapshot.Count <= tabNumber)
                {
                    return;
                }

                ActiveTab = tabsSnapshot[tabNumber];

                if (ActiveTab.TabType == BotTabType.Simple)
                {
                    ((BotTabSimple)ActiveTab).StartPaint(_gridChart, _hostChart, _hostGlass, _hostOpenDeals,
                        _hostCloseDeals, _rectangle, _hostAlerts, _textBoxLimitPrice,
                        _gridChartControlPanel, _textBoxVolume, _hostGrids);

                    for (int i = 0; i < _tabControlControl.Items.Count; i++)
                    {
                        TabItem itemN = (TabItem)_tabControlControl.Items[i];
                        itemN.IsEnabled = true;
                    }
                    _tabControlControl.SelectedIndex = ((BotTabSimple)ActiveTab).SelectedControlTab;
                }
                else
                {
                    TabItem item1 = (TabItem)_tabControlControl.Items[0];
                    item1.IsEnabled = false;
                    TabItem item2 = (TabItem)_tabControlControl.Items[1];
                    item2.IsEnabled = false;
                    TabItem item3 = (TabItem)_tabControlControl.Items[2];
                    item3.IsEnabled = false;

                    _tabControlControl.SelectedIndex = 3;

                    if (ActiveTab.TabType == BotTabType.Index)
                    {
                        ((BotTabIndex)ActiveTab).StartPaint(_gridChart, _hostChart, _rectangle);
                    }
                    else if (ActiveTab.TabType == BotTabType.Cluster)
                    {
                        ((BotTabCluster)ActiveTab).StartPaint(_hostChart, _rectangle);
                    }
                    else if (ActiveTab.TabType == BotTabType.Screener)
                    {
                        ((BotTabScreener)ActiveTab).StartPaint(_hostChart, _hostOpenDeals, _hostCloseDeals);
                    }
                    else if (ActiveTab.TabType == BotTabType.Options)
                    {
                        ((BotTabOptions)ActiveTab).StartPaint(_hostChart, _hostOpenDeals, _hostCloseDeals);
                    }
                    else if (ActiveTab.TabType == BotTabType.Pair)
                    {
                        ((BotTabPair)ActiveTab).StartPaint(_hostChart, _hostOpenDeals, _hostCloseDeals);
                    }
                    else if (ActiveTab.TabType == BotTabType.Polygon)
                    {
                        ((BotTabPolygon)ActiveTab).StartPaint(_hostChart);
                    }
                    else if (ActiveTab.TabType == BotTabType.News)
                    {
                        ((BotTabNews)ActiveTab).StartPaint(_hostChart);
                    }
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }

        }

        /// <summary>
        /// reload tabs on control
        /// </summary>
        private void ReloadTab()
        {
            try
            {
                if (_tabBotTab == null)
                {
                    return;
                }
                if (!_tabBotTab.Dispatcher.CheckAccess())
                {
                    _tabBotTab.Dispatcher.Invoke(ReloadTab);
                    return;
                }
                _tabBotTab.SelectionChanged -= _tabBotTab_SelectionChanged;


                _tabBotTab.Items.Clear();

                if (_isPainting)
                {
                    List<IIBotTab> tabsSnapshot = GetBotTabsSnapshot();

                    if (tabsSnapshot.Count != 0)
                    {
                        for (int i = 0; i < tabsSnapshot.Count; i++)
                        {
                            _tabBotTab.Items.Add(" " + (i + 1));

                        }
                    }

                    if (ActiveTab != null && tabsSnapshot.Count != 0)
                    {
                        int index = tabsSnapshot.FindIndex(tab => tab.TabName == ActiveTab.TabName);

                        if (index >= 0)
                        {
                            _tabBotTab.SelectedIndex = index;
                        }
                    }

                    if (_tabBotTab.SelectedIndex == -1 && tabsSnapshot.Count != 0)
                    {
                        _tabBotTab.SelectedIndex = 0;
                    }
                }

                _tabBotTab.SelectionChanged += _tabBotTab_SelectionChanged;
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// clear and delete all tabs
        /// </summary>
        public void ClearTabs()
        {
            lock (_botTabsLocker)
            {
                _botTabs?.Clear();
            }
            ActiveTab = null;
            NewTabCreateEvent?.Invoke();
        }

        #endregion

        #region Control windows

        /// <summary>
        /// show general risk manager window
        /// </summary>
        public void ShowPanelRiskManagerDialog()
        {
            try
            {
                if (ActiveTab == null)
                {
                    return;
                }
                _riskManager.ShowDialog();
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// show individual settings
        /// </summary>
        public virtual void ShowIndividualSettingsDialog() { }

        #endregion

        #region Global position reaction

        /// <summary>
        /// command handler for manual position control
        /// </summary>
        public void UserSetPositionAction(Position position, SignalType signal)
        {
            try
            {
                if (signal == SignalType.CloseAll)
                {
                    // One snapshot per getter: re-fetched Count/[i] tears the loop into
                    // the catch and aborts CloseAll halfway (BUG-0359 delta, review-20261121-018)
                    List<BotTabSimple> simpleTabs = TabsSimple;
                    for (int i = 0; i < simpleTabs.Count; i++)
                    {
                        simpleTabs[i].CloseAllAtMarket();
                    }
                    List<BotTabScreener> screenerTabs = TabsScreener;
                    for (int i = 0; i < screenerTabs.Count; i++)
                    {
                        screenerTabs[i].CloseAllPositionAtMarket();
                    }
                    List<BotTabPair> pairTabs = TabsPair;
                    for (int i = 0; i < pairTabs.Count; i++)
                    {
                        pairTabs[i].CloseAllPositionAtMarket();
                    }

                    return;
                }

                // check that the position belongs to this particular robot

                if (position == null)
                {
                    return;
                }

                BotTabSimple tabWithPosition = null;

                // Same snapshot as the Checks below: a re-fetched [i] on the action line
                // can hand out a different tab and misroute the command (BUG-0359 delta)
                List<BotTabSimple> simpleTabs2 = TabsSimple;

                for (int i = 0; i < simpleTabs2.Count; i++)
                {
                    BotTabSimple tab = simpleTabs2[i];

                    List<Position> posOnThisTab = tab.PositionsAll;

                    for (int i2 = 0; i2 < posOnThisTab.Count; i2++)
                    {
                        if (posOnThisTab[i2].Number == position.Number)
                        {
                            tabWithPosition = tab;
                        }
                    }

                    if (tabWithPosition != null)
                    {
                        break;
                    }
                }

                if (tabWithPosition == null)
                {
                    List<BotTabScreener> screenerTabs2 = TabsScreener;

                    for (int i = 0; i < screenerTabs2.Count; i++)
                    {
                        tabWithPosition = screenerTabs2[i].GetTabWithThisPosition(position.Number);

                        if (tabWithPosition != null)
                        {
                            break;
                        }
                    }
                }

                if (tabWithPosition == null)
                {
                    List<BotTabPair> pairTabs2 = TabsPair;

                    for (int i = 0; i < pairTabs2.Count; i++)
                    {
                        tabWithPosition = pairTabs2[i].GetTabWithThisPosition(position.Number);

                        if (tabWithPosition != null)
                        {
                            break;
                        }
                    }
                }

                if (tabWithPosition == null)
                {
                    return;
                }

                if (signal == SignalType.CloseOne)
                {
                    tabWithPosition.ShowClosePositionDialog(position);
                }
                else if (signal == SignalType.AddToPosition)
                {
                    tabWithPosition.ShowAddPositionDialog(position);
                }
                else if (signal == SignalType.ReloadStop)
                {
                    tabWithPosition.ShowStopSendDialog(position);
                }
                else if (signal == SignalType.ReloadProfit)
                {
                    tabWithPosition.ShowProfitSendDialog(position);
                }
                else if (signal == SignalType.DeletePos)
                {
                    tabWithPosition._journal.DeletePosition(position);
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// is event feed enabled
        /// </summary>
        public bool OnOffEventsInTabs
        {
            get
            {
                List<IIBotTab> tabsSnapshot = GetBotTabsSnapshot();

                if (tabsSnapshot.Count == 0)
                {
                    return false;
                }

                return tabsSnapshot[0].EventsIsOn;
            }
            set
            {
                List<IIBotTab> tabsSnapshot = GetBotTabsSnapshot();

                for (int i = 0; i < tabsSnapshot.Count; i++)
                {
                    tabsSnapshot[i].EventsIsOn = value;
                }
            }
        }

        /// <summary>
        /// is emulation enabled
        /// </summary>
        public bool OnOffEmulatorsInTabs
        {
            get
            {
                List<IIBotTab> tabsSnapshot = GetBotTabsSnapshot();

                for (int i = 0; i < tabsSnapshot.Count; i++)
                {

                    if (tabsSnapshot[i].TabType == BotTabType.Index
                        || tabsSnapshot[i].TabType == BotTabType.Cluster)
                    {
                        continue;
                    }

                    return tabsSnapshot[i].EmulatorIsOn;
                }

                return false;
            }
            set
            {
                if (StartProgram != StartProgram.IsOsTrader)
                {
                    return;
                }

                List<IIBotTab> tabsSnapshot = GetBotTabsSnapshot();

                for (int i = 0; i < tabsSnapshot.Count; i++)
                {
                    tabsSnapshot[i].EmulatorIsOn = value;
                }
            }
        }

        #endregion

        #region Log

        public Log Log;

        public void SendNewLogMessage(string message, LogMessageType type)
        {
            if (type == LogMessageType.Error)
            {
                message = NameStrategyUniq + " " + this.GetNameStrategyType() + "\n" + message;
            }

            if (LogMessageEvent != null)
            {
                LogMessageEvent(message, type);
            }
            else if (type == LogMessageType.Error)
            {
                ServerMaster.SendNewLogMessage(message, LogMessageType.Error);
            }
        }

        /// <summary>
        /// log an error without letting a failing log pipeline escape the caller:
        /// Clear()/Delete() catch-handlers must stay non-throwing (BUG-0770)
        /// </summary>
        private void SafeLogError(string message)
        {
            try
            {
                SendNewLogMessage(message, LogMessageType.Error);
            }
            catch (Exception logError)
            {
                // печать ОБЕ ошибки: исходную и сбой её доставки
                System.Diagnostics.Debug.WriteLine(message + " | log delivery failed: " + logError);
            }
        }

        public event Action<string, LogMessageType> LogMessageEvent;

        public event Action DeleteEvent;

        public event Action NewTabCreateEvent;

        #endregion

    }

    /// <summary>
    /// gui settings
    /// </summary>
    public class ParamGuiSettings
    {
        /// <summary>
        /// label for parameter window
        /// </summary>
        public string Title;

        /// <summary>
        /// default tab name
        /// </summary>
        public string FirstTabLabel = "Prime";

        /// <summary>
        /// starting height of the parameter window
        /// </summary>
        public decimal Height = 370;

        /// <summary>
        /// starting parameter window width
        /// </summary>
        public decimal Width = 600;

        /// <summary>
        /// custom tabs
        /// </summary>
        public List<CustomTabToParametersUi> CustomTabs = new List<CustomTabToParametersUi>();

        /// <summary>
        /// create a tab for the options window
        /// </summary>
        /// <param name="tabLabel">tab name</param>
        public CustomTabToParametersUi CreateCustomTab(string tabLabel)
        {
            CustomTabToParametersUi newTab = CustomTabs.Find(tab => tab.Label == tabLabel);

            if (newTab != null)
            {
                SendNewLogMessage
                    ("An attempt was intercepted to create a second tab of parameters with the same name that is already in the collection.",
                    LogMessageType.Error);
                return newTab;
            }

            newTab = new CustomTabToParametersUi(tabLabel);

            CustomTabs.Add(newTab);

            return newTab;
        }

        /// <summary>
        /// send new message
        /// </summary>
        protected void SendNewLogMessage(string message, LogMessageType type)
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

        /// <summary>
        /// log message event
        /// </summary>
        public event Action<string, LogMessageType> LogMessageEvent;

        /// <summary>
        /// set border under of Parameter
        /// </summary>
        /// <param name="parameterName">Parameter name (do not empty names "" of StrategyParameter; for StrategyParameterButton use "buttonLabel"; for StrategyParameterLabel use "label")</param>
        /// <param name="color">border color</param>
        /// <param name="thickness">border thickness (min 1, max 10)</param>
        public void SetBorderUnderParameter(string parameterName, System.Drawing.Color color, int thickness)
        {
            try
            {
                ParamDesign newBorderSet = new ParamDesign(ParamDesignType.BorderUnder, parameterName, color, thickness);

                if (_parameterDesigns.ContainsKey(parameterName + ParamDesignType.BorderUnder.ToString()))
                {
                    _parameterDesigns[parameterName + ParamDesignType.BorderUnder.ToString()] = newBorderSet;
                }
                else
                {
                    _parameterDesigns.Add(parameterName + ParamDesignType.BorderUnder.ToString(), newBorderSet);
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// set fore color of Parameter (text color)
        /// </summary>
        /// <param name="parameterName">Parameter name (do not empty names "" of StrategyParameter; for StrategyParameterButton use "buttonLabel"; for StrategyParameterLabel use "label")</param>
        /// <param name="color">color</param>
        public void SetForeColorParameter(string parameterName, System.Drawing.Color color)
        {
            try
            {
                ParamDesign newForeColorSet = new ParamDesign(ParamDesignType.ForeColor, parameterName, color, 1);

                if (_parameterDesigns.ContainsKey(parameterName + ParamDesignType.ForeColor.ToString()))
                {
                    _parameterDesigns[parameterName + ParamDesignType.ForeColor.ToString()] = newForeColorSet;
                }
                else
                {
                    _parameterDesigns.Add(parameterName + ParamDesignType.ForeColor.ToString(), newForeColorSet);
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// set selection color of Parameter
        /// </summary>
        /// <param name="parameterName">Parameter name (do not empty names "" of StrategyParameter; for StrategyParameterButton use "buttonLabel"; for StrategyParameterLabel use "label")</param>
        /// <param name="color">color</param>
        public void SetSelectionColorParameter(string parameterName, System.Drawing.Color color)
        {
            try
            {
                ParamDesign newSelectionColorSet = new ParamDesign(ParamDesignType.SelectionColor, parameterName, color, 1);

                if (_parameterDesigns.ContainsKey(parameterName + ParamDesignType.SelectionColor.ToString()))
                {
                    _parameterDesigns[parameterName + ParamDesignType.SelectionColor.ToString()] = newSelectionColorSet;
                }
                else
                {
                    _parameterDesigns.Add(parameterName + ParamDesignType.SelectionColor.ToString(), newSelectionColorSet);
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// visual designs of Parameters
        /// </summary>
        public IReadOnlyDictionary<string, ParamDesign> ParameterDesigns => _parameterDesigns;

        private Dictionary<string, ParamDesign> _parameterDesigns = new Dictionary<string, ParamDesign>();

        /// <summary>	
        ///  repaint Parameter tables (it is not recommended to call often, recommended >100 ms)
        /// </summary>
        public void RePaintParameterTables()
        {
            IsRePaintParameterTables = IsRePaintParameterTables == false;
        }

        /// <summary>
        /// status of Parameter tables repaint (it is not specific pointer)
        /// </summary>
        public bool IsRePaintParameterTables { get; private set; }
    }

    /// <summary>
    /// custom tab options
    /// </summary>
    public class CustomTabToParametersUi
    {
        public CustomTabToParametersUi(string label)
        {
            Label = label;

            CreateGrid();
        }

        public void CreateGrid()
        {
            if (MainWindow.GetDispatcher.CheckAccess() == false)
            {
                MainWindow.GetDispatcher.Invoke(new Action(CreateGrid));
                return;
            }

            GridToPaint = new Grid();
        }

        private CustomTabToParametersUi()
        {
        }

        /// <summary>
        /// tab title
        /// </summary>
        public string Label { get; private set; }

        /// <summary>
        /// the element to be placed on the tab
        /// </summary>
        public Grid GridToPaint;

        public void AddChildren(object children)
        {
            try
            {
                if (GridToPaint.Dispatcher.CheckAccess() == false)
                {
                    GridToPaint.Dispatcher.Invoke(new Action<object>(AddChildren), children);
                    return;
                }

                GridToPaint.Children.Add((UIElement)children);
            }
            catch
            {
                // ignore
            }
        }
    }

    /// <summary>
    /// visual design of Parameter
    /// </summary>
    public readonly struct ParamDesign
    {
        public ParamDesign(ParamDesignType designType, string parameterName, System.Drawing.Color color, int thickness)
        {
            DesignType = designType;
            ParameterName = parameterName;
            Color = color;
            Thickness = thickness;
        }

        /// <summary>
        /// type of Parameter visual design
        /// </summary>
        public ParamDesignType DesignType { get; }

        /// <summary>
        /// Parameter name
        /// </summary>
        public string ParameterName { get; }

        public System.Drawing.Color Color { get; }

        public int Thickness { get; }
    }

    /// <summary>
    /// robot trade regime
    /// </summary>
    public enum BotTradeRegime
    {
        /// <summary>
        /// is on
        /// </summary>
        On,

        /// <summary>
        /// on only long position
        /// </summary>
        OnlyLong,

        /// <summary>
        /// on only short position
        /// </summary>
        OnlyShort,

        /// <summary>
        /// on only close position
        /// </summary>
        OnlyClosePosition,

        /// <summary>
        /// robot is off
        /// </summary>
        Off
    }

    /// <summary>
    /// type of Parameter visual design
    /// </summary>
    public enum ParamDesignType
    {
        /// <summary>
        /// fore color of Parameter
        /// </summary>
        ForeColor,

        /// <summary>
        /// border under of Parameter 
        /// </summary>
        BorderUnder,

        /// <summary>
        /// selection color of Parameter
        /// </summary>
        SelectionColor
    }
}
