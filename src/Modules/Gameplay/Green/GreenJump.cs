// LethalFlow – Grüne Pyramide: Sprung ins zweite Gebäude (1.7.0).
// Aufheben (irgendwo auf dem Mond, nicht im Schiff): Ton und Blitze wie bei der roten Pyramide, danach springen der Träger
// und alle lebenden Spieler im Umkreis von 10 m. Bis dahin lässt sich die Pyramide nicht ablegen (auch nicht mit Q oder Fäusten).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;
using HarmonyLib;
using LethalFlow.Modules.Gameplay.Scrap;
using LethalFlow.Net;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Gameplay.Green
{
    /// <summary>Hängt an der grünen Pyramide, bemerkt auf jedem PC das Aufheben.</summary>
    internal class GreenItem : MonoBehaviour
    {
        private GrabbableObject g;
        private bool wasHeld;
        private void Start() { g = GetComponent<GrabbableObject>(); }
        private void Update()
        {
            if (g == null) return;
            bool held = g.isHeld && g.playerHeldBy != null;
            if (held && !wasHeld) GreenJump.PickedUp(g, g.playerHeldBy);
            wasHeld = held;
        }
    }

    internal static class GreenJump
    {
        private const string MsgJump = "green.jump", MsgCancel = "green.cancel";
        private const float Range = 10f;
        private static bool hostBusy;
        private static float lockedUntil;
        private static PlayerControllerB Me => GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;

        /// <summary>Eigener Spieler hat die Pyramide gerade aufgehoben und darf sie bis zum Sprung nicht loswerden.</summary>
        internal static bool Locked => Time.time < lockedUntil;

        internal static void Install(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), nameof(PlayerControllerB.DiscardHeldObject)), prefix: new HarmonyMethod(typeof(GreenJump), nameof(NoDrop)));
            Messages.On(MsgJump, r => { r.ReadValueSafe(out int idx); r.ReadValueSafe(out Vector3 pos); r.ReadValueSafe(out bool holder); Jump(idx, pos, holder); });
            Messages.On(MsgCancel, r => { r.ReadValueSafe(out int idx); Unlock(idx); });
        }

        internal static void Clear() { lockedUntil = 0f; hostBusy = false; }

        private static bool NoDrop(PlayerControllerB __instance) => !(Locked && __instance == Me && GreenBuilding.IsGreen(__instance.currentlyHeldObjectServer));

        /// <summary>Darf dieser Träger springen? Auf dem Mond, nicht im Schiff, nicht schon im zweiten Gebäude.</summary>
        private static bool May(PlayerControllerB p)
        {
            var sor = StartOfRound.Instance; var rm = RoundManager.Instance;
            return p != null && sor != null && rm != null && p.isPlayerControlled && !p.isPlayerDead && !sor.inShipPhase && sor.shipHasLanded && !sor.shipIsLeaving
                && rm.currentLevel.spawnEnemiesAndScrap && !p.isInHangarShipRoom && !Shadow.ShadowWorld.InShadow(p)
                && !GreenBuilding.In(p.transform.position);
        }

        internal static void PickedUp(GrabbableObject g, PlayerControllerB who)
        {
            if (!May(who)) return;
            if (who == Me) lockedUntil = Time.time + (GreenBuilding.Ready ? 8f : 60f);
            if (!HostSync.IsHost) return;
            if (hostBusy) { Cancel(who); return; }
            hostBusy = true;
            FlowRunner.I.StartCoroutine(HostRun(g, who));
        }

        private static bool Holds(PlayerControllerB p, GrabbableObject g) =>
            p != null && g != null && p.isPlayerControlled && !p.isPlayerDead && g.isHeld && g.playerHeldBy == p;

        private static void Cancel(PlayerControllerB who)
        {
            int idx = (int)who.playerClientId;
            Unlock(idx);
            Messages.SendToClients(MsgCancel, 8, w => w.WriteValueSafe(idx));
        }
        private static void Unlock(int idx) { if (Me != null && (int)Me.playerClientId == idx) lockedUntil = 0f; }

        private static List<PlayerControllerB> Near(PlayerControllerB who) =>
            StartOfRound.Instance.allPlayerScripts.Where(p => p != null && p.isPlayerControlled && !p.isPlayerDead
                && (p == who || (!p.isInHangarShipRoom && !Shadow.ShadowWorld.InShadow(p) && (p.transform.position - who.transform.position).sqrMagnitude <= Range * Range))).ToList();

        private static IEnumerator HostRun(GrabbableObject g, PlayerControllerB who)
        {
            // Normalfall: Gebäude steht seit dem Landen. Kam die Pyramide erst später auf den Mond, jetzt nachholen.
            if (!GreenBuilding.Ready && !GreenBuilding.HostStart("Pyramide aufgehoben")) { LethalFlowPlugin.Log.LogWarning("Grüne Pyramide: hier kein zweites Gebäude möglich."); hostBusy = false; Cancel(who); yield break; }
            for (float t = 0f; t < 55f && !GreenBuilding.Ready && Holds(who, g) && May(who); t += Time.deltaTime) yield return null;
            if (!GreenBuilding.Ready || !Holds(who, g) || !May(who)) { hostBusy = false; if (who != null) Cancel(who); yield break; }

            var with = Near(who);
            foreach (var p in with) Stage2.SendFx(p, 0);
            bool ok = true;
            for (float t = 0f; t < Stage2.BeamBuildup && ok; t += Time.deltaTime)
            {
                ok = Holds(who, g) && May(who);
                yield return null;
            }
            ok = ok && Holds(who, g) && May(who) && GreenBuilding.Ready;
            var go = ok ? Near(who) : new List<PlayerControllerB>();
            foreach (var p in with) if (p != null && !go.Contains(p)) Stage2.SendFx(p, 2);
            hostBusy = false;
            if (!ok) { LethalFlowPlugin.Log.LogInfo("Grüne Pyramide: Sprung abgebrochen."); if (who != null) Cancel(who); yield break; }

            var spots = Spots(go.Count);
            LethalFlowPlugin.Log.LogInfo($"Grüne Pyramide: {go.Count} Spieler ins zweite Gebäude bei {spots[0]}.");
            for (int i = 0; i < go.Count; i++)
            {
                var p = go[i]; int idx = (int)p.playerClientId; var pos = spots[i]; bool holder = p == who;
                Stage2.SendFx(p, 1);
                Jump(idx, pos, holder);
                Messages.SendToClients(MsgJump, 24, w => { w.WriteValueSafe(idx); w.WriteValueSafe(pos); w.WriteValueSafe(holder); });
            }
        }

        /// <summary>Gemeinsamer Zielort irgendwo im zweiten Gebäude, von dem aus man zum Ausgang kommt, dazu Plätze drumherum.</summary>
        private static List<Vector3> Spots(int n)
        {
            var main = GreenBuilding.MainInside();
            Vector3 door = main != null && main.entrancePoint != null ? main.entrancePoint.position : GreenBuilding.Nodes[0].transform.position;
            var goals = new List<Vector3> { door };
            if (GreenBuilding.Elevator != null && GreenBuilding.Elevator.elevatorBottomPoint != null) goals.Add(GreenBuilding.Elevator.elevatorBottomPoint.position);
            Vector3 c = door;
            var path = new NavMeshPath();
            bool Way(Vector3 a) => goals.Any(b => NavMesh.SamplePosition(b, out var hb, 6f, NavMesh.AllAreas) && NavMesh.CalculatePath(a, hb.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete);
            bool Monster(Vector3 a) => RoundManager.Instance.SpawnedEnemies.Any(e => e != null && !e.isEnemyDead && (e.transform.position - a).sqrMagnitude < 15f * 15f);
            var nodes = GreenBuilding.Nodes.Where(x => x != null).OrderBy(_ => UnityEngine.Random.value).Take(40).ToList();
            foreach (var node in nodes.OrderBy(x => (x.transform.position - door).sqrMagnitude > 20f * 20f ? 0 : 1))
            {
                if (!NavMesh.SamplePosition(node.transform.position, out var hit, 4f, NavMesh.AllAreas) || Monster(hit.position) || !Way(hit.position)) continue;
                c = hit.position; break;
            }
            var res = new List<Vector3> { c };
            for (int i = 1; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / Mathf.Max(1, n - 1);
                var want = c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 1.2f;
                // nicht hinter eine Wand: gerader Weg auf der Lauffläche
                res.Add(NavMesh.Raycast(c, want, out var edge, NavMesh.AllAreas) ? Vector3.Lerp(c, edge.position, 0.7f) : want);
            }
            return res;
        }

        private static void Jump(int idx, Vector3 pos, bool holder)
        {
            var all = StartOfRound.Instance != null ? StartOfRound.Instance.allPlayerScripts : null;
            if (all == null || idx < 0 || idx >= all.Length || all[idx] == null) return;
            var p = all[idx];
            if (p.isPlayerDead) return;
            bool wasInside = p.isInsideFactory;
            p.TeleportPlayer(pos);
            p.isInElevator = false; p.isInHangarShipRoom = false; p.isInsideFactory = true;
            foreach (var o in p.ItemSlots) if (o != null) o.isInFactory = true;
            if (p.ItemOnlySlot != null) p.ItemOnlySlot.isInFactory = true;
            if (!wasInside) try
            {
                var e = GreenBuilding.OutsideMain();
                if (e != null && e.audioReverbPreset != -1) Object.FindObjectOfType<AudioReverbPresets>().audioPresets[e.audioReverbPreset].ChangeAudioReverbForPlayer(p);
            }
            catch (Exception ex) { LethalFlowPlugin.Log.LogDebug("Grüne Pyramide: Hall: " + ex.Message); }
            if (p != Me) return;
            lockedUntil = 0f;
            GreenBuilding.PowerOn();
            try { HUDManager.Instance.ShakeCamera(ScreenShakeType.Big); } catch { }
            if (holder) FlowRunner.I.StartCoroutine(Say());
        }

        private static IEnumerator Say() { yield return new WaitForSeconds(4f); ScrapEffects.JarvisLate(Effect.GreenPyramid); }
    }
}
