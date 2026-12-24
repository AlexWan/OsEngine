/*
*Your rights to use the code are governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
*Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Media;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Forms.Integration;
using OsEngine.Entity;
using OsEngine.Language;
using OsEngine.Market;
using OsEngine.Market.AutoFollow;
using OsEngine.Market.Servers;
using OsEngine.Market.Servers.Optimizer;
using OsEngine.OsConverter;
using OsEngine.OsData;
using OsEngine.OsOptimizer;
using OsEngine.OsTrader;
using OsEngine.OsTrader.Panels;
using OsEngine.OsTrader.Panels.Tab;
using OsEngine.PrimeSettings;

namespace OsEngine.Logging
{
    /// <summary>
    /// class for logging messages of program
    /// класс для логирования сообщений программы
    /// </summary>
    public class Log
    {
        // static part with thread work saving logs
        // статическая часть с работой потока сохраняющего логи

        /// <summary>
        /// thread
        /// поток 
        /// </summary>
        private static Task _watcher;

        /// <summary>
        /// logs that need to be serviced
        /// логи которые нужно обслуживать
        /// </summary>
        public static readonly List<Log> LogsToCheck = new List<Log>();

        private static object _activatorLocker = new object();

        /// <summary>
        /// activate thread for saving
        /// активировать поток для сохранения
        /// </summary>
        public static void Activate()
        {
            lock (_activatorLocker)
            {
                if (_watcher != null)
                {
                    return;
                }

                _watcher = new Task(WatcherHome);
                _watcher.Start();
            }
        }

        /// <summary>
        /// work place of thread that save logs
        /// место работы потока который сохраняет логи
        /// </summary>
        public static async void WatcherHome()
        {
            while (true)
            {
                try
                {
                    await Task.Delay(2000);

                    // снимок под LogLocker: обход без гонки с Add/Delete; save/paint вне лока, чтобы не держать LogLocker на file I/O
                    Log[] logs = null;
                    lock (LogLocker)
                    {
                        logs = LogsToCheck.ToArray();
                    }

                    for (int i = 0; i < logs.Length; i++)
                    {
                        Log log = logs[i];
                        if (log == null)
                        {
                            continue;
                        }

                        log.TrySaveLog();
                        log.TryPaintLog();
                    }

                    if (!MainWindow.ProccesIsWorked)
                    {
                        return;
                    }
                }
                catch (Exception error)
                {
                    System.Diagnostics.Debug.WriteLine("Log watcher error: " + error.ToString());
                }
            }
        }

        // object of log
        // объект лога

        private static readonly object _starterLocker = new object();  // bug-0654: static field guards static state, monitor must be process-wide

        /// <summary>
        /// constructor
        /// конструктор
        /// </summary>
        /// <param name="uniqName">log object name / имя объекта которому принадлежит лог</param>
        /// <param name="startProgram">program createing class / программа создавшая класс</param>
        public Log(string uniqName, StartProgram startProgram)
        {
            _uniqName = uniqName;
            _startProgram = startProgram;
            _currentCulture = OsLocalization.CurCulture;

            if (_startProgram != StartProgram.IsOsOptimizer)
            {
                LoadMessageTypeFilter();

                lock (_starterLocker)
                {
                    if (_watcher == null)
                    {
                        CreateErrorLogGreed();
                        Activate();
                    }
                }

                CreateGrid();
                AddToLogsToCheck(this);
            }

            if (_startProgram == StartProgram.IsOsTrader
                || _startProgram == StartProgram.IsMainWindow)
            {
                _messageSender = new MessageSender(uniqName, _startProgram);
                TryLoadLog();
            }
        }

        private void CreateGrid()
        {
            _grid = DataGridFactory.GetDataGridView(DataGridViewSelectionMode.FullRowSelect, DataGridViewAutoSizeRowsMode.AllCells);
            _grid.ScrollBars = ScrollBars.Vertical;
            DataGridViewTextBoxCell cell0 = new DataGridViewTextBoxCell();
            cell0.Style = _grid.DefaultCellStyle;

            DataGridViewColumn column0 = new DataGridViewColumn();
            column0.CellTemplate = cell0;
            column0.HeaderText = OsLocalization.Logging.Column1;
            column0.ReadOnly = true;
            column0.Width = 200;

            _grid.Columns.Add(column0);

            DataGridViewColumn column1 = new DataGridViewColumn();
            column1.CellTemplate = cell0;
            column1.HeaderText = OsLocalization.Logging.Column2;
            column1.ReadOnly = true;
            column1.Width = 100;

            _grid.Columns.Add(column1);

            DataGridViewColumn column = new DataGridViewColumn();
            column.CellTemplate = cell0;
            column.HeaderText = OsLocalization.Logging.Column3;
            column.ReadOnly = true;
            column.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            _grid.Columns.Add(column);

            _grid.Rows.Add(null, null);
            _grid.DoubleClick += _grid_DoubleClick;
            _grid.Click += _grid_Click;
            _grid.DataError += _grid_DataError;

            Themes.ThemeManager.ThemeChangedEvent += Log_ThemeChangedEvent;
        }

        private void Log_ThemeChangedEvent()
        {
            try
            {
                if (_grid == null)
                {
                    return;
                }

                WindowsFormsHost host = _host;
                if (host != null)
                {
                    // BUG-0282: Control.InvokeRequired лжёт на grid с несозданным handle (скрытая вкладка) —
                    // маршалинг через Dispatcher WPF-хоста, как в StartPaint
                    System.Windows.Threading.Dispatcher dispatcher = host.Dispatcher;
                    if (dispatcher != null
                        && !dispatcher.CheckAccess())
                    {
                        dispatcher.Invoke(new Action(Log_ThemeChangedEvent));
                        return;
                    }
                }
                else if (_grid.InvokeRequired)
                {
                    _grid.Invoke(new Action(Log_ThemeChangedEvent));
                    return;
                }

                DataGridFactory.ApplyTheme(_grid);

                // строки, созданные до смены темы (в т.ч. пустая заглушка),
                // могут держать старый стиль на уровне ячеек (клон из шаблона) —
                // в Log кастомных цветов нет, перекрашиваем принудительно
                for (int i = 0; i < _grid.Rows.Count; i++)
                {
                    _grid.Rows[i].DefaultCellStyle = _grid.DefaultCellStyle;

                    for (int y = 0; y < _grid.Rows[i].Cells.Count; y++)
                    {
                        _grid.Rows[i].Cells[y].Style = _grid.DefaultCellStyle;
                    }
                }
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage(error.ToString(), Logging.LogMessageType.Error);
            }
        }

        private void _grid_DataError(object sender, DataGridViewDataErrorEventArgs e)
        {
            ServerMaster.SendNewLogMessage(e.ToString(), Logging.LogMessageType.Error);
        }

        private void _grid_Click(object sender, EventArgs e)
        {
            try
            {
                System.Windows.Forms.MouseEventArgs mouse = (System.Windows.Forms.MouseEventArgs)e;

                if (mouse.Button != MouseButtons.Right)
                {
                    if (_grid.ContextMenuStrip != null)
                    {
                        _grid.ContextMenuStrip = null;
                    }
                    return;
                }

                int mouseXPos = mouse.X;
                int mouseYPos = mouse.Y;

                List<ToolStripMenuItem> items = new List<ToolStripMenuItem>();

                items.Add(new ToolStripMenuItem(OsLocalization.Logging.Label27));
                items[^1].Click += Log_MessageServer_Click;

                items.Add(new ToolStripMenuItem(OsLocalization.Logging.Label28));
                items[^1].Click += Log_ShowFile_Click;

                items.Add(new ToolStripMenuItem(OsLocalization.Logging.Label29));
                items[^1].Click += Log_ShowErrorLog_Click;

                items.Add(new ToolStripMenuItem(OsLocalization.Logging.Label31));
                items[^1].Click += Log_ClearOldMessages_Click;

                // Подменю фильтра: чекбокс на каждый тип LogMessageType, флаг означает «виден».
                // Пункты называют типы как в колонке «Тип» сетки — там печатается значение enum как есть.
                ToolStripMenuItem filterItem = new ToolStripMenuItem(OsLocalization.Logging.Label36);

                foreach (LogMessageType type in Enum.GetValues(typeof(LogMessageType)))
                {
                    ToolStripMenuItem typeItem = new ToolStripMenuItem(type.ToString());
                    typeItem.Tag = type;
                    typeItem.Checked = IsMessageTypeVisible(type);

                    if (type == LogMessageType.Trade)
                    {
                        // Скрытие Trade убирает и штатные уведомления движка об исполнении сделок
                        typeItem.ToolTipText = OsLocalization.Logging.Label37;
                    }

                    typeItem.Click += Log_FilterType_Click;
                    filterItem.DropDownItems.Add(typeItem);
                }

                items.Add(filterItem);

                ContextMenuStrip menu = new ContextMenuStrip(); 
                menu.Items.AddRange(items.ToArray());

                _grid.ContextMenuStrip = menu;
                _grid.ContextMenuStrip.Show(_grid, new System.Drawing.Point(mouseXPos, mouseYPos));
            }
            catch (Exception ex)
            {
                System.Windows.Forms.MessageBox.Show(ex.ToString());
            }
        }

        private void Log_ShowErrorLog_Click(object sender, EventArgs e)
        {
            try
            {
                Log.ShowErrorLogUi();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.ToString());
            }
        }

        private void Log_ShowFile_Click(object sender, EventArgs e)
        {
            try
            {
                string date = DateTime.Now.Year + "_" + DateTime.Now.Month + "_" + DateTime.Now.Day;
                string path = Application.ExecutablePath.Replace("OsEngine.exe", "")
                               + @"Engine\Log\" + _uniqName + @"Log_" + date + ".txt";

                if (File.Exists(path) == false)
                {
                    return;
                }

                string argument = "/select, \"" + path + "\"";
                System.Diagnostics.Process.Start("explorer.exe", argument);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.ToString());
            }
        }

        private void Log_MessageServer_Click(object sender, EventArgs e)
        {
            try
            {
                if (_messageSender != null)
                {
                    _messageSender.ShowDialog();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.ToString());
            }
        }

        private void Log_ClearOldMessages_Click(object sender, EventArgs e)
        {
            try
            {
                AcceptDialogUi ui = new AcceptDialogUi(OsLocalization.Market.Label314);

                ui.ShowDialog();

                if (ui.UserAcceptAction == false)
                {
                    return;
                }

                this.Clear();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.ToString());
            }
        }

        /// <summary>
        /// delete the object and clear all files associated with it
        /// удалить объект и очистить все файлы связанные с ним
        /// </summary>
        public void Delete()
        {
            _isDelete = true;

            if (_startProgram != StartProgram.IsOsOptimizer)
            {
                DeleteFromLogsToCheck(this);

                string date = DateTime.Now.Year + "_" + DateTime.Now.Month + "_" + DateTime.Now.Day;

                if (File.Exists(@"Engine\Log\" + _uniqName + @"Log_" + date + ".txt"))
                {
                    File.Delete(@"Engine\Log\" + _uniqName + @"Log_" + date + ".txt");
                }
            }

            if (_grid != null)
            {
                Themes.ThemeManager.ThemeChangedEvent -= Log_ThemeChangedEvent;

                _grid.DoubleClick -= _grid_DoubleClick;
                _grid.DataError -= _grid_DataError;
                _grid.Rows.Clear();
                _grid.Columns.Clear();
                DataGridFactory.ClearLinks(_grid);
                _grid = null;
            }

            while (_messagesToSaveInFile.IsEmpty == false)
            {
                LogMessage s;
                _messagesToSaveInFile.TryDequeue(out s);
            }

            while (_incomingMessages.IsEmpty == false)
            {
                LogMessage s;
                _incomingMessages.TryDequeue(out s);
            }

            ClearRecentMessagesRing();

            ServerMaster.LogMessageEvent -= ProcessMessage;

            for (int i = 0; i < _candleConverters.Count; i++)
            {
                _candleConverters[i].LogMessageEvent -= ProcessMessage;
            }

            for (int i = 0; i < _logItems.Count; i++)
            {
                _logItems[i].LogMessageEvent -= ProcessMessage;
            }

            for (int i = 0; i < _osConverterMasters.Count; i++)
            {
                _osConverterMasters[i].LogMessageEvent -= ProcessMessage;
            }

            for (int i = 0; i < _osTraderMasters.Count; i++)
            {
                _osTraderMasters[i].LogMessageEvent -= ProcessMessage;
            }

            for (int i = 0; i < _botPanels.Count; i++)
            {
                _botPanels[i].LogMessageEvent -= ProcessMessage;
            }

            for (int i = 0; i < _optimizerDataStorages.Count; i++)
            {
                _optimizerDataStorages[i].LogMessageEvent -= ProcessMessage;
            }

            for (int i = 0; i < _osDataMasters.Count; i++)
            {
                _osDataMasters[i].NewLogMessageEvent -= ProcessMessage;
            }

            for (int i = 0; i < _optimizers.Count; i++)
            {
                _optimizers[i].LogMessageEvent -= ProcessMessage;
            }

            for (int i = 0; i < _copyMasters.Count; i++)
            {
                _copyMasters[i].LogMessageEvent -= ProcessMessage;
            }

            for (int i = 0; i < _copyTraders.Count; i++)
            {
                _copyTraders[i].LogMessageEvent -= ProcessMessage;
            }

            for (int i = 0; i < _serversToListen.Count; i++)
            {
                _serversToListen[i].LogMessageEvent -= ProcessMessage;
            }

            _logItems.Clear();
            _copyTraders.Clear();
            _copyMasters.Clear();
            _candleConverters.Clear();
            _osConverterMasters.Clear();
            _osTraderMasters.Clear();
            _botPanels.Clear();
            _optimizerDataStorages.Clear();
            _osDataMasters.Clear();
            _optimizers.Clear();
            _serversToListen.Clear();

            _logItems = null;
            _candleConverters = null;
            _osConverterMasters = null;
            _osTraderMasters = null;
            _botPanels = null;
            _optimizerDataStorages = null;
            _osDataMasters = null;
            _optimizers = null;
            _serversToListen = null;
        }

        private static readonly object LogLocker = new object();

        private static void AddToLogsToCheck(Log log)
        {
            lock (LogLocker)
            {
                LogsToCheck.Add(log);
            }
        }

        private static void DeleteFromLogsToCheck(Log log)
        {
            lock (LogLocker)
            {
                for (int i = 0; i < LogsToCheck.Count; i++)
                {
                    if (log._uniqName.Equals(LogsToCheck[i]?._uniqName))
                    {
                        LogsToCheck.RemoveAt(i);
                        break;
                    }
                }
            }
        }

        /// <summary>
        /// clear the object
        /// очистить объект от данных и сообщений
        /// </summary>
        public void Clear()
        {
            WindowsFormsHost host = _host;
            if (host != null)
            {
                // BUG-0282: InvokeRequired лжёт на grid с несозданным handle — маршалинг через Dispatcher хоста
                System.Windows.Threading.Dispatcher dispatcher = host.Dispatcher;
                if (dispatcher != null
                    && !dispatcher.CheckAccess())
                {
                    dispatcher.Invoke(new Action(Clear));
                    return;
                }
            }
            else if (_grid != null
                && _grid.InvokeRequired)
            {
                _grid.Invoke(new Action(Clear));
                return;
            }

            try
            {
                if (_grid != null)
                {
                    _grid.Rows.Clear();
                }

                while (_messagesToSaveInFile.IsEmpty == false)
                {
                    LogMessage s;
                    _messagesToSaveInFile.TryDequeue(out s);
                }

                while (_incomingMessages.IsEmpty == false)
                {
                    LogMessage s;
                    _incomingMessages.TryDequeue(out s);
                }

                ClearRecentMessagesRing();
            }
            catch (Exception error)
            {
                System.Diagnostics.Debug.WriteLine("Log Clear error: " + error.ToString());
            }
        }

        /// <summary>
        /// shows whether the object is destroyed
        /// уничтожен ли объект
        /// </summary>
        private bool _isDelete;

        /// <summary>
        /// name
        /// имя
        /// </summary>
        private string _uniqName;

        private StartProgram _startProgram;

        private CultureInfo _currentCulture;

        List<ILogItem> _logItems = new List<ILogItem>();
        List<CandleConverter> _candleConverters = new List<CandleConverter>();
        List<OsConverterMaster> _osConverterMasters = new List<OsConverterMaster>();
        List<OsTraderMaster> _osTraderMasters = new List<OsTraderMaster>();
        List<BotPanel> _botPanels = new List<BotPanel>();
        List<OptimizerDataStorage> _optimizerDataStorages = new List<OptimizerDataStorage>();
        List<OsDataMasterPainter> _osDataMasters = new List<OsDataMasterPainter>();
        List<OptimizerMaster> _optimizers = new List<OptimizerMaster>();
        List<IServer> _serversToListen = new List<IServer>();
        List<PolygonToTrade> _polygonsToTrade = new List<PolygonToTrade>();
        List<CopyMaster> _copyMasters = new List<CopyMaster>();
        List<PortfolioToCopy> _copyTraders = new List<PortfolioToCopy>();

        public void Listen(ILogItem item)
        {
            item.LogMessageEvent += ProcessMessage;
            _logItems.Add(item);
        }

        /// <summary>
        /// start listening to the server
        /// начать прослушку сервера
        /// </summary>
        /// <param name="server">сервер</param>
        public void Listen(IServer server)
        {
            server.LogMessageEvent += ProcessMessage;
            _serversToListen.Add(server);
        }

        public void Listen(CopyMaster copyMaster)
        {
            copyMaster.LogMessageEvent += ProcessMessage;
            _copyMasters.Add(copyMaster);
        }

        public void Listen(PortfolioToCopy copyTrader)
        {
            copyTrader.LogMessageEvent += ProcessMessage;
            _copyTraders.Add(copyTrader);
        }

        /// <summary>
        /// start listening to the Optimizer
        /// начать прослушку оптимизатора
        /// </summary>
        /// <param name="optimizer">оптимизатор</param>
        public void Listen(OptimizerMaster optimizer)
        {
            optimizer.LogMessageEvent += ProcessMessage;
            _optimizers.Add(optimizer);
        }

        /// <summary>
        /// start listening to the OsData
        /// начать прослушку OsData
        /// </summary>
        /// <param name="master"></param>
        public void Listen(OsDataMasterPainter master)
        {
            master.NewLogMessageEvent += ProcessMessage;
            _osDataMasters.Add(master);
        }

        /// <summary>
        /// start listening to the Optimizer storage
        /// начать прослушку хранилища оптимизатора
        /// </summary>
        public void Listen(OptimizerDataStorage storage)
        {
            storage.LogMessageEvent += ProcessMessage;
            _optimizerDataStorages.Add(storage);
        }

        /// <summary>
        /// start listening to the bot panel
        /// начать прослушку панели робота
        /// </summary>
        public void Listen(BotPanel panel)
        {
            panel.LogMessageEvent += ProcessMessage;
            _botPanels.Add(panel);
        }

        /// <summary>
        /// start listening to the bot storage
        /// начать прослушку хранилища роботов
        /// </summary>
        public void Listen(OsTraderMaster master)
        {
            master.LogMessageEvent += ProcessMessage;
            _osTraderMasters.Add(master);
        }

        /// <summary>
        /// start listening to the bot storage
        /// начать прослушку хранилища роботов
        /// </summary>
        public void Listen(OsConverterMaster master)
        {
            master.LogMessageEvent += ProcessMessage;
            _osConverterMasters.Add(master);
        }

        public void Listen(CandleConverter master)
        {
            master.LogMessageEvent += ProcessMessage;
            _candleConverters.Add(master);
        }

        public void Listen(PolygonToTrade master)
        {
            master.LogMessageEvent += ProcessMessage;
            _polygonsToTrade.Add(master);
        }

        bool _listenServerMasterAlreadyOn;

        /// <summary>
        /// start listening to the router
        /// начать прослушку роутера
        /// </summary>
        public void ListenServerMaster()
        {
            if (_listenServerMasterAlreadyOn == true)
            {
                return;
            }
            ServerMaster.LogMessageEvent += ProcessMessage;
            _listenServerMasterAlreadyOn = true;
        }

        /// <summary>
        /// table with records
        /// таблица с записями
        /// </summary>
        private DataGridView _grid;

        /// <summary>
        /// host to get log table
        /// хост для отрисовки таблицы лога
        /// </summary>
        private WindowsFormsHost _host;

        private ConcurrentQueue<LogMessage> _incomingMessages = new ConcurrentQueue<LogMessage>();

        // Максимум непоказанных сообщений, накапливаемых в UI-очереди до привязки вкладки.
        private const int BacklogMessagesCount = 20000;

        /// <summary>
        /// ring of last Error messages, read-only by contract: write only through the Log.ProcessMessage Error path,
        /// read via GetLastErrorMessagesSnapshot(). Direct enumeration is not thread-safe, direct assignment (e.g. null) breaks the snapshot with NRE
        /// кольцо последних Error-сообщений, только для чтения по контракту: писать только через Error-путь Log.ProcessMessage,
        /// читать через GetLastErrorMessagesSnapshot(). Прямое перечисление не потокобезопасно, прямое присваивание (например null) ломает snapshot (NRE)
        /// </summary>
        public List<LogMessage> LastErrorMessages = new List<LogMessage>();

        /// <summary>
        /// guard for LastErrorMessages ring: ProcessMessage writes it on the publishing thread
        /// защита кольца LastErrorMessages: ProcessMessage пишет его на потоке издателя
        /// </summary>
        private readonly object _lastErrorMessagesLock = new object();

        private const int RecentMessagesCapacity = 1000;
        private readonly Queue<LogMessage> _recentMessages = new Queue<LogMessage>();
        private readonly object _recentMessagesLock = new object();

        private void AddToRecentMessagesRing(LogMessage messageLog)
        {
            if (messageLog == null || string.IsNullOrWhiteSpace(messageLog.Message))
            {
                return;
            }

            lock (_recentMessagesLock)
            {
                _recentMessages.Enqueue(messageLog);

                while (_recentMessages.Count > RecentMessagesCapacity)
                {
                    _recentMessages.Dequeue();
                }
            }
        }

        private void ClearRecentMessagesRing()
        {
            lock (_recentMessagesLock)
            {
                _recentMessages.Clear();
            }
        }

        /// <summary>
        /// thread-safe snapshot of the last error messages ring (shallow copy under the ring lock; items are not mutated after publishing)
        /// потокобезопасная копия кольца последних Error-сообщений (поверхностная копия под локом кольца; элементы после публикации не мутируются)
        /// </summary>
        public List<LogMessage> GetLastErrorMessagesSnapshot()
        {
            lock (_lastErrorMessagesLock)
            {
                return new List<LogMessage>(LastErrorMessages);
            }
        }

        /// <summary>
        /// messages hidden from this log view. Writes go through SetMessageTypeVisible, reads through paint and menu
        /// типы сообщений, скрытые из отображения этого лога. Пишет только SetMessageTypeVisible, читают краска и меню
        /// </summary>
        private readonly HashSet<LogMessageType> _hiddenMessageTypes = new HashSet<LogMessageType>();

        /// <summary>
        /// guard for _hiddenMessageTypes
        /// защита _hiddenMessageTypes
        /// </summary>
        private readonly object _messageTypeFilterLock = new object();

        /// <summary>
        /// hidden-types file: one LogMessageType name per line. Missing, empty or corrupt file means no filter
        /// файл скрытых типов: по одному имени LogMessageType в строке. Нет файла, пустой или битый файл — нет фильтра
        /// </summary>
        private string MessageTypeFilterFileName => @"Engine\Log\" + _uniqName + @"LogFilter.txt";

        /// <summary>
        /// Is the message type displayed now. For Optimizer every type is always displayed: the filter is not applied there
        /// Виден ли тип сообщений сейчас. Для Optimizer всегда видимы все типы: фильтр к нему не применяется
        /// </summary>
        public bool IsMessageTypeVisible(LogMessageType type)
        {
            if (_startProgram == StartProgram.IsOsOptimizer)
            {
                return true;
            }

            lock (_messageTypeFilterLock)
            {
                return !_hiddenMessageTypes.Contains(type);
            }
        }

        /// <summary>
        /// hide or show the message type in log view: updates the set, saves the settings file, rebuilds the grid from the ring
        /// скрыть или показать тип сообщений в отображении лога: меняет множество, сохраняет файл настройки, перестраивает сетку из кольца
        /// </summary>
        public void SetMessageTypeVisible(LogMessageType type, bool visible)
        {
            if (_startProgram == StartProgram.IsOsOptimizer)
            {
                return;
            }

            lock (_messageTypeFilterLock)
            {
                if (visible)
                {
                    _hiddenMessageTypes.Remove(type);
                }
                else
                {
                    _hiddenMessageTypes.Add(type);
                }

                SaveMessageTypeFilter();
            }

            RebuildVisibleMessages();
        }

        private void Log_FilterType_Click(object sender, EventArgs e)
        {
            try
            {
                ToolStripMenuItem item = (ToolStripMenuItem)sender;
                LogMessageType type = (LogMessageType)item.Tag;
                SetMessageTypeVisible(type, !IsMessageTypeVisible(type));
                item.Checked = IsMessageTypeVisible(type);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.ToString());
            }
        }

        private void LoadMessageTypeFilter()
        {
            try
            {
                if (!File.Exists(MessageTypeFilterFileName))
                {
                    return;
                }

                foreach (string line in File.ReadAllLines(MessageTypeFilterFileName))
                {
                    LogMessageType type;
                    if (Enum.TryParse<LogMessageType>(line.Trim(), out type))
                    {
                        lock (_messageTypeFilterLock)
                        {
                            _hiddenMessageTypes.Add(type);
                        }
                    }
                }
            }
            catch (Exception error)
            {
                // Битый файл настройки равен «нет фильтр»: конструктор лога на нём не падает
                System.Diagnostics.Debug.WriteLine("Log filter load error: " + error.ToString());
            }
        }

        // вызывается под _messageTypeFilterLock
        private void SaveMessageTypeFilter()
        {
            try
            {
                if (!Directory.Exists(@"Engine\Log\"))
                {
                    Directory.CreateDirectory(@"Engine\Log\");
                }

                List<string> hidden = new List<string>();

                foreach (LogMessageType type in _hiddenMessageTypes)
                {
                    hidden.Add(type.ToString());
                }

                File.WriteAllLines(MessageTypeFilterFileName, hidden);
            }
            catch (Exception error)
            {
                System.Diagnostics.Debug.WriteLine("Log filter save error: " + error.ToString());
            }
        }

        /// <summary>
        /// refill the grid from the last-messages ring under the current flags. Queue is drained so a pending
        /// message is not painted a second time; the screen keeps at most the ring capacity of last messages
        /// перечитать сетку из кольца последних сообщений под текущими флагами. Очередь дренируется, чтобы
        /// непрорисованное сообщение не появилось второй раз; на экране не более ёмкости кольца последних сообщений
        /// </summary>
        private void RebuildVisibleMessages()
        {
            if (_isDelete)
            {
                return;
            }

            WindowsFormsHost host = _host;

            if (host == null
                || _grid == null)
            {
                // Вкладка не привязана к экрану: после StartPaint очередь будет дренирована под текущими флагами
                return;
            }

            // Маршалинг через Dispatcher WPF-хоста, как в PaintMessage: InvokeRequired лжёт на grid с несозданным handle
            System.Windows.Threading.Dispatcher dispatcher = host.Dispatcher;
            if (dispatcher != null
                && !dispatcher.CheckAccess())
            {
                dispatcher.BeginInvoke(new Action(RebuildVisibleMessages));
                return;
            }

            try
            {
                LogMessage[] snapshot;

                lock (_recentMessagesLock)
                {
                    LogMessage pending;
                    while (_incomingMessages.TryDequeue(out pending))
                    {
                    }

                    snapshot = _recentMessages.ToArray();
                }

                _grid.Rows.Clear();

                for (int i = 0; i < snapshot.Length; i++)
                {
                    LogMessage message = snapshot[i];

                    if (message == null
                        || string.IsNullOrWhiteSpace(message.Message))
                    {
                        continue;
                    }

                    if (!IsMessageTypeVisible(message.Type))
                    {
                        continue;
                    }

                    PaintMessageGrid(message);
                }
            }
            catch (Exception error)
            {
                System.Diagnostics.Debug.WriteLine("Log filter rebuild error: " + error.ToString());
            }
        }

        /// <summary>
        /// incoming message
        /// входящее сообщение
        /// </summary>
        /// <param name="message">message / сообщение</param>
        /// <param name="type">message type / тип сообщения</param>
        public void ProcessMessage(string message, LogMessageType type)
        {
            if (_isDelete)
            {
                return;
            }

            if (!MainWindow.ProccesIsWorked)
            {
                return;
            }

            if (_startProgram != StartProgram.IsOsOptimizer)
            {
                LogMessage messageLog = new LogMessage { Message = message, Time = DateTime.Now, Type = type };

                // Кольцо и UI-очередь фиксируются под одним локом кольца: перестройка при смене фильтра дренирует очередь под ним.
                // При одновременном переключении фильтра TryPaintLog дренирует очередь вне локов: возможны косметические
                // дубли размера батча на тике наблюдателя (~2 с) и одна запоздалая строка скрытого типа; потерь сообщений нет,
                // файловый лог и MCP не затронуты
                lock (_recentMessagesLock)
                {
                    AddToRecentMessagesRing(messageLog);
                    _incomingMessages.Enqueue(messageLog);
                }

                if (_incomingMessages.Count > BacklogMessagesCount)
                {
                    LogMessage mes;
                    _incomingMessages.TryDequeue(out mes);
                }

                // Файл пишется сразу, независимо от того, привязана ли вкладка к экрану.
                if (messageLog.Type != LogMessageType.OldSession)
                {
                    _messagesToSaveInFile.Enqueue(messageLog);
                }

                if (_messageSender != null)
                {
                    _messageSender.AddNewMessage(messageLog);
                }
            }
            if (type == LogMessageType.Error)
            {
                LogMessage messageLog = new LogMessage { Message = message, Time = DateTime.Now, Type = type };
                SetNewErrorMessage(messageLog);

                // BUG-0321: кольцо пишется на потоке издателя — Add/trim под локом;
                // SetNewErrorMessage остаётся вне лока (UI BeginInvoke, нота AB-BA BUG-0176)
                lock (_lastErrorMessagesLock)
                {
                    LastErrorMessages.Add(messageLog);

                    while (LastErrorMessages.Count > 20)
                    {
                        LastErrorMessages.RemoveAt(0);
                    }
                }
            }
        }

        private void TryPaintLog()
        {
            // Пока вкладка не привязана к экрану, очередь не дренируем: сообщения копятся
            // в _incomingMessages и будут отрисованы при StartPaint.
            if (_host == null)
            {
                return;
            }

            if (!_incomingMessages.IsEmpty)
            {
                List<LogMessage> elements = new List<LogMessage>();

                while (!_incomingMessages.IsEmpty)
                {
                    LogMessage newElement;
                    _incomingMessages.TryDequeue(out newElement);

                    if (newElement != null)
                    {
                        elements.Add(newElement);
                    }
                }

                for (int i = 0; i < elements.Count; i++)
                {
                    PaintMessage(elements[i]);
                }
            }
        }

        private void PaintMessage(LogMessage messageLog)
        {
            try
            {
                if (_isDelete == true)
                {
                    return;
                }

                // Фильтр скрытия действует только на отображение: кольцо, файл-лог, MessageSender и MCP-буфер сообщение получили
                if (!IsMessageTypeVisible(messageLog.Type))
                {
                    return;
                }

                if (_grid == null)
                {
                    return;
                }

                WindowsFormsHost host = _host;
                if (host == null)
                {
                    // StartPaint ещё не было: на экране grid не виден и измерен быть не может,
                    // но и лезть в него с чужого потока незачем — ждём StartPaint
                    return;
                }

                // BUG-0282: Control.InvokeRequired лжёт на grid с несозданным handle (скрытая вкладка
                // WindowsFormsHost) — маршалинг через Dispatcher WPF-хоста, как в StartPaint
                System.Windows.Threading.Dispatcher dispatcher = host.Dispatcher;
                if (dispatcher != null
                    && !dispatcher.CheckAccess())
                {
                    LogMessage message = messageLog;
                    dispatcher.Invoke(new Action(delegate ()
                    {
                        PaintMessageGrid(message);
                    }));
                    return;
                }

                PaintMessageGrid(messageLog);
            }
            catch (Exception error)
            {
                System.Diagnostics.Debug.WriteLine("Log paint error: " + error.ToString());
            }
        }

        // BUG-0282: grid-часть вынесена, чтобы ре-ентр на UI не дублировал Enqueue в очередь файла
        private void PaintMessageGrid(LogMessage messageLog)
        {
            try
            {
                if (_isDelete == true)
                {
                    return;
                }

                if (_grid != null
                    && _grid.Rows != null
                    && _grid.Rows.Count > 15000)
                {
                    return;
                }

                if (_grid != null)
                {
                    DataGridViewRow row = new DataGridViewRow();
                    row.Cells.Add(new DataGridViewTextBoxCell());
                    row.Cells[0].Value = messageLog.Time.ToString(_currentCulture);

                    row.Cells.Add(new DataGridViewTextBoxCell());
                    row.Cells[1].Value = messageLog.Type;

                    row.Cells.Add(new DataGridViewTextBoxCell());
                    row.Cells[2].Value = messageLog.Message;

                    if (_grid.Columns.Count != 0)
                    {
                        _grid.Rows.Insert(0, row);
                    }
                }
            }
            catch (Exception error)
            {
                System.Diagnostics.Debug.WriteLine("Log paint grid error: " + error.ToString());
            }
        }

        // saving messages 

        /// <summary>
        /// all log messages
        /// все сообщения лога
        /// </summary>
        private ConcurrentQueue<LogMessage> _messagesToSaveInFile = new ConcurrentQueue<LogMessage>();

        /// <summary>
        /// method for working saving log thread when the application starts closing
        /// метод в котором работает поток который сохранит лог когда приложение начнёт закрываться
        /// </summary>
        public void TrySaveLog()
        {
            // удалённый лог не должен воскресать: Delete() дренирует очереди уже после File.Delete, окно между ними закрывает этот гейт
            if (_isDelete)
            {
                return;
            }

            if (_startProgram == StartProgram.IsOsOptimizer)
            {
                return;
            }
            if (!Directory.Exists(@"Engine\Log\"))
            {
                Directory.CreateDirectory(@"Engine\Log\");
            }

            try
            {
                if (_messagesToSaveInFile == null ||
                    _messagesToSaveInFile.IsEmpty)
                {
                    return;
                }

                string date = DateTime.Now.Year + "_" + DateTime.Now.Month + "_" + DateTime.Now.Day;
                string path = @"Engine\Log\" + _uniqName + @"Log_" + date + ".txt";

                using (StreamWriter writer = new StreamWriter(
                        path, true))
                {
                    while (_messagesToSaveInFile.IsEmpty == false)
                    {
                        LogMessage message;

                        if (_messagesToSaveInFile.TryDequeue(out message))
                        {
                            string mess = message.Time.ToLocalTime() + ";";
                            mess += message.Type + ";";
                            mess += message.Message + ";";

                            writer.WriteLine(mess);
                        }
                    }
                }
            }
            catch (Exception error)
            {
                System.Diagnostics.Debug.WriteLine("Log save to file error: " + error.ToString());
            }
        }

        private void TryLoadLog()
        {
            try
            {
                List<LogMessage> messages = LoadMessageFromLastDay();

                if (messages == null
                    || messages.Count == 0)
                {
                    return;
                }

                for (int i = 0; i < messages.Count; i++)
                {
                    AddToRecentMessagesRing(messages[i]);
                    _incomingMessages.Enqueue(messages[i]);
                }
            }
            catch
            {
                // ignore
            }
        }

        public List<LogMessage> LoadMessageFromLastDay()
        {
            try
            {
                string date = DateTime.Now.Year + "_" + DateTime.Now.Month + "_" + DateTime.Now.Day;
                string path = @"Engine\Log\" + _uniqName + @"Log_" + date + ".txt";

                if (!File.Exists(path))
                {
                    return null;
                }

                List<LogMessage> result = new List<LogMessage>();

                using (StreamReader reader = new StreamReader(
                        path))
                {

                    List<string> messages = new List<string>();

                    while (reader.EndOfStream == false)
                    {
                        messages.Add(reader.ReadLine());
                    }

                    if (messages.Count == 0)
                    {
                        return null;
                    }

                    int startInd = messages.Count - 10;

                    if (startInd < 0)
                    {
                        startInd = 0;
                    }

                    for (int i = startInd; i < messages.Count; i++)
                    {
                        string msg = messages[i];

                        string[] msgArray = msg.Split(';');

                        if (msgArray.Length != 4)
                        {
                            continue;
                        }

                        LogMessage message = new LogMessage();

                        try
                        {
                            message.Time = Convert.ToDateTime(msgArray[0]);
                            message.Type = LogMessageType.OldSession;
                            message.Message = msgArray[1] + " " + msgArray[2];
                            result.Add(message);
                        }
                        catch
                        {
                            continue;
                        }
                    }
                }

                return result;
            }
            catch
            {
                // ignore
            }

            return null;
        }

        /// <summary>
        /// Reads up to <paramref name="count"/> recent log entries from today's log file
        /// preserving original message types and supporting semicolons inside message text.
        /// </summary>
        public List<LogMessage> GetLastMessagesFromFile(int count)
        {
            var result = new List<LogMessage>();

            if (count <= 0)
            {
                return result;
            }

            try
            {
                string date = DateTime.Now.Year + "_" + DateTime.Now.Month + "_" + DateTime.Now.Day;
                string path = @"Engine\Log\" + _uniqName + @"Log_" + date + ".txt";

                if (!File.Exists(path))
                {
                    string altPath = Path.Combine("Engine", "Log", _uniqName + "Log_" + date + ".txt");
                    if (!File.Exists(altPath))
                    {
                        return result;
                    }

                    path = altPath;
                }

                var window = new Queue<LogMessage>(Math.Min(count, 1024));

                using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (StreamReader reader = new StreamReader(stream))
                {
                    while (!reader.EndOfStream)
                    {
                        string line = reader.ReadLine();

                        if (TryParseLogFileLine(line, out LogMessage parsed))
                        {
                            window.Enqueue(parsed);
                            if (window.Count > count)
                            {
                                window.Dequeue();
                            }
                        }
                    }
                }

                result.AddRange(window);
                return result;
            }
            catch
            {
                return result;
            }
        }

        private static bool TryParseLogFileLine(string line, out LogMessage parsed)
        {
            parsed = null;

            if (string.IsNullOrWhiteSpace(line))
            {
                return false;
            }

            int firstSep = line.IndexOf(';');
            if (firstSep <= 0)
            {
                return false;
            }

            int secondSep = line.IndexOf(';', firstSep + 1);
            if (secondSep <= firstSep + 1)
            {
                return false;
            }

            string timePart = line.Substring(0, firstSep);
            string typePart = line.Substring(firstSep + 1, secondSep - firstSep - 1);
            string bodyPart = line.Substring(secondSep + 1);

            if (bodyPart.EndsWith(";"))
            {
                bodyPart = bodyPart.Substring(0, bodyPart.Length - 1);
            }

            if (!DateTime.TryParse(timePart, CultureInfo.CurrentCulture, DateTimeStyles.None, out DateTime time)
                && !DateTime.TryParse(timePart, CultureInfo.InvariantCulture, DateTimeStyles.None, out time))
            {
                return false;
            }

            if (!Enum.TryParse<LogMessageType>(typePart, true, out LogMessageType type)
                || !Enum.IsDefined(typeof(LogMessageType), type))
            {
                type = LogMessageType.System;
            }

            parsed = new LogMessage
            {
                Time = time,
                Type = type,
                Message = bodyPart
            };
            return true;
        }

        // distribution

        /// <summary>
        /// object for distribution massages
        /// объект рассылающий сообщения
        /// </summary>
        private MessageSender _messageSender;

        /// <summary>
        /// user clicked on the log window twice 
        /// пользователь дважды нажал на окно лога
        /// </summary>
        void _grid_DoubleClick(object sender, EventArgs e)
        {
            if (_messageSender != null)
            {
                _messageSender.ShowDialog();
            }
        }

        // drawing

        /// <summary>
        /// start drawing the object
        /// начать прорисовку объекта
        /// </summary>
        public void StartPaint(WindowsFormsHost host)
        {
            _host = host;
            if (!_host.CheckAccess())
            {
                _host.Dispatcher.Invoke(new Action<WindowsFormsHost>(StartPaint), host);
                return;
            }

            _host.Child = _grid;

            // При активных скрытых типах вкладка возвращается с сеткой, в которой остались строки
            // прошлой привязки: перестройка из кольца применяет флаги и к накопленной очереди,
            // и к ним. Без скрытых типов — прежний дребейн очереди накопленного до привязки.
            bool filterActive;

            lock (_messageTypeFilterLock)
            {
                filterActive = _hiddenMessageTypes.Count > 0;
            }

            if (filterActive)
            {
                RebuildVisibleMessages();
            }
            else
            {
                TryPaintLog();
            }
        }

        /// <summary>
        /// finish drawing the object
        /// остановить прорисовку объекта
        /// </summary>
        public void StopPaint()
        {
            if (_host == null)
            {
                return;
            }
            if (!_host.CheckAccess())
            {
                _host.Dispatcher.Invoke(StopPaint);
                return;
            }
            if (_host != null)
            {
                _host.Child = null;
                _host = null;
            }
        }

        // general error log 

        /// <summary>
        /// table for drawing error messages
        /// таблица для прорисовки сообщений с ошибками
        /// </summary>
        private static DataGridView _gridErrorLog;

        /// <summary>
        /// window with error log
        /// окно лога с ошибками
        /// </summary>
        private static LogErrorUi _logErrorUi;

        /// <summary>
        /// create the table for errors
        /// создать таблицу для ошибок
        /// </summary>
        private static void CreateErrorLogGreed()
        {
            if (_gridErrorLog != null)
            {
                return;
            }

            _gridErrorLog = DataGridFactory.GetDataGridView(DataGridViewSelectionMode.FullRowSelect,
                DataGridViewAutoSizeRowsMode.AllCells);

            _gridErrorLog.ScrollBars = ScrollBars.Vertical;

            DataGridViewCellStyle style = new DataGridViewCellStyle();
            style.Alignment = DataGridViewContentAlignment.TopLeft;
            style.WrapMode = DataGridViewTriState.True;
            _gridErrorLog.DefaultCellStyle = style;

            DataGridViewTextBoxCell cell0 = new DataGridViewTextBoxCell();
            cell0.Style = style;

            DataGridViewColumn column0 = new DataGridViewColumn();
            column0.CellTemplate = cell0;
            column0.HeaderText = OsLocalization.Logging.Column1;
            column0.ReadOnly = true;
            column0.Width = 170;

            _gridErrorLog.Columns.Add(column0);

            DataGridViewColumn column1 = new DataGridViewColumn();
            column1.CellTemplate = cell0;
            column1.HeaderText = OsLocalization.Logging.Column2;
            column1.ReadOnly = true;
            column1.Width = 100;

            _gridErrorLog.Columns.Add(column1);

            DataGridViewColumn column = new DataGridViewColumn();
            column.CellTemplate = cell0;
            column.HeaderText = OsLocalization.Logging.Column3;
            column.ReadOnly = false;
            column.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            _gridErrorLog.Columns.Add(column);

            _gridErrorLog.DataError += _gridErrorLog_DataError;

            Themes.ThemeManager.ThemeChangedEvent += Log_ThemeChangedEventStatic;
        }

        private static void Log_ThemeChangedEventStatic()
        {
            try
            {
                if (_gridErrorLog == null)
                {
                    return;
                }

                if (_gridErrorLog.InvokeRequired)
                {
                    _gridErrorLog.Invoke(new Action(Log_ThemeChangedEventStatic));
                    return;
                }

                DataGridFactory.ApplyTheme(_gridErrorLog);
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage(error.ToString(), Logging.LogMessageType.Error);
            }
        }

        private static void _gridErrorLog_DataError(object sender, DataGridViewDataErrorEventArgs e)
        {
            ServerMaster.SendNewLogMessage(e.ToString(), Logging.LogMessageType.Error);
        }

        /// <summary>
        /// count of Error messages posted to UI dispatcher but not yet processed
        /// страховка от наводнения очереди диспетчера при шторме ошибок
        /// </summary>
        private static int _errorUiPending = 0;

        /// <summary>
        /// send new error message
        /// выслать новое сообщение об ошибке
        /// </summary>
        private static void SetNewErrorMessage(LogMessage message)
        {
            try
            {
                if (!MainWindow.GetDispatcher.CheckAccess())
                {
                    // торговый поток не должен ждать очередь UI: блокирующий Invoke при зависании
                    // диспетчера останавливает поток заявок (риск AB-BA дедлока). Переадресация — через
                    // BeginInvoke; дроп поверх лимита гасит только строки Error-бокса, файл-лог и LastErrorMessages не затронуты
                    if (Interlocked.Increment(ref _errorUiPending) > 1000)
                    {
                        Interlocked.Decrement(ref _errorUiPending);
                        return;
                    }
                    MainWindow.GetDispatcher.BeginInvoke(new Action<LogMessage>(SetNewErrorMessage), message);
                    return;
                }

                // освободить слот in-flight до вставки строки
                Interlocked.Decrement(ref _errorUiPending);

                DataGridViewRow row = new DataGridViewRow();
                row.Cells.Add(new DataGridViewTextBoxCell());
                row.Cells[0].Value = DateTime.Now.ToString(OsLocalization.CurCulture);

                row.Cells.Add(new DataGridViewTextBoxCell());
                row.Cells[1].Value = LogMessageType.Error;

                row.Cells.Add(new DataGridViewTextBoxCell());
                row.Cells[2].Value = message.Message;
                _gridErrorLog.Rows.Insert(0, row);

                while (_gridErrorLog.Rows.Count > 500)
                {
                    _gridErrorLog.Rows.RemoveAt(_gridErrorLog.Rows.Count - 1);
                }

                if (PrimeSettingsMaster.ErrorLogMessageBoxIsActive
                    && _logErrorUi == null)
                {
                    ShowErrorLogUi();
                }

                RequestErrorLogBeep();
            }
            catch
            {
                // ignore
            }
        }

        // SystemSounds.Play blocks in user32 and can hang the UI thread without an audio endpoint.
        private static int _beepPending = 0;

        // Sticky for the process life: the CAS in RequestErrorLogBeep creates one pump thread ever.
        private static int _pumpStarted = 0;

        private static readonly ManualResetEventSlim _beepEvent = new ManualResetEventSlim(false);

        // Seam so the test stand can replace real sound playback.
        internal static Action BeepAction = () => SystemSounds.Beep.Play();

        private static void RequestErrorLogBeep()
        {
            if (PrimeSettingsMaster.ErrorLogBeepIsActive && Interlocked.Exchange(ref _beepPending, 1) == 0)
            {
                if (Interlocked.CompareExchange(ref _pumpStarted, 1, 0) == 0)
                {
                    Thread pump = new Thread(BeepPumpLoop);
                    pump.IsBackground = true;
                    pump.Name = "ErrorLogBeepPump";
                    pump.Start();
                }

                _beepEvent.Set();
            }
        }

        private static void BeepPumpLoop()
        {
            while (true)
            {
                _beepEvent.Wait();
                // Reset before draining pending; a stale signal would send the loop into a busy spin.
                _beepEvent.Reset();
                if (Interlocked.Exchange(ref _beepPending, 0) == 0)
                {
                    continue;
                }

                try
                {
                    BeepAction();
                }
                catch (Exception error)
                {
                    ServerMaster.SendNewLogMessage(error.ToString(), Logging.LogMessageType.Error);
                }
            }
        }

        public static void ClearErrorLog()
        {
            try
            {
                if (!MainWindow.GetDispatcher.CheckAccess())
                {
                    MainWindow.GetDispatcher.Invoke(new Action(ClearErrorLog));
                    return;
                }

                _gridErrorLog.Rows.Clear();
            }
            catch
            {
                // ignore
            }
        }

        private static DateTime _lastTimeShowErrorLog = DateTime.Now;

        private static bool _errorLogCreationPending = false;

        public static void ShowErrorLogUi()
        {
            try
            {
                if (!MainWindow.GetDispatcher.CheckAccess())
                {
                    MainWindow.GetDispatcher.Invoke(new Action(ShowErrorLogUi));
                    return;
                }

                if (_logErrorUi == null)
                {
                    if (_errorLogCreationPending == true)
                    {
                        return;
                    }

                    _errorLogCreationPending = true;

                    // Deferred creation at low dispatcher priority.
                    // Station windows open via ShowDialog, which disables all previously created windows.
                    // Creating the log window at ApplicationIdle guarantees it appears inside
                    // the station's modal session and stays clickable.
                    // Отложенное создание на низком приоритете диспетчера.
                    // Окна станций открываются через ShowDialog, который дизейблит все ранее созданные окна.
                    // Создание на ApplicationIdle гарантирует, что окно появится внутри
                    // модальной сессии станции и останется кликабельным.
                    MainWindow.GetDispatcher.BeginInvoke(
                        System.Windows.Threading.DispatcherPriority.ApplicationIdle,
                        new Action(ShowErrorLogUiDeferred));

                    return;
                }

                if (_lastTimeShowErrorLog.AddSeconds(1) < DateTime.Now)
                {
                    _lastTimeShowErrorLog = DateTime.Now;
                    _logErrorUi.Activate();
                }
            }
            catch
            {
                // ignore
            }
        }

        private static void ShowErrorLogUiDeferred()
        {
            try
            {
                _errorLogCreationPending = false;

                if (_logErrorUi == null)
                {
                    _logErrorUi = new LogErrorUi(_gridErrorLog);
                    _logErrorUi.Closing += _logErrorUi_Closing;
                    _logErrorUi.Show();
                }
                else
                {
                    _logErrorUi.Activate();
                }
            }
            catch
            {
                // ignore
            }
        }

        private static void _logErrorUi_Closing(object sender, CancelEventArgs e)
        {
            _logErrorUi.Closing -= _logErrorUi_Closing;
            _gridErrorLog.DataError -= _gridErrorLog_DataError;
            _logErrorUi = null;
        }

        /// <summary>
        /// Get last error messages from the global emergency log.
        /// Must be called from the UI thread.
        /// </summary>
        public static List<LogMessage> GetLastErrorMessages(int count)
        {
            var result = new List<LogMessage>();

            if (_gridErrorLog == null || _gridErrorLog.Rows.Count == 0)
            {
                return result;
            }

            int take = Math.Min(count, _gridErrorLog.Rows.Count);

            for (int i = 0; i < take; i++)
            {
                DataGridViewRow row = _gridErrorLog.Rows[i];
                string message = row.Cells[2].Value?.ToString();

                if (string.IsNullOrWhiteSpace(message))
                {
                    continue;
                }

                result.Add(new LogMessage
                {
                    Time = ParseLogTime(row.Cells[0].Value),
                    Type = ParseLogType(row.Cells[1].Value),
                    Message = message
                });
            }

            return result;
        }

        /// <summary>
        /// Get last messages from this log instance (newest first).
        /// Thread-safe: reads from an in-memory ring independent of UI grid state.
        /// </summary>
        public List<LogMessage> GetLastMessages(int count)
        {
            var result = new List<LogMessage>();

            if (count <= 0)
            {
                return result;
            }

            LogMessage[] snapshot;
            lock (_recentMessagesLock)
            {
                if (_recentMessages.Count == 0)
                {
                    return result;
                }

                snapshot = _recentMessages.ToArray();
            }

            int take = Math.Min(count, snapshot.Length);

            for (int i = snapshot.Length - 1; i >= snapshot.Length - take; i--)
            {
                LogMessage entry = snapshot[i];
                if (entry == null || string.IsNullOrWhiteSpace(entry.Message))
                {
                    continue;
                }

                result.Add(new LogMessage
                {
                    Time = entry.Time,
                    Type = entry.Type,
                    Message = entry.Message
                });
            }

            return result;
        }

        private static DateTime ParseLogTime(object value)
        {
            if (value == null)
            {
                return DateTime.MinValue;
            }

            if (DateTime.TryParse(value.ToString(), out DateTime time))
            {
                return time;
            }

            return DateTime.MinValue;
        }

        private static LogMessageType ParseLogType(object value)
        {
            if (value == null)
            {
                return LogMessageType.NoName;
            }

            if (Enum.TryParse(value.ToString(), out LogMessageType type))
            {
                return type;
            }

            return LogMessageType.NoName;
        }
    }

    /// <summary>
    /// log message
    /// сообщение для лога
    /// </summary>
    public class LogMessage
    {
        /// <summary>
        /// message time
        /// время сообщения
        /// </summary>
        public DateTime Time;

        /// <summary>
        /// message type
        /// тип сообщения
        /// </summary>
        public LogMessageType Type;

        /// <summary>
        /// message
        /// сообщение
        /// </summary>
        public string Message;

        /// <summary>
        /// take a string representation of object
        /// взять строковое представление объекта
        /// </summary>
        public string GetString()
        {
            string result = Time + "_";
            result += Type + "_";
            result += Message;

            return result;
        }

    }

    /// <summary>
    /// log message type
    /// тип сообщения для лога
    /// </summary>
    public enum LogMessageType
    {
        /// <summary>
        /// systemic message
        /// Системное сообщение
        /// </summary>
        System,

        /// <summary>
        /// Bot got a signal from one of strategies 
        /// Робот получил сигнал из одной из стратегий
        /// </summary>
        Signal,

        /// <summary>
        /// error happened
        /// Случилась ошибка
        /// </summary>
        Error,

        /// <summary>
        /// connect or disconnect message
        /// Сообщение о установке или обрыве соединения
        /// </summary>
        Connect,

        /// <summary>
        /// transaction message
        /// Сообщение об исполнении транзакции
        /// </summary>
        Trade,

        /// <summary>
        /// message without specification
        /// Сообщение без спецификации
        /// </summary>
        NoName,

        /// <summary>
        /// user action recorded
        /// Зафиксировано действие пользователя
        /// </summary>
        User,

        /// <summary>
        /// Запись в логе с прошлой сессии
        /// </summary>
        OldSession,

        /// <summary>
        /// warning. Дефектов нет, но поведение нетривиальное и его не видно (заглушки методов, отказ возможностей)
        /// </summary>
        Warning,
    }
}