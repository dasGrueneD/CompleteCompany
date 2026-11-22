// Mods an/aus (eigener Code, seit 0.17; ab 0.22 im eigenen Menü „Modify Flow“ statt in LethalConfig).
// Jedes Paket im Profil ein- oder ausschalten wie im Thunderstore Mod Manager (alle Dateien „.old“ + mods.yml enabled).
// Pakete, die schon in LethalFlow stecken, lassen sich nur noch aus-, nicht mehr einschalten.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using BepInEx;
using BepInEx.Configuration;

namespace LethalFlow.Modules.Menu
{
    // ---------- Pakete ein-/ausschalten (ohne LethalConfig-Typen) ----------
    internal static class ModToggle
    {
        internal sealed class Pack
        {
            public string Folder, Display, Description = "";
            public bool Enabled, IsLibrary, Locked, Merged, Applying;
            public List<string> Deps = new List<string>();
            public List<string> NeededBy = new List<string>();
        }

        // Pakete, deren Funktion in LethalFlow steckt (siehe Plugin.Merged). Einschalten würde das LethalFlow-Modul abschalten.
        internal static readonly HashSet<string> MergedFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "blink9803-DimmingFlashlights",
            "CTNOriginals-CrossHair", "FlipMods-BetterStamina", "Toskan4134-LethalRegeneration", "MegaPiggy-BuyableShotgun",
            "MegaPiggy-BuyableShotgunShells", "iyeq-Buyable_Kitchen_Knives", "femboytv-LethalPosters",
            "aloneluvsya-Alones_TooManyEmotes", "Davesco-TooManyEmotesAddonFix", "x753-More_Suits", "Verity-TooManySuits",
            "MintyMods-HDLCPatch", "EladNLG-EladsHUD", "TheFluff-FairAI", "TestAccount666-ShipWindows", "TestAccount666-TestAccountCore",
            "WhiteSpike-Interactive_Terminal_API", "darmuh-darmuhsTerminalStuff", "darmuh-OpenLib", "KawaiiBone-Remnants",
        };

        private static ConfigFile file;
        private static readonly Dictionary<string, Pack> byEntry = new Dictionary<string, Pack>();
        private static string PendingPath => Path.Combine(Paths.ConfigPath, LethalFlowPlugin.Guid + ".mods-pending.txt");
        private static string ProfileDir => Path.GetDirectoryName(Paths.BepInExRootPath);
        private static string ModsYml => Path.Combine(ProfileDir, "mods.yml");

        internal static List<Pack> Scan()
        {
            var list = new List<Pack>();
            try
            {
                var yml = ReadYml();
                foreach (var dir in Directory.GetDirectories(Paths.PluginPath))
                {
                    var folder = Path.GetFileName(dir);
                    var files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories);
                    if (files.Length == 0) continue;
                    bool anyOn = files.Any(f => !f.EndsWith(".old", StringComparison.OrdinalIgnoreCase));
                    if (!files.Any(f => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".dll.old", StringComparison.OrdinalIgnoreCase))) continue; // nur Pakete mit Code
                    var p = new Pack { Folder = folder, Enabled = anyOn };
                    if (yml.TryGetValue(folder, out var y))
                    {
                        p.Display = y.display; p.Description = y.desc; p.Deps = y.deps; p.Enabled = anyOn;
                    }
                    if (string.IsNullOrEmpty(p.Display)) { int i = folder.IndexOf('-'); p.Display = i > 0 ? folder.Substring(i + 1).Replace('_', ' ') : folder; }
                    p.Locked = LethalFlowPlugin.IsOwnFolder(folder);
                    p.Merged = MergedFolders.Contains(folder);
                    list.Add(p);
                }
                // Wer braucht wen (Abhängigkeiten stehen als "Autor-Name-1.2.3" in mods.yml)
                foreach (var p in list)
                    foreach (var d in p.Deps)
                    {
                        var target = list.FirstOrDefault(q => d.StartsWith(q.Folder + "-", StringComparison.OrdinalIgnoreCase));
                        if (target != null && p.Enabled && !target.NeededBy.Contains(p.Display)) target.NeededBy.Add(p.Display);
                    }
                foreach (var p in list) p.IsLibrary = p.NeededBy.Count > 0 || p.Display.IndexOf("lib", StringComparison.OrdinalIgnoreCase) >= 0 || p.Display.IndexOf("api", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogError("[Menü] Mod-Liste nicht lesbar: " + e.Message); }
            return list;
        }

        internal static ConfigEntry<bool> EntryFor(Pack p)
        {
            if (file == null) file = new ConfigFile(Path.Combine(Paths.ConfigPath, LethalFlowPlugin.Guid + ".mods.cfg"), false) { SaveOnConfigSet = false };
            var key = Sanitize(p.Folder);
            var e = file.Bind("Mods", key, p.Enabled, "Spiegelt den Zustand im Profil (wird beim Start neu gelesen).");
            bool first = !byEntry.ContainsKey(key);
            byEntry[key] = p;              // immer das aktuelle Paket (Menü liest bei jedem Öffnen neu ein)
            p.Applying = true; e.Value = p.Enabled; p.Applying = false; // echten Zustand zeigen, ohne umzubenennen
            if (first) e.SettingChanged += (s, a) => { if (byEntry.TryGetValue(key, out var cur) && !cur.Applying) Apply(cur, e.Value); };
            return e;
        }

        private static string Sanitize(string s)
        {
            var sb = new StringBuilder();
            foreach (var c in s) sb.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == '.' ? c : '_');
            return sb.ToString();
        }

        private static void Apply(Pack p, bool on)
        {
            if (p.Locked || p.Enabled == on || (p.Merged && on)) return;
            int failed = Rename(p.Folder, on);
            SetYmlEnabled(p.Folder, on);
            p.Enabled = on;
            if (failed > 0)
            {
                File.AppendAllText(PendingPath, $"{p.Folder}\t{(on ? "on" : "off")}\n");
                LethalFlowPlugin.Log.LogWarning($"[Menü] {p.Display}: {failed} Datei(en) gerade gesperrt, werden beim nächsten Start umbenannt.");
            }
            LethalFlowPlugin.Log.LogInfo($"[Menü] Mod {p.Display} {(on ? "eingeschaltet" : "ausgeschaltet")} (wirkt nach Neustart).");
        }

        /// <summary>Alle Dateien des Pakets bekommen ".old" (aus) bzw. verlieren es (an). Rückgabe: Anzahl gescheiterter Dateien.</summary>
        private static int Rename(string folder, bool on)
        {
            int failed = 0;
            var dir = Path.Combine(Paths.PluginPath, folder);
            if (!Directory.Exists(dir)) return 0;
            foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
            {
                bool isOld = f.EndsWith(".old", StringComparison.OrdinalIgnoreCase);
                try
                {
                    if (on && isOld) { var t = f.Substring(0, f.Length - 4); if (!File.Exists(t)) File.Move(f, t); }
                    else if (!on && !isOld) { var t = f + ".old"; if (File.Exists(t)) File.Delete(t); File.Move(f, t); }
                }
                catch { failed++; }
            }
            return failed;
        }

        /// <summary>Beim Start: Umbenennungen nachholen, die letztes Mal an gesperrten Dateien gescheitert sind.</summary>
        internal static void ApplyPending()
        {
            try
            {
                if (!File.Exists(PendingPath)) return;
                var lines = File.ReadAllLines(PendingPath);
                File.Delete(PendingPath);
                var last = new Dictionary<string, bool>();
                foreach (var l in lines) { var parts = l.Split('\t'); if (parts.Length == 2) last[parts[0]] = parts[1] == "on"; }
                foreach (var kv in last)
                {
                    int failed = Rename(kv.Key, kv.Value);
                    LethalFlowPlugin.Log.LogInfo($"[Menü] Nachgeholt: {kv.Key} {(kv.Value ? "an" : "aus")}{(failed > 0 ? $", {failed} Datei(en) weiter gesperrt" : "")}. Wirkt beim nächsten Start.");
                }
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("[Menü] Nachholen fehlgeschlagen: " + e.Message); }
        }

        // ---------- mods.yml (Thunderstore Mod Manager), einfache Zeilen-Auswertung ----------
        private static Dictionary<string, (string display, string desc, List<string> deps)> ReadYml()
        {
            var d = new Dictionary<string, (string, string, List<string>)>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(ModsYml)) return d;
            string name = null, display = null, desc = "";
            var deps = new List<string>();
            bool inDeps = false, inDesc = false;
            void Flush() { if (name != null) d[name] = (display, desc.Trim(), deps); }
            foreach (var raw in File.ReadAllLines(ModsYml))
            {
                if (raw.StartsWith("- ")) { Flush(); name = null; display = null; desc = ""; deps = new List<string>(); inDeps = inDesc = false; }
                var line = raw.StartsWith("- ") ? "  " + raw.Substring(2) : raw;
                if (inDeps)
                {
                    if (line.StartsWith("    - ")) { deps.Add(line.Substring(6).Trim().Trim('\'', '"')); continue; }
                    inDeps = false;
                }
                if (inDesc)
                {
                    if (line.StartsWith("    ")) { desc += " " + line.Trim(); continue; }
                    inDesc = false;
                }
                if (line.StartsWith("  name: ")) name = line.Substring(8).Trim();
                else if (line.StartsWith("  displayName: ")) display = line.Substring(15).Trim().Trim('\'', '"');
                else if (line.StartsWith("  description: "))
                {
                    var v = line.Substring(15).Trim();
                    if (v == ">-" || v == ">" || v == "|" || v == "|-") inDesc = true; else desc = v.Trim('\'', '"');
                }
                else if (line.StartsWith("  dependencies:") && !line.Contains("[]")) inDeps = true;
            }
            Flush();
            return d;
        }

        private static void SetYmlEnabled(string folder, bool on)
        {
            try
            {
                if (!File.Exists(ModsYml)) return;
                var lines = File.ReadAllLines(ModsYml).ToList();
                bool inEntry = false;
                for (int i = 0; i < lines.Count; i++)
                {
                    var line = lines[i].StartsWith("- ") ? "  " + lines[i].Substring(2) : lines[i];
                    if (lines[i].StartsWith("- ")) inEntry = false;
                    if (line.StartsWith("  name: ")) inEntry = line.Substring(8).Trim().Equals(folder, StringComparison.OrdinalIgnoreCase);
                    if (inEntry && lines[i].StartsWith("  enabled: ")) { lines[i] = "  enabled: " + (on ? "true" : "false"); break; }
                }
                File.WriteAllLines(ModsYml, lines);
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("[Menü] mods.yml nicht aktualisiert: " + e.Message); }
        }
    }
}
