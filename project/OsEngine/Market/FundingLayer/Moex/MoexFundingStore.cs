/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using OsEngine.Logging;
using OsEngine.Market.FundingLayer.Shared;

namespace OsEngine.Market.FundingLayer.Moex
{
    /// <summary>
    /// Read/write and shared per-exchange cache of MOEX funding files (Wiki/Funding/MoexDataServer).
    /// Cache is keyed by full file path so Tester accrual, robots, UI and MCP see the same data (like WikiDividendsApi).
    /// Чтение/запись и общий кэш на биржу файлов фандинга MOEX (Wiki/Funding/MoexDataServer).
    /// Ключ кэша — полный путь файла, чтобы акруэл Тестера, роботы, UI и MCP видели одни и те же данные.
    /// </summary>
    public class MoexFundingStore
    {
        private readonly string _directory;

        private static readonly Dictionary<string, MoexFundingFile> _cache =
            new Dictionary<string, MoexFundingFile>(StringComparer.OrdinalIgnoreCase);

        private static readonly object _cacheLocker = new object();

        public event Action<string, LogMessageType> LogMessageEvent;

        #region Constructors

        public MoexFundingStore(string fundingRootDirectory)
        {
            _directory = Path.Combine(fundingRootDirectory, "MoexDataServer");
        }

        #endregion

        #region Public methods

        public string DirectoryPath
        {
            get { return _directory; }
        }

        public bool Exists(string securityName)
        {
            return File.Exists(GetFilePath(securityName));
        }

        public string GetFilePath(string securityName)
        {
            string safeName = FundingAtomicFile.SanitizeFileName(securityName);
            return Path.Combine(_directory, safeName + ".json");
        }

        /// <summary>
        /// Names of securities that already have a funding file.
        /// Имена инструментов, у которых уже есть файл фандинга.
        /// </summary>
        public List<string> GetSecurityNames()
        {
            List<string> result = new List<string>();

            if (Directory.Exists(_directory) == false)
            {
                return result;
            }

            string[] files = Directory.GetFiles(_directory, "*.json");

            for (int i = 0; i < files.Length; i++)
            {
                result.Add(Path.GetFileNameWithoutExtension(files[i]));
            }

            result.Sort();
            return result;
        }

        /// <summary>
        /// Loads a funding file for the security. Returns null when the file is missing or corrupt.
        /// Загружает файл фандинга инструмента. Возвращает null, если файла нет или он повреждён.
        /// </summary>
        public MoexFundingFile Load(string securityName)
        {
            string path = GetFilePath(securityName);
            string cacheKey = Path.GetFullPath(path);

            lock (_cacheLocker)
            {
                MoexFundingFile cached;

                if (_cache.TryGetValue(cacheKey, out cached))
                {
                    return cached;
                }
            }

            string json = FundingAtomicFile.Read(path);

            if (json == null)
            {
                return null;
            }

            try
            {
                MoexFundingFile file = JsonConvert.DeserializeObject<MoexFundingFile>(json);

                if (file == null)
                {
                    SendLog("Funding file is empty after deserialization: " + path, LogMessageType.Error);
                    return null;
                }

                // Backfill FundingRate for files saved before it was stored explicitly
                BackfillFundingRates(file);

                lock (_cacheLocker)
                {
                    _cache[cacheKey] = file;
                }

                return file;
            }
            catch (Exception error)
            {
                SendLog("Failed to load funding file " + path + ": " + error, LogMessageType.Error);
                return null;
            }
        }

        /// <summary>
        /// Saves a funding file atomically and updates the shared exchange cache.
        /// Атомарно сохраняет файл фандинга и обновляет общий кэш биржи.
        /// </summary>
        public void Save(MoexFundingFile file)
        {
            if (file == null || string.IsNullOrEmpty(file.SecurityName))
            {
                SendLog("Cannot save funding file: file or security name is empty", LogMessageType.Error);
                return;
            }

            BackfillFundingRates(file);

            string path = GetFilePath(file.SecurityName);
            string json = JsonConvert.SerializeObject(file, Formatting.Indented);

            FundingAtomicFile.Write(path, json);

            lock (_cacheLocker)
            {
                _cache[Path.GetFullPath(path)] = file;
            }
        }

        /// <summary>
        /// Clears the shared cache of this exchange only (after a download only this exchange is reset).
        /// Очищает общий кэш только этой биржи (после скачивания сбрасывается только кэш этой биржи).
        /// </summary>
        public void ClearCache()
        {
            lock (_cacheLocker)
            {
                _cache.Clear();
            }
        }

        #endregion

        #region Private helpers

        /// <summary>
        /// Derives FundingRate from SwapRate and SettlePrice when it is missing, so cached and stored files stay consistent.
        /// Дозаполняет FundingRate из SwapRate и SettlePrice, когда он отсутствует, чтобы кэш и файлы были согласованы.
        /// </summary>
        private static void BackfillFundingRates(MoexFundingFile file)
        {
            if (file == null || file.Events == null)
            {
                return;
            }

            for (int i = 0; i < file.Events.Count; i++)
            {
                MoexFundingEvent fundingEvent = file.Events[i];

                if (fundingEvent != null
                    && fundingEvent.FundingRate == null
                    && fundingEvent.SettlePrice != null
                    && fundingEvent.SettlePrice.Value > 0)
                {
                    fundingEvent.FundingRate = fundingEvent.SwapRate / fundingEvent.SettlePrice.Value;
                }
            }
        }

        #endregion

        #region Logging

        private void SendLog(string message, LogMessageType type)
        {
            if (LogMessageEvent != null)
            {
                LogMessageEvent(message, type);
            }
        }

        #endregion
    }
}
