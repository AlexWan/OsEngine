/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

using System;
using System.Collections.Generic;
using System.IO;
using OsEngine.Logging;

namespace OsEngine.Market.FundingLayer
{
    /// <summary>
    /// Optional robot hint for the funding exchange ("Auto", "MOEX", "Bybit", "Binance").
    /// Used when Security.NameClass is TestClass and the set metadata is unavailable (e.g. Folder mode).
    /// Необязательная подсказка робота о бирже фандинга ("Auto", "MOEX", "Bybit", "Binance").
    /// Используется, когда Security.NameClass равен TestClass, а метаданные сета недоступны (например, режим Folder).
    /// </summary>
    public interface IFundingExchangeHint
    {
        string FundingExchangeMode { get; }
    }

    /// <summary>
    /// Resolves the funding exchange for a security by NameClass, robot hint, or the active OsData set Settings.txt.
    /// Reads Settings.txt at most once per set directory per run; no network or blind cross-exchange probing.
    /// Определяет биржу фандинга по NameClass, подсказке робота или Settings.txt активного сета OsData.
    /// Читает Settings.txt не более одного раза на папку сета за прогон; без сети и слепого перебора бирж.
    /// </summary>
    public class FundingSecurityResolver
    {
        private readonly object _locker = new object();

        private readonly Dictionary<string, SetSecurityInfo> _setSecurities =
            new Dictionary<string, SetSecurityInfo>(StringComparer.OrdinalIgnoreCase);

        private string _loadedSetDirectory;

        private bool _loadAttempted;

        public event Action<string, LogMessageType> LogMessageEvent;

        /// <summary>
        /// True when the active set Settings.txt was found and contained security rows.
        /// Истина, если Settings.txt активного сета найден и содержит строки бумаг.
        /// </summary>
        public bool HasSetMetadata
        {
            get
            {
                lock (_locker)
                {
                    return _loadAttempted && _setSecurities.Count > 0;
                }
            }
        }

        #region Public methods

        /// <summary>
        /// Strips Tester and Finam suffixes so candle names map to settled funding files.
        /// Снимает суффиксы Тестера и Finam, чтобы имена свечей сопоставлялись с файлами settled funding.
        /// </summary>
        public static string NormalizeSecurityName(string securityName)
        {
            if (string.IsNullOrWhiteSpace(securityName))
            {
                return string.Empty;
            }

            string result = securityName.Trim();

            if (result.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
            {
                result = result.Substring(0, result.Length - 4);
            }

            // Finam marks MOEX perpetual futures with the internal 202409 suffix.
            if (result.EndsWith("F202409", StringComparison.Ordinal))
            {
                result = result.Substring(0, result.Length - 6);
            }

            return result;
        }

        /// <summary>
        /// Clears cached set metadata. Called on a new run.
        /// Очищает кэш метаданных сета. Вызывается при новом прогоне.
        /// </summary>
        public void Reset()
        {
            lock (_locker)
            {
                _setSecurities.Clear();
                _loadedSetDirectory = null;
                _loadAttempted = false;
            }
        }

        /// <summary>
        /// Loads Settings.txt of the active set once. Relative paths are resolved against BaseDirectory.
        /// Загружает Settings.txt активного сета один раз. Относительные пути разрешаются от BaseDirectory.
        /// </summary>
        public void EnsureSetLoaded(string activeSetDirectory)
        {
            string fullPath = null;

            if (string.IsNullOrWhiteSpace(activeSetDirectory) == false)
            {
                try
                {
                    fullPath = Path.IsPathRooted(activeSetDirectory)
                        ? Path.GetFullPath(activeSetDirectory)
                        : Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, activeSetDirectory));
                }
                catch (Exception error)
                {
                    SendLog("FundingSecurityResolver path error: " + error, LogMessageType.Error);
                    return;
                }
            }

            lock (_locker)
            {
                if (string.Equals(_loadedSetDirectory, fullPath, StringComparison.OrdinalIgnoreCase)
                    && (_loadAttempted || fullPath == null))
                {
                    return;
                }

                _loadedSetDirectory = fullPath;
                _loadAttempted = false;
                _setSecurities.Clear();

                if (fullPath == null)
                {
                    return;
                }

                string settingsPath = Path.Combine(fullPath, "Settings.txt");

                if (File.Exists(settingsPath) == false)
                {
                    _loadAttempted = true;
                    return;
                }

                try
                {
                    string[] lines = File.ReadAllLines(settingsPath);

                    // line 0 is the set base settings; security rows start at line 1
                    for (int i = 1; i < lines.Length; i++)
                    {
                        SetSecurityInfo info = ParseSetLine(lines[i]);

                        if (info == null)
                        {
                            continue;
                        }

                        // a set can contain both spot and futures under one SecName: prefer the futures record
                        if (_setSecurities.TryGetValue(info.SecName, out SetSecurityInfo existing)
                            && IsFuturesRecord(info)
                            && !IsFuturesRecord(existing))
                        {
                            _setSecurities[info.SecName] = info;
                        }
                        else if (_setSecurities.ContainsKey(info.SecName) == false)
                        {
                            _setSecurities.Add(info.SecName, info);
                        }
                    }

                    _loadAttempted = true;
                }
                catch (Exception error)
                {
                    SendLog("FundingSecurityResolver failed to read " + settingsPath + ": " + error, LogMessageType.Error);
                }
            }
        }

        /// <summary>
        /// Resolves the funding exchange: explicit robot hint, then Security.NameClass, then set Settings.txt.
        /// Определяет биржу фандинга: явная подсказка робота, затем Security.NameClass, затем Settings.txt сета.
        /// </summary>
        public FundingExchange ResolveExchange(string securityNameClass, string normalizedName, string hintMode)
        {
            return ResolveExchange(securityNameClass, normalizedName, hintMode, ServerType.None);
        }

        /// <summary>
        /// Resolves the funding exchange: explicit robot hint, security class, trading connector, then set Settings.txt.
        /// Определяет биржу фандинга: явная подсказка робота, класс бумаги, торговый коннектор, затем Settings.txt сета.
        /// </summary>
        public FundingExchange ResolveExchange(string securityNameClass, string normalizedName, string hintMode, ServerType serverType)
        {
            FundingExchange byHint = ParseHint(hintMode);

            if (byHint != FundingExchange.None)
            {
                return byHint;
            }

            FundingExchange byClass = DetectByClass(securityNameClass);

            if (byClass != FundingExchange.None)
            {
                return byClass;
            }

            FundingExchange byServer = DetectByServer(serverType, securityNameClass);

            if (byServer != FundingExchange.None)
            {
                return byServer;
            }

            if (string.IsNullOrEmpty(normalizedName))
            {
                return FundingExchange.None;
            }

            lock (_locker)
            {
                if (_setSecurities.TryGetValue(normalizedName, out SetSecurityInfo info))
                {
                    return ClassifySetSecurity(info);
                }
            }

            return FundingExchange.None;
        }

        /// <summary>
        /// Detects the exchange from a connector or OsData security class.
        /// Определяет биржу по классу бумаги коннектора или OsData.
        /// </summary>
        public static FundingExchange DetectByClass(string nameClass)
        {
            if (string.IsNullOrWhiteSpace(nameClass))
            {
                return FundingExchange.None;
            }

            if (nameClass.EndsWith("RFUD", StringComparison.Ordinal))
            {
                return FundingExchange.Moex;
            }

            if (nameClass == "LinearPerpetual" || nameClass == "LinearPerpetual_PERP")
            {
                return FundingExchange.Bybit;
            }

            if (nameClass == "USDT" || nameClass.StartsWith("FUT_USDT", StringComparison.Ordinal))
            {
                return FundingExchange.Binance;
            }

            if (IsMoexFuturesClass(nameClass))
            {
                return FundingExchange.Moex;
            }

            return FundingExchange.None;
        }

        /// <summary>
        /// Resolves the generic Futures class only for explicitly supported Russian MOEX trading connectors.
        /// Определяет общий класс Futures только для явно поддержанных российских торговых коннекторов MOEX.
        /// </summary>
        public static FundingExchange DetectByServer(ServerType serverType, string nameClass)
        {
            if (nameClass != "Futures")
            {
                return FundingExchange.None;
            }

            if (serverType == ServerType.TInvest
                || serverType == ServerType.TInvestAutoFollow
                || serverType == ServerType.Transaq
                || serverType == ServerType.QuikLua
                || serverType == ServerType.Plaza
                || serverType == ServerType.Finam
                || serverType == ServerType.FinamGrpc
                || serverType == ServerType.AstsBridge
                || serverType == ServerType.Alor
                || serverType == ServerType.MoexFixFastTwimeFutures
                || serverType == ServerType.BCS)
            {
                return FundingExchange.Moex;
            }

            return FundingExchange.None;
        }

        #endregion

        #region Private methods

        private FundingExchange ClassifySetSecurity(SetSecurityInfo info)
        {
            FundingExchange byClass = DetectByClass(info.SecClass);

            if (byClass != FundingExchange.None)
            {
                return byClass;
            }

            if (IsNonFuturesClass(info.SecClass))
            {
                return FundingExchange.None;
            }

            if (IsMoexFuturesClass(info.SecClass))
            {
                return FundingExchange.Moex;
            }

            // Fallback to the connector that downloaded the set when the class code is not standardized
            if (info.SourceName == "MoexDataServer" || info.SourceName == "Finam" || info.SourceName == "TData")
            {
                return FundingExchange.Moex;
            }

            if (info.SourceName == "BybitData")
            {
                return FundingExchange.Bybit;
            }

            if (info.SourceName == "BinanceData"
                || info.SourceName == "BinanceFutures"
                || info.SourceName == "Binance")
            {
                return FundingExchange.Binance;
            }

            return FundingExchange.None;
        }

        private bool IsFuturesRecord(SetSecurityInfo info)
        {
            return DetectByClass(info.SecClass) != FundingExchange.None
                || IsMoexFuturesClass(info.SecClass);
        }

        private static bool IsMoexFuturesClass(string secClass)
        {
            if (string.IsNullOrWhiteSpace(secClass))
            {
                return false;
            }

            // Finam MOEX futures markets
            if (secClass == "МосБиржа фьючерсы"
                || secClass == "ФОРТС Архив"
                || secClass == "РТС"
                || secClass == "RTS Board"
                || secClass == "РТС-GAZ"
                || secClass == "Товары"
                || secClass == "Сырье Архив"
                || secClass == "RTS Standard Архив")
            {
                return true;
            }

            // TData MOEX futures class codes
            if (secClass == "SPBFUT" || secClass == "FUT" || secClass.StartsWith("FUT_", StringComparison.Ordinal))
            {
                return true;
            }

            return false;
        }

        private bool IsNonFuturesClass(string secClass)
        {
            if (string.IsNullOrWhiteSpace(secClass))
            {
                return false;
            }

            if (secClass.StartsWith("SPOT_", StringComparison.Ordinal))
            {
                return true;
            }

            // MOEX stock / bond / ETF / currency boards
            if (secClass == "TQBR"
                || secClass == "TQTF"
                || secClass == "TQIF"
                || secClass == "TQCB"
                || secClass == "TQOB"
                || secClass == "CETS")
            {
                return true;
            }

            // Finam non-futures markets
            if (secClass.StartsWith("Акции", StringComparison.Ordinal)
                || secClass.StartsWith("Индексы", StringComparison.Ordinal)
                || secClass.StartsWith("Гособлигации", StringComparison.Ordinal)
                || secClass == "МосБиржа топ"
                || secClass == "МосБиржа акции"
                || secClass == "Мосбиржа иностранные акции"
                || secClass == "МосБиржа облигации"
                || secClass == "МосБиржа внесписочные облигации"
                || secClass == "МосБиржа пифы"
                || secClass == "Мосбиржа ETF"
                || secClass == "Расписки"
                || secClass == "Еврооблигации"
                || secClass == "Санкт-Петербургская биржа"
                || secClass == "Мировые валюты"
                || secClass == "МосБиржа валютный рынок"
                || secClass == "Курс рубля"
                || secClass == "ETF"
                || secClass == "Российские индексы"
                || secClass == "Отрасли экономики США"
                || secClass == "Индексы мировой экономики"
                || secClass == "Расписки Архив"
                || secClass == "ММВБ Архив"
                || secClass == "РТС Архив"
                || secClass == "РТС-BOARD Архив"
                || secClass == "Отрасли")
            {
                return true;
            }

            return false;
        }

        private FundingExchange ParseHint(string hintMode)
        {
            if (string.IsNullOrWhiteSpace(hintMode) || hintMode == "Auto")
            {
                return FundingExchange.None;
            }

            if (hintMode == "MOEX")
            {
                return FundingExchange.Moex;
            }

            if (hintMode == "Bybit")
            {
                return FundingExchange.Bybit;
            }

            if (hintMode == "Binance")
            {
                return FundingExchange.Binance;
            }

            return FundingExchange.None;
        }

        private SetSecurityInfo ParseSetLine(string line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                return null;
            }

            string[] parts = line.Split('~');

            if (parts.Length < 3 || string.IsNullOrWhiteSpace(parts[0]))
            {
                return null;
            }

            SetSecurityInfo info = new SetSecurityInfo();
            info.SecName = NormalizeSecurityName(parts[0]);
            info.SecClass = parts[2];
            info.SecExchange = parts.Length > 4 ? parts[4] : "";
            info.SourceName = ExtractSourceName(parts);

            return info;
        }

        private string ExtractSourceName(string[] parts)
        {
            if (parts.Length > 8 && string.IsNullOrWhiteSpace(parts[8]) == false)
            {
                string[] settingsParts = parts[8].Split('%');

                if (settingsParts.Length > 25 && string.IsNullOrWhiteSpace(settingsParts[25]) == false)
                {
                    return settingsParts[25];
                }

                if (settingsParts.Length > 19)
                {
                    return settingsParts[19];
                }
            }

            return "";
        }

        private void SendLog(string message, LogMessageType type)
        {
            if (LogMessageEvent != null)
            {
                LogMessageEvent(message, type);
            }
        }

        #endregion

        private class SetSecurityInfo
        {
            public string SecName;

            public string SecClass;

            public string SecExchange;

            public string SourceName;
        }
    }
}
