/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

using OsEngine.Language;

namespace OsEngine.Market.FundingLayer
{
    /// <summary>
    /// Maps stored Windows time zone IDs to localized UI labels without changing persisted settings.
    /// Сопоставляет сохранённые ID часовых поясов Windows с локализованными подписями в UI без изменения настроек.
    /// </summary>
    public static class FundingTimeZoneHelper
    {
        public const string MskTimeZoneId = "Russian Standard Time";

        public const string UtcTimeZoneId = "UTC";

        public static string GetDisplayName(string timeZoneId)
        {
            if (timeZoneId == MskTimeZoneId)
            {
                return OsLocalization.ConvertToLocString("Eng:MSK (UTC+3)_Ru:МСК (UTC+3)_");
            }

            return UtcTimeZoneId;
        }

        public static string GetTimeZoneId(string displayName)
        {
            if (displayName == GetDisplayName(MskTimeZoneId))
            {
                return MskTimeZoneId;
            }

            return UtcTimeZoneId;
        }

        public static void FillComboBox(System.Windows.Controls.ComboBox comboBox, string selectedTimeZoneId)
        {
            if (comboBox == null)
            {
                return;
            }

            comboBox.Items.Clear();
            comboBox.Items.Add(GetDisplayName(MskTimeZoneId));
            comboBox.Items.Add(GetDisplayName(UtcTimeZoneId));
            comboBox.SelectedItem = GetDisplayName(selectedTimeZoneId);
        }

        public static bool TryGetSelectedId(System.Windows.Controls.ComboBox comboBox, out string timeZoneId)
        {
            timeZoneId = null;

            if (comboBox == null || comboBox.SelectedItem == null)
            {
                return false;
            }

            string displayName = comboBox.SelectedItem.ToString();

            if (displayName != GetDisplayName(MskTimeZoneId) && displayName != GetDisplayName(UtcTimeZoneId))
            {
                return false;
            }

            timeZoneId = GetTimeZoneId(displayName);
            return true;
        }
    }
}
