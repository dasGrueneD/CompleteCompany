// Info-Modul: Mond-Besuche (0.29, Idee von MoonVisitedCount 1.0.3 von La_Chips; eigener Code, Vergleich 22.11.: 0 % gleiche Zeilen).
// Der Host zählt pro Spielstand, wie oft die Crew auf jedem Mond gelandet ist (nicht die Firma), und speichert das im Spielstand.
// Die Zahlen gehen an alle Mitspieler (beim Beitreten und nach jeder Landung). Anzeige: im Terminal hinter jedem Mond "(3x)",
// und Jarvis sagt bei der Mond-Frage im Orbit "Auf Titan wart ihr schon dreimal."
// Anders als das Original: auch Mitspieler sehen die Zahlen (Original las nur die eigene Speicherdatei).

using System.Collections.Generic;
using System.Linq;
using System.Text;
using GameNetcodeStuff;
using HarmonyLib;
using LethalFlow.Net;
using Unity.Netcode;

namespace LethalFlow.Modules.Gameplay.Info
{
    internal static class MoonVisits
    {
        private const string Key = "LethalFlow_MondBesuche";
        internal static bool Active { get; private set; }

        private static readonly Dictionary<int, int> counts = new Dictionary<int, int>();
        // 0.42.8: Monde, die einmal bezahlt und angeflogen wurden, kosten danach nichts mehr (bis zur Kündigung)
        private static readonly HashSet<int> free = new HashSet<int>();
        private static readonly Dictionary<TerminalNode, int> origCost = new Dictionary<TerminalNode, int>();
        private static BepInEx.Configuration.ConfigEntry<bool> keepBought;
        private static string loadedFile; // Host: aus welcher Speicherdatei counts stammt
        private static bool fromHost;     // Client: Zahlen vom Host erhalten

        internal static void Install()
        {
            var h = LethalFlowPlugin.H;
            h.Patch(AccessTools.Method(typeof(StartOfRound), "StartGame"), postfix: new HarmonyMethod(typeof(MoonVisits), nameof(Landed)));
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), "ConnectClientToPlayerObject"), postfix: new HarmonyMethod(typeof(MoonVisits), nameof(Joined)));
            h.Patch(AccessTools.Method(typeof(Terminal), "TextPostProcess"), prefix: new HarmonyMethod(typeof(MoonVisits), nameof(TerminalText)) { priority = Priority.Last });

            keepBought = LethalFlowPlugin.Cfg.Bind("Mond-Besuche", "Gekaufte Monde bleiben frei", true, "Ein Mond, der einmal bezahlt und angeflogen wurde, kostet danach nichts mehr. Nach einer Kündigung wieder voller Preis. Der Host entscheidet.");
            HostSync.Register("mond.frei", () => keepBought.Value ? 1f : 0f, 1f);
            h.Patch(AccessTools.Method(typeof(Terminal), "OnSubmit"), prefix: new HarmonyMethod(typeof(MoonVisits), nameof(ApplyCosts)));
            h.Patch(AccessTools.Method(typeof(Terminal), "BeginUsingTerminal"), postfix: new HarmonyMethod(typeof(MoonVisits), nameof(ApplyCosts)));
            h.Patch(AccessTools.Method(typeof(StartOfRound), "ResetShip"), postfix: new HarmonyMethod(typeof(MoonVisits), nameof(Fired)));
            Messages.OnHost("mond.req", (sender, r) => SendTo(sender));
            Messages.On("mond.data", r => { r.ReadValueSafe(out string s); Parse(s); fromHost = true; });
            Messages.OnReset += () => { counts.Clear(); free.Clear(); loadedFile = null; fromHost = false; };
            Active = true;
            LethalFlowPlugin.Log.LogInfo("Mond-Besuche: aktiv.");
        }

        private static bool IsHost => NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;

        /// <summary>Wie oft die Crew auf diesem Mond gelandet ist (aktueller Spielstand).</summary>
        internal static int Count(int levelId)
        {
            if (IsHost) EnsureLoaded();
            return counts.TryGetValue(levelId, out int n) ? n : 0;
        }

        // ---------- Host: Speichern/Laden ----------
        private static string SaveFile => GameNetworkManager.Instance != null ? GameNetworkManager.Instance.currentSaveFileName : null;

        private static void EnsureLoaded()
        {
            var file = SaveFile;
            if (string.IsNullOrEmpty(file) || file == loadedFile) return;
            loadedFile = file;
            counts.Clear();
            try { Parse(ES3.Load(Key, file, "")); }
            catch (System.Exception e) { LethalFlowPlugin.Log.LogWarning("Mond-Besuche: konnte nicht laden: " + e.Message); }
        }

        private static string Serialize() => string.Join(";", counts.Select(kv => kv.Key + ":" + kv.Value).Concat(free.Select(id => "f:" + id)));

        private static void Parse(string s)
        {
            counts.Clear();
            free.Clear();
            if (string.IsNullOrEmpty(s)) return;
            foreach (var part in s.Split(';'))
            {
                var kv = part.Split(':');
                if (kv.Length != 2) continue;
                if (kv[0] == "f") { if (int.TryParse(kv[1], out int f)) free.Add(f); continue; }
                if (int.TryParse(kv[0], out int id) && int.TryParse(kv[1], out int n)) counts[id] = n;
            }
        }

        private static void Landed(StartOfRound __instance)
        {
            if (!IsHost || __instance.currentLevel == null || __instance.currentLevel.levelID == 3) return;
            EnsureLoaded();
            int id = __instance.currentLevel.levelID;
            counts[id] = (counts.TryGetValue(id, out int n) ? n : 0) + 1;
            if (OriginalCost(id) > 0 && free.Add(id)) LethalFlowPlugin.Log.LogInfo($"Mond-Besuche: {__instance.currentLevel.PlanetName} ist ab jetzt frei.");
            try { if (!string.IsNullOrEmpty(loadedFile)) ES3.Save(Key, Serialize(), loadedFile); }
            catch (System.Exception e) { LethalFlowPlugin.Log.LogWarning("Mond-Besuche: konnte nicht speichern: " + e.Message); }
            var s = Serialize();
            Messages.SendToClients("mond.data", 64 + s.Length * 2, w => w.WriteValueSafe(s));
            LethalFlowPlugin.Log.LogInfo($"Mond-Besuche: {__instance.currentLevel.PlanetName} jetzt {counts[id]}x.");
        }

        // ---------- Gekaufte Monde bleiben frei ----------
        private static void CollectNodes()
        {
            if (origCost.Count > 0) return;
            var t = UnityEngine.Object.FindObjectOfType<Terminal>();
            if (t == null || t.terminalNodes == null || t.terminalNodes.allKeywords == null) return;
            foreach (var kw in t.terminalNodes.allKeywords)
            {
                if (kw == null || kw.word != "route" || kw.compatibleNouns == null) continue;
                foreach (var cn in kw.compatibleNouns)
                {
                    var n = cn?.result;
                    if (n == null) continue;
                    if (n.buyRerouteToMoon == -2 && !origCost.ContainsKey(n)) origCost[n] = n.itemCost;
                    if (n.terminalOptions == null) continue;
                    foreach (var o in n.terminalOptions)
                        if (o?.result != null && o.result.buyRerouteToMoon >= 0 && !origCost.ContainsKey(o.result)) origCost[o.result] = o.result.itemCost;
                }
            }
        }

        private static int NodeLevel(TerminalNode n) => n.buyRerouteToMoon >= 0 ? n.buyRerouteToMoon : n.displayPlanetInfo;

        private static int OriginalCost(int levelId)
        {
            CollectNodes();
            int c = 0;
            foreach (var kv in origCost) if (kv.Key != null && NodeLevel(kv.Key) == levelId) c = System.Math.Max(c, kv.Value);
            return c;
        }

        public static void ApplyCosts()
        {
            CollectNodes();
            bool on = HostSync.GetBool("mond.frei");
            if (IsHost) EnsureLoaded();
            foreach (var kv in origCost)
                if (kv.Key != null) kv.Key.itemCost = on && free.Contains(NodeLevel(kv.Key)) ? 0 : kv.Value;
        }

        private static void Fired()
        {
            if (!IsHost || free.Count == 0) return;
            EnsureLoaded();
            free.Clear();
            try { if (!string.IsNullOrEmpty(loadedFile)) ES3.Save(Key, Serialize(), loadedFile); } catch { }
            var s = Serialize();
            Messages.SendToClients("mond.data", 64 + s.Length * 2, w => w.WriteValueSafe(s));
            ApplyCosts();
            LethalFlowPlugin.Log.LogInfo("Mond-Besuche: Kündigung, gekaufte Monde kosten wieder.");
        }

        // ---------- Sync ----------
        private static void Joined(PlayerControllerB __instance)
        {
            if (IsHost || fromHost || GameNetworkManager.Instance == null || __instance != GameNetworkManager.Instance.localPlayerController) return;
            Messages.SendToHost("mond.req", 8, w => w.WriteValueSafe(0));
        }

        private static void SendTo(ulong client)
        {
            EnsureLoaded();
            var s = Serialize();
            Messages.SendToClient(client, "mond.data", 64 + s.Length * 2, w => w.WriteValueSafe(s));
        }

        // ---------- Terminal: "* Titan [Regen]  (3x)  Gekauft" ----------
        private static bool Bought(int levelId) => free.Contains(levelId) && HostSync.GetBool("mond.frei");

        private static void TerminalText(ref string modifiedDisplayText, TerminalNode node)
        {
            if (modifiedDisplayText == null) return;
            var sor = StartOfRound.Instance;
            if (sor == null || sor.levels == null) return;
            if (IsHost) EnsureLoaded();
            // Bestätigungsseite beim Routen: unter dem Preis (0) steht, warum er nichts kostet
            if (node != null && node.buyRerouteToMoon == -2 && Bought(NodeLevel(node)))
            {
                string note = L.T("Gekauft - kostenlos", "purchased - free of charge");
                int at = modifiedDisplayText.IndexOf("Please CONFIRM", System.StringComparison.OrdinalIgnoreCase);
                modifiedDisplayText = at >= 0 ? modifiedDisplayText.Insert(at, note + "\n\n") : modifiedDisplayText.TrimEnd() + "\n" + note + "\n\n";
                return;
            }
            if (!modifiedDisplayText.Contains("Welcome to the exomoons catalogue")) return;
            var lines = modifiedDisplayText.Split('\n');
            var sb = new StringBuilder(modifiedDisplayText.Length + 64);
            for (int i = 0; i < lines.Length; i++)
            {
                var line = lines[i];
                // 0.41.2: Mond-Zeilen enden mit \r – die Zahl dahinter überschrieb sonst den Namen (doppelte Schrift)
                bool cr = line.EndsWith("\r");
                if (cr) line = line.Substring(0, line.Length - 1);
                sb.Append(line);
                if (line.StartsWith("* ") && line.IndexOf("company building", System.StringComparison.OrdinalIgnoreCase) < 0)
                {
                    var lvl = Find(sor.levels, line);
                    if (lvl != null) sb.Append($"  ({Count(lvl.levelID)}x)" + (Bought(lvl.levelID) ? L.T("  Gekauft", "  purchased") : ""));
                }
                if (cr) sb.Append('\r');
                if (i < lines.Length - 1) sb.Append('\n');
            }
            modifiedDisplayText = sb.ToString();
        }

        private static SelectableLevel Find(SelectableLevel[] levels, string line)
        {
            SelectableLevel best = null;
            int bestLen = 0;
            foreach (var l in levels)
            {
                if (l == null || string.IsNullOrEmpty(l.PlanetName)) continue;
                var name = l.PlanetName;
                int sp = name.IndexOf(' ');
                if (sp > 0 && char.IsDigit(name[0])) name = name.Substring(sp + 1);
                if (name.Length > bestLen && line.IndexOf(name, System.StringComparison.OrdinalIgnoreCase) >= 0) { best = l; bestLen = name.Length; }
            }
            return best;
        }
    }
}
