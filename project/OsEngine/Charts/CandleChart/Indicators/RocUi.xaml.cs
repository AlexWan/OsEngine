/*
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
    /// Interaction logic  for ROCUi.xaml
    /// Логика взаимодействия для ROCUi.xaml
    /// </summary>
    public partial class RocUi
    {
        /// <summary>
        /// indicator
        /// индикатор
        /// </summary>
        private Roc _roc;

        /// <summary>
        /// whether indicator settings have been changed
        /// изменялись ли настройки индикатора
        /// </summary>
        public bool IsChange;

        /// <summary>
        /// constructor
        /// конструктор
        /// </summary>
        /// <param name="roc">configuration indicator/индикатор для настроек</param>
        public RocUi(Roc roc)
        {
            InitializeComponent();
            OsEngine.Layout.StickyBorders.Listen(this);
            OsEngine.Layout.StartupLocation.Start_MouseInCentre(this);
            _roc = roc;

            TextBoxLength.Text = _roc.Period.ToString();

            HostColorBase.Child = new TextBox();
            HostColorBase.Child.BackColor = _roc.ColorBase;
            CheckBoxPaintOnOff.IsChecked = _roc.PaintOn;
            CandleBox.Items.Add(PriceTypePoints.Close);
            CandleBox.Items.Add(PriceTypePoints.Open);
            CandleBox.Items.Add(PriceTypePoints.High);
            CandleBox.Items.Add(PriceTypePoints.Low);
            CandleBox.SelectedItem = _roc.TypePoint;

            ButtonColor.Content = OsLocalization.Charts.LabelButtonIndicatorColor;
            CheckBoxPaintOnOff.Content = OsLocalization.Charts.LabelPaintIntdicatorIsVisible;
            ButtonAccept.Content = OsLocalization.Charts.LabelButtonIndicatorAccept;
            LabelIndicatorPeriod.Content = OsLocalization.Charts.LabelIndicatorPeriod;
            LabelIndicatorCandleType.Content = OsLocalization.Charts.LabelIndicatorCandleType;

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
                if (Convert.ToInt32(TextBoxLength.Text) <= 0)
                {
                    throw new Exception("error");
                }
            }
            catch (Exception)
            {
                MessageBox.Show("Процесс сохранения прерван. В одном из полей недопустимые значения");
                return;
            }

            _roc.ColorBase = HostColorBase.Child.BackColor;
            _roc.Period = Convert.ToInt32(TextBoxLength.Text);
            _roc.PaintOn = CheckBoxPaintOnOff.IsChecked.Value;
            PriceTypePoints parsedTypePoint;
            if (TryReadEnumName(CandleBox.Text, out parsedTypePoint) == false)
            {
                MessageBox.Show(OsLocalization.ConvertToLocString("Eng:Value cannot be read from the list. Change is not applied._Ru:Значение не читается из списка. Изменения не применены._"));
                return;
            }
            _roc.TypePoint = parsedTypePoint;


            _roc.Save();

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
            dialog.Color = HostColorBase.Child.BackColor;
            dialog.ShowDialog();
            HostColorBase.Child.BackColor = dialog.Color;
        }
    }
}