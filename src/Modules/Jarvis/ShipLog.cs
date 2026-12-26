// Schiff als Sender und Speicher (eigener Code, 0.24, Plan analyse/mehrspieler-plan.md Schritt 2-4).
//
// Link (Walkie-Regel, Host-Einstellung "Nachrichten nur mit Walkie"):
//   Verbindung hat, wer in Schiffsnähe ist (wie beim Bestellen, im Gebäude nie) oder ein eingeschaltetes Walkie-Talkie dabeihat.
//   Ohne Verbindung warten eingehende Nachrichten, bis man Verbindung hat. Ausgehende kann man für später speichern,
//   sie gehen dann beim Schiff raus ("Nachricht abgeschickt!").
//
// Totenmeldungen (nur über das Schiff, Geheimnis-Regel sonst unverändert):
//   Fund: Wer lebend einer Leiche auf 3 m nahekommt, weiß, dass der Spieler tot ist (Chat "Sam tot aufgefunden.").
//   Übertragen: Kommt der Finder danach ans Schiff, gibt sein Jarvis den Fund ans Schiff (Speicher beim Host).
//   Empfangen: Wer am Schiff ist oder später hinkommt, bekommt alles Neue vom Schiff.
//   Geborgen: Kommt eine Leiche ins Schiff, merkt sich das Schiff, wer sie gebracht hat und wann.
//   Zuletzt am Schiff: jeder PC sieht die Positionen, übernimmt die Zeiten aber nur, solange er selbst am Schiff ist.
//   Beim Abflug wird alles gelöscht.

using System;
using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;
using LethalFlow.Net;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Jarvis
{
    // ---------- Verbindung ----------
    internal static class Link
    {
        private static bool Rule => HostSync.GetBool("jarvis.walkie");

        internal static bool AtShip(PlayerControllerB p) => Ship.NearShip(p);

        internal static bool Walkie(PlayerControllerB p) => Items(p).Any(i => i is WalkieTalkie w && w.isBeingUsed);

        /// <summary>0.52.1: alle getragenen Gegenstände inkl. Tab-Platz (ItemOnlySlot, seit v80 landen Walkies/Lampen dort).</summary>
        internal static IEnumerable<GrabbableObject> Items(PlayerControllerB p)
        {
            if (p == null) yield break;
            if (p.ItemSlots != null) foreach (var i in p.ItemSlots) if (i != null) yield return i;
            if (p.ItemOnlySlot != null && (p.ItemSlots == null || !p.ItemSlots.Contains(p.ItemOnlySlot))) yield return p.ItemOnlySlot;
        }

        /// <summary>Darf Nachrichten senden und empfangen.</summary>
        internal static bool Has(PlayerControllerB p) =>
            p != null && !p.isPlayerDead && !Gameplay.Shadow.ShadowWorld.InShadow(p) && (!Rule || AtShip(p) || Walkie(p));   // 1.6.0: Schattenwelt = kein Funk

        private sealed class Out { public Action Send; public bool Voice; }
        private static readonly List<Out> outbox = new List<Out>();
        private static readonly List<Action> inbox = new List<Action>();
        private static float nextOut, nextIn;

        internal static int Waiting => outbox.Count;

        /// <summary>Für später speichern. voice = Jarvis sagt beim Abschicken "Nachricht abgeschickt!".</summary>
        internal static void Queue(Action send, bool voice)
        {
            if (outbox.Count >= 10) outbox.RemoveAt(0);
            outbox.Add(new Out { Send = send, Voice = voice });
        }

        /// <summary>Eingang ohne Verbindung: wird zugestellt, sobald Verbindung da ist.</summary>
        internal static void Hold(Action deliver)
        {
            if (inbox.Count >= 20) inbox.RemoveAt(0);
            inbox.Add(deliver);
        }

        internal static void Tick(PlayerControllerB me)
        {
            if (me == null) return;
            if (me.isPlayerDead) { outbox.Clear(); inbox.Clear(); return; } // Tote senden und empfangen nichts mehr
            if (!Has(me)) return;
            float now = Time.unscaledTime;
            if (inbox.Count > 0 && now >= nextIn)
            {
                nextIn = now + 1.5f;
                var a = inbox[0]; inbox.RemoveAt(0);
                try { a(); } catch (Exception e) { LethalFlowPlugin.Log.LogWarning("[Schiff] Zustellen: " + e.Message); }
            }
            if (outbox.Count > 0 && now >= nextOut)
            {
                nextOut = now + 3.3f; // Jarvis-Nachrichten haben 3 s Sperre
                var o = outbox[0]; outbox.RemoveAt(0);
                try { o.Send(); } catch (Exception e) { LethalFlowPlugin.Log.LogWarning("[Schiff] Abschicken: " + e.Message); }
                ShipLog.Say(L.J("Nachricht abgeschickt!", "Message sent!"));
            }
        }

        internal static void Reset() { outbox.Clear(); inbox.Clear(); }
    }

    // ---------- Totenmeldungen ----------
    internal static class ShipLog
    {
        internal const ulong Nobody = ulong.MaxValue;

        internal sealed class Rec
        {
            public ulong Id; public string Name = "";
            public int FoundAt = -1; public ulong FoundBy = Nobody; public string FoundByName = "";
            public int BroughtAt = -1; public ulong BroughtBy = Nobody; public string BroughtByName = "";
            public Rec Copy() => (Rec)MemberwiseClone();
        }

        private static readonly Dictionary<ulong, Rec> hostStore = new Dictionary<ulong, Rec>();   // nur Host: Speicher des Schiffs
        private static readonly Dictionary<ulong, Rec> ship = new Dictionary<ulong, Rec>();        // letzter Stand vom Host (für Tote)
        private static readonly Dictionary<ulong, Rec> known = new Dictionary<ulong, Rec>();       // was dieser PC weiß
        private static readonly List<(ulong id, int at)> pendingUp = new List<(ulong, int)>();     // eigene Funde, noch nicht übertragen
        private static readonly Dictionary<ulong, int> seenNow = new Dictionary<ulong, int>();     // Uhrzeit zuletzt am Schiff (live)
        private static readonly Dictionary<ulong, int> seenKnown = new Dictionary<ulong, int>();   // davon übernommen, solange ich am Schiff war
        private static readonly Dictionary<ulong, ulong> holder = new Dictionary<ulong, ulong>();  // Host: wer trägt welche Leiche
        private static bool wasOrbit = true, sayUp, sayDown;
        private static float sayAt = -1f, nextTick;

        internal static void Install()
        {
            Messages.OnHost("lf.dr.up", (sender, r) =>
            {
                r.ReadValueSafe(out int n);
                bool changed = false;
                for (int i = 0; i < n && i < 64; i++)
                {
                    r.ReadValueSafe(out ulong id);
                    r.ReadValueSafe(out int at);
                    changed |= HostFound(id, at, sender);
                }
                if (changed) Broadcast();
            });
            Messages.On("lf.dr.all", r =>
            {
                r.ReadValueSafe(out int n);
                ship.Clear();
                for (int i = 0; i < n && i < 64; i++)
                {
                    var x = new Rec();
                    r.ReadValueSafe(out x.Id); r.ReadValueSafe(out x.Name);
                    r.ReadValueSafe(out x.FoundAt); r.ReadValueSafe(out x.FoundBy); r.ReadValueSafe(out x.FoundByName);
                    r.ReadValueSafe(out x.BroughtAt); r.ReadValueSafe(out x.BroughtBy); r.ReadValueSafe(out x.BroughtByName);
                    ship[x.Id] = x;
                }
            });
            Messages.OnReset += () => { ClearRound(); Link.Reset(); };
            var go = new GameObject("LethalFlow.ShipLog") { hideFlags = HideFlags.HideAndDontSave };
            Object.DontDestroyOnLoad(go);
            go.AddComponent<ShipLogBehaviour>();
        }

        private static void ClearRound()
        {
            hostStore.Clear(); ship.Clear(); known.Clear(); pendingUp.Clear(); seenNow.Clear(); seenKnown.Clear(); holder.Clear();
            sayUp = sayDown = false; sayAt = -1f;
        }

        internal static PlayerControllerB Me => GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;

        private static PlayerControllerB ById(ulong id) =>
            StartOfRound.Instance?.allPlayerScripts?.FirstOrDefault(p => p != null && p.actualClientId == id && (p.isPlayerControlled || p.isPlayerDead));

        private static string UserName(ulong id) { var p = ById(id); return p != null ? p.playerUsername ?? "" : ""; }

        // ---------- Uhrzeit ----------
        internal static string ClockText(int m) => m < 0 ? "?" : $"{Math.Min(m / 60, 24)}:{m % 60:00}";
        internal static string ClockSpoken(int m)
        {
            int h = Math.Min(m / 60, 24), min = m % 60;
            return min == 0 ? L.J($"{h} Uhr", $"{h} o'clock") : L.J($"{h} Uhr {min}", $"{h}:{min:00}");
        }

        // ---------- Schleife (alle 0,5 s) ----------
        internal static void Tick()
        {
            var me = Me;
            var nm = NetworkManager.Singleton;
            if (me == null || nm == null || (!nm.IsConnectedClient && !nm.IsServer)) return;
            Link.Tick(me);

            bool orbit = Commands.InOrbit;
            if (orbit && !wasOrbit) ClearRound(); // Abflug: Schiff vergisst alles
            wasOrbit = orbit;
            if (orbit) return;

            int clock = Commands.ClockMinutes();
            // Zuletzt am Schiff (jeder PC sieht die Positionen)
            foreach (var p in Names.Players())
                if (!p.isPlayerDead && Ship.NearShip(p)) seenNow[p.actualClientId] = clock;

            if (nm.IsServer) HostBodies(clock);

            if (me.isPlayerDead) return;

            // Fund
            foreach (var db in Object.FindObjectsOfType<DeadBodyInfo>())
            {
                if (db == null || db.deactivated || db.playerScript == null || db.playerScript == me) continue;
                Vector3 bp = db.bodyParts != null && db.bodyParts.Length > 0 && db.bodyParts[0] != null ? db.bodyParts[0].position : db.transform.position;
                if (Vector3.Distance(me.transform.position, bp) > 3f) continue;
                ulong id = db.playerScript.actualClientId;
                var k = Get(known, id);
                if (k.FoundAt >= 0) continue;
                bool news = k.BroughtAt < 0;
                k.Name = db.playerScript.playerUsername ?? ""; k.FoundAt = clock; k.FoundBy = me.actualClientId; k.FoundByName = me.playerUsername ?? "";
                pendingUp.Add((id, clock));
                if (news) Chat.Add(Mates.Display(db.playerScript) + L.J(" tot aufgefunden.", " found dead."), Jarvis.Name);
            }

            if (!Link.AtShip(me)) return;

            // Am Schiff: Zeiten übernehmen, übertragen, empfangen
            foreach (var kv in seenNow) seenKnown[kv.Key] = kv.Value;
            if (pendingUp.Count > 0)
            {
                var list = pendingUp.ToList();
                pendingUp.Clear();
                if (nm.IsServer) { bool ch = false; foreach (var (id, at) in list) ch |= HostFound(id, at, me.actualClientId); if (ch) Broadcast(); }
                else Messages.SendToHost("lf.dr.up", 8 + list.Count * 16, w => { w.WriteValueSafe(list.Count); foreach (var (id, at) in list) { w.WriteValueSafe(id); w.WriteValueSafe(at); } });
                Flag(up: true);
            }
            var src = nm.IsServer ? hostStore : ship;
            foreach (var s in src.Values.ToList())
            {
                var k = Get(known, s.Id);
                bool wasKnown = k.FoundAt >= 0 || k.BroughtAt >= 0, got = false, gotBrought = false;
                if (k.FoundAt < 0 && s.FoundAt >= 0) { k.FoundAt = s.FoundAt; k.FoundBy = s.FoundBy; k.FoundByName = s.FoundByName; got = true; }
                if (k.BroughtAt < 0 && s.BroughtAt >= 0) { k.BroughtAt = s.BroughtAt; k.BroughtBy = s.BroughtBy; k.BroughtByName = s.BroughtByName; got = gotBrought = true; }
                if (string.IsNullOrEmpty(k.Name)) k.Name = s.Name;
                if (!got) continue;
                Flag(up: false);
                string n = DisplayId(s.Id, s.Name);
                if (!wasKnown) Chat.Add(n + L.J(" tot aufgefunden.", " found dead."), "Schiff");
                else if (gotBrought) Chat.Add(n + L.J(" wurde ins Schiff gebracht.", " was brought into the ship."), "Schiff");
            }
            // Nach kurzer Pause zusammengefasst ansagen
            if (sayAt > 0f && Time.unscaledTime >= sayAt)
            {
                Say(sayUp && sayDown ? L.J("Datenübertragung.", "Data transfer.") : sayUp ? L.J("Übertragen.", "Transmitted.") : L.J("Empfangen.", "Received."));
                sayUp = sayDown = false; sayAt = -1f;
            }
        }

        private static void Flag(bool up)
        {
            if (up) sayUp = true; else sayDown = true;
            if (sayAt < 0f) sayAt = Time.unscaledTime + 1.5f;
        }

        internal static void Say(string text)
        {
            // 0.71: ohne Funk-Grundmodul kommen Schiffsmeldungen (Totenmeldung, Nachricht abgeschickt) als Chat-Zeile
            if (!Jarvis.Unlocked) { Chat.Add(text, "Schiff"); return; }
            var j = JarvisBehaviour.Instance;
            if (j != null && Jarvis.Ear != null) j.SayText(text);
        }

        private static Rec Get(Dictionary<ulong, Rec> d, ulong id)
        {
            if (!d.TryGetValue(id, out var r)) d[id] = r = new Rec { Id = id, Name = UserName(id) };
            return r;
        }

        // ---------- Host ----------
        private static bool HostFound(ulong id, int at, ulong by)
        {
            var dead = ById(id);
            if (dead == null || !dead.isPlayerDead || Commands.InOrbit) return false;
            var r = Get(hostStore, id);
            if (r.FoundAt >= 0) return false; // der erste Fund zählt
            r.FoundAt = at; r.FoundBy = by; r.FoundByName = UserName(by);
            return true;
        }

        private static void HostBodies(int clock)
        {
            bool changed = false;
            foreach (var db in Object.FindObjectsOfType<DeadBodyInfo>())
            {
                if (db == null || db.deactivated || db.playerScript == null || !db.playerScript.isPlayerDead) continue;
                ulong id = db.playerScript.actualClientId;
                var g = db.grabBodyObject;
                if (g != null && g.isHeld && g.playerHeldBy != null) holder[id] = g.playerHeldBy.actualClientId;
                bool inShip = db.isInShip || (g != null && g.isInShipRoom);
                if (!inShip) continue;
                var r = Get(hostStore, id);
                if (r.BroughtAt >= 0) continue;
                r.BroughtAt = clock;
                r.BroughtBy = holder.TryGetValue(id, out var h) ? h : Nobody;
                r.BroughtByName = r.BroughtBy == Nobody ? "" : UserName(r.BroughtBy);
                changed = true;
                LethalFlowPlugin.Log.LogInfo($"[Schiff] Leiche von {r.Name} im Schiff (gebracht von {(r.BroughtByName.Length > 0 ? r.BroughtByName : "niemandem")}).");
            }
            if (changed) Broadcast();
        }

        private static void Broadcast()
        {
            var list = hostStore.Values.Select(r => r.Copy()).ToList();
            int size = 8;
            foreach (var r in list) size += 64 + (r.Name.Length + r.FoundByName.Length + r.BroughtByName.Length) * 4;
            Messages.SendToClients("lf.dr.all", size, w =>
            {
                w.WriteValueSafe(list.Count);
                foreach (var r in list)
                {
                    w.WriteValueSafe(r.Id); w.WriteValueSafe(r.Name ?? "");
                    w.WriteValueSafe(r.FoundAt); w.WriteValueSafe(r.FoundBy); w.WriteValueSafe(r.FoundByName ?? "");
                    w.WriteValueSafe(r.BroughtAt); w.WriteValueSafe(r.BroughtBy); w.WriteValueSafe(r.BroughtByName ?? "");
                }
            });
        }

        // ---------- Abfragen ----------
        private static string DisplayId(ulong id, string fallback)
        {
            var p = ById(id);
            return p != null ? Mates.Display(p) : (string.IsNullOrEmpty(fallback) ? L.J("Unbekannt", "Unknown") : fallback);
        }

        private static string SpokenId(ulong id, string fallback)
        {
            var p = ById(id);
            return p != null ? Names.SpokenName(p) : (string.IsNullOrEmpty(fallback) ? "jemand" : Names.Speakable(fallback));
        }

        internal static bool KnownDead(PlayerControllerB p) =>
            p != null && known.TryGetValue(p.actualClientId, out var k) && (k.FoundAt >= 0 || k.BroughtAt >= 0);

        /// <summary>Jarvis: "Info Sam" / "Was ist mit Sam?" – nur das, was dieser PC weiß.</summary>
        internal static string Info(PlayerControllerB p, PlayerControllerB me)
        {
            if (Commands.InOrbit) return L.J("Wir sind im All.", "We are in space.");
            var n = Names.SpokenName(p);
            if (known.TryGetValue(p.actualClientId, out var k) && (k.FoundAt >= 0 || k.BroughtAt >= 0))
            {
                var parts = new List<string>();
                if (k.FoundAt >= 0)
                    parts.Add(k.FoundBy == me.actualClientId ? L.J($"Du hast {n} um {ClockSpoken(k.FoundAt)} gefunden.", $"You found {n} at {ClockSpoken(k.FoundAt)}.")
                                                             : L.J($"{n} wurde um {ClockSpoken(k.FoundAt)} von {SpokenId(k.FoundBy, k.FoundByName)} gefunden.", $"{n} was found at {ClockSpoken(k.FoundAt)} by {SpokenId(k.FoundBy, k.FoundByName)}."));
                if (k.BroughtAt >= 0)
                    parts.Add(k.BroughtBy == me.actualClientId ? L.J($"Du hast {n} um {ClockSpoken(k.BroughtAt)} zum Schiff gebracht.", $"You brought {n} to the ship at {ClockSpoken(k.BroughtAt)}.")
                            : k.BroughtBy == Nobody ? L.J($"{n} kam um {ClockSpoken(k.BroughtAt)} ins Schiff.", $"{n} came into the ship at {ClockSpoken(k.BroughtAt)}.")
                            : L.J($"{SpokenId(k.BroughtBy, k.BroughtByName)} hat {n} um {ClockSpoken(k.BroughtAt)} zum Schiff gebracht.", $"{SpokenId(k.BroughtBy, k.BroughtByName)} brought {n} to the ship at {ClockSpoken(k.BroughtAt)}."));
                return string.Join(" ", parts);
            }
            if (Link.AtShip(me) && !p.isPlayerDead && Ship.NearShip(p)) return L.J($"{n} ist gerade am Schiff.", $"{n} is at the ship right now.");
            if (seenKnown.TryGetValue(p.actualClientId, out var t)) return L.J($"{n} wurde das letzte Mal um {ClockSpoken(t)} am Schiff gesehen.", $"{n} was last seen at the ship at {ClockSpoken(t)}.");
            return L.J($"{n} war heute noch nicht am Schiff.", $"{n} hasn't been at the ship today.");
        }

        /// <summary>Zeile auf der Seite „Mitspieler“.</summary>
        internal static string MenuLine(PlayerControllerB p, PlayerControllerB me)
        {
            if (p == null || me == null) return "";
            if (Commands.InOrbit) return L.T("Im All", "In space");
            if (me.isPlayerDead)
            {
                // Tote sehen live, wer gestorben ist, und was das Schiff weiß
                if (p == me) return L.T("Du bist tot. Du kannst nicht schreiben.", "You are dead. You can't write.");
                if (!p.isPlayerDead) return L.T("Lebt", "Alive");
                var src = NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer ? hostStore : ship;
                if (src.TryGetValue(p.actualClientId, out var s))
                {
                    if (s.BroughtAt >= 0) return L.T($"Gestorben · Im Schiff geborgen ({ClockText(s.BroughtAt)})", $"Died · recovered in the ship ({ClockText(s.BroughtAt)})");
                    if (s.FoundAt >= 0) return L.T($"Gestorben · Gefunden ({ClockText(s.FoundAt)})", $"Died · found ({ClockText(s.FoundAt)})");
                }
                return L.T("Gestorben · noch nicht gefunden", "Died · not found yet");
            }
            if (p == me) return "";
            if (known.TryGetValue(p.actualClientId, out var k) && (k.FoundAt >= 0 || k.BroughtAt >= 0))
            {
                var line = L.T("Gestorben", "Died");
                if (k.FoundAt >= 0) line += $" · {L.T("gefunden", "found")} {ClockText(k.FoundAt)} {L.T("von", "by")} {(k.FoundBy == me.actualClientId ? L.T("dir", "you") : DisplayId(k.FoundBy, k.FoundByName))}";
                if (k.BroughtAt >= 0) line += $" · {L.T("im Schiff", "in the ship")} {ClockText(k.BroughtAt)}" + (k.BroughtBy == Nobody ? "" : $" {L.T("von", "by")} {(k.BroughtBy == me.actualClientId ? L.T("dir", "you") : DisplayId(k.BroughtBy, k.BroughtByName))}");
                return line;
            }
            if (Link.AtShip(me) && !p.isPlayerDead && Ship.NearShip(p)) return L.T("Gerade am Schiff", "At the ship right now");
            if (seenKnown.TryGetValue(p.actualClientId, out var t)) return L.T("Zuletzt am Schiff: ", "Last at the ship: ") + ClockText(t);
            return L.T("Heute noch nicht am Schiff", "Not at the ship today");
        }

        internal static void Run()
        {
            if (Time.unscaledTime < nextTick) return;
            nextTick = Time.unscaledTime + 0.5f;
            try { Tick(); } catch (Exception e) { LethalFlowPlugin.Log.LogError("[Schiff] " + e); }
        }
    }

    internal sealed class ShipLogBehaviour : MonoBehaviour
    {
        private void Update() => ShipLog.Run();
    }
}
