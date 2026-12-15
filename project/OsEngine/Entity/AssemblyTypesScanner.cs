/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using OsEngine.Logging;
using OsEngine.Market;

namespace OsEngine.Entity
{
    /// <summary>
    /// Scans an assembly for types without letting one unloadable type kill the caller.
    /// </summary>
    internal static class AssemblyTypesScanner
    {
        internal static Type[] GetTypesSafe(Assembly assembly, string owner)
        {
            try
            {
                return assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                Type[] loaded = ex.Types == null
                    ? Array.Empty<Type>()
                    : ex.Types.Where(t => t != null).ToArray();
                int totalSlots = ex.Types == null ? -1 : ex.Types.Length;
                ReportFailure(owner, assembly, "ReflectionTypeLoadException", totalSlots, loaded.Length,
                    ex.LoaderExceptions, GetMissingAssemblyName(ex.InnerException));
                return loaded;
            }
            catch (Exception ex)
            {
                ReportFailure(owner, assembly, ex.GetType().Name, -1, 0,
                    null, GetMissingAssemblyName(ex));
                return Array.Empty<Type>();
            }
        }

        private static void ReportFailure(string owner, Assembly assembly, string errorName,
            int totalSlots, int loadedCount, Exception[] loaderExceptions, string missingAssembly)
        {
            string assemblyName = "unknown";
            try { assemblyName = assembly.FullName; }
            catch (Exception) { }

            List<string> loaderErrors = new List<string>();
            if (loaderExceptions != null)
            {
                for (int i = 0; i < loaderExceptions.Length; i++)
                {
                    string message = loaderExceptions[i] == null
                        ? "unknown loader error"
                        : loaderExceptions[i].Message;
                    if (!loaderErrors.Contains(message))
                    {
                        loaderErrors.Add(message);
                    }
                }
            }

            string lost = totalSlots < 0 ? "unknown" : (totalSlots - loadedCount).ToString();
            string text = $"AssemblyTypesScanner: {owner} lost {lost} type(s) scanning '{assemblyName}' ({errorName}).";
            if (!string.IsNullOrEmpty(missingAssembly))
            {
                text += $" Missing assembly: '{missingAssembly}'.";
            }
            for (int i = 0; i < loaderErrors.Count; i++)
            {
                text += $" Loader error: {loaderErrors[i]}";
            }

            LogBounded(text);
        }

        // Factories call the scanner from static constructors, so a failing log sink must never propagate back into the scan.
        private static void LogBounded(string message)
        {
            try
            {
                ServerMaster.SendNewLogMessage(message, LogMessageType.Error);
            }
            catch (Exception error)
            {
                System.Diagnostics.Debug.WriteLine("AssemblyTypesScanner log sink failed: " + error.Message);
            }

            try
            {
                Console.WriteLine(message);
            }
            catch (Exception error)
            {
                System.Diagnostics.Debug.WriteLine("AssemblyTypesScanner console failed: " + error.Message);
            }
        }

        private static string GetMissingAssemblyName(Exception error)
        {
            if (error is FileNotFoundException notFound)
            {
                return notFound.FileName;
            }
            if (error is FileLoadException loadFailed)
            {
                return loadFailed.FileName;
            }
            return string.Empty;
        }
    }
}
