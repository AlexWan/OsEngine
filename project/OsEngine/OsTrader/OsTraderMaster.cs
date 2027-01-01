/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using OsEngine.Alerts;
using OsEngine.Entity;
using OsEngine.Journal;
using OsEngine.Language;
using OsEngine.Logging;
using OsEngine.Market;
using OsEngine.Market.Connectors;
using OsEngine.Market.Servers;
using OsEngine.Market.Servers.Tester;
using OsEngine.OsTrader.MemoryRH;
using OsEngine.OsTrader.Panels;
using OsEngine.OsTrader.Panels.Tab;
using OsEngine.OsTrader.RiskManager;
using OsEngine.OsTrader.ServerAvailability;
using OsEngine.PrimeSettings;
using OsEngine.Robots;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms.Integration;
using System.Windows.Shapes;
using System.Windows.Threading;
using Grid = System.Windows.Controls.Grid;

namespace OsEngine.OsTrader
{
    /// <summary>
    /// Class manager for robots
    /// </summary>
    public class OsTraderMaster
    {
        #region Static Part

        public static OsTraderMaster Master;

        #endregion

        /// <summary>
        /// Create a robot manager
        /// </summary>
        /// <param name="gridChart">chart area wpf</param>
        /// <param name="hostChart">chart area windows forms</param>
        /// <param name="hostGlass">market depth area</param>
        /// <param name="hostOpenDeals">open positions table area</param>
        /// <param name="hostCloseDeals">closed positions table area</param>
        /// <param name="hostLogBot">bot log area</param>
        /// <param name="hostLogPrime">prime log area</param>
        /// <param name="rectangleAroundChart">square by chart</param>
        /// <param name="hostAlerts">area for alerts</param>
        /// <param name="tabPanel">bots tabControl</param>
        /// <param name="tabBotTab">toolbar robot panel</param>
        /// <param name="textBoxLimitPrice">Textbox with limit price when entering an position</param>
        /// <param name="gridChartControlPanel">grid for chart control panel</param>
        /// <param name="startProgram">type of program that requested class creation</param>
        public OsTraderMaster(Grid gridChart, WindowsFormsHost hostChart, WindowsFormsHost hostGlass, WindowsFormsHost hostOpenDeals,
            WindowsFormsHost hostCloseDeals, WindowsFormsHost hostLogBot, WindowsFormsHost hostLogPrime, Rectangle rectangleAroundChart,
            WindowsFormsHost hostAlerts,
            TabControl tabPanel, TabControl tabBotTab, TextBox textBoxLimitPrice, 
            Grid gridChartControlPanel, StartProgram startProgram, TabControl tabControlControl
            , WindowsFormsHost hostGrids)
        {
            NumberGen.GetNumberOrder(startProgram);
            _startProgram = startProgram;

            if (_startProgram == StartProgram.IsTester)
            {
                _typeWorkKeeper = ConnectorWorkType.Tester;
                // servers are kept in creation order, a live server can be created before the Tester server. So TesterServer is found by type, not by index 0
                TesterServer testerServer = (TesterServer)ServerMaster.GetServers()?.Find(server => server.ServerType == ServerType.Tester);
                if (testerServer != null)
                {
                    testerServer.TestingStartEvent += StrategyKeeper_TestingStartEvent;
                    testerServer.TestingFastEvent += StrategyKeeper_TestingFastEvent;
                    testerServer.TestingEndEvent += StrategyKeeper_TestingEndEvent;
                }
                else
                {
                    SendNewLogMessage("Tester server not found. Tester events are not subscribed.", LogMessageType.Error);
                }
            }

            if (_startProgram == StartProgram.IsOsTrader)
            {
                ServerMaster.ActivateAutoConnection();
                ServerMaster.ActivateProxy();
                ServerMaster.ActivateCopyMaster();
                ServerAvailabilityMaster.Activate();

                if (PrimeSettingsMaster.MemoryCleanerRegime == MemoryCleanerRegime.At5Minutes)
                {
                    _memoryCleaner = new MemoryCleaner(5);
                    _memoryCleaner.LogMessageEvent += SendNewLogMessage;
                }
                else if(PrimeSettingsMaster.MemoryCleanerRegime == MemoryCleanerRegime.At30Minutes)
                {
                    _memoryCleaner = new MemoryCleaner(30);
                    _memoryCleaner.LogMessageEvent += SendNewLogMessage;
                }
                else if (PrimeSettingsMaster.MemoryCleanerRegime == MemoryCleanerRegime.AtDay)
                {
                    _memoryCleaner = new MemoryCleaner(1440);
                    _memoryCleaner.LogMessageEvent += SendNewLogMessage;
                }
            }

            //ServerMaster.LogMessageEvent += SendNewLogMessage;

            _tabBotTab = tabBotTab;

            if (_tabBotTab != null &&
                _tabBotTab.Items != null)
            {
                _tabBotTab.Items.Clear();
            }

            _gridChart = gridChart;
            _textBoxLimitPrice = textBoxLimitPrice;
            _hostChart = hostChart;
            _hostGlass = hostGlass;
            _hostOpenDeals = hostOpenDeals;
            _hostCloseDeals = hostCloseDeals;
            _hostBoxLog = hostLogBot;
            _rectangleAroundChart = rectangleAroundChart;
            _hostAlerts = hostAlerts;
            _gridChartControlPanel = gridChartControlPanel;
            _tabControlControl = tabControlControl;
            _hostGrids = hostGrids;
            _tabBotNames = tabPanel;

            if(_tabBotNames != null)
            {
                _tabBotNames.Items.Clear();
            }

            _riskManager = new RiskManager.RiskManager("GlobalRiskManager", _startProgram);
            _riskManager.RiskManagerAlarmEvent += _riskManager_RiskManagerAlarmEvent;
            _riskManager.LogMessageEvent += SendNewLogMessage;

            _log = new Log("Prime", _startProgram);
            _log.StartPaint(hostLogPrime);
            _log.Listen(this);
            _hostLogPrime = hostLogPrime;

            SendNewLogMessage(OsLocalization.Trader.Label1, LogMessageType.User);

            Load();

            if(_tabBotNames != null)
            {
                _tabBotNames.SelectionChanged += _tabBotControl_SelectionChanged;
            }
            
            ReloadRiskJournals();

            Master = this;

            if (CriticalErrorHandler.ErrorInStartUp && CriticalErrorEvent != null)
            {
                try
                {
                    CriticalErrorEvent();
                }
                catch (Exception error)
                {
                    SendNewLogMessage($"{error.Message} {error.StackTrace}", LogMessageType.Error);
                }
            }

            ServerMaster.ClearPositionOnBoardEvent += ServerMaster_ClearPositionOnBoardEvent;
        }

        public static event System.Action CriticalErrorEvent;

        /// <summary>
        /// Create a robot manager
        /// </summary>
        /// <param name="startProgram">type of program that requested class creation</param>
        /// <param name="hostLogPrime">prime log area</param>
        public OsTraderMaster(StartProgram startProgram, WindowsFormsHost hostLogPrime)
        {
            NumberGen.GetNumberOrder(startProgram);
            _startProgram = startProgram;

            if (_startProgram == StartProgram.IsTester)
            {
                _typeWorkKeeper = ConnectorWorkType.Tester;
                // servers are kept in creation order, a live server can be created before the Tester server. So TesterServer is found by type, not by index 0
                TesterServer testerServer = (TesterServer)ServerMaster.GetServers()?.Find(server => server.ServerType == ServerType.Tester);
                if (testerServer != null)
                {
                    testerServer.TestingStartEvent += StrategyKeeper_TestingStartEvent;
                    testerServer.TestingFastEvent += StrategyKeeper_TestingFastEvent;
                    testerServer.TestingEndEvent += StrategyKeeper_TestingEndEvent;
                }
                else
                {
                    SendNewLogMessage("Tester server not found. Tester events are not subscribed.", LogMessageType.Error);
                }
            }

            if (_startProgram != StartProgram.IsTester)
            {
                ServerMaster.ActivateAutoConnection();
            }

            ServerMaster.LogMessageEvent += SendNewLogMessage;

            _riskManager = new RiskManager.RiskManager("GlobalRiskManager", _startProgram);
            _riskManager.RiskManagerAlarmEvent += _riskManager_RiskManagerAlarmEvent;
            _riskManager.LogMessageEvent += SendNewLogMessage;

            _log = new Log("Prime", _startProgram);
            _log.StartPaint(hostLogPrime);
            _log.Listen(this);
            _hostLogPrime = hostLogPrime;

            SendNewLogMessage(OsLocalization.Trader.Label1, LogMessageType.User);

            Load();
            _tabBotNames.SelectionChanged += _tabBotControl_SelectionChanged;
            ReloadRiskJournals();
            
            Master = this;

            ServerMaster.ClearPositionOnBoardEvent += ServerMaster_ClearPositionOnBoardEvent;
        }

        private WindowsFormsHost _hostLogPrime;
        private WindowsFormsHost _hostChart;
        private Grid _gridChart;
        private WindowsFormsHost _hostGlass;
        private WindowsFormsHost _hostOpenDeals;
        private WindowsFormsHost _hostCloseDeals;
        private WindowsFormsHost _hostBoxLog;
        private Rectangle _rectangleAroundChart;
        private WindowsFormsHost _hostAlerts;
        private TabControl _tabBotNames;
        private TabControl _tabBotTab;
        private ConnectorWorkType _typeWorkKeeper;
        private TextBox _textBoxLimitPrice;
        private Grid _gridChartControlPanel;
        private TabControl _tabControlControl;
        private WindowsFormsHost _hostGrids;

        /// <summary>
        /// Type of program that requested class creation
        /// </summary>
        public StartProgram _startProgram;

        /// <summary>
        /// Bots array
        /// </summary>
        public List<BotPanel> PanelsArray = new List<BotPanel>();

        /// <summary>
        /// Blocker of multi-threaded access to PanelsArray: UI mutates it,
        /// ReloadRiskJournals and copy sites run on the screener worker
        /// </summary>
        private readonly object _panelsArrayLocker = new object();

        /// <summary>
        /// Atomic snapshot of PanelsArray for readers running off the UI thread
        /// </summary>
        private BotPanel[] GetPanelsArraySnapshot()
        {
            lock (_panelsArrayLocker)
            {
                if (PanelsArray == null)
                {
                    return new BotPanel[0];
                }

                return PanelsArray.ToArray();
            }
        }

        /// <summary>Atomically swaps two bots: the pair of index writes must be atomic for snapshot readers (2100)</summary>
        internal void SwapPanels(int index1, int index2)
        {
            lock (_panelsArrayLocker)
            {
                if (PanelsArray == null || index1 < 0 || index1 >= PanelsArray.Count
                    || index2 < 0 || index2 >= PanelsArray.Count)
                {
                    return;
                }
                BotPanel panel = PanelsArray[index1];
                PanelsArray[index1] = PanelsArray[index2];
                PanelsArray[index2] = panel;
            }
        }

        /// <summary>
        /// The bot to which the interface is currently connected
        /// </summary>
        public BotPanel _activePanel;

        /// <summary>
        /// Load robots with saved names
        /// </summary>
        private void Load()
        {
            if (!File.Exists(EnginePaths.Get("Settings" + _typeWorkKeeper + "Keeper.txt")))
            { 
                // if there is no file we need. Just go out
                return;
            }


            int botCount = 0;
            using (StreamReader reader = new StreamReader(EnginePaths.Get("Settings" + _typeWorkKeeper + "Keeper.txt")))
            {
                while (!reader.EndOfStream)
                {
                    if (!string.IsNullOrWhiteSpace(reader.ReadLine()))
                    {
                        botCount++;
                    }
                }
            }

            if (botCount == 0)
            {
                return;
            }

            lock (_panelsArrayLocker)
            {
                PanelsArray = new List<BotPanel>();
            }

            int botIterator = 0;
            using (StreamReader reader = new StreamReader(EnginePaths.Get("Settings" + _typeWorkKeeper + "Keeper.txt")))
            {
                while (!reader.EndOfStream)
                {
                    string[] names = reader.ReadLine().Split('@');

                    if (names.Length < 2
                        || string.IsNullOrEmpty(names[0])
                        || string.IsNullOrEmpty(names[1]))
                    {
                        continue;
                    }

                    BotPanel bot = null;

                    if (names.Length > 2)
                    {
                        try
                        {
                            bot = BotFactory.GetStrategyForName(names[1], names[0], _startProgram, Convert.ToBoolean(names[2]));
                        }
                        catch (Exception e)
                        {
                            SendNewLogMessage(" Error on bot creation. Bot Name: " + names[1] + " \n" + e.ToString(), LogMessageType.Error);
                            continue;
                        }
                    }
                    else
                    {
                        bot = BotFactory.GetStrategyForName(names[1], names[0], _startProgram, false);
                    }

                    if (bot == null)
                    {
                        SendNewLogMessage(" Error on bot creation. Bot class not found: " + names[1] + " Bot Name: " + names[0], LogMessageType.Error);
                        continue;
                    }

                    if(names.Length >= 4)
                    {
                        if(string.IsNullOrEmpty(names[3]) == false)
                        {
                            bot.PublicName = names[3];
                        }
                    }

                    if (bot != null)
                    {
                        lock (_panelsArrayLocker)
                        {
                            PanelsArray.Add(bot);
                        }

                        if (BotCreateEvent != null)
                        {
                            BotCreateEvent(bot);
                        }

                        if (_tabBotNames != null)
                        {
                            _tabBotNames.Items.Add(" " + PanelsArray[botIterator].NameStrategyUniq + " ");
                            SendNewLogMessage(OsLocalization.Trader.Label2 + PanelsArray[botIterator].NameStrategyUniq,
                                LogMessageType.System);
                        }

                        botIterator++;

                        bot.NewTabCreateEvent += _bot_NewTabCreateEvent;
                    }
                }
            }
            if (PanelsArray.Count != 0)
            {
                ReloadActiveBot(PanelsArray[0]);
            }

            LoadGroups();
        }

        /// <summary>
        /// Save robots names
        /// </summary>
        public void Save()
        {
            try
            {
                // Snapshot under the locker: the delete path calls Save from the teardown thread
                BotPanel[] snapshot;

                lock (_panelsArrayLocker)
                {
                    snapshot = PanelsArray == null ? new BotPanel[0] : PanelsArray.ToArray();
                }

                using (StreamWriter writer = new StreamWriter(EnginePaths.Get("Settings" + _typeWorkKeeper + "Keeper.txt"), false))
                {
                    for (int i = 0; i < snapshot.Length; i++)
                    {
                        if(snapshot[i].IsScript == false)
                        {
                            writer.WriteLine(snapshot[i].NameStrategyUniq + "@" +
                                             snapshot[i].GetNameStrategyType() +
                                              "@" + false
                                              + "@" + snapshot[i].PublicName);
                        }
                        else
                        {
                            writer.WriteLine(snapshot[i].NameStrategyUniq + "@" +
                            snapshot[i].FileName +
                            "@" + true
                             + "@" + snapshot[i].PublicName);
                        }
                    }

                    writer.Close();
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        #region Groups

        /// <summary>
        /// user created robot groups in creation order. Base group is not included
        /// </summary>
        private List<string> _botsGroups = new List<string>();

        /// <summary>
        /// collapsed state of groups by name, including the base group
        /// </summary>
        private Dictionary<string, bool> _groupsCollapsed = new Dictionary<string, bool>();

        /// <summary>
        /// User created robot groups in creation order
        /// </summary>
        public List<string> GetBotsGroups()
        {
            return new List<string>(_botsGroups);
        }

        /// <summary>
        /// Add new robot group
        /// </summary>
        public void AddNewGroup(string name)
        {
            try
            {
                if (string.IsNullOrEmpty(name)
                    || name == BotPanel.BaseGroupName
                    || _botsGroups.Contains(name))
                {
                    return;
                }

                _botsGroups.Add(name);
                SaveGroups();
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Delete robot group. Robots from the group return to the base group
        /// </summary>
        public void DeleteGroup(string name)
        {
            try
            {
                if (_botsGroups.Contains(name) == false)
                {
                    return;
                }

                _botsGroups.Remove(name);
                _groupsCollapsed.Remove(name);

                for (int i = 0; PanelsArray != null && i < PanelsArray.Count; i++)
                {
                    if (PanelsArray[i].BotGroup == name)
                    {
                        PanelsArray[i].BotGroup = BotPanel.BaseGroupName;
                    }
                }

                SaveGroups();
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Move robot to group
        /// </summary>
        public void MoveBotToGroup(BotPanel bot, string groupName)
        {
            try
            {
                if (bot == null)
                {
                    return;
                }

                if (groupName != BotPanel.BaseGroupName
                    && _botsGroups.Contains(groupName) == false)
                {
                    return;
                }

                bot.BotGroup = groupName;
                SaveGroups();
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Is the group collapsed in the bots list
        /// </summary>
        public bool IsGroupCollapsed(string groupName)
        {
            if (groupName != null
                && _groupsCollapsed.ContainsKey(groupName))
            {
                return _groupsCollapsed[groupName];
            }

            return false;
        }

        /// <summary>
        /// Set the collapsed state of the group in the bots list
        /// </summary>
        public void SetGroupCollapsed(string groupName, bool collapsed)
        {
            try
            {
                if (string.IsNullOrEmpty(groupName))
                {
                    return;
                }

                _groupsCollapsed[groupName] = collapsed;
                SaveGroups();
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Load robot groups from file
        /// </summary>
        private void LoadGroups()
        {
            try
            {
                string path = EnginePaths.Get("Settings" + _typeWorkKeeper + "KeeperGroups.txt");

                using (StreamReader reader = new StreamReader(path))
                {
                    while (reader.EndOfStream == false)
                    {
                        string line = reader.ReadLine();

                        if (string.IsNullOrWhiteSpace(line))
                        {
                            continue;
                        }

                        string[] values = line.Split('@');

                        if (values.Length < 3)
                        {
                            continue;
                        }

                        if (values[0] == "GROUP")
                        {
                            bool collapsed = false;

                            try
                            {
                                collapsed = Convert.ToBoolean(values[2]);
                            }
                            catch
                            {
                                // ignore
                            }

                            if (values[1] == BotPanel.BaseGroupName)
                            {
                                _groupsCollapsed[BotPanel.BaseGroupName] = collapsed;
                            }
                            else if (_botsGroups.Contains(values[1]) == false)
                            {
                                _botsGroups.Add(values[1]);
                                _groupsCollapsed[values[1]] = collapsed;
                            }
                        }
                        else if (values[0] == "BOT")
                        {
                            BotPanel bot = null;

                            for (int i = 0; PanelsArray != null && i < PanelsArray.Count; i++)
                            {
                                if (PanelsArray[i].NameStrategyUniq == values[1])
                                {
                                    bot = PanelsArray[i];
                                    break;
                                }
                            }

                            if (bot == null)
                            {
                                continue;
                            }

                            if (values[2] != BotPanel.BaseGroupName
                                && _botsGroups.Contains(values[2]) == false)
                            {
                                _botsGroups.Add(values[2]);
                            }

                            bot.BotGroup = values[2];
                        }
                    }

                    reader.Close();
                }
            }
            // A missing groups file is the normal state before the first group save.
            catch (FileNotFoundException)
            {
            }
            // A missing Engine folder is the normal first-run state of a fresh deployment.
            catch (DirectoryNotFoundException)
            {
            }
            catch (Exception error)
            {
                SafeLogFailure("Failed to load bot groups. " + error);
            }
        }

        /// <summary>
        /// Save robot groups to file
        /// </summary>
        public void SaveGroups()
        {
            try
            {
                using (StreamWriter writer = new StreamWriter(EnginePaths.Get("Settings" + _typeWorkKeeper + "KeeperGroups.txt"), false))
                {
                    writer.WriteLine("GROUP@" + BotPanel.BaseGroupName + "@" + IsGroupCollapsed(BotPanel.BaseGroupName));

                    for (int i = 0; i < _botsGroups.Count; i++)
                    {
                        writer.WriteLine("GROUP@" + _botsGroups[i] + "@" + IsGroupCollapsed(_botsGroups[i]));
                    }

                    for (int i = 0; PanelsArray != null && i < PanelsArray.Count; i++)
                    {
                        if (string.IsNullOrEmpty(PanelsArray[i].BotGroup) == false
                            && PanelsArray[i].BotGroup != BotPanel.BaseGroupName)
                        {
                            writer.WriteLine("BOT@" + PanelsArray[i].NameStrategyUniq + "@" + PanelsArray[i].BotGroup);
                        }
                    }

                    writer.Close();
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        // Log delivery can fail on this startup path, so errors go to the plain Debug channel.
        private static void SafeLogFailure(string message)
        {
            try
            {
                System.Diagnostics.Debug.WriteLine(message);
            }
            catch
            {
                // A failing trace listener must not escape the load handler.
            }
        }

        #endregion

        /// <summary>
        /// Save robots preset to file
        /// </summary>
        /// <param name="filePath">path to preset file</param>
        /// <param name="prefix">prefix added to robot names in the preset file</param>
        public void SaveBotsPreset(string filePath, string prefix)
        {
            try
            {
                if (PanelsArray == null || PanelsArray.Count == 0)
                {
                    CustomMessageBoxUi uiNoBots = new CustomMessageBoxUi(OsLocalization.Trader.Label750);
                    uiNoBots.ShowDialog();
                    return;
                }

                if (prefix == null)
                {
                    prefix = "";
                }

                prefix = prefix.Trim();

                if (prefix.Contains("@") || prefix.Contains(":"))
                {
                    SendNewLogMessage(OsLocalization.Trader.Label769, LogMessageType.Error);
                    return;
                }

                // суффикс добавляется в конец имени как введён пользователем
                string nameSuffix = prefix;

                // пишем во временный файл, чтобы при сбое не оставить половинчатый пресет
                string tempFilePath = filePath + ".tmp";

                List<string> botsWithoutParams = new List<string>();

                using (StreamWriter writer = new StreamWriter(tempFilePath, false))
                {
                    writer.WriteLine("OsEngine Bots Preset v1");

                    for (int i = 0; i < PanelsArray.Count; i++)
                    {
                        string botName = PanelsArray[i].NameStrategyUniq + nameSuffix;

                        if (PanelsArray[i].IsScript == false)
                        {
                            writer.WriteLine("ROBOT:" + botName + "@" +
                                             PanelsArray[i].GetNameStrategyType() +
                                              "@" + false
                                              + "@" + PanelsArray[i].PublicName);
                        }
                        else
                        {
                            writer.WriteLine("ROBOT:" + botName + "@" +
                            PanelsArray[i].FileName +
                            "@" + true
                             + "@" + PanelsArray[i].PublicName);
                        }
                    }

                    writer.WriteLine("---");

                    for (int i = 0; i < PanelsArray.Count; i++)
                    {
                        string botName = PanelsArray[i].NameStrategyUniq;
                        string paramsPath = EnginePaths.Get(botName + "Parametrs.txt");

                        if (!File.Exists(paramsPath))
                        {
                            botsWithoutParams.Add(botName);
                            continue;
                        }

                        List<string> paramsContent = null;

                        try
                        {
                            paramsContent = new List<string>();

                            using (StreamReader reader = new StreamReader(paramsPath))
                            {
                                while (!reader.EndOfStream)
                                {
                                    paramsContent.Add(reader.ReadLine());
                                }
                            }
                        }
                        catch (Exception error)
                        {
                            SendNewLogMessage(error.ToString(), LogMessageType.Error);
                            botsWithoutParams.Add(botName);
                            continue;
                        }

                        // маркеры параметров пишем с тем же именем, что и строка робота
                        string botNameInPreset = botName + nameSuffix;

                        writer.WriteLine("PARAMS_START:" + botNameInPreset);

                        for (int j = 0; j < paramsContent.Count; j++)
                        {
                            writer.WriteLine(paramsContent[j]);
                        }

                        writer.WriteLine("PARAMS_END:" + botNameInPreset);
                    }
                }

                if (File.Exists(filePath))
                {
                    File.Delete(filePath);
                }

                File.Move(tempFilePath, filePath);

                SendNewLogMessage(string.Format(OsLocalization.Trader.Label755, filePath), LogMessageType.System);

                if (botsWithoutParams.Count > 0)
                {
                    string namesLine = string.Join(", ", botsWithoutParams);

                    SendNewLogMessage(string.Format(OsLocalization.Trader.Label761, botsWithoutParams.Count)
                        + ". " + namesLine, LogMessageType.Error);
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Load robots preset from file
        /// </summary>
        /// <param name="filePath">path to preset file</param>
        public void LoadBotsPreset(string filePath)
        {
            try
            {
                if (!File.Exists(filePath))
                {
                    CustomMessageBoxUi uiNoFile = new CustomMessageBoxUi(OsLocalization.Trader.Label751);
                    uiNoFile.ShowDialog();
                    return;
                }

                List<string> allLines = new List<string>();
                using (StreamReader reader = new StreamReader(filePath))
                {
                    while (!reader.EndOfStream)
                    {
                        allLines.Add(reader.ReadLine());
                    }
                }

                if (allLines.Count == 0
                    || allLines[0].StartsWith("OsEngine Bots Preset v") == false)
                {
                    CustomMessageBoxUi uiBadFormat = new CustomMessageBoxUi(OsLocalization.Trader.Label753);
                    uiBadFormat.ShowDialog();
                    return;
                }

                int separatorIndex = allLines.FindIndex(l => l == "---");
                if (separatorIndex == -1)
                {
                    CustomMessageBoxUi uiNoSeparator = new CustomMessageBoxUi(OsLocalization.Trader.Label753);
                    uiNoSeparator.ShowDialog();
                    return;
                }

                List<string> robotLines = allLines.GetRange(0, separatorIndex);
                List<string> paramsLines = allLines.GetRange(separatorIndex + 1, allLines.Count - separatorIndex - 1);

                Dictionary<string, List<string>> botParams = new Dictionary<string, List<string>>();
                string currentBot = null;

                for (int i = 0; i < paramsLines.Count; i++)
                {
                    string line = paramsLines[i];
                    if (string.IsNullOrWhiteSpace(line))
                    {
                        continue;
                    }

                    if (line.StartsWith("PARAMS_START:"))
                    {
                        currentBot = line.Substring("PARAMS_START:".Length);
                        botParams[currentBot] = new List<string>();
                    }
                    else if (line.StartsWith("PARAMS_END:"))
                    {
                        currentBot = null;
                    }
                    else if (currentBot != null)
                    {
                        botParams[currentBot].Add(line);
                    }
                }

                HashSet<string> usedTargetNames = new HashSet<string>();

                if (PanelsArray != null)
                {
                    for (int i = 0; i < PanelsArray.Count; i++)
                    {
                        usedTargetNames.Add(PanelsArray[i].NameStrategyUniq);
                    }
                }

                if (PanelsArray == null)
                {
                    lock (_panelsArrayLocker)
                    {
                        if (PanelsArray == null)
                        {
                            PanelsArray = new List<BotPanel>();
                        }
                    }
                }

                int botIterator = PanelsArray.Count;

                int botsBeforeLoad = PanelsArray.Count;

                List<string> loadErrors = new List<string>();

                for (int i = 1; i < robotLines.Count; i++)
                {
                    string robotLine = robotLines[i];
                    if (!robotLine.StartsWith("ROBOT:"))
                    {
                        continue;
                    }

                    robotLine = robotLine.Substring("ROBOT:".Length);
                    string[] names = robotLine.Split('@');

                    if (names.Length < 2
                        || string.IsNullOrEmpty(names[0])
                        || string.IsNullOrEmpty(names[1]))
                    {
                        SendNewLogMessage(string.Format(OsLocalization.Trader.Label759, robotLine), LogMessageType.Error);
                        continue;
                    }

                    string originalName = names[0];
                    string targetName = originalName;

                    if (usedTargetNames.Contains(targetName))
                    {
                        SendNewLogMessage(string.Format(OsLocalization.Trader.Label754, originalName, targetName), LogMessageType.Error);
                        continue;
                    }

                    usedTargetNames.Add(targetName);

                    string paramsPath = EnginePaths.Get(targetName + "Parametrs.txt");

                    if (botParams.ContainsKey(originalName) && botParams[originalName].Count > 0)
                    {
                        using (StreamWriter writer = new StreamWriter(paramsPath, false))
                        {
                            for (int j = 0; j < botParams[originalName].Count; j++)
                            {
                                writer.WriteLine(botParams[originalName][j]);
                            }
                        }
                    }

                    BotPanel bot = null;

                    try
                    {
                        bool isScript = false;

                        if (names.Length > 2)
                        {
                            isScript = Convert.ToBoolean(names[2]);
                        }

                        bot = BotFactory.GetStrategyForName(names[1], targetName, _startProgram, isScript);
                    }
                    catch (Exception e)
                    {
                        SendNewLogMessage("Error on bot creation. Bot Name: " + names[1] + "\n" + e.ToString(), LogMessageType.Error);
                    }

                    if (bot == null)
                    {
                        // робот не создан — удаляем записанный для него файл параметров
                        try
                        {
                            if (File.Exists(paramsPath))
                            {
                                File.Delete(paramsPath);
                            }
                        }
                        catch (Exception error)
                        {
                            SendNewLogMessage(error.ToString(), LogMessageType.Error);
                        }

                        usedTargetNames.Remove(targetName);
                        loadErrors.Add(originalName);
                        continue;
                    }

                    if (names.Length >= 4 && string.IsNullOrEmpty(names[3]) == false)
                    {
                        bot.PublicName = names[3];
                    }
                    else
                    {
                        bot.PublicName = originalName;
                    }

                    lock (_panelsArrayLocker)
                    {
                        PanelsArray.Add(bot);
                    }

                    if (BotCreateEvent != null)
                    {
                        BotCreateEvent(bot);
                    }

                    if (_tabBotNames != null)
                    {
                        _tabBotNames.Items.Add(" " + PanelsArray[botIterator].NameStrategyUniq + " ");
                        SendNewLogMessage(OsLocalization.Trader.Label2 + PanelsArray[botIterator].NameStrategyUniq,
                            LogMessageType.System);
                    }

                    botIterator++;

                    bot.NewTabCreateEvent += _bot_NewTabCreateEvent;
                }

                if (PanelsArray.Count != 0)
                {
                    ReloadActiveBot(PanelsArray[0]);
                }

                Save();

                SendNewLogMessage(string.Format(OsLocalization.Trader.Label756, filePath), LogMessageType.System);

                if (PanelsArray.Count > botsBeforeLoad)
                {
                    SendNewLogMessage(OsLocalization.Trader.Label765, LogMessageType.System);
                }

                if (loadErrors.Count > 0)
                {
                    string namesLine = string.Join(", ", loadErrors);

                    SendNewLogMessage(string.Format(OsLocalization.Trader.Label760, loadErrors.Count)
                        + ". " + namesLine, LogMessageType.Error);
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Changed selected item
        /// </summary>
        void _tabBotControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            try
            {
                if (_activePanel != null && _tabBotNames.SelectedItem.ToString() == _activePanel.NameStrategyUniq ||
                    _tabBotNames.SelectedItem == null)
                {
                    return;
                }

                SetNewActiveBotFromName(_tabBotNames.SelectedItem.ToString());
                if (_activePanel != null)
                {
                    _tabBotNames.IsEnabled = false;

                    Task task = new Task(TabEnadler);
                    task.Start();
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// The method allows to touch the tabs with the names of robots, after redrawing the window with candles
        /// </summary>
        private async void TabEnadler()
        {
            try
            {
                if (_tabBotNames != null && !_tabBotNames.Dispatcher.CheckAccess())
                {
                    await Task.Delay(1000);
                    _tabBotNames.Dispatcher.Invoke(TabEnadler);
                    return;
                }

                if (_tabBotNames != null)
                {
                    _tabBotNames.IsEnabled = true;
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Assign draw new active bot
        /// </summary>
        private void ReloadActiveBot(BotPanel newActiveBot)
        {
            try
            {
                if (_activePanel != null && _gridChart != null)
                {
                    _activePanel.StopPaint();
                }

                _activePanel = newActiveBot;

                if (_tabBotNames == null)
                {
                    return;
                }

                _activePanel.StartPaint(_gridChart, _hostChart, _hostGlass, _hostOpenDeals, 
                    _hostCloseDeals, _hostBoxLog, _rectangleAroundChart, _hostAlerts, 
                    _tabBotTab, _textBoxLimitPrice, _gridChartControlPanel, 
                    null,_tabControlControl,_hostGrids);

                _tabBotNames.SelectionChanged -= _tabBotControl_SelectionChanged;

                _tabBotNames.SelectedItem = " " + _activePanel.NameStrategyUniq + " ";

                if (_tabBotNames.SelectedItem == null || _tabBotNames.SelectedItem.ToString() != " " + _activePanel.NameStrategyUniq + " ")
                {
                    _tabBotNames.Items.Add(" " + _activePanel.NameStrategyUniq + " ");
                    _tabBotNames.SelectedItem = " " + _activePanel.NameStrategyUniq + " ";
                }

                _tabBotNames.SelectionChanged += _tabBotControl_SelectionChanged;
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Interface for changing the active bot from the form
        /// </summary>
        private void SetNewActiveBotFromName(string newBotName)
        {
            try
            {
                if (PanelsArray != null)
                {
                    for (int i = 0; i < PanelsArray.Count; i++)
                    {
                        if (PanelsArray[i].NameStrategyUniq.Replace(" ", "") == newBotName.Replace(" ", ""))
                        {
                            ReloadActiveBot(PanelsArray[i]);
                            return;
                        }
                    }
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        #region Risk manager

        /// <summary>
        /// Risk Manager
        /// </summary>
        private RiskManager.RiskManager _riskManager;

        /// <summary>
        /// Risk manager threw the message
        /// </summary>
        void _riskManager_RiskManagerAlarmEvent(RiskManagerReactionType reactionType)
        {
            try
            {
                if (reactionType == RiskManagerReactionType.CloseAndOff)
                {
                    RiskManagerCloseAndOff();
                }
                else if (reactionType == RiskManagerReactionType.ShowDialog)
                {
                    ShowRiskManagerAlert();
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }

        }

        /// <summary>
        /// Bot created a new tab - reload risk manager logs
        /// </summary>
        private void _bot_NewTabCreateEvent()
        {
            ReloadRiskJournals();
        }

        /// <summary>
        /// Reload risk manager logs
        /// </summary>
        public void ReloadRiskJournals()
        {
            if(_startProgram == StartProgram.IsOsOptimizer)
            {
                return;
            }
            try
            {
                _riskManager.ClearJournals();

                // snapshot: this method runs on the screener worker via NewTabCreateEvent,
                // while UI mutates PanelsArray
                BotPanel[] panels = GetPanelsArraySnapshot();

                List<Journal.Journal> journalsAll = new List<Journal.Journal>();

                for (int i = 0; i < panels.Length; i++)
                {
                    List<Journal.Journal> journalsCurrent = panels[i].GetJournals();

                    for (int i2 = 0; journalsCurrent != null && i2 < journalsCurrent.Count; i2++)
                    {
                        _riskManager.SetNewJournal(journalsCurrent[i2]);

                        journalsAll.Add(journalsCurrent[i2]);
                    }
                }

                if (_globalPositionViewer != null)
                {
                    _globalPositionViewer.ReplaceJournals(journalsAll);
                }

                if (_buyAtStopPosViewer != null)
                {
                    List<BotTabSimple> allTabs = new List<BotTabSimple>();

                    for (int i = 0; i < panels.Length; i++)
                    {
                        List<BotTabSimple> simpleTabs = panels[i].TabsSimple;
                        allTabs.AddRange(simpleTabs);

                        List<BotTabScreener> screenerTabs = panels[i].TabsScreener;
                        for (int i2 = 0; i2 < screenerTabs.Count; i2++)
                        {
                            screenerTabs[i2].CopyTabsInto(allTabs);
                        }
                    }

                    _buyAtStopPosViewer.LoadTabToWatch(allTabs);
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Close all positions and turn off the robot
        /// </summary>
        private void RiskManagerCloseAndOff()
        {
            try
            {
                if (PanelsArray == null)
                {
                    return;
                }

                for (int i = 0; i < PanelsArray.Count; i++)
                {
                    PanelsArray[i].CloseAndOffAllToMarket();
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Throw a window with an alert risk manager
        /// </summary>
        private void ShowRiskManagerAlert()
        {
            try
            {
                if (!_hostGlass.Dispatcher.CheckAccess())
                {
                    _hostGlass.Dispatcher.Invoke(ShowRiskManagerAlert);
                    return;
                }

                AlertMessageSimpleUi ui = new AlertMessageSimpleUi(OsLocalization.Trader.Label3);
                ui.Show();
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Show risk manager settings
        /// </summary>
        public void ShowRiskManagerDialog()
        {
            try
            {
                _riskManager.ShowDialog();
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        #endregion

        #region PositionOnBoard closing

        private void ServerMaster_ClearPositionOnBoardEvent(string secName, Market.Servers.IServer server, string fullName)
        {
            // важно!!!!
            // сервер должен работать и быть активным

            if(server.ServerStatus != Market.Servers.ServerConnectStatus.Connect)
            {
                if (LogMessageEvent != null)
                {
                    LogMessageEvent(OsLocalization.Market.Label84, LogMessageType.Error);
                }
                return;
            }

            try
            {
                //StopBotsWhoTradeSecurity(secName, server);
                CancelOrdersWithSecurity(secName, server);
                DeleteOpenPositionsWithSecurity(secName, server);
                ClosePositionOnBoardWithFakePoses(secName, server, fullName);
            }
            catch (Exception error)
            {
                if(LogMessageEvent != null)
                {
                    LogMessageEvent(error.ToString(), LogMessageType.Error);    
                }
            }
        }

        private void StopBotsWhoTradeSecurity(string secName, Market.Servers.IServer server)
        {
            // Called from a pool thread: PanelsArray is mutated by the UI thread.
            // Take the atomic snapshot per the 2100 contract (GetPanelsArraySnapshot)
            // Currently dead code: the call site in ServerMaster_ClearPositionOnBoardEvent is commented out
            BotPanel[] panelsSnapshot = GetPanelsArraySnapshot();

            for (int i = 0; i < panelsSnapshot.Length; i++)
            {
                BotPanel bot = panelsSnapshot[i];

                if (bot == null)
                {
                    continue;
                }

                List<BotTabSimple> botTabSimples = GetTabsSimpleWithMySecurity(secName, server, bot);

                if (botTabSimples != null &&
                    botTabSimples.Count > 0)
                {
                    bot.OnOffEventsInTabs = false;
                }
            }
        }

        private void CancelOrdersWithSecurity(string secName, Market.Servers.IServer server)
        {

            List<BotTabSimple> tabsWithMySecInAllBots = new List<BotTabSimple>();

            // Called from a pool thread: PanelsArray is mutated by the UI thread.
            // Take the atomic snapshot per the 2100 contract (GetPanelsArraySnapshot)
            BotPanel[] panelsSnapshot = GetPanelsArraySnapshot();

            for (int i = 0; i < panelsSnapshot.Length; i++)
            {
                BotPanel bot = panelsSnapshot[i];

                if (bot == null)
                {
                    continue;
                }

                List<BotTabSimple> botTabSimples = GetTabsSimpleWithMySecurity(secName, server, bot);

                if(botTabSimples != null &&
                    botTabSimples.Count > 0)
                {
                    tabsWithMySecInAllBots.AddRange(botTabSimples);
                }
            }

            for(int i = 0;i< tabsWithMySecInAllBots.Count;i++)
            {
                List<Position> positionsOpen = tabsWithMySecInAllBots[i].PositionsOpenAll;

                if (positionsOpen == null)
                {
                    continue;
                }

                // Called from a pool thread (ClearPositionOnBoardEvent): the live list is mutated
                // concurrently, so iterate over a local copy like DeleteOpenPositionsWithSecurity below
                List<Position> poses = new List<Position>();

                try
                {
                    poses.AddRange(positionsOpen);
                }
                catch (Exception error) when (error is InvalidOperationException || error is ArgumentException)
                {
                    // Torn copy degrades to empty, same as PositionController.CreateOpenPositionsSnapshot
                    SendNewLogMessage("CancelOrdersWithSecurity open positions copy skipped. " + error.ToString(), LogMessageType.Error);
                    poses = new List<Position>();
                }

                for(int j = 0; j < poses.Count; j++)
                {
                    if (poses[j] == null)
                    {
                        continue;
                    }

                    if (poses[j].SecurityName == secName)
                    {
                        tabsWithMySecInAllBots[i].CloseAllOrderToPosition(poses[j]);
                    }
                }
            }

            try
            {
                Security sec = null;

                if (tabsWithMySecInAllBots.Count > 0 && tabsWithMySecInAllBots[0] != null)
                {
                    sec = tabsWithMySecInAllBots[0].Security;
                }

                if(sec != null)
                {
                    AServer aServer = (AServer)server;
                    aServer.CancelAllOrdersToSecurity(sec);
                }
            }
            catch
            {
                // ignore
            }
        }

        private void DeleteOpenPositionsWithSecurity(string secName, Market.Servers.IServer server)
        {
            List<BotTabSimple> tabsWithMySecInAllBots = new List<BotTabSimple>();

            // Called from a pool thread: PanelsArray is mutated by the UI thread.
            // Take the atomic snapshot per the 2100 contract (GetPanelsArraySnapshot)
            BotPanel[] panelsSnapshot = GetPanelsArraySnapshot();

            for (int i = 0; i < panelsSnapshot.Length; i++)
            {
                BotPanel bot = panelsSnapshot[i];

                if (bot == null)
                {
                    continue;
                }

                List<BotTabSimple> botTabSimples = GetTabsSimpleWithMySecurity(secName, server, bot);

                if (botTabSimples != null &&
                    botTabSimples.Count > 0)
                {
                    tabsWithMySecInAllBots.AddRange(botTabSimples);
                }
            }

            for (int i = 0; i < tabsWithMySecInAllBots.Count; i++)
            {
                if(tabsWithMySecInAllBots[i].PositionsOpenAll == null)
                {
                    continue;
                }

                List<Position> poses = new List<Position>();

                try
                {
                    poses.AddRange(tabsWithMySecInAllBots[i].PositionsOpenAll);
                }
                catch (Exception error) when (error is InvalidOperationException || error is ArgumentException)
                {
                    // Torn copy degrades to empty, same as PositionController.CreateOpenPositionsSnapshot
                    SendNewLogMessage("DeleteOpenPositionsWithSecurity open positions copy skipped. " + error.ToString(), LogMessageType.Error);
                    poses = new List<Position>();
                }

                for (int j = 0; poses != null && j < poses.Count; j++)
                {
                    if (poses[j] == null)
                    {
                        continue;
                    }

                    if (poses[j].SecurityName == secName)
                    {
                        tabsWithMySecInAllBots[i]._journal.DeletePosition(poses[j]);
                    }
                }
            }
        }

        private void ClosePositionOnBoardWithFakePoses(string secName, Market.Servers.IServer server, string fullName)
        {
            PositionOnBoard myPosOnBoards = null;

            // Called from a pool thread: Portfolios and PositionOnBoard are mutated by connector
            // threads without locks (Portfolio.SetNewPosition), so both lists are copied first.
            // A torn copy degrades to empty, same as 2220 / CreateOpenPositionsSnapshot
            List<Portfolio> portfolios = new List<Portfolio>();

            try
            {
                portfolios.AddRange(server.Portfolios);
            }
            catch (Exception error) when (error is InvalidOperationException || error is ArgumentException)
            {
                SendNewLogMessage("ClosePositionOnBoardWithFakePoses portfolios copy skipped. " + error.ToString(), LogMessageType.Error);
                portfolios = new List<Portfolio>();
            }

            for(int i = 0;i < portfolios.Count;i++)
            {
                Portfolio portf = portfolios[i];

                if (portf == null)
                {
                    continue;
                }

                List<PositionOnBoard> posesInPortfolio = portf.GetPositionOnBoard();

                // Portfolios without positions keep PositionOnBoard == null (the list is created
                // in SetNewPosition). This is the normal path, the gate must stay before the copy
                if(posesInPortfolio == null)
                {
                    continue;
                }

                List<PositionOnBoard> posesCopy = new List<PositionOnBoard>();

                try
                {
                    posesCopy.AddRange(posesInPortfolio);
                }
                catch (Exception error) when (error is InvalidOperationException || error is ArgumentException)
                {
                    SendNewLogMessage("ClosePositionOnBoardWithFakePoses positions copy skipped. " + error.ToString(), LogMessageType.Error);
                    posesCopy = new List<PositionOnBoard>();
                }

                for (int j = 0;j < posesCopy.Count;j++)
                {
                    if (posesCopy[j] == null)
                    {
                        continue;
                    }

                    if (posesCopy[j].SecurityNameCode == fullName)
                    {
                        myPosOnBoards = posesCopy[j];
                        break;
                    }
                }
            }

            if(myPosOnBoards == null)
            {
                return;
            }

            // ValueCurrent is mutated by connector threads: read it once so that (Volume, Side)
            // of the closing order are always taken from the same position state
            decimal valueSnapshot = myPosOnBoards.ValueCurrent;

            if(valueSnapshot == 0)
            {
                return;
            }

            Security sec = GetSecurityFromTabs(secName, server);

            if(sec == null)
            {
                sec = server.GetSecurityForName(secName, null);
            }

            if(sec == null)
            {
                return;
            }

            Order order = CreateOrderToClosePosition(secName, server, myPosOnBoards, sec, valueSnapshot);

            server.ExecuteOrder(order);
        }

        private Order CreateOrderToClosePosition(string secName, Market.Servers.IServer server, PositionOnBoard pos, Security sec, decimal valueSnapshot)
        {
            Order newOrder = new Order();

            newOrder.NumberUser = NumberGen.GetNumberOrder(_startProgram);
            newOrder.State = OrderStateType.Active;
            newOrder.Volume = Math.Abs(valueSnapshot);
            newOrder.Price = 0;
            newOrder.TimeCreate = server.ServerTime;
            newOrder.TypeOrder = OrderPriceType.Market;
            newOrder.SecurityNameCode = secName;
            newOrder.SecurityClassCode = sec.NameClass;
            newOrder.PortfolioNumber = pos.PortfolioName;
            newOrder.ServerType = server.ServerType;
            newOrder.PositionConditionType = OrderPositionConditionType.Close;

            if(valueSnapshot > 0)
            {
                newOrder.Side = Side.Sell;
            }
            else
            {
                newOrder.Side = Side.Buy;
            }

            return newOrder;
        }

        private List<BotTabSimple> GetTabsSimpleWithMySecurity(string secName, Market.Servers.IServer server, BotPanel bot)
        {
            List<BotTabSimple> botTabSimples = new List<BotTabSimple>();

            // TabsSimple/TabsScreener getters already return atomic snapshots under _botTabsLocker,
            // but each call is a NEW list: fetch each once, re-invoke on Count/[i]/Add is a refetch race
            List<BotTabSimple> tabs = bot.TabsSimple;

            if (tabs != null)
            {
                for (int i = 0; i < tabs.Count; i++)
                {
                    BotTabSimple tab = tabs[i];

                    if (tab == null)
                    {
                        continue;
                    }

                    // hoisted once: Connector is set to null by tab.Delete() from another thread
                    ConnectorCandles conn = tab.Connector;

                    if (conn == null)
                    {
                        continue;
                    }

                    if (conn.SecurityName == secName
                        && conn.ServerType == server.ServerType)
                    {
                        botTabSimples.Add(tab);
                    }
                }
            }

            List<BotTabScreener> screeners = bot.TabsScreener;

            if (screeners != null)
            {
                for (int j = 0; j < screeners.Count; j++)
                {
                    if (screeners[j] == null)
                    {
                        continue;
                    }

                    // .Tabs is a live field mutated under _tabsLocker; for external readers
                    // there is CopyTabsInto (2100 contract), take it instead of reading live
                    List<BotTabSimple> tabsInScreener = new List<BotTabSimple>();
                    screeners[j].CopyTabsInto(tabsInScreener);

                    for (int i = 0; i < tabsInScreener.Count; i++)
                    {
                        BotTabSimple tab = tabsInScreener[i];

                        if (tab == null)
                        {
                            continue;
                        }

                        // hoisted once: Connector is set to null by tab.Delete() from another thread
                        ConnectorCandles conn = tab.Connector;

                        if (conn == null)
                        {
                            continue;
                        }

                        if (conn.SecurityName == secName
                            && conn.ServerType == server.ServerType)
                        {
                            botTabSimples.Add(tab);
                        }
                    }
                }
            }

            return botTabSimples;
        }

        private Security GetSecurityFromTabs(string secName, Market.Servers.IServer server)
        {
            List<BotTabSimple> tabsWithMySecInAllBots = new List<BotTabSimple>();

            // Called from a pool thread: PanelsArray is mutated by the UI thread.
            // Take the atomic snapshot per the 2100 contract (GetPanelsArraySnapshot)
            BotPanel[] panelsSnapshot = GetPanelsArraySnapshot();

            for (int i = 0; i < panelsSnapshot.Length; i++)
            {
                BotPanel bot = panelsSnapshot[i];

                if (bot == null)
                {
                    continue;
                }

                List<BotTabSimple> botTabSimples = GetTabsSimpleWithMySecurity(secName, server, bot);

                if (botTabSimples != null &&
                    botTabSimples.Count > 0)
                {
                    tabsWithMySecInAllBots.AddRange(botTabSimples);
                }
            }

            if(tabsWithMySecInAllBots == null || tabsWithMySecInAllBots.Count == 0)
            {
                return null;
            }

            Security sec = null;

            if (tabsWithMySecInAllBots.Count > 0 && tabsWithMySecInAllBots[0] != null)
            {
                sec = tabsWithMySecInAllBots[0].Security;
            }


            return sec;
        }

        #endregion

        #region Memory cleaner

        private MemoryCleaner _memoryCleaner;

        #endregion

        #region Journal

        private JournalUi2 _journalUi2;

        private JournalUi _journalUi1;

        /// <summary>
        /// Show community journal
        /// </summary>
        /// <param name="journalVersion">journal version</param>
        /// <param name="top">top padding for window</param>
        /// <param name="left">left padding for the window</param>
        public void ShowCommunityJournal(int journalVersion, double top, double left)
        {
            try
            {
                if (PanelsArray == null ||
                PanelsArray.Count == 0)
                {
                    return;
                }

                if (_journalUi2 != null)
                {
                    if (_journalUi2.WindowState == System.Windows.WindowState.Minimized)
                    {
                        _journalUi2.WindowState = System.Windows.WindowState.Normal;
                    }

                    _journalUi2.Activate();

                    return;
                }

                if (_journalUi1 != null)
                {
                    if (_journalUi1.WindowState == System.Windows.WindowState.Minimized)
                    {
                        _journalUi1.WindowState = System.Windows.WindowState.Normal;
                    }

                    _journalUi1.Activate();

                    return;
                }

                List<BotPanelJournal> panelsJournal = new List<BotPanelJournal>();

                for (int i = 0; i < PanelsArray.Count; i++)
                {
                    List<Journal.Journal> journals = PanelsArray[i].GetJournals();

                    if (journals == null)
                    {
                        continue;
                    }

                    BotPanelJournal botPanel = new BotPanelJournal();
                    botPanel.BotName = PanelsArray[i].NameStrategyUniq;
                    botPanel.BotClass = PanelsArray[i].GetNameStrategyType();
                    botPanel._Tabs = new List<BotTabJournal>();

                    for (int i2 = 0; journals != null && i2 < journals.Count; i2++)
                    {
                        BotTabJournal botTabJournal = new BotTabJournal();
                        botTabJournal.TabNum = i2;
                        botTabJournal.Journal = journals[i2];
                        botPanel._Tabs.Add(botTabJournal);
                    }

                    panelsJournal.Add(botPanel);
                }

                if (journalVersion == 2)
                {
                    _journalUi2 = new JournalUi2(panelsJournal, _startProgram);
                    _journalUi2.LogMessageEvent += SendNewLogMessage;
                    _journalUi2.Closed += _journalUi_Closed;

                    if (top != 0 && left != 0)
                    {
                        _journalUi2.Top = top;
                        _journalUi2.Left = left;
                    }
                    else
                    {
                        _journalUi2.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                    }

                    _journalUi2.Show();
                }
                if (journalVersion == 1)
                {
                    _journalUi1 = new JournalUi(panelsJournal, _startProgram);
                    _journalUi1.LogMessageEvent += SendNewLogMessage;
                    _journalUi1.Closed += _journalUi_Closed;

                    if (top != 0 && left != 0)
                    {
                        _journalUi1.Top = top;
                        _journalUi1.Left = left;
                    }
                    else
                    {
                        _journalUi1.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                    }

                    _journalUi1.Show();
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Window close event handler
        /// </summary>
        private void _journalUi_Closed(object sender, EventArgs e)
        {
            if (_journalUi2 != null)
            {
                _journalUi2.LogMessageEvent -= SendNewLogMessage;
                _journalUi2.Closed -= _journalUi_Closed;
                _journalUi2.IsErase = true;
                _journalUi2 = null;
            }

            if (_journalUi1 != null)
            {
                _journalUi1.LogMessageEvent -= SendNewLogMessage;
                _journalUi1.Closed -= _journalUi_Closed;
                _journalUi1.IsErase = true;
                _journalUi1 = null;
            }

            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        #endregion

        #region Global positions

        private GlobalPositionViewer _globalPositionViewer;

        /// <summary>
        /// Create a global table with positions
        /// </summary>
        public void CreateGlobalPositionController(WindowsFormsHost hostActivePoses)
        {
            _globalPositionViewer = new GlobalPositionViewer(_startProgram);
            _globalPositionViewer.LogMessageEvent += SendNewLogMessage;
            _globalPositionViewer.UserSelectActionEvent += _globalController_UserSelectActionEvent;
            _globalPositionViewer.UserClickOnPositionShowBotInTableEvent += _globalPositionViewer_UserClickOnPositionShowBotInTableEvent;
            _globalPositionViewer.StartPaint(hostActivePoses, null);
            ReloadRiskJournals();
        }

        /// <summary>
        /// Create a global table with positions
        /// </summary>
        public void CreateGlobalPositionController(WindowsFormsHost hostActivePoses, WindowsFormsHost hostHistoricalPoses)
        {
            _globalPositionViewer = new GlobalPositionViewer(_startProgram);
            _globalPositionViewer.LogMessageEvent += SendNewLogMessage;
            _globalPositionViewer.UserSelectActionEvent += _globalController_UserSelectActionEvent;
            _globalPositionViewer.UserClickOnPositionShowBotInTableEvent += _globalPositionViewer_UserClickOnPositionShowBotInTableEvent;
            _globalPositionViewer.StartPaint(hostActivePoses, hostHistoricalPoses);
            ReloadRiskJournals();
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

        /// <summary>
        /// The user has selected a position
        /// </summary>
        /// <param name="pos">position</param>
        /// <param name="signal">Action signal</param>
        private void _globalController_UserSelectActionEvent(Position pos, SignalType signal)
        {
            for (int i = 0; i < PanelsArray.Count; i++)
            {
                PanelsArray[i].UserSetPositionAction(pos, signal);
            }
        }

        #endregion

        #region Control and drawing of BuyAtStop / SellAtStop positions

        private BuyAtStopPositionsViewer _buyAtStopPosViewer;

        /// <summary>
        /// Create view for BuyAtStop positions
        /// </summary>
        public void CreateBuyAtStopPosViewer(WindowsFormsHost hostActivePoses)
        {
            _buyAtStopPosViewer = new BuyAtStopPositionsViewer(hostActivePoses, _startProgram);
            _buyAtStopPosViewer.LogMessageEvent += SendNewLogMessage;
            _buyAtStopPosViewer.UserSelectActionEvent += _buyAtStopPosViewer_UserSelectActionEvent;
            _buyAtStopPosViewer.UserClickOnPositionShowBotInTableEvent += _globalPositionViewer_UserClickOnPositionShowBotInTableEvent;
            ReloadRiskJournals();
        }

        /// <summary>
        /// The user has selected an action on the BuyAtStop position view
        /// </summary>
        /// <param name="ordNum">order number</param>
        /// <param name="signal">Action signal</param>
        private void _buyAtStopPosViewer_UserSelectActionEvent(int ordNum, SignalType signal)
        {
            try
            {
                // snapshot: UI click here races screener-worker mutations of the tab lists
                BotPanel[] panels = GetPanelsArraySnapshot();

                List<BotTabSimple> allTabs = new List<BotTabSimple>();

                for (int i = 0; i < panels.Length; i++)
                {
                    List<BotTabSimple> simpleTabs = panels[i].TabsSimple;
                    allTabs.AddRange(simpleTabs);

                    List<BotTabScreener> screenerTabs = panels[i].TabsScreener;
                    for (int i2 = 0; i2 < screenerTabs.Count; i2++)
                    {
                        screenerTabs[i2].CopyTabsInto(allTabs);
                    }
                }

                for(int i = 0;i < allTabs.Count; i++)
                {
                    if(signal == SignalType.DeleteAllPoses)
                    {
                        allTabs[i].BuyAtStopCancel();
                        allTabs[i].SellAtStopCancel();
                    }
                    else
                    {
                       for(int i2 = 0;i2 < allTabs[i].PositionOpenerToStop.Count;i2++)
                        {
                           if(allTabs[i].PositionOpenerToStop[i2].Number == ordNum)
                            {
                                allTabs[i].PositionOpenerToStop.RemoveAt(i2);
                                allTabs[i].UpdateStopLimits();
                                return;
                            }
                        }
                    }
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        #endregion

        #region Log

        /// <summary>
        /// Log
        /// </summary>
        private Log _log;

        /// <summary>
        /// Send a new message 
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

        /// <summary>
        /// Outgoing message for log
        /// </summary>
        public event Action<string, LogMessageType> LogMessageEvent;

        #endregion

        #region Events from the test server

        /// <summary>
        /// Is rewind enabled in the tester
        /// </summary>
        private bool _fastRegimeOn;

        /// <summary>
        /// A signal came from the tester that the user wants to speed up the testing process
        /// </summary>
        void StrategyKeeper_TestingFastEvent()
        {
            try
            {
                if (_fastRegimeOn == false)
                {
                    StopPaint();
                }
                else
                {
                    StartPaint();
                    if(_activePanel != null)
                    {
                        _activePanel.MoveChartToTheRight();
                    }

                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// From the tester came the signal that everything should be cleaned
        /// </summary>
        void StrategyKeeper_TestingStartEvent()
        {
            try
            {
                if (_activePanel != null)
                {
                    _activePanel.StartPaint(_gridChart, _hostChart, _hostGlass, _hostOpenDeals, 
                        _hostCloseDeals, _hostBoxLog, _rectangleAroundChart, _hostAlerts, 
                        _tabBotTab, _textBoxLimitPrice, _gridChartControlPanel, null, 
                        _tabControlControl, _hostGrids);
                }

                ReloadRiskJournals();

                _fastRegimeOn = false;

                if (PanelsArray != null)
                {
                    for (int i = 0; i < PanelsArray.Count; i++)
                    {
                        PanelsArray[i].Clear();
                    }
                }
                if (PanelsArray != null)
                {
                    // servers are kept in creation order, TesterServer is not necessarily index 0 when a live server was created earlier
                    TesterServer testerServer = (TesterServer)ServerMaster.GetServers()?.Find(server => server.ServerType == ServerType.Tester);
                    if (testerServer == null)
                    {
                        SendNewLogMessage("Tester server not found. Securities are not synchronized.", LogMessageType.Error);
                    }
                    else
                    {
                        testerServer.SynchSecurities(PanelsArray.ToList());
                    }
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Testing aborted
        /// </summary>
        void StrategyKeeper_TestingEndEvent()
        {
            StartPaint();
        }

        #endregion

        #region Disable/Enable Interface

        /// <summary>
        /// Stop drawing the interface
        /// </summary>
        public void StopPaint()
        {
            try
            {
                if (_tabBotNames != null &&
                    !_tabBotNames.Dispatcher.CheckAccess())
                {
                    _tabBotNames.Dispatcher.Invoke(StrategyKeeper_TestingFastEvent);
                    return;
                }

                _fastRegimeOn = true;
                ServerMaster.StopPaint();

                if (_globalPositionViewer != null)
                {
                    _globalPositionViewer.StopPaint();
                }

                if(_buyAtStopPosViewer != null)
                {
                    _buyAtStopPosViewer.StopPaint();
                }

                if(_tabBotNames != null)
                {
                    _tabBotNames.IsEnabled = false;

                    if (_activePanel != null)
                    {
                        _activePanel.StopPaint();
                    }
                }
                
                _log.StopPaint();
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Enable interface drawing
        /// </summary>
        public void StartPaint()
        {
            try
            {
               if(_tabBotNames != null)
                {
                    if (!_tabBotNames.Dispatcher.CheckAccess())
                    {
                        _tabBotNames.Dispatcher.Invoke(StrategyKeeper_TestingEndEvent);
                        return;
                    }
                    _tabBotNames.IsEnabled = true;

                    if (_fastRegimeOn)
                    {
                        if (_activePanel != null)
                        {
                            _activePanel.StartPaint(_gridChart, _hostChart, _hostGlass, _hostOpenDeals, 
                                _hostCloseDeals, _hostBoxLog, _rectangleAroundChart, _hostAlerts, 
                                _tabBotTab, _textBoxLimitPrice, _gridChartControlPanel, null, 
                                _tabControlControl, _hostGrids);
                        }
                    }
                }

                if (_fastRegimeOn)
                {
                    if(_globalPositionViewer != null)
                    {
                        _globalPositionViewer.StartPaint(_hostOpenDeals, _hostCloseDeals);
                    }

                    if (_buyAtStopPosViewer != null)
                    {
                        _buyAtStopPosViewer.StartPaint();
                    }

                    _fastRegimeOn = false;
                    ServerMaster.StartPaint();
                    _log.StartPaint(_hostLogPrime);
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Screener Is Active
        /// </summary>
        private bool TabsScreenerIsActive(BotPanel panel)
        {
            // Each getter call returns a NEW snapshot: use one for null+Count (BUG-0359)
            List<BotTabScreener> screenerTabs = panel.TabsScreener;

            if (screenerTabs == null ||
                screenerTabs.Count == 0)
            {
                return false;
            }
            return true;
        }

        #endregion

        #region Storage Management

        /// <summary>
        /// Hard cap of the synchronous UI segment of a deletion, and of waiting for the heavy teardown
        /// </summary>
        private const int DeleteSegmentTimeoutSeconds = 30;

        /// <summary>
        /// Remove active bot
        /// </summary>
        public void DeleteRobotActive()
        {
            DeleteRobot(_activePanel);
        }

        /// <summary>
        /// Delete one robot from any thread. Inbound server feeds are detached first, the UI segment
        /// is dispatched with a timeout, then persistence and the heavy teardown follow.
        /// Returns false when deletion of this panel is already in progress, true otherwise
        /// </summary>
        public bool DeleteRobot(BotPanel panel)
        {
            try
            {
                if (PanelsArray == null ||
                    panel == null)
                {
                    return true;
                }

                if (TabsScreenerIsActive(panel))
                {
                    // One snapshot: re-invoking the getter on Count/[i] is a refetch race (BUG-0359)
                    List<BotTabScreener> screenerTabs = panel.TabsScreener;

                    for (int i = 0; i < screenerTabs.Count; i++)
                    {
                        if (screenerTabs[i].IsLoadTabs == true)
                        {
                            SendNewLogMessage(OsLocalization.Trader.Label183, LogMessageType.Error);
                            return true;
                        }
                    }
                }

                if (panel.TryBeginDelete() == false)
                {
                    return false;
                }

                panel.MarkDeleting();

                bool segmentCompleted = false;

                Action uiSegment = () =>
                {
                    // Active panel is read inside the segment so the answer matches the UI state at removal time
                    bool wasActive = panel == _activePanel;

                    panel.StopPaint();

                    panel.NewTabCreateEvent -= _bot_NewTabCreateEvent;

                    panel.DeleteUi();

                    BotPanel nextPanel = null;

                    lock (_panelsArrayLocker)
                    {
                        PanelsArray.Remove(panel);

                        if (_tabBotNames != null)
                        {
                            _tabBotNames.Items.Clear();

                            for (int i = 0; i < PanelsArray.Count; i++)
                            {
                                _tabBotNames.Items.Add(" " + PanelsArray[i].NameStrategyUniq + " ");
                            }
                        }

                        if (PanelsArray.Count != 0)
                        {
                            nextPanel = PanelsArray[0];
                        }
                    }

                    if (BotDeleteEvent != null)
                    {
                        BotDeleteEvent(panel);
                    }

                    if (wasActive)
                    {
                        _activePanel = null;

                        if (nextPanel != null)
                        {
                            ReloadActiveBot(nextPanel);
                        }
                    }

                    // Risk journals are rebuilt for every deletion, not only of the active robot
                    ReloadRiskJournals();

                    segmentCompleted = true;
                };

                Dispatcher uiDispatcher = Application.Current?.Dispatcher;

                if (uiDispatcher != null &&
                    uiDispatcher.CheckAccess() == false)
                {
                    // The timeout caps this wait only. It does not cancel the delegate already queued on the dispatcher
                    uiDispatcher.Invoke(uiSegment, TimeSpan.FromSeconds(DeleteSegmentTimeoutSeconds));
                }
                else
                {
                    uiSegment();
                }

                // A timed Invoke can return without running the delegate, so the flag is the only completion proof
                if (segmentCompleted == false)
                {
                    throw new TimeoutException("Robot delete UI segment timed out after " + DeleteSegmentTimeoutSeconds + " seconds. The robot may stay in the interface. Restart the process to recover.");
                }

                SendNewLogMessage(OsLocalization.Trader.Label5 + panel.NameStrategyUniq, LogMessageType.System);

                // The keeper file is rewritten only after the panel left PanelsArray
                Save();

                StartHeavyTeardown(panel);
            }
            catch (TimeoutException)
            {
                // The timeout answers an error. The queued segment can still complete later on the UI thread
                // The delete latch holds until restart. Recovery is a process restart
                throw;
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }

            return true;
        }

        /// <summary>
        /// Run the heavy teardown on its own thread and wait for it with a hard cap. A cap overrun
        /// only delays resource release, the robot is already removed from the interface
        /// </summary>
        private void StartHeavyTeardown(BotPanel panel)
        {
            System.Threading.Thread teardownThread = new System.Threading.Thread(() =>
            {
                try
                {
                    panel.TeardownHeavy();
                }
                catch (Exception error)
                {
                    SendNewLogMessage(error.ToString(), LogMessageType.Error);
                }
            });

            teardownThread.IsBackground = true;
            teardownThread.Name = "BotTeardown-" + panel.NameStrategyUniq;
            teardownThread.Start();

            if (teardownThread.Join(TimeSpan.FromSeconds(DeleteSegmentTimeoutSeconds)) == false)
            {
                SendNewLogMessage("Heavy teardown of robot " + panel.NameStrategyUniq +
                    " is still running after " + DeleteSegmentTimeoutSeconds + " s. It will finish on its own thread.",
                    LogMessageType.System);
            }
        }

        /// <summary>
        /// Delete robot by index
        /// </summary>
        public void DeleteRobotByNum(int index)
        {
            try
            {
                BotPanel botToDel = PanelsArray[index];
                DeleteRobot(botToDel);
            }
            catch (TimeoutException)
            {
                throw;
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        public bool DeleteRobotByInstance(BotPanel bot)
        {
            try
            {
                if (PanelsArray == null)
                {
                    return true;
                }

                BotPanel target = null;

                lock (_panelsArrayLocker)
                {
                    for (int i = 0; i < PanelsArray.Count; i++)
                    {
                        if (PanelsArray[i].NameStrategyUniq == bot.NameStrategyUniq)
                        {
                            target = PanelsArray[i];
                            break;
                        }
                    }
                }

                // Deleting does not require the robot to be the active one
                return DeleteRobot(target);
            }
            catch (TimeoutException)
            {
                throw;
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }

            return true;
        }

        /// <summary>
        /// Create bot
        /// </summary>
        public void CreateNewBot()
        {
            try
            {
                BotCreateUi2 ui = new BotCreateUi2(BotFactory.GetIncludeNamesStrategy(),
                    BotFactory.GetScriptsNamesStrategy(), _startProgram, BotNames);

                ui.ShowDialog();

                if (ui.IsAccepted == false)
                {
                    return;
                }

                if(string.IsNullOrEmpty(ui.NameStrategy))
                {
                    CustomMessageBoxUi box = new CustomMessageBoxUi(OsLocalization.Trader.Label304);
                    box.ShowDialog();
                    return;
                }

                BotPanel newRobot = BotFactory.GetStrategyForName(ui.NameStrategy, ui.NameBot, _startProgram, ui.IsScript);

                if(newRobot == null)
                {
                    return;
                }

                lock (_panelsArrayLocker)
                {
                    if (PanelsArray == null)
                    {
                        PanelsArray = new List<BotPanel>();
                    }
                    PanelsArray.Add(newRobot);
                }

                if(BotCreateEvent != null)
                {
                    BotCreateEvent(newRobot);
                }

                newRobot.NewTabCreateEvent += _bot_NewTabCreateEvent;

                SendNewLogMessage(OsLocalization.Trader.Label9 + newRobot.NameStrategyUniq, LogMessageType.System);

                ReloadActiveBot(newRobot);
                Save();

                ReloadRiskJournals();
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Create bot
        /// </summary>
        public void CreateNewBot(BotPanel newRobot)
        {
            try
            {
                if (newRobot == null)
                {
                    return;
                }

                lock (_panelsArrayLocker)
                {
                    if (PanelsArray == null)
                    {
                        PanelsArray = new List<BotPanel>();
                    }
                    PanelsArray.Add(newRobot);
                }

                if (BotCreateEvent != null)
                {
                    BotCreateEvent(newRobot);
                }

                newRobot.NewTabCreateEvent += _bot_NewTabCreateEvent;

                SendNewLogMessage(OsLocalization.Trader.Label9 + newRobot.NameStrategyUniq, LogMessageType.System);

                ReloadActiveBot(newRobot);
                Save();

                ReloadRiskJournals();
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private List<string> BotNames
        {
            get
            {
                List<string> result = new List<string>();

                if (File.Exists(EnginePaths.Get(@"SettingsRealKeeper.txt")))
                {
                    using (StreamReader reader = new StreamReader(EnginePaths.Get(@"SettingsRealKeeper.txt")))
                    {
                        while (!reader.EndOfStream)
                        {
                            string[] str = reader.ReadLine().Split('@');

                            string name = str[0];

                            result.Add(name);
                        }
                    }
                }

                if (File.Exists(EnginePaths.Get(@"SettingsTesterKeeper.txt")))
                {
                    using (StreamReader reader = new StreamReader(EnginePaths.Get(@"SettingsTesterKeeper.txt")))
                    {
                        while (!reader.EndOfStream)
                        {
                            string[] str = reader.ReadLine().Split('@');

                            string name = str[0];

                            result.Add(name);
                        }
                    }
                }
                return result;
            }
        }

        /// <summary>
        /// Reload active robot
        /// </summary>
        public void HotUpdateActiveBot()
        {
            SendNewLogMessage(OsLocalization.Trader.Label161, LogMessageType.System);
            
            HotUpdateResult<BotPanel> result = HotUpdateManager.Instance.Update(_activePanel);
            if (HotUpdateResultStatus.Success == result.Status)
            {
                ReloadActiveBot(result.UpdatedObject);
                Save();
                ReloadRiskJournals();
                SendNewLogMessage(OsLocalization.Trader.Label162, LogMessageType.System);
            }
            else
            {
                SendNewLogMessage(OsLocalization.Trader.Label163 + $". {result.ErrorMessage}.", LogMessageType.System);
            }
        }

        #endregion

        #region Robot control

        /// <summary>
        /// Show the position tracking settings for the robot
        /// </summary>
        public void BotManualSettingsDialog()
        {
            try
            {
                if (_activePanel == null)
                {
                    MessageBox.Show(OsLocalization.Trader.Label10);
                    return;
                }

                if (_activePanel.ActiveTab != null &&
                    _activePanel.ActiveTab.GetType().Name == "BotTabSimple")
                {
                    ((BotTabSimple)_activePanel.ActiveTab).ShowManualControlDialog();
                }
                else
                {
                    MessageBox.Show(OsLocalization.Trader.Label11);
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Show individual robot settings
        /// </summary>
        public void BotIndividualSettings()
        {
            try
            {
                if (_activePanel == null)
                {
                    MessageBox.Show(OsLocalization.Trader.Label10);
                    return;
                }
                _activePanel.ShowIndividualSettingsDialog();
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Show the tool connection settings for the robot
        /// </summary>
        public void BotTabConnectorDialog()
        {
            try
            {
                if (_activePanel == null)
                {
                    MessageBox.Show(OsLocalization.Trader.Label10);
                    return;
                }
                if (_activePanel.ActiveTab != null &&
                    _activePanel.ActiveTab.GetType().Name == "BotTabSimple")
                {
                    ((BotTabSimple)_activePanel.ActiveTab).ShowConnectorDialog();
                }
                else if (_activePanel.ActiveTab != null &&
                    _activePanel.ActiveTab.GetType().Name == "BotTabIndex")
                {
                    ((BotTabIndex)_activePanel.ActiveTab).ShowDialog();
                }
                else if (_activePanel.ActiveTab != null &&
                         _activePanel.ActiveTab.GetType().Name == "BotTabCluster")
                {
                    ((BotTabCluster)_activePanel.ActiveTab).ShowDialog();
                }
                else if (_activePanel.ActiveTab != null &&
                         _activePanel.ActiveTab.GetType().Name == "BotTabScreener")
                {
                    ((BotTabScreener)_activePanel.ActiveTab).ShowDialog();
                }
                else if (_activePanel.ActiveTab != null &&
                         _activePanel.ActiveTab.GetType().Name == "BotTabNews")
                {
                    ((BotTabNews)_activePanel.ActiveTab).ShowDialog();
                }
                else if (_activePanel.ActiveTab != null &&
                      _activePanel.ActiveTab.GetType().Name == "BotTabOptions")
                {
                    ((BotTabOptions)_activePanel.ActiveTab).ShowDialog();
                }
                else
                {
                    MessageBox.Show(OsLocalization.Trader.Label11);
                }

                ReloadRiskJournals();
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Show the risk manager settings for the robot
        /// </summary>
        public void BotShowRiskManager()
        {
            try
            {
                if (_activePanel == null)
                {
                    MessageBox.Show(OsLocalization.Trader.Label10);
                    return;
                }
                _activePanel.ShowPanelRiskManagerDialog();
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Show the settings window for the robot
        /// </summary>
        public void BotShowParametersDialog()
        {
            try
            {
                if (_activePanel == null)
                {
                    MessageBox.Show(OsLocalization.Trader.Label10);
                    return;
                }
                _activePanel.ShowParameterDialog();
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Buy on the market, for active bot
        /// </summary>
        /// <param name="volume">volume</param>
        public void BotBuyMarket(decimal volume)
        {
            try
            {
                if (IsActive())
                {
                    if (_activePanel.ActiveTab.GetType().Name == "BotTabSimple")
                    {
                        BotTabSimple tab = (BotTabSimple)_activePanel.ActiveTab;
                        tab.BuyAtMarket(volume);
                    }
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Sell on the market, for active bot
        /// </summary>
        /// <param name="volume">volume</param>
        public void BotSellMarket(decimal volume)
        {
            try
            {
                if (IsActive())
                {
                    if (_activePanel.ActiveTab.GetType().Name == "BotTabSimple")
                    {
                        BotTabSimple tab = (BotTabSimple)_activePanel.ActiveTab;
                        tab.SellAtMarket(volume);
                    }
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Buy limit for active bot
        /// </summary>
        /// <param name="volume">volume</param>
        /// <param name="price">price</param>
        public void BotBuyLimit(decimal volume, decimal price)
        {
            try
            {
                if (IsActive())
                {
                    if (_activePanel.ActiveTab.GetType().Name == "BotTabSimple")
                    {
                        BotTabSimple tab = (BotTabSimple)_activePanel.ActiveTab;
                        tab.BuyAtLimit(volume, price);
                    }
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Sell limit for active bot
        /// </summary>
        /// <param name="volume">volume</param>
        /// <param name="price">price</param>
        public void BotSellLimit(decimal volume, decimal price)
        {
            try
            {
                if (IsActive())
                {
                    if (_activePanel.ActiveTab.GetType().Name == "BotTabSimple")
                    {
                        BotTabSimple tab = (BotTabSimple)_activePanel.ActiveTab;
                        tab.SellAtLimit(volume, price);
                    }
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Withdraw all active orders
        /// </summary>
        public void CancelLimits()
        {
            try
            {
                if (IsActive())
                {
                    if (_activePanel.ActiveTab.GetType().Name == "BotTabSimple")
                    {
                        BotTabSimple tab = (BotTabSimple)_activePanel.ActiveTab;
                        tab.CloseAllOrderInSystem();
                    }
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        /// <summary>
        /// Is there an actin bot now
        /// </summary>
        private bool IsActive()
        {
            if (_activePanel == null)
            {
                MessageBox.Show(OsLocalization.Trader.Label10);
                return false;
            }
            return true;
        }

        /// <summary>
        /// get panel(bot) by bot name
        /// </summary>
        /// <param name="botName">bot name</param>
        private BotPanel GetBotByName(string botName)
        {
            try
            {
                if (PanelsArray != null)
                {
                    for (int i = 0; i < PanelsArray.Count; i++)
                    {
                        if (PanelsArray[i].NameStrategyUniq.Replace(" ", "") == botName.Replace(" ", ""))
                        {
                            return PanelsArray[i];
                        }
                    }
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }

            return null;
        }

        #endregion

        #region Lightweight interface

        /// <summary>
        /// Event: Bot created
        /// </summary>
        public event Action<BotPanel> BotCreateEvent;

        /// <summary>
        /// Event: Bot removed
        /// </summary>
        public event Action<BotPanel> BotDeleteEvent;

        #endregion
    }
}
