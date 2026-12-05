/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using OsEngine.Language;
using System;
using System.Windows;

namespace OsEngine.OsData
{
    /// <summary>
    /// Editor of the own date window of one security row of a data set.
    /// </summary>
    public partial class SecurityTimeWindowUi
    {
        private OsDataSet _set;

        private SecurityToLoad _security;

        public SecurityTimeWindowUi(OsDataSet set, SecurityToLoad security)
        {
            InitializeComponent();
            OsEngine.Layout.StickyBorders.Listen(this);
            OsEngine.Layout.StartupLocation.Start_MouseInCentre(this);

            _set = set;
            _security = security;

            DatePickerFrom.SelectedDate = _security.SettingsToLoadSecurities.TimeStart;
            DatePickerTo.SelectedDate = _security.SettingsToLoadSecurities.TimeEnd;

            Title = OsLocalization.Data.Label105 + " - " + _security.SecName;
            LabelStart.Content = OsLocalization.Data.Label18;
            LabelEnd.Content = OsLocalization.Data.Label19;
            LabelLoadedRange.Content = GetLoadedDataRangeText();
            ButtonApplyToSecurity.Content = OsLocalization.Data.Label106;
            ButtonFollowSet.Content = OsLocalization.Data.Label107;
            ButtonCancel.Content = OsLocalization.Entity.ButtonCancel1;

            ButtonApplyToSecurity.Click += ButtonApplyToSecurity_Click;
            ButtonFollowSet.Click += ButtonFollowSet_Click;
            ButtonCancel.Click += ButtonCancel_Click;
        }

        private string GetLoadedDataRangeText()
        {
            DateTime from = DateTime.MaxValue;
            DateTime to = DateTime.MinValue;

            for (int i = 0; i < _security.SecLoaders.Count; i++)
            {
                SecurityTfLoader loader = _security.SecLoaders[i];

                if (loader.TimeStartInReal != DateTime.MinValue)
                {
                    if (loader.TimeStartInReal.Date < from)
                    {
                        from = loader.TimeStartInReal.Date;
                    }
                    if (loader.TimeEndInReal.Date > to)
                    {
                        to = loader.TimeEndInReal.Date;
                    }
                }
            }

            if (from == DateTime.MaxValue)
            {
                return OsLocalization.Data.Label108 + " -";
            }

            return OsLocalization.Data.Label108 + " " + from.ToString(OsLocalization.ShortDateFormatString)
                + " - " + to.ToString(OsLocalization.ShortDateFormatString);
        }

        private void ButtonApplyToSecurity_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (DatePickerFrom.SelectedDate == null || DatePickerTo.SelectedDate == null)
                {
                    MessageBox.Show(OsLocalization.Data.Label110);
                    return;
                }

                if (DatePickerFrom.SelectedDate.Value > DatePickerTo.SelectedDate.Value)
                {
                    MessageBox.Show(OsLocalization.Data.Label109);
                    return;
                }

                _security.SetOwnTimeWindow(DatePickerFrom.SelectedDate.Value, DatePickerTo.SelectedDate.Value);
                _set.Save();
                Close();
            }
            catch (Exception error)
            {
                MessageBox.Show(error.ToString());
            }
        }

        private void ButtonFollowSet_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                _security.FollowSetTimeWindow(_set.BaseSettings.TimeStart, _set.BaseSettings.TimeEnd);
                _set.Save();
                Close();
            }
            catch (Exception error)
            {
                MessageBox.Show(error.ToString());
            }
        }

        private void ButtonCancel_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
