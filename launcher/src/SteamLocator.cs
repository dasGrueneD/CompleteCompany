// Spielordner finden: Steam trägt seinen Ordner in die Registry ein, dort liegt steamapps\libraryfolders.vdf
// mit allen Steam-Bibliotheken (auch auf anderen Laufwerken). In der Bibliothek, die appmanifest_1966720.acf
// enthält, liegt Lethal Company unter steamapps\common\<installdir>.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace LethalFlowLauncher
{
    public static class SteamLocator
    {
        public const string AppId = "1966720";
        public const string GameExe = "Lethal Company.exe";

        public static string SteamDir()
        {
            string p = ReadReg(Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath")
                       ?? ReadReg(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath")
                       ?? ReadReg(Registry.LocalMachine, @"SOFTWARE\Valve\Steam", "InstallPath");
            if (p == null) return null;
            p = p.Replace('/', '\\');
            return Directory.Exists(p) ? p : null;
        }

        public static string SteamExe()
        {
            string exe = ReadReg(Registry.CurrentUser, @"Software\Valve\Steam", "SteamExe");
            if (exe != null && File.Exists(exe.Replace('/', '\\'))) return exe.Replace('/', '\\');
            string dir = SteamDir();
            if (dir == null) return null;
            exe = Path.Combine(dir, "steam.exe");
            return File.Exists(exe) ? exe : null;
        }

        /// <summary>Sucht Lethal Company in allen Steam-Bibliotheken. null, wenn nicht gefunden.</summary>
        public static string FindGame()
        {
            string steam = SteamDir();
            if (steam == null) { Log.Warn("Steam-Ordner nicht in der Registry gefunden."); return null; }
            foreach (string lib in Libraries(steam))
            {
                string acf = Path.Combine(lib, "steamapps", "appmanifest_" + AppId + ".acf");
                string installDir = "Lethal Company";
                if (File.Exists(acf))
                {
                    var m = Regex.Match(File.ReadAllText(acf), "\"installdir\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase);
                    if (m.Success) installDir = m.Groups[1].Value;
                }
                string game = Path.Combine(lib, "steamapps", "common", installDir);
                if (IsGameDir(game)) { Log.Info("Spielordner gefunden: " + game); return game; }
            }
            Log.Warn("Lethal Company in keiner Steam-Bibliothek gefunden.");
            return null;
        }

        public static bool IsGameDir(string dir) =>
            !string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, GameExe)) && Directory.Exists(Path.Combine(dir, "Lethal Company_Data"));

        private static IEnumerable<string> Libraries(string steam)
        {
            var result = new List<string> { steam };
            string vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
            if (File.Exists(vdf))
            {
                foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase))
                    result.Add(m.Groups[1].Value.Replace("\\\\", "\\"));
            }
            return result.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase);
        }

        private static string ReadReg(RegistryKey hive, string key, string name)
        {
            try
            {
                using (var k = hive.OpenSubKey(key))
                    return k?.GetValue(name) as string;
            }
            catch { return null; }
        }
    }
}
