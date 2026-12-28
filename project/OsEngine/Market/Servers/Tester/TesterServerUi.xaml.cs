/*
 *Your rights to use the code are governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 *Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Forms.DataVisualization.Charting;
using System.Windows.Forms.Integration;
using System.Windows.Threading;
using OsEngine.Charts;
using OsEngine.Entity;
using OsEngine.Language;
using OsEngine.Layout;
using OsEngine.Logging;
using OsEngine.Market.FundingLayer;
using OsEngine.Market.FundingLayer.Binance;
using OsEngine.Market.FundingLayer.Bybit;
using OsEngine.Market.FundingLayer.Moex;
using OsEngine.Market.FundingLayer.Shared;
using OsEngine.Themes;
using OsEngine.Wiki;

namespace OsEngine.Market.Servers.Tester
{
    /// <summary>
    /// Interaction logic for TesterServerUi.xaml
    /// Логика взаимодействия для TesterServerUi.xaml
    /// </summary>
    public partial class TesterServerUi
    {
        public TesterServerUi(TesterServer server, Log log)
        {
            InitializeComponent();
            _currentCulture = OsLocalization.CurCulture;
            OsEngine.Layout.StickyBorders.Listen(this);
            _server = server;
            _server.LoadSecurityEvent += _server_LoadSecurityEvent;
            _log = log;

            _server.LoadSecurityTestSettings();
            LabelStatus.Content = _server.ServerStatus;

            _server.ConnectStatusChangeEvent += _server_ConnectStatusChangeEvent;
            log.StartPaint(Host);

            TextBoxStartDepozit.Text = _server.StartPortfolio.ToString(new CultureInfo("ru-RU"));
            TextBoxStartDepozit.TextChanged += TextBoxStartDeposit_TextChanged;

            if (_server.ProfitMarketIsOn == true)
            {
                CheckBoxOnOffMarketPortfolio.IsChecked = true;
            }
            else
            {
                CheckBoxOnOffMarketPortfolio.IsChecked = false;
            }

            ResizeMode = System.Windows.ResizeMode.NoResize;
            HostSecurities.Visibility = Visibility.Hidden;
            Host.Visibility = Visibility.Hidden;
            SliderTo.Visibility = Visibility.Hidden;
            SliderFrom.Visibility = Visibility.Hidden;
            TextBoxFrom.Visibility = Visibility.Hidden;
            TextBoxTo.Visibility = Visibility.Hidden;
            LabelFrom.Visibility = Visibility.Hidden;
            LabelTo.Visibility = Visibility.Hidden;
            TextBoxStartDepozit.Visibility = Visibility.Hidden;
            ComboBoxDataType.Visibility = Visibility.Hidden;
            ComboBoxSets.Visibility = Visibility.Hidden;
            Height = 130;
            Width = 670;

            if (_server.ServerStatus == ServerConnectStatus.Disconnect)
            {
                ButtonStartTest.Content = OsLocalization.Market.Label134;
                ButtonStartTest.IsEnabled = false;
            }
            else
            {
                ButtonStartTest.Content = OsLocalization.Market.Button2;
                ButtonStartTest.IsEnabled = true;
            }

            _server.TestingStartEvent += _server_TestingStartEvent;
            _server.SecuritiesChangeEvent += _server_SecuritiesChangeEvent;
            _server.TestRegimeChangeEvent += _server_TestRegimeChangeEvent;
            _server.TestingFastEvent += _server_TestingFastEvent;
            _server.DividendPaymentsChangedEvent += _server_DividendPaymentsChangedEvent;

            CreateGrid();
            PaintGrid();

            TextBoxFrom.TextChanged += TextBoxFrom_TextChanged;
            TextBoxTo.TextChanged += TextBoxTo_TextChanged;

            TextBoxMarketSlippage.Text = _server.MarketSlippageSteps.ToString(CultureInfo.InvariantCulture);
            TextBoxMarketSlippage.LostFocus += TextBoxMarketSlippage_LostFocus;

            TextBoxSlippageSimpleOrder.Text = _server.SlippageToSimpleOrder.ToString(new CultureInfo("ru-RU"));
            TextBoxSlippageSimpleOrder.TextChanged += TextBoxSlippageSimpleOrderTextChanged;

            TextBoxSlippageStop.Text = _server.SlippageToStopOrder.ToString(new CultureInfo("ru-RU"));
            TextBoxSlippageStop.TextChanged += TextBoxSlippageStop_TextChanged;

            if (_server.SlippageToStopOrder == 0)
            {
                CheckBoxSlippageStopOff.IsChecked = true;
            }
            else
            {
                CheckBoxSlippageStopOn.IsChecked = true;
            }

            if (_server.SlippageToSimpleOrder == 0)
            {
                CheckBoxSlippageLimitOff.IsChecked = true;
            }
            else
            {
                CheckBoxSlippageLimitOn.IsChecked = true;
            }

            ComboBoxOrderActivationType.Items.Add(OrderExecutionType.Touch.ToString());
            ComboBoxOrderActivationType.Items.Add(OrderExecutionType.Intersection.ToString());
            ComboBoxOrderActivationType.Items.Add(OrderExecutionType.FiftyFifty.ToString());
            ComboBoxOrderActivationType.SelectedItem = _server.OrderExecutionType.ToString();
            ComboBoxOrderActivationType.SelectionChanged += ComboBoxOrderActivationType_SelectionChanged;

            // progress bar/прогресс бар

            server.TestingNewSecurityEvent += server_TestingNewSecurityEvent;

            ProgressBar.Maximum = (_server.TimeMax - DateTime.MinValue).TotalMinutes;
            ProgressBar.Minimum = (_server.TimeMin - DateTime.MinValue).TotalMinutes;
            ProgressBar.Value = (_server.TimeNow - DateTime.MinValue).TotalMinutes;

            Closing += TesterServerUi_Closing;

            // chart/чарт

            CreateChart();

            PaintProfitOnChart();

            Resize();

            _chartActive = true;

            _server.NewCurrentValue += _server_NewCurrentValue;

            List<string> sets = _server.Sets;

            // clearing

            CreateClearingGrid();
            PaintClearingGrid();

            // non trade periods

            CreateNonTradePeriodsGrid();
            PaintNonTradePeriodsGrid();

            // sets

            for (int i = 0; sets != null && sets.Count != 0 && i < sets.Count; i++)
            {
                ComboBoxSets.Items.Add(sets[i]);
            }
            if (!string.IsNullOrEmpty(_server.ActiveSet))
            {
                string activeSetName = Path.GetFileName(_server.ActiveSet);

                if (activeSetName.StartsWith("Set_"))
                {
                    activeSetName = activeSetName.Substring("Set_".Length);
                }

                ComboBoxSets.SelectedItem = activeSetName;
            }

            ComboBoxSets.SelectionChanged += ComboBoxSets_SelectionChanged;

            CheckBoxRemoveTrades.IsChecked = _server.RemoveTradesFromMemory;
            CheckBoxRemoveTrades.Click += CheckBoxRemoveTrades_Click;

            // dividends

            CreateDividendsGrid();
            PaintDividendsGrid();

            if (_server.DividendsIsOn)
            {
                CheckBoxDividendsIsOn.IsChecked = true;
            }
            else
            {
                CheckBoxDividendsIsOn.IsChecked = false;
            }

            CheckBoxDividendsIsOn.Click += CheckBoxDividendsIsOn_Click;

            // margin and taxes

            _server.MarginPaymentsChangedEvent += _server_MarginPaymentsChangedEvent;
            _server.TaxPaymentsChangedEvent += _server_TaxPaymentsChangedEvent;

            CreateMarginGrids();
            PaintMarginPaymentsGrid();

            ComboBoxMarginRegime.Items.Add("Off");
            ComboBoxMarginRegime.Items.Add("Summ");
            ComboBoxMarginRegime.Items.Add("Percent");
            ComboBoxMarginRegime.SelectedItem = _server.MarginRegime;
            ComboBoxMarginRegime.SelectionChanged += ComboBoxMarginRegime_SelectionChanged;

            UpdateMarginSettingsGrid();

            CreateTaxGrids();
            PaintTaxPaymentsGrid();

            CheckBoxTaxesIsOn.IsChecked = _server.TaxesIsOn;
            CheckBoxTaxesIsOn.Click += CheckBoxTaxesIsOn_Click;

            InitFundingTabs();

            ButtonHelpDividends.Click += ButtonHelpDividends_Click;
            ButtonHelpMargin.Click += ButtonHelpMargin_Click;
            ButtonHelpTaxes.Click += ButtonHelpTaxes_Click;
            ButtonHelpDataType.Click += ButtonHelpDataType_Click;

            // data for test

            ComboBoxDataType.Items.Add(TesterDataType.Candle);
            ComboBoxDataType.Items.Add(TesterDataType.TickAllCandleState);
            ComboBoxDataType.Items.Add(TesterDataType.TickOnlyReadyCandle);
            ComboBoxDataType.Items.Add(TesterDataType.MarketDepthAllCandleState);
            ComboBoxDataType.Items.Add(TesterDataType.MarketDepthOnlyReadyCandle);
            ComboBoxDataType.SelectedItem = _server.TypeTesterData;
            ComboBoxDataType.SelectionChanged += ComboBoxDataType_SelectionChanged;

            CheckDataTypeMatch();

            TextBoxDataPath.Text = _server.PathToFolder;
            ComboBoxDataSourceType.Items.Add(TesterSourceDataType.Folder);
            ComboBoxDataSourceType.Items.Add(TesterSourceDataType.Set);
            ComboBoxDataSourceType.SelectedItem = _server.SourceDataType;
            ComboBoxDataSourceType.SelectionChanged += ComboBoxDataSourceType_SelectionChanged;

            ButtonSynchronizer.Content = OsLocalization.Market.Button1;
            Title = OsLocalization.Market.TitleTester;
            Label21.Content = OsLocalization.Market.Label21;
            Label29.Header = OsLocalization.Market.Label29;
            Label30.Header = OsLocalization.Market.Label30;
            Label31.Header = OsLocalization.Market.Label31;
            Label23.Header = OsLocalization.Market.Label23;
            Label24.Content = OsLocalization.Market.Label24;
            Label25.Content = OsLocalization.Market.Label25;
            LabelFrom.Content = OsLocalization.Market.Label26;
            LabelTo.Content = OsLocalization.Market.Label27;
            Label28.Content = OsLocalization.Market.Label28;
            ButtonSetDataFromPath.Content = OsLocalization.Market.ButtonSetFolder;
            Label32.Content = OsLocalization.Market.Label32;
            Label33.Content = OsLocalization.Market.Label33;
            Label34.Content = OsLocalization.Market.Label34;
            LabelMarketSlippage.Content = OsLocalization.ConvertToLocString("Eng:Market slippage steps_Ru:Market проскальзывание шаги_");
            CheckBoxSlippageLimitOff.Content = OsLocalization.Market.Label35;
            CheckBoxSlippageStopOff.Content = OsLocalization.Market.Label35;
            CheckBoxSlippageLimitOn.Content = OsLocalization.Market.Label36;
            CheckBoxSlippageStopOn.Content = OsLocalization.Market.Label36;
            CheckBoxOnOffMarketPortfolio.Content = OsLocalization.Market.Label39;
            Label40.Content = OsLocalization.Market.Label40;
            LabelClearing.Content = OsLocalization.Market.Label150;
            LabelNonTradePeriod.Content = OsLocalization.Market.Label151;
            LabelOrderActivationType.Content = OsLocalization.Market.Label148;
            ButtonNextPos.Content = OsLocalization.Market.Label62;
            ButtonGoTo.Content = OsLocalization.Market.Label63;
            CheckBoxRemoveTrades.Content = OsLocalization.Market.Label130;
            LabelTabItemAccrualsAndCharge.Header = OsLocalization.Market.LabelAccrualsAndCharges;
            LabelTabItemDividends.Header = OsLocalization.Market.LabelTabItemDividends;
            CheckBoxDividendsIsOn.Content = OsLocalization.Market.LabelDividendsIsOn;
            ButtonOpenDataBaseDividends.Content = OsLocalization.Market.Label337;
            ButtonDivsUpdateBase.Content = OsLocalization.Market.Label338;
            LabelTabItemMargin.Header = OsLocalization.Market.LabelTabItemMargin;
            LabelTabItemTaxes.Header = OsLocalization.Market.LabelTabItemTaxes;
            LabelMarginRegime.Content = OsLocalization.Market.LabelMarginRegime;
            CheckBoxTaxesIsOn.Content = OsLocalization.Market.LabelDividendsIsOn;

            if (InteractiveInstructions.TesterLightPosts.AllInstructionsInClass == null
             || InteractiveInstructions.TesterLightPosts.AllInstructionsInClass.Count == 0)
            {
                ButtonTesterServer.Visibility = Visibility.Visible;
            }

            StartButtonBlinkAnimation();

            Thread worker = new Thread(SecuritiesGridPainterWorkerPlace);
            worker.Start();

            Thread barUpdater = new Thread(UpdaterProgressBarThreadArea);
            barUpdater.CurrentCulture = new CultureInfo("ru-RU");
            barUpdater.IsBackground = true;
            barUpdater.Start();

            Thread profitChartUpdater = new Thread(ResizeWorker);
            profitChartUpdater.Start();

            Thread dividendsGridUpdater = new Thread(DividendsGridPainterWorkerPlace);
            dividendsGridUpdater.IsBackground = true;
            dividendsGridUpdater.Start();

            this.Activate();
            this.Focus();

            if (server.GuiIsOpenFullSettings)
            {
                ButtonSynchronizer_Click(null, null);
            }

            GlobalGUILayout.Listen(this, "testerServerGui");

            _timerTextBoxFrom = new System.Windows.Forms.Timer();
            _timerTextBoxFrom.Interval = 2000;
            _timerTextBoxFrom.Tick += _timer_TextBoxFrom;

            _timerTextBoxTo = new System.Windows.Forms.Timer();
            _timerTextBoxTo.Interval = 2000;
            _timerTextBoxTo.Tick += _timer_TextBoxTo;
        }

        private DispatcherTimer _blinkTimer;
        private int _blinkCount;
        private bool _isGreenVisible = true;

        private void StartButtonBlinkAnimation()
        {
            try
            {
                _blinkTimer = new DispatcherTimer();
                _blinkTimer.Interval = TimeSpan.FromMilliseconds(300);
                _blinkTimer.Tick += _blinkTimer_Tick;
                _blinkTimer.Start();
            }
            catch (Exception ex)
            {
                ServerMaster.SendNewLogMessage(ex.ToString(), Logging.LogMessageType.Error);
            }
        }

        private void _blinkTimer_Tick(object sender, EventArgs e)
        {
            if (_blinkTimer == null)
            {
                return;
            }

            try
            {
                if (_blinkCount >= 20)
                {
                    _blinkTimer.Stop();
                    PostGreenTesterServer.Opacity = 1;
                    PostWhiteTesterServer.Opacity = 0;
                    return;
                }

                if (_isGreenVisible)
                {
                    PostGreenTesterServer.Opacity = 0;
                    PostWhiteTesterServer.Opacity = 1;
                }
                else
                {
                    PostGreenTesterServer.Opacity = 1;
                    PostWhiteTesterServer.Opacity = 0;
                }

                _isGreenVisible = !_isGreenVisible;
                _blinkCount++;
            }
            catch (Exception ex)
            {
                ServerMaster.SendNewLogMessage(ex.ToString(), Logging.LogMessageType.Error);
                if (_blinkTimer != null)
                {
                    _blinkTimer.Stop();
                }
            }
        }

        private System.Windows.Forms.Timer _timerTextBoxFrom;

        private System.Windows.Forms.Timer _timerTextBoxTo;

        private CultureInfo _currentCulture;

        private void TesterServerUi_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            try
            {
                _uiIsClosed = true;

                if (_blinkTimer != null)
                {
                    _blinkTimer.Stop();
                    _blinkTimer.Tick -= _blinkTimer_Tick;
                    _blinkTimer = null;
                }

                TextBoxStartDepozit.TextChanged -= TextBoxStartDeposit_TextChanged;
                TextBoxFrom.TextChanged -= TextBoxFrom_TextChanged;
                TextBoxTo.TextChanged -= TextBoxTo_TextChanged;
                TextBoxMarketSlippage.LostFocus -= TextBoxMarketSlippage_LostFocus;
                TextBoxSlippageSimpleOrder.TextChanged -= TextBoxSlippageSimpleOrderTextChanged;
                TextBoxSlippageStop.TextChanged -= TextBoxSlippageStop_TextChanged;
                ComboBoxSets.SelectionChanged -= ComboBoxSets_SelectionChanged;
                ComboBoxDataType.SelectionChanged -= ComboBoxDataType_SelectionChanged;
                ComboBoxDataSourceType.SelectionChanged -= ComboBoxDataSourceType_SelectionChanged;
                ComboBoxOrderActivationType.SelectionChanged -= ComboBoxOrderActivationType_SelectionChanged;
                SliderFrom.ValueChanged -= SliderFrom_ValueChanged;
                SliderTo.ValueChanged -= SliderTo_ValueChanged;

                ButtonStartTest.Click -= buttonStartTest_Click;
                ButtonFast.Click -= buttonFast_Click;
                ButtonNextCandle.Click -= buttonNextCandle_Click;
                ButtonPausePlay.Click -= buttonPausePlay_Click;
                ButtonSynchronizer.Click -= ButtonSynchronizer_Click;
                ButtonGoTo.Click -= ButtonGoTo_Click;
                ButtonNextPos.Click -= ButtonNextPos_Click;
                ButtonTesterServer.Click -= ButtonTesterServer_Click;
                ButtonSetDataFromPath.Click -= ButtonSetDataFromPath_Click;

                CheckBoxOnOffMarketPortfolio.Click -= CheckBoxOnOffMarketPortfolio_Checked;
                CheckBoxRemoveTrades.Click -= CheckBoxRemoveTrades_Click;
                CheckBoxDividendsIsOn.Click -= CheckBoxDividendsIsOn_Click;
                CheckBoxTaxesIsOn.Click -= CheckBoxTaxesIsOn_Click;
                ComboBoxMarginRegime.SelectionChanged -= ComboBoxMarginRegime_SelectionChanged;
                ButtonHelpDividends.Click -= ButtonHelpDividends_Click;
                ButtonHelpMargin.Click -= ButtonHelpMargin_Click;
                ButtonHelpTaxes.Click -= ButtonHelpTaxes_Click;
                ButtonHelpDataType.Click -= ButtonHelpDataType_Click;
                CheckBoxSlippageLimitOff.Checked -= CheckBoxSlippageLimitOff_Checked;
                CheckBoxSlippageLimitOn.Checked -= CheckBoxSlippageLimitOn_Checked;
                CheckBoxSlippageStopOff.Checked -= CheckBoxSlippageStopOff_Checked;
                CheckBoxSlippageStopOn.Checked -= CheckBoxSlippageStopOn_Checked;

                if (_server != null)
                {
                    _server.ConnectStatusChangeEvent -= _server_ConnectStatusChangeEvent;
                    _server.NewCurrentValue -= _server_NewCurrentValue;
                    _server.TestingStartEvent -= _server_TestingStartEvent;
                    _server.SecuritiesChangeEvent -= _server_SecuritiesChangeEvent;
                    _server.TestRegimeChangeEvent -= _server_TestRegimeChangeEvent;
                    _server.TestingFastEvent -= _server_TestingFastEvent;
                    _server.DividendPaymentsChangedEvent -= _server_DividendPaymentsChangedEvent;
                    _server.FundingRecordsChangedEvent -= _server_FundingRecordsChangedEvent;
                    _server.MarginPaymentsChangedEvent -= _server_MarginPaymentsChangedEvent;
                    _server.TaxPaymentsChangedEvent -= _server_TaxPaymentsChangedEvent;
                    _server.LoadSecurityEvent -= _server_LoadSecurityEvent;
                }

                DeleteMarginAndTaxGrids();
                DeleteFundingGrids();

                DeleteSecuritiesGrid();
                DeleteClearingGrid();
                DeleteNonTradePeriodsGrid();

                if (_chartReport != null)
                {
                    try
                    {
                        HostPortfolio.Child = null;
                        _chartReport.Series.Clear();
                        _chartReport.ChartAreas.Clear();
                        _chartReport.Dispose();
                    }
                    catch (Exception ex)
                    {
                        ServerMaster.SendNewLogMessage(ex.ToString(), LogMessageType.Error);
                    }
                    _chartReport = null;
                }

                if (_log != null)
                {
                    _log.StopPaint();
                }
                Host.Child = null;

                _timerTextBoxFrom?.Stop();
                _timerTextBoxFrom.Tick -= _timer_TextBoxFrom;
                _timerTextBoxFrom = null;

                _timerTextBoxTo?.Stop();
                _timerTextBoxTo.Tick -= _timer_TextBoxTo;
                _timerTextBoxTo = null;

                _server = null;
                _log = null;

                Closing -= TesterServerUi_Closing;
            }
            catch (Exception ex)
            {
                try
                {
                    _server?.SendLogMessage(ex.ToString(), LogMessageType.Error);
                }
                catch
                {
                    // ignore
                }
            }
        }

        private void CheckBoxRemoveTrades_Click(object sender, RoutedEventArgs e)
        {
            _server.RemoveTradesFromMemory = CheckBoxRemoveTrades.IsChecked.Value;
        }

        private void ComboBoxDataSourceType_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            TesterSourceDataType sourceDataType;
            Enum.TryParse(ComboBoxDataSourceType.SelectedItem.ToString(), out sourceDataType);
            _server.SourceDataType = sourceDataType;
        }

        private void ComboBoxDataType_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            TesterDataType type;
            Enum.TryParse(ComboBoxDataType.SelectedItem.ToString(), out type);
            _server.TypeTesterData = type;
            _server.Save();

            CheckDataTypeMatch();
            PaintGrid();
        }

        private void ComboBoxSets_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            _server.SetNewSet(ComboBoxSets.SelectedItem.ToString());
            PaintGrid();
        }

        private void UpdaterProgressBarThreadArea()
        {
            while (true)
            {
                Thread.Sleep(100);

                if (_uiIsClosed)
                {
                    return;
                }

                ChangeProgressBar();
            }
        }

        private void ChangeProgressBar()
        {
            try
            {
                if (!ProgressBar.Dispatcher.CheckAccess())
                {
                    ProgressBar.Dispatcher.Invoke(ChangeProgressBar);
                    return;
                }


                if (_server == null)
                {
                    return;
                }
                ProgressBar.Value = (_server.TimeNow - DateTime.MinValue).TotalMinutes;
            }
            catch (Exception error)
            {
                try
                {
                    _server.SendLogMessage(error.ToString(), LogMessageType.Error);
                }
                catch
                {
                    // ignore
                }
            }
        }

        private void TextBoxMarketSlippage_LostFocus(object sender, RoutedEventArgs e)
        {
            try
            {
                int steps;
                if (int.TryParse(TextBoxMarketSlippage.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out steps) && steps >= 0)
                {
                    _server.MarketSlippageSteps = steps;
                }

                TextBoxMarketSlippage.Text = _server.MarketSlippageSteps.ToString(CultureInfo.InvariantCulture);
            }
            catch (Exception error)
            {
                _server?.SendLogMessage(error.ToString(), LogMessageType.Error);
                if (_server != null)
                {
                    TextBoxMarketSlippage.Text = _server.MarketSlippageSteps.ToString(CultureInfo.InvariantCulture);
                }
            }
        }

        private void TextBoxSlippageSimpleOrderTextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            try
            {
                _server.SlippageToSimpleOrder = Convert.ToInt32(TextBoxSlippageSimpleOrder.Text);
                _server.Save();
            }
            catch (Exception)
            {
                TextBoxSlippageSimpleOrder.Text = _server.SlippageToSimpleOrder.ToString(new CultureInfo("ru-RU"));
                // ignore
            }

        }

        private void TextBoxStartDeposit_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            try
            {
                _server.StartPortfolio = TextBoxStartDepozit.Text.ToDecimal();
                _server.Save();
            }
            catch (Exception)
            {
                TextBoxStartDepozit.Text = _server.StartPortfolio.ToString(new CultureInfo("ru-RU"));
                // ignore
            }
        }

        private void TextBoxSlippageStop_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            try
            {
                _server.SlippageToStopOrder = Convert.ToInt32(TextBoxSlippageStop.Text);
                _server.Save();
            }
            catch (Exception)
            {
                TextBoxSlippageStop.Text = _server.SlippageToStopOrder.ToString(new CultureInfo("ru-RU"));
                // ignore
            }
        }

        #region Server

        private TesterServer _server;

        private Log _log;

        private void _server_ConnectStatusChangeEvent(string status)
        {
            if (_uiIsClosed || _server == null) { return; }
            if (!LabelStatus.Dispatcher.CheckAccess())
            {
                LabelStatus.Dispatcher.Invoke(new Action<string>(_server_ConnectStatusChangeEvent), status);
                return;
            }
            LabelStatus.Content = status;

            if (_server.ServerStatus == ServerConnectStatus.Disconnect)
            {
                ButtonStartTest.Content = OsLocalization.Market.Label134;
                ButtonStartTest.IsEnabled = false;
            }
            else
            {
                ButtonStartTest.Content = OsLocalization.Market.Button2;
                ButtonStartTest.IsEnabled = true;
            }
        }

        private void _server_SecuritiesChangeEvent(List<Security> securities)
        {
            _needToRePaintGrid = true;

            if (Label25.Dispatcher.CheckAccess() == false)
            {
                Label25.Dispatcher.Invoke(new Action(CheckDataTypeMatch));
            }
            else
            {
                CheckDataTypeMatch();
            }
        }

        private void _server_TestingStartEvent()
        {
            if (_uiIsClosed || _server == null) { return; }
            _chartActive = true;
            CreateChart();
            PaintPausePlayButtonByActualServerState();
        }

        private void server_TestingNewSecurityEvent()
        {
            _needToRePaintGrid = true;
        }

        private void _server_TestRegimeChangeEvent(TesterRegime regime)
        {
            if (_uiIsClosed || _server == null) { return; }
            PaintPausePlayButtonByActualServerState();
        }

        private void _server_TestingFastEvent()
        {
            if (_uiIsClosed || _server == null) { return; }
            PaintPausePlayButtonByActualServerState();
        }

        #endregion

        #region Block button start on connect securities

        private void _server_LoadSecurityEvent()
        {
            _lastTimeConnectSecurity = DateTime.Now;

            if (_buttonStartLockerThread == null)
            {
                _buttonStartLockerThread = new Thread(ButtonStartThreadWorkArea);
                _buttonStartLockerThread.Start();
            }
        }

        private Thread _buttonStartLockerThread;

        private DateTime _lastTimeConnectSecurity;

        private void ButtonStartThreadWorkArea()
        {
            while (true)
            {
                try
                {
                    Thread.Sleep(1000);

                    if (_uiIsClosed)
                    {
                        return;
                    }

                    if (_lastTimeConnectSecurity.AddSeconds(5) > DateTime.Now)
                    {
                        BlockButtonStartTests();
                    }
                    else
                    {
                        UnblockButtonStartTests();
                        _buttonStartLockerThread = null;
                        return;
                    }
                }
                catch (Exception e)
                {
                    _server.SendLogMessage(e.ToString(), LogMessageType.Error);
                }
            }
        }

        private void BlockButtonStartTests()
        {
            try
            {
                if (ButtonStartTest.Dispatcher.CheckAccess() == false)
                {
                    ButtonStartTest.Dispatcher.Invoke(BlockButtonStartTests);
                    return;
                }

                if (ButtonStartTest.Content.ToString() == OsLocalization.Market.Button2)
                {
                    ButtonStartTest.Content = OsLocalization.Market.Label132 + ".";
                    ButtonStartTest.IsEnabled = false;
                    return;
                }

                int pointsCount = ButtonStartTest.Content.ToString().Split('.').Length;

                if (pointsCount > 5)
                {
                    ButtonStartTest.Content = OsLocalization.Market.Label132 + ".";
                }
                else
                {
                    ButtonStartTest.Content = ButtonStartTest.Content + ".";
                }
            }
            catch (Exception e)
            {
                _server.SendLogMessage(e.ToString(), LogMessageType.Error);
            }
        }

        private void UnblockButtonStartTests()
        {
            try
            {
                if (ButtonStartTest.Dispatcher.CheckAccess() == false)
                {
                    ButtonStartTest.Dispatcher.Invoke(UnblockButtonStartTests);
                    return;
                }

                ButtonStartTest.Content = OsLocalization.Market.Button2;
                ButtonStartTest.IsEnabled = true;
            }
            catch (Exception e)
            {
                _server.SendLogMessage(e.ToString(), LogMessageType.Error);
            }
        }

        #endregion

        #region Button handlers

        private void buttonFast_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                _server.TestingFastOnOff();
            }
            catch (Exception error)
            {
                _server?.SendLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void buttonPausePlay_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                _server.TestingPausePlay();
            }
            catch (Exception error)
            {
                _server?.SendLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void PaintPausePlayButtonByActualServerState()
        {
            if (ButtonPausePlay.Dispatcher.CheckAccess() == false)
            {
                ButtonPausePlay.Dispatcher.Invoke(PaintPausePlayButtonByActualServerState);
                return;
            }

            TesterRegime regime = _server.TesterRegime;

            if (regime == TesterRegime.Play ||
                regime == TesterRegime.PlusOne)
            {
                ButtonPausePlay.Content = "| |";
            }
            else if (regime == TesterRegime.Pause)
            {
                ButtonPausePlay.Content = ">";
            }
        }

        private void buttonNextCandle_Click(object sender, RoutedEventArgs e)
        {
            _server.TestingPlusOne();
        }

        private void ButtonNextPos_Click(object sender, RoutedEventArgs e)
        {
            _server.ToNextPositionActionTestingFast();
        }

        private GoToUi _goToUi;

        private void ButtonGoTo_Click(object sender, RoutedEventArgs e)
        {
            DateTime timeStart = _server.TimeStart;
            DateTime timeEnd = _server.TimeEnd;

            if ((timeEnd - timeStart).TotalDays <= 0)
            {
                ServerMaster.SendNewLogMessage(OsLocalization.Market.Label376, LogMessageType.Error);
                CustomMessageBoxUi ui = new CustomMessageBoxUi(OsLocalization.Market.Label376);
                ui.ShowDialog();
                return;
            }

            if (_goToUi == null)
            {
                _goToUi = new GoToUi(timeStart, timeEnd, _server.TimeNow);

                _goToUi.Closing += (a, b) =>
                {
                    if (_goToUi.IsChange)
                    {
                        _server.ToDateTimeTestingFast(_goToUi.TimeGoTo);
                    }

                    _goToUi = null;
                };

                _goToUi.Show();
                _goToUi.SetLocation(this.Left + this.Width, this.Top);
            }
            else
            {
                _goToUi.Activate();
            }
        }

        private void buttonStartTest_Click(object sender, RoutedEventArgs e)
        {
            if (_server.TimeStart == DateTime.MinValue)
            {
                CustomMessageBoxUi ui = new CustomMessageBoxUi(OsLocalization.Market.Label133);
                ui.ShowDialog();

                return;
            }

            if (StrictSpecs.IsChecked)
            {
                List<string> issues = OsEngine.MCP.Modules.SpecValidation.Errors(_server.Securities, _server.GetMissingSpecFields());
                if (issues.Count > 0)
                {
                    System.Windows.MessageBox.Show(string.Join(Environment.NewLine, issues), "SecuritiesSettings.txt");
                    return;
                }
            }

            Thread worker = new Thread(_server.TestingStart);
            worker.CurrentCulture = new CultureInfo("ru-RU");
            worker.IsBackground = true;
            worker.Start();
            ButtonPausePlay.Content = "| |";
        }

        private void ButtonSynchronizer_Click(object sender, RoutedEventArgs e)
        {
            if (HostSecurities.Visibility == Visibility.Hidden)
            {
                // if need to expand the form/ если нужно раскрывать форму
                Height = 600;
                Width = 815;
                HostSecurities.Visibility = Visibility.Visible;
                Host.Visibility = Visibility.Visible;
                SliderFrom.Visibility = Visibility.Visible;
                SliderTo.Visibility = Visibility.Visible;
                TextBoxFrom.Visibility = Visibility.Visible;
                TextBoxTo.Visibility = Visibility.Visible;
                LabelFrom.Visibility = Visibility.Visible;
                LabelTo.Visibility = Visibility.Visible;
                TextBoxStartDepozit.Visibility = Visibility.Visible;
                ResizeMode = System.Windows.ResizeMode.CanResize;
                ComboBoxDataType.Visibility = Visibility.Visible;
                ComboBoxSets.Visibility = Visibility.Visible;
                _server.GuiIsOpenFullSettings = true;
            }
            else
            {
                ResizeMode = System.Windows.ResizeMode.NoResize;
                // if need to hide / если нужно прятать
                HostSecurities.Visibility = Visibility.Hidden;
                Host.Visibility = Visibility.Hidden;
                SliderTo.Visibility = Visibility.Hidden;
                SliderFrom.Visibility = Visibility.Hidden;
                TextBoxFrom.Visibility = Visibility.Hidden;
                TextBoxTo.Visibility = Visibility.Hidden;
                LabelFrom.Visibility = Visibility.Hidden;
                LabelTo.Visibility = Visibility.Hidden;
                TextBoxStartDepozit.Visibility = Visibility.Hidden;
                ComboBoxDataType.Visibility = Visibility.Hidden;
                ComboBoxSets.Visibility = Visibility.Hidden;
                Height = 130;
                Width = 670;
                _server.GuiIsOpenFullSettings = false;
            }
        }

        #endregion

        #region Chart

        private void ResizeWorker()
        {
            while (true)
            {
                try
                {
                    Thread.Sleep(3000);

                    if (_uiIsClosed)
                    {
                        return;
                    }

                    if (_needToUpdateChartValue == false)
                    {
                        continue;
                    }

                    _needToUpdateChartValue = false;

                    PaintProfitOnChart();
                    Resize();

                }
                catch (Exception ex)
                {
                    _server?.SendLogMessage(ex.ToString(), LogMessageType.Error);
                }
            }
        }

        private Chart _chartReport;

        private void CreateChart()
        {
            if (!HostPortfolio.Dispatcher.CheckAccess())
            {
                HostPortfolio.Dispatcher.Invoke(CreateChart);
                return;
            }

            _chartReport = new Chart();
            ChartHostSafety.Attach(HostPortfolio, _chartReport);

            _chartReport.Series.Clear();
            _chartReport.ChartAreas.Clear();

            ChartArea areaLineProfit = new ChartArea("ChartAreaProfit");
            areaLineProfit.Position.Height = 70;
            areaLineProfit.Position.Width = 100;
            areaLineProfit.Position.Y = 0;
            areaLineProfit.CursorX.IsUserSelectionEnabled = false;
            areaLineProfit.CursorX.IsUserEnabled = false;
            areaLineProfit.AxisX.Enabled = AxisEnabled.False;

            _chartReport.ChartAreas.Add(areaLineProfit);

            Series profit = new Series("SeriesProfit");

            profit.ChartType = SeriesChartType.Line;
            profit.Color = Themes.ThemeManager.GetColorWinForms("ChartEquityColor");
            profit.YAxisType = AxisType.Secondary;
            profit.ChartArea = "ChartAreaProfit";
            profit.ShadowOffset = Themes.ThemeManager.GetChartSeriesShadow();
            _chartReport.Series.Add(profit);

            ChartArea areaLineProfitBar = new ChartArea("ChartAreaProfitBar");
            areaLineProfitBar.AlignWithChartArea = "ChartAreaProfit";
            areaLineProfitBar.Position.Height = 30;
            areaLineProfitBar.Position.Width = 100;
            areaLineProfitBar.Position.Y = 70;
            areaLineProfitBar.AxisX.Enabled = AxisEnabled.False;


            _chartReport.ChartAreas.Add(areaLineProfitBar);

            Series profitBar = new Series("SeriesProfitBar");
            profitBar.ChartType = SeriesChartType.Column;
            profitBar.YAxisType = AxisType.Secondary;
            profitBar.ChartArea = "ChartAreaProfitBar";
            profitBar.ShadowOffset = Themes.ThemeManager.GetChartSeriesShadow();
            _chartReport.Series.Add(profitBar);

            _chartReport.BackColor = Themes.ThemeManager.GetColorWinForms("ChartBackColor");

            for (int i = 0; _chartReport.ChartAreas != null && i < _chartReport.ChartAreas.Count; i++)
            {
                _chartReport.ChartAreas[i].BackColor = Themes.ThemeManager.GetColorWinForms("ChartBackColor");
                _chartReport.ChartAreas[i].BorderColor = Themes.ThemeManager.GetColorWinForms("ChartBorderColor");
                _chartReport.ChartAreas[i].CursorY.LineColor = Themes.ThemeManager.GetColorWinForms("ChartTextColor");
                _chartReport.ChartAreas[i].CursorX.LineColor = Themes.ThemeManager.GetColorWinForms("ChartTextColor");
                _chartReport.ChartAreas[i].AxisX.TitleForeColor = Themes.ThemeManager.GetColorWinForms("ChartTextColor");

                foreach (var axe in _chartReport.ChartAreas[i].Axes)
                {
                    axe.LabelStyle.ForeColor = Themes.ThemeManager.GetColorWinForms("ChartTextColor");
                    axe.LabelStyle.Font = Themes.ThemeManager.GetChartAxisFont();

                    // значения осей — не больше двух знаков после запятой
                    axe.LabelStyle.Format = "0.##";
                }
            }

        }

        private void PaintProfitOnChart()
        {
            try
            {
                if (_chartReport == null)
                {
                    return;
                }

                List<decimal> portfolio = _server.ProfitArray;

                if (portfolio == null || portfolio.Count == 0)
                {
                    return;
                }

                if (_chartReport.InvokeRequired)
                {
                    _chartReport.Invoke(new Action(PaintProfitOnChart));
                    return;
                }

                _chartReport.Series[0].Points.ClearFast();
                _chartReport.Series[1].Points.ClearFast();

                for (int i = 0; i < portfolio.Count; i++)
                {
                    if (portfolio[i] != 0)
                    {
                        _chartReport.Series[0].Points.AddXY(i, portfolio[i]);

                        if (i == 0)
                        {
                            _chartReport.Series[1].Points.AddXY(i, portfolio[i] - _server.StartPortfolio);
                            continue;
                        }

                        _chartReport.Series[1].Points.AddXY(i, portfolio[i] - portfolio[i - 1]);

                        if (portfolio[i] - portfolio[i - 1] > 0)
                        {
                            _chartReport.Series[1].Points[_chartReport.Series[1].Points.Count - 1].Color = Themes.ThemeManager.GetColorWinForms("ChartBarPlusColor");
                        }
                        else
                        {
                            _chartReport.Series[1].Points[_chartReport.Series[1].Points.Count - 1].Color = Themes.ThemeManager.GetColorWinForms("ChartBarMinusColor");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _server.SendLogMessage(ex.ToString(), LogMessageType.Error);
                return;
            }
        }

        private void PaintLastPointOnChart()
        {
            try
            {
                if (_chartReport.InvokeRequired)
                {
                    _chartReport.Invoke(new Action(PaintLastPointOnChart));
                    return;
                }

                if (_server == null)
                {
                    return;
                }

                List<decimal> portfolio = _server.ProfitArray;

                if (portfolio.Count == 0)
                {
                    return;
                }

                if (portfolio.Count != 0)
                {
                    _chartReport.Series[0].Points.AddXY(_chartReport.Series[0].Points.Count, portfolio[portfolio.Count - 1]);

                    if (portfolio.Count == 1)
                    {
                        _chartReport.Series[1].Points.AddXY(_chartReport.Series[1].Points.Count, portfolio[0] - 1000000);
                        return;
                    }

                    _chartReport.Series[1].Points.AddXY(_chartReport.Series[1].Points.Count, portfolio[portfolio.Count - 1] - portfolio[portfolio.Count - 1 - 1]);

                    if (portfolio[portfolio.Count - 1] - portfolio[portfolio.Count - 1 - 1] > 0)
                    {
                        _chartReport.Series[1].Points[_chartReport.Series[1].Points.Count - 1].Color = Themes.ThemeManager.GetColorWinForms("ChartBarPlusColor");
                    }
                    else
                    {
                        _chartReport.Series[1].Points[_chartReport.Series[1].Points.Count - 1].Color = Themes.ThemeManager.GetColorWinForms("ChartBarMinusColor");
                    }
                }

                if (_chartReport.ChartAreas[0] != null && _chartReport.ChartAreas[0].AxisX.ScrollBar.IsVisible)
                //if you have already selected a range/если уже выбран какой-то диапазон
                {
                    // shift view to the right/сдвигаем представление вправо
                    _chartReport.ChartAreas[0].AxisX.ScaleView.Scroll(_chartReport.ChartAreas[0].AxisX.Maximum + 1);
                }

                Resize();
            }
            catch (Exception error)
            {
                _server?.SendLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private bool _chartActive;

        private bool _needToUpdateChartValue;

        private void _server_NewCurrentValue(decimal val)
        {
            if (_chartActive == false)
            {
                return;
            }

            _needToUpdateChartValue = true;
        }

        private void Resize()
        {
            try
            {
                if (_chartReport.InvokeRequired)
                {
                    _chartReport.Invoke(new Action(Resize));
                    return;
                }

                Series profitSeries = _chartReport.Series.FindByName("SeriesProfit");

                ChartArea area = _chartReport.ChartAreas[0];

                if (profitSeries == null ||
                    profitSeries.Points == null ||
                    profitSeries.Points.Count < 1)
                {
                    return;
                }

                int firstX = 0; // first candle displayed/первая отображаемая свеча
                int lastX = profitSeries.Points.Count; // последняя отображаемая свеча

                if (_chartReport.ChartAreas[0].AxisX.ScrollBar.IsVisible)
                {// if you have already selected a range, assign the first and last based on this range/если уже выбран какой-то диапазон, назначаем первую и последнюю исходя из этого диапазона
                    firstX = Convert.ToInt32(area.AxisX.ScaleView.Position);
                    lastX = Convert.ToInt32(area.AxisX.ScaleView.Position) +
                                  Convert.ToInt32(area.AxisX.ScaleView.Size) + 1;
                }

                if (firstX < 0)
                {
                    firstX = 0;
                    lastX = firstX +
                                  Convert.ToInt32(area.AxisX.ScaleView.Size) + 1;
                }

                if (firstX == lastX ||
                    firstX > lastX ||
                    firstX < 0 ||
                    lastX <= 0)
                {
                    return;
                }

                double max = 0;
                double min = double.MaxValue;

                for (int i = firstX; profitSeries.Points != null && i < profitSeries.Points.Count && i < lastX; i++)
                {
                    if (profitSeries.Points[i].YValues.Max() > max)
                    {
                        max = profitSeries.Points[i].YValues.Max();
                    }
                    if (profitSeries.Points[i].YValues.Min() < min && profitSeries.Points[i].YValues.Min() != 0)
                    {
                        min = profitSeries.Points[i].YValues.Min();
                    }
                }


                if (min == double.MaxValue ||
                    max == 0 ||
                    max == min ||
                    max < min)
                {
                    return;
                }

                double safeMin;
                double safeMax;

                if (!AxisBoundsGuard.TryFiniteBounds(min, max, out safeMin, out safeMax))
                {
                    _server?.SendLogMessage("TesterServerUi. Axis bounds rejected as not decimal-representable: min=" + min + " max=" + max, LogMessageType.Error);
                    return;
                }

                area.AxisY2.Maximum = safeMax;
                area.AxisY2.Minimum = safeMin;
            }
            catch (Exception ex)
            {
                _server?.SendLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        #endregion

        #region Clearing

        private DataGridView _gridClearing;

        public void CreateClearingGrid()
        {
            _gridClearing = DataGridFactory.GetDataGridView(DataGridViewSelectionMode.FullRowSelect, DataGridViewAutoSizeRowsMode.AllCells);

            DataGridViewTextBoxCell cell0 = new DataGridViewTextBoxCell();
            cell0.Style = _gridClearing.DefaultCellStyle;

            _gridClearing.ScrollBars = ScrollBars.Vertical;

            // Num
            DataGridViewColumn column2 = new DataGridViewColumn();
            column2.CellTemplate = cell0;
            column2.HeaderText = OsLocalization.Market.Label157;
            column2.ReadOnly = true;
            column2.AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells;
            _gridClearing.Columns.Add(column2);

            // Time
            DataGridViewColumn column3 = new DataGridViewColumn();
            column3.CellTemplate = cell0;
            column3.HeaderText = OsLocalization.Market.Label152;
            column3.ReadOnly = false;
            column3.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            _gridClearing.Columns.Add(column3);

            // OnOff
            DataGridViewColumn column4 = new DataGridViewColumn();
            column4.CellTemplate = cell0;
            column4.HeaderText = OsLocalization.Market.Label153;
            column4.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
            column4.ReadOnly = false;
            column4.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            _gridClearing.Columns.Add(column4);

            // Button Add or Delete
            DataGridViewColumn column5 = new DataGridViewColumn();
            column5.CellTemplate = cell0;
            //column5.HeaderText = "Button";
            column5.ReadOnly = true;
            column5.AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells;
            _gridClearing.Columns.Add(column5);

            HostClearing.Child = _gridClearing;
            _gridClearing.CellClick += _gridClearing_CellClick;
            _gridClearing.CellValueChanged += _gridClearing_CellValueChanged;
            _gridClearing.DataError += _gridClearing_DataError;
        }

        private void _gridClearing_DataError(object sender, DataGridViewDataErrorEventArgs e)
        {
            _server.SendLogMessage(e.ToString(), LogMessageType.Error);
        }

        public void PaintClearingGrid()
        {
            try
            {
                if (_gridClearing.InvokeRequired)
                {
                    _gridClearing.Invoke(new Action(PaintClearingGrid));
                    return;
                }

                _gridClearing.CellValueChanged -= _gridClearing_CellValueChanged;

                _gridClearing.Rows.Clear();

                for (int i = 0; i < _server.ClearingTimes.Count; i++)
                {
                    _gridClearing.Rows.Add(GetClearingRow(_server.ClearingTimes[i], i + 1));
                }

                _gridClearing.Rows.Add(GetClearingLastRow());

                _gridClearing.CellValueChanged += _gridClearing_CellValueChanged;
            }
            catch (Exception error)
            {
                try
                {
                    _server.SendLogMessage(error.ToString(), LogMessageType.Error);
                }
                catch
                {
                    // ignore
                }
            }
        }

        private DataGridViewRow GetClearingLastRow()
        {
            DataGridViewRow nRow = new DataGridViewRow();
            nRow.Cells.Add(new DataGridViewTextBoxCell());
            nRow.Cells.Add(new DataGridViewTextBoxCell());
            nRow.Cells.Add(new DataGridViewTextBoxCell());

            nRow.Cells.Add(new DataGridViewButtonCell());
            nRow.Cells[3].Value = OsLocalization.Market.Label156;

            return nRow;
        }

        private DataGridViewRow GetClearingRow(OrderClearing clearing, int num)
        {
            DataGridViewRow nRow = new DataGridViewRow();
            nRow.Cells.Add(new DataGridViewTextBoxCell());
            nRow.Cells[0].Value = num.ToString();

            string timeOfDay = clearing.Time.Hour.ToString();

            if (timeOfDay.Length == 1)
            {
                timeOfDay = "0" + timeOfDay;
            }

            timeOfDay += ":";
            string minute = clearing.Time.Minute.ToString();

            if (minute.Length == 1)
            {
                minute = "0" + minute;
            }
            timeOfDay += minute;

            nRow.Cells.Add(new DataGridViewTextBoxCell());
            nRow.Cells[1].Value = timeOfDay;

            DataGridViewCheckBoxCell checkBox = new DataGridViewCheckBoxCell();
            checkBox.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
            checkBox.Value = clearing.IsOn;

            nRow.Cells.Add(checkBox);

            nRow.Cells.Add(new DataGridViewButtonCell());
            nRow.Cells[3].Value = OsLocalization.Market.Label47;

            return nRow;
        }

        private void _gridClearing_CellClick(object sender, DataGridViewCellEventArgs e)
        {
            try
            {
                int row = e.RowIndex;
                int column = e.ColumnIndex;

                if (row > _server.ClearingTimes.Count)
                {
                    return;
                }

                if (column == 3)
                {
                    if (row == _server.ClearingTimes.Count)
                    {// Создание нового клиринга
                        _server.CreateNewClearing();
                        PaintClearingGrid();
                    }
                    else
                    {// Удаление клиринга

                        AcceptDialogUi ui = new AcceptDialogUi(OsLocalization.Market.LabelAcceptRemoveClearing);

                        ui.ShowDialog();

                        if (ui.UserAcceptAction == false)
                        {
                            return;
                        }

                        _server.RemoveClearing(row);
                        PaintClearingGrid();
                    }
                }
            }
            catch (Exception ex)
            {
                _server.SendLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void _gridClearing_CellValueChanged(object sender, DataGridViewCellEventArgs e)
        {
            try
            {
                int row = e.RowIndex;
                int column = e.ColumnIndex;

                if (column == 1)
                { // Изменилось время клиринга

                    string value = _gridClearing.Rows[row].Cells[column].Value.ToString();

                    // "19:05"

                    if (value.Length != 5
                        || value.Contains(":") == false)
                    {
                        return;
                    }

                    string[] values = value.Split(':');

                    int hour = int.Parse(values[0]);
                    int minute = int.Parse(values[1]);

                    _server.ClearingTimes[row].Time = new DateTime(2022, 1, 1, hour, minute, 0);
                    _server.SaveClearingInfo();
                }
                else if (column == 2)
                { // Изменилось состояние вкл/выкл
                    string value = _gridClearing.Rows[row].Cells[column].Value.ToString();

                    if (value == "True")
                    {
                        _server.ClearingTimes[row].IsOn = true;
                        _server.SaveClearingInfo();
                    }
                    else if (value == "False")
                    {
                        _server.ClearingTimes[row].IsOn = false;
                        _server.SaveClearingInfo();
                    }
                }
            }
            catch (Exception ex)
            {
                _server.SendLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        #endregion

        #region Non-trade periods

        private DataGridView _gridNonTradePeriods;

        public void CreateNonTradePeriodsGrid()
        {
            _gridNonTradePeriods = DataGridFactory.GetDataGridView(DataGridViewSelectionMode.FullRowSelect, DataGridViewAutoSizeRowsMode.AllCells);

            DataGridViewTextBoxCell cell0 = new DataGridViewTextBoxCell();
            cell0.Style = _gridNonTradePeriods.DefaultCellStyle;

            _gridNonTradePeriods.ScrollBars = ScrollBars.Vertical;

            // Name
            DataGridViewColumn column2 = new DataGridViewColumn();
            column2.CellTemplate = cell0;
            column2.HeaderText = OsLocalization.Market.Label157;
            column2.ReadOnly = false;
            column2.AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells;
            _gridNonTradePeriods.Columns.Add(column2);

            // Date start
            DataGridViewColumn column3 = new DataGridViewColumn();
            column3.CellTemplate = cell0;
            column3.HeaderText = OsLocalization.Market.Label154;
            column3.ReadOnly = false;
            column3.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            _gridNonTradePeriods.Columns.Add(column3);

            // Date end
            DataGridViewColumn column4 = new DataGridViewColumn();
            column4.CellTemplate = cell0;
            column4.HeaderText = OsLocalization.Market.Label155;
            column4.ReadOnly = false;
            column4.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            _gridNonTradePeriods.Columns.Add(column4);

            // OnOff
            DataGridViewColumn column5 = new DataGridViewColumn();
            column5.CellTemplate = cell0;
            column5.HeaderText = OsLocalization.Market.Label153;
            column4.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
            column5.ReadOnly = false;
            column5.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            _gridNonTradePeriods.Columns.Add(column5);

            // Button Add or Delete
            DataGridViewColumn column6 = new DataGridViewColumn();
            column6.CellTemplate = cell0;
            //column6.HeaderText = "Button";
            column6.ReadOnly = true;
            column6.AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells;
            _gridNonTradePeriods.Columns.Add(column6);

            HostNonTradePeriods.Child = _gridNonTradePeriods;
            _gridNonTradePeriods.CellValueChanged += _gridNonTradePeriods_CellValueChanged;
            _gridNonTradePeriods.CellClick += _gridNonTradePeriods_CellClick;
            _gridNonTradePeriods.DataError += _gridClearing_DataError;
        }

        private void DeleteSecuritiesGrid()
        {
            if (_securitiesGrid == null)
            {
                return;
            }

            HostSecurities.Child = null;
            DataGridFactory.ClearLinks(_securitiesGrid);
            _securitiesGrid.DoubleClick -= _myGridView_DoubleClick;
            _securitiesGrid.CellValueChanged -= _myGridView_CellValueChanged;
            _securitiesGrid.DataError -= _gridClearing_DataError;
            _securitiesGrid.Rows.Clear();
            _securitiesGrid.Columns.Clear();
            _securitiesGrid.DataSource = null;
            _securitiesGrid.Dispose();
            _securitiesGrid = null;
        }

        private void DeleteClearingGrid()
        {
            if (_gridClearing == null)
            {
                return;
            }

            HostClearing.Child = null;
            DataGridFactory.ClearLinks(_gridClearing);
            _gridClearing.CellClick -= _gridClearing_CellClick;
            _gridClearing.CellValueChanged -= _gridClearing_CellValueChanged;
            _gridClearing.DataError -= _gridClearing_DataError;
            _gridClearing.Rows.Clear();
            _gridClearing.Columns.Clear();
            _gridClearing.DataSource = null;
            _gridClearing.Dispose();
            _gridClearing = null;
        }

        private void DeleteNonTradePeriodsGrid()
        {
            if (_gridNonTradePeriods == null)
            {
                return;
            }

            HostNonTradePeriods.Child = null;
            DataGridFactory.ClearLinks(_gridNonTradePeriods);
            _gridNonTradePeriods.CellValueChanged -= _gridNonTradePeriods_CellValueChanged;
            _gridNonTradePeriods.CellClick -= _gridNonTradePeriods_CellClick;
            _gridNonTradePeriods.DataError -= _gridClearing_DataError;
            _gridNonTradePeriods.Rows.Clear();
            _gridNonTradePeriods.Columns.Clear();
            _gridNonTradePeriods.DataSource = null;
            _gridNonTradePeriods.Dispose();
            _gridNonTradePeriods = null;
        }

        public void PaintNonTradePeriodsGrid()
        {
            try
            {
                if (_gridNonTradePeriods.InvokeRequired)
                {
                    _gridNonTradePeriods.Invoke(new Action(PaintNonTradePeriodsGrid));
                    return;
                }

                _gridNonTradePeriods.CellValueChanged -= _gridNonTradePeriods_CellValueChanged;

                _gridNonTradePeriods.Rows.Clear();

                for (int i = 0; i < _server.NonTradePeriods.Count; i++)
                {
                    _gridNonTradePeriods.Rows.Add(GetNonTradePeriodsRow(_server.NonTradePeriods[i], i + 1));
                }

                _gridNonTradePeriods.Rows.Add(GetNonTradePeriodsLastRow());

                _gridNonTradePeriods.CellValueChanged += _gridNonTradePeriods_CellValueChanged;
            }
            catch (Exception error)
            {
                try
                {
                    _server.SendLogMessage(error.ToString(), LogMessageType.Error);
                }
                catch
                {
                    // ignore
                }
            }
        }

        private DataGridViewRow GetNonTradePeriodsLastRow()
        {
            DataGridViewRow nRow = new DataGridViewRow();
            nRow.Cells.Add(new DataGridViewTextBoxCell());
            nRow.Cells.Add(new DataGridViewTextBoxCell());
            nRow.Cells.Add(new DataGridViewTextBoxCell());
            nRow.Cells.Add(new DataGridViewTextBoxCell());

            nRow.Cells.Add(new DataGridViewButtonCell());
            nRow.Cells[4].Value = OsLocalization.Market.Label156;

            return nRow;
        }

        private DataGridViewRow GetNonTradePeriodsRow(NonTradePeriod period, int num)
        {
            DataGridViewRow nRow = new DataGridViewRow();
            nRow.Cells.Add(new DataGridViewTextBoxCell());
            nRow.Cells[0].Value = num.ToString();

            nRow.Cells.Add(new DataGridViewTextBoxCell());

            string dateStart = period.DateStart.Date.ToString(OsLocalization.CurCulture);
            dateStart = dateStart.Split(' ')[0];

            nRow.Cells[1].Value = dateStart;

            string dateEnd = period.DateEnd.Date.ToString(OsLocalization.CurCulture);
            dateEnd = dateEnd.Split(' ')[0];

            nRow.Cells.Add(new DataGridViewTextBoxCell());
            nRow.Cells[2].Value = dateEnd;

            DataGridViewCheckBoxCell checkBox = new DataGridViewCheckBoxCell();
            checkBox.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
            checkBox.Value = period.IsOn;

            nRow.Cells.Add(checkBox);

            nRow.Cells.Add(new DataGridViewButtonCell());
            nRow.Cells[4].Value = OsLocalization.Market.Label47;

            return nRow;
        }

        private void _gridNonTradePeriods_CellClick(object sender, DataGridViewCellEventArgs e)
        {
            try
            {
                int row = e.RowIndex;
                int column = e.ColumnIndex;

                if (row > _server.NonTradePeriods.Count)
                {
                    return;
                }

                if (column == 4)
                {
                    if (row == _server.NonTradePeriods.Count)
                    {// Создание нового периода
                        _server.CreateNewNonTradePeriod();
                        PaintNonTradePeriodsGrid();
                    }
                    else
                    {// Удаление периода

                        AcceptDialogUi ui = new AcceptDialogUi(OsLocalization.Market.LabelAcceptRemoveNonTradePeriod);

                        ui.ShowDialog();

                        if (ui.UserAcceptAction == false)
                        {
                            return;
                        }

                        _server.RemoveNonTradePeriod(row);
                        PaintNonTradePeriodsGrid();
                    }
                }
            }
            catch (Exception ex)
            {
                _server.SendLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void _gridNonTradePeriods_CellValueChanged(object sender, DataGridViewCellEventArgs e)
        {
            try
            {
                int row = e.RowIndex;
                int column = e.ColumnIndex;

                if (column == 1)
                { // Изменилось время старта периода
                    string value = _gridNonTradePeriods.Rows[row].Cells[column].Value.ToString();

                    DateTime time = DateTime.MinValue;

                    try
                    {
                        time = Convert.ToDateTime(value, OsLocalization.CurCulture);
                    }
                    catch
                    {
                        return;
                    }

                    _server.NonTradePeriods[row].DateStart = time;
                    _server.SaveNonTradePeriods();
                }
                else if (column == 2)
                { // Изменилось время конца периода
                    string value = _gridNonTradePeriods.Rows[row].Cells[column].Value.ToString();

                    DateTime time = DateTime.MinValue;

                    try
                    {
                        time = Convert.ToDateTime(value, OsLocalization.CurCulture);
                    }
                    catch
                    {
                        return;
                    }

                    _server.NonTradePeriods[row].DateEnd = time;
                    _server.SaveNonTradePeriods();


                }
                else if (column == 3)
                { // Изменилось состояние вкл/выкл
                    string value = _gridNonTradePeriods.Rows[row].Cells[column].Value.ToString();

                    if (value == "True")
                    {
                        _server.NonTradePeriods[row].IsOn = true;
                        _server.SaveNonTradePeriods();
                    }
                    else if (value == "False")
                    {
                        _server.NonTradePeriods[row].IsOn = false;
                        _server.SaveNonTradePeriods();
                    }
                }
            }
            catch (Exception ex)
            {
                _server.SendLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        #endregion

        #region Securities table

        private bool _needToRePaintGrid;

        private bool _uiIsClosed;

        private void SecuritiesGridPainterWorkerPlace()
        {
            while (true)
            {
                Thread.Sleep(5000);

                if (_uiIsClosed)
                {
                    return;
                }

                if (_needToRePaintGrid)
                {
                    _needToRePaintGrid = false;

                    try
                    {
                        PaintGrid();
                    }
                    catch (Exception error)
                    {
                        _server.SendLogMessage(error.ToString(), LogMessageType.Error);
                    }
                }
            }
        }

        private DataGridView _securitiesGrid;

        private void CreateGrid()
        {
            _securitiesGrid = DataGridFactory.GetDataGridDataSource();
            _securitiesGrid.DoubleClick += _myGridView_DoubleClick;
            HostSecurities.Child = _securitiesGrid;
            HostSecurities.Child.Show();
            _securitiesGrid.Rows.Add();
            _securitiesGrid.CellValueChanged += _myGridView_CellValueChanged;
            _securitiesGrid.DataError += _gridClearing_DataError;
        }

        private void PaintGrid()
        {
            try
            {
                if (_securitiesGrid.InvokeRequired)
                {
                    _securitiesGrid.Invoke(new Action(PaintGrid));
                    return;
                }

                SliderFrom.ValueChanged -= SliderFrom_ValueChanged;
                SliderTo.ValueChanged -= SliderTo_ValueChanged;

                if (HasDataRange)
                {
                    ProgressBar.Maximum = (_server.TimeMax - DateTime.MinValue).TotalMinutes;
                    ProgressBar.Minimum = (_server.TimeMin - DateTime.MinValue).TotalMinutes;
                }
                else
                {
                    ProgressBar.Minimum = ProgressBar.Maximum = 0;
                }

                ProgressBar.Value = (_server.TimeNow - DateTime.MinValue).TotalMinutes;

                int displayedRow = _securitiesGrid.FirstDisplayedScrollingRowIndex;

                _securitiesGrid.Rows.Clear();

                List<SecurityTester> securities = _server.SecuritiesTester;

                if (securities != null && securities.Count != 0)
                {
                    for (int i = 0; i < securities.Count; i++)
                    {
                        DataGridViewRow nRow = new DataGridViewRow();
                        nRow.Cells.Add(new DataGridViewTextBoxCell());
                        nRow.Cells[0].Value = securities[i].FileAddress;
                        nRow.Cells.Add(new DataGridViewTextBoxCell());
                        nRow.Cells[1].Value = securities[i].Security.Name;

                        if (securities[i].DataType == SecurityTesterDataType.Candle)
                        {
                            DataGridViewComboBoxCell comboBox = new DataGridViewComboBoxCell();

                            comboBox.Items.Add(TimeFrame.Day.ToString());
                            comboBox.Items.Add(TimeFrame.Hour1.ToString());
                            comboBox.Items.Add(TimeFrame.Hour2.ToString());
                            comboBox.Items.Add(TimeFrame.Hour4.ToString());
                            comboBox.Items.Add(TimeFrame.Min1.ToString());
                            comboBox.Items.Add(TimeFrame.Min2.ToString());
                            comboBox.Items.Add(TimeFrame.Min5.ToString());
                            comboBox.Items.Add(TimeFrame.Min3.ToString());
                            comboBox.Items.Add(TimeFrame.Min10.ToString());
                            comboBox.Items.Add(TimeFrame.Min20.ToString());
                            comboBox.Items.Add(TimeFrame.Min15.ToString());
                            comboBox.Items.Add(TimeFrame.Min30.ToString());
                            comboBox.Items.Add(TimeFrame.Min45.ToString());
                            comboBox.Items.Add(TimeFrame.Sec1.ToString());
                            comboBox.Items.Add(TimeFrame.Sec2.ToString());
                            comboBox.Items.Add(TimeFrame.Sec5.ToString());
                            comboBox.Items.Add(TimeFrame.Sec10.ToString());
                            comboBox.Items.Add(TimeFrame.Sec15.ToString());
                            comboBox.Items.Add(TimeFrame.Sec20.ToString());
                            comboBox.Items.Add(TimeFrame.Sec30.ToString());

                            nRow.Cells.Add(comboBox);
                            nRow.Cells[2].Value = securities[i].TimeFrame.ToString();
                        }
                        else
                        {
                            nRow.Cells.Add(new DataGridViewTextBoxCell());
                            nRow.Cells[2].Value = securities[i].DataType;
                        }

                        nRow.Cells.Add(new DataGridViewTextBoxCell());
                        nRow.Cells[3].Value = securities[i].Security.PriceStep.ToStringWithNoEndZero();
                        nRow.Cells.Add(new DataGridViewTextBoxCell());
                        nRow.Cells[4].Value = securities[i].TimeStart.ToString(_currentCulture);
                        nRow.Cells.Add(new DataGridViewTextBoxCell());
                        nRow.Cells[5].Value = securities[i].TimeEnd.ToString(_currentCulture);

                        _securitiesGrid.Rows.Add(nRow);
                    }
                }

                if (!HasDataRange)
                {
                    // no data - sliders have nothing to show. Date boxes are not touched, to not erase what user is typing
                    SliderFrom.Minimum = SliderFrom.Maximum = SliderFrom.Value = 0;
                    SliderTo.Minimum = SliderTo.Maximum = SliderTo.Value = 0;
                }
                else
                {
                    if (!TextBoxFrom.IsKeyboardFocusWithin)
                    {
                        TextBoxFrom.Text = _server.TimeStart.ToString(_currentCulture);
                    }

                    if (!TextBoxTo.IsKeyboardFocusWithin)
                    {
                        TextBoxTo.Text = _server.TimeEnd.ToString(_currentCulture);
                    }

                    SliderFrom.Minimum = (_server.TimeMin - DateTime.MinValue).TotalMinutes;
                    SliderFrom.Maximum = (_server.TimeMax - DateTime.MinValue).TotalMinutes;
                    SliderFrom.Value = (_server.TimeStart - DateTime.MinValue).TotalMinutes;

                    SliderTo.Minimum = (_server.TimeMin - DateTime.MinValue).TotalMinutes;
                    SliderTo.Maximum = (_server.TimeMax - DateTime.MinValue).TotalMinutes;
                    SliderTo.Value = SliderValueFromDate(_server.TimeEnd);
                }

                SliderFrom.ValueChanged += SliderFrom_ValueChanged;
                SliderTo.ValueChanged += SliderTo_ValueChanged;

                if (displayedRow > 0
                    && displayedRow < _securitiesGrid.Rows.Count)
                {
                    _securitiesGrid.FirstDisplayedScrollingRowIndex = displayedRow;
                }
            }
            catch (Exception error)
            {
                try
                {
                    _server.SendLogMessage(error.ToString(), LogMessageType.Error);
                }
                catch
                {
                    // ignore
                }
            }
        }

        private void _myGridView_CellValueChanged(object sender, DataGridViewCellEventArgs e)
        {
            List<SecurityTester> securities = _server.SecuritiesTester;

            for (int i = 0; i < securities.Count && i < _securitiesGrid.Rows.Count; i++)
            {
                TimeFrame frame;

                if (Enum.TryParse(_securitiesGrid.Rows[i].Cells[2].Value.ToString(), out frame))
                {
                    securities[i].TimeFrame = frame;
                }
            }
            _server.SaveSetSecuritiesTimeFrameSettings();
        }

        private void _myGridView_DoubleClick(object sender, EventArgs e)
        {
            DataGridViewRow row = null;
            try
            {
                row = _securitiesGrid.SelectedRows[0];
            }
            catch (Exception)
            {
                // ignore
            }

            if (row == null)
            {
                return;
            }

            string str = row.Cells[1].Value.ToString();

            Security security = _server.GetSecurityForName(str, "");

            if (security == null)
            {
                return;
            }

            SecurityUi ui = new SecurityUi(security);
            ui.ShowDialog();

            if (ui.IsChanged)
            {
                _server.SaveSecurityDopSettings(security);
                PaintGrid();
            }
        }

        #endregion

        #region Sliders. Setting the start and end time of testing. Slippage

        /// <summary>
        /// Bounds of loaded data are known. Without them sliders have nothing to show and dates are not trimmed
        /// </summary>
        private bool HasDataRange
        {
            get { return _server.HasTestPeriodBounds; }
        }

        /// <summary>
        /// Date from the "To" slider position. The slider is inverted: its value counts minutes from the end of the period
        /// </summary>
        private DateTime DateFromSliderTo(double slider_value)
        {
            return _server.TimeMin.AddMinutes((_server.TimeMax - DateTime.MinValue).TotalMinutes - slider_value);
        }

        /// <summary>
        /// Position of the inverted "To" slider for the date
        /// </summary>
        private double SliderValueFromDate(DateTime date)
        {
            return (_server.TimeMax - DateTime.MinValue).TotalMinutes - (date - _server.TimeMin).TotalMinutes;
        }

        /// <summary>
        /// Date typed outside the loaded data. Same way as GoTo: log and window, not a silent reset of the box
        /// </summary>
        private void RejectDateOutsideData()
        {
            string message = string.Format(OsLocalization.Market.Label377,
                _server.TimeMin.ToString(_currentCulture), _server.TimeMax.ToString(_currentCulture));

            ServerMaster.SendNewLogMessage(message, LogMessageType.System);
        }

        private void SliderTo_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!HasDataRange)
            {
                return;
            }

            TextBoxTo.TextChanged -= TextBoxTo_TextChanged;

            DateTime to = DateFromSliderTo(SliderTo.Value);
            _server.TimeEnd = to;
            _server.SaveSecurityTestSettings();
            _server.ClearTestPeriodRequest();
            TextBoxTo.Text = to.ToString(_currentCulture);

            if (to < _server.TimeStart)
            {
                SliderFrom.Value = (to - DateTime.MinValue).TotalMinutes;
            }
            TextBoxTo.TextChanged += TextBoxTo_TextChanged;
        }

        private void SliderFrom_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!HasDataRange)
            {
                return;
            }

            TextBoxFrom.TextChanged -= TextBoxFrom_TextChanged;

            DateTime from = DateTime.MinValue.AddMinutes(SliderFrom.Value);
            _server.TimeStart = from;
            _server.SaveSecurityTestSettings();
            _server.ClearTestPeriodRequest();
            TextBoxFrom.Text = from.ToString(_currentCulture);

            if (DateFromSliderTo(SliderTo.Value) < from)
            {
                SliderTo.Value = SliderValueFromDate(from);
            }

            TextBoxFrom.TextChanged += TextBoxFrom_TextChanged;
        }

        private void TextBoxTo_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            try
            {
                _timerTextBoxTo.Stop();
                _timerTextBoxTo.Start();
            }
            catch (Exception ex)
            {
                _server.SendLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void _timer_TextBoxTo(object sender, EventArgs e)
        {
            DateTime to;
            try
            {
                _timerTextBoxTo.Stop();

                to = Convert.ToDateTime(TextBoxTo.Text, _currentCulture);
            }
            catch (Exception)
            {
                TextBoxTo.Text = _server.TimeEnd.ToString(_currentCulture);
                return;
            }

            // without the data we do not trim dates, the server will decide it on the data load
            if (HasDataRange && (to < _server.TimeMin || to > _server.TimeMax))
            {
                RejectDateOutsideData();
                TextBoxTo.Text = _server.TimeEnd.ToString(_currentCulture);
                return;
            }

            _server.TimeEnd = to;
            SliderTo.Value = SliderValueFromDate(to);
        }

        private void TextBoxFrom_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            try
            {
                _timerTextBoxFrom.Stop();
                _timerTextBoxFrom.Start();
            }
            catch (Exception ex)
            {
                _server.SendLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void _timer_TextBoxFrom(object sender, EventArgs e)
        {
            DateTime from;
            try
            {
                _timerTextBoxFrom.Stop();

                from = Convert.ToDateTime(TextBoxFrom.Text, _currentCulture);
            }
            catch (Exception)
            {
                TextBoxFrom.Text = _server.TimeStart.ToString(_currentCulture);
                return;
            }

            // without the data we do not trim dates, the server will decide it on the data load
            if (HasDataRange && (from < _server.TimeMin || from > _server.TimeMax))
            {
                RejectDateOutsideData();
                TextBoxFrom.Text = _server.TimeStart.ToString(_currentCulture);
                return;
            }

            _server.TimeStart = from;
            SliderFrom.Value = (_server.TimeStart - DateTime.MinValue).TotalMinutes;
        }

        private void ButtonSetDataFromPath_Click(object sender, RoutedEventArgs e)
        {
            _server.ShowPathSenderDialog();
            TextBoxDataPath.Text = _server.PathToFolder;
        }

        private void CheckBoxSlippageLimitOff_Checked(object sender, RoutedEventArgs e)
        {
            TextBoxSlippageSimpleOrder.Text = "0";
            TextBoxSlippageSimpleOrder.IsEnabled = false;
            CheckBoxSlippageLimitOn.IsChecked = false;
        }

        private void CheckBoxSlippageLimitOn_Checked(object sender, RoutedEventArgs e)
        {
            TextBoxSlippageSimpleOrder.IsEnabled = true;
            CheckBoxSlippageLimitOff.IsChecked = false;
        }

        private void CheckBoxSlippageStopOff_Checked(object sender, RoutedEventArgs e)
        {
            TextBoxSlippageStop.Text = "0";
            TextBoxSlippageStop.IsEnabled = false;
            CheckBoxSlippageStopOn.IsChecked = false;
        }

        private void CheckBoxSlippageStopOn_Checked(object sender, RoutedEventArgs e)
        {
            TextBoxSlippageStop.IsEnabled = true;
            CheckBoxSlippageStopOff.IsChecked = false;
        }

        private void ComboBoxOrderActivationType_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            try
            {
                OrderExecutionType type = OrderExecutionType.Intersection;

                if (Enum.TryParse(ComboBoxOrderActivationType.SelectedItem.ToString(), out type))
                {
                    _server.OrderExecutionType = type;
                }
            }
            catch (Exception ex)
            {
                _server.SendLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void CheckBoxOnOffMarketPortfolio_Checked(object sender, RoutedEventArgs e)
        {
            if (CheckBoxOnOffMarketPortfolio.IsChecked == true)
            {
                _server.ProfitMarketIsOn = true;
            }
            else
            {
                _server.ProfitMarketIsOn = false;
            }
        }

        #endregion

        #region Posts collection

        private void ButtonTesterServer_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                InteractiveInstructions.TesterLightPosts.Link9.ShowLinkInBrowser();
            }
            catch (Exception ex)
            {
                ServerMaster.SendNewLogMessage(ex.ToString(), Logging.LogMessageType.Error);
            }
        }

        #endregion

        #region Funding

        private WikiFundingDownloadUi _fundingDownloadUi;

        private void InitFundingTabs()
        {
            LabelTabItemFunding.Header = OsLocalization.Market.LabelTabItemFunding;

            CheckBoxFundingMoexIsOn.Content = OsLocalization.Market.LabelDividendsIsOn;
            CheckBoxFundingBybitIsOn.Content = OsLocalization.Market.LabelDividendsIsOn;
            CheckBoxFundingBinanceIsOn.Content = OsLocalization.Market.LabelDividendsIsOn;

            LabelFundingMoexTimeZone.Content = OsLocalization.Market.LabelFundingTimeZone;
            LabelFundingBybitTimeZone.Content = OsLocalization.Market.LabelFundingTimeZone;
            LabelFundingBinanceTimeZone.Content = OsLocalization.Market.LabelFundingTimeZone;

            ButtonOpenFundingMoex.Content = OsLocalization.Market.LabelFundingOpenBase;
            ButtonOpenFundingBybit.Content = OsLocalization.Market.LabelFundingOpenBase;
            ButtonOpenFundingBinance.Content = OsLocalization.Market.LabelFundingOpenBase;

            ButtonDownloadFundingMoex.Content = OsLocalization.Market.LabelFundingDownload;
            ButtonDownloadFundingBybit.Content = OsLocalization.Market.LabelFundingDownload;
            ButtonDownloadFundingBinance.Content = OsLocalization.Market.LabelFundingDownload;

            CheckBoxFundingMoexAutoUpdate.Content = OsLocalization.ConvertToLocString("Eng:Auto-update_Ru:Автообновление_");
            CheckBoxFundingBybitAutoUpdate.Content = OsLocalization.ConvertToLocString("Eng:Auto-update_Ru:Автообновление_");
            CheckBoxFundingBinanceAutoUpdate.Content = OsLocalization.ConvertToLocString("Eng:Auto-update_Ru:Автообновление_");

            LabelFundingMoexInterval.Content = OsLocalization.ConvertToLocString("Eng:Interval_Ru:Интервал_") + ":";
            LabelFundingBybitInterval.Content = OsLocalization.ConvertToLocString("Eng:Interval_Ru:Интервал_") + ":";
            LabelFundingBinanceInterval.Content = OsLocalization.ConvertToLocString("Eng:Interval_Ru:Интервал_") + ":";

            LabelFundingMoexIntervalUnit.Content = OsLocalization.ConvertToLocString("Eng:min_Ru:мин_");
            LabelFundingBybitIntervalUnit.Content = OsLocalization.ConvertToLocString("Eng:min_Ru:мин_");
            LabelFundingBinanceIntervalUnit.Content = OsLocalization.ConvertToLocString("Eng:min_Ru:мин_");

            ButtonOpenFundingMoex.Click += ButtonOpenFundingMoex_Click;
            ButtonOpenFundingBybit.Click += ButtonOpenFundingBybit_Click;
            ButtonOpenFundingBinance.Click += ButtonOpenFundingBinance_Click;
            ButtonDownloadFundingMoex.Click += ButtonDownloadFundingMoex_Click;
            ButtonDownloadFundingBybit.Click += ButtonDownloadFundingBybit_Click;
            ButtonDownloadFundingBinance.Click += ButtonDownloadFundingBinance_Click;

            InitFundingTab(CheckBoxFundingMoexIsOn, ComboBoxFundingMoexTimeZone,
                _server.FundingMoexIsOn, _server.FundingMoexTimeZoneId,
                CheckBoxFundingMoexIsOn_Click, ComboBoxFundingMoexTimeZone_SelectionChanged);

            InitFundingTab(CheckBoxFundingBybitIsOn, ComboBoxFundingBybitTimeZone,
                _server.FundingBybitIsOn, _server.FundingBybitTimeZoneId,
                CheckBoxFundingBybitIsOn_Click, ComboBoxFundingBybitTimeZone_SelectionChanged);

            InitFundingTab(CheckBoxFundingBinanceIsOn, ComboBoxFundingBinanceTimeZone,
                _server.FundingBinanceIsOn, _server.FundingBinanceTimeZoneId,
                CheckBoxFundingBinanceIsOn_Click, ComboBoxFundingBinanceTimeZone_SelectionChanged);

            InitFundingAutoUpdateTab(FundingExchange.Moex, CheckBoxFundingMoexAutoUpdate, TextBoxFundingMoexInterval, LabelFundingMoexInterval, LabelFundingMoexIntervalUnit);
            InitFundingAutoUpdateTab(FundingExchange.Bybit, CheckBoxFundingBybitAutoUpdate, TextBoxFundingBybitInterval, LabelFundingBybitInterval, LabelFundingBybitIntervalUnit);
            InitFundingAutoUpdateTab(FundingExchange.Binance, CheckBoxFundingBinanceAutoUpdate, TextBoxFundingBinanceInterval, LabelFundingBinanceInterval, LabelFundingBinanceIntervalUnit);

            FundingUpdateMaster.ProgressChangedEvent += FundingJobManager_ProgressChangedEvent;
            FundingUpdateMaster.FinishedEvent += FundingJobManager_FinishedEvent;
            FundingUpdateMaster.LogMessageEvent += FundingJobManager_LogMessageEvent;

            _fundingGridMoex = new FundingGridController(FundingExchange.Moex,
                HostFundingMoex, ComboBoxFundingMoexFilterSec, ComboBoxFundingMoexFilterBot,
                ButtonFundingMoexFirst, ButtonFundingMoexPrev, ButtonFundingMoexNext, ButtonFundingMoexLast,
                LabelFundingMoexPage, ComboBoxFundingMoexPageSize, LabelFundingMoexSummary,
                LabelFundingMoexFilterSec, LabelFundingMoexFilterBot, _currentCulture, GetFundingRecordsSafe);

            _fundingGridBybit = new FundingGridController(FundingExchange.Bybit,
                HostFundingBybit, ComboBoxFundingBybitFilterSec, ComboBoxFundingBybitFilterBot,
                ButtonFundingBybitFirst, ButtonFundingBybitPrev, ButtonFundingBybitNext, ButtonFundingBybitLast,
                LabelFundingBybitPage, ComboBoxFundingBybitPageSize, LabelFundingBybitSummary,
                LabelFundingBybitFilterSec, LabelFundingBybitFilterBot, _currentCulture, GetFundingRecordsSafe);

            _fundingGridBinance = new FundingGridController(FundingExchange.Binance,
                HostFundingBinance, ComboBoxFundingBinanceFilterSec, ComboBoxFundingBinanceFilterBot,
                ButtonFundingBinanceFirst, ButtonFundingBinancePrev, ButtonFundingBinanceNext, ButtonFundingBinanceLast,
                LabelFundingBinancePage, ComboBoxFundingBinancePageSize, LabelFundingBinanceSummary,
                LabelFundingBinanceFilterSec, LabelFundingBinanceFilterBot, _currentCulture, GetFundingRecordsSafe);

            _server.FundingRecordsChangedEvent += _server_FundingRecordsChangedEvent;

            RefreshFundingStatus(FundingExchange.Moex);
            RefreshFundingStatus(FundingExchange.Bybit);
            RefreshFundingStatus(FundingExchange.Binance);

            if (FundingUpdateMaster.IsRunning)
            {
                SetProgressText(FundingUpdateMaster.CurrentExchange,
                    FundingUpdateMaster.Done, FundingUpdateMaster.Total, false);
            }

            PaintFundingGrids();
        }

        private void InitFundingTab(System.Windows.Controls.CheckBox checkBox, System.Windows.Controls.ComboBox comboBox, bool isOn, string timeZoneId,
            RoutedEventHandler checkHandler, SelectionChangedEventHandler comboHandler)
        {
            checkBox.IsChecked = isOn;
            checkBox.Click += checkHandler;

            FundingTimeZoneHelper.FillComboBox(comboBox, timeZoneId);
            comboBox.SelectionChanged += comboHandler;
        }

        private void InitFundingAutoUpdateTab(FundingExchange exchange, System.Windows.Controls.CheckBox checkBox, System.Windows.Controls.TextBox textBox, System.Windows.Controls.Label labelInterval, System.Windows.Controls.Label labelUnit)
        {
            checkBox.Tag = exchange;
            textBox.Tag = exchange;

            checkBox.IsChecked = FundingAutoUpdateMaster.IsEnabled(exchange);
            textBox.Text = FundingAutoUpdateMaster.GetIntervalMinutes(exchange).ToString();

            bool enabled = FundingAutoUpdateMaster.IsEnabled(exchange);
            labelInterval.IsEnabled = enabled;
            textBox.IsEnabled = enabled;
            labelUnit.IsEnabled = enabled;

            checkBox.Checked += CheckBoxFundingAutoUpdate_Changed;
            checkBox.Unchecked += CheckBoxFundingAutoUpdate_Changed;
            textBox.TextChanged += TextBoxFundingInterval_TextChanged;
        }

        private void CheckBoxFundingAutoUpdate_Changed(object sender, RoutedEventArgs e)
        {
            try
            {
                System.Windows.Controls.CheckBox checkBox = (System.Windows.Controls.CheckBox)sender;
                FundingExchange exchange = (FundingExchange)checkBox.Tag;
                ApplyFundingAutoUpdate(exchange);
            }
            catch (Exception error) { _server.SendLogMessage(error.ToString(), LogMessageType.Error); }
        }

        private void TextBoxFundingInterval_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            try
            {
                System.Windows.Controls.TextBox textBox = (System.Windows.Controls.TextBox)sender;
                FundingExchange exchange = (FundingExchange)textBox.Tag;
                ApplyFundingAutoUpdate(exchange);
            }
            catch (Exception error) { _server.SendLogMessage(error.ToString(), LogMessageType.Error); }
        }

        private void ApplyFundingAutoUpdate(FundingExchange exchange)
        {
            System.Windows.Controls.CheckBox checkBox = GetFundingAutoUpdateCheckBox(exchange);
            System.Windows.Controls.TextBox textBox = GetFundingAutoUpdateTextBox(exchange);

            bool enabled = checkBox.IsChecked == true;

            int interval;
            if (int.TryParse(textBox.Text, out interval) == false || interval < 1)
            {
                interval = 60;
            }

            GetFundingAutoUpdateLabelInterval(exchange).IsEnabled = enabled;
            textBox.IsEnabled = enabled;
            GetFundingAutoUpdateLabelUnit(exchange).IsEnabled = enabled;

            FundingAutoUpdateMaster.SetConfig(exchange, enabled, interval);
        }

        private System.Windows.Controls.CheckBox GetFundingAutoUpdateCheckBox(FundingExchange exchange)
        {
            if (exchange == FundingExchange.Moex) return CheckBoxFundingMoexAutoUpdate;
            if (exchange == FundingExchange.Bybit) return CheckBoxFundingBybitAutoUpdate;
            return CheckBoxFundingBinanceAutoUpdate;
        }

        private System.Windows.Controls.TextBox GetFundingAutoUpdateTextBox(FundingExchange exchange)
        {
            if (exchange == FundingExchange.Moex) return TextBoxFundingMoexInterval;
            if (exchange == FundingExchange.Bybit) return TextBoxFundingBybitInterval;
            return TextBoxFundingBinanceInterval;
        }

        private System.Windows.Controls.Label GetFundingAutoUpdateLabelInterval(FundingExchange exchange)
        {
            if (exchange == FundingExchange.Moex) return LabelFundingMoexInterval;
            if (exchange == FundingExchange.Bybit) return LabelFundingBybitInterval;
            return LabelFundingBinanceInterval;
        }

        private System.Windows.Controls.Label GetFundingAutoUpdateLabelUnit(FundingExchange exchange)
        {
            if (exchange == FundingExchange.Moex) return LabelFundingMoexIntervalUnit;
            if (exchange == FundingExchange.Bybit) return LabelFundingBybitIntervalUnit;
            return LabelFundingBinanceIntervalUnit;
        }

        private void CheckBoxFundingMoexIsOn_Click(object sender, RoutedEventArgs e)
        {
            try { _server.FundingMoexIsOn = CheckBoxFundingMoexIsOn.IsChecked.Value; }
            catch (Exception error) { _server.SendLogMessage(error.ToString(), LogMessageType.Error); }
        }

        private void CheckBoxFundingBybitIsOn_Click(object sender, RoutedEventArgs e)
        {
            try { _server.FundingBybitIsOn = CheckBoxFundingBybitIsOn.IsChecked.Value; }
            catch (Exception error) { _server.SendLogMessage(error.ToString(), LogMessageType.Error); }
        }

        private void CheckBoxFundingBinanceIsOn_Click(object sender, RoutedEventArgs e)
        {
            try { _server.FundingBinanceIsOn = CheckBoxFundingBinanceIsOn.IsChecked.Value; }
            catch (Exception error) { _server.SendLogMessage(error.ToString(), LogMessageType.Error); }
        }

        private void ComboBoxFundingMoexTimeZone_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            try
            {
                string timeZoneId;
                if (FundingTimeZoneHelper.TryGetSelectedId(ComboBoxFundingMoexTimeZone, out timeZoneId))
                {
                    _server.FundingMoexTimeZoneId = timeZoneId;
                }
            }
            catch (Exception error) { _server.SendLogMessage(error.ToString(), LogMessageType.Error); }
        }

        private void ComboBoxFundingBybitTimeZone_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            try
            {
                string timeZoneId;
                if (FundingTimeZoneHelper.TryGetSelectedId(ComboBoxFundingBybitTimeZone, out timeZoneId))
                {
                    _server.FundingBybitTimeZoneId = timeZoneId;
                }
            }
            catch (Exception error) { _server.SendLogMessage(error.ToString(), LogMessageType.Error); }
        }

        private void ComboBoxFundingBinanceTimeZone_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            try
            {
                string timeZoneId;
                if (FundingTimeZoneHelper.TryGetSelectedId(ComboBoxFundingBinanceTimeZone, out timeZoneId))
                {
                    _server.FundingBinanceTimeZoneId = timeZoneId;
                }
            }
            catch (Exception error) { _server.SendLogMessage(error.ToString(), LogMessageType.Error); }
        }

        private void ButtonOpenFundingMoex_Click(object sender, RoutedEventArgs e)
        {
            try { OpenFundingFolder(FundingExchange.Moex); }
            catch (Exception error) { _server.SendLogMessage(error.ToString(), LogMessageType.Error); }
        }

        private void ButtonOpenFundingBybit_Click(object sender, RoutedEventArgs e)
        {
            try { OpenFundingFolder(FundingExchange.Bybit); }
            catch (Exception error) { _server.SendLogMessage(error.ToString(), LogMessageType.Error); }
        }

        private void ButtonOpenFundingBinance_Click(object sender, RoutedEventArgs e)
        {
            try { OpenFundingFolder(FundingExchange.Binance); }
            catch (Exception error) { _server.SendLogMessage(error.ToString(), LogMessageType.Error); }
        }

        private void ButtonDownloadFundingMoex_Click(object sender, RoutedEventArgs e)
        {
            try { ShowFundingDownloadDialog(FundingExchange.Moex); }
            catch (Exception error) { _server.SendLogMessage(error.ToString(), LogMessageType.Error); }
        }

        private void ButtonDownloadFundingBybit_Click(object sender, RoutedEventArgs e)
        {
            try { ShowFundingDownloadDialog(FundingExchange.Bybit); }
            catch (Exception error) { _server.SendLogMessage(error.ToString(), LogMessageType.Error); }
        }

        private void ButtonDownloadFundingBinance_Click(object sender, RoutedEventArgs e)
        {
            try { ShowFundingDownloadDialog(FundingExchange.Binance); }
            catch (Exception error) { _server.SendLogMessage(error.ToString(), LogMessageType.Error); }
        }

        private void OpenFundingFolder(FundingExchange exchange)
        {
            string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Wiki", "Funding", ExchangeFolderName(exchange));

            if (Directory.Exists(folder) == false)
            {
                Directory.CreateDirectory(folder);
            }

            Process.Start("explorer.exe", folder);
        }

        private string ExchangeFolderName(FundingExchange exchange)
        {
            switch (exchange)
            {
                case FundingExchange.Moex: return "MoexDataServer";
                case FundingExchange.Bybit: return "Bybit";
                case FundingExchange.Binance: return "BinanceFutures";
            }

            return "";
        }

        private void ShowFundingDownloadDialog(FundingExchange exchange)
        {
            if (FundingUpdateMaster.IsRunning)
            {
                return;
            }

            _fundingDownloadUi = new WikiFundingDownloadUi(exchange);
            _fundingDownloadUi.DownloadRequestedEvent += FundingDownloadUi_DownloadRequested;
            _fundingDownloadUi.Closed += FundingDownloadUi_Closed;
            _fundingDownloadUi.Show();
        }

        private void FundingDownloadUi_DownloadRequested(List<FundingUpdateRequest> requests)
        {
            if (requests != null && requests.Count > 0)
            {
                FundingUpdateMaster.Start(requests);
            }
        }

        private void FundingDownloadUi_Closed(object sender, EventArgs e)
        {
            if (_fundingDownloadUi != null)
            {
                _fundingDownloadUi.DownloadRequestedEvent -= FundingDownloadUi_DownloadRequested;
                _fundingDownloadUi.Closed -= FundingDownloadUi_Closed;
                _fundingDownloadUi = null;
            }
        }

        private void FundingJobManager_LogMessageEvent(string message, LogMessageType type)
        {
            _server.SendLogMessage(message, type);
        }

        private void FundingJobManager_ProgressChangedEvent(int done, int total)
        {
            try
            {
                if (Dispatcher.CheckAccess() == false)
                {
                    Dispatcher.Invoke(new Action(delegate { SetProgressText(FundingUpdateMaster.CurrentExchange, done, total, false); }));
                    return;
                }

                SetProgressText(FundingUpdateMaster.CurrentExchange, done, total, false);
            }
            catch (Exception error)
            {
                _server.SendLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void FundingJobManager_FinishedEvent(FundingUpdateResult result)
        {
            try
            {
                if (result != null && result.NoData.Count > 0)
                {
                    string names = string.Join(", ", result.NoData);
                    _server.SendLogMessage(result.NoData.Count + " " + OsLocalization.ConvertToLocString("Eng:securities have no funding data_Ru:бумаг без данных фандинга_") + ": " + names, LogMessageType.System);
                }

                if (Dispatcher.CheckAccess() == false)
                {
                    Dispatcher.Invoke(new Action(delegate
                    {
                        RefreshFundingStatus(FundingUpdateMaster.CurrentExchange);
                        SetProgressText(FundingUpdateMaster.CurrentExchange, FundingUpdateMaster.Total, FundingUpdateMaster.Total, true);
                    }));
                    return;
                }

                RefreshFundingStatus(FundingUpdateMaster.CurrentExchange);
                SetProgressText(FundingUpdateMaster.CurrentExchange, FundingUpdateMaster.Total, FundingUpdateMaster.Total, true);
            }
            catch (Exception error)
            {
                _server.SendLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void SetProgressText(FundingExchange exchange, int done, int total, bool finished)
        {
            System.Windows.Controls.Label label = null;

            switch (exchange)
            {
                case FundingExchange.Moex: label = LabelFundingMoexProgress; break;
                case FundingExchange.Bybit: label = LabelFundingBybitProgress; break;
                case FundingExchange.Binance: label = LabelFundingBinanceProgress; break;
            }

            if (label != null)
            {
                string text = done + "/" + total;

                if (finished)
                {
                    text += " (" + OsLocalization.ConvertToLocString("Eng:done_Ru:готово_") + ")";
                }

                label.Content = text;
            }
        }

        private void RefreshFundingStatus(FundingExchange exchange)
        {
            string root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Wiki", "Funding");
            int count = 0;

            switch (exchange)
            {
                case FundingExchange.Moex: count = new MoexFundingStore(root).GetSecurityNames().Count; break;
                case FundingExchange.Bybit: count = new BybitFundingStore(root).GetSecurityNames().Count; break;
                case FundingExchange.Binance: count = new BinanceFundingStore(root).GetSecurityNames().Count; break;
            }

            string text = count + " " + OsLocalization.Market.LabelFundingSecurities;

            switch (exchange)
            {
                case FundingExchange.Moex: LabelFundingMoexStatus.Content = text; break;
                case FundingExchange.Bybit: LabelFundingBybitStatus.Content = text; break;
                case FundingExchange.Binance: LabelFundingBinanceStatus.Content = text; break;
            }
        }

        private FundingGridController _fundingGridMoex;

        private FundingGridController _fundingGridBybit;

        private FundingGridController _fundingGridBinance;

        private bool _needToRePaintFundingGrid;

        private void _server_FundingRecordsChangedEvent()
        {
            _needToRePaintFundingGrid = true;
        }

        private void PaintFundingGrids()
        {
            if (_server == null || _uiIsClosed)
            {
                return;
            }

            if (Dispatcher.CheckAccess() == false)
            {
                Dispatcher.Invoke(new Action(PaintFundingGrids));
                return;
            }

            List<FundingAccrualRecord> records = _server.GetFundingRecordsSnapshot();

            if (_fundingGridMoex != null) _fundingGridMoex.Refresh(records);
            if (_fundingGridBybit != null) _fundingGridBybit.Refresh(records);
            if (_fundingGridBinance != null) _fundingGridBinance.Refresh(records);
        }

        private void DeleteFundingGrids()
        {
            FundingUpdateMaster.ProgressChangedEvent -= FundingJobManager_ProgressChangedEvent;
            FundingUpdateMaster.FinishedEvent -= FundingJobManager_FinishedEvent;
            FundingUpdateMaster.LogMessageEvent -= FundingJobManager_LogMessageEvent;

            if (_fundingDownloadUi != null)
            {
                _fundingDownloadUi.DownloadRequestedEvent -= FundingDownloadUi_DownloadRequested;
                _fundingDownloadUi.Closed -= FundingDownloadUi_Closed;
                _fundingDownloadUi.Close();
                _fundingDownloadUi = null;
            }

            CheckBoxFundingMoexIsOn.Click -= CheckBoxFundingMoexIsOn_Click;
            CheckBoxFundingBybitIsOn.Click -= CheckBoxFundingBybitIsOn_Click;
            CheckBoxFundingBinanceIsOn.Click -= CheckBoxFundingBinanceIsOn_Click;
            ComboBoxFundingMoexTimeZone.SelectionChanged -= ComboBoxFundingMoexTimeZone_SelectionChanged;
            ComboBoxFundingBybitTimeZone.SelectionChanged -= ComboBoxFundingBybitTimeZone_SelectionChanged;
            ComboBoxFundingBinanceTimeZone.SelectionChanged -= ComboBoxFundingBinanceTimeZone_SelectionChanged;
            ButtonOpenFundingMoex.Click -= ButtonOpenFundingMoex_Click;
            ButtonOpenFundingBybit.Click -= ButtonOpenFundingBybit_Click;
            ButtonOpenFundingBinance.Click -= ButtonOpenFundingBinance_Click;
            ButtonDownloadFundingMoex.Click -= ButtonDownloadFundingMoex_Click;
            ButtonDownloadFundingBybit.Click -= ButtonDownloadFundingBybit_Click;
            ButtonDownloadFundingBinance.Click -= ButtonDownloadFundingBinance_Click;

            CheckBoxFundingMoexAutoUpdate.Checked -= CheckBoxFundingAutoUpdate_Changed;
            CheckBoxFundingMoexAutoUpdate.Unchecked -= CheckBoxFundingAutoUpdate_Changed;
            TextBoxFundingMoexInterval.TextChanged -= TextBoxFundingInterval_TextChanged;
            CheckBoxFundingBybitAutoUpdate.Checked -= CheckBoxFundingAutoUpdate_Changed;
            CheckBoxFundingBybitAutoUpdate.Unchecked -= CheckBoxFundingAutoUpdate_Changed;
            TextBoxFundingBybitInterval.TextChanged -= TextBoxFundingInterval_TextChanged;
            CheckBoxFundingBinanceAutoUpdate.Checked -= CheckBoxFundingAutoUpdate_Changed;
            CheckBoxFundingBinanceAutoUpdate.Unchecked -= CheckBoxFundingAutoUpdate_Changed;
            TextBoxFundingBinanceInterval.TextChanged -= TextBoxFundingInterval_TextChanged;

            if (_fundingGridMoex != null) { _fundingGridMoex.Dispose(); _fundingGridMoex = null; }
            if (_fundingGridBybit != null) { _fundingGridBybit.Dispose(); _fundingGridBybit = null; }
            if (_fundingGridBinance != null) { _fundingGridBinance.Dispose(); _fundingGridBinance = null; }
        }

        private List<FundingAccrualRecord> GetFundingRecordsSafe()
        {
            if (_server == null || _uiIsClosed)
            {
                return new List<FundingAccrualRecord>();
            }

            return _server.GetFundingRecordsSnapshot();
        }

        private sealed class FundingGridController
        {
            private const string AllFilter = "All";

            private readonly FundingExchange _exchange;

            private readonly WindowsFormsHost _host;

            private readonly System.Windows.Controls.ComboBox _comboSec;

            private readonly System.Windows.Controls.ComboBox _comboBot;

            private readonly System.Windows.Controls.Button _buttonFirst;

            private readonly System.Windows.Controls.Button _buttonPrev;

            private readonly System.Windows.Controls.Button _buttonNext;

            private readonly System.Windows.Controls.Button _buttonLast;

            private readonly System.Windows.Controls.Label _labelPage;

            private readonly System.Windows.Controls.ComboBox _comboPageSize;

            private readonly System.Windows.Controls.Label _labelSummary;

            private readonly CultureInfo _culture;

            private readonly Func<List<FundingAccrualRecord>> _getRecords;

            private DataGridView _grid;

            private int _currentPage;

            private int _pageSize = 100;

            private bool _updatingFilters;

            public FundingGridController(FundingExchange exchange,
                WindowsFormsHost host,
                System.Windows.Controls.ComboBox comboSec,
                System.Windows.Controls.ComboBox comboBot,
                System.Windows.Controls.Button buttonFirst,
                System.Windows.Controls.Button buttonPrev,
                System.Windows.Controls.Button buttonNext,
                System.Windows.Controls.Button buttonLast,
                System.Windows.Controls.Label labelPage,
                System.Windows.Controls.ComboBox comboPageSize,
                System.Windows.Controls.Label labelSummary,
                System.Windows.Controls.Label labelFilterSec,
                System.Windows.Controls.Label labelFilterBot,
                CultureInfo culture,
                Func<List<FundingAccrualRecord>> getRecords)
            {
                _exchange = exchange;
                _host = host;
                _comboSec = comboSec;
                _comboBot = comboBot;
                _buttonFirst = buttonFirst;
                _buttonPrev = buttonPrev;
                _buttonNext = buttonNext;
                _buttonLast = buttonLast;
                _labelPage = labelPage;
                _comboPageSize = comboPageSize;
                _labelSummary = labelSummary;
                _culture = culture;
                _getRecords = getRecords;

                labelFilterSec.Content = OsLocalization.ConvertToLocString("Eng:Security_Ru:Бумага_");
                labelFilterBot.Content = OsLocalization.ConvertToLocString("Eng:Bot_Ru:Бот_");

                CreateGrid();
                InitFilterCombo(_comboSec);
                InitFilterCombo(_comboBot);

                _comboPageSize.Items.Add(100);
                _comboPageSize.Items.Add(500);
                _comboPageSize.Items.Add(1000);
                _comboPageSize.SelectedItem = 100;

                _comboSec.SelectionChanged += Filter_SelectionChanged;
                _comboBot.SelectionChanged += Filter_SelectionChanged;
                _comboPageSize.SelectionChanged += PageSize_SelectionChanged;
                _buttonFirst.Click += ButtonFirst_Click;
                _buttonPrev.Click += ButtonPrev_Click;
                _buttonNext.Click += ButtonNext_Click;
                _buttonLast.Click += ButtonLast_Click;
            }

            public void Dispose()
            {
                _comboSec.SelectionChanged -= Filter_SelectionChanged;
                _comboBot.SelectionChanged -= Filter_SelectionChanged;
                _comboPageSize.SelectionChanged -= PageSize_SelectionChanged;
                _buttonFirst.Click -= ButtonFirst_Click;
                _buttonPrev.Click -= ButtonPrev_Click;
                _buttonNext.Click -= ButtonNext_Click;
                _buttonLast.Click -= ButtonLast_Click;

                if (_grid != null)
                {
                    _grid.DataError -= Grid_DataError;
                    DataGridFactory.ClearLinks(_grid);
                    _grid.Rows.Clear();
                    _grid.Columns.Clear();
                    _grid.DataSource = null;
                    _host.Child = null;
                    _grid.Dispose();
                    _grid = null;
                }
            }

            public void Refresh(List<FundingAccrualRecord> allRecords)
            {
                if (_grid == null)
                {
                    return;
                }

                if (_host.Dispatcher.CheckAccess() == false)
                {
                    _host.Dispatcher.Invoke(new Action(delegate { Refresh(allRecords); }));
                    return;
                }

                try
                {
                    // Detach grid from host before mutating rows (same pattern as JournalUi2 PaintOpen/ClosePositionGrid),
                    // so a closing ComboBox popup does not leave the WindowsFormsHost child hidden.
                    _host.Child = null;

                    List<FundingAccrualRecord> forExchange = new List<FundingAccrualRecord>();

                    for (int i = 0; i < allRecords.Count; i++)
                    {
                        if (allRecords[i].Exchange == _exchange)
                        {
                            forExchange.Add(allRecords[i]);
                        }
                    }

                    string selectedSec = UpdateFilterItems(_comboSec, forExchange, true);
                    string selectedBot = UpdateFilterItems(_comboBot, forExchange, false);

                    List<FundingAccrualRecord> filtered = new List<FundingAccrualRecord>();
                    decimal sum = 0;

                    for (int i = forExchange.Count - 1; i >= 0; i--)
                    {
                        FundingAccrualRecord record = forExchange[i];

                        if (selectedSec != AllFilter && record.SecurityName != selectedSec)
                        {
                            continue;
                        }

                        if (selectedBot != AllFilter && record.BotName != selectedBot)
                        {
                            continue;
                        }

                        filtered.Add(record);
                        sum += record.Amount;
                    }

                    int totalPages = filtered.Count == 0 ? 1 : (filtered.Count + _pageSize - 1) / _pageSize;

                    if (_currentPage > totalPages - 1)
                    {
                        _currentPage = totalPages - 1;
                    }

                    if (_currentPage < 0)
                    {
                        _currentPage = 0;
                    }

                    _grid.Rows.Clear();

                    int start = _currentPage * _pageSize;
                    int end = Math.Min(start + _pageSize, filtered.Count);

                    System.Drawing.Color positiveColor = ThemeManager.GetColorWinForms("MarketDepthBidColor");
                    System.Drawing.Color negativeColor = ThemeManager.GetColorWinForms("MarketDepthAskColor");

                    List<DataGridViewRow> rows = new List<DataGridViewRow>(Math.Max(0, end - start));

                    for (int i = start; i < end; i++)
                    {
                        FundingAccrualRecord record = filtered[i];
                        DataGridViewRow row = new DataGridViewRow();

                        AddCell(row, record.EventTime.ToString("dd.MM.yyyy HH:mm", _culture));
                        AddCell(row, record.SecurityName);
                        AddCell(row, record.BotName);
                        AddCell(row, record.Direction.ToString());
                        AddCell(row, record.Volume.ToStringWithNoEndZero());
                        AddCell(row, record.Price.ToStringWithNoEndZero());

                        string rateText = record.Rate != null
                            ? (record.Rate.Value * 100).ToStringWithNoEndZero() + "%"
                            : "swap " + record.SwapRate.ToStringWithNoEndZero();
                        AddCell(row, rateText);

                        int amountCellIndex = row.Cells.Count;
                        AddCell(row, (record.Amount > 0 ? "+" : "") + record.Amount.ToStringWithNoEndZero() + " " + record.Currency);
                        row.Cells[amountCellIndex].Style.ForeColor = record.Amount > 0 ? positiveColor : negativeColor;

                        rows.Add(row);
                    }

                    if (rows.Count > 0)
                    {
                        _grid.Rows.AddRange(rows.ToArray());
                    }

                    _labelPage.Content = (_currentPage + 1) + " / " + totalPages;
                    _buttonFirst.IsEnabled = _currentPage > 0;
                    _buttonPrev.IsEnabled = _currentPage > 0;
                    _buttonNext.IsEnabled = _currentPage < totalPages - 1;
                    _buttonLast.IsEnabled = _currentPage < totalPages - 1;

                    string currency = filtered.Count > 0 ? filtered[0].Currency : (_exchange == FundingExchange.Moex ? "RUB" : "USDT");
                    _labelSummary.Content = OsLocalization.ConvertToLocString("Eng:Events_Ru:Событий_") + ": " + filtered.Count
                        + " | " + OsLocalization.ConvertToLocString("Eng:Sum_Ru:Сумма_") + ": "
                        + (sum > 0 ? "+" : "") + sum.ToStringWithNoEndZero() + " " + currency;
                }
                catch (Exception error)
                {
                    ServerMaster.SendNewLogMessage("FundingGridController.Refresh error: " + error, LogMessageType.Error);
                }
                finally
                {
                    if (_grid != null && _host != null)
                    {
                        _host.Child = _grid;
                    }
                }
            }

            private void CreateGrid()
            {
                _grid = DataGridFactory.GetDataGridView(DataGridViewSelectionMode.FullRowSelect, DataGridViewAutoSizeRowsMode.None);
                _grid.ScrollBars = ScrollBars.Vertical;
                _grid.Dock = DockStyle.Fill;
                _grid.AllowUserToAddRows = false;
                _grid.AllowUserToDeleteRows = false;
                _grid.ReadOnly = true;

                AddColumn(OsLocalization.ConvertToLocString("Eng:Time_Ru:Время_"), 115);
                AddColumn(OsLocalization.ConvertToLocString("Eng:Security_Ru:Бумага_"), 105);
                AddColumn(OsLocalization.ConvertToLocString("Eng:Bot_Ru:Бот_"), 110);
                AddColumn(OsLocalization.ConvertToLocString("Eng:Side_Ru:Сторона_"), 55);
                AddColumn(OsLocalization.ConvertToLocString("Eng:Volume_Ru:Объём_"), 85);
                AddColumn(OsLocalization.ConvertToLocString("Eng:Price_Ru:Цена_"), 85);
                AddColumn(OsLocalization.ConvertToLocString("Eng:Rate_Ru:Ставка_"), 75);
                AddColumn(OsLocalization.ConvertToLocString("Eng:Amount_Ru:Сумма_"), 110);

                _grid.DataError += Grid_DataError;
                _host.Child = _grid;
            }

            private void AddColumn(string header, int width)
            {
                DataGridViewTextBoxColumn column = new DataGridViewTextBoxColumn();
                column.HeaderText = header;
                column.Width = width;
                column.ReadOnly = true;
                column.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
                column.FillWeight = width;
                _grid.Columns.Add(column);
            }

            private static void AddCell(DataGridViewRow row, string value)
            {
                DataGridViewTextBoxCell cell = new DataGridViewTextBoxCell();
                cell.Value = value;
                row.Cells.Add(cell);
            }

            private void InitFilterCombo(System.Windows.Controls.ComboBox combo)
            {
                _updatingFilters = true;
                combo.Items.Clear();
                combo.Items.Add(AllFilter);
                combo.SelectedItem = AllFilter;
                _updatingFilters = false;
            }

            private string UpdateFilterItems(System.Windows.Controls.ComboBox combo, List<FundingAccrualRecord> records, bool bySecurity)
            {
                string current = combo.SelectedItem == null ? AllFilter : combo.SelectedItem.ToString();
                List<string> values = new List<string>();

                for (int i = 0; i < records.Count; i++)
                {
                    string value = bySecurity ? records[i].SecurityName : records[i].BotName;

                    if (string.IsNullOrEmpty(value) == false && values.Contains(value) == false)
                    {
                        values.Add(value);
                    }
                }

                values.Sort();

                if (values.Count == combo.Items.Count - 1)
                {
                    bool same = true;

                    for (int i = 0; i < values.Count; i++)
                    {
                        if (values[i] != combo.Items[i + 1].ToString())
                        {
                            same = false;
                            break;
                        }
                    }

                    if (same)
                    {
                        return current;
                    }
                }

                _updatingFilters = true;
                combo.Items.Clear();
                combo.Items.Add(AllFilter);

                for (int i = 0; i < values.Count; i++)
                {
                    combo.Items.Add(values[i]);
                }

                combo.SelectedItem = values.Contains(current) ? current : AllFilter;
                _updatingFilters = false;

                return combo.SelectedItem.ToString();
            }

            private void Filter_SelectionChanged(object sender, SelectionChangedEventArgs e)
            {
                try
                {
                    if (_updatingFilters)
                    {
                        return;
                    }

                    _currentPage = 0;
                    Refresh(GetRecordsFromServer());
                }
                catch (Exception error)
                {
                    ServerMaster.SendNewLogMessage(error.ToString(), LogMessageType.Error);
                }
            }

            private void PageSize_SelectionChanged(object sender, SelectionChangedEventArgs e)
            {
                try
                {
                    if (_updatingFilters || _comboPageSize.SelectedItem == null)
                    {
                        return;
                    }

                    _pageSize = (int)_comboPageSize.SelectedItem;
                    _currentPage = 0;
                    Refresh(GetRecordsFromServer());
                }
                catch (Exception error)
                {
                    ServerMaster.SendNewLogMessage(error.ToString(), LogMessageType.Error);
                }
            }

            private void ButtonFirst_Click(object sender, RoutedEventArgs e)
            {
                try { _currentPage = 0; Refresh(GetRecordsFromServer()); }
                catch (Exception error) { ServerMaster.SendNewLogMessage(error.ToString(), LogMessageType.Error); }
            }

            private void ButtonPrev_Click(object sender, RoutedEventArgs e)
            {
                try
                {
                    if (_currentPage > 0)
                    {
                        _currentPage--;
                        Refresh(GetRecordsFromServer());
                    }
                }
                catch (Exception error) { ServerMaster.SendNewLogMessage(error.ToString(), LogMessageType.Error); }
            }

            private void ButtonNext_Click(object sender, RoutedEventArgs e)
            {
                try { _currentPage++; Refresh(GetRecordsFromServer()); }
                catch (Exception error) { ServerMaster.SendNewLogMessage(error.ToString(), LogMessageType.Error); }
            }

            private void ButtonLast_Click(object sender, RoutedEventArgs e)
            {
                try
                {
                    _currentPage = int.MaxValue / 2;
                    Refresh(GetRecordsFromServer());
                }
                catch (Exception error) { ServerMaster.SendNewLogMessage(error.ToString(), LogMessageType.Error); }
            }

            private List<FundingAccrualRecord> GetRecordsFromServer()
            {
                return _getRecords == null ? new List<FundingAccrualRecord>() : _getRecords();
            }

            private void Grid_DataError(object sender, DataGridViewDataErrorEventArgs e)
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
        }

        #endregion

        #region Dividends

        private DataGridView _gridDividends;
        private bool _needToRePaintDividendsGrid;

        private void CheckBoxDividendsIsOn_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                _server.DividendsIsOn = CheckBoxDividendsIsOn.IsChecked.Value;
            }
            catch (Exception ex)
            {
                _server?.SendLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void ButtonOpenDataBaseDividends_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string path = AppDomain.CurrentDomain.BaseDirectory + "Wiki\\Dividends";

                if (!Directory.Exists(path))
                {
                    Directory.CreateDirectory(path);
                }

                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = path,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                _server?.SendLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private async void ButtonDivsUpdateBase_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (WikiMaster.IsUpdating)
                {
                    return;
                }

                AcceptDialogUi dialog = new AcceptDialogUi(OsLocalization.Market.Label339);
                dialog.ShowDialog();

                if (!dialog.UserAcceptAction)
                {
                    return;
                }

                ButtonDivsUpdateBase.IsEnabled = false;

                await Task.Run(() => WikiMaster.UpdateDividendsBase());

                if (IsLoaded)
                {
                    ButtonDivsUpdateBase.IsEnabled = true;
                    PaintDividendsGrid();
                }
            }
            catch (Exception error)
            {
                if (IsLoaded)
                {
                    ButtonDivsUpdateBase.IsEnabled = true;
                }

                _server?.SendLogMessage($"ButtonDivsUpdateBase_Click error: {error}", LogMessageType.Error);
            }
        }

        public void CreateDividendsGrid()
        {
            _gridDividends = DataGridFactory.GetDataGridView(DataGridViewSelectionMode.FullRowSelect, DataGridViewAutoSizeRowsMode.AllCells);
            _gridDividends.ScrollBars = ScrollBars.Vertical;
            _gridDividends.Dock = DockStyle.Fill;

            DataGridViewTextBoxCell cell0 = new DataGridViewTextBoxCell();
            cell0.Style = _gridDividends.DefaultCellStyle;

            DataGridViewColumn column0 = new DataGridViewColumn();
            column0.CellTemplate = cell0;
            column0.HeaderText = OsLocalization.Market.Label333;
            column0.ReadOnly = true;
            column0.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            column0.FillWeight = 25;
            column0.MinimumWidth = 80;
            _gridDividends.Columns.Add(column0);

            DataGridViewColumn column1 = new DataGridViewColumn();
            column1.CellTemplate = cell0;
            column1.HeaderText = OsLocalization.Market.Label334;
            column1.ReadOnly = true;
            column1.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            column1.FillWeight = 20;
            column1.MinimumWidth = 90;
            _gridDividends.Columns.Add(column1);

            DataGridViewColumn column2 = new DataGridViewColumn();
            column2.CellTemplate = cell0;
            column2.HeaderText = OsLocalization.Market.LabelPaymentDate;
            column2.ReadOnly = true;
            column2.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            column2.FillWeight = 25;
            column2.MinimumWidth = 90;
            _gridDividends.Columns.Add(column2);

            DataGridViewColumn column3 = new DataGridViewColumn();
            column3.CellTemplate = cell0;
            column3.HeaderText = OsLocalization.Market.Label335;
            column3.ReadOnly = true;
            column3.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            column3.FillWeight = 25;
            column3.MinimumWidth = 90;
            _gridDividends.Columns.Add(column3);

            DataGridViewColumn column4 = new DataGridViewColumn();
            column4.CellTemplate = cell0;
            column4.HeaderText = OsLocalization.Market.Label336;
            column4.ReadOnly = true;
            column4.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            column4.FillWeight = 25;
            column4.MinimumWidth = 90;
            _gridDividends.Columns.Add(column4);

            HostDividends.Child = _gridDividends;
        }

        public void PaintDividendsGrid()
        {
            try
            {
                if (_gridDividends.InvokeRequired)
                {
                    _gridDividends.Invoke(new Action(PaintDividendsGrid));
                    return;
                }

                _gridDividends.Rows.Clear();

                List<DividendInfo> payments;

                lock (_server.DividendPayments)
                {
                    payments = new List<DividendInfo>(_server.DividendPayments);
                }

                payments = payments.OrderByDescending(p => p.PaymentDate).ToList();

                for (int i = 0; i < payments.Count; i++)
                {
                    DividendInfo payment = payments[i];

                    DataGridViewRow row = new DataGridViewRow();
                    row.Cells.Add(new DataGridViewTextBoxCell());
                    row.Cells[0].Value = payment.SecurityName;

                    row.Cells.Add(new DataGridViewTextBoxCell());
                    row.Cells[1].Value = payment.PositionCreateDate.ToString("dd.MM.yyyy", _currentCulture);

                    row.Cells.Add(new DataGridViewTextBoxCell());
                    row.Cells[2].Value = payment.PaymentDate.ToString("dd.MM.yyyy", _currentCulture);

                    row.Cells.Add(new DataGridViewTextBoxCell());
                    row.Cells[3].Value = payment.Sum.ToString(_currentCulture);

                    row.Cells.Add(new DataGridViewTextBoxCell());
                    row.Cells[4].Value = payment.BotName;

                    _gridDividends.Rows.Add(row);
                }
            }
            catch (Exception error)
            {
                try
                {
                    _server.SendLogMessage(error.ToString(), LogMessageType.Error);
                }
                catch
                {
                    // ignore
                }
            }
        }

        private void _server_DividendPaymentsChangedEvent()
        {
            _needToRePaintDividendsGrid = true;
        }

        private void DividendsGridPainterWorkerPlace()
        {
            while (true)
            {
                Thread.Sleep(5000);

                if (_uiIsClosed)
                {
                    return;
                }

                if (_needToRePaintDividendsGrid)
                {
                    _needToRePaintDividendsGrid = false;
                    PaintDividendsGrid();
                }

                if (_needToRePaintFundingGrid)
                {
                    _needToRePaintFundingGrid = false;
                    PaintFundingGrids();
                }

                if (_needToRePaintMarginGrid)
                {
                    _needToRePaintMarginGrid = false;
                    PaintMarginPaymentsGrid();
                }

                if (_needToRePaintTaxesGrid)
                {
                    _needToRePaintTaxesGrid = false;
                    PaintTaxPaymentsGrid();
                }
            }
        }

        #endregion

        #region Help buttons

        private List<string> _availableDataTypes = new List<string>();

        private SecurityTesterDataType? GetRequiredDataType(TesterDataType type)
        {
            if (type == TesterDataType.Candle)
            {
                return SecurityTesterDataType.Candle;
            }
            if (type == TesterDataType.TickAllCandleState || type == TesterDataType.TickOnlyReadyCandle)
            {
                return SecurityTesterDataType.Tick;
            }
            if (type == TesterDataType.MarketDepthAllCandleState || type == TesterDataType.MarketDepthOnlyReadyCandle)
            {
                return SecurityTesterDataType.MarketDepth;
            }
            return null;
        }

        private void CheckDataTypeMatch()
        {
            try
            {
                if (_server == null)
                {
                    return;
                }

                SecurityTesterDataType? required = GetRequiredDataType(_server.TypeTesterData);

                bool mismatch = false;
                List<string> available = new List<string>();

                if (required.HasValue && _server.SecuritiesTester != null && _server.SecuritiesTester.Count > 0)
                {
                    for (int i = 0; i < _server.SecuritiesTester.Count; i++)
                    {
                        string name = _server.SecuritiesTester[i].DataType.ToString();
                        if (available.Contains(name) == false)
                        {
                            available.Add(name);
                        }
                    }

                    bool haveRequired = false;
                    for (int i = 0; i < _server.SecuritiesTester.Count; i++)
                    {
                        if (_server.SecuritiesTester[i].DataType == required.Value)
                        {
                            haveRequired = true;
                            break;
                        }
                    }

                    mismatch = haveRequired == false;
                }

                if (mismatch)
                {
                    Label25.Foreground = System.Windows.Media.Brushes.Red;
                    ComboBoxDataType.Foreground = System.Windows.Media.Brushes.Red;
                    ButtonHelpDataType.Visibility = Visibility.Visible;
                }
            else
            {
                Label25.ClearValue(System.Windows.Controls.Control.ForegroundProperty);
                ComboBoxDataType.ClearValue(System.Windows.Controls.Control.ForegroundProperty);
                ButtonHelpDataType.Visibility = Visibility.Collapsed;
            }

                _availableDataTypes = available;
            }
            catch (Exception ex)
            {
                ServerMaster.SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void ButtonHelpDataType_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string available = string.Join(", ", _availableDataTypes);

                string eng = "The selected transmission type " + _server.TypeTesterData + " does not match the loaded data. The data set contains " + available + ". Switch the transmission type to match the available data.";
                string ru = "Выбранный тип трансляции " + _server.TypeTesterData + " не соответствует загруженным данным. В выбранном наборе данных есть " + available + ". Переключите тип трансляции на доступный в данных.";

                CustomMessageBoxUi boxUi = new CustomMessageBoxUi(OsLocalization.ConvertToLocString("Eng:" + eng + "_Ru:" + ru + "_"));
                boxUi.ShowDialog();
            }
            catch (Exception ex)
            {
                ServerMaster.SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void ButtonHelpDividends_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                CustomMessageBoxUi boxUi = new CustomMessageBoxUi(OsLocalization.Market.LabelHelpDividends);
                boxUi.ShowDialog();
            }
            catch (Exception ex)
            {
                ServerMaster.SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void ButtonHelpMargin_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                CustomMessageBoxUi boxUi = new CustomMessageBoxUi(OsLocalization.Market.LabelHelpMargin);
                boxUi.ShowDialog();
            }
            catch (Exception ex)
            {
                ServerMaster.SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void ButtonHelpTaxes_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                CustomMessageBoxUi boxUi = new CustomMessageBoxUi(OsLocalization.Market.LabelHelpTaxes);
                boxUi.ShowDialog();
            }
            catch (Exception ex)
            {
                ServerMaster.SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        #endregion

        #region Margin

        private DataGridView _gridMarginSumm;
        private DataGridView _gridMarginPayments;
        private YearRateGridEditor _marginPercentEditor;
        private bool _needToRePaintMarginGrid;

        private void ComboBoxMarginRegime_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            try
            {
                if (ComboBoxMarginRegime.SelectedItem == null)
                {
                    return;
                }

                _server.MarginRegime = ComboBoxMarginRegime.SelectedItem.ToString();
                UpdateMarginSettingsGrid();
            }
            catch (Exception ex)
            {
                ServerMaster.SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void UpdateMarginSettingsGrid()
        {
            try
            {
                // таблица настроек видна всегда, в режиме Off — по последнему рабочему режиму
                if (_server.MarginRegime == "Summ"
                    || _server.MarginRegime == "Percent")
                {
                    _marginSettingsGridRegime = _server.MarginRegime;
                }

                if (_marginSettingsGridRegime == "Summ")
                {
                    HostMarginSettings.Child = _gridMarginSumm;
                }
                else
                {
                    HostMarginSettings.Child = _marginPercentEditor.Grid;
                }
            }
            catch (Exception ex)
            {
                ServerMaster.SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private string _marginSettingsGridRegime = "Percent";

        private void CreateMarginGrids()
        {
            _gridMarginSumm = DataGridFactory.GetDataGridView(DataGridViewSelectionMode.FullRowSelect, DataGridViewAutoSizeRowsMode.AllCells);
            _gridMarginSumm.Dock = DockStyle.Fill;
            _gridMarginSumm.ScrollBars = ScrollBars.Vertical;
            _gridMarginSumm.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            _gridMarginSumm.ColumnCount = 3;
            _gridMarginSumm.RowCount = 31;
            _gridMarginSumm.Columns[0].HeaderText = "#";
            _gridMarginSumm.Columns[1].HeaderText = OsLocalization.ConvertToLocString("Eng:Year_" + "Ru:Год_");
            _gridMarginSumm.Columns[2].HeaderText = "";
            _gridMarginSumm.Columns[0].ReadOnly = true;
            _gridMarginSumm.Columns[1].ReadOnly = true;
            _gridMarginSumm.Columns[2].ReadOnly = true;
            _gridMarginSumm.Columns[0].FillWeight = 10;
            _gridMarginSumm.Columns[1].FillWeight = 45;
            _gridMarginSumm.Columns[2].FillWeight = 45;

            foreach (DataGridViewColumn column in _gridMarginSumm.Columns)
            {
                column.SortMode = DataGridViewColumnSortMode.NotSortable;
                column.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            }

            for (int i = 0; i < _gridMarginSumm.Rows.Count; i++)
            {
                DataGridViewButtonCell buttonCell = new DataGridViewButtonCell();
                _gridMarginSumm.Rows[i].Cells[2] = buttonCell;

                _gridMarginSumm.Rows[i].Cells[0].Value = i + 1;
                _gridMarginSumm.Rows[i].Cells[1].Value = 2000 + i;
                _gridMarginSumm.Rows[i].Cells[2].Value = OsLocalization.ConvertToLocString("Eng:Settings_Ru:Настроить_");
            }

            _gridMarginSumm.CellClick += _gridMarginSumm_CellClick;
            _gridMarginSumm.DataError += _grid_DataError;

            _marginPercentEditor = new YearRateGridEditor(_server.GetMarginTablePercent, _server.SetMarginTablePercent);

            _gridMarginPayments = CreateChargesGrid();
            HostMarginPayments.Child = _gridMarginPayments;
        }

        private void _gridMarginSumm_CellClick(object sender, DataGridViewCellEventArgs e)
        {
            try
            {
                if (e.ColumnIndex != 2
                    || e.RowIndex < 0)
                {
                    return;
                }

                int year = 0;
                int.TryParse(_gridMarginSumm.Rows[e.RowIndex].Cells[1].Value?.ToString(), out year);

                if (year == 0)
                {
                    return;
                }

                Dictionary<int, List<ListTableSumm>> table = _server.GetMarginTableSumm();

                if (table == null
                    || table.ContainsKey(year) == false)
                {
                    return;
                }

                TesterMarginRatesEditUi window = new TesterMarginRatesEditUi(_server, table[year], year);
            }
            catch (Exception ex)
            {
                ServerMaster.SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        public void PaintMarginPaymentsGrid()
        {
            try
            {
                if (_gridMarginPayments.InvokeRequired)
                {
                    _gridMarginPayments.Invoke(new Action(PaintMarginPaymentsGrid));
                    return;
                }

                PaintChargesGrid(_gridMarginPayments, _server.MarginPayments);
            }
            catch (Exception error)
            {
                try
                {
                    _server.SendLogMessage(error.ToString(), LogMessageType.Error);
                }
                catch
                {
                    // ignore
                }
            }
        }

        private void _server_MarginPaymentsChangedEvent()
        {
            _needToRePaintMarginGrid = true;
        }

        #endregion

        #region Taxes

        private DataGridView _gridTaxPayments;
        private YearRateGridEditor _taxRateEditor;
        private bool _needToRePaintTaxesGrid;

        private void CheckBoxTaxesIsOn_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                _server.TaxesIsOn = CheckBoxTaxesIsOn.IsChecked.Value;
            }
            catch (Exception ex)
            {
                ServerMaster.SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void CreateTaxGrids()
        {
            _taxRateEditor = new YearRateGridEditor(_server.GetTaxTable, _server.SetTaxTable);
            HostTaxSettings.Child = _taxRateEditor.Grid;

            _gridTaxPayments = CreateChargesGrid();
            HostTaxPayments.Child = _gridTaxPayments;
        }

        public void PaintTaxPaymentsGrid()
        {
            try
            {
                if (_gridTaxPayments.InvokeRequired)
                {
                    _gridTaxPayments.Invoke(new Action(PaintTaxPaymentsGrid));
                    return;
                }

                PaintChargesGrid(_gridTaxPayments, _server.TaxPayments);
            }
            catch (Exception error)
            {
                try
                {
                    _server.SendLogMessage(error.ToString(), LogMessageType.Error);
                }
                catch
                {
                    // ignore
                }
            }
        }

        private void _server_TaxPaymentsChangedEvent()
        {
            _needToRePaintTaxesGrid = true;
        }

        #endregion

        #region Charges grids service

        private DataGridView CreateChargesGrid()
        {
            DataGridView grid = DataGridFactory.GetDataGridView(DataGridViewSelectionMode.FullRowSelect, DataGridViewAutoSizeRowsMode.AllCells);
            grid.ScrollBars = ScrollBars.Vertical;
            grid.Dock = DockStyle.Fill;

            DataGridViewTextBoxCell cell0 = new DataGridViewTextBoxCell();
            cell0.Style = grid.DefaultCellStyle;

            DataGridViewColumn column0 = new DataGridViewColumn();
            column0.CellTemplate = cell0;
            column0.HeaderText = OsLocalization.Market.LabelChargeDate;
            column0.ReadOnly = true;
            column0.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            column0.FillWeight = 25;
            column0.MinimumWidth = 90;
            grid.Columns.Add(column0);

            DataGridViewColumn column1 = new DataGridViewColumn();
            column1.CellTemplate = cell0;
            column1.HeaderText = OsLocalization.Market.Label335;
            column1.ReadOnly = true;
            column1.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            column1.FillWeight = 20;
            column1.MinimumWidth = 80;
            grid.Columns.Add(column1);

            DataGridViewColumn column2 = new DataGridViewColumn();
            column2.CellTemplate = cell0;
            column2.HeaderText = OsLocalization.Market.Label336;
            column2.ReadOnly = true;
            column2.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            column2.FillWeight = 25;
            column2.MinimumWidth = 80;
            grid.Columns.Add(column2);

            DataGridViewColumn column3 = new DataGridViewColumn();
            column3.CellTemplate = cell0;
            column3.HeaderText = OsLocalization.Market.LabelComment;
            column3.ReadOnly = true;
            column3.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            column3.FillWeight = 30;
            column3.MinimumWidth = 90;
            grid.Columns.Add(column3);

            grid.DataError += _grid_DataError;

            return grid;
        }

        private void PaintChargesGrid(DataGridView grid, List<ChargeInfo> payments)
        {
            grid.Rows.Clear();

            List<ChargeInfo> paymentsCopy;

            lock (payments)
            {
                paymentsCopy = new List<ChargeInfo>(payments);
            }

            paymentsCopy = paymentsCopy.OrderByDescending(p => p.Date).ToList();

            for (int i = 0; i < paymentsCopy.Count; i++)
            {
                ChargeInfo payment = paymentsCopy[i];

                DataGridViewRow row = new DataGridViewRow();
                row.Cells.Add(new DataGridViewTextBoxCell());
                row.Cells[0].Value = payment.Date.ToString("dd.MM.yyyy", _currentCulture);

                row.Cells.Add(new DataGridViewTextBoxCell());
                row.Cells[1].Value = payment.Sum.ToString(_currentCulture);

                row.Cells.Add(new DataGridViewTextBoxCell());
                row.Cells[2].Value = payment.BotName;

                row.Cells.Add(new DataGridViewTextBoxCell());
                row.Cells[3].Value = payment.Comment;

                grid.Rows.Add(row);
            }
        }

        private void _grid_DataError(object sender, DataGridViewDataErrorEventArgs e)
        {
            ServerMaster.SendNewLogMessage(e.ToString(), LogMessageType.Error);
        }

        private void DeleteMarginAndTaxGrids()
        {
            try
            {
                if (_gridMarginSumm != null)
                {
                    _gridMarginSumm.CellClick -= _gridMarginSumm_CellClick;
                    _gridMarginSumm.DataError -= _grid_DataError;
                    DataGridFactory.ClearLinks(_gridMarginSumm);
                    _gridMarginSumm.Rows.Clear();
                    _gridMarginSumm.Columns.Clear();
                    _gridMarginSumm.DataSource = null;
                    _gridMarginSumm.Dispose();
                    _gridMarginSumm = null;
                }

                if (_gridMarginPayments != null)
                {
                    _gridMarginPayments.DataError -= _grid_DataError;
                    DataGridFactory.ClearLinks(_gridMarginPayments);
                    _gridMarginPayments.Rows.Clear();
                    _gridMarginPayments.Columns.Clear();
                    _gridMarginPayments.DataSource = null;
                    _gridMarginPayments.Dispose();
                    _gridMarginPayments = null;
                }

                if (_gridTaxPayments != null)
                {
                    _gridTaxPayments.DataError -= _grid_DataError;
                    DataGridFactory.ClearLinks(_gridTaxPayments);
                    _gridTaxPayments.Rows.Clear();
                    _gridTaxPayments.Columns.Clear();
                    _gridTaxPayments.DataSource = null;
                    _gridTaxPayments.Dispose();
                    _gridTaxPayments = null;
                }

                _marginPercentEditor?.Dispose();
                _marginPercentEditor = null;

                _taxRateEditor?.Dispose();
                _taxRateEditor = null;

                HostMarginSettings.Child = null;
                HostMarginPayments.Child = null;
                HostTaxSettings.Child = null;
                HostTaxPayments.Child = null;
            }
            catch (Exception ex)
            {
                ServerMaster.SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        #endregion

        #region Year rate grid editor

        private class YearRateGridEditor
        {
            public DataGridView Grid { get; private set; }

            private List<ListTablePeriods> _listTable;
            private Func<List<ListTablePeriods>> _getTable;
            private Action<List<ListTablePeriods>> _saveTable;

            public YearRateGridEditor(Func<List<ListTablePeriods>> getTable, Action<List<ListTablePeriods>> saveTable)
            {
                _getTable = getTable;
                _saveTable = saveTable;

                CreateGrid();
                LoadTable();
            }

            private void CreateGrid()
            {
                Grid = DataGridFactory.GetDataGridView(DataGridViewSelectionMode.CellSelect, DataGridViewAutoSizeRowsMode.AllCells);

                Grid.Dock = DockStyle.Fill;
                Grid.ScrollBars = ScrollBars.Vertical;
                Grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;

                Grid.ColumnCount = 4;
                Grid.RowCount = 1;

                Grid.Columns[0].HeaderText = "#";
                Grid.Columns[1].HeaderText = OsLocalization.ConvertToLocString("Eng:Year_" + "Ru:Год_");
                Grid.Columns[2].HeaderText = OsLocalization.ConvertToLocString("Eng:Rate_" + "Ru:Ставка_");
                Grid.Columns[3].HeaderText = "";

                Grid.Columns[0].ReadOnly = true;
                Grid.Columns[0].FillWeight = 10;
                Grid.Columns[1].FillWeight = 35;
                Grid.Columns[2].FillWeight = 35;
                Grid.Columns[3].FillWeight = 20;

                DataGridViewButtonCell cellButton = new DataGridViewButtonCell();

                Grid.Rows[Grid.RowCount - 1].Cells[0] = cellButton;
                Grid.Rows[Grid.RowCount - 1].Cells[0].Value = OsLocalization.ConvertToLocString("Eng:Add row_" + "Ru:Добавить строку_");
                Grid.Rows[Grid.RowCount - 1].Cells[1].ReadOnly = true;
                Grid.Rows[Grid.RowCount - 1].Cells[2].ReadOnly = true;
                Grid.Rows[Grid.RowCount - 1].Cells[3].ReadOnly = true;

                foreach (DataGridViewColumn column in Grid.Columns)
                {
                    column.SortMode = DataGridViewColumnSortMode.NotSortable;
                    column.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
                }

                Grid.CellClick += Grid_CellClick;
                Grid.CellValueChanged += Grid_CellValueChanged;
                Grid.DataError += Grid_DataError;
            }

            private void Grid_DataError(object sender, DataGridViewDataErrorEventArgs e)
            {
                ServerMaster.SendNewLogMessage(e.ToString(), LogMessageType.Error);
            }

            private void Grid_CellClick(object sender, DataGridViewCellEventArgs e)
            {
                try
                {
                    if (e.RowIndex == Grid.RowCount - 1 && e.ColumnIndex == 0)
                    {
                        AddRow();
                    }

                    if (e.ColumnIndex == 3)
                    {
                        if (e.RowIndex > -1 && e.RowIndex < Grid.RowCount - 1)
                        {
                            DeleteRow(e.RowIndex);
                        }
                    }
                }
                catch (Exception ex)
                {
                    ServerMaster.SendNewLogMessage(ex.ToString(), LogMessageType.Error);
                }
            }

            private void AddRow()
            {
                DataGridViewButtonCell cellButton = new DataGridViewButtonCell();
                Grid.Rows.Insert(Grid.RowCount - 1);

                Grid.Rows[Grid.RowCount - 2].Cells[3] = cellButton;
                Grid.Rows[Grid.RowCount - 2].Cells[3].Value = OsLocalization.ConvertToLocString("Eng:Delete row_" + "Ru:Удалить строку_");
                Grid.Rows[Grid.RowCount - 2].Cells[3].ReadOnly = true;

                RenumberRows();
            }

            private void DeleteRow(int rowIndex)
            {
                int year = 0;

                if (int.TryParse(Grid[1, rowIndex].Value?.ToString(), out year))
                {
                    int deleteIndex = _listTable.FindIndex(x => x.Year == year);

                    if (deleteIndex > -1)
                    {
                        _listTable.RemoveAt(deleteIndex);
                    }
                }

                Grid.Rows.RemoveAt(rowIndex);

                SaveTable();

                RenumberRows();
            }

            private void RenumberRows()
            {
                for (int i = 0; i < Grid.RowCount - 1; i++)
                {
                    Grid.Rows[i].Cells[0].Value = i + 1;
                }
            }

            private void Grid_CellValueChanged(object sender, DataGridViewCellEventArgs e)
            {
                try
                {
                    if (e.RowIndex < 0
                        || e.RowIndex == Grid.RowCount - 1
                        || e.ColumnIndex == 0
                        || e.ColumnIndex == 3)
                    {
                        return;
                    }

                    int year = 0;
                    int.TryParse(Grid.Rows[e.RowIndex].Cells[1].Value?.ToString(), out year);

                    if (year == 0)
                    {
                        return;
                    }

                    decimal rate = Grid.Rows[e.RowIndex].Cells[2].Value?.ToString().ToDecimal() ?? 0;

                    ListTablePeriods list = new ListTablePeriods();
                    list.Year = year;
                    list.Rate = rate;

                    for (int i = 0; i < Grid.RowCount - 1; i++)
                    {
                        int valueYear = 0;
                        int.TryParse(Grid.Rows[i].Cells[1].Value?.ToString(), out valueYear);

                        if (valueYear == year)
                        {
                            if (i == e.RowIndex)
                            {
                                int index = _listTable.FindIndex(x => x.Year == year);

                                if (index > -1)
                                {
                                    _listTable[index] = list;
                                }
                                else
                                {
                                    _listTable.Add(list);
                                }

                                SaveTable();
                            }
                            else
                            {
                                Grid.Rows[e.RowIndex].Cells[1].Value = "";

                                string message = OsLocalization.ConvertToLocString("Eng:There is already such a year in the table._" + "Ru:В таблице уже есть такой год._");
                                ServerMaster.SendNewLogMessage(message, LogMessageType.Error);
                            }
                        }
                    }

                    for (int i = 0; i < _listTable.Count; i++)
                    {
                        int count = 0;

                        for (int j = 0; j < Grid.RowCount - 1; j++)
                        {
                            int valueYear = 0;
                            int.TryParse(Grid.Rows[j].Cells[1].Value?.ToString(), out valueYear);

                            if (_listTable[i].Year == valueYear)
                            {
                                count++;
                                break;
                            }
                        }

                        if (count == 0)
                        {
                            _listTable.RemoveAt(i);
                            i--;
                            SaveTable();
                        }
                    }
                }
                catch (Exception ex)
                {
                    ServerMaster.SendNewLogMessage(ex.ToString(), LogMessageType.Error);
                }
            }

            private void LoadTable()
            {
                try
                {
                    _listTable = _getTable();

                    if (_listTable == null
                        || _listTable.Count == 0)
                    {
                        _listTable = new List<ListTablePeriods>();

                        for (int i = 0; i < 31; i++)
                        {
                            _listTable.Add(new ListTablePeriods() { Year = 2000 + i, Rate = 13 });
                        }

                        SaveTable();
                    }

                    for (int i = 0; i < _listTable.Count; i++)
                    {
                        DataGridViewRow row = new DataGridViewRow();
                        row.Cells.Add(new DataGridViewTextBoxCell() { Value = i + 1 });
                        row.Cells.Add(new DataGridViewTextBoxCell() { Value = _listTable[i].Year });
                        row.Cells.Add(new DataGridViewTextBoxCell() { Value = _listTable[i].Rate });
                        row.Cells.Add(new DataGridViewButtonCell() { Value = OsLocalization.ConvertToLocString("Eng:Delete row_" + "Ru:Удалить строку_") });

                        Grid.Rows.Insert(Grid.RowCount - 1, row);
                    }
                }
                catch (Exception ex)
                {
                    ServerMaster.SendNewLogMessage(ex.ToString(), LogMessageType.Error);
                }
            }

            private void SaveTable()
            {
                try
                {
                    _saveTable(_listTable);
                }
                catch (Exception ex)
                {
                    ServerMaster.SendNewLogMessage(ex.ToString(), LogMessageType.Error);
                }
            }

            public void Dispose()
            {
                try
                {
                    if (Grid != null)
                    {
                        Grid.CellClick -= Grid_CellClick;
                        Grid.CellValueChanged -= Grid_CellValueChanged;
                        Grid.DataError -= Grid_DataError;

                        DataGridFactory.ClearLinks(Grid);

                        Grid.Rows.Clear();
                        Grid.Columns.Clear();
                        Grid.DataSource = null;
                        Grid.Dispose();
                        Grid = null;
                    }

                    _listTable = null;
                    _getTable = null;
                    _saveTable = null;
                }
                catch (Exception ex)
                {
                    ServerMaster.SendNewLogMessage(ex.ToString(), LogMessageType.Error);
                }
            }
        }

        #endregion

    }
}