/*
 * Your rights to use code governed by this license http://o-s-a.net/doc/license_simple_engine.pdf
 *Ваши права на использования кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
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
    /// Interaction logic  for AlligatorUi.xaml
    /// Логика взаимодействия для AlligatorUi.xaml
    /// </summary>
    public partial class AlligatorUi
    {
        /// <summary>
        /// indicator
        /// индикатор
        /// </summary>
        private Alligator _alligator;

        /// <summary>
        /// whether indicator settings have been changed
        /// изменились ли настройки индикатора
        /// </summary>
        public bool IsChange;

        /// <summary>
        /// constructor
        /// конструктор
        /// </summary>
        /// <param name="alligator">configuration indicator/индикатор который будем настраивать</param>
        public AlligatorUi(Alligator alligator)
        {
            InitializeComponent();
            OsEngine.Layout.StickyBorders.Listen(this);
            OsEngine.Layout.StartupLocation.Start_MouseInCentre(this);
            _alligator = alligator;

            TextBoxLengthBase.Text = _alligator.LengthBase.ToString();
            TextBoxShiftBase.Text = _alligator.ShiftBase.ToString();
            HostColorBase.Child = new TextBox();
            HostColorBase.Child.BackColor = _alligator.ColorBase;


            TextBoxLengthUp.Text = _alligator.LengthUp.ToString();
            TextBoxShiftUp.Text = _alligator.ShiftUp.ToString();
            HostColorUp.Child = new TextBox();
            HostColorUp.Child.BackColor = _alligator.ColorUp;

            TextBoxLengthDown.Text = _alligator.LengthDown.ToString();
            TextBoxShiftDown.Text = _alligator.ShiftDown.ToString();
            HostColorDown.Child = new TextBox();
            HostColorDown.Child.BackColor = _alligator.ColorDown;


            CheckBoxPaintOnOff.IsChecked = _alligator.PaintOn;

            ComboBoxMovingType.Items.Add(MovingAverageTypeCalculation.Exponential);
            ComboBoxMovingType.Items.Add(MovingAverageTypeCalculation.Simple);
            ComboBoxMovingType.Items.Add(MovingAverageTypeCalculation.Smoofed);
            ComboBoxMovingType.Items.Add(MovingAverageTypeCalculation.Weighted);
            ComboBoxMovingType.Items.Add(MovingAverageTypeCalculation.Adaptive);
            ComboBoxMovingType.Items.Add(MovingAverageTypeCalculation.VolumeWeighted);
            ComboBoxMovingType.Items.Add(MovingAverageTypeCalculation.Radchenko);


            ComboBoxMovingType.SelectedItem = _alligator.TypeCalculationAverage;

            ButtonColorUp.Content = OsLocalization.Charts.LabelButtonIndicatorColor;
            ButtonColorBase.Content = OsLocalization.Charts.LabelButtonIndicatorColor;
            ButtonColorDown.Content = OsLocalization.Charts.LabelButtonIndicatorColor;
            CheckBoxPaintOnOff.Content = OsLocalization.Charts.LabelPaintIntdicatorIsVisible;
            ButtonAccept.Content = OsLocalization.Charts.LabelButtonIndicatorAccept;
            LabelIndicatorPeriod1.Content = OsLocalization.Charts.LabelIndicatorPeriod;
            LabelIndicatorPeriod2.Content = OsLocalization.Charts.LabelIndicatorPeriod;
            LabelIndicatorPeriod3.Content = OsLocalization.Charts.LabelIndicatorPeriod;
            LabelIndicatorMethod.Content = OsLocalization.Charts.LabelIndicatorMethod;
            LabelIndicatorAlligator1.Content = OsLocalization.Charts.LabelIndicatorAlligator1;
            LabelIndicatorAlligator2.Content = OsLocalization.Charts.LabelIndicatorAlligator2;
            LabelIndicatorAlligator3.Content = OsLocalization.Charts.LabelIndicatorAlligator3;
            LabelIndicatorShift1.Content = OsLocalization.Charts.LabelIndicatorShift;
            LabelIndicatorShift2.Content = OsLocalization.Charts.LabelIndicatorShift;
            LabelIndicatorShift3.Content = OsLocalization.Charts.LabelIndicatorShift;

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
                if (Convert.ToInt32(TextBoxLengthBase.Text) <= 0 ||
                    Convert.ToInt32(TextBoxLengthDown.Text) <= 0 ||
                    Convert.ToInt32(TextBoxLengthUp.Text) <= 0 ||
                    Convert.ToInt32(TextBoxShiftBase.Text) <= 0 ||
                    Convert.ToInt32(TextBoxShiftDown.Text) <= 0 ||
                    Convert.ToInt32(TextBoxShiftUp.Text) <= 0)
                {
                    throw new Exception("error");
                }
            }
            catch (Exception)
            {
                MessageBox.Show("Процесс сохранения прерван. В одном из полей недопустимые значения");
                return;
            }



            _alligator.LengthBase = Convert.ToInt32(TextBoxLengthBase.Text);
            _alligator.ShiftBase = Convert.ToInt32(TextBoxShiftBase.Text);
            _alligator.ColorBase = HostColorBase.Child.BackColor;

            _alligator.LengthUp = Convert.ToInt32(TextBoxLengthUp.Text);
            _alligator.ShiftUp = Convert.ToInt32(TextBoxShiftUp.Text);
            _alligator.ColorUp = HostColorUp.Child.BackColor;

            _alligator.LengthDown = Convert.ToInt32(TextBoxLengthDown.Text);
            _alligator.ShiftDown = Convert.ToInt32(TextBoxShiftDown.Text);
            _alligator.ColorDown = HostColorDown.Child.BackColor;

            if (CheckBoxPaintOnOff.IsChecked.HasValue)
            {
                _alligator.PaintOn = CheckBoxPaintOnOff.IsChecked.Value;
            }
            

            MovingAverageTypeCalculation type;

            if (TryReadEnumName(ComboBoxMovingType.Text, out type) == false)
            {
                MessageBox.Show(OsLocalization.ConvertToLocString("Eng:Value cannot be read from the list. Change is not applied._Ru:Значение не читается из списка. Изменения не применены._"));
                return;
            }
            _alligator.TypeCalculationAverage = type;

            _alligator.Save();

            IsChange = true;
            Close();
        }

        /// <summary>
        /// top line color button
        /// кнопка цвет верхней линии
        /// </summary>
        private void ButtonColorUp_Click(object sender, RoutedEventArgs e) 
        {
            ColorCustomDialog dialog = new ColorCustomDialog();
            dialog.Color = HostColorUp.Child.BackColor;
            dialog.ShowDialog();
            HostColorUp.Child.BackColor = dialog.Color;
        }

        /// <summary>
        /// bottom line color button
        /// кнопка цвет нижней линии
        /// </summary>
        private void ButtonColorDown_Click(object sender, RoutedEventArgs e)
        {
            ColorCustomDialog dialog = new ColorCustomDialog();
            dialog.Color = HostColorDown.Child.BackColor;
            dialog.ShowDialog();
            HostColorDown.Child.BackColor = dialog.Color;
        }

        /// <summary>
        /// centerline color button
        /// кнопка цвет центральной линии
        /// </summary>
        private void ButtonColorBase_Click(object sender, RoutedEventArgs e)
        {
            ColorCustomDialog dialog = new ColorCustomDialog();
            dialog.Color = HostColorBase.Child.BackColor;
            dialog.ShowDialog();
            HostColorBase.Child.BackColor = dialog.Color;
        }
    }
}
