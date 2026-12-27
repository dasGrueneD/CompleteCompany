// Skill-Tree: Kern (eigener Code, 0.69 16.11.). Baum 1:1 aus dem Skill-Editor (SkillTreeData.cs, erzeugt).
// Zwei Bäume: Persönlich ( PP, jeder Spieler für sich) und Team (⬢ TP, ganze Crew).
// Punkte-Regel: Sobald die Quote an der Firma erreicht ist (Verkauf am Schalter), bekommt JEDER Spieler +3 PP
// und das Team +3 TP – einmal pro Quote. Dazu Startpunkte aus dem Editor (StartPP/StartTP).
// Persönliche Punkte: alle verdienen gleich viel (ppEarned gilt für jeden, auch für Nachzügler), ausgegeben wird pro Spieler.
// Der HOST entscheidet und speichert alles in SEINEM Spielstand (ES3-Key LethalFlow_Skills), Spieler über SteamId.
// Clients schicken "skill.buy", der Host prüft (Punkte, Vorgänger, Stufe) und schickt den ganzen Stand an alle ("skill.state").
// Startknoten sind sofort ganz freigeschaltet (wie in der Editor-Vorschau).
// Klassik-Modus: Host-Einstellung [Skill-Tree] Aktiv = aus, oder Host ohne Skill-Tree → alles wie früher (Level() = Maximum).

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using BepInEx.Configuration;
using GameNetcodeStuff;
using HarmonyLib;
using LethalFlow.Net;
using Unity.Netcode;
using UnityEngine;

namespace LethalFlow.Modules.Skills
{
    internal sealed class SkillDef
    {
        public readonly string Id, Name, Typ, Ast, Effekt, Notiz; public readonly int[] Costs;
        public SkillDef(string id, string name, string typ, string ast, int[] costs, string effekt, string notiz)
        { Id = id; Name = name; Typ = typ; Ast = ast; Costs = costs ?? new int[0]; Effekt = effekt; Notiz = notiz; }
        public bool Team => Typ == "T";
        public int Max => Math.Max(1, Costs.Length);
    }
    internal sealed class TreeNode
    {
        public readonly string Skill; public readonly float X, Y; public readonly bool Start, AnyOf;
        public TreeNode(string skill, float x, float y, bool start, bool anyOf) { Skill = skill; X = x; Y = y; Start = start; AnyOf = anyOf; }
    }
    internal sealed class TreeGroup
    {
        public readonly string Name, Color; public readonly float X, Y, W, H;
        public TreeGroup(string name, string color, float x, float y, float w, float h) { Name = name; Color = color; X = x; Y = y; W = w; H = h; }
    }
    internal sealed class TreeDef
    {
        public readonly string Id, Name; public readonly bool Team, Secret;
        public readonly TreeNode[] Nodes; public readonly TreeGroup[] Groups; public readonly (string a, string b)[] Links;
        public TreeDef(string id, string name, bool team, bool secret, TreeNode[] nodes, TreeGroup[] groups, string[] links)
        {
            Id = id; Name = name; Team = team; Secret = secret; Nodes = nodes; Groups = groups;
            var l = new List<(string, string)>();
            for (int i = 0; i + 1 < links.Length; i += 2) l.Add((links[i], links[i + 1]));
            Links = l.ToArray();
        }
        public IEnumerable<string> Preds(string id) => Links.Where(x => x.b == id).Select(x => x.a);
        public TreeNode Node(string id) => Nodes.FirstOrDefault(n => n.Skill == id);
    }

    internal static partial class SkillTreeData
    {
        private static Dictionary<string, SkillDef> byId;
        internal static SkillDef Get(string id)
        {
            if (byId == null) { byId = new Dictionary<string, SkillDef>(); foreach (var s in Pool) byId[s.Id] = s; }
            return id != null && byId.TryGetValue(id, out var d) ? d : null;
        }
        internal static TreeDef TreeOf(string id) => Trees.FirstOrDefault(t => t.Node(id) != null);
    }

    internal static class Skills
    {
        internal enum Who { Jeder, NurHost }
        private const string SaveKey = "LethalFlow_Skills", Section = "Skill-Tree";
        internal const string ModeKey = "LethalFlow_SkillTreeAn";   // 0.73.3: An/Aus fest pro Spielstand
        internal static ConfigEntry<bool> CfgOn;
        internal static ConfigEntry<Who> CfgTeamBuy;
        internal static ConfigEntry<int> CfgFiredBack;
        internal enum ResetWhen { NurImOrbit, Jederzeit, Aus }
        internal static ConfigEntry<ResetWhen> CfgResetWhen;   // 0.80: Skill-Tree zurücksetzen (Wunsch Mitspieler)
        internal static ConfigEntry<int> CfgResetBack;

        // ---- Stand (Host = Wahrheit, Clients = Kopie vom Host) ----
        private static int ppEarned, tpEarned, awardedQuota = -1;
        private static readonly Dictionary<string, int> team = new Dictionary<string, int>();
        private static readonly Dictionary<string, Dictionary<string, int>> personal = new Dictionary<string, Dictionary<string, int>>();
        private static bool haveState;          // Client: Stand vom Host erhalten
        private static string loadedFile;       // Host: aus welcher Speicherdatei
        private static string loadedSession;    // Host: für welche Lobby (SaveSlot.Session)
        private static bool closing;            // Host: Lobby wird beendet, das Spiel speichert aber noch
        internal static event Action Changed;   // Anzeige neu zeichnen
        /// <summary>0.71: Host – ein Spieler (Client-Id) hat Skill id auf Stufe lv gekauft.</summary>
        internal static event Action<ulong, string, int> Bought;
        internal static string LastNote = "";   // letzte Antwort des Hosts (z. B. „Zu wenig Punkte“)
        private static bool installed;


        internal static void Install()
        {
            if (installed) return;
            installed = true;
            CfgOn = LethalFlowPlugin.Cfg.Bind(Section, "Aktiv", true, "HOST-Einstellung für NEUE Spielstände (Haken im Host-Fenster). An = Fähigkeiten müssen im Skill-Tree freigeschaltet werden. Aus = Klassik-Modus, alles frei außer „Der Zurückgelassene“. Ab 0.73.3 wird der Wert beim ersten Laden eines Spielstands dort fest gespeichert und gilt danach nur noch für neue Spielstände.");
            CfgTeamBuy = LethalFlowPlugin.Cfg.Bind(Section, "Team-Skills kaufen", Who.Jeder, "HOST-Einstellung. Wer Team-Punkte ausgeben darf: Jeder oder NurHost.");
            CfgFiredBack = LethalFlowPlugin.Cfg.Bind(Section, "Team-Punkte zurück beim Feuern (%)", 50, new ConfigDescription("HOST-Einstellung. Beim Feuern wird der Team-Baum zurückgesetzt, so viel Prozent der ausgegebenen Team-Punkte gibt es zurück. Persönliche Skills bleiben.", new AcceptableValueRange<int>(0, 100)));
            CfgResetWhen = LethalFlowPlugin.Cfg.Bind(Section, "Zurücksetzen erlaubt", ResetWhen.NurImOrbit, "HOST-Einstellung (0.80). Wann man im Skill-Tree ZURÜCKSETZEN darf, um Punkte neu zu verteilen: NurImOrbit (Schiff im All), Jederzeit oder Aus. Den Team-Baum setzt nur der Host zurück.");
            CfgResetBack = LethalFlowPlugin.Cfg.Bind(Section, "Zurücksetzen Rückgabe (%)", 100, new ConfigDescription("HOST-Einstellung (0.80). So viel Prozent der ausgegebenen Punkte gibt es beim Zurücksetzen zurück.", new AcceptableValueRange<int>(0, 100)));
            HostSync.Register("skills.on", () => HostOn ? 1f : 0f, 0f);
            HostSync.Register("skills.reset", () => (float)(int)CfgResetWhen.Value, 0f);
            HostSync.Register("skills.resetback", () => CfgResetBack.Value, 100f);

            Messages.On("skill.state", r =>
            {
                r.ReadValueSafe(out string s); Parse(s); haveState = true;
                // 0.87.1: Diagnose für "Konten bleiben stehen" bei Mitspielern
                var k = LocalKey;
                LethalFlowPlugin.Log.LogInfo($"Skill-Tree: Stand vom Host (TP {TP}, PP {PP(k)}, eigener Eintrag {(k != null && personal.ContainsKey(k) ? "ja" : "nein")}, Schlüssel {k}).");
                Fire();
            });
            Messages.On("skill.note", r => { r.ReadValueSafe(out string s); Note(s); });
            Messages.On("skill.sold", r => BuySound());
            Messages.On("skill.tip", r => { r.ReadValueSafe(out string s); Tip(L.T("Skill-Tree", "Skill tree"), s); });
            Messages.OnHost("skill.hello", (sender, r) => SendState(sender));
            Messages.OnHost("skill.buy", (sender, r) => { r.ReadValueSafe(out string id); HostBuy(sender, id); });
            Messages.OnHost("skill.reset", (sender, r) => { r.ReadValueSafe(out bool tm); HostReset(sender, tm); });
            Messages.OnReset += () =>
            {
                haveState = false;
                // Beim Host speichert das Spiel erst nach diesem Aufruf: Stand behalten, SaveHook räumt danach auf
                if (HostSync.IsHost && loadedFile != null) closing = true;
                else Unload();
            };

            var h = LethalFlowPlugin.H;
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), "ConnectClientToPlayerObject"), postfix: new HarmonyMethod(typeof(Skills), nameof(Joined)));
            h.Patch(AccessTools.Method(typeof(GameNetworkManager), "SaveGameValues"), postfix: new HarmonyMethod(typeof(Skills), nameof(SaveHook)));
            h.Patch(AccessTools.Method(typeof(GameNetworkManager), "ResetSavedGameValues"), postfix: new HarmonyMethod(typeof(Skills), nameof(Fired)));
            h.Patch(AccessTools.Method(typeof(DepositItemsDesk), "SellAndDisplayItemProfits"), postfix: new HarmonyMethod(typeof(Skills), nameof(Sold)));
            try { BodySkills.Install(); } catch (Exception e) { LethalFlowPlugin.Log.LogError("Skill-Tree Körper: " + e); }
            try { ThickSkin.Install(); } catch (Exception e) { LethalFlowPlugin.Log.LogError("Skill-Tree Dickes Fell: " + e); }
            try { WeaponSkills.Install(); } catch (Exception e) { LethalFlowPlugin.Log.LogError("Skill-Tree Waffen: " + e); }
            try { GearSkills.Install(); } catch (Exception e) { LethalFlowPlugin.Log.LogError("Skill-Tree Ausrüstung: " + e); }
            try { TeleportKeep.Install(); } catch (Exception e) { LethalFlowPlugin.Log.LogError("Skill-Tree Teleporter: " + e); }
            try { EconomySkills.Install(); } catch (Exception e) { LethalFlowPlugin.Log.LogError("Skill-Tree Firma: " + e); }
            try { SkillToggle.Install(); } catch (Exception e) { LethalFlowPlugin.Log.LogError("Skill-Tree Haken: " + e); }
            try { TeamSkills.Install(); } catch (Exception e) { LethalFlowPlugin.Log.LogError("Skill-Tree Team: " + e); }
            LethalFlowPlugin.Log.LogInfo($"Skill-Tree: {SkillTreeData.Pool.Length} Skills in {SkillTreeData.Trees.Length} Bäumen (Entwurf {SkillTreeData.DesignVersion}).");
        }

        // ================= Abfragen für Module =================

        /// <summary>Gilt der Skill-Tree in dieser Runde? (Host-Einstellung; ohne Host-Antwort: Klassik)</summary>
        internal static bool Active => installed && HostSync.GetBool("skills.on");

        /// <summary>Stufe des Skills für den lokalen Spieler (Team: für alle). Klassik-Modus = Maximum.</summary>
        internal static int Level(string id) => Level(id, LocalKey);

        internal static int Level(string id, PlayerControllerB p) => Level(id, KeyOf(p));

        internal static bool Has(string id) => Level(id) > 0;

        /// <summary>0.71: Darf etwas zu diesem Skill angezeigt werden (Befehlslisten, Hilfe, Tasten, Menü)?
        /// Klassik = immer. "a,b" = einer reicht. "!" = im Skill-Tree-Modus nie (z. B. Inventar-Platz 8/9).</summary>
        internal static bool Visible(string skill)
        {
            if (string.IsNullOrEmpty(skill) || !Active) return true;
            foreach (var id in skill.Split(','))
            {
                var x = id.Trim();
                if (x == "!") continue;
                if (Has(x)) return true;
            }
            return false;
        }
        internal static bool Has(string id, PlayerControllerB p) => Level(id, p) > 0;

        /// <summary>Wert je Stufe: values[0] = ohne Skill, values[n] = Stufe n.</summary>
        internal static float Value(string id, params float[] values) => Pick(Level(id), values);
        internal static float Value(string id, PlayerControllerB p, params float[] values) => Pick(Level(id, p), values);
        private static float Pick(int lv, float[] v) => v.Length == 0 ? 0f : v[Mathf.Clamp(lv, 0, v.Length - 1)];

        private static int Level(string id, string who)
        {
            var d = SkillTreeData.Get(id);
            if (d == null) return 0;
            if (!Active) return d.Id == "NEU-9" ? 0 : d.Max;   // Klassik: alles frei außer "Der Zurückgelassene"
            return RawLevel(d, who);
        }

        /// <summary>0.73.3: Stufe für die Anzeige im Skill-Tree. Klassik-Modus = alles voll freigeschaltet
        /// (nicht ausgegraut), nur "Der Zurückgelassene" (NEU-9) bleibt zu.</summary>
        internal static int ShownLevel(SkillDef d, string who)
        {
            if (d == null) return 0;
            if (!Active) return d.Id == "NEU-9" ? 0 : d.Max;
            return RawLevel(d, who);
        }

        /// <summary>Gekaufte Stufe ohne Klassik-Regel.</summary>
        internal static int RawLevel(SkillDef d, string who)
        {
            var t = SkillTreeData.TreeOf(d.Id);
            var n = t?.Node(d.Id);
            if (n != null && n.Start) return d.Max;
            if (d.Team) return team.TryGetValue(d.Id, out var lv) ? lv : 0;
            if (who == null || !personal.TryGetValue(who, out var m)) return 0;
            return m.TryGetValue(d.Id, out var pl) ? pl : 0;
        }

        // ================= Punkte =================
        internal static int PP(string who) => SkillTreeData.StartPP + ppEarned - Spent(who != null && personal.TryGetValue(who, out var m) ? m : null);
        internal static int TP => SkillTreeData.StartTP + tpEarned - Spent(team);
        internal static int QuotaNo => TimeOfDay.Instance != null ? TimeOfDay.Instance.timesFulfilledQuota + 1 : 1;
        internal static bool HaveState => HostSync.IsHost || haveState;

        private const string LossKey = "LF-VERLUST";
        private static int Spent(Dictionary<string, int> m)
        {
            if (m == null) return 0;
            int s = 0;
            foreach (var kv in m)
            {
                if (kv.Key == LossKey) { s += kv.Value; continue; }   // 0.80: beim Zurücksetzen verfallene Punkte
                var d = SkillTreeData.Get(kv.Key);
                if (d == null) continue;
                for (int i = 0; i < kv.Value && i < d.Costs.Length; i++) s += d.Costs[i];
            }
            return s;
        }

        // ================= Spieler =================
        internal static string KeyOf(PlayerControllerB p)
        {
            if (p == null) return null;
            return p.playerSteamId != 0 ? p.playerSteamId.ToString() : "n:" + p.playerUsername;
        }
        internal static string LocalKey => KeyOf(StartOfRound.Instance != null ? StartOfRound.Instance.localPlayerController : GameNetworkManager.Instance?.localPlayerController);

        private static PlayerControllerB PlayerOfClient(ulong clientId)
        {
            var sor = StartOfRound.Instance;
            if (sor == null) return null;
            if (sor.ClientPlayerList.TryGetValue(clientId, out int idx) && idx >= 0 && idx < sor.allPlayerScripts.Length) return sor.allPlayerScripts[idx];
            return sor.allPlayerScripts.FirstOrDefault(x => x != null && x.actualClientId == clientId && x.isPlayerControlled);
        }

        // ================= Zustand für die Anzeige =================
        internal enum State { Owned, Locked, Buyable, Expensive }

        internal static bool ReqOk(TreeDef t, TreeNode n, string who)
        {
            var p = t.Preds(n.Skill).ToList();
            if (p.Count == 0) return true;
            Func<string, bool> own = x => { var d = SkillTreeData.Get(x); return d != null && RawLevel(d, who) > 0; };
            return p.Any(own);   // 0.72: für alle Skills reicht EIN freigeschalteter Vorgänger
        }

        internal static State StateOf(TreeDef t, TreeNode n, string who)
        {
            var d = SkillTreeData.Get(n.Skill);
            int lv = ShownLevel(d, who);
            if (lv >= d.Max) return State.Owned;
            if (!Active) return State.Locked;   // 0.73.3: Klassik – nur NEU-9 landet hier
            if (!ReqOk(t, n, who)) return State.Locked;
            int cost = lv < d.Costs.Length ? d.Costs[lv] : 0;
            return cost <= (t.Team ? TP : PP(who)) ? State.Buyable : State.Expensive;
        }

        /// <summary>Geheimer Baum: gesperrte Knoten ohne erreichbaren Vorgänger zeigen „???????“.</summary>
        internal static bool Hidden(TreeDef t, TreeNode n, string who)
        {
            if (!t.Secret || StateOf(t, n, who) != State.Locked) return false;
            return !t.Preds(n.Skill).Any(p =>
            {
                var d = SkillTreeData.Get(p);
                if (d != null && ShownLevel(d, who) > 0) return true;
                var pn = t.Node(p);
                return pn != null && ReqOk(t, pn, who);
            });
        }

        // ================= Kaufen =================
        /// <summary>Lokaler Spieler will kaufen (Host direkt, Client fragt den Host).</summary>
        internal static void Buy(string id)
        {
            if (HostSync.IsHost) { HostBuy(NetworkManager.ServerClientId, id); return; }
            Messages.SendToHost("skill.buy", 8 + id.Length * 4, w => w.WriteValueSafe(id));
            LastNote = "Anfrage an den Host geschickt …";
            Fire();
        }

        private static void HostBuy(ulong sender, string id)
        {
            if (!HostSync.IsHost) return;
            var p = PlayerOfClient(sender);
            string who = KeyOf(p), err = TryBuy(id, who, sender == NetworkManager.ServerClientId);
            var d = SkillTreeData.Get(id);
            if (err != null) { Reply(sender, err); return; }
            int lv = RawLevel(d, who);
            if (sender == NetworkManager.ServerClientId) BuySound();
            else Messages.SendToClient(sender, "skill.sold", 8, w => w.WriteValueSafe((byte)0));
            Reply(sender, L.T($"Freigeschaltet: {d.Name}", $"Unlocked: {SkillEn.Name(d)}") + (d.Max > 1 ? L.T($" (Stufe {lv})", $" (level {lv})") : ""));
            if (d.Team)
            {
                Announce(L.T($"{(p != null ? p.playerUsername : "Jemand")} hat für das Team „{d.Name}“ freigeschaltet.", $"{(p != null ? p.playerUsername : "Someone")} unlocked \"{SkillEn.Name(d)}\" for the team."), sender);
            }
            LethalFlowPlugin.Log.LogInfo($"Skill-Tree: {(p != null ? p.playerUsername : who)} kauft {d.Id} {d.Name} → Stufe {lv}.");
            Broadcast();
            try { Bought?.Invoke(sender, d.Id, lv); } catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Skill-Tree Kauf-Folge: " + e.Message); }
        }

        /// <summary>Kauf-Ton des Terminal-Shops, nur beim Käufer.</summary>
        private static void BuySound()
        {
            try
            {
                var t = UnityEngine.Object.FindObjectOfType<Terminal>();
                var ui = HUDManager.Instance != null ? HUDManager.Instance.UIAudio : null;
                if (t == null || ui == null || t.syncedAudios == null || t.syncedAudios.Length == 0) return;
                int i = BuyClip(t);
                ui.PlayOneShot(t.syncedAudios[i >= 0 && i < t.syncedAudios.Length ? i : 0]);
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Skill-Tree Kauf-Ton: " + e.Message); }
        }

        /// <summary>Welchen Ton der Shop beim bestätigten Kauf spielt (steht am Terminal-Knoten).</summary>
        private static int BuyClip(Terminal t)
        {
            foreach (var kw in t.terminalNodes.allKeywords)
            {
                if (kw == null || kw.word != "buy" || kw.compatibleNouns == null) continue;
                foreach (var cn in kw.compatibleNouns)
                    foreach (var o in cn?.result?.terminalOptions ?? new CompatibleNoun[0])
                        if (o?.result != null && o.result.buyItemIndex >= 0 && o.result.playSyncedClip >= 0) return o.result.playSyncedClip;
            }
            return 0;
        }

        private static string TryBuy(string id, string who, bool isHost)
        {
            var d = SkillTreeData.Get(id);
            var t = SkillTreeData.TreeOf(id);
            if (d == null || t == null) return L.T("Unbekannter Skill.", "Unknown skill.");
            if (!HostOn) return L.T("Der Skill-Tree ist in diesem Spielstand aus (Klassik-Modus).", "The skill tree is off in this save (classic mode).");
            if (!d.Team && who == null) return L.T("Spieler nicht gefunden.", "Player not found.");
            if (d.Team && CfgTeamBuy.Value == Who.NurHost && !isHost) return L.T("Team-Skills kauft bei diesem Host nur der Host.", "With this host only the host buys team skills.");
            var n = t.Node(id);
            int lv = RawLevel(d, who);
            if (lv >= d.Max) return L.T("Schon ganz freigeschaltet.", "Already fully unlocked.");
            if (!ReqOk(t, n, who)) return L.T("Erst die Skills davor freischalten.", "Unlock the skills before it first.");
            int cost = lv < d.Costs.Length ? d.Costs[lv] : 0;
            int have = d.Team ? TP : PP(who);
            if (cost > have) return L.T($"Zu wenig Punkte ({have} von {cost}).", $"Not enough points ({have} of {cost}).");
            var m = d.Team ? team : (personal.TryGetValue(who, out var pm) ? pm : personal[who] = new Dictionary<string, int>());
            m[id] = lv + 1;
            return null;
        }

        private static void Reply(ulong client, string text)
        {
            if (client == NetworkManager.ServerClientId) { Note(text); return; }
            Messages.SendToClient(client, "skill.note", 8 + text.Length * 4, w => w.WriteValueSafe(text));
        }

        private static void Note(string text) { LastNote = text ?? ""; Fire(); }

        /// <summary>Kurze Meldung oben rechts bei allen (außer dem Käufer, der sieht sie im Menü).</summary>
        private static void Announce(string text, ulong except)
        {
            if (except != NetworkManager.ServerClientId) Tip(L.T("Skill-Tree", "Skill tree"), text);
            Messages.SendToClients("skill.tip", 8 + text.Length * 4, w => w.WriteValueSafe(text));
        }

        private static void Tip(string head, string body)
        {
            try { HUDManager.Instance?.DisplayTip(head, body); } catch { }
        }

        // ================= 0.80: Zurücksetzen / Punkte neu verteilen =================
        private static ResetWhen RWhen => (ResetWhen)Mathf.RoundToInt(HostSync.IsHost ? (float)(int)CfgResetWhen.Value : HostSync.Get("skills.reset"));
        private static int RBack => Mathf.Clamp(Mathf.RoundToInt(HostSync.IsHost ? CfgResetBack.Value : HostSync.Get("skills.resetback")), 0, 100);

        /// <summary>Warum gerade nicht zurückgesetzt werden darf (null = erlaubt). Läuft beim Host und zur Anzeige beim Client.</summary>
        internal static string ResetBlocked(bool teamTree, bool isHost = true)
        {
            if (!Active) return L.T("Klassik-Modus: nichts zum Zurücksetzen.", "Classic mode: nothing to reset.");
            var w = RWhen;
            if (w == ResetWhen.Aus) return L.T("Zurücksetzen ist bei diesem Host aus.", "Resetting is off with this host.");
            var sor = StartOfRound.Instance;
            if (w == ResetWhen.NurImOrbit && (sor == null || !sor.inShipPhase)) return L.T("Zurücksetzen geht nur im Orbit (Schiff im All).", "Resetting only works in orbit (ship in space).");
            if (teamTree && !(HostSync.IsHost && isHost)) return L.T("Den Team-Baum setzt nur der Host zurück.", "Only the host resets the team tree.");
            return null;
        }

        /// <summary>So viele Punkte kämen zurück (Anzeige).</summary>
        internal static int ResetRefund(bool teamTree)
        {
            var k = LocalKey;
            int spent = teamTree ? Spent(team) : Spent(k != null && personal.TryGetValue(k, out var m) ? m : null);
            return Mathf.RoundToInt(spent * RBack / 100f);
        }

        /// <summary>Lokaler Spieler will seinen Baum (oder als Host den Team-Baum) zurücksetzen.</summary>
        internal static void ResetTree(bool teamTree)
        {
            if (HostSync.IsHost) { HostReset(NetworkManager.ServerClientId, teamTree); return; }
            Messages.SendToHost("skill.reset", 8, w => w.WriteValueSafe(teamTree));
            LastNote = L.T("Anfrage an den Host geschickt …", "Request sent to the host …");
            Fire();
        }

        private static void HostReset(ulong sender, bool teamTree)
        {
            if (!HostSync.IsHost) return;
            EnsureLoaded();
            bool fromHost = sender == NetworkManager.ServerClientId;
            string err = ResetBlocked(teamTree, fromHost);
            var p = PlayerOfClient(sender);
            string who = KeyOf(p);
            if (err == null && !teamTree && who == null) err = L.T("Spieler nicht gefunden.", "Player not found.");
            if (err != null) { Reply(sender, err); return; }
            int pct = RBack;
            if (teamTree)
            {
                int spent = Spent(team), back = Mathf.RoundToInt(spent * pct / 100f);
                team.Clear();
                tpEarned -= spent - back;   // TP = Start + verdient - ausgegeben; nicht zurückgegebener Teil verfällt
                Reply(sender, L.T($"Team-Baum zurückgesetzt: {back} TP zurück.", $"Team tree reset: {back} TP back."));
                Announce(L.T("Der Host hat den Team-Baum zurückgesetzt. Team-Punkte können neu verteilt werden.", "The host reset the team tree. Team points can be spent again."), sender);
                LethalFlowPlugin.Log.LogInfo($"Skill-Tree: Team-Baum zurückgesetzt, {back} von {spent} TP zurück.");
            }
            else
            {
                personal.TryGetValue(who, out var m);
                int spent = Spent(m), back = Mathf.RoundToInt(spent * pct / 100f);
                // persönliche Punkte sind für alle gleich verdient (ppEarned) -> Verlust als „Rest“-Eintrag merken
                var nm = new Dictionary<string, int>();
                if (spent - back > 0) nm[LossKey] = spent - back;
                personal[who] = nm;
                Reply(sender, L.T($"Dein Baum ist zurückgesetzt: {back} PP zurück.", $"Your tree is reset: {back} PP back."));
                LethalFlowPlugin.Log.LogInfo($"Skill-Tree: {(p != null ? p.playerUsername : who)} setzt den persönlichen Baum zurück, {back} von {spent} PP zurück.");
            }
            Save();
            Broadcast();
        }

        // ================= Punkte-Regel: Quote an der Firma erreicht =================
        public static void Sold()
        {
            try
            {
                if (!HostSync.IsHost || !HostOn) return;
                var tod = TimeOfDay.Instance;
                if (tod == null || tod.quotaFulfilled < tod.profitQuota || awardedQuota == tod.timesFulfilledQuota) return;
                EnsureLoaded();
                awardedQuota = tod.timesFulfilledQuota;
                ppEarned += SkillTreeData.PPQuote;
                tpEarned += SkillTreeData.TPQuote;
                LethalFlowPlugin.Log.LogInfo($"Skill-Tree: Quote {awardedQuota + 1} erreicht → +{SkillTreeData.PPQuote} PP für jeden, +{SkillTreeData.TPQuote} TP fürs Team.");
                Broadcast();
                string msg = L.T($"Quote erreicht! +{SkillTreeData.PPQuote} Persönlich für jeden, +{SkillTreeData.TPQuote} Team. Ausgeben im Menü Modify Flow -> Skill-Tree.", $"Quota met! +{SkillTreeData.PPQuote} Personal for everyone, +{SkillTreeData.TPQuote} Team. Spend them in the menu Modify Flow -> Skill tree.");
                Tip(L.T("Neue Skill-Punkte", "New skill points"), msg);
                Messages.SendToClients("skill.tip", 8 + msg.Length * 4, w => w.WriteValueSafe(msg));
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Skill-Tree Punkte: " + e.Message); }
        }

        // ================= Gefeuert =================
        public static void Fired()
        {
            try
            {
                if (!HostSync.IsHost) return;
                EnsureLoaded();
                int spent = Spent(team), avail = TP;
                int back = Mathf.RoundToInt(spent * Mathf.Clamp(CfgFiredBack.Value, 0, 100) / 100f);
                team.Clear();
                tpEarned = avail + back - SkillTreeData.StartTP;
                awardedQuota = -1;
                Save();
                Broadcast();
                LethalFlowPlugin.Log.LogInfo($"Skill-Tree: gefeuert → Team-Baum zurückgesetzt, {back} von {spent} TP zurück.");
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Skill-Tree Feuern: " + e.Message); }
        }

        // ================= Netz =================
        public static void Joined()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null) return;
            if (nm.IsServer) { EnsureLoaded(); Fire(); return; }
            Messages.SendToHost("skill.hello", 4, w => w.WriteByte(1));
        }

        private static void SendState(ulong client)
        {
            if (!HostSync.IsHost) return;
            EnsureLoaded();
            var s = Serialize();
            Messages.SendToClient(client, "skill.state", 16 + s.Length * 4, w => w.WriteValueSafe(s));
        }

        private static void Broadcast()
        {
            var s = Serialize();
            Messages.SendToClients("skill.state", 16 + s.Length * 4, w => w.WriteValueSafe(s));
            Fire();
            HostSync.Push();   // Team-Skills ändern Host-Werte (HostSync.Override) → an alle
        }

        private static void Fire() { try { Changed?.Invoke(); } catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Skill-Tree Anzeige: " + e.Message); } }

        // ================= Speichern (nur Host, im Spielstand) =================
        private static string File => GameNetworkManager.Instance != null ? GameNetworkManager.Instance.currentSaveFileName : null;

        // 0.73.3: Skill-Tree an/aus wird beim ersten Laden eines Spielstands festgeschrieben und gilt dann für immer
        // in diesem Spielstand (kein Hin-und-her-Springen). Der Haken im Host-Fenster ist nur bei neuen Spielständen änderbar.
        private static bool modeLoaded, modeOn;

        /// <summary>Host: gilt der Skill-Tree? Im Spiel = Wert des Spielstands, sonst (Menü) die Einstellung.</summary>
        internal static bool HostOn
        {
            get
            {
                if (CfgOn == null) return false;
                if (StartOfRound.Instance != null && HostSync.IsHost) { EnsureLoaded(); if (modeLoaded) return modeOn; }
                return CfgOn.Value;
            }
        }

        /// <summary>Menü: fester Wert eines Spielstands (null = neu oder noch ohne Wert, Haken frei).</summary>
        internal static bool? SavedMode(string file)
        {
            try
            {
                if (string.IsNullOrEmpty(file) || !ES3.FileExists(file)) return null;
                return ES3.KeyExists(ModeKey, file) ? ES3.Load(ModeKey, file, true) : (bool?)null;   // alter Spielstand ohne Wert: noch wählbar, wird beim nächsten Laden festgeschrieben
            }
            catch { return null; }
        }

        private static void EnsureLoaded()
        {
            if (!HostSync.IsHost) return;
            var f = File;
            var session = SaveSlot.Session;
            if (string.IsNullOrEmpty(f) || (f == loadedFile && session == loadedSession)) return;
            loadedFile = f;
            loadedSession = session;
            closing = false;
            Clear();
            try
            {
                if (ES3.KeyExists(ModeKey, f)) modeOn = ES3.Load(ModeKey, f, true);
                else { modeOn = CfgOn.Value; ES3.Save(ModeKey, modeOn, f); }
                modeLoaded = true;
                LethalFlowPlugin.Log.LogInfo($"Skill-Tree: in diesem Spielstand {(modeOn ? "AN" : "AUS (Klassik)")} (fest).");
            }
            catch (Exception e) { modeLoaded = false; LethalFlowPlugin.Log.LogWarning("Skill-Tree Modus: " + e.Message); }
            try
            {
                Parse(ES3.Load(SaveKey, f, ""));
                LethalFlowPlugin.Log.LogInfo($"Skill-Tree geladen ({f}): {team.Count} Team-Skills, {personal.Count} Spieler, TP {TP}.");
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Skill-Tree laden: " + e.Message); }
        }

        /// <summary>Skills zusammen mit Credits und Quote speichern, auch beim Beenden im Orbit.</summary>
        public static void SaveHook()
        {
            if (!HostSync.IsHost) return;
            if (SaveSlot.ProgressSaved && loadedSession == SaveSlot.Session) Save();
            if (closing) Unload();
        }

        private static void Unload() { Clear(); loadedFile = loadedSession = null; modeLoaded = closing = false; }

        private static void Save()
        {
            try { if (!string.IsNullOrEmpty(loadedFile) && loadedFile == File) ES3.Save(SaveKey, Serialize(), loadedFile); }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Skill-Tree speichern: " + e.Message); }
        }

        private static void Clear() { team.Clear(); personal.Clear(); ppEarned = tpEarned = 0; awardedQuota = -1; LastNote = ""; }

        // Format: Zeilen. "v1", "pp=3", "tp=3", "aq=0", "T=ID:1,ID:2", "P.<spieler>=ID:1,…"
        private static string Serialize()
        {
            var sb = new StringBuilder("v1\n");
            sb.Append("pp=").Append(ppEarned).Append('\n').Append("tp=").Append(tpEarned).Append('\n').Append("aq=").Append(awardedQuota).Append('\n');
            sb.Append("T=").Append(Join(team)).Append('\n');
            foreach (var kv in personal) sb.Append("P.").Append(kv.Key.Replace("=", "").Replace("\n", "")).Append('=').Append(Join(kv.Value)).Append('\n');
            return sb.ToString();
        }

        private static string Join(Dictionary<string, int> m) => string.Join(",", m.Where(kv => kv.Value > 0).Select(kv => kv.Key + ":" + kv.Value));

        private static void Parse(string s)
        {
            Clear();
            if (string.IsNullOrEmpty(s)) return;
            foreach (var line in s.Split('\n'))
            {
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line.Substring(0, eq), v = line.Substring(eq + 1);
                if (k == "pp") int.TryParse(v, out ppEarned);
                else if (k == "tp") int.TryParse(v, out tpEarned);
                else if (k == "aq") int.TryParse(v, out awardedQuota);
                else if (k == "T") Fill(team, v);
                else if (k.StartsWith("P.")) { var m = new Dictionary<string, int>(); Fill(m, v); personal[k.Substring(2)] = m; }
            }
        }

        private static void Fill(Dictionary<string, int> m, string v)
        {
            foreach (var part in v.Split(','))
            {
                int c = part.LastIndexOf(':');
                if (c <= 0) continue;
                string k = part.Substring(0, c);
                if (int.TryParse(part.Substring(c + 1), out int lv) && (k == LossKey || SkillTreeData.Get(k) != null)) m[k] = lv;
            }
        }

        // ================= AutoTest =================
        internal static void TestAward() { if (HostSync.IsHost) { EnsureLoaded(); ppEarned += SkillTreeData.PPQuote; tpEarned += SkillTreeData.TPQuote; Broadcast(); } }
    }
}
