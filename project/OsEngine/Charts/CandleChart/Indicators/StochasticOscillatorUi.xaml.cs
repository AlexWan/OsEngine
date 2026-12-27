/*
 * Your rights to use code governed by this license http://o-s-a.net/doc/license_simple_engine.pdf
 *Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/
using System;
using System.Windows;
using System.Windows.Forms;
using OsEngine.Entity;
using OsEngine.Language;
using MessageBox = System.Windows.MessageBox;
using TextBox = System.Windows.Forms.TextBox;

namespace OsEngine.Charts.CandleChart.Indicators
{
    /// <summary>
    /// Interaction logic  for StochasticOscillatorUi.xaml
    /// Логика взаимодействия для StochasticOscillatorUi.xaml
    /// </summary>
    public partial class StochasticOscillatorUi 
    {
        /// <summary>
        /// indicator
        /// индикатор
        /// </summary>
        private StochasticOscillator _so;

        /// <summary>
        /// whether indicator settings have been changed
        /// изменялись ли настройки индикатора
        /// </summary>
        public bool IsChange;

        /// <summary>
        /// constructor
        /// конструктор
        /// </summary>
        /// <param name="so">configuration indicator/индикатор для настроек</param>
        public StochasticOscillatorUi(StochasticOscillator so)
        {
            InitializeComponent();
            OsEngine.Layout.StickyBorders.Listen(this);
            OsEngine.Layout.StartupLocation.Start_MouseInCentre(this);
            _so = so;

            TextBoxLength.Text = _so.P1.ToString();
            TextBoxLength2.Text = _so.P2.ToString();
            TextBoxLength3.Text = _so.P3.ToString();

            HostColor1.Child = new TextBox();
            HostColor1.Child.BackColor = _so.ColorUp;

            HostColor2.Child = new TextBox();
            HostColor2.Child.BackColor = _so.ColorDown;

            CheckBoxPaintOnOff.IsChecked = _so.PaintOn;


            Movingbox.Items.Add(MovingAverageTypeCalculation.Exponential);
            Movingbox.Items.Add(MovingAverageTypeCalculation.Simple);
            Movingbox.Items.Add(MovingAverageTypeCalculation.Weighted);
            Movingbox.Items.Add(MovingAverageTypeCalculation.Adaptive);
            Movingbox.SelectedItem = _so.TypeCalculationAverage;

            Movingbox.SelectedItem = _so.TypeIndicator;

            ButtonColor1.Content = OsLocalization.Charts.LabelButtonIndicatorColor + " 1";
            ButtonColor2.Content = OsLocalization.Charts.LabelButtonIndicatorColor + " 2";

            CheckBoxPaintOnOff.Content = OsLocalization.Charts.LabelPaintIntdicatorIsVisible;
            ButtonAccept.Content = OsLocalization.Charts.LabelButtonIndicatorAccept;

            LabelIndicatorPeriod1.Content = OsLocalization.Charts.LabelIndicatorPeriod + " 1";
            LabelIndicatorPeriod2.Content = OsLocalization.Charts.LabelIndicatorPeriod + " 2";
            LabelIndicatorPeriod3.Content = OsLocalization.Charts.LabelIndicatorPeriod + " 3";

            LabelIndicatorSmaType.Content = OsLocalization.Charts.LabelIndicatorSmaType;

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

        /// <summary>
        /// accept button
        /// кнопка принять
        /// </summary>
        private void ButtonAccept_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (Convert.ToInt32(TextBoxLength.Text) <= 0||
                    Convert.ToInt32(TextBoxLength2.Text) <= 0 ||
                    Convert.ToInt32(TextBoxLength3.Text) <= 0)
                {
                    throw new Exception("error");
                }
            }
            catch (Exception)
            {
                MessageBox.Show("Процесс сохранения прерван. В одном из полей недопустимые значения");
                return;
            }

            _so.ColorUp = HostColor1.Child.BackColor;
            _so.ColorDown = HostColor2.Child.BackColor;

            _so.P1 = Convert.ToInt32(TextBoxLength.Text);
            _so.P2 = Convert.ToInt32(TextBoxLength2.Text);
            _so.P3 = Convert.ToInt32(TextBoxLength3.Text);

            _so.PaintOn = CheckBoxPaintOnOff.IsChecked.Value;

            MovingAverageTypeCalculation parsedTypeCalculationAverage;
            if (TryReadEnumName(Movingbox.Text, out parsedTypeCalculationAverage) == false)
            {
                MessageBox.Show(OsLocalization.ConvertToLocString("Eng:Value cannot be read from the list. Change is not applied._Ru:Значение не читается из списка. Изменения не применены._"));
                return;
            }
            _so.TypeCalculationAverage = parsedTypeCalculationAverage;

            _so.Save();

            IsChange = true;
            Close();
        }

        /// <summary>
        /// color setting button
        /// кнопка настроить цвет
        /// </summary>
        private void ButtonColor_Click(object sender, RoutedEventArgs e)
        {
            ColorCustomDialog dialog = new ColorCustomDialog();
            dialog.Color = HostColor1.Child.BackColor;
            dialog.ShowDialog();
            HostColor1.Child.BackColor = dialog.Color;
        }

        private void ButtonColor2_Click(object sender, RoutedEventArgs e)
        {
            ColorCustomDialog dialog = new ColorCustomDialog();
            dialog.Color = HostColor2.Child.BackColor;
            dialog.ShowDialog();
            HostColor2.Child.BackColor = dialog.Color;
        }
    }
}
