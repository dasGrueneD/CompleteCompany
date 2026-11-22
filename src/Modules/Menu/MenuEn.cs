// 0.76 (Punkt 8, Stufe 4): Übersetzung der Einstellungs-Anzeige. Nur aktiv, wenn die Sprache English ist.
// Fehlt eine Übersetzung für einen deutschen Text, steht er einmal im Log ("[Sprache] fehlt: …"), damit der Gerätetest ihn findet.
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace LethalFlow.Modules.Menu
{
    internal static partial class MenuEn
    {
        private static readonly HashSet<string> missing = new HashSet<string>();
        private static readonly Regex German = new Regex(@"[äöüßÄÖÜ]|\b(der|die|das|und|nicht|mit|für|wird|beim|nur|Sekunden|wenn|oder|auch|bei|von|zum|im)\b");

        // Vorsätze, die vor vielen Beschreibungen stehen (deutsch → englisch)
        private static readonly (string de, string en)[] Prefixes =
        {
            ("[Host] ", "[Host] "), ("HOST-Einstellung: ", "HOST setting: "), ("HOST-Einstellung. ", "HOST setting. "), ("Host-Regel: ", "Host rule: "),
        };

        internal static string Label(string de)
        {
            if (!L.En || string.IsNullOrEmpty(de)) return de;
            if (Keys.TryGetValue(de, out var en)) return en;
            var p = Regex.Match(de, @"^Inventar-Platz (\d+)$");
            if (p.Success) return "Inventory slot " + p.Groups[1].Value;
            var m = Regex.Match(de, @"^Fenster (.+?)( - Monster sehen durch)?$");
            if (m.Success) return "Window " + WinName(m.Groups[1].Value) + (m.Groups[2].Success ? " - monsters see through" : "");
            var sec = MenuNames.Section(de, false); if (sec != de) return sec; // Modulnamen = Abschnittsnamen
            Miss(de);
            return de;
        }

        // 0.77: Farb-/Vorlagen-/Overlay-Namen im Aussehen-Menü
        private static readonly Dictionary<string, string> Words = new Dictionary<string, string>
        {
            { "Grün", "Green" }, { "Hellgrün", "Light green" }, { "Dunkelgrün", "Dark green" }, { "Tannengrün", "Fir green" }, { "Mintgrün", "Mint green" },
            { "Blassgrün", "Pale green" }, { "Türkis", "Turquoise" }, { "Hellblau", "Light blue" }, { "Blau", "Blue" }, { "Lila", "Purple" }, { "Rot", "Red" },
            { "Gelb", "Yellow" }, { "Weiß", "White" }, { "Hellgrau", "Light grey" }, { "Grau", "Grey" }, { "Dunkelgrau", "Dark grey" }, { "Schwarz", "Black" },
            { "Schiffsterminal Grün", "Ship terminal green" }, { "Oliv-Militär", "Olive military" }, { "Grau & Blau", "Grey & blue" }, { "Grün-Formular", "Green form" },
            { "Rosa Durchschlag", "Pink carbon copy" }, { "Dunkel", "Dark" }, { "Aus", "Off" }, { "Phosphor-Leuchten", "Phosphor glow" }, { "Röhrenmonitor", "CRT monitor" },
            { "Lochmaske", "Shadow mask" }, { "Radar-Raster", "Radar grid" }, { "Abtaststrahl", "Sweep beam" }, { "Gelbgrün", "Yellow green" }, { "Smaragd", "Emerald" },
        };
        internal static string Word(string de) => L.En && de != null && Words.TryGetValue(de, out var e) ? e : de;

        private static string WinName(string n) => n == "Tür" ? "door" : n == "Boden" ? "floor" : n == "Links" ? "left" : n == "Rechts" ? "right" : n == "Dach" ? "roof" : n;

        internal static string Desc(string de)
        {
            if (!L.En || string.IsNullOrEmpty(de)) return de;
            var r = DescOrNull(de);
            if (r != null) return r;
            Miss(de);
            return de;
        }

        private static string DescOrNull(string de)
        {
            if (Descs.TryGetValue(de, out var en)) return en;
            foreach (var (pd, pe) in Prefixes)
                if (de.StartsWith(pd)) { var rest = DescOrNull(de.Substring(pd.Length)); if (rest != null) return pe + rest; }
            // längster bekannter Anfang (z. B. Skill-Freischaltung: fester Satz + eigene Beschreibung)
            string best = null;
            foreach (var k in Descs.Keys) if (k.Length > 8 && de.StartsWith(k) && (best == null || k.Length > best.Length)) best = k;
            if (best != null) { var rest = de.Substring(best.Length); return Descs[best] + (DescOrNull(rest.Trim()) is string t ? (rest.StartsWith(" ") ? " " : "") + t : rest); }
            var m = Regex.Match(de, @"^\[Host\] Sekunden Laufzeit mit vollem Akku: (.+) \(Vanilla (.+)\)\.$");
            if (m.Success) return $"[Host] Seconds of runtime with a full battery: {Label(m.Groups[1].Value)} (vanilla {m.Groups[2].Value}).";
            m = Regex.Match(de, @"^(.+) spricht mit Stimmen der Crew \(Host entscheidet\)\.$");
            if (m.Success) return $"{Label(m.Groups[1].Value)} speaks with the crew's voices (host decides).";
            m = Regex.Match(de, @"^Fenster (.+) einbauen\. HOST-Einstellung, gilt für alle\.$");
            if (m.Success) return $"Install window {WinName(m.Groups[1].Value)}. HOST setting, applies to everyone.";
            if (!German.IsMatch(de)) return de; // schon englisch (Fixes aus anderen Mods)
            return null;
        }

        internal static void Miss(string de)
        {
            if (!German.IsMatch(de) || !missing.Add(de)) return;
            LethalFlowPlugin.Log.LogInfo("[Sprache] fehlt: " + (de.Length > 120 ? de.Substring(0, 120) + "…" : de));
        }
    }
}
