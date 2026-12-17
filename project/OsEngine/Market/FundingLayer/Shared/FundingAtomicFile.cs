/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

using System;
using System.IO;
using System.Text;

namespace OsEngine.Market.FundingLayer.Shared
{
    /// <summary>
    /// Atomic JSON file I/O without any funding business logic.
    /// Атомарный ввод-вывод JSON-файлов без бизнес-логики фандинга.
    /// </summary>
    public static class FundingAtomicFile
    {
        /// <summary>
        /// Makes a security name safe to use as a file name.
        /// Приводит имя инструмента к безопасному имени файла.
        /// </summary>
        public static string SanitizeFileName(string securityName)
        {
            if (string.IsNullOrEmpty(securityName))
            {
                return "unknown";
            }

            char[] invalidChars = Path.GetInvalidFileNameChars();

            StringBuilder builder = new StringBuilder(securityName.Length);

            for (int i = 0; i < securityName.Length; i++)
            {
                char symbol = securityName[i];

                if (Array.IndexOf(invalidChars, symbol) >= 0)
                {
                    builder.Append('_');
                }
                else
                {
                    builder.Append(symbol);
                }
            }

            string result = builder.ToString().Trim();

            if (result.Length == 0 || result == "." || result == "..")
            {
                return "unknown";
            }

            return result;
        }

        /// <summary>
        /// Writes text atomically: temp file + replace. Never leaves a partially written file.
        /// Атомарная запись: временный файл + замена. Не оставляет частично записанный файл.
        /// </summary>
        public static void Write(string path, string content)
        {
            string directory = Path.GetDirectoryName(path);

            if (string.IsNullOrEmpty(directory) == false)
            {
                Directory.CreateDirectory(directory);
            }

            string tmpPath = path + ".tmp";

            File.WriteAllText(tmpPath, content);

            if (File.Exists(path))
            {
                File.Replace(tmpPath, path, null);
            }
            else
            {
                File.Move(tmpPath, path);
            }
        }

        /// <summary>
        /// Reads a file. Returns null when the file is missing.
        /// Читает файл. Возвращает null, если файла нет.
        /// </summary>
        public static string Read(string path)
        {
            if (File.Exists(path) == false)
            {
                return null;
            }

            return File.ReadAllText(path);
        }
    }
}
