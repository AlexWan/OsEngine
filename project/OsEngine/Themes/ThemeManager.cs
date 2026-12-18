/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using OsEngine.Logging;
using OsEngine.Market;

namespace OsEngine.Themes
{
    /// <summary>
    /// менеджер цветовых тем приложения.
    /// Тема — ResourceDictionary с палитрой (Themes/Theme[id].xaml),
    /// подменяемый в Application.Resources.MergedDictionaries.
    /// Выбор хранится в Engine\Color\theme.txt
    /// </summary>
    public static class ThemeManager
    {
        #region Properties

        /// <summary>
        /// тема по умолчанию (текущая тёмно-оранжевая)
        /// </summary>
        public const string DefaultTheme = "DarkOrange";

        /// <summary>
        /// встроенные темы (скомпилированы в сборку)
        /// </summary>
        private static readonly string[] _builtInThemes = { "DarkOrange", "Midnight", "Tiffany", "Gray" };

        private static List<string> _availableThemes;

        /// <summary>
        /// все доступные темы: встроенные + пользовательские из Engine\Themes\*.xaml
        /// (порядок — порядок плиток в окне выбора: сначала встроенные)
        /// </summary>
        public static string[] AvailableThemes
        {
            get
            {
                if (_availableThemes == null)
                {
                    _availableThemes = new List<string>(_builtInThemes);

                    try
                    {
                        if (Directory.Exists(EnginePaths.Get(@"Themes")))
                        {
                            string[] files = Directory.GetFiles(EnginePaths.Get(@"Themes"), "*.xaml");

                            for (int i = 0; i < files.Length; i++)
                            {
                                string id = Path.GetFileNameWithoutExtension(files[i]);

                                if (_availableThemes.Contains(id) == false)
                                {
                                    _availableThemes.Add(id);
                                }
                            }
                        }
                    }
                    catch (Exception error)
                    {
                        ServerMaster.SendNewLogMessage(error.ToString(), LogMessageType.Error);
                    }
                }

                return _availableThemes.ToArray();
            }
        }

        /// <summary>
        /// текущая тема
        /// </summary>
        public static string CurrentTheme { get; private set; } = DefaultTheme;

        /// <summary>
        /// отображаемое имя темы (для окна выбора).
        /// Берётся из ресурса ThemeDisplayName в словаре темы,
        /// если ресурса нет — из id
        /// </summary>
        public static string GetThemeDisplayName(string themeId)
        {
            if (string.IsNullOrWhiteSpace(themeId))
            {
                return themeId;
            }

            ResourceDictionary dict = GetThemeDictionary(themeId);

            if (dict != null
                && dict.Contains("ThemeDisplayName")
                && dict["ThemeDisplayName"] is string name
                && name.Length > 0)
            {
                return name;
            }

            return themeId;
        }

        /// <summary>
        /// тема изменилась (после Apply)
        /// </summary>
        public static event Action ThemeChangedEvent;

        #endregion

        #region Apply, Load, Save

        /// <summary>
        /// применить тему. Если словарь темы не найден — откат на тему по умолчанию
        /// </summary>
        public static void Apply(string themeId)
        {
            ResourceDictionary dict = LoadDictionary(themeId);

            if (dict == null && themeId != DefaultTheme)
            {
                themeId = DefaultTheme;
                dict = LoadDictionary(DefaultTheme);
            }

            if (dict == null || Application.Current == null)
            {
                return;
            }

            IList<ResourceDictionary> merged = Application.Current.Resources.MergedDictionaries;

            for (int i = 0; i < merged.Count; i++)
            {
                if (merged[i].Source != null
                    && merged[i].Source.OriginalString.Contains("/Themes/Theme"))
                {
                    merged[i] = dict;
                    CurrentTheme = themeId;

                    if (ThemeChangedEvent != null)
                    {
                        ThemeChangedEvent();
                    }

                    return;
                }
            }

            merged.Add(dict);
            CurrentTheme = themeId;

            if (ThemeChangedEvent != null)
            {
                ThemeChangedEvent();
            }
        }

        /// <summary>
        /// прочитать выбранную тему из Engine\Color\theme.txt
        /// </summary>
        public static string Load()
        {
            try
            {
                if (File.Exists(EnginePaths.Get(@"Color\theme.txt")))
                {
                    string theme = File.ReadAllText(EnginePaths.Get(@"Color\theme.txt")).Trim();

                    if (Array.IndexOf(AvailableThemes, theme) >= 0)
                    {
                        return theme;
                    }
                }
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }

            return DefaultTheme;
        }

        /// <summary>
        /// сохранить текущую тему в Engine\Color\theme.txt
        /// </summary>
        public static void Save()
        {
            try
            {
                if (!Directory.Exists(EnginePaths.Get(@"Color")))
                {
                    Directory.CreateDirectory(EnginePaths.Get(@"Color"));
                }

                File.WriteAllText(EnginePaths.Get(@"Color\theme.txt"), CurrentTheme);
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        #endregion

        #region Palette access

        /// <summary>
        /// цвет из ресурсов текущей темы по ключу
        /// (для обращения из code-behind вместо зашитых констант)
        /// </summary>
        public static System.Windows.Media.Color GetColor(string key)
        {
            if (Application.Current != null)
            {
                object res = Application.Current.TryFindResource(key);

                if (res is System.Windows.Media.SolidColorBrush brush)
                {
                    return brush.Color;
                }

                if (res is System.Windows.Media.Color color)
                {
                    return color;
                }
            }

            // ключ отсутствует: непрозрачный fallback из темы по умолчанию
            return GetFallbackColor(key);
        }

        /// <summary>
        /// непрозрачный цвет-заглушка по ключу из темы по умолчанию
        /// (если ключа там тоже нет — нейтральный непрозрачный чёрный)
        /// </summary>
        private static System.Windows.Media.Color GetFallbackColor(string key)
        {
            try
            {
                ResourceDictionary def = GetThemeDictionary(DefaultTheme);

                if (def != null)
                {
                    object res = def.Contains(key) ? def[key] : null;

                    if (res is System.Windows.Media.SolidColorBrush brush)
                    {
                        return ToOpaque(brush.Color);
                    }

                    if (res is System.Windows.Media.Color color)
                    {
                        return ToOpaque(color);
                    }

                    if (res is System.Windows.Media.GradientBrush gradient
                        && gradient.GradientStops.Count > 0)
                    {
                        return ToOpaque(gradient.GradientStops[0].Color);
                    }
                }
            }
            catch (Exception error)
            {
                SafeLog(error.ToString());
            }

            return System.Windows.Media.Color.FromArgb(255, 0, 0, 0);
        }

        /// <summary>
        /// гарантировать непрозрачность цвета (A == 255)
        /// </summary>
        private static System.Windows.Media.Color ToOpaque(System.Windows.Media.Color color)
        {
            if (color.A != 255)
            {
                color.A = 255;
            }

            return color;
        }

        /// <summary>
        /// кисть из ресурсов текущей темы по ключу
        /// </summary>
        public static System.Windows.Media.SolidColorBrush GetBrush(string key)
        {
            if (Application.Current != null)
            {
                object res = Application.Current.TryFindResource(key);

                if (res is System.Windows.Media.SolidColorBrush brush)
                {
                    return brush;
                }

                if (res is System.Windows.Media.Color color)
                {
                    return new System.Windows.Media.SolidColorBrush(color);
                }

                // градиентные кисти палитры — берём первый стоп как сплошной цвет
                if (res is System.Windows.Media.GradientBrush gradient
                    && gradient.GradientStops.Count > 0)
                {
                    return new System.Windows.Media.SolidColorBrush(gradient.GradientStops[0].Color);
                }
            }

            // ключ отсутствует: непрозрачная кисть-заглушка из темы по умолчанию, а не null
            return new System.Windows.Media.SolidColorBrush(GetFallbackColor(key));
        }

        /// <summary>
        /// цвет темы для WinForms-контролов (System.Drawing.Color)
        /// </summary>
        public static System.Drawing.Color GetColorWinForms(string key)
        {
            System.Windows.Media.Color c = GetColor(key);

            // WinForms не принимает прозрачные цвета (GridColor/ForeColor и т.п.):
            // сохраняем оттенок (RGB), но выставляем непрозрачность (A = 255)
            if (c.A != 255)
            {
                c = ToOpaque(c);
            }

            return System.Drawing.Color.FromArgb(c.A, c.R, c.G, c.B);
        }

        /// <summary>
        /// строка из ресурсов текущей темы по ключу
        /// </summary>
        public static string GetString(string key)
        {
            if (Application.Current == null)
            {
                return "";
            }

            object res = Application.Current.TryFindResource(key);

            if (res is string str)
            {
                return str;
            }

            return "";
        }

        /// <summary>
        /// число из ресурсов текущей темы по ключу (0 если не найдено)
        /// </summary>
        public static double GetDouble(string key)
        {
            if (Application.Current == null)
            {
                return 0;
            }

            object res = Application.Current.TryFindResource(key);

            if (res is double number)
            {
                return number;
            }

            return 0;
        }

        /// <summary>
        /// имя шрифта чарта из текущей темы
        /// </summary>
        public static string GetChartFontFamily()
        {
            string family = GetString("ChartFontFamily");

            if (string.IsNullOrEmpty(family))
            {
                family = "Microsoft Sans Serif";
            }

            return family;
        }

        /// <summary>
        /// шрифт осей чарта из текущей темы.
        /// Размер = базовый (8) × ключ ChartAxisFontSize, округлённый до 2 знаков
        /// </summary>
        public static System.Drawing.Font GetChartAxisFont()
        {
            double scale = GetDouble("ChartAxisFontSize");

            if (scale <= 0)
            {
                scale = 1;
            }

            double size = Math.Round(8 * scale, 2);

            return new System.Drawing.Font(GetChartFontFamily(), (float)size);
        }

        /// <summary>
        /// шрифт подписей значений на чарте из текущей темы.
        /// Размер = базовый (7) × ключ ChartLabelFontSize, округлённый до 2 знаков
        /// </summary>
        public static System.Drawing.Font GetChartLabelFont()
        {
            double scale = GetDouble("ChartLabelFontSize");

            if (scale <= 0)
            {
                scale = 1;
            }

            double size = Math.Round(7 * scale, 2);

            return new System.Drawing.Font(GetChartFontFamily(), (float)size);
        }

        /// <summary>
        /// тень свечей на чарте (0 — выключена)
        /// Отключена глобально: тень Column-серий ведёт к AccessViolation
        /// в ChartGraphics.FillRectangleShadowAbs при перерисовке.
        /// </summary>
        public static int GetChartCandleShadow()
        {
            return 0;
        }

        /// <summary>
        /// тень линий индикаторов на чарте (0 — выключена)
        /// Отключена глобально по той же причине, что и тень серий.
        /// </summary>
        public static int GetChartIndicatorShadow()
        {
            return 0;
        }

        /// <summary>
        /// тень прочих серий на чартах (0 — выключена)
        /// Отключена глобально: тень Column-серий ведёт к AccessViolation
        /// в ChartGraphics.FillRectangleShadowAbs при перерисовке.
        /// </summary>
        public static int GetChartSeriesShadow()
        {
            return 0;
        }

        /// <summary>
        /// словарь конкретной темы (без применения к приложению, для превью)
        /// </summary>
        public static ResourceDictionary GetThemeDictionary(string themeId)
        {
            // Null and whitespace ids must not reach the raw-key cache dictionary
            if (string.IsNullOrWhiteSpace(themeId))
            {
                return LoadDictionary(DefaultTheme);
            }

            lock (_themeDictsLocker)
            {
                ResourceDictionary dict;

                if (!_themeDicts.TryGetValue(themeId, out dict))
                {
                    dict = LoadDictionary(themeId);

                    if (dict == null)
                    {
                        dict = LoadDictionary(DefaultTheme);
                    }

                    _themeDicts[themeId] = dict;
                }

                return dict;
            }
        }

        /// <summary>
        /// кисть из палитры конкретной темы по ключу
        /// </summary>
        public static System.Windows.Media.SolidColorBrush GetBrush(string themeId, string key)
        {
            ResourceDictionary dict = GetThemeDictionary(themeId);

            if (dict != null && dict.Contains(key))
            {
                object res = dict[key];

                if (res is System.Windows.Media.SolidColorBrush brush)
                {
                    return brush;
                }

                if (res is System.Windows.Media.Color color)
                {
                    return new System.Windows.Media.SolidColorBrush(color);
                }

                // градиентные кисти палитры — берём первый стоп как сплошной цвет
                if (res is System.Windows.Media.GradientBrush gradient
                    && gradient.GradientStops.Count > 0)
                {
                    return new System.Windows.Media.SolidColorBrush(gradient.GradientStops[0].Color);
                }
            }

            return null;
        }

        /// <summary>
        /// цвет из палитры конкретной темы по ключу
        /// </summary>
        public static System.Windows.Media.Color GetColor(string themeId, string key)
        {
            System.Windows.Media.SolidColorBrush brush = GetBrush(themeId, key);

            if (brush != null)
            {
                return brush.Color;
            }

            return System.Windows.Media.Colors.Transparent;
        }

        private static readonly object _themeDictsLocker = new object();

        private static readonly Dictionary<string, ResourceDictionary> _themeDicts
            = new Dictionary<string, ResourceDictionary>();

        #endregion

        #region Internal

        private static ResourceDictionary LoadDictionary(string themeId)
        {
            // A hostile id must not resolve outside Engine\Themes through path traversal
            themeId = Path.GetFileName(themeId);

            // сначала — встроенная тема из сборки
            try
            {
                return new ResourceDictionary
                {
                    Source = new Uri("/OsEngine;component/Themes/Theme" + themeId + ".xaml", UriKind.Relative)
                };
            }
            catch
            {
                // встроенной темы нет — ищем пользовательскую в Engine\Themes
            }

            try
            {
                string path = Path.Combine(EnginePaths.Get(@"Themes"), themeId + ".xaml");

                if (File.Exists(path))
                {
                    using (FileStream stream = new FileStream(path, FileMode.Open))
                    {
                        ResourceDictionary dict =
                            (ResourceDictionary)System.Windows.Markup.XamlReader.Load(stream);

                        ValidateTheme(dict, themeId);
                        return dict;
                    }
                }
            }
            catch (Exception error)
            {
                ServerMaster.SendNewLogMessage(error.ToString(), LogMessageType.Error);
                return null;
            }

            return null;
        }

        /// <summary>
        /// проверить, что в теме есть все ключи из темы по умолчанию.
        /// Недостающие — в лог
        /// </summary>
        private static void ValidateTheme(ResourceDictionary dict, string themeId)
        {
            try
            {
                ResourceDictionary reference = GetThemeDictionary(DefaultTheme);

                if (reference == null)
                {
                    return;
                }

                List<object> missingKeys = new List<object>();
                List<string> missingNames = new List<string>();

                foreach (object key in reference.Keys)
                {
                    if (dict.Contains(key) == false)
                    {
                        missingKeys.Add(key);
                        missingNames.Add(key.ToString());
                    }
                }

                if (missingKeys.Count > 0)
                {
                    SafeLog("Theme " + themeId + ": missing keys filled from " + DefaultTheme + ": "
                        + string.Join(", ", missingNames));

                    for (int i = 0; i < missingKeys.Count; i++)
                    {
                        object value = reference[missingKeys[i]];

                        // Freezable (кисти) нельзя переиспользовать в двух словарях;
                        // клонируем и замораживаем, чтобы не было "already has a parent"
                        System.Windows.Freezable freezable = value as System.Windows.Freezable;

                        if (freezable != null)
                        {
                            System.Windows.Freezable clone = freezable.Clone();

                            if (clone.CanFreeze)
                            {
                                clone.Freeze();
                            }

                            value = clone;
                        }

                        dict[missingKeys[i]] = value;
                    }
                }
            }
            catch (Exception error)
            {
                SafeLog(error.ToString());
            }
        }

        /// <summary>
        /// логирование, не роняющее вызывающий код, если логгер недоступен
        /// </summary>
        private static void SafeLog(string message)
        {
            try
            {
                ServerMaster.SendNewLogMessage(message, LogMessageType.Error);
            }
            catch
            {
                // ignore: логгер не должен приводить к вторичному крашу
            }
        }

        #endregion
    }
}
