/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using System;
using System.Globalization;
using System.Windows;
using OsEngine.Language;
using OsEngine.OsTrader.Panels;

namespace OsEngine.Robots.Patterns
{
    public partial class PivotPointsRobotUi : Window
    {
        private PivotPointsRobot _strategy;

        public PivotPointsRobotUi(PivotPointsRobot strategy)
        {
            InitializeComponent();
            OsEngine.Layout.StickyBorders.Listen(this);
            OsEngine.Layout.StartupLocation.Start_MouseInCentre(this);
            _strategy = strategy;

            TextBoxVolumeOne.Text = _strategy._volume.ToString();
            TextBoxAssetInPortfolio.Text = "Prime";
            TextBoxSlippage.Text = _strategy.Slippage.ToString(new CultureInfo("ru-RU"));

            TextBoxStop.Text = _strategy.Stop.ToString(new CultureInfo("ru-RU"));


            ComboBoxRegime.Items.Add(BotTradeRegime.Off);
            ComboBoxRegime.Items.Add(BotTradeRegime.On);
            ComboBoxRegime.Items.Add(BotTradeRegime.OnlyClosePosition);
            ComboBoxRegime.Items.Add(BotTradeRegime.OnlyLong);
            ComboBoxRegime.Items.Add(BotTradeRegime.OnlyShort);
            ComboBoxRegime.SelectedItem = _strategy.Regime;

            ComboBoxVolumeType.Items.Add("Deposit percent");
            ComboBoxVolumeType.Items.Add("Contracts");
            ComboBoxVolumeType.Items.Add("Contract currency");
            ComboBoxVolumeType.SelectedItem = _strategy._volumeType;

            LabelRegime.Content = OsLocalization.Trader.Label115;
            LabelVolume.Content = OsLocalization.Trader.Label30;
            LabelSlippage.Content = OsLocalization.Trader.Label92;
            ButtonAccept.Content = OsLocalization.Trader.Label17;
            LabelStopOrder.Content = OsLocalization.Trader.Label123;
            LabelVolumeType.Content = OsLocalization.Trader.Label554;
            LabelAssetInPortfolio.Content = OsLocalization.Trader.Label555;

            this.Activate();
            this.Focus();
        }

        // A failed parse must never apply default(enum); the caller refuses the change.
        private static bool TryReadEnumName<TEnum>(string rawValue, out TEnum value) where TEnum : struct, Enum
        {
            value = default;
            if (string.IsNullOrWhiteSpace(rawValue))
            {
                return false;
            }
            return Enum.TryParse(rawValue, true, out value);
        }

        private void Button_Click(object sender, RoutedEventArgs e)
        {
            try
            {

                if (Convert.ToDecimal(TextBoxVolumeOne.Text) <= 0 ||
                     Convert.ToDecimal(TextBoxSlippage.Text) < 0 || 
                     Convert.ToDecimal(TextBoxStop.Text) <=0)
                {
                    throw new Exception("");
                }

            }
            catch (Exception)
            {
                MessageBox.Show(OsLocalization.Trader.Label13);
                return;
            }
            _strategy._volumeType = Convert.ToString(ComboBoxVolumeType.Text);
            _strategy._tradeAssetInPortfolio = Convert.ToString(TextBoxAssetInPortfolio.Text);
            _strategy._volume = Convert.ToDecimal(TextBoxVolumeOne.Text);
            _strategy.Slippage = Convert.ToDecimal(TextBoxSlippage.Text);
            _strategy.Stop = Convert.ToDecimal(TextBoxStop.Text);

            BotTradeRegime parsedRegime;
            if (TryReadEnumName(ComboBoxRegime.Text, out parsedRegime) == false)
            {
                MessageBox.Show(OsLocalization.ConvertToLocString("Eng:Value cannot be read from the list. Change is not applied._Ru:Значение не читается из списка. Изменения не применены._"));
                return;
            }
            _strategy.Regime = parsedRegime;

            _strategy.Save();
            Close();
        }
    }
}
