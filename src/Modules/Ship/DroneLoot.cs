// Drohne holt Beute (09.11.2026)
//
// Terminal "drone loot" (auch "drohne loot") oder Jarvis "Drohne, hol die Beute": Die Drohne fliegt los, holt Beute,
// die draußen auf dem Mond liegt, eins nach dem anderen (nur 1 Teil gleichzeitig, es hängt unter dem orangen Rumpf)
// und legt es an eine zufällige Stelle im Schiff. Danach das nächste, bis nichts mehr draußen liegt, dann zurück aufs Dach.
//
// Was sie holt: Schrott (isScrap) draußen, der frei herumliegt (nicht gehalten, nicht in der Tasche, nicht im Gebäude,
// nicht im Schiff, nicht im Cruiser, nicht von einem Monster gehalten).
// Was sie NICHT holt: Bienennest, Kiwi-Eier (Nest der Riesen-Kiwis liegt draußen), Leichen von Spielern,
// Werkzeug – 0.43.1: jedes davon per Host-Schalter freischaltbar, alle aus. Nie: alles auf dem Firmenmond (Verkaufstresen!).
// Keine Items: Terminal "Keine Items gefunden!", Jarvis "Die Drohne kann keine Items draußen finden!".
//
// Mehrspieler: Der Host plant jeden Flug (Wegpunkte + Zeiten in gemeinsamer Netzwerk-Uhr) und schickt ihn an alle
// ("drone.trip"). Jeder PC spielt denselben Flug ab: Drohne bewegen, Teil im selben Moment anhängen und im Schiff
// fallen lassen. Damit liegt das Teil überall an derselben Stelle, ohne dass das Teil selbst übers Netz bewegt wird.
// Startet das Schiff mitten im Flug, legt jeder PC ein hängendes Teil sofort an seinen Platz im Schiff.

using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using GameNetcodeStuff;
using LethalFlow.Net;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Ship
{
    internal static class DroneLoot
    {
        internal static ConfigEntry<float> speed;
        private const string KeyEggs = "drone.eggs", KeyHive = "drone.hive", KeyTools = "drone.tools", KeyBodies = "drone.bodies";
        private const string Key = "drone.loot", MsgReq = "drone.req", MsgTrip = "drone.trip";

        // Gemessen im Orbit (Schiff-Dump 08.11.): Tür bei x≈-5,7 (Welt) = lokal x≈-7, Mitte z≈-6,6, Boden lokal ≈0
        private static readonly Vector3 DoorIn = new Vector3(-4.2f, 1.8f, -6.6f), DoorOut = new Vector3(-10.5f, 1.8f, -6.6f), DoorHigh = new Vector3(-13.5f, 7.5f, -6.6f);
        private static readonly Vector3 Home = new Vector3(1.5f, 10.9f, -6.4f);

        private sealed class Trip
        {
            public int id;
            public ulong item;
            public Vector3[] pts;
            public double[] t;        // Ankunftszeit je Punkt (gemeinsame Uhr)
            public int pick = -1, drop = -1, after = -1;
            public Vector3 dropLocal;
            public int rotY;
            public bool picked, dropped;
            public GrabbableObject obj;
        }

        private static Trip cur;
        private static bool hostRunning, nextIssued;
        private static int tripCounter;
        private static Transform hook;
        private static Vector3 lastDir = Vector3.forward;

        internal static bool Busy => cur != null;
        internal static bool Installed;

        internal static void Install()
        {
            Installed = true;
            var c = LethalFlowPlugin.Cfg;
            var on = c.Bind("Drohne", "Beute holen erlaubt", true, "HOST-Einstellung: Terminal 'drone loot' und Jarvis 'Drohne, hol die Beute' schicken die Drohne los.");
            speed = c.Bind("Drohne", "Fluggeschwindigkeit (m/s)", 10f, new ConfigDescription("HOST-Einstellung: Wie schnell die Drohne draußen fliegt. Im Schiff und beim Aufnehmen fliegt sie langsamer.", new AcceptableValueRange<float>(3f, 30f)));
            HostSync.Register(Key, () => on.Value ? 1f : 0f, 1f);
            // 0.43.1: Sonderfälle einzeln freischaltbar, alle standardmäßig AUS (Host bestimmt für alle)
            var eggs = c.Bind("Drohne", "Kiwi-Eier holen", false, "HOST-Einstellung: Die Drohne holt auch Eier aus dem Kiwi-Nest. Achtung: Der Vogel sucht seine Eier und kommt ins Schiff.");
            var hive = c.Bind("Drohne", "Bienennest holen", false, "HOST-Einstellung: Die Drohne holt auch Bienennester. Achtung: Die Bienen suchen ihr Nest und verteidigen es dann im Schiff.");
            var tools = c.Bind("Drohne", "Werkzeug holen", false, "HOST-Einstellung: Die Drohne holt auch Ausrüstung (Schaufel, Lampe, Walkie …), die draußen liegt, nicht nur Beute.");
            var bodies = c.Bind("Drohne", "Leichen holen", false, "HOST-Einstellung: Die Drohne holt auch Leichen von Spielern ins Schiff.");
            HostSync.Register(KeyEggs, () => eggs.Value ? 1f : 0f, 0f);
            HostSync.Register(KeyHive, () => hive.Value ? 1f : 0f, 0f);
            HostSync.Register(KeyTools, () => tools.Value ? 1f : 0f, 0f);
            HostSync.Register(KeyBodies, () => bodies.Value ? 1f : 0f, 0f);

            Messages.OnHost(MsgReq, (sender, r) => HostStart());
            Messages.On(MsgTrip, ReadTrip);
            Messages.OnReset += () => { cur = null; hostRunning = false; };

            Term.TerminalPlus.AddCommand("Drohne holt Beute von draußen", t => TerminalCmd(), "drone loot", "drohne loot", "drone hol", "drohne hol");
            Term.TerminalPlus.SkillOf("drone loot", "SCH-6");   // 0.71
        }

        // ---------- Auswahl ----------
        private static readonly HashSet<GrabbableObject> hives = new HashSet<GrabbableObject>();
        private static float hivesAt = -10f;

        internal static bool IsHive(GrabbableObject g)
        {
            if (Time.unscaledTime - hivesAt > 2f)
            {
                hivesAt = Time.unscaledTime;
                hives.Clear();
                foreach (var b in Object.FindObjectsOfType<RedLocustBees>()) if (b != null && b.hive != null) hives.Add(b.hive);
            }
            if (hives.Contains(g)) return true;
            var n = g.itemProperties != null ? g.itemProperties.itemName : null;
            return n != null && n.ToLowerInvariant().Contains("hive");
        }

        private static bool Valid(StartOfRound sor, GrabbableObject g)
        {
            if (g == null || !g.gameObject.activeInHierarchy || g.itemProperties == null) return false;
            bool body = g is RagdollGrabbableObject;
            if (body) { if (!HostSync.GetBool(KeyBodies)) return false; }
            else if (!g.itemProperties.isScrap && !HostSync.GetBool(KeyTools)) return false;
            if (!g.grabbable || g.isHeld || g.isPocketed || g.isHeldByEnemy || g.playerHeldBy != null || g.deactivated) return false;
            if (g.isInShipRoom || g.isInElevator || g.isInFactory || g.transform.position.y < -80f) return false;
            if (g is KiwiBabyItem && !HostSync.GetBool(KeyEggs)) return false;
            if (IsHive(g) && !HostSync.GetBool(KeyHive)) return false;
            var no = g.NetworkObject;
            if (no == null || !no.IsSpawned) return false;
            // Frei liegend: Eltern = nichts, Props-Container oder Schrott-Container (nicht Cruiser, Tresen, Möbel ...)
            var p = g.transform.parent;
            if (!body && p != null && p != sor.propsContainer && (RoundManager.Instance == null || p != RoundManager.Instance.spawnedScrapContainer)) return false;
            if (sor.shipBounds != null && sor.shipBounds.bounds.Contains(g.transform.position)) return false;
            return true;
        }

        private static List<GrabbableObject> Candidates(StartOfRound sor)
        {
            var list = new List<GrabbableObject>();
            if (sor == null || sor.elevatorTransform == null) return list;
            Vector3 s = sor.elevatorTransform.position;
            foreach (var g in Object.FindObjectsOfType<GrabbableObject>())
                if (Valid(sor, g) && (cur == null || g.NetworkObjectId != cur.item)) list.Add(g);
            list.Sort((a, b) => (a.transform.position - s).sqrMagnitude.CompareTo((b.transform.position - s).sqrMagnitude));
            return list;
        }

        // ---------- Befehle ----------
        internal static string NoItemsSpoken => L.J("Die Drohne kann keine Items draußen finden!", "The drone can't find any items outside!");

        private enum Answer { Started, None, Busy, Orbit, Company, Off, Storm, Queued }

        private static Answer Request(out int count)
        {
            count = 0;
            var sor = StartOfRound.Instance;
            if (sor == null || sor.inShipPhase || !sor.shipHasLanded || sor.shipIsLeaving) return Answer.Orbit;
            if (!HostSync.GetBool(Key)) return Answer.Off;
            if (DronePilot.Installed && DronePilot.Storm(sor)) return Answer.Storm;   // 0.69.6
            if (sor.currentLevel != null && sor.currentLevel.levelID == 3) return Answer.Company;
            if (cur != null || hostRunning) return Answer.Busy;
            count = Candidates(sor).Count;
            if (count == 0) return Answer.None;
            // 0.77.7: fliegt gerade jemand, holt die Drohne die Beute, sobald der Pilot aussteigt
            bool queued = DronePilot.Installed && DronePilot.Active;
            if (Messages.IsHost) HostStart();
            else Messages.SendToHost(MsgReq, 8, w => w.WriteValueSafe((byte)0));
            return queued ? Answer.Queued : Answer.Started;
        }

        private static string TerminalCmd()
        {
            if (Skills.Skills.Active && !Skills.Skills.Has("SCH-6")) return L.T("GESPERRT: Erst im Skill-Tree freischalten (Team: Lastendrohne).", "LOCKED: unlock it in the skill tree first (Team: Cargo Drone).");   // 0.71
            switch (Request(out int n))
            {
                case Answer.None:
                    Jarvis.ShipLog.Say(NoItemsSpoken);
                    return L.T("Keine Items gefunden!\n\nDie Drohne holt nur Beute, die draußen frei herumliegt (kein Bienennest).", "No items found!\n\nThe drone only fetches loot lying freely outside (no beehive).");
                case Answer.Busy: return L.T("Die Drohne ist schon unterwegs.", "The drone is already on its way.");
                case Answer.Orbit: return L.T("Die Drohne holt Beute nur, wenn das Schiff auf einem Mond gelandet ist.", "The drone only fetches loot when the ship has landed on a moon.");
                case Answer.Company: return L.T("Auf dem Firmenmond holt die Drohne nichts.", "The drone fetches nothing on the company moon.");
                case Answer.Off: return L.T("Der Host hat das Beute-Holen der Drohne ausgeschaltet.", "The host has switched off the drone's loot fetching.");
                case Answer.Storm: return DronePilot.StormText;
                case Answer.Queued: return L.T($"Auftrag gespeichert: {n} {(n == 1 ? "Item" : "Items")} gefunden.\n\nDie Drohne holt sie, sobald der Pilot aussteigt.", $"Order saved: {n} {(n == 1 ? "item" : "items")} found.\n\nThe drone fetches them as soon as the pilot gets out.");
                default: return L.T($"Drohne fliegt los: {n} {(n == 1 ? "Item" : "Items")} gefunden.\n\nSie bringt eins nach dem anderen ins Schiff.", $"Drone takes off: {n} {(n == 1 ? "item" : "items")} found.\n\nIt brings them into the ship one by one.");
            }
        }

        // Für Jarvis (Link-Regel prüft Jarvis selbst)
        internal static string JarvisCmd()
        {
            switch (Request(out int n))
            {
                case Answer.None: return NoItemsSpoken;
                case Answer.Busy: return L.T("Die Drohne ist schon unterwegs.", "The drone is already on its way.");
                case Answer.Orbit: return L.T("Die Drohne holt Beute nur auf einem Mond.", "The drone only fetches loot on a moon.");
                case Answer.Company: return L.T("Hier holt die Drohne nichts.", "The drone fetches nothing here.");
                case Answer.Off: return L.T("Das Beute-Holen der Drohne ist ausgeschaltet.", "The drone's loot fetching is switched off.");
                case Answer.Storm: return DronePilot.StormText;
                case Answer.Queued: return L.J("Die Drohne holt die Beute, sobald der Pilot aussteigt.", "The drone will fetch the loot as soon as the pilot gets out.");
                default: return n == 1 ? L.T("Die Drohne fliegt los und holt ein Teil.", "The drone takes off and fetches one item.") : L.T($"Die Drohne fliegt los und holt {n} Teile.", $"The drone takes off and fetches {n} items.");
            }
        }

        // ---------- Host: Flüge planen ----------
        internal static void HostStart()
        {
            var sor = StartOfRound.Instance;
            if (DronePilot.Installed && DronePilot.Active) { DronePilot.LootQueued = true; LethalFlowPlugin.Log.LogInfo("Drohne: Beute-Auftrag wartet auf den Piloten."); return; }
            if (!Messages.IsHost || sor == null || sor.inShipPhase || !sor.shipHasLanded || !HostSync.GetBool(Key)) return;
            if (cur != null || hostRunning) return;
            hostRunning = true;
            if (!NextTrip(sor)) hostRunning = false;
        }

        private static bool NextTrip(StartOfRound sor)
        {
            var list = Candidates(sor);
            if (list.Count == 0) return false;
            var g = list[0];
            Vector3 start = DroneBody.HasPose ? DroneBody.Pos : sor.elevatorTransform.TransformPoint(Home);
            var trip = Plan(sor, g, start);
            if (trip == null) return false;
            Send(trip);
            Begin(trip);
            LethalFlowPlugin.Log.LogInfo($"Drohne: holt {g.itemProperties.itemName} ({Vector3.Distance(g.transform.position, sor.elevatorTransform.position):0} m), noch {list.Count - 1} weitere.");
            return true;
        }

        private static Trip Plan(StartOfRound sor, GrabbableObject g, Vector3 start)
        {
            Transform e = sor.elevatorTransform;
            Vector3 up = Vector3.up;
            Vector3 home = e.TransformPoint(Home), dIn = e.TransformPoint(DoorIn), dOut = e.TransformPoint(DoorOut), dHigh = e.TransformPoint(DoorHigh);
            Vector3 item = g.transform.position;

            // Zufällige Stelle im Schiff: Punkt im Innenraum, Strahl nach unten auf Boden/Möbel
            var b = sor.shipInnerRoomBounds.bounds;
            Vector3 floor = e.position;
            bool found = false;
            for (int i = 0; i < 12 && !found; i++)
            {
                var q = new Vector3(Random.Range(b.min.x + 1.2f, b.max.x - 1.2f), b.max.y - 0.3f, Random.Range(b.min.z + 1.2f, b.max.z - 1.2f));
                if (Physics.Raycast(q, Vector3.down, out var hit, b.size.y + 1f, sor.collidersAndRoomMask, QueryTriggerInteraction.Ignore) && b.Contains(hit.point + up * 0.1f))
                { floor = hit.point; found = true; }
            }
            if (!found) floor = e.TransformPoint(new Vector3(1.4f, 0.3f, -6.6f));
            var dropLocal = e.InverseTransformPoint(floor + up * g.itemProperties.verticalOffset);

            float cy = Mathf.Max(start.y, item.y, home.y, dHigh.y) + 12f;
            float fast = speed.Value, slow = 3f, mid = 5f;
            var pts = new List<Vector3>(); var tt = new List<double>();
            double now = Now + 0.4;
            int pick = -1, drop = -1, after = -1;
            void Add(Vector3 p, float v, float pause = 0f)
            {
                if (pts.Count == 0) { pts.Add(p); tt.Add(now); return; }
                double t0 = tt[tt.Count - 1] + Vector3.Distance(pts[pts.Count - 1], p) / Mathf.Max(0.5f, v);
                pts.Add(p); tt.Add(t0);
                if (pause > 0f) { pts.Add(p); tt.Add(t0 + pause); }
            }
            Add(start, fast);
            Add(new Vector3(start.x, cy, start.z), mid);
            Add(new Vector3(item.x, cy, item.z), fast);
            Add(item + up * 1.4f, mid, 0.8f); pick = pts.Count - 2;            // Ankunft über dem Teil, dann kurz warten
            Add(new Vector3(item.x, cy, item.z), mid);
            Add(new Vector3(dHigh.x, cy, dHigh.z), fast);
            Add(dHigh, mid);
            Add(dOut, mid);
            Add(dIn, slow);
            Add(floor + up * 1.6f, slow, 0.6f); drop = pts.Count - 1;          // nach der kurzen Pause fallen lassen
            Add(dIn, slow);
            Add(dOut, slow); after = pts.Count - 1;                            // ab hier darf der Host den nächsten Flug planen
            Add(dHigh, mid);
            Add(home, mid);

            return new Trip
            {
                id = ++tripCounter, item = g.NetworkObjectId, pts = pts.ToArray(), t = tt.ToArray(),
                pick = pick, drop = drop, after = after, dropLocal = dropLocal, rotY = Random.Range(0, 360), obj = g
            };
        }

        private static void Send(Trip tr)
        {
            Messages.SendToClients(MsgTrip, 64 + tr.pts.Length * 24, w =>
            {
                w.WriteValueSafe(tr.id); w.WriteValueSafe(tr.item);
                w.WriteValueSafe(tr.pick); w.WriteValueSafe(tr.drop); w.WriteValueSafe(tr.after);
                w.WriteValueSafe(tr.dropLocal); w.WriteValueSafe(tr.rotY);
                w.WriteValueSafe(tr.pts.Length);
                for (int i = 0; i < tr.pts.Length; i++) { w.WriteValueSafe(tr.pts[i]); w.WriteValueSafe(tr.t[i]); }
            });
        }

        private static void ReadTrip(FastBufferReader r)
        {
            var tr = new Trip();
            r.ReadValueSafe(out tr.id); r.ReadValueSafe(out tr.item);
            r.ReadValueSafe(out tr.pick); r.ReadValueSafe(out tr.drop); r.ReadValueSafe(out tr.after);
            r.ReadValueSafe(out tr.dropLocal); r.ReadValueSafe(out tr.rotY);
            r.ReadValueSafe(out int n);
            tr.pts = new Vector3[n]; tr.t = new double[n];
            for (int i = 0; i < n; i++) { r.ReadValueSafe(out tr.pts[i]); r.ReadValueSafe(out tr.t[i]); }
            var nm = NetworkManager.Singleton;
            if (nm != null && nm.SpawnManager != null && nm.SpawnManager.SpawnedObjects.TryGetValue(tr.item, out var no) && no != null)
                tr.obj = no.GetComponent<GrabbableObject>();
            Begin(tr);
        }

        private static void Begin(Trip tr)
        {
            if (cur != null && cur.picked && !cur.dropped) Drop(cur);   // Sicherheitsnetz: nie ein Teil in der Luft vergessen
            cur = tr;
            nextIssued = false;
        }

        internal static double Now
        {
            get
            {
                var nm = NetworkManager.Singleton;
                return nm != null && nm.IsListening ? nm.ServerTime.Time : Time.timeAsDouble;
            }
        }

        // ---------- Jedes Frame (von DroneBodyRunner, auf allen PCs) ----------
        // Liefert true + Pose, solange ein Flug läuft.
        internal static bool Tick(StartOfRound sor, out Vector3 pos, out Quaternion look)
        {
            pos = default; look = Quaternion.identity;
            if (cur == null) return false;
            var tr = cur;

            // Schiff startet / ist weg: hängendes Teil sofort ins Schiff, Flug beenden
            if (sor.inShipPhase || sor.shipIsLeaving || !sor.shipHasLanded)
            {
                if (tr.picked && !tr.dropped) Drop(tr);
                cur = null; hostRunning = false;
                return false;
            }

            double now = Now;
            int last = tr.pts.Length - 1;
            if (now >= tr.t[last])
            {
                if (tr.picked && !tr.dropped) Drop(tr);
                cur = null;
                if (Messages.IsHost && hostRunning && !nextIssued) { nextIssued = true; if (!NextTrip(sor)) hostRunning = false; }
                pos = tr.pts[last];
                look = Quaternion.LookRotation(Flat(lastDir), Vector3.up);
                return true;
            }

            int i = 0;
            while (i < last && now >= tr.t[i + 1]) i++;
            double seg = tr.t[i + 1] - tr.t[i];
            float k = seg > 1e-4 ? Mathf.Clamp01((float)((now - tr.t[i]) / seg)) : 1f;
            k = k * k * (3f - 2f * k); // weich anfahren/abbremsen
            pos = Vector3.Lerp(tr.pts[i], tr.pts[i + 1], k);
            Vector3 d = tr.pts[i + 1] - tr.pts[i];
            if (new Vector3(d.x, 0f, d.z).sqrMagnitude > 0.01f) lastDir = d;
            look = Quaternion.LookRotation(Flat(lastDir) - Vector3.up * 0.3f, Vector3.up);

            // Ereignisse nach Zeit (auf allen PCs gleich)
            if (!tr.picked && tr.pick >= 0 && now >= tr.t[tr.pick])
            {
                if (tr.obj == null || (Messages.IsHost && !StillFree(sor, tr.obj)))
                {
                    if (Messages.IsHost) { cur = null; if (!NextTrip(sor)) { hostRunning = false; GoHome(sor); } }
                    else tr.pick = -1;                                       // Client wartet auf den neuen Flug des Hosts
                }
                else Pick(tr);
            }
            else if (!tr.picked && Messages.IsHost && tr.obj != null && now < tr.t[Mathf.Max(0, tr.pick)] && !StillFree(sor, tr.obj))
            {
                // Jemand hat das Teil vorher aufgehoben: neuer Flug vom aktuellen Platz
                cur = null;
                if (!NextTrip(sor)) { hostRunning = false; GoHome(sor); }
            }
            if (tr.picked && !tr.dropped && tr.drop >= 0 && now >= tr.t[tr.drop]) Drop(tr);
            if (Messages.IsHost && hostRunning && !nextIssued && tr.dropped && tr.after >= 0 && now >= tr.t[tr.after])
            {
                nextIssued = true;
                var keep = cur;
                if (!NextTrip(sor)) { hostRunning = false; cur = keep; }   // nichts mehr da: Rückflug aufs Dach zu Ende fliegen
            }
            UpdateHook(pos, look);
            return true;
        }

        private static Vector3 Flat(Vector3 d) { d.y = 0f; return d.sqrMagnitude < 0.001f ? Vector3.forward : d.normalized; }

        private static bool StillFree(StartOfRound sor, GrabbableObject g) =>
            g != null && g.gameObject.activeInHierarchy && !g.isHeld && !g.isPocketed && !g.isHeldByEnemy && g.playerHeldBy == null && !g.isInShipRoom;

        // Kein Teil mehr erreichbar: kurzer Rückflug vom aktuellen Platz aufs Dach
        private static void GoHome(StartOfRound sor)
        {
            Vector3 start = DroneBody.HasPose ? DroneBody.Pos : sor.elevatorTransform.TransformPoint(Home);
            Vector3 home = sor.elevatorTransform.TransformPoint(Home);
            float cy = Mathf.Max(start.y, home.y) + 6f;
            var tr = new Trip { id = ++tripCounter, item = ulong.MaxValue };
            double now = Now + 0.3;
            var a = new Vector3(start.x, cy, start.z); var bb = new Vector3(home.x, cy, home.z);
            float v = speed.Value;
            double t1 = now + Vector3.Distance(start, a) / 5f, t2 = t1 + Vector3.Distance(a, bb) / v, t3 = t2 + Vector3.Distance(bb, home) / 5f;
            tr.pts = new[] { start, a, bb, home }; tr.t = new[] { now, t1, t2, t3 };
            Send(tr); Begin(tr);
        }

        private static void UpdateHook(Vector3 pos, Quaternion look)
        {
            if (hook == null)
            {
                var go = new GameObject("LethalFlow Drohnen-Haken");
                Object.DontDestroyOnLoad(go);
                go.hideFlags = HideFlags.HideAndDontSave;
                hook = go.transform;
            }
            float s = DroneBody.size != null ? DroneBody.size.Value : 1.5f;
            hook.SetPositionAndRotation(pos - Vector3.up * (0.32f * s), Quaternion.LookRotation(Flat(look * Vector3.forward), Vector3.up));
        }

        // ---------- Teil anhängen / ablegen (auf allen PCs gleich) ----------
        private static void Pick(Trip tr)
        {
            var g = tr.obj;
            tr.picked = true;
            if (g == null) return;
            if (hook == null) UpdateHook(tr.pts[tr.pick], Quaternion.identity);
            g.parentObject = hook;
            g.grabbable = false;
            g.EnablePhysics(false);
            g.fallTime = 1f;
            g.reachedFloorTarget = true;
            LethalFlowPlugin.Log.LogInfo($"Drohne: {g.itemProperties.itemName} aufgenommen.");
        }

        private static void Drop(Trip tr)
        {
            tr.dropped = true;
            var g = tr.obj;
            var sor = StartOfRound.Instance;
            if (g == null || sor == null) return;
            Transform e = sor.elevatorTransform;
            g.parentObject = null;
            g.transform.SetParent(e, true);
            g.startFallingPosition = g.transform.localPosition;
            g.targetFloorPosition = tr.dropLocal;
            g.floorYRot = tr.rotY;
            g.fallTime = 0f;
            g.hasHitGround = false;
            g.reachedFloorTarget = false;
            g.EnablePhysics(true);
            g.grabbable = true;
            var me = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
            if (me != null) me.SetItemInElevator(true, true, g);
            else { g.isInElevator = true; g.isInShipRoom = true; }
            if (!sor.inShipPhase && RoundManager.Instance != null) RoundManager.Instance.CollectNewScrapForThisRound(g);
            LethalFlowPlugin.Log.LogInfo($"Drohne: {g.itemProperties.itemName} im Schiff abgelegt.");
        }
    }
}
