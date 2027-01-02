// Alles, was den Spielordner und den Spielstart betrifft.
// Im Spielordner liegen nur die BepInEx-Startdateien (winhttp.dll, doorstop_config.ini) mit "enabled = false".
// Über Steam gestartet läuft das Spiel deshalb ohne Mods. Der Launcher startet es über Steam mit
// "--doorstop-enabled true --doorstop-target-assembly <AppData>\LethalFlow\BepInEx\core\BepInEx.Preloader.dll",
// dann lädt BepInEx samt Mods aus dem eigenen Mod-Ordner.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace LethalFlowLauncher
{
    public static class GameFiles
    {
        public static string BackupDir => Path.Combine(Paths.Root, "backup-spielordner");

        /// <summary>
        /// Fremde Dateien im Spielordner (z. B. winhttp.dll von einer Hand-Installation oder einem Mod-Manager)
        /// einmalig sichern, bevor sie überschrieben werden. "Mods entfernen" stellt sie später wieder her.
        /// </summary>
        public static void BackupForeign(string gameDir, IEnumerable<string> rels)
        {
            var inst = Updater.LoadInstalled();
            var ours = new HashSet<string>(inst.packages.Values.Where(p => p.target == "game").SelectMany(p => p.files), StringComparer.OrdinalIgnoreCase);
            foreach (var rel in rels)
            {
                string src = Paths.Combine(gameDir, rel);
                string bak = Paths.Combine(BackupDir, rel);
                if (!File.Exists(src) || ours.Contains(rel) || File.Exists(bak)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(bak));
                File.Copy(src, bak);
                Log.Info($"Gesichert (vorher im Spielordner): {rel}");
            }
        }

        /// <summary>Liegt im Spielordner schon ein eigenes BepInEx (Hand-Installation)? Dann läuft das Spiel auch über Steam mit Mods.</summary>
        public static bool HasManualBepInEx(string gameDir) =>
            Directory.Exists(Path.Combine(gameDir, "BepInEx", "core"));

        /// <summary>Schreibt die Log-Schalter in BepInEx.cfg (BepInEx ergänzt die übrigen Einträge selbst).</summary>
        public static void ApplyLogSettings(LauncherSettings s)
        {
            string path = Paths.BepInExCfg;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var lines = File.Exists(path) ? File.ReadAllLines(path).ToList() : new List<string>();
            SetIni(lines, "Logging.Console", "Enabled", s.logConsole ? "true" : "false");
            SetIni(lines, "Logging.Disk", "Enabled", s.logFile ? "true" : "false");
            File.WriteAllLines(path, lines, new UTF8Encoding(false));
            Log.Info($"Log-Einstellungen: Datei {(s.logFile ? "an" : "aus")}, Konsole {(s.logConsole ? "an" : "aus")}");
        }

        private static void SetIni(List<string> lines, string section, string key, string value)
        {
            int sec = lines.FindIndex(l => l.Trim().Equals("[" + section + "]", StringComparison.OrdinalIgnoreCase));
            if (sec < 0)
            {
                if (lines.Count > 0 && lines[lines.Count - 1].Trim().Length > 0) lines.Add("");
                lines.Add("[" + section + "]");
                lines.Add("");
                lines.Add($"{key} = {value}");
                return;
            }
            for (int i = sec + 1; i < lines.Count; i++)
            {
                string t = lines[i].Trim();
                if (t.StartsWith("[")) { lines.Insert(i, $"{key} = {value}"); return; }
                int eq = t.IndexOf('=');
                if (eq > 0 && t.Substring(0, eq).Trim().Equals(key, StringComparison.OrdinalIgnoreCase))
                {
                    lines[i] = $"{key} = {value}";
                    return;
                }
            }
            lines.Add($"{key} = {value}");
        }

        /// <summary>Startet Lethal Company über Steam mit BepInEx aus dem Mod-Ordner.</summary>
        public static void Launch(string gameDir, LauncherSettings s)
        {
            if (!File.Exists(Paths.Preloader))
                throw new InvalidOperationException(L.S("BepInEx fehlt im Mod-Ordner. Bitte zuerst mit Internet aktualisieren.", "BepInEx is missing in the mod folder. Please update with an internet connection first."));
            if (!File.Exists(Path.Combine(gameDir, "winhttp.dll")))
                throw new InvalidOperationException(L.S("Die BepInEx-Startdatei winhttp.dll fehlt im Spielordner. Bitte zuerst mit Internet aktualisieren.", "The BepInEx start file winhttp.dll is missing in the game folder. Please update with an internet connection first."));

            ApplyLogSettings(s);

            string steam = SteamLocator.SteamExe();
            if (steam == null) throw new InvalidOperationException(L.S("Steam wurde nicht gefunden. Lethal Company muss über Steam gestartet werden.", "Steam was not found. Lethal Company has to be started through Steam."));

            string args = $"-applaunch {SteamLocator.AppId} --doorstop-enabled true --doorstop-target-assembly \"{Paths.Preloader}\"";
            Log.Info($"Starte Spiel: \"{steam}\" {args}");
            Process.Start(new ProcessStartInfo(steam, args) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(steam) });
        }

        /// <summary>
        /// "Mods entfernen": eigene Startdateien aus dem Spielordner nehmen, gesicherte fremde Dateien zurücklegen.
        /// deleteMods = zusätzlich BepInEx und alle Mods aus %AppData%\LethalFlow löschen (Launcher-Log und Einstellungen bleiben).
        /// Spielstände und persönliche Dateien in LocalLow werden nie angefasst.
        /// </summary>
        public static void Uninstall(string gameDir, bool deleteMods)
        {
            var inst = Updater.LoadInstalled();
            string root = inst.gamePath ?? gameDir;
            foreach (var kv in inst.packages.Where(p => p.Value.target == "game").ToList())
            {
                foreach (var rel in kv.Value.files.Where(Paths.IsSafeRelative))
                    if (!string.IsNullOrEmpty(root)) Files.TryDelete(Paths.Combine(root, rel));
                inst.packages.Remove(kv.Key);
                Log.Info($"Aus dem Spielordner entfernt: {kv.Key}");
            }
            if (Directory.Exists(BackupDir) && !string.IsNullOrEmpty(root))
            {
                foreach (var bak in Directory.GetFiles(BackupDir, "*", SearchOption.AllDirectories))
                {
                    string rel = bak.Substring(BackupDir.Length).TrimStart('\\', '/');
                    string dst = Paths.Combine(root, rel);
                    if (!File.Exists(dst)) { File.Copy(bak, dst); Log.Info("Wiederhergestellt: " + rel); }
                }
                Directory.Delete(BackupDir, true);
            }
            if (deleteMods)
            {
                foreach (var d in new[] { "BepInEx", "temp" })
                {
                    string p = Path.Combine(Paths.Root, d);
                    if (Directory.Exists(p)) Directory.Delete(p, true);
                }
                inst.packages.Clear();
                inst.version = null;
                Log.Info("Mod-Ordner gelöscht.");
            }
            inst.gamePath = null;
            Directory.CreateDirectory(Paths.Root);
            Files.WriteAtomic(Paths.Installed, inst.ToJson());
        }

        public static bool GameRunning() => Process.GetProcessesByName("Lethal Company").Length > 0;
    }
}
