/*
 *Your rights to use the code are governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 *Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using OsEngine.Candles;
using OsEngine.Candles.Factory;
using OsEngine.Candles.Series;
using OsEngine.Entity;
using OsEngine.Instructions;
using OsEngine.Language;
using OsEngine.Logging;
using OsEngine.Market;
using OsEngine.Market.Connectors;
using OsEngine.Market.Servers;
using OsEngine.Market.Servers.Optimizer;
using OsEngine.Market.Servers.Tester;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Threading;
using MessageBox = System.Windows.MessageBox;

namespace OsEngine.OsTrader.Panels.Tab
{
    public partial class BotTabScreenerUi : Window
    {
        #region Constructor

        public BotTabScreenerUi(BotTabScreener connectorBot)
        {
            try
            {
                InitializeComponent();
                OsEngine.Layout.StickyBorders.Listen(this);
                OsEngine.Layout.StartupLocation.Start_MouseInCentre(this);

                ButtonRightInSearchResults.Visibility = Visibility.Hidden;
                ButtonLeftInSearchResults.Visibility = Visibility.Hidden;
                LabelCurrentResultShow.Visibility = Visibility.Hidden;
                LabelCommasResultShow.Visibility = Visibility.Hidden;
                LabelCountResultsShow.Visibility = Visibility.Hidden;

                List<IServer> servers = ServerMaster.GetServers();

                if (servers == null)
                {// if connection server to exchange hasn't been created yet
                    Close();
                    return;
                }

                // save connectors
                _screener = connectorBot;

                // upload settings to controls
                for (int i = 0; i < servers.Count; i++)
                {
                    ComboBoxTypeServer.Items.Add(servers[i].ServerNameAndPrefix);
                }

                ComboBoxCommissionType.Items.Add(CommissionType.None.ToString());
                ComboBoxCommissionType.Items.Add(CommissionType.OneLotFix.ToString());
                ComboBoxCommissionType.Items.Add(CommissionType.Percent.ToString());
                ComboBoxCommissionType.SelectedItem = _screener.CommissionType.ToString();
                ComboBoxCommissionType.SelectionChanged += ComboBoxCommissionType_SelectionChanged;
                ComboBoxCommissionType_SelectionChanged(null, null);

                TextBoxCommissionValue.Text = _screener.CommissionValue.ToString();

                if (servers.Count > 0
                    && servers[0].ServerType == ServerType.Optimizer)
                {
                    _selectedServerType = ServerType.Optimizer;
                    connectorBot.ServerType = ServerType.Optimizer;
                    ComboBoxTypeServer.IsEnabled = false;
                    CheckBoxIsEmulator.IsEnabled = false;
                    ComboBoxTypeServer.SelectedItem = ServerType.Optimizer.ToString();
                    ComboBoxPortfolio.SelectedItem = ServerMaster.GetServers()[0].Portfolios[0].Number;
                    ComboBoxPortfolio.IsEnabled = false;
                    _selectedServerName = ServerType.Optimizer.ToString();
                    ComboBoxCommissionType.IsEnabled = false;
                    TextBoxCommissionValue.IsEnabled = false;
                }
                else if (servers.Count > 0
                     && servers[0].ServerType == ServerType.Tester)
                {
                    _selectedServerType = ServerType.Tester;
                    connectorBot.ServerType = ServerType.Tester;
                    ComboBoxTypeServer.IsEnabled = false;
                    CheckBoxIsEmulator.IsEnabled = false;
                    ComboBoxTypeServer.SelectedItem = ServerType.Tester.ToString();
                    ComboBoxPortfolio.SelectedItem = ServerMaster.GetServers()[0].Portfolios[0].Number;
                    ComboBoxPortfolio.IsEnabled = false;
                    _selectedServerName = ServerType.Tester.ToString();
                }

                if (connectorBot.ServerType != ServerType.None)
                {
                    if (string.IsNullOrEmpty(connectorBot.ServerName) == false)
                    {
                        ComboBoxTypeServer.SelectedItem = connectorBot.ServerName;
                        _selectedServerType = connectorBot.ServerType;
                        _selectedServerName = connectorBot.ServerName;
                    }
                    else
                    {
                        ComboBoxTypeServer.SelectedItem = connectorBot.ServerType.ToString();
                        _selectedServerType = connectorBot.ServerType;
                        _selectedServerName = connectorBot.ServerType.ToString();
                    }
                }
                else
                {
                    ComboBoxTypeServer.SelectedItem = servers[0].ServerType.ToString();
                    _selectedServerType = servers[0].ServerType;
                    _selectedServerName = servers[0].ServerNameAndPrefix;
                }

                CreateGrid();

                //LoadClassOnBox();

                //LoadSecurityOnBox(loadExpirationStrikeComboBox: true);

                LoadPortfolioOnBox(true);

                ComboBoxClass.SelectionChanged += ComboBoxClass_SelectionChanged;
                ComboBoxExpiration.SelectionChanged += ComboBoxExpirationAndStrike_SelectionChanged;
                ComboBoxStrike.SelectionChanged += ComboBoxExpirationAndStrike_SelectionChanged;

                CheckBoxIsEmulator.IsChecked = _screener.EmulatorIsOn;

                ComboBoxTypeServer.SelectionChanged += ComboBoxTypeServer_SelectionChanged;

                CheckBoxSaveTradeArrayInCandle.IsChecked = _screener.SaveTradesInCandles;
                CheckBoxSaveTradeArrayInCandle.Click += CheckBoxSaveTradeArrayInCandle_Click;

                ComboBoxCandleMarketDataType.Items.Add(CandleMarketDataType.Tick.ToString());
                ComboBoxCandleMarketDataType.Items.Add(CandleMarketDataType.MarketDepth.ToString());
                ComboBoxCandleMarketDataType.SelectedItem = _screener.CandleMarketDataType.ToString();
                ComboBoxCandleMarketDataType.SelectionChanged += ComboBoxCandleMarketDataType_SelectionChanged;

                if (_screener.CandleMarketDataType == CandleMarketDataType.MarketDepth)
                {
                    CheckBoxSaveTradeArrayInCandle.IsEnabled = false;
                    CheckBoxSaveTradeArrayInCandle.IsChecked = false;
                    ButtonMarketDepthBuildMaxSpread.Visibility = Visibility.Visible;
                }
                else
                {
                    ButtonMarketDepthBuildMaxSpread.Visibility = Visibility.Collapsed;
                }

                _saveTradesInCandles = _screener.SaveTradesInCandles;

                Title = OsLocalization.Market.TitleConnectorCandle;
                Label1.Content = OsLocalization.Market.Label1;
                Label2.Content = OsLocalization.Market.Label2;
                Label3.Content = OsLocalization.Market.Label3;
                CheckBoxIsEmulator.Content = OsLocalization.Market.Label4;
                Label5.Content = OsLocalization.Market.Label5;
                Label6.Content = OsLocalization.Market.Label6;
                Label8.Content = OsLocalization.Market.Label8;
                Label9.Content = OsLocalization.Market.Label9;
                ButtonAccept.Content = OsLocalization.Market.ButtonAccept;
                LabelCommissionType.Content = OsLocalization.Market.LabelCommissionType;
                LabelCommissionValue.Content = OsLocalization.Market.LabelCommissionValue;
                CheckBoxSaveTradeArrayInCandle.Content = OsLocalization.Market.Label59;
                CheckBoxSelectAllCheckBox.Click += CheckBoxSelectAllCheckBox_Click;
                CheckBoxSelectAllCheckBox.Content = OsLocalization.Trader.Label173;
                TextBoxSearchSecurity.Text = OsLocalization.Market.Label64;
                LabelSecurities.Content = OsLocalization.Market.Label66;
                ButtonLoadSet.Content = OsLocalization.Market.Label98;
                ButtonSaveSet.Content = OsLocalization.Market.Label99;
                LabelExpiration.Content = OsLocalization.Market.Label316;
                LabelStrike.Content = OsLocalization.Market.Label317;

                ButtonRightInSearchResults.Click += ButtonRightInSearchResults_Click;
                ButtonLeftInSearchResults.Click += ButtonLeftInSearchResults_Click;
                TextBoxSearchSecurity.MouseEnter += TextBoxSearchSecurity_MouseEnter;
                TextBoxSearchSecurity.TextChanged += TextBoxSearchSecurity_TextChanged;
                TextBoxSearchSecurity.MouseLeave += TextBoxSearchSecurity_MouseLeave;
                TextBoxSearchSecurity.LostKeyboardFocus += TextBoxSearchSecurity_LostKeyboardFocus;
                TextBoxSearchSecurity.KeyDown += TextBoxSearchSecurity_KeyDown;

                ComboBoxTypeServer_SelectionChanged(null, null);

                Closed += BotTabScreenerUi_Closed;

                ActivateCandlesTypesControls();
                TryUpdateTimeFramePermissions();

                if (InteractiveInstructions.ScreenerPosts.AllInstructionsInClass == null
             || InteractiveInstructions.ScreenerPosts.AllInstructionsInClass.Count == 0)
                {
                    ButtonPostsTabScreener.Visibility = Visibility.Hidden;
                }
                else
                {
                    ButtonPostsTabScreener.Click += ButtonPostsTabScreener_Click;
                }

                StartButtonBlinkAnimation();
            }
            catch (Exception error)
            {
                MessageBox.Show(error.ToString());
            }

            this.Activate();
            this.Focus();
        }

        private void StartButtonBlinkAnimation()
        {
            try
            {
                _blinkTimer = new DispatcherTimer();
                _blinkTimer.Interval = TimeSpan.FromMilliseconds(300);
                _blinkTimer.Tick += _blinkTimer_Tick;
                _blinkTimer.Start();
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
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
                    _blinkTimer.Tick -= _blinkTimer_Tick;
                    _blinkTimer = null;
                    GreenCollectionTabScreener.Opacity = 1;
                    WhiteCollectionTabScreener.Opacity = 0;
                    return;
                }

                if (_isGreenVisible)
                {
                    GreenCollectionTabScreener.Opacity = 0;
                    WhiteCollectionTabScreener.Opacity = 1;
                }
                else
                {
                    GreenCollectionTabScreener.Opacity = 1;
                    WhiteCollectionTabScreener.Opacity = 0;
                }

                _isGreenVisible = !_isGreenVisible;
                _blinkCount++;
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
                if (_blinkTimer != null)
                {
                    _blinkTimer.Stop();
                    _blinkTimer.Tick -= _blinkTimer_Tick;
                    _blinkTimer = null;
                }
            }
        }

        private BotTabScreener _screener;

        private DispatcherTimer _blinkTimer;
        private int _blinkCount;
        private bool _isGreenVisible = true;

        private void BotTabScreenerUi_Closed(object sender, EventArgs e)
        {
            try
            {
                if (_blinkTimer != null)
                {
                    _blinkTimer.Stop();
                    _blinkTimer.Tick -= _blinkTimer_Tick;
                    _blinkTimer = null;
                }

                List<IServer> serversAll = ServerMaster.GetServers();

                for (int i = 0; serversAll != null && i < serversAll.Count; i++)
                {
                    if (serversAll[i] == null)
                    {
                        continue;
                    }
                    serversAll[i].SecuritiesChangeEvent -= server_SecuritiesChangeEvent;
                    serversAll[i].PortfoliosChangeEvent -= server_PortfoliosChangeEvent;
                }

                TextBoxSearchSecurity.MouseEnter -= TextBoxSearchSecurity_MouseEnter;
                TextBoxSearchSecurity.TextChanged -= TextBoxSearchSecurity_TextChanged;
                TextBoxSearchSecurity.MouseLeave -= TextBoxSearchSecurity_MouseLeave;
                TextBoxSearchSecurity.LostKeyboardFocus -= TextBoxSearchSecurity_LostKeyboardFocus;
                TextBoxSearchSecurity.KeyDown -= TextBoxSearchSecurity_KeyDown;
                ComboBoxClass.SelectionChanged -= ComboBoxClass_SelectionChanged;
                ComboBoxExpiration.SelectionChanged -= ComboBoxExpirationAndStrike_SelectionChanged;
                ComboBoxStrike.SelectionChanged -= ComboBoxExpirationAndStrike_SelectionChanged;
                ComboBoxTypeServer.SelectionChanged -= ComboBoxTypeServer_SelectionChanged;
                ComboBoxCommissionType.SelectionChanged -= ComboBoxCommissionType_SelectionChanged;
                ComboBoxCandleMarketDataType.SelectionChanged -= ComboBoxCandleMarketDataType_SelectionChanged;
                ComboBoxCandleCreateMethodType.SelectionChanged -= ComboBoxCandleCreateMethodType_SelectionChanged;
                CheckBoxSaveTradeArrayInCandle.Click -= CheckBoxSaveTradeArrayInCandle_Click;
                CheckBoxSelectAllCheckBox.Click -= CheckBoxSelectAllCheckBox_Click;
                ButtonAccept.Click -= ButtonAccept_Click;
                ButtonLoadSet.Click -= ButtonLoadSet_Click;
                ButtonSaveSet.Click -= ButtonSaveSet_Click;
                ButtonRightInSearchResults.Click -= ButtonRightInSearchResults_Click;
                ButtonLeftInSearchResults.Click -= ButtonLeftInSearchResults_Click;
                ButtonMarketDepthBuildMaxSpread.Click -= ButtonMarketDepthBuildMaxSpread_Click;
                ButtonPostsTabScreener.Click -= ButtonPostsTabScreener_Click;

                DeleteCandleRealizationGrid();
                DeleteGridSecurities();

                _screener = null;
                _selectedSeries = null;
                if (_series != null)
                {
                    _series.Clear();
                    _series = null;
                }
                if (_searchResults != null)
                {
                    _searchResults.Clear();
                    _searchResults = null;
                }

                _selectedServerName = null;

                Closed -= BotTabScreenerUi_Closed;
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        public void IsCanChangeSaveTradesInCandles(bool canChangeSettingsSaveCandlesIn)
        {
            if (CheckBoxSaveTradeArrayInCandle.Dispatcher.CheckAccess() == false)
            {
                CheckBoxSaveTradeArrayInCandle.Dispatcher.Invoke(new Action<bool>(IsCanChangeSaveTradesInCandles), canChangeSettingsSaveCandlesIn);
                return;
            }

            if (canChangeSettingsSaveCandlesIn == false)
            {
                CheckBoxSaveTradeArrayInCandle.IsEnabled = false;
            }
        }

        #endregion

        #region Other income events

        private void ButtonAccept_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                _candlesRealizationGrid.EndEdit();

                _screener.PortfolioName = ComboBoxPortfolio.Text;
                if (CheckBoxIsEmulator.IsChecked != null)
                {
                    _screener.EmulatorIsOn = CheckBoxIsEmulator.IsChecked.Value;
                }

                ServerType parsedServerType;
                CandleMarketDataType parsedMarketDataType;
                CommissionType parsedCommissionType;
                bool serverTypeOk = TryReadEnumName(ComboBoxTypeServer.Text.Split('_')[0], out parsedServerType);
                bool marketDataOk = TryReadEnumName(ComboBoxCandleMarketDataType.Text, out parsedMarketDataType);
                bool commissionOk = TryReadEnumName(ComboBoxCommissionType.Text, out parsedCommissionType);

                if (serverTypeOk == false
                    || marketDataOk == false
                    || commissionOk == false)
                {
                    if (ComboBoxTypeServer.IsEnabled && serverTypeOk == false)
                    {
                        CustomMessageBoxUi serverUi = new CustomMessageBoxUi(OsLocalization.ConvertToLocString("Eng:Server is not selected. Choose a server_Ru:Сервер не выбран. Выберите сервер_"));
                        serverUi.ShowDialog();
                        return;
                    }

                    if (ComboBoxCandleMarketDataType.IsEnabled && marketDataOk == false)
                    {
                        CustomMessageBoxUi dataUi = new CustomMessageBoxUi(OsLocalization.ConvertToLocString("Eng:Candle data type is not selected. Choose the candle data type_Ru:Тип данных для свечей не выбран. Выберите тип данных_"));
                        dataUi.ShowDialog();
                        return;
                    }

                    if (ComboBoxCommissionType.IsEnabled && commissionOk == false)
                    {
                        CustomMessageBoxUi commissionUi = new CustomMessageBoxUi(OsLocalization.ConvertToLocString("Eng:Commission type is not selected. Choose a commission type_Ru:Тип комиссии не выбран. Выберите тип комиссии_"));
                        commissionUi.ShowDialog();
                        return;
                    }

                    if (serverTypeOk == false)
                    {
                        SendNewLogMessage("BotTabScreener. Server type text is not readable. Forced value is kept.", LogMessageType.System);
                    }

                    if (marketDataOk == false)
                    {
                        SendNewLogMessage("BotTabScreener. Candle data type text is not readable. Previous value is kept.", LogMessageType.System);
                    }

                    if (commissionOk == false)
                    {
                        SendNewLogMessage("BotTabScreener. Commission type text is not readable. Previous value is kept.", LogMessageType.System);
                    }
                }

                if (serverTypeOk)
                {
                    _screener.ServerType = parsedServerType;
                }

                _screener.ServerName = _selectedServerName;

                if (marketDataOk)
                {
                    _screener.CandleMarketDataType = parsedMarketDataType;
                }

                if (commissionOk)
                {
                    _screener.CommissionType = parsedCommissionType;
                }

                if (ComboBoxClass.SelectedItem != null)
                {
                    _screener.SecuritiesClass = ComboBoxClass.SelectedItem.ToString();
                }

                try
                {
                    _screener.CommissionValue = TextBoxCommissionValue.Text.ToDecimal();
                }
                catch
                {
                    // ignore
                }

                string methodType = ComboBoxCandleCreateMethodType.Text;
                _screener.CandleCreateMethodType = methodType;

                _screener.SaveTradesInCandles = _saveTradesInCandles;

                ACandlesSeriesRealization candlesCur = _screener.CandleSeriesRealization;

                for (int i = 0; i < _series.Count; i++)
                {
                    if (candlesCur.GetType().Name == _series[i].GetType().Name)
                    {
                        for (int j = 0; j < _series[i].Parameters.Count; j++)
                        {
                            if (_series[i].Parameters[j].Type == CandlesParameterType.StringCollection)
                            {
                                ((CandlesParameterString)candlesCur.Parameters[j]).ValueString = ((CandlesParameterString)_series[i].Parameters[j]).ValueString;
                            }
                            else if (_series[i].Parameters[j].Type == CandlesParameterType.Int)
                            {
                                ((CandlesParameterInt)candlesCur.Parameters[j]).ValueInt = ((CandlesParameterInt)_series[i].Parameters[j]).ValueInt;
                            }
                            else if (_series[i].Parameters[j].Type == CandlesParameterType.Bool)
                            {
                                ((CandlesParameterBool)candlesCur.Parameters[j]).ValueBool = ((CandlesParameterBool)_series[i].Parameters[j]).ValueBool;
                            }
                            else if (_series[i].Parameters[j].Type == CandlesParameterType.Decimal)
                            {
                                ((CandlesParameterDecimal)candlesCur.Parameters[j]).ValueDecimal = ((CandlesParameterDecimal)_series[i].Parameters[j]).ValueDecimal;
                            }

                            if (candlesCur.Parameters[j].SysName == "TimeFrame"
                                && candlesCur.Parameters[j].Type == CandlesParameterType.StringCollection)
                            {
                                string tfStr = ((CandlesParameterString)candlesCur.Parameters[j]).ValueString;

                                TimeFrame tf;

                                if (TryReadEnumName(tfStr, out tf) == false)
                                {
                                    string logTf = tfStr != null && tfStr.Length > 40 ? tfStr.Substring(0, 40) : tfStr;
                                    SendNewLogMessage("BotTabScreener. TimeFrame parameter is not readable: '" + logTf + "'. Changes are not applied.", LogMessageType.System);
                                    MessageBox.Show(OsLocalization.ConvertToLocString("Eng:Time frame is not selected correctly. Choose a valid time frame_Ru:Таймфрейм выбран неверно. Выберите допустимый таймфрейм_"));
                                    return;
                                }

                                _screener.TimeFrame = tf;
                            }
                        }
                        break;
                    }
                }

                List<ActivatedSecurity> securities = new List<ActivatedSecurity>();

                for (int i = 0; i < _gridSecurities.Rows.Count; i++)
                {
                    ActivatedSecurity sec = GetSecurity(_gridSecurities.Rows[i]);

                    if (sec == null)
                    {
                        continue;
                    }

                    securities.Add(sec);
                }

                if (CheckRemoveSecurity(_screener.SecuritiesNames, securities))
                {
                    return;
                }

                _screener.SecuritiesNames = securities;
                _screener.SaveSettings();

                _screener.NeedToReloadTabs = true;

                Close();
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }


        private bool CheckRemoveSecurity(List<ActivatedSecurity> oldSecurities, List<ActivatedSecurity> newSecurities)
        {
            List<ActivatedSecurity> securitiesToRemove = new List<ActivatedSecurity>();

            for (int i = 0; i < oldSecurities.Count; i++)
            {
                ActivatedSecurity security = oldSecurities[i];

                if (security.IsOn == false)
                {
                    continue;
                }

                if (newSecurities.Find(s =>
                s.SecurityName == security.SecurityName
                && s.IsOn == true) == null)
                {
                    securitiesToRemove.Add(security);
                }
            }

            if (securitiesToRemove.Count > 0)
            {
                string message = OsLocalization.Trader.Label637 + " \n";

                for (int i = 0; i < securitiesToRemove.Count; i++)
                {
                    message += securitiesToRemove[i].SecurityName + ", ";
                }

                AcceptDialogUi ui = new AcceptDialogUi(message);

                ui.ShowDialog();

                if (ui.UserAcceptAction == false)
                {
                    return true;
                }
            }

            return false;
        }

        private void ComboBoxCandleMarketDataType_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            try
            {
                if (ComboBoxCandleMarketDataType.SelectedValue == null)
                {
                    return;
                }

                CandleMarketDataType currentDataType;

                if (TryReadEnumName(ComboBoxCandleMarketDataType.SelectedValue.ToString(), out currentDataType))
                {
                    if (currentDataType == CandleMarketDataType.MarketDepth)
                    {
                        CheckBoxSaveTradeArrayInCandle.IsEnabled = false;
                        CheckBoxSaveTradeArrayInCandle.IsChecked = false;
                        ButtonMarketDepthBuildMaxSpread.Visibility = Visibility.Visible;
                    }
                    else
                    {
                        CheckBoxSaveTradeArrayInCandle.IsEnabled = true;
                        CheckBoxSaveTradeArrayInCandle.IsChecked = _screener.SaveTradesInCandles;
                        ButtonMarketDepthBuildMaxSpread.Visibility = Visibility.Collapsed;
                    }
                }
                else
                {
                    _screener.SendNewLogMessage("BotTabScreener. Candle data type value is not readable. Value is kept.", LogMessageType.System);
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void ButtonMarketDepthBuildMaxSpread_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                MarketDepthCreateTypeMaxSpreadUi ui = new MarketDepthCreateTypeMaxSpreadUi(_screener);
                ui.ShowDialog();
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void CheckBoxSaveTradeArrayInCandle_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                _saveTradesInCandles = CheckBoxSaveTradeArrayInCandle.IsChecked.Value;
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private bool _saveTradesInCandles;

        private void ComboBoxTypeServer_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            try
            {
                if (ComboBoxTypeServer.SelectedValue == null)
                {
                    return;
                }

                string serverName = ComboBoxTypeServer.SelectedValue.ToString();

                ServerType serverType;
                if (Enum.TryParse(serverName.Split('_')[0], out serverType) == false)
                {
                    return;
                }

                _selectedServerType = serverType;
                _selectedServerName = serverName;

                if (_selectedServerType == ServerType.None)
                {
                    return;
                }

                List<IServer> serversAll = ServerMaster.GetServers();

                if (serversAll == null ||
                    serversAll.Count == 0)
                {
                    return;
                }

                IServer server =
                    serversAll.Find(
                        server1 =>
                        server1.ServerType == _selectedServerType
                        && server1.ServerNameAndPrefix == _selectedServerName);

                if (server != null)
                {
                    server.SecuritiesChangeEvent -= server_SecuritiesChangeEvent;
                    server.PortfoliosChangeEvent -= server_PortfoliosChangeEvent;
                    server.SecuritiesChangeEvent += server_SecuritiesChangeEvent;
                    server.PortfoliosChangeEvent += server_PortfoliosChangeEvent;
                }

                LoadPortfolioOnBox(true);
                LoadClassOnBox();
                LoadSecurityOnBox(loadExpirationStrikeComboBox: true);
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void ComboBoxCommissionType_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            try
            {
                if (ComboBoxCommissionType.SelectedValue == null)
                {
                    return;
                }

                CommissionType typeCommission;
                if (TryReadEnumName(ComboBoxCommissionType.SelectedValue.ToString(), out typeCommission) == false)
                {
                    _screener.SendNewLogMessage("BotTabScreener. Commission type value is not readable. Value is kept.", LogMessageType.System);
                    return;
                }

                if (typeCommission == CommissionType.None)
                {
                    TextBoxCommissionValue.IsEnabled = false;
                }
                else
                {
                    TextBoxCommissionValue.IsEnabled = true;
                }
            }
            catch (Exception error)
            {
                _screener.SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private ServerType _selectedServerType;

        private string _selectedServerName;

        #endregion

        #region Portfolio and class controls

        private void server_PortfoliosChangeEvent(List<Portfolio> portfolios)
        {
            LoadPortfolioOnBox(false);
        }

        private void server_SecuritiesChangeEvent(List<Security> securities)
        {
            LoadClassOnBox();
            LoadSecurityOnBox(loadExpirationStrikeComboBox: true);
        }

        private void ComboBoxExpirationAndStrike_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            LoadSecurityOnBox(loadExpirationStrikeComboBox: false);
        }

        private void ComboBoxClass_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            LoadSecurityOnBox(loadExpirationStrikeComboBox: true);
            TryUpdateTimeFramePermissions();
        }

        private void LoadPortfolioOnBox(bool hard)
        {
            try
            {
                List<IServer> serversAll = ServerMaster.GetServers();

                IServer server =
                  serversAll.Find(
                  server1 =>
                  server1.ServerType == _selectedServerType
                  && server1.ServerNameAndPrefix == _selectedServerName);

                if (server == null)
                {
                    return;
                }

                if (!ComboBoxClass.CheckAccess())
                {
                    ComboBoxClass.Dispatcher.Invoke(new Action<bool>(LoadPortfolioOnBox), hard);
                    return;
                }

                // 1 проверяем, что список портфелей обновился. Если нет - выходим из метода

                if (hard == false)
                {
                    List<string> portfoliosInComboBox = new List<string>();

                    for (int i = 0; i < ComboBoxPortfolio.Items.Count; i++)
                    {
                        portfoliosInComboBox.Add(ComboBoxPortfolio.Items[i].ToString());
                    }

                    List<Portfolio> portfoliosInServer = server.Portfolios;

                    bool haveMistPortfolio = false;

                    for (int i = 0; portfoliosInServer != null && i < portfoliosInServer.Count; i++)
                    {
                        string currentPort = portfoliosInServer[i].Number.ToString();

                        if (portfoliosInComboBox.Find(p => p == currentPort) == null)
                        {
                            haveMistPortfolio = true;
                        }
                    }

                    if (haveMistPortfolio == false)
                    {
                        return;
                    }
                }

                // 2 устанавливаем новый список порфелей в комбо-бокс

                string curPortfolio = null;

                if (ComboBoxPortfolio.SelectedItem != null)
                {
                    curPortfolio = ComboBoxPortfolio.SelectedItem.ToString();
                }

                ComboBoxPortfolio.Items.Clear();

                if (_screener == null)
                {
                    return;
                }

                string portfolio = _screener.PortfolioName;

                if (portfolio != null)
                {
                    ComboBoxPortfolio.Items.Add(_screener.PortfolioName);
                    curPortfolio = portfolio;
                }

                List<Portfolio> portfolios = server.Portfolios;

                if (portfolios == null)
                {
                    return;
                }

                for (int i = 0; i < portfolios.Count; i++)
                {
                    bool isInArray = false;

                    for (int i2 = 0; i2 < ComboBoxPortfolio.Items.Count; i2++)
                    {
                        if (ComboBoxPortfolio.Items[i2].ToString() == portfolios[i].Number)
                        {
                            isInArray = true;
                        }
                    }

                    if (isInArray == true)
                    {
                        continue;
                    }
                    ComboBoxPortfolio.Items.Add(portfolios[i].Number);
                }

                if (curPortfolio != null
                    && portfolios.Find(p => p.Number == curPortfolio) != null)
                {
                    ComboBoxPortfolio.SelectedItem = curPortfolio;
                }
                else if (portfolios.Count != 0)
                {
                    ComboBoxPortfolio.SelectedItem = portfolios[0].Number;
                }
                else if (ComboBoxPortfolio.SelectedItem == null
                      && ComboBoxPortfolio.Items.Count != 0)
                {
                    ComboBoxPortfolio.SelectedItem = ComboBoxPortfolio.Items[0];
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void LoadClassOnBox()
        {
            try
            {
                if (!ComboBoxClass.Dispatcher.CheckAccess())
                {
                    ComboBoxClass.Dispatcher.Invoke(LoadClassOnBox);
                    return;
                }

                List<IServer> serversAll = ServerMaster.GetServers();

                IServer server =
                  serversAll.Find(
                  server1 =>
                  server1.ServerType == _selectedServerType
                  && server1.ServerNameAndPrefix == _selectedServerName);

                if (server == null)
                {
                    return;
                }

                List<Security> securities = null;

                if (server.ServerType == ServerType.Optimizer)
                {
                    securities = ((OptimizerServer)server).SecuritiesFromStorage;
                }
                else
                {
                    securities = server.Securities;
                }

                ComboBoxClass.Items.Clear();

                if (securities == null)
                {
                    return;
                }

                ComboBoxClass.Items.Add("All");

                for (int i1 = 0; i1 < securities.Count; i1++)
                {
                    if (securities[i1] == null)
                    {
                        continue;
                    }

                    string clas = securities[i1].NameClass;
                    if (ComboBoxClass.Items.IndexOf(clas) == -1)
                        ComboBoxClass.Items.Add(clas);
                }

                if (string.IsNullOrEmpty(_screener.SecuritiesClass) == false)
                {
                    ComboBoxClass.SelectedItem = _screener.SecuritiesClass;
                }

                if (ComboBoxClass.SelectedItem == null
                    && ComboBoxClass.Items.Count != 0)
                {
                    ComboBoxClass.SelectedItem = ComboBoxClass.Items[0];
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void LoadExpirationStrikeComboBox(List<Security> securities, string classSec)
        {
            try
            {
                if (securities == null)
                {
                    return;
                }

                if (classSec == "All")
                {
                    return;
                }

                ComboBoxExpiration.SelectionChanged -= ComboBoxExpirationAndStrike_SelectionChanged;
                ComboBoxStrike.SelectionChanged -= ComboBoxExpirationAndStrike_SelectionChanged;

                SortedSet<DateTime> sortedExpirations = new SortedSet<DateTime>();
                SortedSet<decimal> sortedStrikes = new SortedSet<decimal>();

                for (int i1 = 0; i1 < securities.Count; i1++)
                {
                    if (securities[i1] == null)
                    {
                        continue;
                    }

                    if (securities[i1].SecurityType == SecurityType.Futures && securities[i1].NameClass == classSec)
                    {
                        DateTime expDate = securities[i1].Expiration.Date;
                        sortedExpirations.Add(expDate);
                    }
                    else if (securities[i1].SecurityType == SecurityType.Option && securities[i1].NameClass == classSec)
                    {
                        DateTime expDate = securities[i1].Expiration.Date;
                        sortedExpirations.Add(expDate);

                        decimal strike = securities[i1].Strike;
                        sortedStrikes.Add(strike);
                    }
                }

                ComboBoxExpiration.Items.Clear();
                if (ComboBoxExpiration.SelectedItem == null
                    && ComboBoxExpiration.Items.Count == 0)
                {
                    ComboBoxExpiration.Items.Add("All");
                    ComboBoxExpiration.SelectedItem = ComboBoxExpiration.Items[0];
                }

                ComboBoxStrike.Items.Clear();
                if (ComboBoxStrike.SelectedItem == null
                && ComboBoxStrike.Items.Count == 0)
                {
                    ComboBoxStrike.Items.Add("All");
                    ComboBoxStrike.SelectedItem = ComboBoxStrike.Items[0];
                }

                foreach (DateTime date in sortedExpirations)
                {
                    ComboBoxExpiration.Items.Add(date.ToString("dd/MM/yyyy"));
                }

                foreach (decimal strike in sortedStrikes)
                {
                    ComboBoxStrike.Items.Add(strike.ToString());
                }

                ComboBoxExpiration.SelectionChanged += ComboBoxExpirationAndStrike_SelectionChanged;
                ComboBoxStrike.SelectionChanged += ComboBoxExpirationAndStrike_SelectionChanged;
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        #endregion

        #region Work with securities on grid

        private DataGridView _gridSecurities;

        private void LoadSecurityOnBox(bool loadExpirationStrikeComboBox)
        {
            try
            {
                if (CheckBoxSaveTradeArrayInCandle.Dispatcher.CheckAccess() == false)
                {
                    CheckBoxSaveTradeArrayInCandle.Dispatcher.Invoke(
                        new Action<bool>(LoadSecurityOnBox), loadExpirationStrikeComboBox);
                    return;
                }

                List<IServer> serversAll = ServerMaster.GetServers();

                IServer server =
                serversAll.Find(server1 =>
                server1.ServerType == _selectedServerType
                && server1.ServerNameAndPrefix == _selectedServerName);

                if (server == null)
                {
                    return;
                }
                // clear all

                // download available instruments

                List<Security> securities = null;

                if (server.ServerType == ServerType.Optimizer)
                {
                    securities = ((OptimizerServer)server).SecuritiesFromStorage;
                }
                else
                {
                    securities = server.Securities;
                }

                List<Security> securitiesToLoad = new List<Security>();
                SecurityType securityType = SecurityType.None;

                if (securities != null && ComboBoxClass.SelectedItem != null)
                {
                    string classSec = ComboBoxClass.SelectedItem.ToString();

                    if (loadExpirationStrikeComboBox)
                    {
                        LoadExpirationStrikeComboBox(securities, classSec);
                    }

                    for (int i = 0; i < securities.Count; i++)
                    {
                        if (securities[i] == null)
                        {
                            continue;
                        }

                        if (securities[i].NameClass == classSec)
                        {
                            if (securities[i].SecurityType != SecurityType.Futures && securities[i].SecurityType != SecurityType.Option)
                            {
                                securityType = securities[i].SecurityType;
                                securitiesToLoad.Add(securities[i]);
                                continue;
                            }

                            if (ComboBoxExpiration.SelectedItem == null)
                            {
                                securityType = securities[i].SecurityType;
                                securitiesToLoad.Add(securities[i]);
                                continue;
                            }

                            string expirationString = ComboBoxExpiration.SelectedItem.ToString();

                            if (expirationString == "All")
                            {
                                if (securities[i].SecurityType == SecurityType.Option)
                                {
                                    if (CheckStrikeFilter(securities[i]))
                                    {
                                        securityType = securities[i].SecurityType;
                                        securitiesToLoad.Add(securities[i]);
                                    }
                                }
                                else
                                {
                                    securityType = securities[i].SecurityType;
                                    securitiesToLoad.Add(securities[i]);
                                }
                            }
                            else
                            {
                                DateTime expirationDateTime = DateTime.ParseExact(
                                    expirationString,
                                    "dd.MM.yyyy",
                                    CultureInfo.InvariantCulture,
                                    DateTimeStyles.None
                                );

                                if (expirationDateTime.Date == securities[i].Expiration.Date)
                                {
                                    if (securities[i].SecurityType == SecurityType.Option)
                                    {
                                        if (CheckStrikeFilter(securities[i]))
                                        {
                                            securityType = securities[i].SecurityType;
                                            securitiesToLoad.Add(securities[i]);
                                        }
                                    }
                                    else
                                    {
                                        securityType = securities[i].SecurityType;
                                        securitiesToLoad.Add(securities[i]);
                                    }
                                }
                            }
                        }
                        else if (classSec == "All")
                        {
                            securitiesToLoad.Add(securities[i]);
                        }
                    }
                }

                // download already running instruments

                UpdateGrid(securitiesToLoad, securityType);

                UpdateSearchResults();
                UpdateSearchPanel();
                CheckBoxSelectAllCheckBox.IsChecked = false;
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private bool CheckStrikeFilter(Security security)
        {
            if (ComboBoxStrike.SelectedItem == null)
                return true;

            string strike = ComboBoxStrike.SelectedItem.ToString();

            if (strike == "All")
                return true;

            return strike.ToDecimal() == security.Strike;
        }

        private void CreateGrid()
        {
            // number, class, type, paper abbreviation, full name, additional name, on/off

            DataGridView newGrid =
                DataGridFactory.GetDataGridView(DataGridViewSelectionMode.FullRowSelect, DataGridViewAutoSizeRowsMode.AllCells);

            newGrid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            newGrid.ScrollBars = ScrollBars.Vertical;
            DataGridViewCellStyle style = newGrid.DefaultCellStyle;

            DataGridViewTextBoxCell cell0 = new DataGridViewTextBoxCell();
            cell0.Style = style;

            DataGridViewColumn colum0 = new DataGridViewColumn();
            colum0.CellTemplate = cell0;
            colum0.HeaderText = OsLocalization.Trader.Label165;
            colum0.ReadOnly = true;
            colum0.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            newGrid.Columns.Add(colum0);


            DataGridViewColumn colum1 = new DataGridViewColumn();
            colum1.CellTemplate = cell0;
            colum1.HeaderText = OsLocalization.Trader.Label166;
            colum1.ReadOnly = true;
            colum1.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            newGrid.Columns.Add(colum1);

            DataGridViewColumn colum2 = new DataGridViewColumn();
            colum2.CellTemplate = cell0;
            colum2.HeaderText = OsLocalization.Trader.Label167;
            colum2.ReadOnly = true;
            colum2.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            newGrid.Columns.Add(colum2);

            DataGridViewColumn colum3 = new DataGridViewColumn();
            colum3.CellTemplate = cell0;
            colum3.HeaderText = OsLocalization.Trader.Label168;
            colum3.ReadOnly = true;
            colum3.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            newGrid.Columns.Add(colum3);

            DataGridViewColumn colum4 = new DataGridViewColumn();
            colum4.CellTemplate = cell0;
            colum4.HeaderText = OsLocalization.Trader.Label169;
            colum4.ReadOnly = true;
            colum4.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            newGrid.Columns.Add(colum4);

            DataGridViewColumn colum5 = new DataGridViewColumn();
            colum5.CellTemplate = cell0;
            colum5.HeaderText = OsLocalization.Trader.Label170;
            colum5.ReadOnly = true;
            colum5.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            newGrid.Columns.Add(colum5);

            DataGridViewCheckBoxColumn colum6 = new DataGridViewCheckBoxColumn();
            //colum6.CellTemplate = cell0;
            colum6.HeaderText = OsLocalization.Trader.Label171;
            colum6.ReadOnly = false;
            colum6.Width = 50;
            newGrid.Columns.Add(colum6);

            _gridSecurities = newGrid;
            SecuritiesHost.Child = _gridSecurities;

            _gridSecurities.CellClick += _gridSecurities_CellClick;
            _gridSecurities.DataError += _gridSecurities_DataError;
        }

        private void _gridSecurities_DataError(object sender, DataGridViewDataErrorEventArgs e)
        {
            SendNewLogMessage(e.ToString(), LogMessageType.Error);
        }

        private void DeleteGridSecurities()
        {
            try
            {
                if (_gridSecurities != null)
                {
                    DataGridFactory.ClearLinks(_gridSecurities);
                    _gridSecurities.CellClick -= _gridSecurities_CellClick;
                    _gridSecurities.DataError -= _gridSecurities_DataError;
                    _gridSecurities.Rows.Clear();
                    _gridSecurities.Columns.Clear();
                    _gridSecurities.DataSource = null;
                    _gridSecurities.Dispose();
                    _gridSecurities = null;
                }

                if (SecuritiesHost != null)
                {
                    SecuritiesHost.Child = null;
                }
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void _gridSecurities_CellClick(object sender, DataGridViewCellEventArgs e)
        {
            try
            {
                _gridSecurities.ClearSelection();

                for (int i = 0; i < _gridSecurities.RowCount; i++)
                {
                    if (i == e.RowIndex)
                    {
                        for (int y = 0; y < _gridSecurities.ColumnCount; y++)
                        {
                            _gridSecurities.Rows[e.RowIndex].Cells[y].Style.ForeColor = Themes.ThemeManager.GetColorWinForms("GridSelectionForeColor");
                        }
                    }
                    else
                    {
                        // в этом окне неактивные строки не затемняем — оставляем обычный цвет текста
                        for (int y = 0; y < _gridSecurities.ColumnCount; y++)
                        {
                            _gridSecurities.Rows[i].Cells[y].Style.ForeColor = Themes.ThemeManager.GetColorWinForms("GridTextColor");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void UpdateGrid(List<Security> securities, SecurityType securityType)
        {
            if (securityType == SecurityType.Futures)
            {
                SecuritiesHost.Margin = new Thickness(419, 112, 15.2, 40);
            }
            else if (securityType == SecurityType.Option)
            {
                SecuritiesHost.Margin = new Thickness(419, 142, 15.2, 40);
            }
            else
            {
                SecuritiesHost.Margin = new Thickness(419, 82, 15.2, 40);
            }

            SecuritiesHost.Child = null;

            _gridSecurities.Rows.Clear();

            // number, class, type, paper abbreviation, full name, additional name, on/off

            List<DataGridViewRow> rows = new List<DataGridViewRow>();

            for (int indexSecuriti = 0; indexSecuriti < securities.Count; indexSecuriti++)
            {
                DataGridViewRow nRow = new DataGridViewRow();

                nRow.Cells.Add(new DataGridViewTextBoxCell());
                nRow.Cells[0].Value = (indexSecuriti + 1).ToString();

                nRow.Cells.Add(new DataGridViewTextBoxCell());
                nRow.Cells[1].Value = securities[indexSecuriti].NameClass;

                nRow.Cells.Add(new DataGridViewTextBoxCell());
                nRow.Cells[2].Value = securities[indexSecuriti].SecurityType;

                nRow.Cells.Add(new DataGridViewTextBoxCell());
                nRow.Cells[3].Value = securities[indexSecuriti].Name;

                nRow.Cells.Add(new DataGridViewTextBoxCell());
                nRow.Cells[4].Value = securities[indexSecuriti].NameFull;

                nRow.Cells.Add(new DataGridViewTextBoxCell());
                nRow.Cells[5].Value = securities[indexSecuriti].NameId;

                DataGridViewCheckBoxCell checkBox = new DataGridViewCheckBoxCell();
                nRow.Cells.Add(checkBox);

                ActivatedSecurity activatedSecurity =
                    _screener.SecuritiesNames.Find(s => s.SecurityName == securities[indexSecuriti].Name);

                if (activatedSecurity != null &&
                    activatedSecurity.IsOn == true)
                {
                    checkBox.Value = true;
                }

                rows.Add(nRow);
            }

            if (rows.Count > 0)
            {
                _gridSecurities.Rows.AddRange(rows.ToArray());
            }

            SecuritiesHost.Child = _gridSecurities;
        }

        private void CheckBoxSelectAllCheckBox_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                bool isCheck = CheckBoxSelectAllCheckBox.IsChecked.Value;

                for (int i = 0; i < _gridSecurities.Rows.Count; i++)
                {
                    if (_gridSecurities.Rows[i].Cells[6].ReadOnly == false)
                    {
                        _gridSecurities.Rows[i].Cells[6].Value = isCheck;
                    }
                }
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private ActivatedSecurity GetSecurity(DataGridViewRow row)
        {
            ActivatedSecurity sec = new ActivatedSecurity();
            sec.SecurityClass = row.Cells[1].Value.ToString();
            sec.SecurityName = row.Cells[3].Value.ToString();

            if (row.Cells[6].Value != null)
            {
                sec.IsOn = Convert.ToBoolean(row.Cells[6].Value);
            }

            return sec;
        }

        private void TryUpdateTimeFramePermissions()
        {
            try
            {
                if (_candlesRealizationGrid == null)
                {
                    return;
                }

                if (_screener.StartProgram != StartProgram.IsOsOptimizer
                     && _screener.StartProgram != StartProgram.IsTester)
                {
                    return;
                }

                if (CheckBoxSaveTradeArrayInCandle.Dispatcher.CheckAccess() == false)
                {
                    CheckBoxSaveTradeArrayInCandle.Dispatcher.Invoke(
                        new Action(TryUpdateTimeFramePermissions));
                    return;
                }

                for (int i = 0; i < _candlesRealizationGrid.Rows.Count; i++)
                {
                    DataGridViewRow row = _candlesRealizationGrid.Rows[i];

                    TimeFrame currentTf;

                    if (row.Cells == null
                        || row.Cells.Count <= 2
                        || Enum.TryParse(row.Cells[1].Value.ToString(), out currentTf) == false)
                    {
                        continue;
                    }

                    DataGridViewComboBoxCell cell = (DataGridViewComboBoxCell)row.Cells[1];
                    CheckCurrentTfInSecuritiesForTesterOrOptimizer(cell);
                }
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void CheckCurrentTfInSecuritiesForTesterOrOptimizer(DataGridViewComboBoxCell box)
        {
            try
            {
                if (_screener.StartProgram != StartProgram.IsOsOptimizer
                && _screener.StartProgram != StartProgram.IsTester)
                {
                    return;
                }

                if (_gridSecurities.Rows.Count == 0)
                {
                    return;
                }

                if (box.Value == null)
                {
                    return;
                }

                // 1 берём текущий выбранный ТФ

                TimeFrame currentTf;

                if (Enum.TryParse(box.Value.ToString(), out currentTf) == false)
                {
                    return;
                }

                // 2 берём все доступные данные из сервера

                TesterServer serverTester = null;
                OptimizerServer serverOpt = null;

                IServer serverI = ServerMaster.GetServers()[0];

                if (serverI.ServerType == ServerType.Tester)
                {
                    serverTester = (TesterServer)serverI;

                    if (serverTester.TypeTesterData != TesterDataType.Candle)
                    {
                        return;
                    }
                }
                else if (serverI.ServerType == ServerType.Optimizer)
                {
                    serverOpt = (OptimizerServer)serverI;

                    if (serverOpt.TypeTesterData != TesterDataType.Candle)
                    {
                        return;
                    }
                }

                List<SecurityTester> securities = null;

                if (serverTester != null)
                {
                    securities = serverTester.SecuritiesTester;
                }
                else if (serverOpt != null)
                {
                    securities = serverOpt.SecuritiesTester;
                }

                // 3 бежим по таблице бумаг и запрещаем те по которым нет этого таймфрейма

                for (int i = 0; i < _gridSecurities.Rows.Count; i++)
                {
                    string currentSecurity = _gridSecurities.Rows[i].Cells[3].Value.ToString();

                    bool haveThisTf = false;

                    for (int i2 = 0; i2 < securities.Count; i2++)
                    {
                        if (securities[i2].Security.Name == currentSecurity
                            && securities[i2].TimeFrame == currentTf)
                        {
                            haveThisTf = true;
                            break;
                        }
                    }

                    if (haveThisTf == true)
                    {
                        _gridSecurities.Rows[i].Cells[6].ReadOnly = false;

                        _gridSecurities.Rows[i].Cells[6].Style.BackColor
                            = _gridSecurities.Columns[0].DefaultCellStyle.BackColor;

                        _gridSecurities.Rows[i].Cells[6].Style.SelectionBackColor
                             = _gridSecurities.Columns[0].DefaultCellStyle.SelectionBackColor;

                    }
                    else if (haveThisTf == false)
                    {
                        _gridSecurities.Rows[i].Cells[6].ReadOnly = true;
                        _gridSecurities.Rows[i].Cells[6].Style.BackColor = Themes.ThemeManager.GetColorWinForms("GridCellDisabledColor");
                        _gridSecurities.Rows[i].Cells[6].Style.SelectionBackColor = Themes.ThemeManager.GetColorWinForms("GridCellDisabledColor");

                        DataGridViewCheckBoxCell cellIsOn = (DataGridViewCheckBoxCell)_gridSecurities.Rows[i].Cells[6];

                        if (cellIsOn.Value != null
                            && cellIsOn.Value.ToString() == "True")
                        {
                            cellIsOn.Value = false;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        #endregion

        #region Search by securities table

        private void TextBoxSearchSecurity_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
        {
            try
            {
                if (TextBoxSearchSecurity.Text == ""
                && TextBoxSearchSecurity.IsKeyboardFocused == false)
                {
                    TextBoxSearchSecurity.Text = OsLocalization.Market.Label64;
                }
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void TextBoxSearchSecurity_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
        {
            try
            {
                if (TextBoxSearchSecurity.Text == OsLocalization.Market.Label64)
                {
                    TextBoxSearchSecurity.Text = "";
                }
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void TextBoxSearchSecurity_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            try
            {
                if (TextBoxSearchSecurity.Text == "")
                {
                    TextBoxSearchSecurity.Text = OsLocalization.Market.Label64;
                }
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private List<int> _searchResults = new List<int>();

        private void TextBoxSearchSecurity_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            try
            {
                UpdateSearchResults();
                UpdateSearchPanel();
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void UpdateSearchResults()
        {
            try
            {
                _searchResults.Clear();

                string key = TextBoxSearchSecurity.Text;

                if (key == "")
                {
                    UpdateSearchPanel();
                    return;
                }

                key = key.ToLower();

                int indexFirstSec = int.MaxValue;

                for (int i = 0; i < _gridSecurities.Rows.Count; i++)
                {
                    string security = "";
                    string secSecond = "";

                    if (_gridSecurities.Rows[i].Cells[4].Value != null)
                    {
                        security = _gridSecurities.Rows[i].Cells[4].Value.ToString();
                    }

                    if (_gridSecurities.Rows[i].Cells[3].Value != null)
                    {
                        secSecond = _gridSecurities.Rows[i].Cells[3].Value.ToString();
                    }

                    security = security.ToLower();
                    secSecond = secSecond.ToLower();

                    if (security.Contains(key) || secSecond.Contains(key))
                    {
                        if (security.IndexOf(key) == 0 || secSecond.IndexOf(key) == 0)
                        {
                            indexFirstSec = i;
                        }

                        _searchResults.Add(i);
                    }
                }

                if (_searchResults.Count > 1 && _searchResults.Contains(indexFirstSec) && _searchResults.IndexOf(indexFirstSec) != 0)
                {
                    int index = _searchResults.IndexOf(indexFirstSec);
                    _searchResults.RemoveAt(index);
                    _searchResults.Insert(0, indexFirstSec);
                }
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void UpdateSearchPanel()
        {
            try
            {
                if (_searchResults.Count == 0)
                {
                    ButtonRightInSearchResults.Visibility = Visibility.Hidden;
                    ButtonLeftInSearchResults.Visibility = Visibility.Hidden;
                    LabelCurrentResultShow.Visibility = Visibility.Hidden;
                    LabelCommasResultShow.Visibility = Visibility.Hidden;
                    LabelCountResultsShow.Visibility = Visibility.Hidden;
                    return;
                }

                int firstRow = _searchResults[0];

                _gridSecurities.Rows[firstRow].Selected = true;
                _gridSecurities.FirstDisplayedScrollingRowIndex = firstRow;

                if (_searchResults.Count < 2)
                {
                    ButtonRightInSearchResults.Visibility = Visibility.Hidden;
                    ButtonLeftInSearchResults.Visibility = Visibility.Hidden;
                    LabelCurrentResultShow.Visibility = Visibility.Hidden;
                    LabelCommasResultShow.Visibility = Visibility.Hidden;
                    LabelCountResultsShow.Visibility = Visibility.Hidden;
                    return;
                }

                LabelCurrentResultShow.Content = 1.ToString();
                LabelCountResultsShow.Content = (_searchResults.Count).ToString();

                ButtonRightInSearchResults.Visibility = Visibility.Visible;
                ButtonLeftInSearchResults.Visibility = Visibility.Visible;
                LabelCurrentResultShow.Visibility = Visibility.Visible;
                LabelCommasResultShow.Visibility = Visibility.Visible;
                LabelCountResultsShow.Visibility = Visibility.Visible;
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void ButtonLeftInSearchResults_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                int indexRow = Convert.ToInt32(LabelCurrentResultShow.Content) - 1;

                int maxRowIndex = Convert.ToInt32(LabelCountResultsShow.Content);

                if (indexRow <= 0)
                {
                    indexRow = maxRowIndex;
                    LabelCurrentResultShow.Content = maxRowIndex.ToString();
                }
                else
                {
                    LabelCurrentResultShow.Content = (indexRow).ToString();
                }

                int realInd = _searchResults[indexRow - 1];

                _gridSecurities.Rows[realInd].Selected = true;
                _gridSecurities.FirstDisplayedScrollingRowIndex = realInd;
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void ButtonRightInSearchResults_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                int indexRow = Convert.ToInt32(LabelCurrentResultShow.Content) - 1 + 1;

                int maxRowIndex = Convert.ToInt32(LabelCountResultsShow.Content);

                if (indexRow >= maxRowIndex)
                {
                    indexRow = 0;
                    LabelCurrentResultShow.Content = 1.ToString();
                }
                else
                {
                    LabelCurrentResultShow.Content = (indexRow + 1).ToString();
                }

                int realInd = _searchResults[indexRow];

                _gridSecurities.Rows[realInd].Selected = true;
                _gridSecurities.FirstDisplayedScrollingRowIndex = realInd;
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void TextBoxSearchSecurity_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            try
            {
                if (e.Key == Key.Enter)
                {
                    int rowIndex = 0;
                    for (int i = 0; i < _gridSecurities.Rows.Count; i++)
                    {
                        if (_gridSecurities.Rows[i].Selected == true)
                        {
                            rowIndex = i;
                            break;
                        }
                        if (i == _gridSecurities.Rows.Count - 1)
                        {
                            return;
                        }
                    }

                    DataGridViewCheckBoxCell checkBox = (DataGridViewCheckBoxCell)_gridSecurities.Rows[rowIndex].Cells[6];
                    if (Convert.ToBoolean(checkBox.Value) == false)
                    {
                        checkBox.Value = true;
                        TextBoxSearchSecurity.Text = "";
                    }
                    else
                    {
                        checkBox.Value = false;
                        TextBoxSearchSecurity.Text = "";
                    }
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        #endregion

        #region Save or Load settings

        private void ButtonSaveSet_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                SaveFileDialog saveFileDialog = new SaveFileDialog();
                saveFileDialog.InitialDirectory = System.Windows.Forms.Application.StartupPath;
                saveFileDialog.Filter = "txt files (*.txt)|*.txt|All files (*.*)|*.*";

                saveFileDialog.RestoreDirectory = true;
                saveFileDialog.ShowDialog();

                if (string.IsNullOrEmpty(saveFileDialog.FileName))
                {
                    return;
                }

                string filePath = saveFileDialog.FileName;

                MassSourcesCreator curSettings = GetCurSettings();

                if (curSettings == null)
                {
                    CustomMessageBoxUi saveUi = new CustomMessageBoxUi(OsLocalization.ConvertToLocString("Eng:Settings are not saved. Check the server and the candle data type selection_Ru:Настройки не сохранены. Проверьте выбор сервера и типа данных_"));
                    saveUi.ShowDialog();
                    return;
                }

                if (File.Exists(filePath) == false)
                {
                    using (FileStream stream = File.Create(filePath))
                    {
                        // do nothin
                    }
                }

                try
                {
                    using (StreamWriter writer = new StreamWriter(filePath))
                    {
                        writer.WriteLine(curSettings.GetSaveString());
                    }
                }
                catch (Exception error)
                {
                    CustomMessageBoxUi ui = new CustomMessageBoxUi(error.ToString());
                    ui.ShowDialog();
                }
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void ButtonLoadSet_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                OpenFileDialog openFileDialog = new OpenFileDialog();
                openFileDialog.Filter = "txt files (*.txt)|*.txt|All files (*.*)|*.*";
                openFileDialog.InitialDirectory = System.Windows.Forms.Application.StartupPath;
                openFileDialog.RestoreDirectory = true;
                openFileDialog.ShowDialog();

                if (string.IsNullOrEmpty(openFileDialog.FileName))
                {
                    return;
                }

                string filePath = openFileDialog.FileName;

                if (File.Exists(filePath) == false)
                {
                    return;
                }

                try
                {
                    MassSourcesCreator sourcesCreator = new MassSourcesCreator(StartProgram.IsOsTrader);

                    using (StreamReader reader = new StreamReader(filePath))
                    {
                        string fileStr = reader.ReadToEnd();
                        sourcesCreator.LoadFromString(fileStr);
                        LoadSettingsOnGui(sourcesCreator);
                    }
                }
                catch (Exception error)
                {
                    CustomMessageBoxUi ui = new CustomMessageBoxUi(error.ToString());
                    ui.ShowDialog();
                }
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        // A failed parse must never apply default(enum); the caller refuses the save instead.
        private static bool TryReadEnumName<T>(string raw, out T value) where T : struct
        {
            value = default(T);

            if (string.IsNullOrWhiteSpace(raw))
            {
                return false;
            }

            object parsed;

            if (Enum.TryParse(typeof(T), raw.Trim(), true, out parsed) == false
                || parsed == null)
            {
                return false;
            }

            value = (T)parsed;
            return true;
        }

        private MassSourcesCreator GetCurSettings()
        {
            MassSourcesCreator curCreator = new MassSourcesCreator(StartProgram.IsTester);

            curCreator.PortfolioName = ComboBoxPortfolio.Text;
            if (CheckBoxIsEmulator.IsChecked != null)
            {
                curCreator.EmulatorIsOn = CheckBoxIsEmulator.IsChecked.Value;
            }

            ServerType curServerType;
            if (TryReadEnumName(ComboBoxTypeServer.Text.Split('_')[0], out curServerType) == false)
            {
                return null;
            }
            curCreator.ServerType = curServerType;

            CandleMarketDataType createType;
            if (TryReadEnumName(ComboBoxCandleMarketDataType.Text, out createType) == false)
            {
                return null;
            }
            curCreator.CandleMarketDataType = createType;

            CommissionType typeCommission;
            if (TryReadEnumName(ComboBoxCommissionType.Text, out typeCommission) == false)
            {
                return null;
            }
            curCreator.CommissionType = typeCommission;

            if (ComboBoxClass.SelectedItem != null)
            {
                curCreator.SecuritiesClass = ComboBoxClass.SelectedItem.ToString();
            }

            try
            {
                curCreator.CommissionValue = TextBoxCommissionValue.Text.ToDecimal();
            }
            catch
            {
                // ignore
            }

            curCreator.CandleCreateMethodType = ComboBoxCandleCreateMethodType.Text;
            curCreator.SaveTradesInCandles = _saveTradesInCandles;

            ACandlesSeriesRealization candlesCur = curCreator.CandleSeriesRealization;

            for (int i = 0; i < _series.Count; i++)
            {
                if (candlesCur.GetType().Name == _series[i].GetType().Name)
                {
                    for (int j = 0; j < _series[i].Parameters.Count; j++)
                    {
                        candlesCur.Parameters[j].LoadParamFromString(_series[i].Parameters[j].GetStringToSave().Split('#')[1]);

                        if (candlesCur.Parameters[j].SysName == "TimeFrame"
                            && candlesCur.Parameters[j].Type == CandlesParameterType.StringCollection)
                        {
                            string tfStr = ((CandlesParameterString)candlesCur.Parameters[j]).ValueString;

                            TimeFrame tf;

                            if (TryReadEnumName(tfStr, out tf) == false)
                            {
                                string logTf = tfStr != null && tfStr.Length > 40 ? tfStr.Substring(0, 40) : tfStr;
                                SendNewLogMessage("BotTabScreener. TimeFrame parameter is not readable: '" + logTf + "'. Changes are not applied.", LogMessageType.System);
                                // A console host has no UI to own the modal; the log line keeps the refusal visible.
                                if (System.Windows.Application.Current != null)
                                {
                                    MessageBox.Show(OsLocalization.ConvertToLocString("Eng:Time frame is not selected correctly. Choose a valid time frame_Ru:Таймфрейм выбран неверно. Выберите допустимый таймфрейм_"));
                                }
                                return null;
                            }

                            curCreator.TimeFrame = tf;
                        }
                    }
                    break;
                }
            }

            List<ActivatedSecurity> securities = new List<ActivatedSecurity>();

            for (int i = 0; i < _gridSecurities.Rows.Count; i++)
            {
                DataGridViewCheckBoxCell checkBoxCell = (DataGridViewCheckBoxCell)_gridSecurities.Rows[i].Cells[6];

                if (checkBoxCell.Value == null ||
                    Convert.ToBoolean(checkBoxCell.Value.ToString()) == false)
                {
                    continue;
                }

                ActivatedSecurity sec = GetSecurity(_gridSecurities.Rows[i]);

                if (sec == null)
                {
                    continue;
                }

                securities.Add(sec);
            }

            curCreator.SecuritiesNames = securities;

            return curCreator;
        }

        private void LoadSettingsOnGui(MassSourcesCreator curCreator)
        {
            try
            {
                for (int i = 0; ComboBoxPortfolio.Items != null && i < ComboBoxPortfolio.Items.Count; i++)
                {
                    if (ComboBoxPortfolio.Items[i] == null)
                    {
                        continue;
                    }

                    string portfolio = ComboBoxPortfolio.Items[i].ToString();

                    if (portfolio == curCreator.PortfolioName)
                    {
                        ComboBoxPortfolio.Text = curCreator.PortfolioName;
                    }
                }

                CheckBoxIsEmulator.IsChecked = curCreator.EmulatorIsOn;

                ComboBoxCandleMarketDataType.Text = curCreator.CandleMarketDataType.ToString();
                ComboBoxCandleCreateMethodType.Text = curCreator.CandleCreateMethodType.ToString();
                ComboBoxCommissionType.Text = curCreator.CommissionType.ToString();
                ComboBoxClass.SelectedItem = curCreator.SecuritiesClass.ToString();
                TextBoxCommissionValue.Text = curCreator.CommissionValue.ToString();

                for (int i = 0; i < _gridSecurities.Rows.Count; i++)
                {
                    DataGridViewCheckBoxCell checkBoxCell = (DataGridViewCheckBoxCell)_gridSecurities.Rows[i].Cells[6];

                    string securityName = _gridSecurities.Rows[i].Cells[3].Value.ToString();

                    bool isInArray = false;

                    for (int j = 0; j < curCreator.SecuritiesNames.Count; j++)
                    {
                        if (curCreator.SecuritiesNames[j].SecurityName == securityName)
                        {
                            isInArray = true;
                            break;
                        }
                    }

                    if (isInArray)
                    {
                        checkBoxCell.Value = true;
                    }
                    else
                    {
                        checkBoxCell.Value = false;
                    }
                }
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        #endregion

        #region TimeFrame selection. Candles type selection

        private List<ACandlesSeriesRealization> _series = new List<ACandlesSeriesRealization>();

        private ACandlesSeriesRealization _selectedSeries;

        private void ActivateCandlesTypesControls()
        {
            try
            {
                List<string> types = CandleFactory.GetCandlesNames();

                for (int i = 0; i < types.Count; i++)
                {
                    ComboBoxCandleCreateMethodType.Items.Add(types[i]);
                }

                ComboBoxCandleCreateMethodType.SelectedItem = _screener.CandleCreateMethodType.ToString();
                ComboBoxCandleCreateMethodType.SelectionChanged += ComboBoxCandleCreateMethodType_SelectionChanged;

                for (int i = 0; i < types.Count; i++)
                {
                    _series.Add(CandleFactory.CreateCandleSeriesRealization(types[i]));
                    _series[_series.Count - 1].Init(_screener.StartProgram);
                }

                ACandlesSeriesRealization candlesCur = _screener.CandleSeriesRealization;

                for (int i = 0; i < _series.Count; i++)
                {
                    if (candlesCur.GetType().Name == _series[i].GetType().Name)
                    {
                        for (int j = 0; j < _series[i].Parameters.Count; j++)
                        {
                            _series[i].Parameters[j].LoadParamFromString(candlesCur.Parameters[j].GetStringToSave().Split('#')[1]);

                        }
                        _selectedSeries = _series[i];
                        break;
                    }
                }

                CreateCandleRealizationGrid();
                RepaintCandleRealizationGrid(_selectedSeries);
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private DataGridView _candlesRealizationGrid;

        private void RepaintCandleRealizationGrid(ACandlesSeriesRealization candlesRealization)
        {
            try
            {
                if (_candlesRealizationGrid == null)
                {
                    return;
                }
                _candlesRealizationGrid.Rows.Clear();

                List<ICandleSeriesParameter> parameters = candlesRealization.Parameters;

                for (int i = 0; i < parameters.Count; i++)
                {
                    _candlesRealizationGrid.Rows.Add(GetRowCandlesParameters(parameters[i]));
                }
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private DataGridViewRow GetRowCandlesParameters(ICandleSeriesParameter param)
        {
            DataGridViewRow row = new DataGridViewRow();

            row.Cells.Add(new DataGridViewTextBoxCell());
            row.Cells[0].Value = param.Label;

            if (param.Type == CandlesParameterType.Int)
            {
                row.Cells.Add(new DataGridViewTextBoxCell());
                row.Cells[1].Value = ((CandlesParameterInt)param).ValueInt.ToString();
            }
            else if (param.Type == CandlesParameterType.Decimal)
            {
                row.Cells.Add(new DataGridViewTextBoxCell());
                row.Cells[1].Value = ((CandlesParameterDecimal)param).ValueDecimal.ToString();
            }
            else if (param.Type == CandlesParameterType.Bool)
            {
                DataGridViewCheckBoxCell cell = new DataGridViewCheckBoxCell();
                cell.Value = ((CandlesParameterBool)param).ValueBool;
                row.Cells.Add(cell);
            }
            else if (param.Type == CandlesParameterType.StringCollection)
            {
                DataGridViewComboBoxCell cell = new DataGridViewComboBoxCell();

                CandlesParameterString parameterStr = (CandlesParameterString)param;

                if (parameterStr.SysName == "TimeFrame")
                {
                    LoadTimeFrameBox(cell);
                    CheckCurrentTfInSecuritiesForTesterOrOptimizer(cell);
                }
                else
                {
                    for (int i = 0; i < parameterStr.ValuesString.Count; i++)
                    {
                        cell.Items.Add(parameterStr.ValuesString[i]);
                    }
                }

                for (int i = 0; i < cell.Items.Count; i++)
                {
                    if (cell.Items[i].ToString() == parameterStr.ValueString)
                    {
                        cell.Value = parameterStr.ValueString;
                        break;
                    }
                }

                if (cell.Value == null &&
                    cell.Items.Count > 0)
                {
                    cell.Value = cell.Items[0].ToString();
                    parameterStr.ValueString = cell.Items[0].ToString();
                }

                row.Cells.Add(cell);
            }

            return row;
        }

        private CandleMarketDataType GetCandleMarketDataType(TesterDataType type)
        {
            if (type == TesterDataType.MarketDepthAllCandleState
                || type == TesterDataType.MarketDepthOnlyReadyCandle)
            {
                return CandleMarketDataType.MarketDepth;
            }

            return CandleMarketDataType.Tick;
        }

        private void LoadTimeFrameBox(DataGridViewComboBoxCell box)
        {
            if (ComboBoxCandleCreateMethodType.SelectedItem == null)
            {
                return;
            }

            if (_screener.StartProgram == StartProgram.IsTester)
            {
                // Timeframe
                // таймФрейм

                TesterServer serverTester = null;
                OptimizerServer serverOpt = null;

                IServer serverI = ServerMaster.GetServers()[0];

                if (serverI.ServerType == ServerType.Tester)
                {
                    serverTester = (TesterServer)serverI;
                }
                else if (serverI.ServerType == ServerType.Optimizer)
                {
                    serverOpt = (OptimizerServer)serverI;
                }

                if ((serverTester != null &&
                    serverTester.TypeTesterData != TesterDataType.Candle)
                    ||
                    (serverOpt != null &&
                    serverOpt.TypeTesterData != TesterDataType.Candle))
                {
                    // if we build data on ticks or depths, then any Timeframe can be used
                    // candle manager builds any Timeframe
                    // если строим данные на тиках или стаканах, то можно использовать любой ТФ
                    // менеджер свечей построит любой
                    box.Items.Add(TimeFrame.Day.ToString());
                    box.Items.Add(TimeFrame.Hour4.ToString());
                    box.Items.Add(TimeFrame.Hour2.ToString());
                    box.Items.Add(TimeFrame.Hour1.ToString());
                    box.Items.Add(TimeFrame.Min45.ToString());
                    box.Items.Add(TimeFrame.Min30.ToString());
                    box.Items.Add(TimeFrame.Min20.ToString());
                    box.Items.Add(TimeFrame.Min15.ToString());
                    box.Items.Add(TimeFrame.Min10.ToString());
                    box.Items.Add(TimeFrame.Min5.ToString());
                    box.Items.Add(TimeFrame.Min3.ToString());
                    box.Items.Add(TimeFrame.Min2.ToString());
                    box.Items.Add(TimeFrame.Min1.ToString());
                    box.Items.Add(TimeFrame.Sec30.ToString());
                    box.Items.Add(TimeFrame.Sec20.ToString());
                    box.Items.Add(TimeFrame.Sec15.ToString());
                    box.Items.Add(TimeFrame.Sec10.ToString());
                    box.Items.Add(TimeFrame.Sec5.ToString());
                    box.Items.Add(TimeFrame.Sec2.ToString());
                    box.Items.Add(TimeFrame.Sec1.ToString());

                    TesterDataType testerType = serverTester != null ? serverTester.TypeTesterData : serverOpt.TypeTesterData;
                    ComboBoxCandleMarketDataType.SelectedItem = GetCandleMarketDataType(testerType).ToString();
                    ComboBoxCandleMarketDataType.IsEnabled = true;
                }
                else
                {
                    // then if we use ready-made candles, then we need to use only those Timeframe that are
                    // and they are inserted only when we select the security in the method
                    // далее, если используем готовые свечки, то нужно ставить только те ТФ, которые есть
                    // и вставляются они только когда мы выбираем бумагу в методе 

                    List<SecurityTester> securities = null;

                    if (serverTester != null)
                    {
                        securities = serverTester.SecuritiesTester;
                    }
                    else if (serverOpt != null)
                    {
                        securities = serverOpt.SecuritiesTester;
                    }

                    if (securities == null ||
                        securities.Count == 0)
                    {
                        return;
                    }

                    List<string> timeFramesArray = new List<string>();

                    for (int i = 0; i < securities.Count; i++)
                    {
                        TimeFrame curTf = securities[i].TimeFrame;

                        bool isInArray = false;

                        for (int i2 = 0; i2 < timeFramesArray.Count; i2++)
                        {
                            if (timeFramesArray[i2] == curTf.ToString())
                            {
                                isInArray = true;
                                break;
                            }
                        }

                        if (isInArray == false)
                        {
                            timeFramesArray.Add(curTf.ToString());
                        }
                    }

                    for (int i = 0; i < timeFramesArray.Count; i++)
                    {
                        box.Items.Add(timeFramesArray[i]);
                    }

                    ComboBoxCandleCreateMethodType.SelectedItem = CandleCreateMethodType.Simple.ToString();
                    ComboBoxCandleCreateMethodType.IsEnabled = false;

                    ComboBoxCandleMarketDataType.SelectedItem = CandleMarketDataType.Tick.ToString();
                    ComboBoxCandleMarketDataType.IsEnabled = false;
                }
            }
            else
            {
                List<IServer> serversAll = ServerMaster.GetServers();

                IServer server =
                  serversAll.Find(server1 =>
                  server1.ServerType == _selectedServerType
                  && server1.ServerNameAndPrefix == _selectedServerName);

                IServerPermission permission = ServerMaster.GetServerPermission(_selectedServerType);

                if (server == null
                    || permission == null)
                {
                    box.Items.Add(TimeFrame.Day.ToString());
                    box.Items.Add(TimeFrame.Hour4.ToString());
                    box.Items.Add(TimeFrame.Hour2.ToString());
                    box.Items.Add(TimeFrame.Hour1.ToString());
                    box.Items.Add(TimeFrame.Min45.ToString());
                    box.Items.Add(TimeFrame.Min30.ToString());
                    box.Items.Add(TimeFrame.Min20.ToString());
                    box.Items.Add(TimeFrame.Min15.ToString());
                    box.Items.Add(TimeFrame.Min10.ToString());
                    box.Items.Add(TimeFrame.Min5.ToString());
                    box.Items.Add(TimeFrame.Min3.ToString());
                    box.Items.Add(TimeFrame.Min2.ToString());
                    box.Items.Add(TimeFrame.Min1.ToString());
                    box.Items.Add(TimeFrame.Sec30.ToString());
                    box.Items.Add(TimeFrame.Sec20.ToString());
                    box.Items.Add(TimeFrame.Sec15.ToString());
                    box.Items.Add(TimeFrame.Sec10.ToString());
                    box.Items.Add(TimeFrame.Sec5.ToString());
                    box.Items.Add(TimeFrame.Sec2.ToString());
                    box.Items.Add(TimeFrame.Sec1.ToString());
                }
                else
                {
                    if (permission.TradeTimeFramePermission.TimeFrameDayIsOn)
                        box.Items.Add(TimeFrame.Day.ToString());

                    if (permission.TradeTimeFramePermission.TimeFrameHour4IsOn)
                        box.Items.Add(TimeFrame.Hour4.ToString());

                    if (permission.TradeTimeFramePermission.TimeFrameHour2IsOn)
                        box.Items.Add(TimeFrame.Hour2.ToString());

                    if (permission.TradeTimeFramePermission.TimeFrameHour1IsOn)
                        box.Items.Add(TimeFrame.Hour1.ToString());

                    if (permission.TradeTimeFramePermission.TimeFrameMin45IsOn)
                        box.Items.Add(TimeFrame.Min45.ToString());

                    if (permission.TradeTimeFramePermission.TimeFrameMin30IsOn)
                        box.Items.Add(TimeFrame.Min30.ToString());

                    if (permission.TradeTimeFramePermission.TimeFrameMin20IsOn)
                        box.Items.Add(TimeFrame.Min20.ToString());

                    if (permission.TradeTimeFramePermission.TimeFrameMin15IsOn)
                        box.Items.Add(TimeFrame.Min15.ToString());

                    if (permission.TradeTimeFramePermission.TimeFrameMin10IsOn)
                        box.Items.Add(TimeFrame.Min10.ToString());

                    if (permission.TradeTimeFramePermission.TimeFrameMin5IsOn)
                        box.Items.Add(TimeFrame.Min5.ToString());

                    if (permission.TradeTimeFramePermission.TimeFrameMin3IsOn)
                        box.Items.Add(TimeFrame.Min3.ToString());

                    if (permission.TradeTimeFramePermission.TimeFrameMin2IsOn)
                        box.Items.Add(TimeFrame.Min2.ToString());

                    if (permission.TradeTimeFramePermission.TimeFrameMin1IsOn)
                        box.Items.Add(TimeFrame.Min1.ToString());

                    if (permission.TradeTimeFramePermission.TimeFrameSec30IsOn)
                        box.Items.Add(TimeFrame.Sec30.ToString());

                    if (permission.TradeTimeFramePermission.TimeFrameSec20IsOn)
                        box.Items.Add(TimeFrame.Sec20.ToString());

                    if (permission.TradeTimeFramePermission.TimeFrameSec15IsOn)
                        box.Items.Add(TimeFrame.Sec15.ToString());

                    if (permission.TradeTimeFramePermission.TimeFrameSec10IsOn)
                        box.Items.Add(TimeFrame.Sec10.ToString());

                    if (permission.TradeTimeFramePermission.TimeFrameSec5IsOn)
                        box.Items.Add(TimeFrame.Sec5.ToString());

                    if (permission.TradeTimeFramePermission.TimeFrameSec2IsOn)
                        box.Items.Add(TimeFrame.Sec2.ToString());

                    if (permission.TradeTimeFramePermission.TimeFrameSec1IsOn)
                        box.Items.Add(TimeFrame.Sec1.ToString());
                }

            }
        }

        private void CreateCandleRealizationGrid()
        {
            try
            {
                DataGridView newGrid =
                DataGridFactory.GetDataGridView(DataGridViewSelectionMode.FullRowSelect, DataGridViewAutoSizeRowsMode.AllCells);

                newGrid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
                newGrid.ScrollBars = ScrollBars.Vertical;
                DataGridViewCellStyle style = newGrid.DefaultCellStyle;

                DataGridViewTextBoxCell cell0 = new DataGridViewTextBoxCell();
                cell0.Style = style;

                DataGridViewColumn colum0 = new DataGridViewColumn();
                colum0.CellTemplate = cell0;
                colum0.HeaderText = "Parameter name";
                colum0.ReadOnly = true;
                colum0.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;

                newGrid.Columns.Add(colum0);

                DataGridViewColumn colum2 = new DataGridViewColumn();
                colum2.CellTemplate = cell0;
                colum2.HeaderText = "Value";
                colum2.ReadOnly = false;
                colum2.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;

                newGrid.Columns.Add(colum2);

                _candlesRealizationGrid = newGrid;
                HostCandleSeriesParameters.Child = _candlesRealizationGrid;

                _candlesRealizationGrid.CellEndEdit += _candlesRealizationGrid_CellEndEdit;
                _candlesRealizationGrid.DataError += _candlesRealizationGrid_DataError;
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void _candlesRealizationGrid_DataError(object sender, DataGridViewDataErrorEventArgs e)
        {
            SendNewLogMessage(e.ToString(), LogMessageType.Error);
        }

        private void DeleteCandleRealizationGrid()
        {
            try
            {
                if (_candlesRealizationGrid != null)
                {
                    DataGridFactory.ClearLinks(_candlesRealizationGrid);
                    _candlesRealizationGrid.CellEndEdit -= _candlesRealizationGrid_CellEndEdit;
                    _candlesRealizationGrid.DataError -= _candlesRealizationGrid_DataError;
                    _candlesRealizationGrid.Rows.Clear();
                    _candlesRealizationGrid.Columns.Clear();
                    _candlesRealizationGrid.DataSource = null;
                    _candlesRealizationGrid.Dispose();
                    _candlesRealizationGrid = null;
                }

                if (HostCandleSeriesParameters != null)
                {
                    HostCandleSeriesParameters.Child = null;
                }
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void _candlesRealizationGrid_CellEndEdit(object sender, DataGridViewCellEventArgs e)
        {
            try
            {
                int row = e.RowIndex;

                if (_candlesRealizationGrid.Rows[row].Cells[1].Value == null)
                {
                    return;
                }

                string value = _candlesRealizationGrid.Rows[row].Cells[1].Value.ToString();

                ICandleSeriesParameter param = _selectedSeries.Parameters[row];

                if (param.Type == CandlesParameterType.Int)
                {
                    try
                    {
                        ((CandlesParameterInt)param).ValueInt = Convert.ToInt32(value);
                    }
                    catch
                    {
                        _candlesRealizationGrid.Rows[row].Cells[1].Value = ((CandlesParameterInt)param).ValueInt.ToString();
                    }
                }
                else if (param.Type == CandlesParameterType.Decimal)
                {
                    try
                    {
                        ((CandlesParameterDecimal)param).ValueDecimal = value.ToDecimal();
                    }
                    catch
                    {
                        _candlesRealizationGrid.Rows[row].Cells[1].Value = ((CandlesParameterDecimal)param).ValueDecimal.ToString();
                    }
                }
                else if (param.Type == CandlesParameterType.Bool)
                {
                    try
                    {
                        ((CandlesParameterBool)param).ValueBool = Convert.ToBoolean(value);
                    }
                    catch
                    {
                        _candlesRealizationGrid.Rows[row].Cells[1].Value = ((CandlesParameterBool)param).ValueBool;
                    }
                }
                else if (param.Type == CandlesParameterType.StringCollection)
                {
                    ((CandlesParameterString)param).ValueString = value;

                    if (param.SysName == "TimeFrame")
                    {
                        DataGridViewComboBoxCell cell = (DataGridViewComboBoxCell)_candlesRealizationGrid.Rows[row].Cells[1];

                        CheckCurrentTfInSecuritiesForTesterOrOptimizer(cell);
                    }

                }
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void ComboBoxCandleCreateMethodType_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            try
            {
                if (ComboBoxCandleCreateMethodType.SelectedValue == null)
                {
                    return;
                }

                string seriesType = ComboBoxCandleCreateMethodType.SelectedValue.ToString();

                for (int i = 0; i < _series.Count; i++)
                {
                    string curType = _series[i].GetType().Name;

                    if (curType == seriesType)
                    {
                        _selectedSeries = _series[i];
                        break;
                    }
                }

                RepaintCandleRealizationGrid(_selectedSeries);
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        #endregion

        #region Posts collection

        private InstructionsUi _instructionsUi;

        private void ButtonPostsTabScreener_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (_instructionsUi == null)
                {
                    _instructionsUi = new InstructionsUi(
                        InteractiveInstructions.ScreenerPosts.AllInstructionsInClass, InteractiveInstructions.ScreenerPosts.AllInstructionsInClassDescription);
                    _instructionsUi.Show();
                    _instructionsUi.Closed += _instructionsUi_Closed;
                }
                else
                {
                    if (_instructionsUi.WindowState == WindowState.Minimized)
                    {
                        _instructionsUi.WindowState = WindowState.Normal;
                    }
                    _instructionsUi.Activate();
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void _instructionsUi_Closed(object sender, EventArgs e)
        {
            try
            {
                _instructionsUi.Closed -= _instructionsUi_Closed;
                _instructionsUi = null;
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        #endregion

        #region  Logging

        private void SendNewLogMessage(string message, LogMessageType type)
        {
            if (LogMessageEvent != null)
            {
                LogMessageEvent(message, type);
            }
        }

        public event Action<string, LogMessageType> LogMessageEvent;

        #endregion
    }
}