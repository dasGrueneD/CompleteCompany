// Fallen treffen Monster – Minen, Treibsand und "Bracken/Hoarding Bug nicht wütend durch Fallen".
//  - Minen: Nur der Host entscheidet, ob ein Monster die Mine drückt/auslöst. Die Explosion ist Vanilla
//    (Landmine.SpawnExplosion trifft Monster schon selbst mit 6 Schaden).
//  - Treibsand: läuft beim Besitzer des Monsters (der bewegt es). Bremst und lässt sterbliche Monster
//    nach X Sekunden versinken. Vanilla-Logik für Spieler bleibt unverändert (Postfix statt Ersatz).

using System.Collections.Generic;
using GameNetcodeStuff;
using HarmonyLib;
using LethalFlow.Net;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay.Traps
{
    internal static class TrapHazards
    {
        private static readonly AccessTools.FieldRef<Landmine, float> mineDebounce = AccessTools.FieldRefAccess<Landmine, float>("pressMineDebounceTimer");
        private static readonly AccessTools.FieldRef<Landmine, bool> mineActivated = AccessTools.FieldRefAccess<Landmine, bool>("mineActivated");
        private static readonly AccessTools.FieldRef<Landmine, bool> sendingExplosion = AccessTools.FieldRefAccess<Landmine, bool>("sendingExplosionRPC");

        private class Sinking { public float speed, acceleration, time; }
        private static readonly Dictionary<EnemyAI, Sinking> sinking = new Dictionary<EnemyAI, Sinking>();

        internal static void Install()
        {
            var h = LethalFlowPlugin.H;
            h.Patch(AccessTools.Method(typeof(Landmine), "OnTriggerEnter"), postfix: new HarmonyMethod(typeof(TrapHazards), nameof(MineEnter)));
            h.Patch(AccessTools.Method(typeof(Landmine), "OnTriggerExit"), postfix: new HarmonyMethod(typeof(TrapHazards), nameof(MineExit)));
            h.Patch(AccessTools.Method(typeof(Landmine), "SpawnExplosion"), postfix: new HarmonyMethod(typeof(TrapHazards), nameof(AfterExplosion)));
            h.Patch(AccessTools.Method(typeof(QuicksandTrigger), "OnTriggerStay"), postfix: new HarmonyMethod(typeof(TrapHazards), nameof(SandStay)));
            h.Patch(AccessTools.Method(typeof(QuicksandTrigger), "OnTriggerExit"), postfix: new HarmonyMethod(typeof(TrapHazards), nameof(SandExit)));
            // 0.80.3: Vanilla-Fehler – Masked (Collider mit Tag "Player", aber ohne PlayerControllerB) verlässt Wasser -> NullReference in OnExit (Log eines Mitspielers)
            h.Patch(AccessTools.Method(typeof(QuicksandTrigger), "OnExit"), finalizer: new HarmonyMethod(typeof(TrapHazards), nameof(SandExitFinalizer)));
            h.Patch(AccessTools.Method(typeof(FlowermanAI), "HitEnemy"),
                prefix: new HarmonyMethod(typeof(TrapHazards), nameof(BrackenBefore)), postfix: new HarmonyMethod(typeof(TrapHazards), nameof(BrackenAfter)));
            h.Patch(AccessTools.Method(typeof(HoarderBugAI), "HitEnemy"),
                prefix: new HarmonyMethod(typeof(TrapHazards), nameof(HoarderBefore)), postfix: new HarmonyMethod(typeof(TrapHazards), nameof(HoarderAfter)));
            h.Patch(AccessTools.Method(typeof(StartOfRound), "ShipHasLeft"), postfix: new HarmonyMethod(typeof(TrapHazards), nameof(Clear)));
            // 0.18.x: Vanilla-Bug – SandSpiderAI.HitEnemy ruft TriggerChaseWithPlayer(null) auf, wenn kein Spieler getroffen hat
            // (Geschütz, Explosion) -> NullReferenceException + "Unhandled RPC exception". Schaden ist da schon abgezogen.
            h.Patch(AccessTools.Method(typeof(SandSpiderAI), "HitEnemy"), finalizer: new HarmonyMethod(typeof(TrapHazards), nameof(SpiderHitFinalizer)));
            Messages.OnReset += Clear;
        }

        public static void Clear() { sinking.Clear(); TurretTargets.ClearAll(); }

        private static EnemyAI EnemyOf(Collider other)
        {
            var detect = other.GetComponent<EnemyAICollisionDetect>();
            if (detect == null) detect = other.GetComponentInParent<EnemyAICollisionDetect>();
            return detect != null ? detect.mainScript : null;
        }

        // ---------- Minen (nur Host) ----------
        public static void MineEnter(Landmine __instance, Collider other)
        {
            if (!__instance.IsServer || __instance.hasExploded || mineDebounce(__instance) > 0f) return;
            var e = EnemyOf(other);
            if (e == null || !TrapRules.TriggersMine(e)) return;
            mineDebounce(__instance) = 0.5f;
            __instance.PressMineServerRpc();
        }

        public static void MineExit(Landmine __instance, Collider other)
        {
            if (!__instance.IsServer || __instance.hasExploded || !mineActivated(__instance)) return;
            var e = EnemyOf(other);
            if (e == null || !TrapRules.TriggersMine(e)) return;
            __instance.SetOffMineAnimation();
            sendingExplosion(__instance) = true;
            __instance.ExplodeMineServerRpc();
        }

        // 0.10.1: Vanilla trifft Monster nur bis 4,5 m mit 6 Schaden; schnelle Monster sind bei der Detonation oft
        // schon weiter weg. Wie FairAI: innerhalb des Tötungsradius (Mine 5,7 m) stirbt ein sterbliches Monster,
        // bis zum Schadensradius (6 m) gibt es 1 Schaden. Läuft beim Besitzer des Monsters.
        private static readonly Collider[] blastHits = new Collider[32];
        private static readonly HashSet<EnemyAI> blastSeen = new HashSet<EnemyAI>();

        public static void AfterExplosion(Vector3 explosionPosition, float killRange, float damageRange)
        {
            if (!TrapRules.MortalMine || damageRange <= 0f) return;
            int n = Physics.OverlapSphereNonAlloc(explosionPosition, damageRange, blastHits, 1 << 19, QueryTriggerInteraction.Collide);
            blastSeen.Clear();
            for (int i = 0; i < n; i++)
            {
                var e = EnemyOf(blastHits[i]);
                if (e == null || !e.IsOwner || !blastSeen.Add(e) || !TrapRules.ExplosionHurts(e)) continue;
                float dist = Vector3.Distance(explosionPosition, e.transform.position);
                if (dist > 4f && Physics.Linecast(explosionPosition, e.transform.position + Vector3.up * 0.3f, 256, QueryTriggerInteraction.Ignore)) continue;
                if (dist < killRange) e.HitEnemyOnLocalClient(Mathf.Max(1, e.enemyHP), explosionPosition - e.transform.position);
                else e.HitEnemyOnLocalClient(1, explosionPosition - e.transform.position);
            }
        }

        // ---------- Treibsand (beim Besitzer des Monsters) ----------
        public static void SandStay(QuicksandTrigger __instance, Collider other)
        {
            if (__instance.isWater) return;
            var e = EnemyOf(other);
            if (e == null || !e.IsOwner || e.agent == null) return;
            int mode = TrapRules.Quicksand(e);
            if (mode == 0) { Release(e); return; }

            if (!sinking.TryGetValue(e, out var s))
                sinking[e] = s = new Sinking { speed = e.agent.speed, acceleration = e.agent.acceleration };
            // Viele Monster setzen ihr Tempo selbst neu; darum jedes Mal höchstens auf das gebremste Tempo begrenzen
            e.agent.speed = Mathf.Min(e.agent.speed, s.speed * TrapRules.SandSpeed);
            e.agent.acceleration = Mathf.Min(e.agent.acceleration, s.acceleration * TrapRules.SandSpeed);

            if (mode < 2) return;
            s.time += Time.fixedDeltaTime;
            if (s.time >= TrapRules.SinkTime)
            {
                sinking.Remove(e);
                e.KillEnemyOnOwnerClient();
            }
        }

        public static void SandExit(QuicksandTrigger __instance, Collider other)
        {
            var e = EnemyOf(other);
            if (e != null) Release(e);
        }

        private static void Release(EnemyAI e)
        {
            if (!sinking.TryGetValue(e, out var s)) return;
            sinking.Remove(e);
            if (e.agent == null || e.isEnemyDead) return;
            e.agent.speed = s.speed;
            e.agent.acceleration = s.acceleration;
        }

        public static System.Exception SandExitFinalizer(System.Exception __exception, Collider other) =>
            __exception is System.NullReferenceException && other != null && other.GetComponent<PlayerControllerB>() == null ? null : __exception;

        public static System.Exception SpiderHitFinalizer(System.Exception __exception, PlayerControllerB playerWhoHit) =>
            playerWhoHit == null && __exception is System.NullReferenceException ? null : __exception;

        // ---------- Treffer ohne Spieler (Geschütz, Mine) machen Bracken/Hoarding Bug nicht wütend ----------
        public static void BrackenBefore(FlowermanAI __instance, out Vector2 __state) =>
            __state = new Vector2(__instance.angerMeter, __instance.angerCheckInterval);

        public static void BrackenAfter(FlowermanAI __instance, PlayerControllerB playerWhoHit, Vector2 __state)
        {
            if (playerWhoHit != null || __instance.isEnemyDead) return;
            __instance.angerMeter = __state.x;
            __instance.angerCheckInterval = __state.y;
        }

        public static void HoarderBefore(HoarderBugAI __instance, out KeyValuePair<PlayerControllerB, float> __state) =>
            __state = new KeyValuePair<PlayerControllerB, float>(__instance.angryAtPlayer, __instance.angryTimer);

        public static void HoarderAfter(HoarderBugAI __instance, PlayerControllerB playerWhoHit, KeyValuePair<PlayerControllerB, float> __state)
        {
            if (playerWhoHit != null) return;
            // Vanilla setzt sonst angryAtPlayer = null und angryTimer += 18 (wütend auf "niemanden")
            __instance.angryAtPlayer = __state.Key;
            __instance.angryTimer = __state.Value;
        }
    }
}
