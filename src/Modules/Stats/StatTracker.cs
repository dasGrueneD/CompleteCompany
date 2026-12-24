// Statistiken (M5): zählt, was der EIGENE Spieler tut. Alle Haken hängen an Stellen, die beim Verursacher selbst laufen,
// darum braucht das Zählen kein Netzwerk. Den Abgleich zwischen den Spielern macht StatBook.cs.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.RegularExpressions;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace LethalFlow.Modules.Stats
{
    internal static class StatTracker
    {
        private static PlayerControllerB Me => GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
        private static bool IsMe(PlayerControllerB p) => p != null && p == Me;

        internal static void Install()
        {
            StatBook.Install();
            Patch(typeof(PlayerControllerB), "ConnectClientToPlayerObject", post: nameof(Joined));
            Patch(typeof(PlayerControllerB), nameof(PlayerControllerB.KillPlayer), nameof(KillBefore), nameof(KillAfter));
            Patch(typeof(PlayerControllerB), nameof(PlayerControllerB.DamagePlayer), nameof(DamageBefore), nameof(DamageAfter));
            Patch(typeof(PlayerControllerB), nameof(PlayerControllerB.SetItemInElevator), nameof(ShipItemBefore), nameof(ShipItemAfter));
            Patch(typeof(EnemyAI), nameof(EnemyAI.HitEnemy), nameof(EnemyHit));
            Patch(typeof(EnemyAI), nameof(EnemyAI.KillEnemy), nameof(EnemyKilled));
            Patch(typeof(Landmine), "OnTriggerExit", nameof(MineBefore), nameof(MineAfter));
            Patch(typeof(StartOfRound), nameof(StartOfRound.ShipHasLeft), post: nameof(RoundOver));
            Patch(typeof(TimeOfDay), nameof(TimeOfDay.SyncNewProfitQuotaClientRpc), nameof(QuotaDone));
            Patch(typeof(Terminal), "LoadNewNodeIfAffordable", nameof(BuyBefore), nameof(BuyAfter));
            Patch(typeof(InteractTrigger), nameof(InteractTrigger.Interact), nameof(Pressed));
            Patch(typeof(StartOfRound), nameof(StartOfRound.SetShipDoorsClosed), nameof(DoorBefore), nameof(DoorAfter));

            var go = new GameObject("LFStatistik") { hideFlags = HideFlags.HideAndDontSave };
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<Ticker>();
            LethalFlowPlugin.Log.LogInfo("Statistik: aktiv.");
        }

        private static void Patch(Type t, string method, string pre = null, string post = null)
        {
            try
            {
                LethalFlowPlugin.H.Patch(AccessTools.Method(t, method),
                    pre != null ? new HarmonyMethod(typeof(StatTracker), pre) : null, post != null ? new HarmonyMethod(typeof(StatTracker), post) : null);
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning($"Statistik: {t.Name}.{method} nicht gefunden, dieser Wert wird nicht gezählt: {e.Message}"); }
        }

        private static void Joined()
        {
            ulong id = 0;
            try { var l = GameNetworkManager.Instance.currentLobby; if (l.HasValue) id = l.Value.Id.Value; } catch { }
            StatBook.Joined(id);
            brought.Clear(); killed.Clear(); lastHit.Clear();
        }

        // ---------- Tode ----------
        private static void KillBefore(PlayerControllerB __instance, out bool __state) => __state = __instance.isPlayerDead;
        private static void KillAfter(PlayerControllerB __instance, CauseOfDeath causeOfDeath, bool __state)
        {
            if (__state || !__instance.isPlayerDead || !IsMe(__instance)) return;
            StatBook.Add(Stat.Deaths);
            string by;
            try { by = Killer(__instance, causeOfDeath); } catch { by = "#" + causeOfDeath; }
            StatBook.Add(Stat.By + by);
            LethalFlowPlugin.Log.LogInfo("Statistik: Tod durch " + by + ".");
        }

        private static readonly Regex dynName = new Regex(@"([A-Za-z_]\w*)::", RegexOptions.Compiled);

        /// <summary>Wer war's? Steht im Aufrufstapel ein Monster oder eine Falle, dann das. Sonst das nächste Monster, wenn die Todesart
        /// nach Monster aussieht. Sonst die Todesart selbst. „#“ davor = kein Monster.</summary>
        private static string Killer(PlayerControllerB me, CauseOfDeath cause)
        {
            foreach (var f in new StackTrace(1, false).GetFrames() ?? new StackFrame[0])
            {
                var m = f?.GetMethod();
                if (m == null) continue;
                var t = m.DeclaringType;
                while (t != null && t.DeclaringType != null) t = t.DeclaringType;   // Coroutinen und Lambdas liegen in Unterklassen
                if (t == null)
                {
                    var hit = dynName.Match(m.Name ?? "");   // von Harmony geänderte Methoden: „DMD<SpringManAI::OnCollideWithPlayer>“
                    if (hit.Success) t = AccessTools.TypeByName(hit.Groups[1].Value);
                    if (t == null) continue;
                }
                if (typeof(EnemyAI).IsAssignableFrom(t)) return EnemyName(t, me);
                if (t == typeof(Turret) || t == typeof(SpikeRoofTrap) || t == typeof(VehicleController) || t == typeof(ShotgunItem) || t == typeof(HauntedMaskItem) || t == typeof(DepositItemsDesk)) return "#" + t.Name;
                if (t == typeof(VehicleCollisionTrigger)) return "#" + nameof(VehicleController);
                if (t == typeof(Landmine) && !m.Name.Contains("SpawnExplosion")) return "#" + nameof(Landmine);   // SpawnExplosion nutzen auch andere
                if (t == typeof(StormyWeather)) return "#" + nameof(StormyWeather);
            }
            switch (cause)
            {
                case CauseOfDeath.Mauling: case CauseOfDeath.Strangulation: case CauseOfDeath.Snipping: case CauseOfDeath.Scratching: case CauseOfDeath.Stabbing: case CauseOfDeath.Kicking:
                    var near = Nearest(me, null, 8f);
                    if (near != null) return near.enemyType.enemyName;
                    break;
            }
            return "#" + cause;
        }

        private static string EnemyName(Type t, PlayerControllerB me)
        {
            var e = Nearest(me, t, float.MaxValue);
            return e != null ? e.enemyType.enemyName : t.Name;
        }

        private static EnemyAI Nearest(PlayerControllerB me, Type t, float max)
        {
            EnemyAI best = null; float bd = max;
            if (RoundManager.Instance == null) return null;
            foreach (var e in RoundManager.Instance.SpawnedEnemies)
            {
                if (e == null || e.enemyType == null || (t != null ? !t.IsInstanceOfType(e) : e.isEnemyDead)) continue;
                float d = Vector3.Distance(e.transform.position, me.positionOfDeath);
                if (d < bd) { bd = d; best = e; }
            }
            return best;
        }

        // ---------- Stürze (nur solche, die weh tun) ----------
        private static void DamageBefore(PlayerControllerB __instance, out int __state) => __state = __instance.isPlayerDead ? -1 : __instance.health;
        private static void DamageAfter(PlayerControllerB __instance, bool fallDamage, int __state)
        {
            if (fallDamage && __state >= 0 && IsMe(__instance) && (__instance.health < __state || __instance.isPlayerDead)) StatBook.Add(Stat.Falls);
        }

        // ---------- Schrott zum Schiff: jedes Teil nur einmal, auch wenn man es wieder hinausträgt ----------
        private static readonly HashSet<int> brought = new HashSet<int>();
        private static void ShipItemBefore(GrabbableObject gObject, out bool __state) => __state = gObject != null && gObject.isInShipRoom;
        private static void ShipItemAfter(PlayerControllerB __instance, bool droppedInShipRoom, GrabbableObject gObject, bool __state)
        {
            if (__state || !droppedInShipRoom || !IsMe(__instance) || gObject == null || gObject.itemProperties == null) return;
            if (!gObject.itemProperties.isScrap || gObject.scrapPersistedThroughRounds || !brought.Add(gObject.GetInstanceID())) return;
            StatBook.Add(Stat.Scrap, gObject.scrapValue);
        }

        // ---------- Monster: zählt für den, der zuletzt getroffen hat ----------
        private static readonly Dictionary<int, (PlayerControllerB who, float at)> lastHit = new Dictionary<int, (PlayerControllerB, float)>();
        private static readonly HashSet<int> killed = new HashSet<int>();
        private static void EnemyHit(EnemyAI __instance, PlayerControllerB playerWhoHit)
        {
            if (!__instance.isEnemyDead) lastHit[__instance.GetInstanceID()] = (playerWhoHit, Time.time);
        }

        private static void EnemyKilled(EnemyAI __instance, bool destroy)
        {
            if (__instance.enemyType == null || (!__instance.enemyType.canDie && !destroy)) return;
            int id = __instance.GetInstanceID();
            if (!lastHit.TryGetValue(id, out var h) || !IsMe(h.who) || Time.time - h.at > 15f || !killed.Add(id)) return;
            StatBook.Add(Stat.Kills);
        }

        // ---------- Minen ----------
        private static void MineBefore(Landmine __instance, out bool __state) => __state = __instance.hasExploded;
        private static void MineAfter(Landmine __instance, Collider other, bool __state)
        {
            if (!__state && __instance.hasExploded && other != null && other.CompareTag("Player") && IsMe(other.GetComponent<PlayerControllerB>())) StatBook.Add(Stat.Mines);
        }

        // ---------- Runden und Quoten ----------
        private static float lastRound = -100f;
        private static void RoundOver(StartOfRound __instance)
        {
            if (Me == null || __instance.currentLevel == null || !__instance.currentLevel.planetHasTime || Time.realtimeSinceStartup - lastRound < 10f) return;
            lastRound = Time.realtimeSinceStartup;
            brought.Clear(); killed.Clear(); lastHit.Clear();
            StatBook.Add(Stat.Rounds);
            StatBook.Save();
        }

        private static void QuotaDone(TimeOfDay __instance)
        {
            // Der Host läuft zweimal durch: einmal zum Verschicken, einmal zum Ausführen
            if (__instance.__rpc_exec_stage == NetworkBehaviour.__RpcExecStage.Execute && Me != null) StatBook.Add(Stat.Quotas);
        }

        // ---------- Credits ----------
        private static void BuyBefore(Terminal __instance, out int __state) => __state = __instance.groupCredits;
        private static void BuyAfter(Terminal __instance, int __state) => Spent(__state - __instance.groupCredits);
        /// <summary>Auch von Jarvis-Bestellungen und eigenen Terminal-Befehlen aufgerufen.</summary>
        internal static void Spent(int credits) { if (credits > 0) StatBook.Add(Stat.Spent, credits); }

        // ---------- Tür zu, während jemand draußen ist ----------
        private static float doorPressed = -100f;
        internal static void DoorPressed() => doorPressed = Time.time;
        private static void Pressed(InteractTrigger __instance)
        {
            for (var t = __instance.transform; t != null; t = t.parent)
                if (t.name == "StopButton" || t.name == "StartButton") { DoorPressed(); return; }
        }

        private static void DoorBefore(StartOfRound __instance, out bool __state) => __state = __instance.hangarDoorsClosed;
        private static void DoorAfter(StartOfRound __instance, bool closed, bool __state)
        {
            if (__state || !closed || Time.time - doorPressed > 3f || !__instance.shipHasLanded || __instance.shipIsLeaving) return;
            doorPressed = -100f;
            foreach (var p in __instance.allPlayerScripts)
                if (p != null && !IsMe(p) && p.isPlayerControlled && !p.isPlayerDead && !p.isInHangarShipRoom) { StatBook.Add(Stat.Door); return; }
        }

        // ---------- Laufen und Emotes ----------
        private sealed class Ticker : MonoBehaviour
        {
            private Vector3 last;
            private bool hasLast, emoting;
            private float inside, outside;

            private void Update()
            {
                StatBook.Tick();
                var me = Me; var sor = StartOfRound.Instance;
                if (me == null || sor == null) { hasLast = emoting = false; return; }

                if (me.performingEmote && !emoting && !me.isPlayerDead) StatBook.Add(Stat.Emotes);
                emoting = me.performingEmote;

                bool walks = sor.shipHasLanded && !sor.shipIsLeaving && me.isPlayerControlled && !me.isPlayerDead && !me.isInHangarShipRoom && !me.inVehicleAnimation && !me.isClimbingLadder;
                if (!walks) { hasLast = false; return; }
                var p = me.transform.position;
                if (hasLast)
                {
                    float d = new Vector2(p.x - last.x, p.z - last.z).magnitude;
                    if (d < Mathf.Max(0.5f, 25f * Time.deltaTime))   // schneller = Teleport
                    {
                        if (me.isInsideFactory) inside += d; else outside += d;
                    }
                    // in Stücken buchen: viele winzige Beträge gingen in großen Zahlen verloren
                    if (inside >= 5f) { StatBook.Add(Stat.In, inside); inside = 0f; }
                    if (outside >= 5f) { StatBook.Add(Stat.Out, outside); outside = 0f; }
                }
                last = p; hasLast = true;
            }
        }
    }
}
