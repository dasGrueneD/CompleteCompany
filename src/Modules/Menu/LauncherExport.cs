// 1.2.3: Liste für den LethalFlow Launcher („Advanced Settings“). Beim ersten Hauptmenü schreibt LethalFlow alle
// Host-Einstellungen, die erst nach einem Neustart wirken, nach BepInEx/config/lethalflow.launcher.json
// (Abschnitt, Schlüssel, Typ, Standard, erlaubte Werte, Beschreibung deutsch + englisch).
// Der Launcher ändert damit nur lethalflow.cfg, und zwar bevor das Spiel startet.

using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using UnityEngine.SceneManagement;

namespace LethalFlow.Modules.Menu
{
    internal static class LauncherExport
    {
        private static bool done;

        internal static void Install() => SceneManager.sceneLoaded += OnScene;

        private static void OnScene(Scene s, LoadSceneMode m)
        {
            if (done || s.name != "MainMenu") return;
            done = true;
            SceneManager.sceneLoaded -= OnScene;
            try { Write(); }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("[Launcher-Export] " + e.Message); }
        }

        private static void Write()
        {
            var cfg = LethalFlowPlugin.Cfg;
            var sb = new StringBuilder();
            sb.Append("{\"schema\":1,\"version\":").Append(Q(LethalFlowPlugin.PluginVersion)).Append(",\"file\":").Append(Q(Path.GetFileName(cfg.ConfigFilePath))).Append(",\"entries\":[");
            int n = 0;
            foreach (var def in cfg.Keys.ToList())
            {
                var e = cfg[def];
                if (def.Section == "Module" || !HostRules.IsHostEntry(cfg, e) || Live.Of(e) != LiveKind.Restart) continue;
                var t = e.SettingType;
                string type = t == typeof(bool) ? "bool" : t == typeof(int) ? "int" : t == typeof(float) ? "float" : t == typeof(string) ? "string" : t.IsEnum ? "enum" : null;
                if (type == null) continue;
                string de = e.Description?.Description ?? "", enDesc, enKey, enSec;
                L.ForceEn = true;
                try { enDesc = MenuEn.Desc(de); enKey = MenuEn.Label(def.Key); enSec = MenuNames.Section(def.Section, false); }
                finally { L.ForceEn = null; }

                sb.Append(n++ == 0 ? "" : ",").Append('{');
                sb.Append("\"section\":").Append(Q(def.Section)).Append(",\"key\":").Append(Q(def.Key)).Append(",\"type\":").Append(Q(type));
                sb.Append(",\"default\":").Append(Q(TomlTypeConverter.ConvertToString(e.DefaultValue, t)));
                sb.Append(",\"de\":").Append(Q(Strip(de))).Append(",\"en\":").Append(Q(Strip(enDesc)));
                sb.Append(",\"keyEn\":").Append(Q(enKey)).Append(",\"sectionEn\":").Append(Q(enSec));
                var av = e.Description?.AcceptableValues;
                if (av != null)
                {
                    var at = av.GetType();
                    var min = at.GetProperty("MinValue")?.GetValue(av, null);
                    var max = at.GetProperty("MaxValue")?.GetValue(av, null);
                    if (min != null && max != null)
                        sb.Append(",\"min\":").Append(Q(Convert.ToString(min, CultureInfo.InvariantCulture))).Append(",\"max\":").Append(Q(Convert.ToString(max, CultureInfo.InvariantCulture)));
                    if (at.GetProperty("AcceptableValues")?.GetValue(av, null) is IEnumerable list)
                        sb.Append(",\"options\":[").Append(string.Join(",", list.Cast<object>().Select(o => Q(TomlTypeConverter.ConvertToString(o, t))))).Append(']');
                }
                else if (t.IsEnum) sb.Append(",\"options\":[").Append(string.Join(",", Enum.GetNames(t).Select(Q))).Append(']');
                sb.Append('}');
            }
            sb.Append("]}");
            string path = Path.Combine(Paths.ConfigPath, "lethalflow.launcher.json");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            LethalFlowPlugin.Log.LogInfo($"[Launcher-Export] {n} Host-Einstellungen (Neustart) nach {Path.GetFileName(path)} geschrieben.");
        }

        private static string Strip(string d) => d.StartsWith("[Host] ", StringComparison.Ordinal) ? d.Substring(7) : d;

        private static string Q(string s)
        {
            if (s == null) return "null";
            var b = new StringBuilder("\"");
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': b.Append("\\\""); break;
                    case '\\': b.Append("\\\\"); break;
                    case '\n': b.Append("\\n"); break;
                    case '\r': break;
                    case '\t': b.Append("\\t"); break;
                    default: if (c < 0x20) b.Append("\\u").Append(((int)c).ToString("x4")); else b.Append(c); break;
                }
            }
            return b.Append('"').ToString();
        }
    }
}
