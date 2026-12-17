/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Forms;
using OsEngine.Entity;
using OsEngine.Language;
using OsEngine.Logging;
using OsEngine.Market;
using OsEngine.Market.FundingLayer;
using OsEngine.Market.FundingLayer.Sources;

namespace OsEngine.Wiki
{
    public partial class WikiFundingDownloadUi
    {
        private readonly FundingExchange _exchange;

        private readonly IFundingHttpTransport _transport;

        private readonly List<FundingInstrumentInfo> _instruments = new List<FundingInstrumentInfo>();

        private readonly List<string> _securities = new List<string>();

        private readonly List<string> _filteredSecurities = new List<string>();

        private readonly HashSet<string> _selected = new HashSet<string>();

        private readonly CancellationTokenSource _cts = new CancellationTokenSource();

        private DataGridView _gridSecurities;

        private bool _isPainting;

        private bool _isClosed;

        public event Action<List<FundingUpdateRequest>> DownloadRequestedEvent;

        public WikiFundingDownloadUi(FundingExchange exchange, IFundingHttpTransport transport = null)
        {
            InitializeComponent();

            try
            {
                OsEngine.Layout.StickyBorders.Listen(this);
                OsEngine.Layout.StartupLocation.Start_MouseInCentre(this);

                _exchange = exchange;
                _transport = transport ?? new FundingHttpTransport();

                Title = OsLocalization.ConvertToLocString("Eng:Funding download_Ru:Скачивание фандинга_");
                LabelMode.Content = OsLocalization.ConvertToLocString("Eng:Mode_Ru:Режим_");
                LabelFrom.Content = OsLocalization.ConvertToLocString("Eng:From_Ru:С_");
                LabelTo.Content = OsLocalization.ConvertToLocString("Eng:To_Ru:По_");
                LabelSearch.Content = OsLocalization.ConvertToLocString("Eng:Search_Ru:Поиск_");
                CheckBoxSelectAll.Content = OsLocalization.Trader.Label173;
                ButtonRetry.Content = OsLocalization.ConvertToLocString("Eng:Retry_Ru:Повторить_");
                ButtonCancel.Content = OsLocalization.ConvertToLocString("Eng:Cancel_Ru:Отмена_");
                ButtonDownload.Content = OsLocalization.ConvertToLocString("Eng:Download_Ru:Скачать_");

                ComboBoxMode.Items.Add(FundingUpdateMode.Incremental);
                ComboBoxMode.Items.Add(FundingUpdateMode.Range);
                ComboBoxMode.Items.Add(FundingUpdateMode.Full);
                ComboBoxMode.SelectedItem = FundingUpdateMode.Incremental;
                ComboBoxMode.SelectionChanged += ComboBoxMode_SelectionChanged;

                DatePickerFrom.SelectedDate = DateTime.Today.AddDays(-7);
                DatePickerTo.SelectedDate = DateTime.Today;

                TextBoxSearch.MouseEnter += TextBoxSearch_MouseEnter;
                TextBoxSearch.TextChanged += TextBoxSearch_TextChanged;

                CheckBoxSelectAll.Checked += CheckBoxSelectAll_Checked;
                CheckBoxSelectAll.Unchecked += CheckBoxSelectAll_Unchecked;

                ButtonRetry.Click += ButtonRetry_Click;
                ButtonCancel.Click += ButtonCancel_Click;
                ButtonDownload.Click += ButtonDownload_Click;

                CreateGridSecurities();

                ButtonDownload.IsEnabled = false;
                LabelStatus.Content = OsLocalization.ConvertToLocString("Eng:Loading instruments..._Ru:Загрузка списка инструментов..._");

                Loaded += WikiFundingDownloadUi_Loaded;
                Closing += WikiFundingDownloadUi_Closing;
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void WikiFundingDownloadUi_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                Loaded -= WikiFundingDownloadUi_Loaded;
                LoadInstruments();
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void WikiFundingDownloadUi_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            try
            {
                _isClosed = true;
                _cts.Cancel();

                Loaded -= WikiFundingDownloadUi_Loaded;
                Closing -= WikiFundingDownloadUi_Closing;
                ComboBoxMode.SelectionChanged -= ComboBoxMode_SelectionChanged;
                TextBoxSearch.MouseEnter -= TextBoxSearch_MouseEnter;
                TextBoxSearch.TextChanged -= TextBoxSearch_TextChanged;
                CheckBoxSelectAll.Checked -= CheckBoxSelectAll_Checked;
                CheckBoxSelectAll.Unchecked -= CheckBoxSelectAll_Unchecked;
                ButtonRetry.Click -= ButtonRetry_Click;
                ButtonCancel.Click -= ButtonCancel_Click;
                ButtonDownload.Click -= ButtonDownload_Click;

                if (_gridSecurities != null)
                {
                    _gridSecurities.CurrentCellDirtyStateChanged -= GridSecurities_CurrentCellDirtyStateChanged;
                    _gridSecurities.CellValueChanged -= GridSecurities_CellValueChanged;
                    _gridSecurities.DataError -= GridSecurities_DataError;
                    DataGridFactory.ClearLinks(_gridSecurities);
                    _gridSecurities.Rows.Clear();
                    _gridSecurities.Columns.Clear();
                    _gridSecurities.DataSource = null;
                    HostSecurities.Child = null;
                    _gridSecurities.Dispose();
                    _gridSecurities = null;
                }

                _instruments.Clear();
                _securities.Clear();
                _filteredSecurities.Clear();
                _selected.Clear();
                _cts.Dispose();
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void LoadInstruments()
        {
            _instruments.Clear();
            _securities.Clear();
            _selected.Clear();
            ApplyFilter(null);

            ButtonRetry.Visibility = Visibility.Collapsed;
            ButtonDownload.IsEnabled = false;
            LabelStatus.Content = OsLocalization.ConvertToLocString("Eng:Loading instruments..._Ru:Загрузка списка инструментов..._");

            Task.Run(() =>
            {
                try
                {
                    List<FundingInstrumentInfo> fetched = new FundingInstrumentSource(_transport).GetPerpetuals(_exchange, _cts.Token);

                    if (_isClosed || _cts.IsCancellationRequested)
                    {
                        return;
                    }

                    Dispatcher.Invoke(new Action(delegate
                    {
                        try
                        {
                            if (_isClosed)
                            {
                                return;
                            }

                            if (fetched.Count == 0)
                            {
                                ShowLoadError(OsLocalization.ConvertToLocString("Eng:Exchange returned an empty instrument list_Ru:Биржа вернула пустой список инструментов_"));
                                return;
                            }

                            _instruments.AddRange(fetched);
                            _instruments.Sort(delegate (FundingInstrumentInfo a, FundingInstrumentInfo b)
                            {
                                return string.Compare(a.Name, b.Name, StringComparison.Ordinal);
                            });

                            for (int i = 0; i < _instruments.Count; i++)
                            {
                                _securities.Add(_instruments[i].Name);
                            }

                            ApplyFilter(GetSearchFilter());
                            LabelStatus.Content = OsLocalization.ConvertToLocString("Eng:Instruments_Ru:Инструментов_") + ": " + _securities.Count;
                            UpdateDownloadEnabled();
                        }
                        catch (Exception error)
                        {
                            ServerMaster.SendNewLogMessage(error.ToString(), LogMessageType.Error);
                        }
                    }));
                }
                catch (OperationCanceledException)
                {
                }
                catch (Exception error)
                {
                    if (_isClosed || _cts.IsCancellationRequested)
                    {
                        return;
                    }

                    ServerMaster.SendNewLogMessage("WikiFundingDownloadUi.LoadInstruments error: " + error, LogMessageType.Error);

                    Dispatcher.Invoke(new Action(delegate
                    {
                        if (!_isClosed)
                        {
                            ShowLoadError(error.Message);
                        }
                    }));
                }
            });
        }

        private void ShowLoadError(string message)
        {
            LabelStatus.Content = OsLocalization.ConvertToLocString("Eng:Failed to load instruments_Ru:Не удалось загрузить список инструментов_") + ": " + message;
            ButtonRetry.Visibility = Visibility.Visible;
            ButtonDownload.IsEnabled = false;
        }

        private void CreateGridSecurities()
        {
            _gridSecurities = DataGridFactory.GetDataGridView(DataGridViewSelectionMode.CellSelect, DataGridViewAutoSizeRowsMode.AllCells);
            _gridSecurities.ScrollBars = ScrollBars.Vertical;
            _gridSecurities.Dock = DockStyle.Fill;
            _gridSecurities.RowHeadersVisible = false;
            _gridSecurities.AllowUserToAddRows = false;
            _gridSecurities.AllowUserToDeleteRows = false;
            _gridSecurities.MultiSelect = false;

            DataGridViewTextBoxColumn nameColumn = new DataGridViewTextBoxColumn();
            nameColumn.HeaderText = OsLocalization.ConvertToLocString("Eng:Security_Ru:Инструмент_");
            nameColumn.ReadOnly = true;
            nameColumn.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            _gridSecurities.Columns.Add(nameColumn);

            DataGridViewCheckBoxColumn checkColumn = new DataGridViewCheckBoxColumn();
            checkColumn.Width = 50;
            _gridSecurities.Columns.Add(checkColumn);

            _gridSecurities.CurrentCellDirtyStateChanged += GridSecurities_CurrentCellDirtyStateChanged;
            _gridSecurities.CellValueChanged += GridSecurities_CellValueChanged;
            _gridSecurities.DataError += GridSecurities_DataError;

            HostSecurities.Child = _gridSecurities;
        }

        private void GridSecurities_DataError(object sender, DataGridViewDataErrorEventArgs e)
        {
            try
            {
                ServerMaster.SendNewLogMessage(e.ToString(), LogMessageType.Error);
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private string GetSearchFilter()
        {
            string filter = TextBoxSearch.Text;
            return filter == "search..." ? "" : filter;
        }

        private void ApplyFilter(string filter)
        {
            _filteredSecurities.Clear();

            for (int i = 0; i < _securities.Count; i++)
            {
                if (string.IsNullOrEmpty(filter) || _securities[i].Contains(filter, StringComparison.OrdinalIgnoreCase))
                {
                    _filteredSecurities.Add(_securities[i]);
                }
            }

            PaintRows();
        }

        private void PaintRows()
        {
            if (_gridSecurities == null)
            {
                return;
            }

            _isPainting = true;

            _gridSecurities.Rows.Clear();

            List<DataGridViewRow> rows = new List<DataGridViewRow>(_filteredSecurities.Count);

            for (int i = 0; i < _filteredSecurities.Count; i++)
            {
                string name = _filteredSecurities[i];

                DataGridViewRow row = new DataGridViewRow();

                DataGridViewTextBoxCell nameCell = new DataGridViewTextBoxCell();
                nameCell.Value = name;
                row.Cells.Add(nameCell);

                DataGridViewCheckBoxCell checkCell = new DataGridViewCheckBoxCell();
                checkCell.Value = _selected.Contains(name);
                row.Cells.Add(checkCell);

                rows.Add(row);
            }

            _gridSecurities.Rows.AddRange(rows.ToArray());

            _isPainting = false;
        }

        private void SelectAll(bool value)
        {
            if (_securities.Count == 0)
            {
                return;
            }

            if (value)
            {
                for (int i = 0; i < _securities.Count; i++)
                {
                    _selected.Add(_securities[i]);
                }
            }
            else
            {
                _selected.Clear();
            }

            PaintRows();
            UpdateDownloadEnabled();
        }

        private void UpdateDownloadEnabled()
        {
            ButtonDownload.IsEnabled = _securities.Count > 0 && _selected.Count > 0;
        }

        private List<string> GetSelected()
        {
            return new List<string>(_selected);
        }

        private void GridSecurities_CurrentCellDirtyStateChanged(object sender, EventArgs e)
        {
            try
            {
                if (_gridSecurities.IsCurrentCellDirty)
                {
                    _gridSecurities.CommitEdit(DataGridViewDataErrorContexts.Commit);
                }
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void GridSecurities_CellValueChanged(object sender, DataGridViewCellEventArgs e)
        {
            try
            {
                if (_isPainting || e.RowIndex < 0 || e.ColumnIndex != 1)
                {
                    return;
                }

                object nameValue = _gridSecurities.Rows[e.RowIndex].Cells[0].Value;
                object checkValue = _gridSecurities.Rows[e.RowIndex].Cells[1].Value;

                string name = nameValue == null ? null : nameValue.ToString();

                if (string.IsNullOrEmpty(name))
                {
                    return;
                }

                if (checkValue != null && (bool)checkValue)
                {
                    _selected.Add(name);
                }
                else
                {
                    _selected.Remove(name);
                }

                UpdateDownloadEnabled();
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void ComboBoxMode_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            try
            {
                bool range = ComboBoxMode.SelectedItem is FundingUpdateMode && (FundingUpdateMode)ComboBoxMode.SelectedItem == FundingUpdateMode.Range;

                LabelFrom.Visibility = range ? Visibility.Visible : Visibility.Collapsed;
                DatePickerFrom.Visibility = range ? Visibility.Visible : Visibility.Collapsed;
                LabelTo.Visibility = range ? Visibility.Visible : Visibility.Collapsed;
                DatePickerTo.Visibility = range ? Visibility.Visible : Visibility.Collapsed;
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void TextBoxSearch_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
        {
            try
            {
                if (TextBoxSearch.Text == "search...")
                {
                    TextBoxSearch.Text = "";
                }
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void TextBoxSearch_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            try
            {
                ApplyFilter(GetSearchFilter());
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void CheckBoxSelectAll_Checked(object sender, RoutedEventArgs e)
        {
            try { SelectAll(true); }
            catch (Exception error) { ServerMaster.SendNewLogMessage(error.ToString(), LogMessageType.Error); }
        }

        private void CheckBoxSelectAll_Unchecked(object sender, RoutedEventArgs e)
        {
            try { SelectAll(false); }
            catch (Exception error) { ServerMaster.SendNewLogMessage(error.ToString(), LogMessageType.Error); }
        }

        private void ButtonRetry_Click(object sender, RoutedEventArgs e)
        {
            try { LoadInstruments(); }
            catch (Exception error) { ServerMaster.SendNewLogMessage(error.ToString(), LogMessageType.Error); }
        }

        private void ButtonCancel_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Close();
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void ButtonDownload_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                List<string> selected = GetSelected();

                if (selected.Count == 0)
                {
                    return;
                }

                FundingUpdateMode mode = (FundingUpdateMode)ComboBoxMode.SelectedItem;

                DateTime? from = null;
                DateTime? to = null;

                if (mode == FundingUpdateMode.Range)
                {
                    if (DatePickerFrom.SelectedDate == null || DatePickerTo.SelectedDate == null)
                    {
                        return;
                    }

                    from = DatePickerFrom.SelectedDate.Value;
                    to = DatePickerTo.SelectedDate.Value;
                }

                List<FundingUpdateRequest> requests = new List<FundingUpdateRequest>();

                for (int i = 0; i < selected.Count; i++)
                {
                    FundingUpdateRequest request = new FundingUpdateRequest();
                    request.Exchange = _exchange;
                    request.SecurityName = selected[i];
                    request.SecurityClass = "";
                    request.Mode = mode;
                    request.From = from;
                    request.To = to;
                    requests.Add(request);
                }

                if (DownloadRequestedEvent != null)
                {
                    DownloadRequestedEvent(requests);
                }

                Close();
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }
    }
}
