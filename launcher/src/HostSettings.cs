// „Advanced Settings“: Host-Einstellungen von LethalFlow, die erst nach einem Neustart wirken.
// LethalFlow (ab 1.2.3) schreibt die Liste beim ersten Hauptmenü nach BepInEx/config/lethalflow.launcher.json.
// Der Launcher ändert damit nur die Werte in lethalflow.cfg (BepInEx-Format), alles andere bleibt Zeichen für Zeichen.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace LethalFlowLauncher
{
    public sealed class HostEntry
    {
        public string section { get; set; }
        public string key { get; set; }
        public string type { get; set; }      // bool, int, float, string, enum
        public string @default { get; set; }
        public string de { get; set; }
        public string en { get; set; }
        public string keyEn { get; set; }
        public string sectionEn { get; set; }
        public string min { get; set; }
        public string max { get; set; }
        public List<string> options { get; set; }

        public string Label => L.En && !string.IsNullOrEmpty(keyEn) ? keyEn : key;
        public string Section => L.En && !string.IsNullOrEmpty(sectionEn) ? sectionEn : section;
        public string Desc => Clean(L.En && !string.IsNullOrEmpty(en) ? en : de);

        /// <summary>Entwickler-Notizen aus den Beschreibungen nehmen: „HOST-Einstellung“, „(0.80)“, „Ab 0.73.3 …“-Sätze.</summary>
        private static string Clean(string d)
        {
            if (string.IsNullOrEmpty(d)) return d;
            d = Regex.Replace(d, @"^\s*(HOST-Einstellung|HOST setting|Host-Regel|Host rule)\s*(\(\d+(\.\d+)*\))?\s*[:.]?\s*", "");
            d = Regex.Replace(d, @"\s*\((ab |from |seit |since )?\d+\.\d+(\.\d+)?\)", "", RegexOptions.IgnoreCase);
            d = Regex.Replace(d, @"(^|(?<=[.!?]\s))(Ab|Seit|From|Since)\s+\d+\.\d+(\.\d+)?\b[^.!?]*[.!?]\s*", "");
            d = d.Trim();
            if (d.Length > 0 && char.IsLower(d[0])) d = char.ToUpper(d[0]) + d.Substring(1);
            return d;
        }

        /// <summary>Eingabe prüfen und in BepInEx-Schreibweise bringen. null = ungültig.</summary>
        public string Normalize(string input)
        {
            string s = (input ?? "").Trim();
            switch (type)
            {
                case "bool":
                    return s.Equals("true", StringComparison.OrdinalIgnoreCase) ? "true" : s.Equals("false", StringComparison.OrdinalIgnoreCase) ? "false" : null;
                case "int":
                    if (!int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int i)) return null;
                    if (min != null && int.TryParse(min, NumberStyles.Integer, CultureInfo.InvariantCulture, out int lo) && i < lo) return null;
                    if (max != null && int.TryParse(max, NumberStyles.Integer, CultureInfo.InvariantCulture, out int hi) && i > hi) return null;
                    return i.ToString(CultureInfo.InvariantCulture);
                case "float":
                    if (!float.TryParse(s.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float f)) return null;
                    if (min != null && float.TryParse(min, NumberStyles.Float, CultureInfo.InvariantCulture, out float flo) && f < flo - 1e-6) return null;
                    if (max != null && float.TryParse(max, NumberStyles.Float, CultureInfo.InvariantCulture, out float fhi) && f > fhi + 1e-6) return null;
                    return f.ToString(CultureInfo.InvariantCulture);
                default:
                    if (options != null && options.Count > 0 && !options.Contains(s)) return null;
                    return s;
            }
        }

        public string RangeText()
        {
            if (min != null && max != null) return $"{min} – {max}";
            return null;
        }
    }

    public sealed class HostExport
    {
        public int schema { get; set; }
        public string version { get; set; }
        public string file { get; set; }
        public List<HostEntry> entries { get; set; }

        public static string ExportPath => Path.Combine(Paths.Root, "BepInEx", "config", "lethalflow.launcher.json");

        public static HostExport Load()
        {
            try
            {
                if (!File.Exists(ExportPath)) return null;
                var x = Json.Read<HostExport>(File.ReadAllText(ExportPath, Encoding.UTF8));
                if (x?.entries == null || x.schema != 1) return null;
                x.entries = x.entries.Where(e => e != null && !string.IsNullOrEmpty(e.section) && !string.IsNullOrEmpty(e.key)).ToList();
                return x;
            }
            catch (Exception ex) { Log.Warn("lethalflow.launcher.json nicht lesbar: " + ex.Message); return null; }
        }

        public string CfgPath => Path.Combine(Paths.Root, "BepInEx", "config", string.IsNullOrEmpty(file) ? "lethalflow.cfg" : Path.GetFileName(file));
    }

    /// <summary>Minimaler Leser/Schreiber für BepInEx-.cfg: [Abschnitt], „Schlüssel = Wert“, Kommentare bleiben unverändert.</summary>
    public sealed class BepCfg
    {
        private readonly string path;
        private List<string> lines;
        private string newline = "\n";
        private static readonly Regex Header = new Regex(@"^\s*\[(.+)\]\s*$");

        public BepCfg(string path)
        {
            this.path = path;
            lines = new List<string>();
            if (!File.Exists(path)) return;
            string text = File.ReadAllText(path, Encoding.UTF8);
            int crlf = Regex.Matches(text, "\r\n").Count, lf = Regex.Matches(text, "(?<!\r)\n").Count;
            newline = crlf > lf ? "\r\n" : "\n";   // Zeilenende so lassen, wie BepInEx es geschrieben hat
            lines = text.Replace("\r\n", "\n").Split('\n').ToList();
            if (lines.Count > 0 && lines[lines.Count - 1].Length == 0) lines.RemoveAt(lines.Count - 1);
        }

        public bool Exists => File.Exists(path);

        private int Find(string section, string key)
        {
            string cur = null;
            for (int i = 0; i < lines.Count; i++)
            {
                var m = Header.Match(lines[i]);
                if (m.Success) { cur = m.Groups[1].Value.Trim(); continue; }
                if (cur != section || lines[i].TrimStart().StartsWith("#")) continue;
                int eq = lines[i].IndexOf(" = ", StringComparison.Ordinal);
                if (eq > 0 && lines[i].Substring(0, eq).Trim() == key) return i;
            }
            return -1;
        }

        public string Get(string section, string key)
        {
            int i = Find(section, key);
            if (i < 0) return null;
            string v = lines[i].Substring(lines[i].IndexOf(" = ", StringComparison.Ordinal) + 3);
            return Unescape(v.Trim());
        }

        public void Set(string section, string key, string value, string type)
        {
            string raw = type == "string" ? Escape(value) : value;
            int i = Find(section, key);
            if (i >= 0) { lines[i] = lines[i].Substring(0, lines[i].IndexOf(" = ", StringComparison.Ordinal)) + " = " + raw; return; }
            // Eintrag fehlt: ans Ende des Abschnitts, sonst neuer Abschnitt
            int sec = lines.FindIndex(l => { var m = Header.Match(l); return m.Success && m.Groups[1].Value.Trim() == section; });
            if (sec < 0) { lines.Add(""); lines.Add("[" + section + "]"); lines.Add(""); lines.Add(key + " = " + raw); return; }
            int end = sec + 1;
            while (end < lines.Count && !Header.IsMatch(lines[end])) end++;
            while (end > sec + 1 && lines[end - 1].Trim().Length == 0) end--;
            lines.Insert(end, key + " = " + raw);
        }

        public void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, string.Join(newline, lines) + newline, new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }

        // Wie BepInEx TomlTypeConverter (Escape/Unescape für Texte)
        private static string Escape(string s) => (s ?? "").Replace("\\", @"\\").Replace("\n", @"\n").Replace("\r", @"\r").Replace("\t", @"\t").Replace("\"", "\\\"");

        private static string Unescape(string s)
        {
            if (s.IndexOf('\\') < 0) return s;
            var sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] != '\\' || i + 1 >= s.Length) { sb.Append(s[i]); continue; }
                char c = s[++i];
                sb.Append(c == 'n' ? '\n' : c == 'r' ? '\r' : c == 't' ? '\t' : c);
            }
            return sb.ToString();
        }
    }
}

namespace LethalFlowLauncher
{
    /// <summary>
    /// LethalFlows eigene Sprache (Schrift + Jarvis) steht pro PC in LocalLow\ZeekerssRBLX\Lethal Company\lethalflow.persoenlich.cfg,
    /// [Sprache] Sprache = Deutsch/English. Der Launcher stellt sie passend zu seiner eigenen Sprache ein.
    /// </summary>
    public static class GameLanguage
    {
        public static string CfgPath
        {
            get
            {
                string local = System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData);
                string root = System.IO.Directory.GetParent(local)?.FullName ?? local;
                return System.IO.Path.Combine(root, "LocalLow", "ZeekerssRBLX", "Lethal Company", "lethalflow.persoenlich.cfg");
            }
        }

        /// <summary>Sprache eintragen. onlyIfMissing = nur, wenn dort noch keine steht (erster Start), damit eine im Spiel gewählte Sprache bleibt.</summary>
        public static void Sync(bool en, bool onlyIfMissing)
        {
            try
            {
                if (GameFiles.GameRunning()) return;   // das Spiel würde die Datei beim Beenden wieder überschreiben
                string path = CfgPath;
                if (!System.IO.Directory.Exists(System.IO.Path.GetDirectoryName(path))) return;   // Spiel noch nie gestartet
                var cfg = new BepCfg(path);
                string cur = cfg.Get("Sprache", "Sprache");
                string want = en ? "English" : "Deutsch";
                if (cur == want || (onlyIfMissing && cur != null)) return;
                cfg.Set("Sprache", "Sprache", want, "enum");
                cfg.Save();
                Log.Info("LethalFlow-Sprache auf " + want + " gestellt.");
            }
            catch (System.Exception ex) { Log.Warn("LethalFlow-Sprache nicht gesetzt: " + ex.Message); }
        }
    }
}

namespace LethalFlowLauncher
{
    /// <summary>Feste Config-Werte aus dem Release (version.json "configValues") bei jedem Start eintragen.</summary>
    public static class ConfigValues
    {
        public static void Apply(System.Collections.Generic.List<ConfigValue> values)
        {
            if (values == null || values.Count == 0) return;
            try
            {
                if (GameFiles.GameRunning()) return;
                string dir = System.IO.Path.Combine(Paths.Root, "BepInEx", "config");
                System.IO.Directory.CreateDirectory(dir);
                foreach (var g in System.Linq.Enumerable.GroupBy(values, v => v.file, System.StringComparer.OrdinalIgnoreCase))
                {
                    var cfg = new BepCfg(System.IO.Path.Combine(dir, System.IO.Path.GetFileName(g.Key)));
                    int changed = 0;
                    foreach (var v in g)
                        if (cfg.Get(v.section, v.key) != v.value) { cfg.Set(v.section, v.key, v.value, "raw"); changed++; }
                    if (changed > 0) { cfg.Save(); Log.Info($"Config {g.Key}: {changed} Wert(e) aus dem Release eingetragen."); }
                }
            }
            catch (System.Exception ex) { Log.Warn("Config-Werte nicht eingetragen: " + ex.Message); }
        }
    }
}
