// Eigener Schrott Stufe 2 (1.4.0, Darius-Liste "Eigene Schrott-Items für LethalFlow"): Spieluhr, Feuerlöscher, Aktenkoffer,
// Rote Pyramide, Patrick, Spiegel-Scherbe, Chronos-Kondensator. Eigene Ideen, eigener Code, eigene Klänge (zur Laufzeit erzeugt).
// Entscheidungen, die für alle gleich sein müssen (Alarm, Teleport, Patricks Weg), trifft der Host und schickt sie als Nachricht.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;
using HarmonyLib;
using LethalFlow.Net;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Gameplay.Scrap
{
    /// <summary>Zustand und laufende Wirkung eines Stufe-2-Items. Hängt am Prefab, läuft auf jedem PC.</summary>
    internal class Stage2Item : MonoBehaviour
    {
        public Effect Fx;
        internal GrabbableObject G;
        internal NetworkObject No;
        internal AudioSource Src;
        private bool wasHeld;

        // Spieluhr
        internal bool Wound;
        private float playUntil, noiseAt;
        private Transform figure;
        // Feuerlöscher
        internal int Used;
        // Aktenkoffer
        internal bool AlarmDone, Alarmed;
        private float alarmTick;
        // Rote Pyramide
        private float tpAt;
        private bool tpRunning;
        // Patrick
        internal Vector3 NetPos; internal float NetYaw; internal bool HasNet;
        private Vector3[] path; private int pathIdx; private float pauseUntil, sendAt, squeakAt, moveT;
        // Spiegel
        internal bool Looking;

        private void Start()
        {
            G = GetComponent<GrabbableObject>();
            No = GetComponent<NetworkObject>();
            figure = transform.Find("Modell/Nadel");
            var baseSrc = GetComponent<AudioSource>();
            Src = gameObject.AddComponent<AudioSource>();
            Src.playOnAwake = false; Src.spatialBlend = 1f; Src.rolloffMode = AudioRolloffMode.Linear; Src.minDistance = 2f; Src.maxDistance = 28f; Src.dopplerLevel = 0f;
            if (baseSrc != null) Src.outputAudioMixerGroup = baseSrc.outputAudioMixerGroup;
            squeakAt = Time.time + UnityEngine.Random.Range(6f, 14f);
        }

        private static bool IsServer => NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;

        private void Update()
        {
            if (G == null) return;
            bool held = G.isHeld && G.playerHeldBy != null;
            switch (Fx)
            {
                case Effect.MusicBox: MusicBox(held); break;
                case Effect.Briefcase: Stage2.BlinkLeds(); Briefcase(held); break;
                case Effect.RedPyramid: Pyramid(held); break;
                case Effect.Patrick: Patrick(held); break;
                case Effect.Mirror: if (!held || G.isPocketed) Looking = false; break;
            }
            wasHeld = held;
        }

        // ---------- Spieluhr ----------
        private void MusicBox(bool held)
        {
            if (wasHeld && !held && Wound)
            {
                Wound = false;
                playUntil = Time.time + 20f;
                Src.clip = Stage2.Melody; Src.loop = true; Src.volume = 0.9f; Src.Play();
            }
            bool playing = Time.time < playUntil && !held;
            if (!playing && Src.isPlaying && Src.clip == Stage2.Melody) Src.Stop();
            if (held && playUntil > Time.time) playUntil = 0f;
            if (figure != null && playing) figure.Rotate(0f, 90f * Time.deltaTime, 0f, Space.Self);
            if (playing && IsServer && Time.time > noiseAt)
            {
                noiseAt = Time.time + 1.5f;
                RoundManager.Instance?.PlayAudibleNoise(transform.position, 22f, 0.75f, 0, G.isInShipRoom, 0);
            }
        }

        // ---------- Aktenkoffer ----------
        private void Briefcase(bool held)
        {
            if (IsServer && !AlarmDone && held && G.playerHeldBy.isInsideFactory)
            {
                AlarmDone = true;
                Stage2.HostAlarm(this);
            }
            if (!Alarmed) return;
            var carrier = held ? G.playerHeldBy : null;
            bool home = G.isInShipRoom || G.isInElevator || (carrier != null && carrier.isInHangarShipRoom);
            if (home || (carrier != null && carrier.isPlayerDead)) { Alarmed = false; return; }
            if (Time.time < alarmTick) return;
            alarmTick = Time.time + 2f;
            Vector3 pos = carrier != null ? carrier.transform.position : transform.position;
            foreach (var e in RoundManager.Instance != null ? RoundManager.Instance.SpawnedEnemies : new List<EnemyAI>())
            {
                if (e == null || e.isEnemyDead || !e.IsOwner) continue;
                try
                {
                    e.DetectNoise(pos, 1f, 0, 0);
                    if (!e.movingTowardsTargetPlayer && e.agent != null && e.agent.enabled && e.isOutside == (carrier != null ? !carrier.isInsideFactory : !G.isInFactory))
                        e.SetDestinationToPosition(pos, false);
                }
                catch { }
            }
        }

        // ---------- Rote Pyramide ----------
        private void Pyramid(bool held)
        {
            if (!IsServer) return;
            bool active = held && G.playerHeldBy.isInsideFactory && !G.playerHeldBy.isPlayerDead;
            if (!active) { tpRunning = false; return; }
            if (!tpRunning) { tpRunning = true; tpAt = Time.time + 2f; }   // 1.4.1: nach der Aufheb-Animation
            if (Time.time < tpAt) return;
            int players = StartOfRound.Instance.allPlayerScripts.Count(p => p != null && p.isPlayerControlled && !p.isPlayerDead);
            tpAt = Time.time + (players <= 1 ? 40f : players == 2 ? 30f : players == 3 ? 20f : 10f);
            Stage2.HostTeleportSomeone();
        }

        // ---------- Patrick ----------
        private void Patrick(bool held)
        {
            if (held || G.isInShipRoom || G.isInElevator || G.parentObject != null) { path = null; HasNet = false; return; }
            if (IsServer) PatrickHost();
            if (!HasNet) return;
            // Position setzen: GrabbableObject.Update schreibt targetFloorPosition jeden Frame zurück
            var cur = transform.position;
            var next = IsServer ? NetPos : Vector3.Lerp(cur, NetPos, Mathf.Clamp01(Time.deltaTime * 12f));
            var parent = transform.parent;
            G.fallTime = 1f; G.hasHitGround = true; G.reachedFloorTarget = true;
            G.targetFloorPosition = parent != null ? parent.InverseTransformPoint(next) : next;
            transform.position = next;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, NetYaw, 0f), Mathf.Clamp01(Time.deltaTime * 10f));
        }

        private void PatrickHost()
        {
            if (Time.time > squeakAt)
            {
                squeakAt = Time.time + UnityEngine.Random.Range(7f, 16f);
                Stage2.Squeak(this);
                Messages.SendToClients(Stage2.MsgSqueak, 16, w => w.WriteValueSafe(No.NetworkObjectId));
            }
            var rm = RoundManager.Instance;
            if (rm == null) return;
            if (!HasNet || NetPos == Vector3.zero || (path == null && (NetPos - transform.position).sqrMagnitude > 9f))
            {
                // 1.4.1: immer von der echten Lage aus starten (Test: stand sonst bei 0,0,0)
                NetPos = transform.position; NetYaw = transform.eulerAngles.y; HasNet = true;
                LethalFlowPlugin.Log.LogInfo($"Eigener Schrott: Patrick startet bei {NetPos}.");
            }
            if (path == null)
            {
                if (Time.time < pauseUntil) { Send(false); return; }
                var near = StartOfRound.Instance.allPlayerScripts.Where(p => p != null && p.isPlayerControlled && !p.isPlayerDead)
                    .OrderBy(p => (p.transform.position - NetPos).sqrMagnitude).FirstOrDefault();
                if (near == null || (near.transform.position - NetPos).sqrMagnitude > 12f * 12f) { Send(false); return; }
                var nodes = G.isInFactory ? Green.GreenBuilding.NodesFor(NetPos) : rm.outsideAINodes;
                if (nodes == null || nodes.Length == 0) return;
                Vector3[] best = null; float bestScore = -1f;
                for (int i = 0; i < 10; i++)
                {
                    var n = nodes[UnityEngine.Random.Range(0, nodes.Length)];
                    if (n == null) continue;
                    float dist = (n.transform.position - NetPos).magnitude;
                    if (dist < 12f || dist > 45f) continue;
                    var p = new NavMeshPath();
                    if (!NavMesh.SamplePosition(NetPos, out var hit, 3f, NavMesh.AllAreas)) break;
                    if (!NavMesh.CalculatePath(hit.position, n.transform.position, NavMesh.AllAreas, p) || p.status != NavMeshPathStatus.PathComplete) continue;
                    float score = (n.transform.position - near.transform.position).magnitude;
                    if (score > bestScore) { bestScore = score; best = p.corners; }
                }
                if (best == null) { pauseUntil = Time.time + 2f; return; }
                path = best; pathIdx = 1; moveT = 0f;
                LethalFlowPlugin.Log.LogInfo($"Eigener Schrott: Patrick flieht {best.Length} Wegpunkte, Ziel {best[best.Length - 1]}.");
            }
            if (pathIdx >= path.Length) { path = null; pauseUntil = Time.time + UnityEngine.Random.Range(2f, 5f); Send(true); return; }
            var target = path[pathIdx];
            var flatTo = target - NetPos;
            float step = Stage2.PatrickSpeed * Time.deltaTime;
            if (flatTo.magnitude <= step) { NetPos = target; pathIdx++; }
            else NetPos += flatTo.normalized * step;
            moveT += Time.deltaTime;
            var dir = Vector3.ProjectOnPlane(flatTo, Vector3.up);
            if (dir.sqrMagnitude > 0.001f) NetYaw = Quaternion.LookRotation(dir).eulerAngles.y;
            Send(false);
        }

        private void Send(bool force)
        {
            if (!force && Time.time < sendAt) return;
            sendAt = Time.time + 0.1f;
            float hop = path != null ? Mathf.Abs(Mathf.Sin(moveT * 9f)) * 0.18f : 0f;
            var pos = NetPos + Vector3.up * (0.02f + hop);
            ulong id = No.NetworkObjectId; float yaw = NetYaw;
            Messages.SendToClients(Stage2.MsgHop, 40, w => { w.WriteValueSafe(id); w.WriteValueSafe(pos); w.WriteValueSafe(yaw); });
            if (path != null) transform.position = pos;
        }
    }

    internal static class Stage2
    {
        internal const string MsgAlarm = "scrap.case", MsgTp = "scrap.tp", MsgHop = "scrap.hop", MsgSqueak = "scrap.squeak", MsgTpSound = "scrap.tpsnd";
        internal const float PatrickSpeed = 7.5f;
        internal static AudioClip Melody, Whisper;
        private static AudioClip alarmClip, squeakClip, sprayClip;
        private static bool clipsSearched;

        internal static void Install()
        {
            var h = LethalFlowPlugin.H;
            Melody = MakeMelody(); Whisper = MakeWhisper();
            h.Patch(AccessTools.Method(typeof(EnemyAI), nameof(EnemyAI.PlayerIsTargetable)), postfix: new HarmonyMethod(typeof(Stage2), nameof(NotInCloud)));
            h.Patch(AccessTools.Method(typeof(EnemyAI), nameof(EnemyAI.CheckLineOfSightForPlayer)), postfix: new HarmonyMethod(typeof(Stage2), nameof(HideFound)));
            h.Patch(AccessTools.Method(typeof(EnemyAI), nameof(EnemyAI.CheckLineOfSightForClosestPlayer)), postfix: new HarmonyMethod(typeof(Stage2), nameof(HideFound)));
            h.Patch(AccessTools.Method(typeof(EnemyAI), nameof(EnemyAI.GetAllPlayersInLineOfSight)), postfix: new HarmonyMethod(typeof(Stage2), nameof(HideAll)));
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), "Update"), prefix: new HarmonyMethod(typeof(Stage2), nameof(ChronosBefore)), postfix: new HarmonyMethod(typeof(Stage2), nameof(ChronosAfter)));
            Stamina.SpeedFactors.Add(ChronosFactor);
            h.Patch(AccessTools.Method(typeof(DepositItemsDesk), "SellItemsOnServer"), prefix: new HarmonyMethod(typeof(Stage2), nameof(PyramidBonus)) { priority = Priority.High });

            Messages.On(MsgAlarm, r => { r.ReadValueSafe(out ulong id); Alarm(id); });
            Messages.On(MsgTp, r => { r.ReadValueSafe(out Vector3 pos); TeleportMe(pos); });
            Messages.On(MsgTpSound, r => { r.ReadValueSafe(out int idx); r.ReadValueSafe(out byte ph); r.ReadValueSafe(out bool self); Fx(idx, ph, self); });
            Messages.On(MsgHop, r =>
            {
                r.ReadValueSafe(out ulong id); r.ReadValueSafe(out Vector3 pos); r.ReadValueSafe(out float yaw);
                var s = Find(id); if (s == null) return;
                s.NetPos = pos; s.NetYaw = yaw; s.HasNet = true;
            });
            Messages.On(MsgSqueak, r => { r.ReadValueSafe(out ulong id); var s = Find(id); if (s != null) Squeak(s); });
            Messages.OnReset += () => { clouds.Clear(); };
            MirrorView.Install();
        }

        private static Stage2Item Find(ulong id)
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || nm.SpawnManager == null || !nm.SpawnManager.SpawnedObjects.TryGetValue(id, out var no)) return null;
            return no.GetComponent<Stage2Item>();
        }

        private static PlayerControllerB Me => GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;

        // 1.4.2 (Darius): keine Hinweise am Rand – wie bei Vanilla-Items soll man alles selbst herausfinden
        private static readonly bool ShowTips = false;
        private static void Tip(string de, string en, bool warn = false)
        {
            if (!ShowTips) return;
            try { HUDManager.Instance?.DisplayTip(L.T("Schrott", "Scrap"), L.T(de, en), warn); } catch { }
        }

        private static void FindClips()
        {
            if (clipsSearched) return;
            clipsSearched = true;
            var all = Resources.FindObjectsOfTypeAll<AudioClip>().Where(c => c != null).ToList();
            AudioClip By(params string[] keys) => all.FirstOrDefault(c => keys.Any(k => c.name.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0));
            alarmClip = By("Alarm", "Siren");
            squeakClip = By("Squeak", "Squeeze");
            sprayClip = By("Extinguish", "SprayPaint", "Spray", "Hiss", "Steam");
            LethalFlowPlugin.Log.LogInfo($"Eigener Schrott Stufe 2: Klänge Alarm={alarmClip?.name ?? "-"}, Quietschen={squeakClip?.name ?? "-"}, Sprühen={sprayClip?.name ?? "-"}.");
        }

        // ---------- Linksklick (von ScrapEffects.Activate) ----------
        internal static void Activate(GrabbableObject g, ScrapDef d, PlayerControllerB holder, bool mine)
        {
            var s = g.GetComponent<Stage2Item>();
            if (s == null) return;
            switch (d.Effect)
            {
                case Effect.MusicBox:
                    if (s.Wound) { if (mine) Tip("Schon aufgezogen. Leg sie ab.", "Already wound. Put it down."); return; }
                    s.Wound = true;
                    FindClips();
                    if (mine) Tip("Aufgezogen. Leg sie ab, dann spielt sie 20 Sekunden.", "Wound up. Put it down and it plays for 20 seconds.");
                    break;
                case Effect.Extinguisher:
                    if (s.Used >= 3) { if (mine) Tip("Der Feuerlöscher ist leer.", "The extinguisher is empty."); return; }
                    s.Used++;
                    if (s.Used >= 3) { var scan = g.GetComponentInChildren<ScanNodeProperties>(); if (scan != null) scan.headerText = L.T("Leerer Feuerlöscher", "Empty extinguisher"); }
                    Cloud(holder, s);
                    if (mine) Tip(s.Used >= 3 ? "Nebelwolke für 8 Sekunden. Der Feuerlöscher ist jetzt leer." : (3 - s.Used == 1 ? "Nebelwolke für 8 Sekunden. Noch 1 Ladung." : $"Nebelwolke für 8 Sekunden. Noch {3 - s.Used} Ladungen."),
                                  s.Used >= 3 ? "Smoke cloud for 8 seconds. The extinguisher is now empty." : (3 - s.Used == 1 ? "Smoke cloud for 8 seconds. 1 charge left." : $"Smoke cloud for 8 seconds. {3 - s.Used} charges left."));
                    break;
                case Effect.Mirror:
                    s.Looking = !s.Looking;
                    break;
            }
        }

        // ---------- Feuerlöscher: Nebelwolke ----------
        private struct CloudInfo { public Vector3 Pos; public float Until; }
        private static readonly List<CloudInfo> clouds = new List<CloudInfo>();
        internal const float CloudRadius = 4f;

        private static void Cloud(PlayerControllerB holder, Stage2Item s)
        {
            if (holder == null) return;
            FindClips();
            var cam = holder.gameplayCamera != null ? holder.gameplayCamera.transform : holder.transform;
            var pos = holder.transform.position + Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized * 1.5f + Vector3.up * 0.8f;
            clouds.RemoveAll(c => c.Until < Time.time);
            clouds.Add(new CloudInfo { Pos = pos, Until = Time.time + 8f });
            if (sprayClip != null) s.Src.PlayOneShot(sprayClip, 1f);
            try { MakeSmoke(pos); } catch (Exception e) { LethalFlowPlugin.Log.LogDebug("Feuerlöscher-Wolke: " + e.Message); }
        }

        internal static bool InCloud(Vector3 p)
        {
            for (int i = 0; i < clouds.Count; i++)
                if (clouds[i].Until > Time.time && (clouds[i].Pos - p).sqrMagnitude < CloudRadius * CloudRadius) return true;
            return false;
        }

        private static void NotInCloud(PlayerControllerB playerScript, ref bool __result)
        {
            if (__result && playerScript != null && clouds.Count > 0 && InCloud(playerScript.transform.position)) __result = false;
        }
        private static void HideFound(ref PlayerControllerB __result)
        {
            if (__result != null && clouds.Count > 0 && InCloud(__result.transform.position)) __result = null;
        }
        private static void HideAll(ref PlayerControllerB[] __result)
        {
            if (__result == null || clouds.Count == 0) return;
            var keep = __result.Where(p => p != null && !InCloud(p.transform.position)).ToArray();
            __result = keep.Length > 0 ? keep : null;
        }

        private static Material smokeMat;
        private static void MakeSmoke(Vector3 pos)
        {
            if (smokeMat == null)
            {
                var tpl = Resources.FindObjectsOfTypeAll<Material>().FirstOrDefault(m => m != null && (m.name == "Smoke 1" || m.name == "Steam"))
                    ?? Resources.FindObjectsOfTypeAll<Material>().FirstOrDefault(m => m != null && m.name.IndexOf("Smoke", StringComparison.OrdinalIgnoreCase) >= 0);
                if (tpl == null) return;
                smokeMat = new Material(tpl) { name = "LFLoeschwolke" };
            }
            var go = new GameObject("LFLoeschwolke");
            go.transform.position = pos;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 6f; main.loop = false; main.startLifetime = 3.5f; main.startSpeed = 0.6f;
            main.startSize = new ParticleSystem.MinMaxCurve(1.6f, 2.8f);
            main.startColor = new Color(0.92f, 0.92f, 0.95f, 0.75f);
            main.maxParticles = 300; main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.rateOverTime = 40f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 2f;
            var col = ps.colorOverLifetime; col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                         new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.8f, 0.15f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = smokeMat;
            ps.Play();
            Object.Destroy(go, 10f);
        }

        // ---------- Aktenkoffer ----------
        internal static void HostAlarm(Stage2Item s)
        {
            ulong id = s.No.NetworkObjectId;
            Alarm(id);
            Messages.SendToClients(MsgAlarm, 16, w => w.WriteValueSafe(id));
            // 1.7.0: im zweiten Gebäude bleibt das Licht an, dort gibt es keinen Sicherungskasten zum Wiedereinschalten
            if (!Green.GreenBuilding.In(s.transform.position)) try { RoundManager.Instance.SwitchPower(false); } catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Aktenkoffer Strom: " + e.Message); }
            LethalFlowPlugin.Log.LogInfo("Eigener Schrott: Aktenkoffer-Alarm ausgelöst.");
        }

        private static void Alarm(ulong id)
        {
            var s = Find(id);
            if (s != null) { s.Alarmed = true; s.AlarmDone = true; }
            FindClips();
            try { if (alarmClip != null) HUDManager.Instance.UIAudio.PlayOneShot(alarmClip, 0.8f); } catch { }
            var locked = new List<DoorLock>();
            foreach (var d in Object.FindObjectsOfType<DoorLock>())
            {
                if (d == null || d.isLocked || d.isDoorOpened) continue;
                try { d.LockDoor(30f); locked.Add(d); } catch { }
            }
            Tip("Alarm! Die Türen sind verriegelt.", "Alarm! The doors are locked.", true);
            if (HUDManager.Instance != null) HUDManager.Instance.StartCoroutine(Unlock(locked));
        }

        private static IEnumerator Unlock(List<DoorLock> doors)
        {
            yield return new WaitForSeconds(15f);
            foreach (var d in doors) { try { if (d != null && d.isLocked) d.UnlockDoor(); } catch { } }
        }

        // Koffer-LEDs: links und rechts abwechselnd, je 0,5 s (geteilte Materialien → einmal pro Frame reicht)
        private static Material ledL, ledR;
        private static Color ledOnL, ledOnR;
        private static bool ledSearched;
        private static int ledFrame = -1;
        internal static void BlinkLeds()
        {
            if (ledFrame == Time.frameCount) return;
            ledFrame = Time.frameCount;
            if (!ledSearched)
            {
                ledSearched = true;
                if (OwnScrap.ById.TryGetValue("aktenkoffer", out var item) && item.spawnPrefab != null)
                {
                    var mr = item.spawnPrefab.transform.Find("Modell")?.GetComponent<MeshRenderer>();
                    var styles = OwnScrap.Models.TryGetValue("aktenkoffer", out var m) ? m.MainStyles : null;
                    if (mr != null && styles != null)
                        for (int i = 0; i < styles.Count && i < mr.sharedMaterials.Length; i++)
                        {
                            if (styles[i].Name == "led_links") { ledL = mr.sharedMaterials[i]; ledOnL = ledL.GetColor("_EmissiveColor"); }
                            if (styles[i].Name == "led_rechts") { ledR = mr.sharedMaterials[i]; ledOnR = ledR.GetColor("_EmissiveColor"); }
                        }
                }
            }
            bool left = ((int)(Time.time / 0.5f) & 1) == 0;
            if (ledL != null) ledL.SetColor("_EmissiveColor", left ? ledOnL : Color.black);
            if (ledR != null) ledR.SetColor("_EmissiveColor", left ? Color.black : ledOnR);
        }

        // ---------- Rote Pyramide ----------
        internal static void HostTeleportSomeone()
        {
            var rm = RoundManager.Instance;
            if (rm == null || rm.insideAINodes == null || rm.insideAINodes.Length == 0) return;
            var inside = StartOfRound.Instance.allPlayerScripts.Where(p => p != null && p.isPlayerControlled && !p.isPlayerDead && p.isInsideFactory).ToList();
            if (inside.Count == 0) return;
            var who = inside[UnityEngine.Random.Range(0, inside.Count)];
            var nodes = Green.GreenBuilding.NodesFor(who.transform.position);   // 1.7.0: bleibt im eigenen Gebäude
            var node = nodes[UnityEngine.Random.Range(0, nodes.Length)];
            if (node == null) return;
            var pos = node.transform.position;
            if (NavMesh.SamplePosition(pos, out var hit, 4f, NavMesh.AllAreas)) pos = hit.position;
            LethalFlowPlugin.Log.LogInfo($"Eigener Schrott: Pyramide teleportiert {who.playerUsername}.");
            if (HUDManager.Instance != null) HUDManager.Instance.StartCoroutine(HostBeam(who, pos));
        }

        // Darius 22.12.: wie der Schiffs-Teleporter – erst Aufbau-Partikel + Ton, dann Sprung + Austritts-Partikel.
        // Mit blauer Pyramide sieht und hört das nur der Teleportierte selbst.
        internal const float BeamBuildup = 2.5f;
        private static IEnumerator HostBeam(PlayerControllerB who, Vector3 pos)
        {
            int idx = (int)who.playerClientId;
            bool onlySelf = Stage3.Ghost(who);
            Fx(idx, 0, onlySelf);
            Messages.SendToClients(MsgTpSound, 8, w => { w.WriteValueSafe(idx); w.WriteValueSafe((byte)0); w.WriteValueSafe(onlySelf); });
            // Verlässt der Spieler während des Aufbaus das Gebäude (oder stirbt), sofort abbrechen,
            // damit Partikel und Ton nicht noch zu Ende laufen.
            bool ok = true;
            for (float t = 0f; t < BeamBuildup; t += Time.deltaTime)
            {
                ok = who != null && who.isPlayerControlled && !who.isPlayerDead && who.isInsideFactory;
                if (!ok) break;
                yield return null;
            }
            ok = ok && who != null && who.isPlayerControlled && !who.isPlayerDead && who.isInsideFactory
                && Green.GreenBuilding.In(who.transform.position) == Green.GreenBuilding.In(pos);   // 1.7.0: inzwischen ins andere Gebäude gesprungen
            onlySelf = ok && Stage3.Ghost(who);
            byte ph = (byte)(ok ? 1 : 2);
            Fx(idx, ph, onlySelf);
            Messages.SendToClients(MsgTpSound, 8, w => { w.WriteValueSafe(idx); w.WriteValueSafe(ph); w.WriteValueSafe(onlySelf); });
            if (!ok) yield break;
            if (who == Me) TeleportMe(pos);
            else Messages.SendToClient(who.actualClientId, MsgTp, 16, w => w.WriteValueSafe(pos));
        }

        /// <summary>Host: Teleport-Effekt bei diesem Spieler auf allen PCs (1.7.0, auch für die grüne Pyramide).</summary>
        internal static void SendFx(PlayerControllerB who, byte phase)
        {
            int idx = (int)who.playerClientId;
            bool onlySelf = Stage3.Ghost(who);
            Fx(idx, phase, onlySelf);
            Messages.SendToClients(MsgTpSound, 8, w => { w.WriteValueSafe(idx); w.WriteValueSafe(phase); w.WriteValueSafe(onlySelf); });
        }

        /// <summary>Phase 0 = Aufbau (Partikel + Ton), 1 = Sprung (Aufbau aus, Austritts-Partikel), 2 = abgebrochen.</summary>
        private static void Fx(int idx, byte phase, bool onlySelf)
        {
            var all = StartOfRound.Instance != null ? StartOfRound.Instance.allPlayerScripts : null;
            if (all == null || idx < 0 || idx >= all.Length || all[idx] == null) return;
            var p = all[idx];
            if (onlySelf && p != Me) return;
            try
            {
                if (phase == 0)
                {
                    if (p.beamOutBuildupParticle != null) p.beamOutBuildupParticle.Play();
                    var clip = BeamClip();
                    if (clip != null && p.movementAudio != null) p.movementAudio.PlayOneShot(clip);
                    return;
                }
                if (p.beamOutBuildupParticle != null) p.beamOutBuildupParticle.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                if (phase == 2 && p.movementAudio != null) p.movementAudio.Stop();   // Teleport-Ton abbrechen
                if (phase == 1 && p.beamOutParticle != null && HUDManager.Instance != null) HUDManager.Instance.StartCoroutine(OutFx(p));
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogDebug("Pyramiden-Teleport-Effekt: " + e.Message); }
        }

        private static IEnumerator OutFx(PlayerControllerB p)
        {
            yield return null;   // nach dem Sprung, damit die Partikel am Ziel erscheinen
            yield return null;
            if (p != null && p.beamOutParticle != null) p.beamOutParticle.Play();
        }

        private static AudioClip beamClip;
        private static bool beamSearched;
        private static AudioClip BeamClip()
        {
            if (beamSearched) return beamClip;
            beamSearched = true;
            var tp = Resources.FindObjectsOfTypeAll<ShipTeleporter>().FirstOrDefault(t => t != null && t.beamUpPlayerBodySFX != null);
            beamClip = tp != null ? tp.beamUpPlayerBodySFX
                : Resources.FindObjectsOfTypeAll<AudioClip>().FirstOrDefault(c => c != null && c.name.IndexOf("BeamUp", StringComparison.OrdinalIgnoreCase) >= 0);
            LethalFlowPlugin.Log.LogInfo("Eigener Schrott: Pyramiden-Teleport-Ton " + (beamClip != null ? beamClip.name : "nicht gefunden") + ".");
            return beamClip;
        }

        private static void TeleportMe(Vector3 pos)
        {
            var me = Me;
            if (me == null || me.isPlayerDead) return;
            me.TeleportPlayer(pos);
            me.isInsideFactory = true;
            try { HUDManager.Instance.ShakeCamera(ScreenShakeType.Big); } catch { }
            Tip("Die Pyramide hat dich woanders hingebracht.", "The pyramid moved you somewhere else.", true);
        }

        // Pyramiden-Bonus (Design-Doc): 3 oder mehr Pyramiden im Schiff -> verkaufter Schrott bringt 50 % mehr
        private static void PyramidBonus(DepositItemsDesk __instance)
        {
            try
            {
                if (__instance == null || !__instance.IsServer) return;
                int n = Object.FindObjectsOfType<GrabbableObject>().Count(o =>
                {
                    var d = OwnScrap.Def(o);
                    return d != null && d.Id.StartsWith("pyramide") && (o.isInShipRoom || o.isInElevator) && !__instance.itemsOnCounter.Contains(o);
                });
                if (n < 3) return;
                foreach (var g in __instance.itemsOnCounter)
                    if (g != null && g.itemProperties != null && g.itemProperties.isScrap && g.scrapValue > 0)
                        g.scrapValue = Mathf.RoundToInt(g.scrapValue * 1.5f);
                LethalFlowPlugin.Log.LogInfo($"Eigener Schrott: Pyramiden-Bonus +50 % ({n} Pyramiden im Schiff).");
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Pyramiden-Bonus: " + e.Message); }
        }

        // ---------- Patrick ----------
        internal static void Squeak(Stage2Item s)
        {
            FindClips();
            if (s.Src == null) return;
            s.Src.pitch = UnityEngine.Random.Range(1.2f, 1.6f);
            if (squeakClip != null) s.Src.PlayOneShot(squeakClip, 0.9f);
            s.Src.pitch = 1f;
        }

        // ---------- Chronos ----------
        private static bool chronosOn;
        private static float savedMove, savedClimb;
        private static readonly HashSet<int> pitched = new HashSet<int>();
        private static bool HoldsChronos(PlayerControllerB p)
        {
            var o = p != null ? p.currentlyHeldObjectServer : null;
            if (o == null || o.isPocketed) return false;
            var d = OwnScrap.Def(o);
            return d != null && d.Effect == Effect.Chronos;
        }

        private static bool chronosOwnSave;
        private static void ChronosBefore(PlayerControllerB __instance)
        {
            chronosOn = false; chronosOwnSave = false;
            if (__instance != Me || __instance.isPlayerDead || !HoldsChronos(__instance)) return;
            chronosOn = true;
            if (Stamina.Installed) return;   // 1.5.x: Tempo x2 läuft über Stamina.SpeedFactors (eine Sicherung)
            savedMove = __instance.movementSpeed; savedClimb = __instance.climbSpeed;
            if (savedMove <= 0.01f || float.IsNaN(savedMove) || float.IsInfinity(savedMove)) return;
            chronosOwnSave = true;
            __instance.movementSpeed = savedMove * 2f;
            __instance.climbSpeed = savedClimb * 2f;
        }

        /// <summary>Faktor für Stamina.SpeedFactors: Chronos in der Hand = Laufen und Klettern x2.</summary>
        internal static Vector2 ChronosFactor(PlayerControllerB p)
            => p == Me && !p.isPlayerDead && HoldsChronos(p) ? new Vector2(2f, 2f) : Vector2.one;

        private static void ChronosAfter(PlayerControllerB __instance)
        {
            if (__instance == null) return;
            if (__instance == Me)
            {
                HideArmsForPyramid(__instance);
                if (!chronosOn) return;
                chronosOn = false;
                if (chronosOwnSave)
                {
                    chronosOwnSave = false;
                    __instance.movementSpeed = savedMove;
                    __instance.climbSpeed = savedClimb;
                }
                // Ausdauer leert sich sehr schnell
                float drain = __instance.isSprinting ? 0.22f : (__instance.isWalking ? 0.06f : 0f);
                __instance.sprintMeter = Mathf.Max(0f, __instance.sprintMeter - drain * Time.deltaTime);
                return;
            }
            // andere Spieler: Stimme im Schnellvorlauf
            int id = (int)__instance.playerClientId;
            bool h = !__instance.isPlayerDead && HoldsChronos(__instance);
            try
            {
                if (h) { SoundManager.Instance.SetPlayerPitch(1.7f, id); pitched.Add(id); }
                else if (pitched.Remove(id)) SoundManager.Instance.SetPlayerPitch(1f, id);
            }
            catch { }
        }

        // 1.4.2: Pyramide ohne Hand – eigene Arme ausblenden, solange sie gehalten wird
        private static bool armsHidden;
        private static void HideArmsForPyramid(PlayerControllerB me)
        {
            var o = me.currentlyHeldObjectServer;
            var d = o != null && !o.isPocketed ? OwnScrap.Def(o) : null;
            bool want = d != null && d.Id.StartsWith("pyramide") && !me.isPlayerDead;
            if (want == armsHidden || me.thisPlayerModelArms == null) return;
            armsHidden = want;
            if (want) me.thisPlayerModelArms.enabled = false;
            else if (!me.isPlayerDead) me.thisPlayerModelArms.enabled = true;
        }

        // ---------- selbst erzeugte Klänge ----------
        private static AudioClip MakeMelody()
        {
            // eigene kleine Melodie (Spieluhr: Sinus mit Oberton, schnelles Abklingen), 10 s, wird 2x gespielt
            int rate = 44100;
            int[] notes = { 76, 79, 83, 81, 79, 76, 74, 76, 79, 81, 79, 76, 72, 74, 76, -1, 76, 79, 83, 86, 84, 83, 81, 79, 76, 79, 81, 79, 76, 74, 72, -1 };
            float beat = 10f / notes.Length;
            var data = new float[(int)(rate * 10f)];
            for (int n = 0; n < notes.Length; n++)
            {
                if (notes[n] < 0) continue;
                float f = 440f * Mathf.Pow(2f, (notes[n] - 69) / 12f);
                int start = (int)(n * beat * rate);
                int len = Mathf.Min((int)(beat * 3f * rate), data.Length - start);
                for (int i = 0; i < len; i++)
                {
                    float t = i / (float)rate;
                    float env = Mathf.Exp(-t * 5f);
                    data[start + i] += env * (0.55f * Mathf.Sin(2f * Mathf.PI * f * t) + 0.2f * Mathf.Sin(2f * Mathf.PI * f * 4.07f * t) * Mathf.Exp(-t * 12f));
                }
            }
            for (int i = 0; i < data.Length; i++) data[i] = Mathf.Clamp(data[i] * 0.6f, -1f, 1f);
            var clip = AudioClip.Create("LFSpieluhr", data.Length, 1, rate, false);
            clip.SetData(data, 0);
            Object.DontDestroyOnLoad(clip);
            return clip;
        }

        private static AudioClip MakeWhisper()
        {
            // Flüstern: gefiltertes Rauschen in Silben, 6 s Schleife
            int rate = 22050;
            var data = new float[rate * 6];
            var rnd = new System.Random(1717);
            float lp = 0f, hp = 0f, prev = 0f;
            float syl = 0f, sylEnd = 0f, gap = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)rate;
                if (t > gap) { syl = t; sylEnd = t + 0.12f + (float)rnd.NextDouble() * 0.25f; gap = sylEnd + 0.05f + (float)rnd.NextDouble() * 0.35f; }
                float env = t < sylEnd ? Mathf.Sin(Mathf.PI * (t - syl) / (sylEnd - syl)) : 0f;
                float noise = (float)rnd.NextDouble() * 2f - 1f;
                lp += (noise - lp) * 0.35f;
                hp = lp - prev; prev = lp;
                data[i] = Mathf.Clamp(hp * env * 1.8f, -1f, 1f);
            }
            var clip = AudioClip.Create("LFFluestern", data.Length, 1, rate, false);
            clip.SetData(data, 0);
            Object.DontDestroyOnLoad(clip);
            return clip;
        }
    }

    /// <summary>Spiegel-Scherbe: wer hindurchsieht, sieht Monster, Minen und Geschütze als leuchtende Umrisse durch Wände.
    /// Kostet jede Sekunde 1 Leben, Flüstern wird lauter, nach einer Weile erscheinen falsche Monster. Nur beim Träger.</summary>
    internal static class MirrorView
    {
        private static float hurtAt, lookSince = -1f, fakeAt, bakeAt;
        private static AudioSource whisper;
        private static Material ghost;
        private static readonly List<(Mesh mesh, Matrix4x4 m, int subs)> draw = new List<(Mesh, Matrix4x4, int)>();
        private static readonly List<Mesh> baked = new List<Mesh>();
        private static (Mesh mesh, Matrix4x4 rel, int subs)[] fake;
        private static Vector3 fakePos; private static float fakeYaw, fakeUntil;

        internal static void Install()
        {
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(HUDManager), "Update"), postfix: new HarmonyMethod(typeof(MirrorView), nameof(Tick)));
        }

        private static PlayerControllerB Me => GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;

        internal static bool IsLooking(GrabbableObject g)
        {
            var s = g != null ? g.GetComponent<Stage2Item>() : null;
            return s != null && s.Fx == Effect.Mirror && s.Looking;
        }

        private static void Tick()
        {
            var me = Me;
            var o = me != null ? me.currentlyHeldObjectServer : null;
            bool looking = me != null && !me.isPlayerDead && o != null && IsLooking(o);
            if (!looking) { Stop(); return; }
            if (lookSince < 0f) { lookSince = Time.time; fakeAt = Time.time + 12f; hurtAt = Time.time + 1f; }
            float looked = Time.time - lookSince;
            if (Time.time > hurtAt)
            {
                hurtAt = Time.time + 1f;
                try { me.DamagePlayer(1, hasDamageSFX: false, callRPC: true, causeOfDeath: CauseOfDeath.Unknown); } catch { }
            }
            Whisper(Mathf.Clamp01((looked - 2f) / 12f) * 0.7f);
            var cam = me.gameplayCamera;
            if (cam == null) return;
            if (ghost == null) ghost = ScrapModel.GhostMaterial(new Color(1f, 0.25f, 0.2f, 0.35f));
            if (ghost == null) return;
            if (Time.time > bakeAt) { bakeAt = Time.time + 0.2f; Collect(me); }
            foreach (var (mesh, m, subs) in draw)
                for (int i = 0; i < subs; i++) Graphics.DrawMesh(mesh, m, ghost, 0, cam, i);
            Hallucinate(me, cam, looked);
        }

        private static void Collect(PlayerControllerB me)
        {
            draw.Clear();
            int used = 0;
            var p = me.transform.position;
            var targets = new List<Component>();
            foreach (var e in RoundManager.Instance != null ? RoundManager.Instance.SpawnedEnemies : new List<EnemyAI>())
                if (e != null && !e.isEnemyDead && (e.transform.position - p).sqrMagnitude < 40f * 40f) targets.Add(e);
            foreach (var l in Object.FindObjectsOfType<Landmine>()) if (l != null && !l.hasExploded && (l.transform.position - p).sqrMagnitude < 40f * 40f) targets.Add(l);
            foreach (var t in Object.FindObjectsOfType<Turret>()) if (t != null && (t.transform.position - p).sqrMagnitude < 40f * 40f) targets.Add(t);
            foreach (var t in targets)
            {
                var root = t is Landmine || t is Turret ? t.transform.parent != null ? t.transform.parent : t.transform : t.transform;
                foreach (var r in root.GetComponentsInChildren<Renderer>())
                {
                    if (r == null || !r.enabled || r is ParticleSystemRenderer || r.GetComponentInParent<ScanNodeProperties>() != null) continue;
                    if (r is SkinnedMeshRenderer sk && sk.sharedMesh != null)
                    {
                        while (baked.Count <= used) baked.Add(new Mesh());
                        var m = baked[used++];
                        sk.BakeMesh(m);
                        draw.Add((m, Matrix4x4.TRS(sk.transform.position, sk.transform.rotation, Vector3.one), m.subMeshCount));
                    }
                    else if (r is MeshRenderer)
                    {
                        var mf = r.GetComponent<MeshFilter>();
                        if (mf != null && mf.sharedMesh != null) draw.Add((mf.sharedMesh, r.transform.localToWorldMatrix, mf.sharedMesh.subMeshCount));
                    }
                    if (draw.Count > 60) return;
                }
            }
        }

        private static void Hallucinate(PlayerControllerB me, Camera cam, float looked)
        {
            if (looked < 12f) return;
            if (Time.time > fakeAt)
            {
                fakeAt = Time.time + UnityEngine.Random.Range(6f, 10f);
                var lvl = RoundManager.Instance != null ? RoundManager.Instance.currentLevel : null;
                var types = lvl != null ? lvl.Enemies.Concat(lvl.OutsideEnemies).Where(x => x != null && x.enemyType != null && x.enemyType.enemyPrefab != null).ToList() : null;
                if (types == null || types.Count == 0) return;
                var prefab = types[UnityEngine.Random.Range(0, types.Count)].enemyType.enemyPrefab;
                var root = prefab.transform.worldToLocalMatrix;
                var list = new List<(Mesh mesh, Matrix4x4 rel, int subs)>();
                foreach (var r in prefab.GetComponentsInChildren<Renderer>(true))
                {
                    Mesh mm = r is SkinnedMeshRenderer sk ? sk.sharedMesh : r is MeshRenderer ? r.GetComponent<MeshFilter>()?.sharedMesh : null;
                    if (mm != null && list.Count < 20) list.Add((mm, root * r.transform.localToWorldMatrix, mm.subMeshCount));
                }
                fake = list.ToArray();
                var fwd = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
                fakePos = me.transform.position + Quaternion.Euler(0f, UnityEngine.Random.Range(-35f, 35f), 0f) * fwd * UnityEngine.Random.Range(5f, 10f);
                fakeYaw = Quaternion.LookRotation(-fwd).eulerAngles.y;
                fakeUntil = Time.time + 1.5f;
                if (whisper != null) whisper.PlayOneShot(Stage2.Whisper, 1f);
            }
            if (fake == null || Time.time > fakeUntil) return;
            var world = Matrix4x4.TRS(fakePos, Quaternion.Euler(0f, fakeYaw, 0f), Vector3.one);
            foreach (var (mesh, rel, subs) in fake)
                for (int i = 0; i < subs; i++) Graphics.DrawMesh(mesh, world * rel, ghost, 0, cam, i);
        }

        private static void Whisper(float vol)
        {
            if (whisper == null)
            {
                var go = new GameObject("LFSpiegelFluestern");
                Object.DontDestroyOnLoad(go);
                whisper = go.AddComponent<AudioSource>();
                whisper.spatialBlend = 0f; whisper.loop = true; whisper.clip = Stage2.Whisper; whisper.playOnAwake = false;
            }
            whisper.volume = vol;
            if (vol > 0.01f && !whisper.isPlaying) whisper.Play();
        }

        private static void Stop()
        {
            lookSince = -1f;
            draw.Clear();
            fake = null;
            if (whisper != null && whisper.isPlaying) whisper.Stop();
        }
    }
}
