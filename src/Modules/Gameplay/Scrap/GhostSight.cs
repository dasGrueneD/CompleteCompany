// Eigener Schrott: Blaue Pyramide – Monster merken nichts vom Geist.
// PlayerIsTargetable allein reicht nicht: einige Monster haben eigene Sichtprüfungen (Butler, Nussknacker, Jester, Snare Flea,
// Stachelrochen), reagieren darauf, dass man sie ansieht (Bracken, Coil-Head), hören Schritte und Stimme oder laufen dem
// Spieler nach, den sie schon vor dem Aufheben im Visier hatten.
using System;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay.Scrap
{
    internal static class GhostSight
    {
        private static float next;
        private static PlayerControllerB Me => GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
        private static PlayerControllerB[] All => StartOfRound.Instance != null ? StartOfRound.Instance.allPlayerScripts : new PlayerControllerB[0];
        private static bool Unseen(PlayerControllerB p) => Stage3.Unseen(p);

        internal static void Install(Harmony h)
        {
            HarmonyMethod Last(string n) => new HarmonyMethod(typeof(GhostSight), n) { priority = Priority.Last };
            void Patch(Type t, string method, string prefix = null, string postfix = null)
            {
                var m = AccessTools.DeclaredMethod(t, method);
                if (m == null) { LethalFlowPlugin.Log.LogWarning($"Blaue Pyramide: {t.Name}.{method} nicht gefunden."); return; }
                try { h.Patch(m, prefix: prefix != null ? Last(prefix) : null, postfix: postfix != null ? Last(postfix) : null); }
                catch (Exception e) { LethalFlowPlugin.Log.LogWarning($"Blaue Pyramide: {t.Name}.{method}: {e.Message}"); }
            }
            // Zielen und Sehen
            Patch(typeof(EnemyAI), nameof(EnemyAI.PlayerIsTargetable), postfix: nameof(NotTargetable));
            Patch(typeof(PumaAI), nameof(EnemyAI.PlayerIsTargetable), postfix: nameof(NotTargetable));   // eigene Fassung
            Patch(typeof(EnemyAI), nameof(EnemyAI.CheckLineOfSightForPlayer), postfix: nameof(SeeOther));
            Patch(typeof(EnemyAI), nameof(EnemyAI.CheckLineOfSightForClosestPlayer), postfix: nameof(SeeOther));
            Patch(typeof(EnemyAI), nameof(EnemyAI.CheckLineOfSightForPosition), postfix: nameof(SeePosition));
            Patch(typeof(NutcrackerEnemyAI), nameof(NutcrackerEnemyAI.CheckLineOfSightForLocalPlayer), postfix: nameof(SeeMe));
            Patch(typeof(PlayerControllerB), nameof(PlayerControllerB.HasLineOfSightToPosition), postfix: nameof(LooksAtEnemy));
            Patch(typeof(PlayerControllerB), "IVisibleThreat.GetVisibility", postfix: nameof(Threat));
            // Hören, Berühren, Hinterherlaufen
            Patch(typeof(EnemyAICollisionDetect), "INoiseListener.DetectNoise", prefix: nameof(Hear));
            Patch(typeof(EnemyAICollisionDetect), nameof(EnemyAICollisionDetect.OnTriggerStay), prefix: nameof(Touch));
            Patch(typeof(EnemyAI), nameof(EnemyAI.NavigateTowardsTargetPlayer), prefix: nameof(Follow));
            // Einzelne Monster
            Patch(typeof(ButlerEnemyAI), nameof(ButlerEnemyAI.CheckLOS), prefix: nameof(ButlerForget));
            Patch(typeof(CrawlerAI), nameof(CrawlerAI.CheckForVeryClosePlayer), nameof(CrawlerBefore), nameof(CrawlerAfter));
            Patch(typeof(CentipedeAI), nameof(CentipedeAI.TriggerCentipedeFallServerRpc), prefix: nameof(FleaFall));
            Patch(typeof(StingrayAI), nameof(StingrayAI.SpitOnLocalPlayer), prefix: nameof(NotOnMe));
            Patch(typeof(StingrayAI), nameof(StingrayAI.ShowSpitOnPlayerServerRpc), prefix: nameof(SpitShown));
            Patch(typeof(EnemyAI), nameof(EnemyAI.SwitchToBehaviourState), prefix: nameof(StingrayWake));
            Patch(typeof(DressGirlAI), nameof(DressGirlAI.Update), prefix: nameof(GirlWaits));
        }

        // ================= Zielen und Sehen =================
        private static void NotTargetable(PlayerControllerB playerScript, ref bool __result) { if (__result && Unseen(playerScript)) __result = false; }

        // Das Spiel liefert nur einen Spieler. Ist das der Geist, den nächsten sichtbaren Mitspieler suchen: der Geist verdeckt niemanden.
        private static void SeeOther(EnemyAI __instance, float width, int range, int proximityAwareness, ref PlayerControllerB __result)
        {
            if (__result == null || !Unseen(__result)) return;
            __result = null;
            if (__instance.eye == null) return;
            float best = float.MaxValue;
            foreach (var p in All)
            {
                if (p == null || !p.isPlayerControlled || p.isPlayerDead || p.gameplayCamera == null || Unseen(p) || Shadow.ShadowEnemies.Apart(__instance, p)) continue;
                var at = p.gameplayCamera.transform.position;
                float d = Vector3.Distance(at, __instance.eye.position);
                if (d < best && d < range && __instance.CheckLineOfSightForPosition(at, width, range, proximityAwareness)) { best = d; __result = p; }
            }
            if (__result != null) __instance.mostOptimalDistance = best;
        }

        // Butler, Nussknacker, Jester, Snare Flea fragen direkt nach der Kopfposition eines Spielers
        private static void SeePosition(Vector3 objectPosition, ref bool __result)
        {
            if (!__result) return;
            bool ghost = false;
            foreach (var p in All)
            {
                if (p == null || p.gameplayCamera == null || (p.gameplayCamera.transform.position - objectPosition).sqrMagnitude > 0.0025f) continue;
                if (!Unseen(p)) return;
                ghost = true;
            }
            if (ghost) __result = false;
        }

        private static void SeeMe(ref bool __result) { if (__result && Unseen(Me)) __result = false; }

        // Der Blick des Geists löst bei Monstern nichts aus (Bracken wütend, Coil-Head wach). Andere Blicke (Blendgranate) bleiben.
        private static void LooksAtEnemy(PlayerControllerB __instance, Vector3 pos, ref bool __result)
        {
            if (!__result || RoundManager.Instance == null || !Unseen(__instance)) return;
            foreach (var e in RoundManager.Instance.SpawnedEnemies)
            {
                if (e == null || e.isEnemyDead) continue;
                var d = pos - e.transform.position;
                if (d.y > -0.5f && d.y < 3.5f && d.x * d.x + d.z * d.z < 0.25f) { __result = false; return; }
            }
        }

        private static void Threat(PlayerControllerB __instance, ref float __result) { if (Unseen(__instance)) __result = 0f; }

        // ================= Hören, Berühren, Hinterherlaufen =================
        // Geräusche direkt am Geist (Schritte, Stimme, Item in der Hand) hört kein Monster, außer ein sichtbarer Spieler steht näher dran.
        private static bool Hear(Vector3 noisePosition)
        {
            PlayerControllerB near = null; float best = 1.5f * 1.5f;
            foreach (var p in All)
            {
                if (p == null || !p.isPlayerControlled || p.isPlayerDead) continue;
                float d = (p.transform.position - noisePosition).sqrMagnitude;
                if (p.gameplayCamera != null) d = Mathf.Min(d, (p.gameplayCamera.transform.position - noisePosition).sqrMagnitude);
                if (d < best) { best = d; near = p; }
            }
            return near == null || !Unseen(near);
        }

        private static bool Touch(Collider other) => other == null || !other.CompareTag("Player") || !Unseen(other.GetComponent<PlayerControllerB>());

        // Das Ziel ist gerade zum Geist geworden: nur noch bis zur letzten bekannten Stelle laufen
        private static bool Follow(EnemyAI __instance) => !Unseen(__instance.targetPlayer);

        // ================= Einzelne Monster =================
        // Ohne gesehene Spieler geht der Butler von selbst wieder fegen
        private static void ButlerForget(ButlerEnemyAI __instance)
        {
            if (__instance.seenPlayers == null) return;
            for (int i = 0; i < __instance.seenPlayers.Length && i < All.Length; i++)
                if (__instance.seenPlayers[i] && Unseen(All[i])) __instance.seenPlayers[i] = false;
        }

        private static void CrawlerBefore(CrawlerAI __instance, out PlayerControllerB __state) => __state = __instance.targetPlayer;
        private static void CrawlerAfter(CrawlerAI __instance, PlayerControllerB __state)
        {
            if (__instance.targetPlayer != __state && Unseen(__instance.targetPlayer)) __instance.targetPlayer = __state;
        }

        // Snare Flea lässt sich von der Decke fallen, wenn jemand darunter steht. Der Geist zählt nicht.
        private static bool FleaFall(CentipedeAI __instance, ulong clientId)
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || clientId != nm.LocalClientId || !Unseen(Me)) return true;
            __instance.triggeredFall = false;
            return false;
        }

        private static bool NotOnMe() => !Unseen(Me);
        private static bool SpitShown(int playerId) => playerId < 0 || playerId >= All.Length || !Unseen(All[playerId]);

        // Der getarnte Stachelrochen wacht auf, wenn der eigene Spieler näher als 1,5 m kommt
        private static bool StingrayWake(EnemyAI __instance, int stateIndex)
        {
            if (stateIndex != 0 || __instance.currentBehaviourStateIndex != 1 || !(__instance is StingrayAI s)) return true;
            var me = Me;
            return s.timeSinceHitting < 10f || !Unseen(me) || Vector3.Distance(me.transform.position, s.transform.position) >= 1.5f;
        }

        // Das Geistermädchen lässt den Geist in Ruhe und macht danach weiter
        private static void GirlWaits(DressGirlAI __instance)
        {
            var me = Me;
            if (__instance.isEnemyDead || !__instance.IsOwner || __instance.hauntingPlayer != me || !Unseen(me)) return;
            if (__instance.currentBehaviourStateIndex == 1) __instance.StopChasing();
            else if (__instance.staringInHaunt && __instance.disappearOnDelayCoroutine == null) __instance.DisappearDuringHaunt();
            if (!__instance.staringInHaunt) __instance.timer = 0f;
        }

        // ================= Laufende Jagd abbrechen =================
        internal static void Tick()
        {
            if (Time.time < next) return;
            next = Time.time + 0.2f;
            var rm = RoundManager.Instance;
            if (rm == null) return;
            bool any = false;
            foreach (var p in All) if (Unseen(p)) { any = true; break; }
            if (!any) return;
            foreach (var e in rm.SpawnedEnemies)
            {
                if (e == null || e.isEnemyDead) continue;
                try { Forget(e); }
                catch (Exception x) { LethalFlowPlugin.Log.LogDebug("Blaue Pyramide: " + e.GetType().Name + ": " + x.Message); }
            }
        }

        // Jedes Monster hört so auf, wie es das im Spiel selbst tut, wenn es den Spieler verliert.
        private static void Forget(EnemyAI e)
        {
            // Blickrichtung: auf jedem PC
            if (e is ButlerEnemyAI b && Unseen(b.watchingPlayer)) b.watchingPlayer = null;
            if (e is HoarderBugAI hb && Unseen(hb.watchingPlayer)) hb.watchingPlayer = null;
            if (!e.IsOwner) return;
            if (e is PufferAI pu) { if (Unseen(pu.closestSeenPlayer)) pu.closestSeenPlayer = null; return; }
            if (!Unseen(e.targetPlayer)) return;
            int state = e.currentBehaviourStateIndex;
            switch (e)
            {
                case SandSpiderAI s when state == 2: s.targetPlayer = null; s.StopChasing(); break;
                case JesterAI j: j.targetPlayer = null; j.movingTowardsTargetPlayer = false; break;
                case ClaySurgeonAI c: c.targetPlayer = null; c.hasLOS = false; c.beatsSinceSeeingPlayer = 7; break;
                case HoarderBugAI h when state == 2: h.angryTimer = 0f; h.angryAtPlayer = null; h.targetPlayer = null; h.SwitchToBehaviourState(1); break;
                case CrawlerAI t when state == 1 && !t.lostPlayerInChase: t.lostPlayerInChase = true; t.noticePlayerTimer = 0f; break;
                case CadaverBloomAI c when !c.lostPlayerInChase: c.lostPlayerInChase = true; break;
                case MaskedPlayerEnemy m when state == 1 && m.lostLOSTimer < 3.5f: m.lostLOSTimer = 3.5f; break;
                case ButlerEnemyAI bu when state == 2 && !bu.lostPlayerInChase: bu.lostPlayerInChase = true; break;
            }
        }
    }
}
