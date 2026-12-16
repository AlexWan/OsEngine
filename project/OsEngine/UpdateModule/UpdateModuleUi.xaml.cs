/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using OsEngine.Entity;
using OsEngine.Language;
using OsEngine.Market;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Linq;

namespace OsEngine.UpdateModule
{
    public partial class UpdateModuleUi : Window
    {
        private UpdateResponse _serverResp;

        private UpdaterStatus _status;

        private List<FileState> _filesInDebug;

        private Dictionary<string, GithubFileInfo> _filesTimeOnPC;

        private CancellationTokenSource _updCts = new();

        private bool _needUpdateUpdaterApp;

        private int _modifiedFilesCount;

        private HttpClient _httpClient = new HttpClient(UpdateServerTls.CreatePinnedHandler()) { Timeout = TimeSpan.FromMinutes(2) };

        private DispatcherTimer _blinkTimer;

        private int _blinkCount;

        private bool _blinkIsGreenVisible = true;

        public UpdateModuleUi(UpdateResponse response)
        {
            InitializeComponent();
            OsEngine.Layout.StartupLocation.Start_FitHeightToWorkArea(this);

            _serverResp = response;

            LoadSettings();

            Title = OsLocalization.Updater.TitleUpdater;
            ButtonUpdRequest.Content = OsLocalization.Updater.ButtonRequest;
            TabFiles.Header = OsLocalization.Updater.TabItemFiles;
            LabelFiles.Content = OsLocalization.Updater.Label1;
            FilesDataGrid.Columns[0].Header = OsLocalization.Updater.GridColumn1;
            FilesDataGrid.Columns[1].Header = OsLocalization.Updater.GridColumn2;
            FilesDataGrid.Columns[2].Header = OsLocalization.Updater.GridColumn3;
            FilesDataGrid.Columns[3].Header = OsLocalization.Updater.GridColumn4;
            FilesDataGrid.Columns[4].Header = OsLocalization.Updater.GridColumn5;
            ButtonUpdate.Content = OsLocalization.Updater.ButtonUpdate;

            TabCommits.Header = OsLocalization.Updater.TabItemCommits;
            LabelCommits.Content = OsLocalization.Updater.Label2;
            CommitsDataGrid.Columns[0].Header = OsLocalization.Updater.GridColumn6;
            CommitsDataGrid.Columns[1].Header = OsLocalization.Updater.GridColumn7;

            TabVersions.Header = OsLocalization.Updater.TabItemVers;
            LabelVers.Content = OsLocalization.Updater.Label3;
            LabelSaveVersionType.Content = OsLocalization.Updater.Label15;
            VersionsDataGrid.Columns[0].Header = OsLocalization.Updater.GridColumn7;
            VersionsDataGrid.Columns[1].Header = OsLocalization.Updater.GridColumn8;
            VersionsDataGrid.Columns[2].Header = OsLocalization.Updater.GridColumn9;
            VersionsDataGrid.Columns[3].Header = OsLocalization.Updater.GridColumn10;

            ComboBoxSaveVersionType.Items.Add(SaveVersionsType.All.ToString());
            ComboBoxSaveVersionType.Items.Add(SaveVersionsType.Five.ToString());
            ComboBoxSaveVersionType.SelectedItem = VersionsSaveType.ToString();
            ComboBoxSaveVersionType.SelectionChanged += ComboBoxSaveVersionType_SelectionChanged;
            VersionsDataGrid.MouseRightButtonDown += VersionsDataGrid_MouseRightButtonDown;

            LabelLog.Content = OsLocalization.Updater.Label4;
            LogsDataGrid.Columns[0].Header = OsLocalization.Updater.GridColumn7;
            LogsDataGrid.Columns[1].Header = OsLocalization.Updater.GridColumn11;

            Loaded += UpdateModuleUi_Loaded;
            Closed += UpdateModuleUi_Closed;

            if (InteractiveInstructions.MainMenu.AllInstructionsInClass == null
             || InteractiveInstructions.MainMenu.AllInstructionsInClass.Count == 0)
            {
                ButtonUpdateModule.Visibility = Visibility.Visible;
            }

            StartButtonBlinkAnimation();
        }

        private void StartButtonBlinkAnimation()
        {
            try
            {
                _blinkTimer = new DispatcherTimer();
                _blinkCount = 0;
                _blinkIsGreenVisible = true;

                _blinkTimer.Interval = TimeSpan.FromMilliseconds(300);
                _blinkTimer.Tick += BlinkTimer_Tick;

                _blinkTimer.Start();
            }
            catch (Exception ex)
            {
                ServerMaster.SendNewLogMessage(ex.ToString(), Logging.LogMessageType.Error);
            }
        }

        private void BlinkTimer_Tick(object sender, EventArgs e)
        {
            try
            {
                if (_blinkCount >= 20)
                {
                    _blinkTimer.Stop();
                    PostGreenUpdateModule.Opacity = 1;
                    PostWhiteUpdateModule.Opacity = 0;
                    return;
                }

                if (_blinkIsGreenVisible)
                {
                    PostGreenUpdateModule.Opacity = 0;
                    PostWhiteUpdateModule.Opacity = 1;
                }
                else
                {
                    PostGreenUpdateModule.Opacity = 1;
                    PostWhiteUpdateModule.Opacity = 0;
                }

                _blinkIsGreenVisible = !_blinkIsGreenVisible;
                _blinkCount++;
            }
            catch (Exception ex)
            {
                ServerMaster.SendNewLogMessage(ex.ToString(), Logging.LogMessageType.Error);
                _blinkTimer?.Stop();
            }
        }

        private void UpdateModuleUi_Closed(object sender, EventArgs e)
        {
            try
            {
                Loaded -= UpdateModuleUi_Loaded;
                Closed -= UpdateModuleUi_Closed;
                ComboBoxSaveVersionType.SelectionChanged -= ComboBoxSaveVersionType_SelectionChanged;
                VersionsDataGrid.MouseRightButtonDown -= VersionsDataGrid_MouseRightButtonDown;

                if (_blinkTimer != null)
                {
                    _blinkTimer.Tick -= BlinkTimer_Tick;
                    _blinkTimer.Stop();
                    _blinkTimer = null;
                }

                _updCts.Cancel();
                _updCts.Dispose();
                _updCts = null;

                _httpClient.Dispose();
                _httpClient = null;

                _serverResp = null;
                _filesInDebug = null;
                _filesTimeOnPC = null;
            }
            catch (Exception ex)
            {
                ServerMaster.SendNewLogMessage(ex.ToString(), Logging.LogMessageType.Error);
            }
        }

        private void UpdateModuleUi_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                VersionsDataGrid.ItemsSource = GetLastVersions();

                if (File.Exists(EnginePaths.Get(@"Updater\FilesVersionsTime.txt")))
                {
                    GetFilesTimeOnPC();
                }

                if (_serverResp == null)
                {
                    _status = UpdaterStatus.Disconnected;

                    SaveLogMessage(OsLocalization.Updater.Message1);
                    return;
                }
                else if (!_serverResp.Success)
                {
                    _status = UpdaterStatus.Disconnected;

                    SaveLogMessage($"{OsLocalization.Updater.Message2}: {_serverResp.Error}.");
                    return;
                }

                // сформировать данные для таблиц
                _filesInDebug = GetFilesState(_serverResp.Files);

                _filesInDebug.Sort((x, y) => x.State.CompareTo(y.State));

                FilesDataGrid.ItemsSource = _filesInDebug;

                CommitsDataGrid.ItemsSource = _serverResp.Commits;

                TabCommits.Header = $"{OsLocalization.Updater.TabItemCommits} ({_serverResp.Commits.Count})";

                SaveLogMessage($"{OsLocalization.Updater.Message3.Split('#')[0]} {_serverResp.Commits.Count} {OsLocalization.Updater.Message3.Split('#')[1]}");
            }
            catch (Exception ex)
            {
                SaveLogMessage($"{OsLocalization.Updater.Message4}: {ex.Message}");
            }
        }

        private void ComboBoxSaveVersionType_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            try
            {
                Enum.TryParse(ComboBoxSaveVersionType.SelectedValue.ToString(), out VersionsSaveType);
                SaveSettings();
            }
            catch (Exception ex)
            {
                SaveLogMessage(ex.ToString());
            }
        }

        private void GetFilesTimeOnPC()
        {
            _filesTimeOnPC = new Dictionary<string, GithubFileInfo>();

            try
            {
                string[] files = File.ReadAllLines(EnginePaths.Get(@"Updater\FilesVersionsTime.txt"));

                for (int i = 0; i < files.Length; i++)
                {
                    string[] fileAndTime = files[i].Split('#', StringSplitOptions.RemoveEmptyEntries);

                    GithubFileInfo fileInfo = new GithubFileInfo();

                    fileInfo.Name = fileAndTime[0];
                    fileInfo.LastUpdate = DateTime.Parse(fileAndTime[1]);
                    fileInfo.Size = int.Parse(fileAndTime[2]);

                    _filesTimeOnPC.Add(fileInfo.Name, fileInfo);
                }
            }
            catch (Exception ex)
            {
                SaveLogMessage($"{OsLocalization.Updater.Message55}: Engine\\Updater\\FilesVersionsTime.txt: {ex.Message}");
            }
        }

        #region Save / Load settings 

        public SaveVersionsType VersionsSaveType = SaveVersionsType.All;

        private void LoadSettings()
        {
            try
            {
                if (!File.Exists(EnginePaths.Get(@"Updater\UpdaterSettings.txt")))
                {
                    return;
                }

                using (StreamReader reader = new StreamReader(EnginePaths.Get(@"Updater\UpdaterSettings.txt")))
                {
                    while (reader.EndOfStream == false)
                    {
                        Enum.TryParse(reader.ReadLine(), out VersionsSaveType);

                    }

                    reader.Close();
                }
            }
            catch (Exception ex)
            {
                SaveLogMessage(ex.ToString());
            }
        }

        public void SaveSettings()
        {
            try
            {
                if(Directory.Exists(EnginePaths.Get(@"Updater")) == false)
                {
                    Directory.CreateDirectory(EnginePaths.Get(@"Updater"));
                }

                using (StreamWriter writer = new StreamWriter(EnginePaths.Get(@"Updater\UpdaterSettings.txt"), false))
                {
                    writer.WriteLine(VersionsSaveType.ToString());


                    writer.Close();
                }
            }
            catch (Exception ex)
            {
                SaveLogMessage(ex.ToString());
            }
        }

        #endregion

        #region Last versions

        private List<BuildVersion> GetLastVersions()
        {
            List<BuildVersion> builds = [];

            try
            {
                if (!Directory.Exists(EnginePaths.Get(@"Updater\Builds")))
                {
                    Directory.CreateDirectory(EnginePaths.Get(@"Updater\Builds"));
                    SaveLogMessage(OsLocalization.Updater.Message5);
                    return builds;
                }

                string[] versions = Directory.GetDirectories(EnginePaths.Get(@"Updater\Builds"));

                if (versions.Length > 0)
                {
                    TabVersions.Header = $"{OsLocalization.Updater.TabItemVers} ({versions.Length})";
                }

                for (int i = 0; i < versions.Length; i++)
                {
                    if (!CheckFolderContents(versions[i]))
                        continue;

                    BuildVersion build = new BuildVersion();
                    build.Path = versions[i];
                    build.VersionTime = Directory.GetCreationTime(versions[i]);
                    build.Open = OsLocalization.Updater.GridColumn9;
                    build.RollBack = OsLocalization.Updater.GridColumn10;
                    build.OpenButtonText = OsLocalization.Updater.GridColumn9;
                    build.RollbackButtonText = OsLocalization.Updater.GridColumn10;

                    builds.Add(build);
                }

                return builds;
            }
            catch (Exception ex)
            {
                SaveLogMessage($"{OsLocalization.Updater.Message6}: {ex.Message}");
                return builds;
            }
        }

        private bool CheckFolderContents(string folderPath)
        {
            string[] files = Directory.GetFiles(folderPath);
            string[] folders = Directory.GetDirectories(folderPath);

            if (files.Length + folders.Length > 0)
            {
                return true;
            }
            else
            {
                Directory.Delete(folderPath, true);
                return false;
            }
        }

        private void VersionsDataGrid_MouseRightButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            try
            {
                DataGrid dataGrid = sender as DataGrid;

                if (dataGrid == null)
                {
                    return;
                }

                // Получаем элемент под курсором мыши
                HitTestResult hitTestResult = VisualTreeHelper.HitTest(dataGrid, e.GetPosition(dataGrid));

                if (hitTestResult == null || hitTestResult.VisualHit == null)
                {
                    return;
                }

                DataGridRow row = GetParent<DataGridRow>(hitTestResult.VisualHit);

                if (row != null)
                {
                    dataGrid.SelectedItem = row.Item;
                }
            }
            catch (Exception ex)
            {
                ServerMaster.SendNewLogMessage(ex.ToString(), Logging.LogMessageType.Error);
            }
        }

        private T GetParent<T>(DependencyObject child) where T : DependencyObject
        {
            try
            {
                while (child != null && !(child is T))
                {
                    child = VisualTreeHelper.GetParent(child);
                }
                return child as T;
            }
            catch (Exception ex)
            {
                ServerMaster.SendNewLogMessage(ex.ToString(), Logging.LogMessageType.Error);
                return null;
            }
        }

        private void OpenButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Button button = sender as Button;

                if (button == null) return;

                string path = button.Tag as string;

                if (string.IsNullOrEmpty(path)) return;

                OpenFolder(path);
            }
            catch (Exception ex)
            {
                ServerMaster.SendNewLogMessage(ex.ToString(), Logging.LogMessageType.Error);
            }
        }

        private void RollbackButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (sender is not Button button) return;

                string path = button.Tag as string;

                if (string.IsNullOrEmpty(path)) return;

                AcceptDialogUi ui = new AcceptDialogUi($"{OsLocalization.Updater.Message7} {path.Substring(path.Length - 16)}\n{OsLocalization.Updater.Message8}");
                ui.ShowDialog();

                if (ui.UserAcceptAction == false)
                {
                    return;
                }

                SaveLogMessage($"{OsLocalization.Updater.Message9}: {path.Substring(path.Length - 16)}");

                //проверка содержимого резервной папки, на случай отката одного Updater.exe
                string[] files = Directory.GetFiles(path);

                if (files.Length == 3)
                {
                    bool isWrongFile = false;

                    for (int i = 0; i < files.Length; i++)
                    {
                        string fileName = Path.GetFileName(files[i]);

                        if (fileName != "Updater.exe" && fileName != "LastUpdatesInfo.txt" && fileName != "FilesVersionsTime.txt")
                        {
                            isWrongFile = true;
                            break;
                        }
                    }

                    if (!isWrongFile) // все файлы, которые должны быть только при обновлении одного Updater.exe
                    {
                        for (int i = 0; i < files.Length; i++)
                        {
                            string fileName = Path.GetFileName(files[i]);

                            if (fileName == "Updater.exe")
                            {
                                string updaterExePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Updater.exe");

                                File.Copy(files[i], updaterExePath, true);
                            }
                            else if (fileName == "LastUpdatesInfo.txt")
                            {
                                // обратно записываем время до обновления
                                File.Copy(files[i], EnginePaths.Get(@"Updater\LastUpdatesInfo.txt"), true);
                            }
                            else // "FilesVersionsTime.txt"
                            {
                                // обратно записываем версии файлов
                                File.Copy(files[i], EnginePaths.Get(@"Updater\FilesVersionsTime.txt"), true);
                            }
                        }

                        SaveLogMessage(OsLocalization.Updater.Message57);

                        CustomMessageBoxUi boxUi = new CustomMessageBoxUi(OsLocalization.Updater.Message58);
                        boxUi.ShowDialog();
                        return;
                    }
                }

                RollbackChanges(path);
            }
            catch (Exception ex)
            {
                SaveLogMessage($"{OsLocalization.Updater.Message13}: {ex.Message}");
            }
        }

        private void OpenFolder(string path)
        {
            try
            {
                // Проверяем, существует ли путь
                if (Directory.Exists(path))
                {
                    Process.Start("explorer.exe", path);
                }
                else if (File.Exists(path))
                {
                    // Если это файл, открываем его родительскую папку
                    string directory = Path.GetDirectoryName(path);
                    if (Directory.Exists(directory))
                    {
                        Process.Start("explorer.exe", directory);
                    }
                    else
                    {
                        SaveLogMessage($"{OsLocalization.Updater.Message10}: {directory}");
                    }
                }
                else
                {
                    SaveLogMessage($"{OsLocalization.Updater.Message11}: {path}");
                }
            }
            catch (Exception ex)
            {
                SaveLogMessage($"{OsLocalization.Updater.Message12}: {ex.Message}");
            }
        }

        private void RollbackChanges(string needVersionPath)
        {
            try
            {
                if ((Application.Current?.MainWindow as MainWindow)?.ShutdownInProgress == true)
                { // завершение идёт: не плодить второй Updater.exe на тот же PID (probe и spawn атомарны на UI)
                    return;
                }

                string currentExePath = "";

                using (Process process = Process.GetCurrentProcess())
                {
                    try
                    {
                        currentExePath = process.MainModule.FileName;
                    }
                    catch
                    {
                        currentExePath = Environment.ProcessPath;
                    }
                }

                string currentDir = Path.GetDirectoryName(currentExePath);
                string updaterExePath = Path.Combine(currentDir, "Updater.exe");

                // передать в Updater пути и флаг отката
                ProcessStartInfo startInfo = new ProcessStartInfo
                {
                    FileName = updaterExePath,
                    Arguments = $"\"rollback\" \"{currentDir}\" \"{needVersionPath}\" {Environment.ProcessId} \"{Path.GetFileName(currentExePath)}\"",
                    UseShellExecute = true,
                    CreateNoWindow = false
                };

                // Запускаем Updater и закрываем текущее приложение
                Process.Start(startInfo);

                // Закрываем приложение программно: Application.Shutdown() асинхронно перечисляет окна
                // и кидает VerifyNotClosing, если окно уже в Closing
                MainWindow mainWindow = Application.Current?.MainWindow as MainWindow;
                mainWindow?.RequestProgrammaticShutdown();

                if (mainWindow == null)
                { // shortcut: квази-мёртвый путь — MainWindow==null только при уже умирающем приложении;
                  // Kill обязателен: Updater.exe ждёт освобождения PID
                    Process.GetCurrentProcess().Kill();
                }
            }
            catch (Exception ex)
            {
                SaveLogMessage($"{OsLocalization.Updater.Message13}: {ex.Message}");
            }
        }

        #endregion

        #region Files and commits

        private List<FileState> GetFilesState(List<GithubFileInfo> filesFromServer)
        {
            List<FileState> result = [];

            try
            {
                if (_filesTimeOnPC == null || _filesTimeOnPC.Count == 0)
                {
                    SaveLogMessage(OsLocalization.Updater.Message14);
                    return result;
                }

                int changedFilesCount = 0;

                for (int i = 0; i < filesFromServer.Count; i++)
                {
                    FileState file = new FileState();

                    file.Name = filesFromServer[i].Name;
                    file.Size = filesFromServer[i].Size;
                    file.LastUpdate = filesFromServer[i].LastUpdate;
                    file.Url = filesFromServer[i].Url;

                    if (_filesTimeOnPC.ContainsKey(file.Name))
                    {
                        if (_filesTimeOnPC[file.Name].LastUpdate >= file.LastUpdate)
                        {
                            file.CurrVersionTime = _filesTimeOnPC[file.Name].LastUpdate;
                            file.State = State.Actual;
                        }
                        else if (_filesTimeOnPC[file.Name].LastUpdate < file.LastUpdate) // на сервере файл новее
                        {
                            file.CurrVersionTime = _filesTimeOnPC[file.Name].LastUpdate;
                            file.State = State.Obsolete;

                            if (file.Name.Contains("Updater.exe"))
                            {
                                _needUpdateUpdaterApp = true;
                            }

                            changedFilesCount++;
                        }
                    }
                    else
                    {
                        file.CurrVersionTime = DateTime.MinValue;
                        file.State = State.New;

                        changedFilesCount++;
                    }

                    result.Add(file);
                }

                string logMsg = $"{changedFilesCount} {OsLocalization.Updater.Message15}";

                // поиск удалённых файлов

                int deletedFilesCount = 0;

                var enumerator = _filesTimeOnPC.GetEnumerator();

                while (enumerator.MoveNext())
                {
                    if (filesFromServer.Find(f => f.Name == enumerator.Current.Key) == null && !enumerator.Current.Key.Contains(".pdb"))
                    {
                        FileState file = new FileState();
                        file.Name = enumerator.Current.Key;
                        file.Size = enumerator.Current.Value.Size;
                        file.LastUpdate = DateTime.MinValue;
                        file.CurrVersionTime = enumerator.Current.Value.LastUpdate;
                        file.State = State.Removed;

                        result.Add(file);

                        deletedFilesCount++;
                    }
                }

                if (result.Count > 0)
                {
                    if (result.Find(f => f.State == State.Obsolete || f.State == State.Removed || f.State == State.New) != null)
                    {
                        _status = UpdaterStatus.Available;
                    }
                    else if (_serverResp.Commits.Count > 0)
                    {
                        _status = UpdaterStatus.Available;
                    }
                    else
                    {
                        _status = UpdaterStatus.NoNeed;
                    }

                    if (deletedFilesCount > 0)
                    {
                        logMsg += $" {deletedFilesCount} {OsLocalization.Updater.Message16}";
                    }

                    _modifiedFilesCount = changedFilesCount + deletedFilesCount;

                    string tabFilesHeader = $"{OsLocalization.Updater.TabItemFiles} ({_modifiedFilesCount})";

                    // метод может вызываться из фонового потока — заголовок только через Dispatcher
                    if (Dispatcher.CheckAccess())
                    {
                        TabFiles.Header = tabFilesHeader;
                    }
                    else
                    {
                        Dispatcher.Invoke(() =>
                        {
                            TabFiles.Header = tabFilesHeader;
                        });
                    }

                    SaveLogMessage(logMsg);
                }

                return result;
            }
            catch (Exception ex)
            {
                SaveLogMessage($"{OsLocalization.Updater.Message17}: {ex.Message}");
                return result;
            }
        }

        private void ButtonUpdRequest_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                SaveLogMessage(OsLocalization.Updater.Message18);

                // если прошло менее 1 мин с прошлого запроса, не вызываем
                if (_serverResp != null && DateTime.UtcNow < _serverResp.ServerTime.AddMinutes(1))
                {
                    CustomMessageBoxUi boxUi = new CustomMessageBoxUi(OsLocalization.Updater.Message19);
                    boxUi.ShowDialog();
                    return;
                }

                ButtonUpdRequest.IsEnabled = false;

                // сетевой запрос в фоновом потоке, чтобы не вешать UI
                Task.Run(() => RequestUpdateStatus());
            }
            catch (Exception ex)
            {
                SaveLogMessage($"{OsLocalization.Updater.Message28}: {ex.Message}");
                _status = UpdaterStatus.Disconnected;
                ButtonUpdRequest.IsEnabled = true;
            }
        }

        private void RequestUpdateStatus()
        {
            try
            {
                DateTime insideVersionDate = DateTime.UtcNow;

                if (File.Exists(EnginePaths.Get(@"Updater\LastUpdatesInfo.txt")))
                {
                    // взять из файла последний коммит
                    string time = File.ReadAllText(EnginePaths.Get(@"Updater\LastUpdatesInfo.txt"));

                    DateTime parsedDate;

                    if (!DateTime.TryParse(time, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out parsedDate)
                        && !DateTime.TryParse(time, out parsedDate))
                    {
                        SaveLogMessage(OsLocalization.Updater.Message20);
                        return;
                    }

                    insideVersionDate = DateTime.SpecifyKind(parsedDate, DateTimeKind.Utc);
                }

                SaveLogMessage($"{OsLocalization.Updater.Message21} {UpdateServerTls.ServerHost}:{UpdateServerTls.UpdateProtocolPort}...");

                using (SslStream stream = UpdateServerTls.ConnectPinned(UpdateServerTls.ServerHost, UpdateServerTls.UpdateProtocolPort, 5000))
                {
                    SaveLogMessage(OsLocalization.Updater.Message22);

                    string request = $"{{\"LastUpdateDate\":\"{insideVersionDate:yyyy-MM-ddTHH:mm:ssZ}\"}}";

                    byte[] data = Encoding.UTF8.GetBytes(request);

                    stream.Write(data, 0, data.Length);

                    SaveLogMessage($"{OsLocalization.Updater.Message23}: {insideVersionDate:yyyy-MM-dd HH:mm:ss}");

                    using (MemoryStream ms = new MemoryStream())
                    {
                        byte[] buffer = new byte[8192];
                        int bytesRead;

                        // Читаем пока есть данные
                        while ((bytesRead = stream.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            ms.Write(buffer, 0, bytesRead);
                        }

                        string response = Encoding.UTF8.GetString(ms.ToArray());

                        if (!string.IsNullOrEmpty(response))
                        {
                            SaveLogMessage(OsLocalization.Updater.Message24);

                            UpdateResponse specResponse = JsonSerializer.Deserialize<UpdateResponse>(response);

                            if (specResponse != null)
                            {
                                _serverResp = specResponse;

                                _filesInDebug = GetFilesState(_serverResp.Files);

                                _filesInDebug.Sort((x, y) => x.State.CompareTo(y.State));

                                // обновление UI только через Dispatcher
                                Dispatcher.Invoke(() =>
                                {
                                    FilesDataGrid.ItemsSource = _filesInDebug;

                                    CommitsDataGrid.ItemsSource = _serverResp.Commits;

                                    TabCommits.Header = $"{OsLocalization.Updater.TabItemCommits} ({_serverResp.Commits.Count})";
                                });

                                SaveLogMessage($"{_serverResp.Commits.Count} {OsLocalization.Updater.Message25}");
                            }
                        }
                        else
                        {
                            SaveLogMessage(OsLocalization.Updater.Message26);
                            _status = UpdaterStatus.Disconnected;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                SaveLogMessage($"{OsLocalization.Updater.Message28}: {ex.Message}");
                _status = UpdaterStatus.Disconnected;
            }
            finally
            {
                try
                {
                    if (ButtonUpdRequest.Dispatcher.CheckAccess())
                    {
                        ButtonUpdRequest.IsEnabled = true;
                    }
                    else
                    {
                        ButtonUpdRequest.Dispatcher.Invoke(() =>
                        {
                            ButtonUpdRequest.IsEnabled = true;
                        });
                    }
                }
                catch
                {
                    // окно уже закрыто
                }
            }
        }

        #endregion

        #region Update process

        public bool IsUpdated = false;

        private async void ButtonUpdate_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                SaveLogMessage(OsLocalization.Updater.Message29);

                if (_status == UpdaterStatus.Available)
                {
                    AcceptDialogUi ui = new AcceptDialogUi($"{OsLocalization.Updater.Message8}\n{OsLocalization.Updater.Message30}");
                    ui.ShowDialog();

                    if (ui.UserAcceptAction == false)
                    {
                        return;
                    }

                    // процесс обновления
                    SaveLogMessage(OsLocalization.Updater.Message31);

                    IsUpdated = true;

                    // Отключаем кнопки на время обновления
                    ButtonUpdate.IsEnabled = false;
                    ButtonUpdRequest.IsEnabled = false;

                    string buildReservePath = "";
                    string tempDir = "";
                    string updaterExePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Updater.exe");

                    try
                    {
                        buildReservePath = Path.Combine(EnginePaths.Get(@"Updater\Builds"), $"Build_{DateTime.Now:dd-MM-yyyy_HH-mm}");
                        Directory.CreateDirectory(buildReservePath);

                        tempDir = EnginePaths.Get(@"Updater\Temp");
                        Directory.CreateDirectory(tempDir);

                        // Добавляем файл с временем обновления на случай отката
                        string updTempPath = Path.Combine(buildReservePath, "LastUpdatesInfo.txt");

                        File.Copy(EnginePaths.Get(@"Updater\LastUpdatesInfo.txt"), updTempPath, true);

                        // и запись о текущей версии файлов
                        string filesTempPath = Path.Combine(buildReservePath, "FilesVersionsTime.txt");

                        File.Copy(EnginePaths.Get(@"Updater\FilesVersionsTime.txt"), filesTempPath, true);

                        // также в папку Temp кладём файл с временем последнего коммита  на сервере,
                        // чтобы после успешного обновления при следующем запуске от него смотреть изменения
                        DateTime lastCommitTime = _serverResp.Commits.Count > 0 ? _serverResp.Commits[0].Timestamp : DateTime.UtcNow;

                        File.WriteAllText(tempDir + "\\LastUpdatesInfo.txt", lastCommitTime.ToUniversalTime().ToString("O"));
                    }
                    catch (Exception ex)
                    {
                        SaveLogMessage($"{OsLocalization.Updater.Message43}: {ex.Message}");

                        ButtonUpdate.IsEnabled = true;
                        ButtonUpdRequest.IsEnabled = true;

                        return;
                    }

                    //файлы с новым временем запишем в Temp ПОСЛЕ скачивания — только честно скачанные

                    // Если изменился только Updater.exe
                    if (_needUpdateUpdaterApp && _modifiedFilesCount == 1)
                    {
                        try
                        {
                            bool updSucces = await UpdateOnlyUpdaterExe(buildReservePath, tempDir, updaterExePath);

                            if (updSucces)
                            {
                                Directory.Delete(tempDir, true);
                                SaveLogMessage(OsLocalization.Updater.Message41);
                            }

                            CustomMessageBoxUi boxUi = new CustomMessageBoxUi(OsLocalization.Updater.Message58);
                            boxUi.ShowDialog();
                        }
                        catch (OperationCanceledException)
                        {
                            SaveLogMessage(OsLocalization.Updater.Message36);
                        }
                        catch (Exception ex)
                        {
                            SaveLogMessage($"{OsLocalization.Updater.Message43}: {ex.Message}");
                        }
                        finally
                        {
                            ButtonUpdate.IsEnabled = true;
                            ButtonUpdRequest.IsEnabled = true;
                        }

                        return;
                    }

                    SaveLogMessage(OsLocalization.Updater.Message32);

                    try
                    {
                        // делает резервную копию всей папки Debug в папку с резервными копиями
                        await Task.Run(async () =>
                        {
                            try
                            {
                                await CopyDirectory(AppDomain.CurrentDomain.BaseDirectory, buildReservePath, _updCts.Token);
                            }
                            catch (OperationCanceledException)
                            {
                                SaveLogMessage(OsLocalization.Updater.Message33);
                                Directory.Delete(buildReservePath, true);
                                throw;
                            }
                            catch (Exception ex)
                            {
                                SaveLogMessage($"{OsLocalization.Updater.Message34}: {ex.Message}");
                                Directory.Delete(buildReservePath, true);
                                throw;
                            }
                        }, _updCts.Token);


                        List<FileState> newFiles = _filesInDebug.FindAll(f => f.State == State.New);

                        if (newFiles.Count > 0)
                        {
                            // записать новые файлы, чтобы можно было удалить при откате
                            string newFilesPath = Path.Combine(buildReservePath, "NewFiles.txt");

                            StringBuilder sb = new StringBuilder();

                            for (int i = 0; i < newFiles.Count; i++)
                            {
                                FileState file = newFiles[i];
                                sb.AppendLine(file.Name);
                            }

                            File.WriteAllText(newFilesPath, sb.ToString());
                        }

                        SaveLogMessage(OsLocalization.Updater.Message35);

                        // скачивает поочереди все нужные файлы, аккуратно кладя их в папку Temp
                        List<FileState> filesForDownload = _filesInDebug.FindAll(f => f.State == State.Obsolete || f.State == State.New);

                        List<string> downloadedFiles = new List<string>();

                        if (filesForDownload.Count > 0)
                        {
                            // Ожидаем скачивание файлов
                            await Task.Run(async () =>
                            {
                                try
                                {
                                    downloadedFiles = await DownloadChangedFiles(filesForDownload, tempDir, _updCts.Token);
                                }
                                catch (OperationCanceledException)
                                {
                                    SaveLogMessage(OsLocalization.Updater.Message36);
                                    Directory.Delete(tempDir, true);
                                    throw;
                                }
                                catch (Exception ex)
                                {
                                    SaveLogMessage($"{OsLocalization.Updater.Message37}: {ex.Message}");
                                    Directory.Delete(tempDir, true);
                                    throw;
                                }
                            }, _updCts.Token);

                            SaveLogMessage(OsLocalization.Updater.Message38);
                        }

                        // версионная запись — только честно скачанные файлы.
                        // Нескачавшееся остаётся со старой датой и докачается при следующей проверке
                        WriteFilesVersionsTime(tempDir, downloadedFiles);

                        List<FileState> filesForDelete = _filesInDebug.FindAll(f => f.State == State.Removed);

                        if (filesForDelete.Count > 0) // сохраняем список файлов, подлежащих удалению
                        {
                            StringBuilder sb = new StringBuilder();

                            for (int i = 0; i < filesForDelete.Count; i++)
                            {
                                FileState file = filesForDelete[i];
                                sb.AppendLine(file.Name);
                            }

                            File.WriteAllText(tempDir + "\\Files_For_Delete.txt", sb.ToString());

                            SaveLogMessage(OsLocalization.Updater.Message39);
                        }

                        if (!File.Exists(updaterExePath))
                        {
                            SaveLogMessage(OsLocalization.Updater.Message40);
                            return;
                        }

                        // Если Updater.exe изменился, сначала обновляем его              
                        if (_needUpdateUpdaterApp)
                        {
                            if (File.Exists(tempDir + "\\-Updater.exe"))
                            {
                                File.Copy(tempDir + "\\-Updater.exe", updaterExePath, true);

                                File.Delete(tempDir + "\\-Updater.exe");

                                SaveLogMessage(OsLocalization.Updater.Message41);
                            }
                            else
                            {
                                SaveLogMessage(OsLocalization.Updater.Message56);
                            }
                        }

                        TryRemoveOutdatedBuildsInCash();

                        SaveLogMessage(OsLocalization.Updater.Message42);

                        StartUpdateApp(tempDir);

                    }
                    catch (Exception ex)
                    {
                        string errMsg = $"{OsLocalization.Updater.Message43}: {ex.Message}";
                        SaveLogMessage(errMsg);
                        CustomMessageBoxUi boxUi = new CustomMessageBoxUi(errMsg);
                        boxUi.ShowDialog();
                    }
                    finally
                    {
                        // Включаем обратно
                        ButtonUpdate.IsEnabled = true;
                        ButtonUpdRequest.IsEnabled = true;
                    }
                }
                else if (_status == UpdaterStatus.NoNeed)
                {
                    string stateMsg = OsLocalization.Updater.Message44;
                    SaveLogMessage(stateMsg);
                    CustomMessageBoxUi boxUi = new CustomMessageBoxUi(stateMsg);
                    boxUi.ShowDialog();
                }
                else if (_status == UpdaterStatus.Disconnected)
                {
                    string stateMsg = OsLocalization.Updater.Message45;
                    SaveLogMessage(stateMsg);
                    CustomMessageBoxUi boxUi = new CustomMessageBoxUi(stateMsg);
                    boxUi.ShowDialog();
                }
            }
            catch (OperationCanceledException)
            {
                // отмена при закрытии окна
                SaveLogMessage(OsLocalization.Updater.Message33);
            }
            catch (Exception ex)
            {
                SaveLogMessage($"{OsLocalization.Updater.Message43}: {ex.Message}");
                ServerMaster.SendNewLogMessage(ex.ToString(), Logging.LogMessageType.Error);
            }
        }

        private async Task<bool> UpdateOnlyUpdaterExe(string buildReservePath, string tempDir, string updaterExePath)
        {
            try
            {
                List<FileState> filesForDownload = _filesInDebug.FindAll(f => f.State == State.Obsolete);

                if (filesForDownload.Count == 1)
                {
                    //скачать в темп
                    await DownloadChangedFiles(filesForDownload, tempDir, _updCts.Token);
                }
                else
                {
                    throw new Exception("Должен быть один устаревший файл Updater.exe");
                }

                if (!File.Exists(tempDir + "\\-Updater.exe"))
                {
                    throw new Exception("В папке Temt отсутствует файл Updater.exe");
                }

                // сохранить старую версию
                File.Copy(updaterExePath, buildReservePath + "\\Updater.exe", true);

                //новую версию из темп скопировать в Debug
                File.Copy(tempDir + "\\-Updater.exe", updaterExePath, true);

                // Сохраняем время получения обновлений с сервера
                File.Copy(tempDir + "\\LastUpdatesInfo.txt", EnginePaths.Get(@"Updater\LastUpdatesInfo.txt"), true);

                // Сохраняем запись о файлах с новым временем
                File.Copy(tempDir + "\\FilesVersionsTime.txt", EnginePaths.Get(@"Updater\FilesVersionsTime.txt"), true);

                return true;
            }
            catch (OperationCanceledException)
            {
                // отмена при закрытии окна — не ребрасываем в async void родителя
                SaveLogMessage(OsLocalization.Updater.Message36);
                return false;
            }
            catch (Exception ex)
            {
                string errMsg = $"{OsLocalization.Updater.Message56}: {ex.Message}";
                SaveLogMessage(errMsg);
                return false;
            }
        }

        private async Task<List<string>> DownloadChangedFiles(List<FileState> files, string tempDir, CancellationToken token)
        {
            List<string> downloadedFiles = new List<string>();

            try
            {
                SaveLogMessage(OsLocalization.Updater.Message46);

                Directory.CreateDirectory(tempDir);

                for (int i = 0; i < files.Count; i++)
                {
                    token.ThrowIfCancellationRequested();

                    string tempFileName = files[i].Name.Replace("\\", "-"); // чтобы в имени файла содержалось указание на подпапки в Debug

                    string tempPath = Path.Combine(tempDir, tempFileName);

                    string secureUrl = UpdateServerTls.GetSecureFileUrl(files[i].Url); // скачиваем только по HTTPS

                    using (HttpResponseMessage response = await _httpClient.GetAsync(secureUrl, token))
                    {
                        if (response.StatusCode != HttpStatusCode.OK)
                        {
                            SaveLogMessage($"{OsLocalization.Updater.Message47.Split('#')[0]} {files[i].Name} {OsLocalization.Updater.Message47.Split('#')[1]}");
                            continue;
                        }

                        using (Stream contentStream = await response.Content.ReadAsStreamAsync(token))

                        using (FileStream fileStream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            contentStream.CopyTo(fileStream);
                        }
                    }

                    // проверяем целостность: файл должен существовать и сойтись по размеру
                    FileInfo downloaded = new FileInfo(tempPath);

                    if (downloaded.Exists && downloaded.Length == files[i].Size)
                    {
                        downloadedFiles.Add(files[i].Name);
                    }
                    else
                    {
                        SaveLogMessage($"{OsLocalization.Updater.Message47.Split('#')[0]} {files[i].Name} {OsLocalization.Updater.Message47.Split('#')[1]}");

                        if (downloaded.Exists)
                        {
                            downloaded.Delete();
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception error)
            {
                SaveLogMessage(error.ToString());
                throw;
            }

            return downloadedFiles;
        }

        private async Task CopyDirectory(string sourceDirName, string destDirName, CancellationToken token)
        {
            try
            {
                // Создаем целевую директорию, если её ещё нет
                Directory.CreateDirectory(destDirName);

                string[] files = Directory.GetFiles(sourceDirName);

                for (int i = 0; i < files.Length; i++)
                {
                    token.ThrowIfCancellationRequested();

                    if (files[i].Contains("Updater")) //пропускаем Updater.exe
                        continue;

                    string file = files[i];
                    var targetFile = Path.Combine(destDirName, Path.GetFileName(file));
                    File.Copy(file, targetFile, true);
                }

                string[] folders = Directory.GetDirectories(sourceDirName);

                for (int i = 0; i < folders.Length; i++)
                {
                    token.ThrowIfCancellationRequested();

                    if (folders[i].Contains("\\Engine") || folders[i].Contains("\\Data")) // пропускаем папки, которые не обновляются на Гитхабе
                        continue;

                    string dir = folders[i];
                    var targetSubdir = Path.Combine(destDirName, Path.GetFileName(dir));
                    await CopyDirectory(dir, targetSubdir, token); // Рекурсивно копируем вложенные каталоги
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                throw;
            }
        }

        private void TryRemoveOutdatedBuildsInCash()
        {
            try
            {
                if (VersionsSaveType == SaveVersionsType.All)
                {
                    return;
                }

                // удаляем устаревшие папки с кэшем программы

                string buildPath = EnginePaths.Get(@"Updater\Builds");

                string[] directories = Directory.GetDirectories(buildPath);

                List<DirectoryInfo> directoriesInfo = new List<DirectoryInfo>();

                for (int i = 0; i < directories.Length; i++)
                {
                    DirectoryInfo info = new DirectoryInfo(directories[i]);
                    directoriesInfo.Add(info);
                }

                if (directoriesInfo.Count <= 5)
                {
                    return;
                }

                directoriesInfo = directoriesInfo.OrderBy(x => x.CreationTimeUtc).ToList();

                directoriesInfo.Reverse();

                for (int i = 5; i < directoriesInfo.Count;i++)
                {
                    try
                    {
                        Directory.Delete(directoriesInfo[i].FullName, true);
                    }
                    catch (Exception ex)
                    {
                        ServerMaster.SendNewLogMessage(ex.ToString(), Logging.LogMessageType.Error);
                    }
                }
            }
            catch (Exception ex)
            {
                ServerMaster.SendNewLogMessage(ex.ToString(), Logging.LogMessageType.Error);
            }
        }

        private void WriteFilesVersionsTime(string tempDir, List<string> downloadedFiles)
        {
            try
            {
                StringBuilder sb = new StringBuilder();

                for (int i = 0; i < _serverResp.Files.Count; i++)
                {
                    GithubFileInfo fileInfo = _serverResp.Files[i];

                    FileState state = _filesInDebug.Find(f => f.Name == fileInfo.Name);

                    if (state == null)
                    {
                        continue;
                    }

                    if (state.State == State.Actual)
                    {
                        // в этом раунде не качали — оставляем записанное ранее время
                        sb.AppendLine(fileInfo.Name + "#" + state.CurrVersionTime + "#" + fileInfo.Size);
                    }
                    else if (downloadedFiles.Contains(fileInfo.Name))
                    {
                        // честно скачан — записываем серверное время
                        sb.AppendLine(fileInfo.Name + "#" + fileInfo.LastUpdate + "#" + fileInfo.Size);
                    }
                    else if (state.State == State.Obsolete)
                    {
                        // не скачался — оставляем старое время, повторит при следующей проверке
                        sb.AppendLine(fileInfo.Name + "#" + state.CurrVersionTime + "#" + fileInfo.Size);
                    }
                    // State.New и не скачался — в запись не попадает, в следующий раз снова будет New
                }

                File.WriteAllText(Path.Combine(tempDir, "FilesVersionsTime.txt"), sb.ToString());

            }
            catch (Exception ex)
            {
                SaveLogMessage($"{OsLocalization.Updater.Message48}: {ex.Message}");
            }
        }

        private void StartUpdateApp(string tempDirWithNewFiles)
        {
            try
            {
                if ((Application.Current?.MainWindow as MainWindow)?.ShutdownInProgress == true)
                { // завершение идёт: не плодить второй Updater.exe на тот же PID (probe и spawn атомарны на UI)
                    return;
                }

                string currentExePath = "";

                using (Process process = Process.GetCurrentProcess())
                {
                    try
                    {
                        currentExePath = process.MainModule.FileName;
                    }
                    catch
                    {
                        currentExePath = Environment.ProcessPath;
                    }
                }

                string currentDir = Path.GetDirectoryName(currentExePath);
                string updaterExePath = Path.Combine(currentDir, "Updater.exe");

                // Проверяем наличие обновления
                if (!Directory.Exists(tempDirWithNewFiles))
                {
                    SaveLogMessage(OsLocalization.Updater.Message49);
                    return;
                }

                // разблокировка Updater.exe после скачивания архива
                UnblockFile(updaterExePath);

                try
                {
                    // Запускаем Updater
                    ProcessStartInfo startInfo = new ProcessStartInfo
                    {
                        FileName = updaterExePath,
                        Arguments = $"\"update\" \"{currentDir}\" \"{tempDirWithNewFiles}\" {Environment.ProcessId} \"{Path.GetFileName(currentExePath)}\"",
                        UseShellExecute = true,
                        CreateNoWindow = true
                    };

                    Process.Start(startInfo);

                    // Закрываем OsEngine программно (см. RollbackChanges)
                    MainWindow mainWindow = Application.Current?.MainWindow as MainWindow;
                    mainWindow?.RequestProgrammaticShutdown();

                    if (mainWindow == null)
                    { // Kill обязателен: Updater.exe ждёт освобождения PID
                        Process.GetCurrentProcess().Kill();
                    }

                }
                catch (Exception innerEx)
                {
                    SaveLogMessage($"{OsLocalization.Updater.Message50}: {innerEx.Message}");

                    // Запасной вариант: запуск через cmd
                    ProcessStartInfo cmdStartInfo = new ProcessStartInfo
                    {
                        FileName = "cmd.exe",
                        Arguments = $"/c \"\"{updaterExePath}\" \"update\" \"{currentDir}\" \"{tempDirWithNewFiles}\" {Environment.ProcessId} \"{Path.GetFileName(currentExePath)}\"\"",
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardError = true,
                        RedirectStandardOutput = true,
                        Verb = "runas"
                    };

                    Process.Start(cmdStartInfo);
                    // Закрываем OsEngine программно (см. RollbackChanges)
                    MainWindow mainWindow = Application.Current?.MainWindow as MainWindow;
                    mainWindow?.RequestProgrammaticShutdown();

                    if (mainWindow == null)
                    { // Kill обязателен: Updater.exe ждёт освобождения PID
                        Process.GetCurrentProcess().Kill();
                    }
                }
            }
            catch (Exception ex)
            {
                SaveLogMessage($"{OsLocalization.Updater.Message51}: {ex.Message}");
            }
        }

        private void UnblockFile(string filePath)
        {
            try
            {
                if (File.Exists(filePath))
                {
                    // Удаляем поток Zone.Identifier (MOTW)
                    string zoneIdentifierPath = filePath + ":Zone.Identifier";
                    if (File.Exists(zoneIdentifierPath))
                    {
                        File.Delete(zoneIdentifierPath);
                        SaveLogMessage($"{OsLocalization.Updater.Message52}: {filePath}");
                    }
                }
            }
            catch (Exception ex)
            {
                SaveLogMessage($"{OsLocalization.Updater.Message53} {filePath}: {ex.Message}");
            }
        }

        #endregion

        #region Log

        private void SaveLogMessage(string message)
        {
            try
            {
                var logEntry = new LogEntry()
                {
                    Time = DateTime.Now,
                    Message = message
                };

                if (LogsDataGrid.Dispatcher.CheckAccess())
                {
                    LogsDataGrid.Items.Add(logEntry);
                }
                else
                {
                    LogsDataGrid.Dispatcher.Invoke(() =>
                    {
                        LogsDataGrid.Items.Add(logEntry);
                    });
                }

                string fullMsg = $"{DateTime.Now:G}: {message}\n";

                File.AppendAllText($"Engine\\Log\\UpdaterLog_{DateTime.Now:dd-MM-yyyy}.txt", fullMsg);
            }
            catch (Exception ex)
            {
                ServerMaster.SendNewLogMessage(ex.ToString(), Logging.LogMessageType.Error);
            }
        }

        #region Posts collection

        private void ButtonUpdateModule_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                InteractiveInstructions.MainMenu.Link3.ShowLinkInBrowser();
            }
            catch (Exception ex)
            {
                ServerMaster.SendNewLogMessage(ex.ToString(), Logging.LogMessageType.Error);
            }
        }

        #endregion
    }

    public class LogEntry
    {
        public DateTime Time { get; set; }
        public string Message { get; set; }
    }
    #endregion

    public enum UpdaterStatus
    {
        Available,
        Disconnected,
        NoNeed
    }

    public enum SaveVersionsType
    {
        All,
        Five
    }
}
