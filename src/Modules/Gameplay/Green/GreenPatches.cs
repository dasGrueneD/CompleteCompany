// LethalFlow – Zweites Gebäude (1.7.0): Vanilla-Stellen, die nur mit EINEM Innengebäude rechnen.
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Gameplay.Green
{
    internal static class GreenPatches
    {
        internal static void Install(Harmony h)
        {
            HarmonyMethod M(string n) => new HarmonyMethod(typeof(GreenPatches), n);
            GreenBuilding.Install(h);
            GreenJump.Install(h);

            // Eingänge: alle Ausgänge führen zum normalen Haupteingang draußen
            h.Patch(AccessTools.Method(typeof(EntranceTeleport), nameof(EntranceTeleport.Update)), prefix: M(nameof(MarkLate)));
            h.Patch(AccessTools.Method(typeof(EntranceTeleport), nameof(EntranceTeleport.FindExitPoint)), prefix: M(nameof(ExitPoint)));
            h.Patch(AccessTools.Method(typeof(EntranceTeleport), nameof(EntranceTeleport.GetDoorAnimators)), prefix: M(nameof(DoorAnimator)));
            foreach (var n in new[] { nameof(EntranceTeleport.StartOpeningEntrance), nameof(EntranceTeleport.SyncStartOpeningDoorRpc), nameof(EntranceTeleport.FinishOpeningEntrance),
                         nameof(EntranceTeleport.SyncFinishOpeningEntranceRpc), nameof(EntranceTeleport.PlayAudioAtTeleportPositions) })
                h.Patch(AccessTools.Method(typeof(EntranceTeleport), n), prefix: M(nameof(AsMain)), finalizer: M(nameof(AsMainEnd)));

            // Monster: Wegpunkte, Ziele und Aufzug nur im eigenen Gebäude
            h.Patch(AccessTools.Method(typeof(EnemyAI), nameof(EnemyAI.GetAINodes)), postfix: M(nameof(OwnNodes)));
            foreach (var t in new[] { typeof(EnemyAI), typeof(PumaAI) })
                h.Patch(AccessTools.DeclaredMethod(t, nameof(EnemyAI.PlayerIsTargetable)), prefix: M(nameof(LiftSwap)), postfix: M(nameof(SameBuilding)), finalizer: M(nameof(LiftBack)));
            foreach (var n in new[] { nameof(EnemyAI.IsSeparatedByMineshaftElevator), nameof(EnemyAI.IsInsideMineshaftElevator), nameof(EnemyAI.MoveWithMineshaftElevator), nameof(EnemyAI.NavigateTowardsTargetPlayer) })
                h.Patch(AccessTools.Method(typeof(EnemyAI), n), prefix: M(nameof(LiftSwap)), finalizer: M(nameof(LiftBack)));
            h.Patch(AccessTools.Method(typeof(MineshaftElevatorController), nameof(MineshaftElevatorController.OnEnable)), prefix: M(nameof(LiftOn)));
            h.Patch(AccessTools.Method(typeof(MineshaftElevatorController), nameof(MineshaftElevatorController.OnDisable)), prefix: M(nameof(LiftOff)));
            h.Patch(AccessTools.Method(typeof(RoundManager), nameof(RoundManager.GetClosestNode)), prefix: M(nameof(ClosestNode)));

            // Eigener Strom: große Türen und Lampen folgen dem Sicherungskasten des ersten Gebäudes nicht
            h.Patch(AccessTools.Method(typeof(PowerSwitchable), nameof(PowerSwitchable.OnPowerSwitch)), prefix: M(nameof(OwnPower)));
            h.Patch(AccessTools.Method(typeof(RoundManager), nameof(RoundManager.FlickerLights)), postfix: M(nameof(FlickerToo)));

            // Sichtbare Räume: Startraum der Mine
            h.Patch(AccessTools.Method(typeof(AdjacentRoomCullingModified), nameof(AdjacentRoomCullingModified.SearchForNewCurrentTile)), prefix: M(nameof(StartRoom)));
            h.Patch(AccessTools.Method(typeof(AdjacentRoomCullingModified), nameof(AdjacentRoomCullingModified.FindCurrentTile)), prefix: M(nameof(StartRoom)));

            // Schiffs-Scan am Terminal zählt den Bonus-Schrott nicht
            h.Patch(AccessTools.Method(typeof(Terminal), "TextPostProcess"), prefix: new HarmonyMethod(typeof(GreenPatches), nameof(ScanHide)) { priority = Priority.First }, finalizer: M(nameof(ScanShow)));

            // Linie zum Ausgang auf der Karte
            MethodInfo line = null;
            try
            {
                line = AccessTools.GetDeclaredMethods(typeof(ManualCameraRenderer)).FirstOrDefault(m => !m.IsAbstract && !m.IsGenericMethodDefinition && PatchProcessor.ReadMethodBody(m).Any(i => i.Value is MethodInfo mi && IsLiftSearch(mi)));
                if (line != null) h.Patch(line, transpiler: M(nameof(MapLine)));
            }
            catch (System.Exception e) { LethalFlowPlugin.Log.LogWarning("Zweites Gebäude: Karte: " + e.Message); }
            LethalFlowPlugin.Log.LogInfo($"Zweites Gebäude: bereit (Karte: {(line != null ? line.Name : "nicht gefunden")}).");
        }

        // ---------- Eingänge ----------
        private static void MarkLate(EntranceTeleport __instance) { if (GreenBuilding.Active) GreenBuilding.Mark(__instance); }

        private static bool ExitPoint(EntranceTeleport __instance, ref bool __result)
        {
            if (__instance.entranceId < GreenBuilding.MainId && !(asMain != null && asMain == __instance)) return true;
            var o = GreenBuilding.OutsideMain();
            if (o != null) __instance.exitScript = o;
            __result = __instance.exitScript != null;
            return false;
        }

        private static bool DoorAnimator(EntranceTeleport __instance, ref bool __result)
        {
            if (!GreenBuilding.Active || __instance.isEntranceToBuilding || __instance.thisEntranceAnimator != null) return true;
            var pos = __instance.transform.position;
            var a = GameObject.FindGameObjectsWithTag("InsideEntranceDoor").Select(g => g.GetComponent<Animator>()).Where(x => x != null)
                .OrderBy(x => (x.transform.position - pos).sqrMagnitude).FirstOrDefault();
            __instance.thisEntranceAnimator = a;
            __result = a != null;
            return false;
        }

        // Tür-Animation und Ton hat Vanilla nur für Eingang 0. Der Haupteingang (700) gilt solange als 0.
        private static EntranceTeleport asMain;
        private static void AsMain(EntranceTeleport __instance, out bool __state)
        {
            __state = __instance.entranceId == GreenBuilding.MainId;
            if (__state) { __instance.entranceId = 0; asMain = __instance; }
        }
        private static void AsMainEnd(EntranceTeleport __instance, bool __state)
        {
            if (__state) { __instance.entranceId = GreenBuilding.MainId; asMain = null; }
        }

        // ---------- Monster ----------
        private static void OwnNodes(EnemyAI __instance)
        {
            if (!GreenBuilding.Active || __instance.isOutside) return;
            bool mine = GreenBuilding.In(__instance.transform.position);
            if (mine && GreenBuilding.Nodes.Length > 0) __instance.allAINodes = GreenBuilding.Nodes.ToArray();
            else if (!mine) __instance.allAINodes = __instance.allAINodes.Where(n => n != null && !GreenBuilding.In(n.transform.position)).ToArray();
        }

        private static void SameBuilding(EnemyAI __instance, PlayerControllerB playerScript, ref bool __result)
        {
            if (__result && GreenBuilding.Active && playerScript.isInsideFactory && !__instance.isOutside
                && GreenBuilding.In(__instance.transform.position) != GreenBuilding.In(playerScript.transform.position)) __result = false;
        }

        // Der "aktuelle Aufzug" ist immer der des ersten Gebäudes, Monster im zweiten bekommen für die Abfrage ihren eigenen
        private static void LiftSwap(EnemyAI __instance, out MineshaftElevatorController __state)
        {
            __state = null;
            if (GreenBuilding.Elevator == null || !GreenBuilding.In(__instance.transform.position)) return;
            var rm = RoundManager.Instance;
            __state = rm.currentMineshaftElevator;
            rm.currentMineshaftElevator = GreenBuilding.Elevator;
        }
        private static void LiftBack(MineshaftElevatorController __state) { if (__state != null) RoundManager.Instance.currentMineshaftElevator = __state; }

        private static bool LiftOn(MineshaftElevatorController __instance)
        {
            var cur = RoundManager.Instance.currentMineshaftElevator;
            if (!GreenBuilding.Active || cur == null || cur == __instance) return true;
            GreenBuilding.Elevator = __instance;
            return false;
        }
        private static bool LiftOff(MineshaftElevatorController __instance)
        {
            if (GreenBuilding.Elevator != __instance || __instance == null) return true;
            GreenBuilding.Elevator = null;
            return false;
        }

        private static bool ClosestNode(Vector3 pos, bool outside, ref Transform __result)
        {
            if (outside || !GreenBuilding.In(pos) || GreenBuilding.Nodes.Length == 0) return true;
            __result = GreenBuilding.Nodes.Where(n => n != null).OrderBy(n => (n.transform.position - pos).sqrMagnitude).Select(n => n.transform).FirstOrDefault();
            return __result == null;
        }

        // ---------- Strom und Räume ----------
        private static bool OwnPower(PowerSwitchable __instance) => !GreenBuilding.In(__instance.transform.position);
        private static void FlickerToo() { if (GreenBuilding.Active) GreenBuilding.Flicker(); }
        private static bool StartRoom(AdjacentRoomCullingModified __instance, ref DunGen.Tile __result)
        {
            if (!GreenBuilding.Active) return true;
            var t = GreenBuilding.StartTileAt(__instance.targetTransform.position);
            if (t == null) return true;
            __result = t;
            return false;
        }

        // ---------- Schiffs-Scan ----------
        private static void ScanHide(string modifiedDisplayText, out List<GrabbableObject> __state)
        {
            __state = null;
            if (modifiedDisplayText == null || !modifiedDisplayText.Contains("[scanForItems]") || StartOfRound.Instance.inShipPhase) return;
            __state = GreenBuilding.Bonus.Where(g => g != null && !g.isInShipRoom).ToList();
            foreach (var g in __state) g.isInShipRoom = true;   // nur für die Dauer der Zählung
        }
        private static void ScanShow(List<GrabbableObject> __state) { if (__state != null) foreach (var g in __state) if (g != null) g.isInShipRoom = false; }

        // ---------- Karte ----------
        private static bool IsLiftSearch(MethodInfo m) => m.Name == "FindObjectOfType" && m.IsGenericMethod && m.ReturnType == typeof(MineshaftElevatorController);
        private static IEnumerable<CodeInstruction> MapLine(IEnumerable<CodeInstruction> src)
        {
            foreach (var i in src)
            {
                if (i.operand is MethodInfo m)
                {
                    if (IsLiftSearch(m) && m.GetParameters().Length == 0) { i.opcode = OpCodes.Call; i.operand = AccessTools.Method(typeof(GreenPatches), nameof(MapLift)); }
                    else if (m.DeclaringType == typeof(RoundManager) && m.Name == nameof(RoundManager.FindMainEntrancePosition)) i.operand = AccessTools.Method(typeof(GreenPatches), nameof(MapExit));
                }
                yield return i;
            }
        }
        private static bool MapInGreen()
        {
            var sc = StartOfRound.Instance != null ? StartOfRound.Instance.mapScreen : null;
            return GreenBuilding.Active && sc != null && sc.mapCamera != null && GreenBuilding.In(sc.mapCamera.transform.position);
        }
        private static MineshaftElevatorController MapLift() =>
            !GreenBuilding.Active ? Object.FindObjectOfType<MineshaftElevatorController>() : MapInGreen() ? GreenBuilding.Elevator : RoundManager.Instance.currentMineshaftElevator;
        private static float noExitUntil;   // beim Abflug ist das Gebäude schon weg: nicht in jedem Bild neu suchen und warnen
        private static Vector3 MapExit(bool getTeleportPosition, bool getOutsideEntrance)
        {
            if (!getOutsideEntrance && MapInGreen())
            {
                var e = GreenBuilding.MainInside();
                if (e != null) return getTeleportPosition && e.entrancePoint != null ? e.entrancePoint.position : e.transform.position;
            }
            if (Time.realtimeSinceStartup < noExitUntil) return Vector3.zero;   // Null heißt für das Spiel: keine Linie
            var exit = RoundManager.FindMainEntrancePosition(getTeleportPosition, getOutsideEntrance);
            if (exit == Vector3.zero) noExitUntil = Time.realtimeSinceStartup + 5f;
            return exit;
        }
    }
}
