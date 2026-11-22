// Freischaltungen (eigener Code, 0.67, Vorbereitung Skill-Tree 16.11.).
// Jede Funktion, die später über den Skill-Tree freigeschaltet wird, meldet sich hier an (Unlocks.Register).
// Der HOST entscheidet: Config [Freischaltungen] "<Name>" = Frei (sofort für alle da) oder SkillTree (erst nach Freischaltung).
// Freigeschaltete Team-Skills merkt sich der Host im Spielstand (ES3-Key LethalFlow_Freischaltungen, "key;key;…") und
// schickt sie über HostSync an alle (Schlüssel "unlock.<key>"). Ob Freischaltungen beim Feuern verfallen, entscheidet später der Skill-Tree.
// Der Skill-Tree selbst kommt als Nächstes und ruft dann nur Unlocks.Grant/Revoke auf.

using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using LethalFlow.Net;

namespace LethalFlow.Modules.Skills
{
    internal static class Unlocks
    {
        internal enum Mode { Frei, SkillTree }
        private const string Section = "Freischaltungen", SaveKey = "LethalFlow_Freischaltungen";

        private sealed class Entry { public string Name; public ConfigEntry<Mode> Mode; }
        private static readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>();
        private static readonly HashSet<string> granted = new HashSet<string>();   // nur Host: per Skill-Tree freigeschaltet
        private static bool installed;

        /// <summary>Funktion anmelden. key = kurzer Schlüssel (z. B. "bodycam"), name = Anzeige im Menü.</summary>
        internal static void Register(string key, string name, string description)
        {
            if (entries.ContainsKey(key)) return;
            var mode = LethalFlowPlugin.Cfg.Bind(Section, name, Mode.Frei,
                "HOST-Einstellung. Frei = sofort für alle da. SkillTree = erst nach Freischaltung im Skill-Tree. " + description);
            entries[key] = new Entry { Name = name, Mode = mode };
            HostSync.Register("unlock." + key, () => mode.Value == Mode.Frei || granted.Contains(key) ? 1f : 0f, 0f);
            Install();
        }

        /// <summary>Ist die Funktion in dieser Runde für alle freigeschaltet? (gilt wie der Host es hat)</summary>
        internal static bool Has(string key) => entries.ContainsKey(key) && HostSync.GetBool("unlock." + key);

        internal static IEnumerable<string> Keys => entries.Keys;

        /// <summary>Nur Host (Skill-Tree): freischalten, speichern und an alle schicken.</summary>
        internal static void Grant(string key)
        {
            if (!HostSync.IsHost || !entries.ContainsKey(key) || !granted.Add(key)) return;
            Save();
            HostSync.Push();
            LethalFlowPlugin.Log.LogInfo($"Freischaltung: {entries[key].Name} freigeschaltet.");
        }

        internal static void Revoke(string key)
        {
            if (!HostSync.IsHost || !granted.Remove(key)) return;
            Save();
            HostSync.Push();
        }

        private static void Install()
        {
            if (installed) return;
            installed = true;
            var h = LethalFlowPlugin.H;
            h.Patch(AccessTools.Method(typeof(StartOfRound), "Start"), postfix: new HarmonyMethod(typeof(Unlocks), nameof(Load)));
            Messages.OnReset += () => granted.Clear();
        }

        private static string File => GameNetworkManager.Instance != null ? GameNetworkManager.Instance.currentSaveFileName : null;

        public static void Load()
        {
            try
            {
                granted.Clear();
                if (!HostSync.IsHost || File == null) return;
                var s = ES3.Load(SaveKey, File, "");
                foreach (var k in s.Split(';')) if (k.Length > 0) granted.Add(k);
                if (granted.Count > 0) LethalFlowPlugin.Log.LogInfo("Freischaltungen geladen: " + string.Join(", ", granted));
            }
            catch (System.Exception e) { LethalFlowPlugin.Log.LogWarning("Freischaltungen laden: " + e.Message); }
        }

        private static void Save()
        {
            try { if (File != null) ES3.Save(SaveKey, string.Join(";", granted.OrderBy(x => x)), File); }
            catch (System.Exception e) { LethalFlowPlugin.Log.LogWarning("Freischaltungen speichern: " + e.Message); }
        }
    }
}
