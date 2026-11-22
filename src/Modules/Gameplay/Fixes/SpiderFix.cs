// Fix-Modul: Bunkerspinne (0.28, ersetzt SpiderPositionFix 1.6.1 von fandovec03, Code weitgehend übernommen).
// Die Spinne läuft nicht mehr neben ihrem Modell her: Modell und KI-Position bleiben zusammen, Klettern an Wänden
// klappt zuverlässiger, bessere Bewegung bei Clients und korrigierte Idle-Animation (assets/spideranimationfix).
// Läuft beim Besitzer der Spinne (meist Host), die Animation bei allen.

using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;

namespace LethalFlow.Modules.Gameplay.Fixes
{
    internal static class SpiderFix
    {
        private class Data
        {
            public int jumpMaskBit = 1;
            public bool started, slowed;
            public float delayTimer, invalidTimer;
            public int delayTimes, failedPositions;
        }

        // Private Felder der Spinne (v81)
        private static readonly AccessTools.FieldRef<SandSpiderAI, bool> OnWallRef = AccessTools.FieldRefAccess<SandSpiderAI, bool>("onWall");
        private static readonly AccessTools.FieldRef<SandSpiderAI, bool> WatchRef = AccessTools.FieldRefAccess<SandSpiderAI, bool>("watchFromDistance");
        private static readonly AccessTools.FieldRef<SandSpiderAI, bool> WallLosRef = AccessTools.FieldRefAccess<SandSpiderAI, bool>("gotWallPositionInLOS");
        private static readonly AccessTools.FieldRef<SandSpiderAI, bool> OverrideLookRef = AccessTools.FieldRefAccess<SandSpiderAI, bool>("overrideSpiderLookRotation");
        private static readonly AccessTools.FieldRef<SandSpiderAI, Quaternion> TargetRotRef = AccessTools.FieldRefAccess<SandSpiderAI, Quaternion>("meshContainerTargetRotation");
        private static readonly AccessTools.FieldRef<SandSpiderAI, RaycastHit> RayHitRef = AccessTools.FieldRefAccess<SandSpiderAI, RaycastHit>("rayHit");

        private static readonly Dictionary<SandSpiderAI, Data> data = new Dictionary<SandSpiderAI, Data>();
        private static AssetBundle bundle;
        private static AnimationClip idleClip;
        private static BepInEx.Configuration.ConfigEntry<bool> applyMask;

        internal static void Install()
        {
            applyMask = LethalFlowPlugin.Cfg.Bind("Bunkerspinne", "Sprung-Wege anpassen", true, "Die Spinne nimmt drinnen keine Sprung-Abkürzungen (offMeshLinks), auf denen ihr Modell hängen bleibt.");
            try
            {
                string path = Path.Combine(Path.GetDirectoryName(LethalFlowPlugin.Instance.Info.Location), "assets", "spideranimationfix");
                if (File.Exists(path))
                {
                    bundle = AssetBundle.LoadFromFile(path);
                    idleClip = bundle != null ? bundle.LoadAsset<AnimationClip>("Assets/LethalCompany/CustomAnims/SandSpider/SpiderIdleFixed.anim") : null;
                }
                if (idleClip == null) LethalFlowPlugin.Log.LogWarning("Bunkerspinne: Idle-Animation nicht gefunden (assets/spideranimationfix), nur Bewegungs-Fix aktiv.");
            }
            catch (System.Exception e) { LethalFlowPlugin.Log.LogWarning("Bunkerspinne: Animation nicht geladen: " + e.Message); }

            var h = LethalFlowPlugin.H;
            var t = typeof(SandSpiderAI);
            h.Patch(AccessTools.Method(t, "Start"), postfix: M(nameof(StartPostfix)));
            h.Patch(AccessTools.Method(t, "Update"), prefix: M(nameof(UpdatePrefix)), postfix: M(nameof(UpdatePostfix)));
            h.Patch(AccessTools.Method(t, "LateUpdate"), postfix: M(nameof(LateUpdatePostfix)));
            h.Patch(AccessTools.Method(t, "CalculateMeshMovement"), prefix: M(nameof(MeshMovementPrefix)), postfix: M(nameof(MeshMovementPostfix)));
            h.Patch(AccessTools.Method(t, "CalculateSpiderPathToPosition"), postfix: M(nameof(PathPostfix)));
            h.Patch(AccessTools.Method(t, "GetWallPositionForSpiderMesh"), prefix: M(nameof(WallPrefix)), postfix: M(nameof(WallPostfix)));
            h.Patch(AccessTools.Method(typeof(EnemyAI), "OnDestroy"), postfix: M(nameof(OnDestroy)));
            LethalFlowPlugin.Log.LogInfo("Bunkerspinne-Fix: aktiv.");
        }

        private static HarmonyMethod M(string n) => new HarmonyMethod(typeof(SpiderFix), n);

        private static Data Get(SandSpiderAI s)
        {
            if (!data.TryGetValue(s, out var d)) data[s] = d = new Data();
            return d;
        }

        public static void OnDestroy(EnemyAI __instance)
        {
            if (__instance is SandSpiderAI s) data.Remove(s);
        }

        public static void StartPostfix(SandSpiderAI __instance)
        {
            if (idleClip != null && __instance.creatureAnimator != null)
            {
                try
                {
                    var o = new AnimatorOverrideController(__instance.creatureAnimator.runtimeAnimatorController);
                    o["SpiderIdle"] = idleClip;
                    __instance.creatureAnimator.runtimeAnimatorController = o;
                }
                catch { LethalFlowPlugin.Log.LogWarning("Bunkerspinne: Idle-Animation nicht gesetzt."); }
            }
            Get(__instance).started = true;
        }

        public static void UpdatePrefix(SandSpiderAI __instance)
        {
            if (!__instance.IsOwner || __instance.agent == null || !__instance.agent.isOnNavMesh) return;
            if (OnWallRef(__instance) && !__instance.agent.isStopped) { __instance.agent.avoidancePriority = 99; __instance.agent.isStopped = true; }
            if (!OnWallRef(__instance) && __instance.agent.isStopped) { __instance.agent.avoidancePriority = 25; __instance.agent.isStopped = false; }
        }

        public static void UpdatePostfix(SandSpiderAI __instance)
        {
            if (!__instance.IsOwner || __instance.agent == null) return;
            var d = Get(__instance);
            if (d.invalidTimer > 0f) d.invalidTimer -= Time.deltaTime;
            if (applyMask.Value)
            {
                if (__instance.isOutside && d.jumpMaskBit != 1) { ToggleJump(__instance); d.jumpMaskBit = 1; }
                else if (!__instance.isOutside && d.jumpMaskBit != 0) { ToggleJump(__instance); d.jumpMaskBit = 0; }
            }
            if (WatchRef(__instance)) return;
            if (!OnWallRef(__instance))
            {
                if (__instance.currentBehaviourStateIndex != 1) __instance.agent.speed = __instance.spiderSpeed;
                if (__instance.agent.isOnOffMeshLink) __instance.agent.speed = __instance.spiderSpeed / 1.15f;
            }
            if (__instance.currentBehaviourStateIndex == 1 && OnWallRef(__instance)) __instance.spiderSpeed = 3.75f;
            d.slowed = Vector3.Distance(__instance.transform.position, __instance.meshContainer.position) > 2f && !OnWallRef(__instance);
            if (d.slowed) __instance.agent.speed = __instance.spiderSpeed / 3f;
        }

        public static void LateUpdatePostfix(SandSpiderAI __instance)
        {
            var d = Get(__instance);
            if (!__instance.IsOwner || !d.started) return;
            if (Vector3.Distance(__instance.meshContainerServerPosition, __instance.meshContainer.position) > 1.5f
                || Vector3.SignedAngle(__instance.meshContainerServerRotation, __instance.meshContainer.eulerAngles, Vector3.up) > 30f)
            {
                __instance.meshContainerServerPosition = __instance.meshContainer.position;
                __instance.meshContainerServerRotation = __instance.meshContainer.rotation.eulerAngles;
                if (__instance.IsServer) __instance.SyncMeshContainerPositionClientRpc(__instance.meshContainerServerPosition, __instance.meshContainerServerRotation);
            }
        }

        public static bool MeshMovementPrefix(SandSpiderAI __instance)
        {
            if (!(__instance.lookingForWallPosition && WallLosRef(__instance) && !OnWallRef(__instance))) return true;
            var d = Get(__instance);
            float dist = Vector3.Distance(__instance.transform.position, __instance.floorPosition);
            float distMesh = Vector3.Distance(__instance.meshContainer.position, __instance.floorPosition);
            if (d.delayTimer > 1f)
            {
                d.delayTimer = 0f;
                if (++d.delayTimes >= 20) { LethalFlowPlugin.Log.LogDebug("Bunkerspinne: kommt nicht an die Wand."); d.delayTimes = 0; }
            }
            else d.delayTimer += Time.deltaTime;
            __instance.SetDestinationToPosition(__instance.floorPosition, false);
            if (dist < 1f && distMesh < 0.7f) { d.delayTimes = 0; return true; }
            return false;
        }

        public static void PathPostfix(SandSpiderAI __instance)
        {
            if (!__instance.IsOwner || __instance.agent == null) return;
            var d = Get(__instance);
            Vector3 target = __instance.meshContainer.position;
            if (__instance.agent.velocity.magnitude > 1f)
                target = __instance.transform.position + __instance.agent.velocity * 1.25f * __instance.AIIntervalTime;
            if (d.slowed) target = __instance.transform.position;
            __instance.meshContainerTarget = target;
        }

        public static void MeshMovementPostfix(SandSpiderAI __instance)
        {
            if (OnWallRef(__instance) || __instance.agent == null) return;
            if (__instance.agent.isOnOffMeshLink)
            {
                __instance.meshContainer.position = Vector3.Lerp(__instance.meshContainer.position, __instance.agent.transform.position,
                    Vector3.Distance(__instance.meshContainer.position, __instance.transform.position) / 0.5f);
                __instance.meshContainerPosition = __instance.meshContainer.position;
                var link = __instance.agent.currentOffMeshLinkData;
                var dir = link.endPos - __instance.meshContainer.position;
                if (dir.sqrMagnitude > 0.0001f)
                    TargetRotRef(__instance) = Quaternion.Lerp(__instance.meshContainer.rotation, Quaternion.LookRotation(dir, Vector3.up), 0.75f);
                return;
            }
            if (OverrideLookRef(__instance)) return;
            Vector3 look = __instance.agent.velocity;
            if (__instance.agent.path != null && __instance.agent.path.corners.Length > 1) look = __instance.agent.path.corners[1] - __instance.meshContainer.position;
            look += __instance.meshContainer.forward * 0.02f;
            if (look.sqrMagnitude > 0.0001f)
                TargetRotRef(__instance) = Quaternion.Lerp(__instance.meshContainer.rotation, Quaternion.LookRotation(look, Vector3.up), 0.75f);
        }

        private static void ToggleJump(SandSpiderAI s)
        {
            int area = NavMesh.GetAreaFromName("Jump");
            if (area >= 0) s.agent.areaMask ^= 1 << area;
        }

        public static void WallPrefix(SandSpiderAI __instance) { __instance.floorPosition = Vector3.zero; }

        public static void WallPostfix(SandSpiderAI __instance, ref bool __result)
        {
            if (__instance.agent == null || RoundManager.Instance == null) return;
            var d = Get(__instance);
            Vector3 off = __instance.wallPosition + __instance.wallNormal;
            var outward = new Vector3(off.x, __instance.wallPosition.y, off.z);
            var path = new NavMeshPath();
            Vector3 hitPoint = RayHitRef(__instance).point;
            NavMeshHit nh = default;
            if (__instance.floorPosition == Vector3.zero || RoundManager.Instance.GetNavMeshPosition(__instance.floorPosition, nh, 0.7f) == __instance.floorPosition
                || !__instance.agent.CalculatePath(__instance.floorPosition, path) || path.status != NavMeshPathStatus.PathComplete)
            {
                if (d.invalidTimer <= 0f) { LethalFlowPlugin.Log.LogDebug("Bunkerspinne: keine gültige Bodenposition, suche neu."); d.invalidTimer = 5f; }
                for (int i = 0; i < 4; i++)
                {
                    Vector3 p = Vector3.Lerp(hitPoint, outward, (i + 1) / 4f);
                    Vector3 floor = Vector3.zero;
                    if (Physics.Raycast(p, Vector3.down, out var rh, 20f, StartOfRound.Instance.collidersAndRoomMaskAndDefault, QueryTriggerInteraction.Ignore)) floor = rh.point;
                    if (floor == Vector3.zero || RoundManager.Instance.GetNavMeshPosition(floor, nh, 0.7f) == floor
                        || !__instance.agent.CalculatePath(floor, path) || path.status != NavMeshPathStatus.PathComplete)
                    {
                        __result = false; d.failedPositions++;
                        continue;
                    }
                    __instance.floorPosition = floor;
                    d.failedPositions = 0; d.invalidTimer = 0f;
                    __result = true;
                    break;
                }
            }
            path.ClearCorners();
        }
    }
}
