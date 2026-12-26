// Im All nach draußen (08.11.2026; Plan analyse/orbit-draussen-plan.md, Maße analyse/schiff-dump-orbit.md)
//
// Im Orbit dürfen Spieler durch die Schiffstür auf den Laufsteg mit Geländer und über die Dachleiter aufs Dach.
// Über das Geländer springen geht nicht: unsichtbare Wände auf dem Geländer (bis über Dachhöhe), Lücken der kurzen
// Leitern zu, die kurzen Leitern (führen ins Nichts) sind im Orbit gesperrt. Wer trotzdem rauskommt (Jetpack, Lag),
// wird vom Spiel selbst zurück ins Schiff gesetzt (Vanilla-Teleport läuft weiter, wir lassen ihn nur im erlaubten Bereich aus).
//
// Vanilla-Sperren im Orbit (v81): Tür zu + HangarShipDoor.buttonsEnabled=false (beim Abflug),
// StartOfRound.LateUpdate → TeleportPlayerInShipIfOutOfRoomBounds() jedes Frame, OutOfBoundsTrigger → ForcePlayerIntoShip.
// Sterben kann man im Orbit nicht (PlayerControllerB.AllowPlayerDeath = false solange !shipDoorsEnabled).
//
// Mehrspieler:
//  - Tür: Knopfdruck (StartButton/StopButton) geht als Anfrage an den Host. Der Host entscheidet und schickt den Zustand
//    an alle ("orbit.door"). Zu geht nur, wenn niemand draußen ist – sonst Hinweis an den Drücker.
//    Nachzügler fragen den Zustand beim Beitreten ab.
//  - Wände, Leitern, Teleport-Ausnahme: auf jedem PC gleich und nur lokal (Spielerpositionen synct das Spiel selbst).
//    Ob es an ist, bestimmt der Host (HostSync "orbit.out").
//  - Hebel: sobald inShipPhase false ist (alle PCs), ist alles aus, die Tür geht lokal zu und der Vanilla-Teleport holt
//    jeden rein, der noch draußen ist.
//  - 1.7.4: Dachleiter und Lampenmast sind im Orbit IMMER da, für alle und ohne Skill (Skill "Dachleiter" gibt es nicht mehr).
//    Dieser Teil ("decor") läuft auch, wenn man noch nicht nach draußen darf (orbit.out aus).
//  - Draußen kann man nichts ablegen oder werfen – sonst bliebe Beute bei der Landung im All zurück.

using System;
using System.Collections.Generic;
using GameNetcodeStuff;
using HarmonyLib;
using LethalFlow.Net;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Ship
{
    internal static class OrbitOutside
    {
        private const string Key = "orbit.out";
        private const string MsgDoor = "orbit.door", MsgDoorReq = "orbit.door.req", MsgDoorGet = "orbit.door.get", MsgTip = "orbit.tip";
        private const int RailingLayer = 28;
        // Gemessen im Orbit (AutoTest -ShipDump 08.11.): elevatorTransform steht bei (1.27, 0.28, -7.50), Drehung 0.
        private static readonly Vector3 E = new Vector3(1.27f, 0.28f, -7.50f);
        private const float WallBottom = 0.13f, WallTop = 9.58f;   // Laufsteg-Boden bis gut über Dach (7,2) + Spielergröße

        private static bool active, decor, doorOpen, built, warnedLadder, closeUntilLanded;
        private static StartOfRound owner;   // zu welchem Schiff der gemerkte Zustand gehört (neue Lobby = neues Schiff)
        private static StartMatchLever lever;
        private static Transform ladderOldParent;
        private static int ladderOldIndex;
        private static float doorClosedAt = -100f, lastTip = -100f;
        private static GameObject wallsRoot, roofLadder;
        private static bool roofLadderWasActive;
        private static readonly List<(InteractTrigger trig, bool interactable, Collider col, bool colEnabled)> shortLadders = new List<(InteractTrigger, bool, Collider, bool)>();

        internal static bool BlockedDiscard;

        internal static void Install()
        {
            var on = LethalFlowPlugin.Cfg.Bind("Im All nach draußen", "An", true,
                "Im Orbit durch die Tür auf den Laufsteg und über die Leiter aufs Dach. Unsichtbare Wände am Geländer. HOST-Einstellung, gilt für alle.");
            HostSync.Register(Key, () => on.Value ? 1f : 0f, 0f);

            var t = typeof(OrbitOutside);
            var h = LethalFlowPlugin.H;
            h.Patch(AccessTools.Method(typeof(StartOfRound), "LateUpdate"), prefix: new HarmonyMethod(t, nameof(BeforeLateUpdate)));
            h.Patch(AccessTools.Method(typeof(StartOfRound), "TeleportPlayerInShipIfOutOfRoomBounds"), prefix: new HarmonyMethod(t, nameof(BeforeTeleportIn)));
            h.Patch(AccessTools.Method(typeof(AnimatedObjectTrigger), "TriggerAnimation"), prefix: new HarmonyMethod(t, nameof(BeforeButton)));
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), "DiscardHeldObject"), prefix: new HarmonyMethod(t, nameof(BeforeDiscard)));

            Messages.On(MsgDoor, r => { r.ReadValueSafe(out bool open); ApplyDoor(open); });
            Messages.On(MsgTip, r => { r.ReadValueSafe(out string who); ShowStillOutside(who); });
            Messages.OnHost(MsgDoorReq, (sender, r) => { r.ReadValueSafe(out bool open); HostRequest(open, sender); });
            Messages.OnHost(MsgDoorGet, (sender, r) => { if (active) Messages.SendToClient(sender, MsgDoor, 8, w => w.WriteValueSafe(doorOpen)); });
            Messages.OnReset += ResetState;
        }

        // ---------- Zustand ----------
        // 1.7.4: Alles vergessen, was am alten Schiff hing. Nur beim Trennen reicht nicht: bis die Szene weg ist, läuft LateUpdate
        // am alten Schiff noch weiter und baut es wieder auf – in der zweiten Lobby fehlte dann der Mast. Darum auch bei neuem StartOfRound.
        private static void ResetState()
        {
            active = false; decor = false; decorShown = false; doorOpen = false; built = false; closeUntilLanded = false; warnedLadder = false;
            roofLadderWasActive = false; doorClosedAt = -100f; BlockedDiscard = false;
            wallsRoot = null; roofLadder = null; lever = null; ladderOldParent = null; loggedMast = false;
            shortLadders.Clear(); posts.Clear(); postClones.Clear(); renderers.Clear();
        }

        // 0.38.1: Hebel zählt sofort (leverHasBeenPulled kommt per RPC bei allen an). inShipPhase wird erst nach dem Laden
        // des Mondes falsch (openingDoorsSequence) – so lange wären Spieler sonst noch draußen und die Tür offen.
        private static bool InOrbit(StartOfRound sor)
        {
            if (lever == null) lever = Object.FindObjectOfType<StartMatchLever>();
            return sor.inShipPhase && !sor.shipDoorsEnabled && !sor.shipIsLeaving && !sor.suckingPlayersOutOfShip
                   && !sor.firingPlayersCutsceneRunning && sor.localPlayerController != null
                   && (lever == null || !lever.leverHasBeenPulled);
        }

        public static void BeforeLateUpdate(StartOfRound __instance)
        {
            try
            {
                // Beim Verlassen läuft LateUpdate am alten Schiff noch kurz weiter: dann nichts mehr bauen
                var nm = NetworkManager.Singleton;
                if (nm == null || !nm.IsListening || nm.ShutdownInProgress) return;
                if (owner != __instance) { ResetState(); owner = __instance; }
                // Nach dem Hebel bis zum Aufsetzen Tür zu halten (Landung öffnet sie dann wie Vanilla nach shipDoorsEnabled)
                if (closeUntilLanded)
                {
                    if (__instance.shipDoorsEnabled || __instance.suckingPlayersOutOfShip || __instance.firingPlayersCutsceneRunning) closeUntilLanded = false;
                    else if (__instance.shipDoorsAnimator != null && !__instance.shipDoorsAnimator.GetBool("Closed")) __instance.shipDoorsAnimator.SetBool("Closed", true);
                }
                bool orbit = InOrbit(__instance);
                if (orbit != decor)
                {
                    decor = orbit;
                    if (orbit) DecorOn(__instance);
                }
                if (decor) { KeepLadder(); PostsOn(); }
                bool want = orbit && !__instance.travellingToNewLevel && HostSync.GetBool(Key);
                if (want && active)
                {
                    // 0.40.2: Tür-Bild immer = Tür-Zustand (nichts anderes darf sie im All heimlich schließen/öffnen)
                    var an = __instance.shipDoorsAnimator;
                    if (an != null && an.GetBool("Closed") == doorOpen) an.SetBool("Closed", !doorOpen);
                }
                if (want != active)
                {
                    active = want;
                    if (want) Activate(__instance); else Deactivate(__instance);
                }
                if (!decor && decorShown) DecorOff();
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogError("Im All nach draußen: " + e); active = false; }
        }

        // ---------- Dachleiter + Lampenmast (immer im Orbit) ----------
        private static bool decorShown;

        private static void DecorOn(StartOfRound sor)
        {
            decorShown = true;
            if (!built) Build(sor);
            if (roofLadder == null) return;
            roofLadderWasActive = roofLadder.activeSelf;
            // 0.38.1: im Orbit ist ein Eltern-Objekt (OutsideShipRoom) aus → Leiter für die Zeit an das nächste aktive
            // Eltern-Objekt hängen (gleiche Weltposition), danach zurück.
            // 0.38.3: IMMER umhängen (an OutsideShipRooms Eltern = HangarShip). OutsideShipRoom ist beim ersten Orbit nach
            // dem Laden noch an und wird erst kurz danach vom Spiel abgeschaltet – dann war die Leiter weg (Test orbit-0382).
            var tr = roofLadder.transform;
            if (ladderOldParent == null && tr.parent != null && tr.parent.parent != null)
            {
                ladderOldParent = tr.parent; ladderOldIndex = tr.GetSiblingIndex();
                tr.SetParent(tr.parent.parent, true);
            }
            roofLadder.SetActive(true);
            if (!roofLadder.activeInHierarchy) LethalFlowPlugin.Log.LogWarning("Im All nach draußen: Dachleiter bleibt unsichtbar/inaktiv.");
        }

        private static void DecorOff()
        {
            decorShown = false;
            PostsRestore();
            if (roofLadder == null) return;
            if (!roofLadderWasActive) roofLadder.SetActive(false);
            if (ladderOldParent != null) { roofLadder.transform.SetParent(ladderOldParent, true); roofLadder.transform.SetSiblingIndex(ladderOldIndex); ladderOldParent = null; }
        }

        private static void Activate(StartOfRound sor)
        {
            if (!built || wallsRoot == null) Build(sor);
            if (wallsRoot != null) wallsRoot.SetActive(true);
            foreach (var s in shortLadders)
            {
                if (s.trig != null) s.trig.interactable = false;
                if (s.col != null) s.col.enabled = false;
            }
            doorOpen = false;
            closeUntilLanded = false;   // 0.40.2: nach Flug zu einem anderen Mond nicht mehr "zu bis zur Landung"
            // Nachzügler / Clients: aktuellen Tür-Zustand beim Host abfragen
            if (!Messages.IsHost) Messages.SendToHost(MsgDoorGet, 8, w => w.WriteValueSafe(true));
            LethalFlowPlugin.Log.LogInfo("Im All nach draußen: aktiv (Orbit).");
        }

        private static void Deactivate(StartOfRound sor)
        {
            if (wallsRoot != null) wallsRoot.SetActive(false);
            foreach (var s in shortLadders)
            {
                if (s.trig != null) s.trig.interactable = s.interactable;
                if (s.col != null) s.col.enabled = s.colEnabled;
            }
            // Tür wieder zu, wenn wir sie im Orbit geöffnet haben (Landung öffnet sie dann wie gewohnt).
            // 0.42.0: auch bei der Gefeuert-Szene – dann ist alles wie Vanilla (Tür zu, Alarm, die Szene öffnet sie selbst per
            // OpenInOrbit). Wer draußen steht, holt der Vanilla-Teleport sofort rein, weil wir ab Szenenbeginn aus sind.
            if (doorOpen && !sor.suckingPlayersOutOfShip && sor.shipDoorsAnimator != null)
            {
                sor.shipDoorsAnimator.SetBool("Closed", true);
                // 0.40.2: nur beim Hebel bis zur Landung zu halten – beim Flug zu einem anderen Mond hielt das sonst die Tür
                // nach der Ankunft zu, man kam raus und stand ausgesperrt draußen (Testmeldung, Adamance).
                if (lever != null && lever.leverHasBeenPulled) closeUntilLanded = true;
            }
            doorOpen = false;
        }

        // ---------- Bau (lokal, auf jedem PC gleich) ----------
        private static void Build(StartOfRound sor)
        {
            built = true;
            var parent = sor.elevatorTransform;
            if (parent == null) { LethalFlowPlugin.Log.LogWarning("Im All nach draußen: elevatorTransform fehlt."); return; }
            var ship = GameObject.Find("Environment/HangarShip");
            var root = ship != null ? ship.transform : parent;

            wallsRoot = new GameObject("LethalFlow_OrbitWalls");
            wallsRoot.transform.SetParent(parent, false);
            wallsRoot.transform.localPosition = Vector3.zero;
            wallsRoot.transform.localRotation = Quaternion.identity;
            Vector3 origin = parent.position;   // im Orbit = E; falls nicht, verschieben wir die gemessenen Punkte mit

            int n = 0;
            var diag = new System.Text.StringBuilder();
            // 1) Jede Geländer-Box nach oben verlängern
            foreach (var tr in root.GetComponentsInChildren<Transform>(true))
            {
                if (tr.name != "Railing") continue;
                foreach (var box in tr.GetComponentsInChildren<BoxCollider>(true))
                {
                    if (box.isTrigger || box.gameObject.layer != RailingLayer) continue;
                    // 0.38.2: gedrehte Geländer-Stücke (der Knick hinten/vorne) NICHT als achsparallele Bounds kopieren –
                    // das ergab große Klötze, die den Laufsteg an den Ecken blockiert haben. Stattdessen die gedrehte Box
                    // nachbauen: die zwei waagerechten Achsen der Box bestimmen Lage und Drehung der Wand.
                    var bt = box.transform;
                    Vector3 c = bt.TransformPoint(box.center);
                    Vector3 ax = bt.TransformVector(new Vector3(box.size.x, 0f, 0f));
                    Vector3 ay = bt.TransformVector(new Vector3(0f, box.size.y, 0f));
                    Vector3 az = bt.TransformVector(new Vector3(0f, 0f, box.size.z));
                    var axes = new List<Vector3> { ax, ay, az };
                    axes.Sort((u, v) => Mathf.Abs(v.normalized.y).CompareTo(Mathf.Abs(u.normalized.y)));   // [0] = senkrechteste
                    Vector3 h1 = axes[1]; h1.y = 0f; Vector3 h2 = axes[2]; h2.y = 0f;
                    if (h1.sqrMagnitude < 0.0001f && h2.sqrMagnitude < 0.0001f) continue;
                    float topOfRail = box.bounds.max.y, top = origin.y + (WallTop - E.y);
                    if (top <= topOfRail) continue;
                    Vector3 fwd = h1.sqrMagnitude >= h2.sqrMagnitude ? h1 : h2;   // lange Seite
                    Vector3 side = fwd == h1 ? h2 : h1;
                    var rot = Quaternion.LookRotation(fwd.normalized, Vector3.up);
                    AddWall(new Vector3(c.x, (topOfRail + top) * 0.5f, c.z), new Vector3(Mathf.Max(side.magnitude, 0.25f), top - topOfRail, Mathf.Max(fwd.magnitude, 0.25f)), "Rail_" + box.name, rot);
                    if (diag.Length < 1800) diag.Append(box.name).Append(" yaw=").Append(rot.eulerAngles.y.ToString("0")).Append(" l=").Append(fwd.magnitude.ToString("0.00")).Append(" b=").Append(side.magnitude.ToString("0.00")).Append("; ");
                    n++;
                }
            }
            // 2) Lücken der kurzen Leitern und die lange Seite hinter der Wand (Weltkoordinaten aus dem Dump, relativ zu E)
            float h = WallTop - WallBottom, cy = (WallTop + WallBottom) * 0.5f;
            AddWallMeasured(origin, new Vector3(7.485f, cy, -8.12f), new Vector3(1.51f, h, 0.3f), "Gap_LadderShort");
            AddWallMeasured(origin, new Vector3(-5.33f, cy, -18.62f), new Vector3(1.14f, h, 0.3f), "Gap_LadderShort1");
            AddWallMeasured(origin, new Vector3(3.33f, cy, -18.21f), new Vector3(14.84f, h, 0.3f), "Back_Long");

            // 3) Kurze Leitern sperren, Dachleiter finden
            foreach (var it in root.GetComponentsInChildren<InteractTrigger>(true))
            {
                if (!it.isLadder) continue;
                string p = it.transform.parent != null ? it.transform.parent.name : "";
                if (p.StartsWith("LadderShort"))
                {
                    var col = it.GetComponent<Collider>();
                    shortLadders.Add((it, it.interactable, col, col != null && col.enabled));
                }
                else if (p == "Ladder" && it.transform.parent.parent != null && it.transform.parent.parent.name == "OutsideShipRoom")
                    roofLadder = it.transform.parent.gameObject;
            }
            if (roofLadder != null)
            {
                var sb = new System.Text.StringBuilder("Im All nach draußen: Dachleiter-Pfad ");
                for (var a = roofLadder.transform; a != null; a = a.parent) sb.Append(a.name).Append(a.gameObject.activeSelf ? "(an) < " : "(AUS) < ");
                var osr = roofLadder.transform.parent;
                if (osr != null) { sb.Append(" | Inhalt ").Append(osr.name).Append(": "); foreach (Transform c in osr) sb.Append(c.name).Append(c.gameObject.activeSelf ? "(an)" : "(aus)").Append(c.GetComponentInChildren<Renderer>(true) != null ? "[Modell]" : "").Append(", "); }
                LethalFlowPlugin.Log.LogInfo(sb.ToString());
            }
            FindPosts(root);
            if (roofLadder == null) LethalFlowPlugin.Log.LogWarning("Im All nach draußen: Dachleiter (OutsideShipRoom/Ladder) nicht gefunden – aufs Dach geht dann nicht.");
            wallsRoot.SetActive(false);
            LethalFlowPlugin.Log.LogInfo("Im All nach draußen: Geländer-Wände " + diag);
            LethalFlowPlugin.Log.LogInfo($"Im All nach draußen: {n} Geländer-Wände + 3 Lückenwände gebaut, {shortLadders.Count} kurze Leitern gesperrt, Dachleiter {(roofLadder != null ? "gefunden" : "fehlt")}.");
        }

        private static void AddWallMeasured(Vector3 origin, Vector3 world, Vector3 size, string name) => AddWall(world - E + origin, size, name);

        private static void AddWall(Vector3 worldCenter, Vector3 size, string name) => AddWall(worldCenter, size, name, Quaternion.identity);

        private static void AddWall(Vector3 worldCenter, Vector3 size, string name, Quaternion rot)
        {
            var go = new GameObject(name) { layer = RailingLayer };
            go.transform.SetParent(wallsRoot.transform, false);
            go.transform.position = worldCenter;
            go.transform.rotation = rot;
            var c = go.AddComponent<BoxCollider>();
            c.size = size;
        }

        // ---------- Jedes Frame: Dachleiter an lassen ----------
        // (Der Vanilla-Teleport läuft in LateUpdate; vorher prüfen wir hier, ob etwas die Leiter wieder abgeschaltet hat.)
        // ---------- Lampenmast (0.40): im Orbit wie auf dem Planeten sichtbar ----------
        // 0.40.1: Das Original wird jedes Frame vom Spiel (Schiffs-Animation) wieder abgeschaltet. Darum bauen wir im Orbit
        // eine Kopie mit eigenem Namen am selben Eltern-Objekt – die Animation kennt sie nicht und lässt sie in Ruhe.
        // Das Original bleibt unangetastet.
        private static readonly List<GameObject> posts = new List<GameObject>();
        private static readonly List<GameObject> postClones = new List<GameObject>();

        private static void FindPosts(Transform root)
        {
            posts.Clear();
            foreach (var tr in root.GetComponentsInChildren<Transform>(true))
                if (tr.name.StartsWith("ShipLightsPost") && (tr.parent == null || !tr.parent.name.StartsWith("ShipLightsPost")))
                    posts.Add(tr.gameObject);
            var sb = new System.Text.StringBuilder();
            foreach (var p in posts) { sb.Append(' '); for (var a = p.transform; a != null && a != root; a = a.parent) sb.Append(a.name).Append(a.gameObject.activeSelf ? "(an)<" : "(AUS)<"); }
            LethalFlowPlugin.Log.LogInfo($"Im All nach draußen: {posts.Count} Lampenmast-Objekt(e):{sb}");
        }

        private static void PostsOn()
        {
            postClones.RemoveAll(c => c == null);
            bool origOn = false;
            foreach (var p in posts) if (Shown(p)) origOn = true;
            if (postClones.Count == 0 && !origOn)
            {
                foreach (var p in posts)
                {
                    if (p == null) continue;
                    var tr = p.transform;
                    var c = UnityEngine.Object.Instantiate(p, tr.parent, false);
                    c.name = "LF_OrbitLightsPost";
                    c.transform.localPosition = tr.localPosition; c.transform.localRotation = tr.localRotation; c.transform.localScale = tr.localScale;
                    foreach (var nb in c.GetComponentsInChildren<NetworkBehaviour>(true)) UnityEngine.Object.DestroyImmediate(nb);
                    foreach (var no in c.GetComponentsInChildren<NetworkObject>(true)) UnityEngine.Object.DestroyImmediate(no);
                    foreach (var an in c.GetComponentsInChildren<Animator>(true)) UnityEngine.Object.DestroyImmediate(an);
                    foreach (var mb in c.GetComponentsInChildren<MonoBehaviour>(true))
                        if (!(mb is UnityEngine.Rendering.HighDefinition.HDAdditionalLightData)) mb.enabled = false;
                    // Kopie eines gerade ausgeblendeten Masts: ist kein Modell an, alle einschalten (sonst wäre die Kopie unsichtbar)
                    var rs = c.GetComponentsInChildren<Renderer>(true);
                    if (!Array.Exists(rs, x => x.enabled)) foreach (var x in rs) x.enabled = true;
                    c.SetActive(true);
                    if (rs.Length > 0 && !Array.Exists(rs, x => x.gameObject.activeInHierarchy))
                        foreach (var x in rs) for (var a = x.transform; a != null && a != c.transform; a = a.parent) a.gameObject.SetActive(true);
                    postClones.Add(c);
                    LethalFlowPlugin.Log.LogInfo($"Im All nach draußen: Lampenmast-Kopie gebaut bei {c.transform.position}, {c.GetComponentsInChildren<Renderer>(true).Length} Modelle, {c.GetComponentsInChildren<Light>(true).Length} Lampen.");
                }
            }
            // Kopie nur zeigen, solange das Original aus ist (kein doppelter Mast)
            foreach (var c in postClones)
                if (c != null && c.activeSelf == origOn) c.SetActive(!origOn);
            if (!loggedMast)
            {
                loggedMast = true;
                LethalFlowPlugin.Log.LogInfo($"Im All nach draußen: Mast im Orbit: Original {(origOn ? "sichtbar" : "aus")}, Kopien {postClones.Count}, sichtbar={(origOn || MastShown())}, Dachleiter an={(roofLadder != null && roofLadder.activeInHierarchy)}.");
            }
        }

        private static bool loggedMast;
        private static readonly Dictionary<GameObject, Renderer[]> renderers = new Dictionary<GameObject, Renderer[]>();

        /// <summary>Ist wirklich etwas zu sehen? (an allein reicht nicht, mindestens ein Modell muss eingeschaltet sein)</summary>
        internal static bool Shown(GameObject go)
        {
            if (go == null || !go.activeInHierarchy) return false;
            if (!renderers.TryGetValue(go, out var rs)) renderers[go] = rs = go.GetComponentsInChildren<Renderer>(true);
            foreach (var x in rs) if (x != null && x.enabled && x.gameObject.activeInHierarchy) return true;
            return false;
        }

        /// <summary>Steht im Orbit eine sichtbare Mast-Kopie?</summary>
        internal static bool MastShown()
        {
            foreach (var c in postClones) if (Shown(c)) return true;
            return false;
        }

        private static void PostsRestore()
        {
            foreach (var c in postClones) if (c != null) c.SetActive(false);
        }

        private static void KeepLadder()
        {
            if (roofLadder == null) return;
            if (roofLadder.activeInHierarchy) return;
            var tr = roofLadder.transform;
            if (!roofLadder.activeSelf) roofLadder.SetActive(true);
            // Eltern-Kette aus? → an das nächste aktive Eltern-Objekt hängen
            Transform p = tr.parent;
            while (p != null && !p.gameObject.activeInHierarchy) p = p.parent;
            if (p != null && p != tr.parent)
            {
                if (ladderOldParent == null) { ladderOldParent = tr.parent; ladderOldIndex = tr.GetSiblingIndex(); }
                tr.SetParent(p, true);
            }
            if (!warnedLadder) { warnedLadder = true; LethalFlowPlugin.Log.LogWarning("Im All nach draußen: Dachleiter war wieder aus (" + (p != null ? "umgehängt an " + p.name : "kein aktives Eltern-Objekt") + ")."); }
        }

        // ---------- Vanilla-Teleport nur im erlaubten Bereich auslassen ----------
        public static bool BeforeTeleportIn(StartOfRound __instance)
        {
            if (!active) return true;
            KeepLadder();
            var me = __instance.localPlayerController;
            if (me == null || me.isPlayerDead || __instance.shipBounds == null) return true;
            // Tür zu (und nicht gerade erst): wer dann draußen steht, kommt rein – sonst wäre er ausgesperrt.
            if (!doorOpen && Time.time - doorClosedAt > 3f) return true;
            Vector3 pos = me.transform.position;
            // 0.40: erlaubter Bereich = shipBounds, oben +5 m und seitlich +1 m größer. Vorher endete er bei y 9,5 –
            // wer auf den Dachaufbauten sprang, wurde ins Schiff gesetzt (Testmeldung).
            var b = __instance.shipBounds.bounds;
            b.SetMinMax(b.min - new Vector3(1f, 0f, 1f), b.max + new Vector3(1f, 5f, 1f));
            if (!b.Contains(pos))   // Sicherheitsnetz: außerhalb Laufsteg/Dach → rein
            {
                LethalFlowPlugin.Log.LogInfo($"Im All nach draußen: Sicherheitsnetz setzt dich zurück ins Schiff (warst bei {pos}).");
                return true;
            }
            return false;
        }

        private static bool IsOutside(StartOfRound sor, PlayerControllerB p) =>
            sor.shipInnerRoomBounds != null && !sor.shipInnerRoomBounds.bounds.Contains(p.transform.position);

        // ---------- Tür ----------
        public static void BeforeButton(AnimatedObjectTrigger __instance, PlayerControllerB playerWhoTriggered)
        {
            try
            {
                if (!active || __instance == null || __instance.transform.parent == null) return;
                if (playerWhoTriggered == null || playerWhoTriggered != StartOfRound.Instance.localPlayerController) return;
                string p = __instance.transform.parent.name;
                bool open;
                if (p == "StartButton") open = true;
                else if (p == "StopButton") open = false;
                else return;
                if (Messages.IsHost) HostRequest(open, NetworkManager.ServerClientId);
                else Messages.SendToHost(MsgDoorReq, 8, w => w.WriteValueSafe(open));
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogError("Im All nach draußen (Tür): " + e.Message); }
        }

        private static void HostRequest(bool open, ulong sender)
        {
            var sor = StartOfRound.Instance;
            if (!active || sor == null || open == doorOpen) return;
            if (!open)
            {
                foreach (var pl in sor.allPlayerScripts)
                {
                    if (pl == null || !pl.isPlayerControlled || pl.isPlayerDead || !IsOutside(sor, pl)) continue;
                    string who = string.IsNullOrEmpty(pl.playerUsername) ? "Jemand" : pl.playerUsername;
                    if (sender == NetworkManager.ServerClientId) ShowStillOutside(who);
                    else Messages.SendToClient(sender, MsgTip, 128, w => w.WriteValueSafe(who));
                    return;
                }
            }
            ApplyDoor(open);
            Messages.SendToClients(MsgDoor, 8, w => w.WriteValueSafe(open));
        }

        private static void ApplyDoor(bool open)
        {
            var sor = StartOfRound.Instance;
            if (!active || sor == null || sor.shipDoorsAnimator == null) return;
            if (!open && doorOpen) doorClosedAt = Time.time;
            doorOpen = open;
            sor.shipDoorsAnimator.SetBool("Closed", !open);
        }

        private static void ShowStillOutside(string who)
        {
            if (Time.time - lastTip < 1.5f) return;
            lastTip = Time.time;
            HUDManager.Instance?.DisplayTip(L.T("Tür bleibt offen", "Door stays open"), L.T((who == "Jemand" ? "Jemand ist" : who + " ist") + " noch draußen!", (who == "Jemand" ? "Someone is" : who + " is") + " still outside!"), true);
        }

        // ---------- Draußen nichts ablegen ----------
        public static bool BeforeDiscard(PlayerControllerB __instance)
        {
            BlockedDiscard = false;
            if (!active) return true;
            var sor = StartOfRound.Instance;
            if (sor == null || __instance != sor.localPlayerController || !IsOutside(sor, __instance)) return true;
            BlockedDiscard = true;
            if (Time.time - lastTip > 1.5f)
            {
                lastTip = Time.time;
                HUDManager.Instance?.DisplayTip(L.T("Nicht hier", "Not here"), L.T("Im All kannst du draußen nichts ablegen.", "You can't drop anything outside in space."), false);
            }
            return false;
        }
    }
}
