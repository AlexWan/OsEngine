/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/
using System;
using System.IO;

namespace OsEngine
{
    internal static class EnginePaths
    {
        // Installation paths resolve from the process base directory. CWD is mutable while dialogs are open.
        internal static string Root { get; } = AppDomain.CurrentDomain.BaseDirectory;

        // Keeper and tab settings files are shared state. CWD changes when dialogs are open.
        public static string Get(string pathUnderEngine)
        {
            if (Path.IsPathRooted(pathUnderEngine))
            {
                return pathUnderEngine;
            }

            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Engine", pathUnderEngine);
        }
    }
}
