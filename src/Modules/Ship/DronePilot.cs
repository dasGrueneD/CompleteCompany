// Drohnenpilot (Skill-Tree Team 16.11.2026)
//  SCH-7 Drohnenpilot: am Terminal "drohne fliegen" -> man fliegt die Drohne selbst. Nur gelandet und draußen,
//        höchstens 150 m vom Schiff, Akku 60 s, danach 180 s laden. Normale Beute mit der Greif-Taste aufnehmen/ablegen.
//  NEU-1 Lastenpilot: zusätzlich Leichen, Bienennester, Vogeleier und Werkzeug tragen.
//  NEU-2 Kampfpilot: 10 Schüsse pro Mond (für die ganze Crew), Schaden wie der Revolver, Cockpit mit Zielfernrohr.
//  Gewitter: Drohne landet auf dem Dach (Standby), Monitor "KEIN SIGNAL", Fliegen/Beute holen geht nicht.
// Steuerung im Reiter "Tasten" (Zusammenhang "Drohne"): WASD, Maus, Leertaste hoch, Strg/Shift runter, LMB Schuss,
// E greifen/ablegen, Q aussteigen.
// Netz: der Pilot rechnet den Flug selbst und schickt die Lage 10x pro Sekunde (Host leitet weiter). Start, Schüsse,
// Greifen und Ablegen entscheidet der Host.

using System.Collections.Generic;
using GameNetcodeStuff;
using LethalFlow.Net;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Ship
{
    internal static class DronePilot
    {
        internal const float Range = 150f, FlySeconds = 60f, Recharge = 180f, Speed = 11f, VSpeed = 6f, GrabRange = 3.5f;
        internal const int ShotsPerMoon = 10;
        internal static string StormText => L.T("Die Drohne ist nicht verfügbar, es gewittert!", "The drone is not available, there is a storm!");

        private static Menu.FlowKey kFwd, kBack, kLeft, kRight, kUp, kDown, kShoot, kGrab, kExit;
        internal static bool Installed;

        // gemeinsamer Zustand (alle PCs)
        internal static int PilotId = -1;
        internal static bool Active => PilotId >= 0;
        internal static int ShotsLeft = ShotsPerMoon;
        internal static GrabbableObject Carried;
        private static Vector3 netLocal, netLocalPrev; private static Quaternion netRot = Quaternion.identity, netRotPrev = Quaternion.identity;
        private static float netAt, netPrevAt;
        private static bool wasLanded;

        // 0.77.7: Akku in Sekunden, rechnet der Host (dp.bat an alle). Lädt in Schiffsnähe (Blitz), leert sich draußen.
        // Aussteigen mit Restakku: Drohne bleibt stehen (Parked), bis der Akku leer ist oder ein Beute-Auftrag kommt.
        internal static float Battery = FlySeconds;
        internal static bool Charging, Parked, LootQueued;
        private static Vector3 parkLocal; private static Quaternion parkRot = Quaternion.identity;
        private static float batSendAt;
        private static bool wasInTerminal;
        private static readonly List<(Renderer r, ShadowCastingMode mode, bool en)> bodySaved = new List<(Renderer, ShadowCastingMode, bool)>();
        private static GameObject bolt;
        private static LODGroup lod;

        /// <summary>Eigene Figur für die Drohnenkamera ganz zeigen (Körper an, Ego-Arme aus).</summary>
        private static void ShowBody(PlayerControllerB me)
        {
            // ohne LOD-Gruppe nur LOD0 (sonst lägen drei Modelle übereinander)
            foreach (var r in lod != null ? new Renderer[] { me.thisPlayerModel, me.thisPlayerModelLOD1, me.thisPlayerModelLOD2 } : new Renderer[] { me.thisPlayerModel })
                if (r != null) { if (!r.enabled) r.enabled = true; if (r.shadowCastingMode != ShadowCastingMode.On) r.shadowCastingMode = ShadowCastingMode.On; }
            if (me.thisPlayerModelArms != null && me.thisPlayerModelArms.enabled) me.thisPlayerModelArms.enabled = false;
        }

        // nur Pilot
        internal static bool Piloting;
        /// <summary>0.80.2: Kamera der Drohne, solange man selbst fliegt (für Ping).</summary>
        internal static Camera PilotCam => Piloting && cam != null ? cam : null;
        private static bool pendingEnter; private static float pendingSince, termQuitAt;   // 0.77.5: erst einsteigen, wenn das Terminal ganz zu ist
        private static readonly HashSet<string> seenKeys = new HashSet<string>();
        private static Vector3 pos; private static float yaw, pitch, flyStart, sendAt;
        private static Camera cam, playerCam;
        private static GameObject overlay; private static TextMeshProUGUI hud, help; private static GameObject scope;
        private static Transform hook;
        private static LineRenderer tracer; private static float tracerUntil;

        private static PlayerControllerB Me => GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
        private static bool Sk(string id) => !Skills.Skills.Active || Skills.Skills.Has(id);

        internal static void Install()
        {
            kFwd = Menu.FlowKeys.Register("drohne-vor", "Drohne vorwärts", "Drohnenpilot: vorwärts fliegen.", "Drohne", "<Keyboard>/w");
            kBack = Menu.FlowKeys.Register("drohne-zurueck", "Drohne rückwärts", "Drohnenpilot: rückwärts fliegen.", "Drohne", "<Keyboard>/s");
            kLeft = Menu.FlowKeys.Register("drohne-links", "Drohne links", "Drohnenpilot: nach links.", "Drohne", "<Keyboard>/a");
            kRight = Menu.FlowKeys.Register("drohne-rechts", "Drohne rechts", "Drohnenpilot: nach rechts.", "Drohne", "<Keyboard>/d");
            kUp = Menu.FlowKeys.Register("drohne-hoch", "Drohne hoch", "Drohnenpilot: steigen.", "Drohne", "<Keyboard>/space");
            kDown = Menu.FlowKeys.Register("drohne-runter", "Drohne runter", "Drohnenpilot: sinken.", "Drohne", "<Keyboard>/leftCtrl", "<Keyboard>/leftShift");
            kShoot = Menu.FlowKeys.Register("drohne-schuss", "Drohne schießen", "Kampfpilot: schießen (10 Schuss pro Mond).", "Drohne", "<Mouse>/leftButton");
            kGrab = Menu.FlowKeys.Register("drohne-greifen", "Drohne greifen/ablegen", "Drohnenpilot: Teil unter der Drohne aufnehmen oder ablegen.", "Drohne", "<Keyboard>/e");
            kExit = Menu.FlowKeys.Register("drohne-raus", "Drohne verlassen", "Drohnenpilot: aussteigen, die Drohne bleibt stehen, bis ihr Akku leer ist (oder holt Beute), dann fliegt sie zurück aufs Dach.", "Drohne", "<Keyboard>/q");
            foreach (var k in new[] { kFwd, kBack, kLeft, kRight, kUp, kDown, kShoot, kGrab, kExit }) k.Action?.Enable();

            Messages.OnHost("dp.req", (sender, r) => { r.ReadValueSafe(out int id); HostRequest(sender, id); });
            Messages.On("dp.note", r => { r.ReadValueSafe(out string t); Note(t); });
            Messages.On("dp.start", r => { r.ReadValueSafe(out int id); Start(id); });
            Messages.OnHost("dp.pose", (sender, r) => { r.ReadValueSafe(out int id); r.ReadValueSafe(out Vector3 p); r.ReadValueSafe(out Quaternion q); Pose(id, p, q); Relay("dp.posec", id, p, q); });
            Messages.On("dp.posec", r => { r.ReadValueSafe(out int id); r.ReadValueSafe(out Vector3 p); r.ReadValueSafe(out Quaternion q); Pose(id, p, q); });
            Messages.OnHost("dp.end", (sender, r) => { r.ReadValueSafe(out int id); r.ReadValueSafe(out Vector3 l); r.ReadValueSafe(out Quaternion q); HostEnd(id, l, q); });
            Messages.On("dp.stop", r => { r.ReadValueSafe(out int id); r.ReadValueSafe(out bool park); r.ReadValueSafe(out Vector3 l); r.ReadValueSafe(out Quaternion q); Stop(id, park, l, q); });
            Messages.On("dp.bat", r => { r.ReadValueSafe(out float b); r.ReadValueSafe(out bool c); if (!Messages.IsHost) { Battery = b; Charging = c; } });
            Messages.On("dp.unpark", r => { Parked = false; });
            Messages.OnHost("dp.shoot", (sender, r) => { r.ReadValueSafe(out int id); r.ReadValueSafe(out Vector3 o); r.ReadValueSafe(out Vector3 d); HostShoot(id, o, d); });
            Messages.On("dp.shot", r => { r.ReadValueSafe(out Vector3 a); r.ReadValueSafe(out Vector3 b); r.ReadValueSafe(out int left); Shot(a, b, left); });
            Messages.OnHost("dp.grab", (sender, r) => { r.ReadValueSafe(out int id); r.ReadValueSafe(out ulong obj); HostGrab(id, obj); });
            Messages.On("dp.grabc", r => { r.ReadValueSafe(out ulong obj); Grab(obj); });
            Messages.OnHost("dp.drop", (sender, r) => { r.ReadValueSafe(out int id); r.ReadValueSafe(out Vector3 p); HostDrop(id, p); });
            Messages.On("dp.dropc", r => { r.ReadValueSafe(out Vector3 p); Drop(p); });
            Messages.OnReset += () => { if (Piloting) Leave(); PilotId = -1; Carried = null; Battery = FlySeconds; Charging = false; Parked = false; LootQueued = false; };

            var go = new GameObject("LethalFlow Drohnenpilot");
            Object.DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.AddComponent<DronePilotRunner>();
            // 0.77.5 (Drohne ließ sich nicht fliegen/verlassen, Pausenmenü ging auf): ESC = aussteigen, kein Pausenmenü beim Fliegen
            var h = LethalFlowPlugin.H;
            h.Patch(HarmonyLib.AccessTools.Method(typeof(PlayerControllerB), "OpenMenu_performed"), prefix: new HarmonyLib.HarmonyMethod(typeof(DronePilot), nameof(EscPrefix)));
            h.Patch(HarmonyLib.AccessTools.Method(typeof(QuickMenuManager), "OpenQuickMenu"), prefix: new HarmonyLib.HarmonyMethod(typeof(DronePilot), nameof(NoQuickMenu)));
            // 0.79.4: Vanilla Look_performed macht bei inSpecialMenu den Mauszeiger sichtbar, sobald man die Maus bewegt
            h.Patch(HarmonyLib.AccessTools.Method(typeof(PlayerControllerB), "Look_performed"), prefix: new HarmonyLib.HarmonyMethod(typeof(DronePilot), nameof(NoLookCursor)));
            // 0.78.3: beim Fliegen kein Tastaturklackern vom Terminal
            h.Patch(HarmonyLib.AccessTools.Method(typeof(RoundManager), nameof(RoundManager.PlayRandomClip)), prefix: new HarmonyLib.HarmonyMethod(typeof(DronePilot), nameof(NoKeyClick)));
            Installed = true;
            Skills.SkillLogic.MarkDone("SCH-7"); Skills.SkillLogic.MarkDone("NEU-1"); Skills.SkillLogic.MarkDone("NEU-2");
            LethalFlowPlugin.Log.LogInfo("Drohnenpilot: aktiv.");
        }

        // ---------- Gewitter ----------
        internal static bool Storm(StartOfRound sor) =>
            sor != null && !sor.inShipPhase && sor.currentLevel != null && sor.currentLevel.currentWeather == LevelWeatherType.Stormy;

        /// <summary>Gewitter: Drohne steht auf dem Dach (Standby).</summary>
        internal static bool RoofPose(StartOfRound sor, out Vector3 p, out Quaternion look)
        {
            p = default; look = Quaternion.identity;
            if (sor?.elevatorTransform == null) return false;
            var ship = sor.elevatorTransform;
            p = ship.TransformPoint(new Vector3(1.5f, 7.25f, -6.4f));
            look = Quaternion.LookRotation(ship.forward, ship.up);
            return true;
        }

        // ---------- Anfrage (Terminal) ----------
        internal static string TerminalCmd()
        {
            if (Skills.Skills.Active && !Skills.Skills.Has("SCH-7")) return L.T("GESPERRT: Erst im Skill-Tree freischalten (Team: Drohnenpilot).", "LOCKED: unlock it in the skill tree first (Team: Drone Pilot).");
            var sor = StartOfRound.Instance; var me = Me;
            if (sor == null || me == null) return L.T("Keine Verbindung zur Drohne.", "No connection to the drone.");
            string why = Refuse(sor, (int)me.playerClientId, true);
            if (why != null) return why;
            if (Messages.IsHost) HostRequest(NetworkManager.ServerClientId, (int)me.playerClientId);
            else Messages.SendToHost("dp.req", 8, w => w.WriteValueSafe((int)me.playerClientId));
            return L.T("Verbinde mit der Drohne ...", "Connecting to the drone ...");
        }

        private static string Refuse(StartOfRound sor, int id, bool local)
        {
            if (sor.inShipPhase || !sor.shipHasLanded || sor.shipIsLeaving) return L.T("Die Drohne fliegt nur, wenn das Schiff gelandet ist.", "The drone only flies when the ship has landed.");
            if (sor.currentLevel != null && sor.currentLevel.levelID == 3) return L.T("Auf dem Firmenmond fliegt die Drohne nicht.", "The drone doesn't fly on the company moon.");
            if (Storm(sor)) return StormText;
            if (Active) return PilotId == id ? L.T("Du fliegst die Drohne schon.", "You are already flying the drone.") : L.T("Jemand anderes fliegt die Drohne gerade.", "Someone else is flying the drone right now.");
            if (DroneLoot.Installed && DroneLoot.Busy) return L.T("Die Drohne holt gerade Beute.", "The drone is fetching loot right now.");
            if (Battery < 3f) return L.T($"Der Drohnen-Akku ist leer ({Mathf.FloorToInt(Battery)} s). Er lädt am Schiff, voll in {Mathf.CeilToInt((FlySeconds - Battery) * Recharge / FlySeconds)} s.", $"The drone battery is empty ({Mathf.FloorToInt(Battery)} s). It charges at the ship, full in {Mathf.CeilToInt((FlySeconds - Battery) * Recharge / FlySeconds)} s.");
            return null;
        }

        private static void HostRequest(ulong sender, int id)
        {
            var sor = StartOfRound.Instance;
            if (sor == null) return;
            string why = Skills.Skills.Active && !Skills.Skills.Has("SCH-7") ? L.T("Drohnenpilot ist nicht freigeschaltet.", "Drone pilot is not unlocked.") : Refuse(sor, id, false);
            var p = id >= 0 && id < sor.allPlayerScripts.Length ? sor.allPlayerScripts[id] : null;
            if (why == null && (p == null || p.isPlayerDead || !p.isPlayerControlled)) why = L.T("Kein Pilot.", "No pilot.");
            if (why != null)
            {
                if (sender == NetworkManager.ServerClientId) Note(why);
                else Messages.SendToClient(sender, "dp.note", 16 + why.Length * 4, w => w.WriteValueSafe(why));
                return;
            }
            Start(id);
            Messages.SendToClients("dp.start", 8, w => w.WriteValueSafe(id));
        }

        private static void Note(string t)
        {
            HUDManager.Instance?.DisplayTip(L.T("Drohne", "Drone"), t);
            if (t == StormText) Jarvis.ShipLog.Say(t);
        }

        // ---------- Start / Ende ----------
        private static void Start(int id)
        {
            PilotId = id; Parked = false;
            var sor = StartOfRound.Instance;
            if (sor?.elevatorTransform != null)
            {
                Vector3 p = DroneBody.HasPose ? DroneBody.Pos : sor.elevatorTransform.TransformPoint(new Vector3(1.5f, 11f, -6.4f));
                Quaternion q = DroneBody.HasPose ? DroneBody.Look : sor.elevatorTransform.rotation;
                netLocal = netLocalPrev = sor.elevatorTransform.InverseTransformPoint(p);
                netRot = netRotPrev = Quaternion.Inverse(sor.elevatorTransform.rotation) * q;
                netAt = netPrevAt = Time.time;
            }
            var me = Me;
            // 0.77.5: nicht mitten im Terminal-Befehl umschalten, sondern im nächsten Frame, wenn das Terminal zu ist
            if (me != null && (int)me.playerClientId == id) { pendingEnter = true; pendingSince = Time.time; termQuitAt = 0f; }
            LethalFlowPlugin.Log.LogInfo($"Drohnenpilot: Spieler {id} fliegt.");
        }

        private static void HostEnd(int id) => HostEnd(id, netLocal, netRot);

        private static void HostEnd(int id, Vector3 local, Quaternion rot)
        {
            if (PilotId != id) return;
            if (Carried != null) { var p = Carried.transform.position; Drop(p); Messages.SendToClients("dp.dropc", 16, w => w.WriteValueSafe(p)); }
            var sor = StartOfRound.Instance;
            // Restakku: Drohne bleibt stehen (waagerecht), sonst zurück aufs Dach
            bool park = Battery > 0.5f && sor != null && !Storm(sor) && !sor.inShipPhase && sor.shipHasLanded && !sor.shipIsLeaving;
            var flat = Quaternion.Euler(0f, rot.eulerAngles.y, 0f);
            Stop(id, park, local, flat);
            Messages.SendToClients("dp.stop", 48, w => { w.WriteValueSafe(id); w.WriteValueSafe(park); w.WriteValueSafe(local); w.WriteValueSafe(flat); });
            if (LootQueued)
            {
                LootQueued = false;
                LethalFlowPlugin.Log.LogInfo("Drohnenpilot: anstehender Beute-Auftrag startet.");
                DroneLoot.HostStart();
            }
        }

        private static void Stop(int id, bool park, Vector3 local, Quaternion rot)
        {
            if (PilotId != id) return;
            PilotId = -1; pendingEnter = false;
            Parked = park; parkLocal = local; parkRot = rot;
            if (Piloting) Leave();
            LethalFlowPlugin.Log.LogInfo($"Drohnenpilot: Flug beendet{(park ? $", Drohne bleibt stehen (Akku {Battery:0} s)" : "")}.");
        }

        // ---------- Akku (Host rechnet, alle zeigen) ----------
        /// <summary>Nah am Schiff (Dach/Laufsteg/Tür), dort lädt die Drohne.</summary>
        internal static bool NearShip(StartOfRound sor, Vector3 world)
        {
            var l = sor.elevatorTransform.InverseTransformPoint(world);
            return Mathf.Abs(l.x - 1.5f) < 12f && Mathf.Abs(l.z + 6.4f) < 14f && l.y > -4f && l.y < 25f;
        }

        internal static void HostBattery()
        {
            if (!Messages.IsHost) return;
            var sor = StartOfRound.Instance;
            if (sor == null || sor.elevatorTransform == null) return;
            float dt = Time.deltaTime;
            bool landed = !sor.inShipPhase && sor.shipHasLanded;
            if (!landed) { Battery = FlySeconds; Charging = false; }
            else
            {
                Vector3 at = DroneBody.HasPose ? DroneBody.Pos : sor.elevatorTransform.TransformPoint(new Vector3(1.5f, 11f, -6.4f));
                bool outside = Active || Parked;
                bool near = NearShip(sor, at);
                // 0.77.10: am Schiff abgestellt = gleich zurück aufs Dach (dort lädt sie), nicht ewig daneben schweben
                if (Parked && near && !Active) { Parked = false; Messages.SendToClients("dp.unpark", 8, w => w.WriteValueSafe((byte)0)); LethalFlowPlugin.Log.LogInfo("Drohnenpilot: am Schiff abgestellt, Drohne fliegt aufs Dach."); }
                if (outside && !near) { Battery -= dt; Charging = false; }
                else if (near || !outside) { Battery += dt * FlySeconds / Recharge; Charging = Battery < FlySeconds; }
                Battery = Mathf.Clamp(Battery, 0f, FlySeconds);
                if (Battery <= 0f)
                {
                    if (Active) { if (Piloting) End(L.T("Akku leer, die Drohne fliegt zurück aufs Dach.", "Battery empty, the drone flies back to the roof.")); else HostEnd(PilotId); }
                    else if (Parked) { Parked = false; Messages.SendToClients("dp.unpark", 8, w => w.WriteValueSafe((byte)0)); LethalFlowPlugin.Log.LogInfo("Drohnenpilot: Akku leer, Drohne fliegt zurück aufs Dach."); }
                }
            }
            if (Time.unscaledTime >= batSendAt)
            {
                batSendAt = Time.unscaledTime + 0.25f;
                float b = Battery; bool c = Charging;
                Messages.SendToClients("dp.bat", 16, w => { w.WriteValueSafe(b); w.WriteValueSafe(c); });
            }
        }

        private static void Enter(PlayerControllerB me)
        {
            var sor = StartOfRound.Instance;
            playerCam = me.gameplayCamera;
            if (playerCam == null) return;
            if (cam == null)
            {
                var go = new GameObject("LethalFlow Pilotenkamera");
                Object.DontDestroyOnLoad(go);
                cam = go.AddComponent<Camera>();
                cam.CopyFrom(playerCam);
                var data = go.AddComponent<HDAdditionalCameraData>();
                var src = playerCam.GetComponent<HDAdditionalCameraData>();
                if (src != null) src.CopyTo(data);
                // Nachtsicht-Licht des Spielers mitnehmen, sonst ist nachts alles schwarz
                if (me.nightVision != null) { var nv = Object.Instantiate(me.nightVision.gameObject, go.transform, false); nv.transform.localPosition = Vector3.zero; nv.transform.localRotation = Quaternion.identity; nv.SetActive(true); var l = nv.GetComponent<Light>(); if (l != null) l.enabled = true; }
            }
            cam.targetTexture = playerCam.targetTexture;
            // 0.77.7: ohne Helm-Visier/UI-Ebene (sonst schwebt der eigene Helm im Bild), wie BodyCam
            cam.cullingMask = (playerCam.cullingMask | (1 << 0)) & ~LayerMask.GetMask("Ignore Raycast", "UI", "HelmetVisor") | 1 << MoonCam.Layer;
            cam.fieldOfView = 70f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 600f;
            DroneBody.HideFrom.Add(cam);
            pos = DroneBody.HasPose ? DroneBody.Pos : sor.elevatorTransform.TransformPoint(new Vector3(1.5f, 11f, -6.4f));
            var e = (DroneBody.HasPose ? DroneBody.Look : sor.elevatorTransform.rotation).eulerAngles;
            yaw = e.y; pitch = 10f;
            flyStart = Time.time; sendAt = 0f;
            Piloting = true;
            me.disableMoveInput = true; me.disableInteract = true; me.inSpecialMenu = true;
            if (me.quickMenuManager != null && me.quickMenuManager.isMenuOpen) me.quickMenuManager.CloseQuickMenu();
            Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
            // 0.77.7: eigene Figur ganz zeigen (der Besitzer sieht sonst nur Schatten + Ego-Arme)
            bodySaved.Clear();
            foreach (var r in new Renderer[] { me.thisPlayerModel, me.thisPlayerModelLOD1, me.thisPlayerModelLOD2 })
                if (r != null) bodySaved.Add((r, r.shadowCastingMode, r.enabled));
            if (me.thisPlayerModelArms != null) { var a = me.thisPlayerModelArms; bodySaved.Add((a, a.shadowCastingMode, a.enabled)); }
            // 0.77.11 (Test 07710: Körper unsichtbar): LOD-Gruppe auf LOD0 festhalten (aus der Entfernung schaltet sie sonst auf LOD1/2,
            // die beim Besitzer nur Schatten sind), jeden Frame erzwingen (andere Mods setzen evtl. zurück)
            lod = me.thisPlayerModel != null ? me.thisPlayerModel.GetComponentInParent<LODGroup>() : null;
            if (lod != null) lod.ForceLOD(0);
            ShowBody(me);
            try
            {
                var m = me.thisPlayerModel;
                LethalFlowPlugin.Log.LogInfo($"Drohnenpilot: Körper layer={(m != null ? LayerMask.LayerToName(m.gameObject.layer) : "-")} inMaske={(m != null && (cam.cullingMask & (1 << m.gameObject.layer)) != 0)} lod={(lod != null ? lod.name : "-")} " +
                    $"LOD1={(me.thisPlayerModelLOD1 != null ? me.thisPlayerModelLOD1.enabled + "/" + me.thisPlayerModelLOD1.shadowCastingMode : "-")} LOD2={(me.thisPlayerModelLOD2 != null ? me.thisPlayerModelLOD2.enabled + "/" + me.thisPlayerModelLOD2.shadowCastingMode : "-")}");
            }
            catch { }
            wasInTerminal = me.inTerminalMenu;
            seenKeys.Clear();
            LethalFlowPlugin.Log.LogInfo("Drohnenpilot: eingestiegen. Tasten: " + string.Join(", ", System.Array.ConvertAll(new[] { kFwd, kBack, kLeft, kRight, kUp, kDown, kShoot, kGrab, kExit },
                k => k.Id + "=" + k.Path + (k.Action != null && k.Action.enabled ? "" : " (AUS)"))));
            playerCam.enabled = false;
            cam.enabled = true;
            // 0.78.3: Ton kommt von der Drohne, nicht von der Figur; eigenes Fadenkreuz aus
            try { me.ChangeAudioListenerToObject(cam.gameObject); } catch (System.Exception ex) { LethalFlowPlugin.Log.LogWarning("Drohnenpilot: Hörer: " + ex.Message); }
            Gameplay.CrossHair.SetHidden(true);
            ShowOverlay(true);
            try { HUDManager.Instance?.HideHUD(true); } catch { }   // 0.69.7: Inventar usw. nicht durchscheinen lassen
        }

        private static void Leave()
        {
            Piloting = false; pendingEnter = false;
            var me = Me;
            if (me != null) { me.disableMoveInput = false; me.disableInteract = false; me.inSpecialMenu = false; }
            foreach (var (r, mode, en) in bodySaved) if (r != null) { r.shadowCastingMode = mode; r.enabled = en; }
            bodySaved.Clear();
            if (lod != null) { lod.ForceLOD(-1); lod = null; }
            // 0.77.7: wer vom Terminal aus geflogen ist, steht nach dem Aussteigen wieder normal da
            if (me != null && me.inTerminalMenu) { var t = Object.FindObjectOfType<Terminal>(); if (t != null && t.terminalInUse) t.QuitTerminal(); }
            Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
            if (me != null && playerCam != null && !me.isPlayerDead) { try { me.ChangeAudioListenerToObject(playerCam.gameObject); } catch { } }
            Gameplay.CrossHair.SetHidden(false);
            if (cam != null) cam.enabled = false;
            MoonCam.WeatherOff(cam);
            if (playerCam != null) playerCam.enabled = true;
            ShowOverlay(false);
            try { HUDManager.Instance?.HideHUD(false); } catch { }
        }

        /// <summary>Pilot steigt aus (Taste, Akku leer, Tod ...).</summary>
        internal static void End(string why)
        {
            if (!Piloting) return;
            var me = Me; int id = me != null ? (int)me.playerClientId : PilotId;
            if (why != null) HUDManager.Instance?.DisplayTip(L.T("Drohne", "Drone"), why);
            var sor = StartOfRound.Instance;
            Vector3 l = sor != null && sor.elevatorTransform != null ? sor.elevatorTransform.InverseTransformPoint(pos) : netLocal;
            Quaternion q = sor != null && sor.elevatorTransform != null ? Quaternion.Inverse(sor.elevatorTransform.rotation) * Quaternion.Euler(0f, yaw, 0f) : netRot;
            if (Messages.IsHost) HostEnd(id, l, q);
            else { Leave(); Messages.SendToHost("dp.end", 48, w => { w.WriteValueSafe(id); w.WriteValueSafe(l); w.WriteValueSafe(q); }); }
        }

        // ---------- Lage ----------
        private static void Pose(int id, Vector3 local, Quaternion rot)
        {
            if (id != PilotId) return;
            var me = Me; if (Piloting && me != null && (int)me.playerClientId == id) return;
            netLocalPrev = netLocal; netRotPrev = netRot; netPrevAt = netAt;
            netLocal = local; netRot = rot; netAt = Time.time;
        }

        private static void Relay(string name, int id, Vector3 p, Quaternion q) =>
            Messages.SendToClients(name, 48, w => { w.WriteValueSafe(id); w.WriteValueSafe(p); w.WriteValueSafe(q); });

        /// <summary>Für DroneBody: Lage der gesteuerten Drohne.</summary>
        internal static bool Tick(StartOfRound sor, out Vector3 p, out Quaternion look)
        {
            p = default; look = Quaternion.identity;
            // Schüsse pro Mond: bei jeder Landung neu (auf allen PCs gleich)
            bool landed = sor != null && !sor.inShipPhase;
            if (landed && !wasLanded) ShotsLeft = ShotsPerMoon;
            wasLanded = landed;
            if (Parked && (sor == null || (DroneLoot.Installed && DroneLoot.Busy) || Storm(sor) || sor.inShipPhase || !sor.shipHasLanded || sor.shipIsLeaving)) Parked = false;
            if (!Active && Parked && sor?.elevatorTransform != null)
            {
                var sh = sor.elevatorTransform;
                p = sh.TransformPoint(parkLocal) + sh.up * (Mathf.Sin(Time.time * 1.6f) * 0.08f);   // schwebt auf der Stelle
                look = sh.rotation * parkRot;
                UpdateHook();
                return true;
            }
            if (!Active || sor?.elevatorTransform == null) { UpdateHook(); return false; }
            var ship = sor.elevatorTransform;
            if (Piloting) { p = pos; look = Quaternion.Euler(pitch, yaw, 0f); }
            else
            {
                float span = Mathf.Max(0.05f, netAt - netPrevAt);
                float k = Mathf.Clamp01((Time.time - netAt) / span);   // eine Meldung hinterher, dafür weich
                p = ship.TransformPoint(Vector3.Lerp(netLocalPrev, netLocal, k));
                look = ship.rotation * Quaternion.Slerp(netRotPrev, netRot, k);
            }
            UpdateHook(p);
            return true;
        }

        private static void UpdateHook(Vector3? at = null)
        {
            if (Carried == null) return;
            if (hook == null) { var go = new GameObject("LethalFlow Pilotenhaken"); Object.DontDestroyOnLoad(go); hook = go.transform; }
            if (at.HasValue) hook.position = at.Value - Vector3.up * 0.6f;
        }

        // ---------- Fliegen (nur Pilot) ----------
        /// <summary>ESC beim Fliegen: aussteigen statt Pausenmenü.</summary>
        public static bool EscPrefix(PlayerControllerB __instance)
        {
            if (!Piloting || __instance != Me) return true;
            End(null);
            return false;
        }

        public static bool NoQuickMenu() => !Piloting && !pendingEnter;
        public static bool NoLookCursor(PlayerControllerB __instance) => !(Piloting && __instance == Me);

        private static Terminal termRef;
        public static bool NoKeyClick(AudioClip[] clipsArray, ref int __result)
        {
            if (!Piloting && !pendingEnter) return true;
            if (termRef == null) termRef = Object.FindObjectOfType<Terminal>();
            if (termRef == null || clipsArray == null || clipsArray != termRef.keyboardClips) return true;
            __result = -1;
            return false;
        }

        private static void TryEnter()
        {
            var me = Me; var sor = StartOfRound.Instance;
            if (me == null || sor == null || PilotId != (int)me.playerClientId) { pendingEnter = false; return; }
            // 0.77.7: Terminal bleibt offen, die Figur tippt weiter (Terminal-Animation sehen alle). Nur das Eingabefeld
            // wird abgeschaltet, damit die Flugtasten nicht ins Terminal tippen. Ein Frame warten (nicht mitten im Befehl umschalten).
            if (Time.time - pendingSince < 0.15f) return;
            NoTyping(Object.FindObjectOfType<Terminal>());
            pendingEnter = false;
            Enter(me);
        }

        private static void NoTyping(Terminal t)
        {
            if (t == null || !t.terminalInUse) return;
            try
            {
                if (t.screenText != null && (t.screenText.isFocused || t.screenText.caretPosition >= 0)) { t.screenText.DeactivateInputField(); t.screenText.ReleaseSelection(); }
                if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null) EventSystem.current.SetSelectedGameObject(null);
            }
            catch { }
        }

        private static void Seen(string what) { if (seenKeys.Add(what)) LethalFlowPlugin.Log.LogInfo("Drohnenpilot: Eingabe " + what + " erkannt."); }

        internal static void Fly()
        {
            if (pendingEnter) { TryEnter(); return; }
            if (!Piloting) return;
            var sor = StartOfRound.Instance; var me = Me;
            if (sor == null || me == null || sor.elevatorTransform == null) { End(null); return; }
            if (me.isPlayerDead) { End(null); return; }
            if (sor.inShipPhase || sor.shipIsLeaving || !sor.shipHasLanded) { End(L.T("Das Schiff hebt ab, die Drohne kehrt zurück.", "The ship is taking off, the drone returns.")); return; }
            if (Storm(sor)) { End(StormText); return; }
            float left = Battery;
            if (left <= 0f) { End(L.T("Akku leer, die Drohne fliegt zurück aufs Dach.", "Battery empty, the drone flies back to the roof.")); return; }
            if (kExit.Action != null && kExit.Action.WasPressedThisFrame()) { End(null); return; }
            if (me.quickMenuManager != null && me.quickMenuManager.isMenuOpen) { me.quickMenuManager.CloseQuickMenu(); Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
            // Terminal per ESC/TAB verlassen = aussteigen
            if (wasInTerminal && !me.inTerminalMenu) { End(null); return; }
            if (me.inTerminalMenu) { var t = Object.FindObjectOfType<Terminal>(); if (t != null && t.screenText != null && t.screenText.isFocused) NoTyping(t); }
            if (playerCam != null && cam.targetTexture != playerCam.targetTexture) cam.targetTexture = playerCam.targetTexture;
            ShowBody(me);
            // 0.77.7: kein Mauszeiger und keine Terminal-Hand ("Access terminal") im Drohnenbild
            if (Cursor.visible || Cursor.lockState != CursorLockMode.Locked) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
            if (me.cursorIcon != null && me.cursorIcon.enabled) me.cursorIcon.enabled = false;
            if (me.cursorTip != null && me.cursorTip.text.Length > 0) me.cursorTip.text = "";
            Gameplay.CrossHair.SetHidden(true);

            // Blick (Maus)
            var acts = IngamePlayerSettings.Instance != null && IngamePlayerSettings.Instance.playerInput != null ? IngamePlayerSettings.Instance.playerInput.actions : InputSystem.actions;
            var lookAct = acts != null ? acts.FindAction("Look") : null;
            Vector2 d = lookAct != null ? lookAct.ReadValue<Vector2>() : Vector2.zero;
            if (d.sqrMagnitude > 0.01f) Seen("Maus");
            float sens = IngamePlayerSettings.Instance != null ? IngamePlayerSettings.Instance.settings.lookSensitivity * 0.008f : 0.08f;
            yaw += d.x * sens; pitch = Mathf.Clamp(pitch - d.y * sens, -80f, 85f);

            // Bewegung
            Vector3 v = Vector3.zero;
            Quaternion flat = Quaternion.Euler(0f, yaw, 0f);
            if (kFwd.Pressed) { v += flat * Vector3.forward; Seen(kFwd.Id); }
            if (kBack.Pressed) { v -= flat * Vector3.forward; Seen(kBack.Id); }
            if (kRight.Pressed) { v += flat * Vector3.right; Seen(kRight.Id); }
            if (kLeft.Pressed) { v -= flat * Vector3.right; Seen(kLeft.Id); }
            // 0.77.5: Ersatz über die Spiel-Bewegung (WASD/Stick), falls eine eigene Taste nicht ankommt
            var moveAct = acts != null ? acts.FindAction("Move") : null;
            Vector2 mv = moveAct != null && moveAct.enabled ? moveAct.ReadValue<Vector2>() : Vector2.zero;
            if (v == Vector3.zero && mv.sqrMagnitude > 0.04f) { v = flat * new Vector3(mv.x, 0f, mv.y); Seen("Spiel-Move"); }
            v = Vector3.ClampMagnitude(v, 1f) * Speed;
            if (kUp.Pressed) { v.y += VSpeed; Seen(kUp.Id); }
            if (kDown.Pressed) { v.y -= VSpeed; Seen(kDown.Id); }
            Vector3 delta = v * Time.deltaTime;
            if (delta.sqrMagnitude > 0.000001f)
            {
                int mask = sor.collidersAndRoomMaskAndDefault;
                if (Physics.SphereCast(pos, 0.5f, delta.normalized, out var hit, delta.magnitude + 0.05f, mask, QueryTriggerInteraction.Ignore))
                    delta = delta.normalized * Mathf.Max(0f, hit.distance - 0.05f);
                pos += delta;
            }
            // Grenzen: 150 m vom Schiff, nicht ins Gebäude (liegt weit unter der Oberfläche), nicht zu hoch
            Vector3 s = sor.elevatorTransform.position;
            Vector3 flatOff = new Vector3(pos.x - s.x, 0f, pos.z - s.z);
            if (flatOff.magnitude > Range) { flatOff = flatOff.normalized * Range; pos.x = s.x + flatOff.x; pos.z = s.z + flatOff.z; }
            pos.y = Mathf.Clamp(pos.y, s.y - 40f, s.y + 80f);

            cam.transform.SetPositionAndRotation(pos, Quaternion.Euler(pitch, yaw, 0f));
            MoonCam.Weather(cam, sor, true);   // der Pilot sitzt im Schiff, dort ist der Regen des Spiels aus

            // Aktionen
            if (kShoot.Action != null && kShoot.Action.WasPressedThisFrame()) TryShoot(me);
            if (kGrab.Action != null && kGrab.Action.WasPressedThisFrame()) TryGrab(me);

            // Lage senden (10x pro Sekunde)
            if (Time.time >= sendAt)
            {
                sendAt = Time.time + 0.1f;
                Vector3 l = sor.elevatorTransform.InverseTransformPoint(pos);
                Quaternion q = Quaternion.Inverse(sor.elevatorTransform.rotation) * Quaternion.Euler(pitch, yaw, 0f);
                int id = (int)me.playerClientId;
                if (Messages.IsHost) Relay("dp.posec", id, l, q);
                else Messages.SendToHost("dp.pose", 48, w => { w.WriteValueSafe(id); w.WriteValueSafe(l); w.WriteValueSafe(q); });
            }
            Draw(left);
        }

        // ---------- Schießen ----------
        private static void TryShoot(PlayerControllerB me)
        {
            if (!Sk("NEU-2")) { HUDManager.Instance?.DisplayTip(L.T("Drohne", "Drone"), L.T("Keine Waffe an Bord. Erst im Skill-Tree freischalten (Team: Kampfpilot).", "No weapon on board. Unlock it in the skill tree first (Team: Combat Pilot).")); return; }
            if (ShotsLeft <= 0) { HUDManager.Instance?.DisplayTip(L.T("Drohne", "Drone"), L.T("Keine Schüsse mehr auf diesem Mond.", "No shots left on this moon.")); return; }
            Vector3 o = cam.transform.position, d = cam.transform.forward;
            int id = (int)me.playerClientId;
            if (Messages.IsHost) HostShoot(id, o, d);
            else Messages.SendToHost("dp.shoot", 40, w => { w.WriteValueSafe(id); w.WriteValueSafe(o); w.WriteValueSafe(d); });
        }

        private static readonly RaycastHit[] hits = new RaycastHit[24];
        private static void HostShoot(int id, Vector3 o, Vector3 d)
        {
            var sor = StartOfRound.Instance;
            if (sor == null || id != PilotId || ShotsLeft <= 0 || (Skills.Skills.Active && !Skills.Skills.Has("NEU-2"))) return;
            ShotsLeft--;
            var shooter = id >= 0 && id < sor.allPlayerScripts.Length ? sor.allPlayerScripts[id] : null;
            d.Normalize();
            Vector3 end = o + d * 80f;
            int n = Physics.RaycastNonAlloc(o + d * 0.6f, d, hits, 80f, sor.collidersAndRoomMaskAndDefault | (1 << 19), QueryTriggerInteraction.Collide);
            System.Array.Sort(hits, 0, n, Comparer<RaycastHit>.Create((a, b) => a.distance.CompareTo(b.distance)));
            for (int i = 0; i < n; i++)
            {
                var col = hits[i].collider;
                if (col == null) continue;
                var ai = col.GetComponent<EnemyAICollisionDetect>();
                if (ai != null && ai.mainScript != null)
                {
                    if (ai.mainScript.isEnemyDead) continue;
                    end = hits[i].point;
                    int dmg = Mathf.Max(1, LethalFlow.Modules.Gameplay.Rifle.RevMonsterDamage);
                    try { ai.mainScript.HitEnemyOnLocalClient(dmg, d, shooter, true); } catch (System.Exception e) { LethalFlowPlugin.Log.LogWarning("Drohnenschuss: " + e.Message); }
                    break;
                }
                if (col.isTrigger) continue;
                end = hits[i].point;
                break;
            }
            int left = ShotsLeft;
            Shot(o, end, left);
            Messages.SendToClients("dp.shot", 40, w => { w.WriteValueSafe(o); w.WriteValueSafe(end); w.WriteValueSafe(left); });
        }

        private static AudioClip shotClip; private static bool shotClipLooked;
        private static void Shot(Vector3 a, Vector3 b, int left)
        {
            ShotsLeft = left;
            if (tracer == null)
            {
                var go = new GameObject("LethalFlow Drohnenschuss");
                Object.DontDestroyOnLoad(go);
                tracer = go.AddComponent<LineRenderer>();
                tracer.material = new Material(Shader.Find("HDRP/Unlit")) { color = new Color(1f, 0.85f, 0.4f) };
                tracer.startWidth = 0.05f; tracer.endWidth = 0.02f; tracer.positionCount = 2;
            }
            // 0.78.3: die anderen sehen den Schuss aus dem Lauf vorne an der Drohne kommen
            Vector3 from = !Piloting && DroneBody.HasMuzzle && (DroneBody.Muzzle - a).sqrMagnitude < 9f ? DroneBody.Muzzle : a - Vector3.up * 0.3f;
            tracer.SetPosition(0, from); tracer.SetPosition(1, b);
            tracer.enabled = true; tracerUntil = Time.time + 0.08f;
            if (!shotClipLooked)
            {
                shotClipLooked = true;
                foreach (var it in StartOfRound.Instance.allItemsList.itemsList)
                {
                    var sg = it != null && it.spawnPrefab != null ? it.spawnPrefab.GetComponent<ShotgunItem>() : null;
                    if (sg != null && sg.gunShootSFX != null && sg.gunShootSFX.Length > 0) { shotClip = sg.gunShootSFX[0]; break; }
                }
            }
            if (shotClip != null) AudioSource.PlayClipAtPoint(shotClip, a, 0.7f);
        }

        internal static void TracerTick() { if (tracer != null && tracer.enabled && Time.time > tracerUntil) tracer.enabled = false; }

        // ---------- Greifen ----------
        internal static bool Carryable(GrabbableObject g, bool lastenpilot)
        {
            if (g == null || g.itemProperties == null || !g.gameObject.activeInHierarchy) return false;
            if (!g.grabbable || g.isHeld || g.isPocketed || g.isHeldByEnemy || g.playerHeldBy != null || g.deactivated || g.isInFactory) return false;
            bool special = g is RagdollGrabbableObject || g is KiwiBabyItem || DroneLoot.IsHive(g) || !g.itemProperties.isScrap;
            if (special && !lastenpilot) return false;
            return g.NetworkObject != null && g.NetworkObject.IsSpawned;
        }

        private static void TryGrab(PlayerControllerB me)
        {
            int id = (int)me.playerClientId;
            if (Carried != null)
            {
                Vector3 p = Carried.transform.position;
                if (Messages.IsHost) HostDrop(id, p); else Messages.SendToHost("dp.drop", 24, w => { w.WriteValueSafe(id); w.WriteValueSafe(p); });
                return;
            }
            bool lp = Sk("NEU-1");
            GrabbableObject best = null; float bd = GrabRange; bool blocked = false;
            foreach (var g in Object.FindObjectsOfType<GrabbableObject>())
            {
                if (g == null) continue;
                float dist = Vector3.Distance(g.transform.position, pos);
                if (dist > GrabRange) continue;
                if (!Carryable(g, lp)) { if (Carryable(g, true)) blocked = true; continue; }
                if (dist < bd) { bd = dist; best = g; }
            }
            if (best == null)
            {
                HUDManager.Instance?.DisplayTip(L.T("Drohne", "Drone"), blocked ? L.T("Das kann nur der Lastenpilot tragen (Skill-Tree, Team).", "Only the cargo pilot can carry that (skill tree, team).") : L.T("Nichts in Reichweite unter der Drohne.", "Nothing in reach below the drone."));
                return;
            }
            ulong obj = best.NetworkObjectId;
            if (Messages.IsHost) HostGrab(id, obj); else Messages.SendToHost("dp.grab", 16, w => { w.WriteValueSafe(id); w.WriteValueSafe(obj); });
        }

        private static GrabbableObject Find(ulong obj)
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || nm.SpawnManager == null || !nm.SpawnManager.SpawnedObjects.TryGetValue(obj, out var no) || no == null) return null;
            return no.GetComponent<GrabbableObject>();
        }

        private static void HostGrab(int id, ulong obj)
        {
            if (id != PilotId || Carried != null) return;
            var g = Find(obj);
            if (!Carryable(g, !Skills.Skills.Active || Skills.Skills.Has("NEU-1"))) return;
            Grab(obj);
            Messages.SendToClients("dp.grabc", 16, w => w.WriteValueSafe(obj));
        }

        private static void Grab(ulong obj)
        {
            var g = Find(obj);
            if (g == null) return;
            Carried = g;
            UpdateHook(DroneBody.HasPose ? DroneBody.Pos : g.transform.position + Vector3.up);
            g.parentObject = hook;
            g.grabbable = false;
            g.EnablePhysics(false);
            g.fallTime = 1f; g.reachedFloorTarget = true;
            if (g.isInShipRoom || g.isInElevator) { var me = Me; if (me != null) me.SetItemInElevator(false, false, g); }
            LethalFlowPlugin.Log.LogInfo($"Drohnenpilot: {g.itemProperties.itemName} aufgenommen.");
        }

        private static void HostDrop(int id, Vector3 p)
        {
            if (id != PilotId || Carried == null) return;
            Drop(p);
            Messages.SendToClients("dp.dropc", 16, w => w.WriteValueSafe(p));
        }

        private static void Drop(Vector3 p)
        {
            var g = Carried; Carried = null;
            var sor = StartOfRound.Instance;
            if (g == null || sor == null) return;
            bool inShip = sor.shipInnerRoomBounds != null && sor.shipInnerRoomBounds.bounds.Contains(p);
            bool onShip = inShip || (sor.shipBounds != null && sor.shipBounds.bounds.Contains(p));
            Transform parent = onShip ? sor.elevatorTransform : sor.propsContainer;
            g.parentObject = null;
            g.transform.position = p;
            g.transform.SetParent(parent, true);
            Vector3 floor = g.GetItemFloorPosition(p);
            g.startFallingPosition = parent.InverseTransformPoint(p);
            g.targetFloorPosition = parent.InverseTransformPoint(floor);
            g.fallTime = 0f; g.hasHitGround = false; g.reachedFloorTarget = false;
            g.EnablePhysics(true);
            g.grabbable = true;
            if (onShip)
            {
                var me = Me;
                if (me != null) me.SetItemInElevator(onShip, inShip, g);
                if (inShip && !sor.inShipPhase && RoundManager.Instance != null && g.itemProperties.isScrap) RoundManager.Instance.CollectNewScrapForThisRound(g);
            }
            LethalFlowPlugin.Log.LogInfo($"Drohnenpilot: {g.itemProperties.itemName} abgelegt{(inShip ? " (im Schiff)" : "")}.");
        }

        // ---------- AutoTest ----------
        internal static string TestStart() => TerminalCmd();
        internal static void TestMove(Vector3 worldDelta) { if (Piloting) pos += worldDelta; }
        internal static void TestLook(float yawDeg, float pitchDeg) { yaw = yawDeg; pitch = pitchDeg; }
        internal static void TestShoot() { var me = Me; if (Piloting && me != null) TryShoot(me); }
        internal static void TestGrab() { var me = Me; if (Piloting && me != null) TryGrab(me); }
        internal static void TestEnd() => End(null);
        internal static string TestInfo() => $"aktiv={Active} pilot={PilotId} fliege={Piloting} pos={pos} schuss={ShotsLeft} trägt={(Carried != null ? Carried.itemProperties.itemName : "-")} gewitter={Storm(StartOfRound.Instance)} akku={Battery:0.0} lädt={Charging} steht={Parked} beuteWartet={LootQueued}";

        // ---------- Cockpit ----------
        private static void ShowOverlay(bool on)
        {
            if (on && overlay == null) BuildOverlay();
            if (overlay != null) overlay.SetActive(on);
        }

        private static void BuildOverlay()
        {
            overlay = new GameObject("LethalFlow Drohnen-Cockpit");
            Object.DontDestroyOnLoad(overlay);
            var canvas = overlay.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 50;
            var scaler = overlay.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 1f;

            // 0.77.5: kein Bullauge mehr, nur dunkler Rand wie Röhrenmonitor im Modify-Flow-Menü (Vignette + leichte Scanlines)
            var vig = new GameObject("Rand", typeof(RectTransform));
            vig.transform.SetParent(overlay.transform, false);
            var vr = (RectTransform)vig.transform; vr.anchorMin = Vector2.zero; vr.anchorMax = Vector2.one; vr.offsetMin = vr.offsetMax = Vector2.zero;
            var vi = vig.AddComponent<RawImage>(); vi.texture = Menu.W.VignetteTex(); vi.color = new Color(0f, 0f, 0f, 0.8f); vi.raycastTarget = false;
            var scn = new GameObject("Scanlines", typeof(RectTransform));
            scn.transform.SetParent(overlay.transform, false);
            var scr = (RectTransform)scn.transform; scr.anchorMin = Vector2.zero; scr.anchorMax = Vector2.one; scr.offsetMin = scr.offsetMax = Vector2.zero;
            var si = scn.AddComponent<RawImage>(); si.texture = Menu.W.ScanTex(); si.color = new Color(0f, 0f, 0f, 0.18f); si.raycastTarget = false;
            si.uvRect = new Rect(0, 0, 1, 1080f / 4f);
            // Fadenkreuz (Kampfpilot)
            scope = new GameObject("Scope", typeof(RectTransform));
            scope.transform.SetParent(overlay.transform, false);
            var sr = (RectTransform)scope.transform; sr.anchorMin = Vector2.zero; sr.anchorMax = Vector2.one; sr.offsetMin = sr.offsetMax = Vector2.zero;
            Line(scope.transform, new Vector2(0, 0), new Vector2(260, 2));
            Line(scope.transform, new Vector2(0, 0), new Vector2(2, 260));

            // Rahmen-Ecken + Mittelpunkt (immer)
            var dot = new GameObject("Punkt", typeof(RectTransform)).GetComponent<RectTransform>();
            dot.SetParent(overlay.transform, false); dot.sizeDelta = new Vector2(6, 6);
            var di = dot.gameObject.AddComponent<Image>(); di.color = new Color(1f, 0.5f, 0.1f, 0.9f); di.raycastTarget = false;

            var tgo = new GameObject("Anzeige", typeof(RectTransform));
            tgo.transform.SetParent(overlay.transform, false);
            hud = tgo.AddComponent<TextMeshProUGUI>();
            var font = HUDManager.Instance != null && HUDManager.Instance.chatText != null ? HUDManager.Instance.chatText.font : null;
            if (font != null) hud.font = font;
            hud.fontSize = 26; hud.color = new Color(1f, 0.55f, 0.15f); hud.raycastTarget = false;
            hud.alignment = TextAlignmentOptions.TopLeft;
            var tr = (RectTransform)tgo.transform; tr.anchorMin = new Vector2(0, 1); tr.anchorMax = new Vector2(1, 1); tr.pivot = new Vector2(0.5f, 1f); tr.offsetMin = new Vector2(40, -60); tr.offsetMax = new Vector2(-40, -18);
            hud.alignment = TextAlignmentOptions.Top;
            // 0.77.7: Blitz neben dem Akku, solange die Drohne am Schiff lädt
            bolt = new GameObject("Blitz", typeof(RectTransform));
            bolt.transform.SetParent(overlay.transform, false);
            var br = (RectTransform)bolt.transform; br.anchorMin = br.anchorMax = new Vector2(0.5f, 1f); br.pivot = new Vector2(0.5f, 1f); br.sizeDelta = new Vector2(20, 30); br.anchoredPosition = new Vector2(0, -16);
            var bi = bolt.AddComponent<RawImage>(); bi.texture = BoltTex(); bi.color = new Color(1f, 0.85f, 0.15f); bi.raycastTarget = false;
            bolt.SetActive(false);
            // 0.77.5: Steuerung rechts oben wie die Spiel-Tipps beim Start (Schrift der Vanilla-Tipps)
            var hgo = new GameObject("Hilfe", typeof(RectTransform));
            hgo.transform.SetParent(overlay.transform, false);
            help = hgo.AddComponent<TextMeshProUGUI>();
            var tipFont = HUDManager.Instance != null && HUDManager.Instance.controlTipLines != null && HUDManager.Instance.controlTipLines.Length > 0 && HUDManager.Instance.controlTipLines[0] != null ? HUDManager.Instance.controlTipLines[0].font : font;
            if (tipFont != null) help.font = tipFont;
            help.fontSize = 22; help.color = new Color(1f, 0.55f, 0.15f); help.raycastTarget = false; help.alignment = TextAlignmentOptions.TopRight;
            help.lineSpacing = 12f; help.enableWordWrapping = false;
            var hr = (RectTransform)hgo.transform; hr.anchorMin = new Vector2(1, 1); hr.anchorMax = new Vector2(1, 1); hr.pivot = new Vector2(1f, 1f); hr.sizeDelta = new Vector2(520, 400); hr.anchoredPosition = new Vector2(-36, -70);
        }

        private static void Line(Transform parent, Vector2 at, Vector2 size)
        {
            var r = new GameObject("Strich", typeof(RectTransform)).GetComponent<RectTransform>();
            r.SetParent(parent, false); r.anchoredPosition = at; r.sizeDelta = size;
            var i = r.gameObject.AddComponent<Image>(); i.color = new Color(0f, 0f, 0f, 0.85f); i.raycastTarget = false;
        }

        private static Texture2D boltTex;
        private static Texture2D BoltTex()
        {
            if (boltTex != null) return boltTex;
            const int W = 40, H = 60;
            var poly = new[] { new Vector2(0.62f, 1f), new Vector2(0.12f, 0.44f), new Vector2(0.44f, 0.44f), new Vector2(0.32f, 0f), new Vector2(0.88f, 0.58f), new Vector2(0.55f, 0.58f) };
            boltTex = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    var q = new Vector2((x + 0.5f) / W, (y + 0.5f) / H);
                    bool inside = false;
                    for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
                        if ((poly[i].y > q.y) != (poly[j].y > q.y) && q.x < (poly[j].x - poly[i].x) * (q.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x) inside = !inside;
                    px[y * W + x] = inside ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
                }
            boltTex.SetPixels32(px); boltTex.Apply();
            return boltTex;
        }

        private static Texture2D scopeTex;
        private static Texture2D ScopeTex()
        {
            if (scopeTex != null) return scopeTex;
            const int W = 256, H = 144;
            scopeTex = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float dx = (x - W / 2f) / (H / 2f), dy = (y - H / 2f) / (H / 2f);
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01((r - 0.82f) / 0.06f);
                    px[y * W + x] = new Color32(0, 0, 0, (byte)(a * 255));
                }
            scopeTex.SetPixels32(px); scopeTex.Apply();
            return scopeTex;
        }

        private static void Draw(float left)
        {
            if (hud == null) return;
            var sor = StartOfRound.Instance;
            float dist = sor != null && sor.elevatorTransform != null ? Vector3.Distance(new Vector3(pos.x, 0, pos.z), new Vector3(sor.elevatorTransform.position.x, 0, sor.elevatorTransform.position.z)) : 0f;
            bool gun = Sk("NEU-2");
            if (scope != null && scope.activeSelf != gun) scope.SetActive(gun);
            hud.text = L.T($"DROHNE   AKKU {Mathf.CeilToInt(left)} s   ENTFERNUNG {dist:0} / {Range:0} m", $"DRONE   BATTERY {Mathf.CeilToInt(left)} s   DISTANCE {dist:0} / {Range:0} m") + (gun ? L.T($"   SCHUSS {ShotsLeft}/{ShotsPerMoon}", $"   SHOTS {ShotsLeft}/{ShotsPerMoon}") : "")
                + (Carried != null ? L.T($"   TRÄGT {Carried.itemProperties.itemName}", $"   CARRYING {Carried.itemProperties.itemName}") : "");
            if (bolt != null)
            {
                if (bolt.activeSelf != Charging) bolt.SetActive(Charging);
                if (Charging) { float w = hud.GetPreferredValues(hud.text).x; ((RectTransform)bolt.transform).anchoredPosition = new Vector2(-w * 0.5f - 22f, -16f); }
            }
            string down = kDown.Short; var b2 = kDown.B != null ? Menu.FlowKeys.ShortName(kDown.B.Value) : ""; if (!string.IsNullOrEmpty(b2)) down += "/" + b2;
            if (help != null)
            {
                string mv = kFwd.Short + "/" + kLeft.Short + "/" + kBack.Short + "/" + kRight.Short;
                var sb = new System.Text.StringBuilder();
                sb.Append(L.T($"Fliegen : [{mv}]\n", $"Fly : [{mv}]\n"));
                sb.Append(L.T("Umsehen : [Maus]\n", "Look : [Mouse]\n"));
                sb.Append(L.T($"Hoch : [{kUp.Short}]\n", $"Up : [{kUp.Short}]\n"));
                sb.Append(L.T($"Runter : [{down}]\n", $"Down : [{down}]\n"));
                sb.Append(Carried != null ? L.T($"Ablegen : [{kGrab.Short}]\n", $"Drop : [{kGrab.Short}]\n") : L.T($"Greifen : [{kGrab.Short}]\n", $"Grab : [{kGrab.Short}]\n"));
                if (gun) sb.Append(L.T($"Schießen : [{kShoot.Short}]\n", $"Shoot : [{kShoot.Short}]\n"));
                sb.Append(L.T($"Aussteigen : [{kExit.Short}] / [ESC]", $"Exit : [{kExit.Short}] / [ESC]"));
                help.text = sb.ToString();
            }
        }
    }

    internal class DronePilotRunner : MonoBehaviour
    {
        private void Update()
        {
            try { DronePilot.HostBattery(); DronePilot.Fly(); DronePilot.TracerTick(); }
            catch (System.Exception e) { LethalFlowPlugin.Log.LogWarning("Drohnenpilot: " + e.Message); DronePilot.End(null); }
        }
    }
}
