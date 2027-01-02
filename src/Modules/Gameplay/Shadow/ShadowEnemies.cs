// LethalFlow – Schattenwelt, Monster (1.6.2, Schritt 4). Normale Monster gehören zu Welt 0, der Schatten-Riese zu Welt 1.
// Verschiedene Welten: unsichtbar, stumm, kein Scan, kein Zielen, kein Berühren, kein Schlagen, kein Hören.
// Der Host stellt genau einen Riesen auf, sobald der erste Spieler die Schattenwelt betritt. Er steht nicht in
// RoundManager.SpawnedEnemies und zählt nicht zur Monster-Menge des Mondes: Jarvis, Zuschauen usw. kennen ihn nicht.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using GameNetcodeStuff;
using HarmonyLib;
using LethalFlow.Net;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace LethalFlow.Modules.Gameplay.Shadow
{
    internal static class ShadowEnemies
    {
        internal const string MsgGiant = "shadow.giant";
        private const int SightRange = 30;   // wie Riesen bei Nebel im Spiel, der Spieler sieht hier auch nicht weiter
        private static readonly HashSet<ulong> ids = new HashSet<ulong>();
        private static readonly List<ForestGiantAI> giants = new List<ForestGiantAI>();
        private static readonly Dictionary<EnemyAI, ShadowHide> hidden = new Dictionary<EnemyAI, ShadowHide>();
        private static float scanAt, rescanAt;
        private static PlayerControllerB Me => GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;

        internal static void Install(Harmony h)
        {
            HarmonyMethod M(string n) => new HarmonyMethod(typeof(ShadowEnemies), n);
            foreach (var t in new[] { typeof(EnemyAI), typeof(PumaAI) })   // PumaAI hat eine eigene Fassung
                h.Patch(AccessTools.DeclaredMethod(t, nameof(EnemyAI.PlayerIsTargetable)), postfix: M(nameof(Targetable)));
            h.Patch(AccessTools.Method(typeof(EnemyAI), nameof(EnemyAI.CheckLineOfSightForPlayer)), postfix: M(nameof(SeeOne)));
            h.Patch(AccessTools.Method(typeof(EnemyAI), nameof(EnemyAI.CheckLineOfSightForClosestPlayer)), postfix: M(nameof(SeeOne)));
            h.Patch(AccessTools.Method(typeof(EnemyAI), nameof(EnemyAI.GetAllPlayersInLineOfSightNonAlloc),
                new[] { typeof(float), typeof(int), typeof(Transform), typeof(float), typeof(int) }), prefix: M(nameof(GiantSight)), transpiler: M(nameof(ThroughShip)));
            h.Patch(AccessTools.Method(typeof(EnemyAI), nameof(EnemyAI.CheckLineOfSightForPosition)), transpiler: M(nameof(ThroughShip)));
            h.Patch(AccessTools.Method(typeof(ForestGiantAI), nameof(ForestGiantAI.OnCollideWithPlayer)), transpiler: M(nameof(ThroughShip)));
            h.Patch(AccessTools.Method(typeof(ForestGiantAI), nameof(ForestGiantAI.ReachForPlayerIfClose)), transpiler: M(nameof(ThroughShip)));
            h.Patch(AccessTools.Method(typeof(EnemyAICollisionDetect), nameof(EnemyAICollisionDetect.OnTriggerStay)), prefix: M(nameof(Touch)));
            h.Patch(AccessTools.Method(typeof(EnemyAICollisionDetect), "INoiseListener.DetectNoise"), prefix: M(nameof(Hear)));
            h.Patch(AccessTools.Method(typeof(EnemyAI), nameof(EnemyAI.HitEnemyOnLocalClient)), prefix: new HarmonyMethod(typeof(ShadowEnemies), nameof(Hit)) { priority = Priority.First });
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), "IVisibleThreat.GetVisibility"), postfix: M(nameof(PlayerThreat)));
            h.Patch(AccessTools.Method(typeof(ForestGiantAI), "IVisibleThreat.GetVisibility"), postfix: M(nameof(GiantThreat)));
            h.Patch(AccessTools.Method(typeof(ForestGiantAI), nameof(ForestGiantAI.GiantSeePlayerEffect)), prefix: M(nameof(NotForMe)));
            h.Patch(AccessTools.Method(typeof(RadMechAI), nameof(RadMechAI.Stomp)), prefix: M(nameof(NotForMe)));
            h.Patch(AccessTools.Method(typeof(SandWormAI), nameof(SandWormAI.ShakePlayerCameraInProximity)), prefix: M(nameof(NotForMe)));
            h.Patch(AccessTools.Method(typeof(PlayAudioAnimationEvent), nameof(PlayAudioAnimationEvent.ScreenShake)), prefix: M(nameof(NoShake)));
            Messages.On(MsgGiant, r =>
            {
                r.ReadValueSafe(out int n);
                for (int i = 0; i < n && i < 16; i++) { r.ReadValueSafe(out ulong id); ids.Add(id); }
            });
        }

        // ================= Welten =================
        private static bool Active => ids.Count > 0 || ShadowWorld.Any;
        private static bool IsGiant(EnemyAI e) => ids.Count > 0 && e is ForestGiantAI && ids.Contains(e.NetworkObjectId);
        private static int WorldOf(EnemyAI e) => IsGiant(e) ? 1 : 0;
        internal static bool Apart(EnemyAI e, PlayerControllerB p) => Active && e != null && p != null && WorldOf(e) != ShadowWorld.World(p);

        /// <summary>Welt, die auf diesem PC zu sehen ist: die eigene, tot die des Spielers, dem man zuschaut.</summary>
        private static int ViewWorld(PlayerControllerB me) =>
            ShadowWorld.World(me.isPlayerDead && me.spectatedPlayerScript != null ? me.spectatedPlayerScript : me);

        // ================= Regeln =================
        private static void Targetable(EnemyAI __instance, PlayerControllerB playerScript, bool overrideInsideFactoryCheck, ref bool __result)
        {
            if (!Active || playerScript == null) return;
            if (Apart(__instance, playerScript)) { __result = false; return; }
            // Schatten-Riese: das unsichtbare Schiff schützt nicht (Vanilla: Schiffstür zu = drinnen sicher)
            if (!__result && IsGiant(__instance))
                __result = playerScript.isPlayerControlled && !playerScript.isPlayerDead && playerScript.inAnimationWithEnemy == null
                    && (overrideInsideFactoryCheck || !playerScript.isInsideFactory) && playerScript.sinkingValue < 0.73f;
        }

        // Diese Abfragen kennen PlayerIsTargetable nicht. Ist der Gefundene in der anderen Welt, den nächsten passenden suchen.
        private static void SeeOne(EnemyAI __instance, float width, int range, int proximityAwareness, ref PlayerControllerB __result)
        {
            if (__result == null || !Apart(__instance, __result)) return;
            __result = null;
            if (__instance.eye == null) return;
            float best = float.MaxValue;
            foreach (var p in StartOfRound.Instance.allPlayerScripts)
            {
                if (p == null || !p.isPlayerControlled || p.isPlayerDead || p.gameplayCamera == null || Apart(__instance, p)) continue;
                var at = p.gameplayCamera.transform.position;
                float d = Vector3.Distance(at, __instance.eye.position);
                if (d < best && d < range && __instance.CheckLineOfSightForPosition(at, width, range, proximityAwareness)) { best = d; __result = p; }
            }
            if (__result != null) __instance.mostOptimalDistance = best;
        }

        private static void GiantSight(EnemyAI __instance, ref int range) { if (IsGiant(__instance)) range = Mathf.Min(range, SightRange); }

        // Das Schiff gibt es in der Schattenwelt nicht: der Schatten-Riese sieht und greift hindurch. Alle anderen Monster
        // laufen unverändert über Physics.Linecast.
        private static IEnumerable<CodeInstruction> ThroughShip(IEnumerable<CodeInstruction> code, System.Reflection.MethodBase original)
        {
            int n = 0;
            foreach (var c in code)
            {
                if ((c.opcode == OpCodes.Call || c.opcode == OpCodes.Callvirt) && c.operand is System.Reflection.MethodInfo m && m.DeclaringType == typeof(Physics) && m.Name == nameof(Physics.Linecast))
                {
                    var types = m.GetParameters().Select(p => p.ParameterType).Append(typeof(EnemyAI)).ToArray();
                    var mine = typeof(ShadowEnemies).GetMethod(nameof(Line), AccessTools.all, null, types, null);
                    if (mine != null)
                    {
                        n++;
                        yield return new CodeInstruction(OpCodes.Ldarg_0) { labels = c.labels, blocks = c.blocks };
                        yield return new CodeInstruction(OpCodes.Call, mine);
                        continue;
                    }
                }
                yield return c;
            }
            if (n == 0) LethalFlowPlugin.Log.LogWarning("Schattenwelt: keine Sichtprüfung gefunden in " + original.Name + ".");
            else LethalFlowPlugin.Log.LogDebug($"Schattenwelt: {n} Sichtprüfungen in {original.Name}.");
        }

        private static bool Line(Vector3 a, Vector3 b, int mask, EnemyAI e) => Line(a, b, mask, QueryTriggerInteraction.UseGlobal, e);
        private static bool Line(Vector3 a, Vector3 b, int mask, QueryTriggerInteraction q, EnemyAI e) => IsGiant(e) ? Blocked(a, b, out _, mask, q) : Physics.Linecast(a, b, mask, q);
        private static bool Line(Vector3 a, Vector3 b, out RaycastHit hit, int mask, QueryTriggerInteraction q, EnemyAI e) => IsGiant(e) ? Blocked(a, b, out hit, mask, q) : Physics.Linecast(a, b, out hit, mask, q);

        private static bool Blocked(Vector3 a, Vector3 b, out RaycastHit hit, int mask, QueryTriggerInteraction q)
        {
            hit = default;
            if (!Physics.Linecast(a, b, mask, q)) return false;
            foreach (var h in Physics.RaycastAll(a, b - a, Vector3.Distance(a, b), mask, q))
                if (!ShadowScene.OfShip(h.collider.transform)) { hit = h; return true; }
            return false;
        }

        private static bool Touch(EnemyAICollisionDetect __instance, Collider other)
        {
            if (!Active || __instance.mainScript == null || other == null) return true;
            if (other.CompareTag("Player")) return !Apart(__instance.mainScript, other.GetComponent<PlayerControllerB>());
            if (ids.Count > 0 && other.CompareTag("Enemy"))
            {
                var o = other.GetComponent<EnemyAICollisionDetect>();
                return o == null || o.mainScript == null || WorldOf(o.mainScript) == WorldOf(__instance.mainScript);
            }
            return true;
        }

        // Ein Geräusch gehört zur Welt des Spielers, der direkt daneben steht. Ohne Spieler hören es alle.
        private static bool Hear(EnemyAICollisionDetect __instance, Vector3 noisePosition)
        {
            if (!Active || __instance.mainScript == null || StartOfRound.Instance == null) return true;
            PlayerControllerB near = null; float best = 3f * 3f;
            foreach (var p in StartOfRound.Instance.allPlayerScripts)
            {
                if (p == null || !p.isPlayerControlled || p.isPlayerDead) continue;
                float d = (p.transform.position - noisePosition).sqrMagnitude;
                if (d < best) { best = d; near = p; }
            }
            return near == null || !Apart(__instance.mainScript, near);
        }

        private static bool Hit(EnemyAI __instance, PlayerControllerB playerWhoHit) => !Apart(__instance, playerWhoHit);
        private static void PlayerThreat(PlayerControllerB __instance, ref float __result) { if (ShadowWorld.InShadow(__instance)) __result = 0f; }
        private static void GiantThreat(ForestGiantAI __instance, ref float __result) { if (IsGiant(__instance)) __result = 0f; }
        private static bool NotForMe(EnemyAI __instance) => !Apart(__instance, Me);
        private static bool NoShake(PlayAudioAnimationEvent __instance) => !Active || !Apart(__instance.GetComponentInParent<EnemyAI>(), Me);

        // ================= Riese (Host) =================
        /// <summary>Host: der erste Spieler betritt die Schattenwelt. Genau ein lebender Riese, nicht gleich am Eingang.</summary>
        internal static void HostGiant(bool first)
        {
            try
            {
                giants.RemoveAll(g => g == null);
                var g1 = giants.FirstOrDefault(g => !g.isEnemyDead);
                if (g1 == null) Spawn();
                else if (first && Vector3.Distance(g1.transform.position, ShadowPortals.Exit()) < 40f && g1.agent != null && g1.agent.enabled)
                {
                    // Niemand sieht ihn gerade: vom Eingang wegsetzen, damit man nicht direkt in ihn hineinläuft
                    var to = Spot();
                    if (to.HasValue && g1.agent.Warp(to.Value)) { g1.serverPosition = to.Value; g1.SyncPositionToClients(); }
                }
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogError("Schattenwelt: Riese: " + e); }
            if (ids.Count > 0)
                Messages.SendToClients(MsgGiant, 4 + 8 * ids.Count, w => { int n = ids.Count; w.WriteValueSafe(n); foreach (var id in ids) w.WriteValueSafe(id); });
        }

        /// <summary>Host: ein Spieler ist nicht mehr in der Schattenwelt. Der Riese bricht seine Jagd auf ihn sofort ab.</summary>
        internal static void HostLeft(int idx)
        {
            foreach (var g in giants)
            {
                if (g == null || g.isEnemyDead || !g.IsOwner || g.inEatingPlayerAnimation) continue;
                if (g.playerStealthMeters != null && idx >= 0 && idx < g.playerStealthMeters.Length) g.playerStealthMeters[idx] = 0f;
                if (g.currentBehaviourStateIndex != 1 || g.chasingPlayer == null || (int)g.chasingPlayer.playerClientId != idx) continue;
                g.targetPlayer = null; g.movingTowardsTargetPlayer = false;
                g.chasingPlayerInLOS = false; g.noticePlayerTimer = 0f; g.investigating = false; g.timeSpentStaring = 0f;
                g.SwitchToBehaviourState(0);
            }
        }

        /// <summary>Jemand hat die Welt gewechselt: im nächsten Bild neu ein- und ausblenden.</summary>
        internal static void Refresh() => scanAt = 0f;

        private static void Spawn()
        {
            var type = StartOfRound.Instance.levels.Where(l => l != null && l.OutsideEnemies != null).SelectMany(l => l.OutsideEnemies)
                .Select(s => s != null ? s.enemyType : null).FirstOrDefault(t => t != null && t.enemyPrefab != null && t.enemyPrefab.GetComponent<ForestGiantAI>() != null);
            var at = Spot();
            if (type == null || !at.HasValue) { LethalFlowPlugin.Log.LogWarning("Schattenwelt: kein Riese möglich (Vorlage: " + (type != null) + ", Platz: " + at.HasValue + ")."); return; }
            var r = RoundManager.Instance.SpawnEnemyGameObject(at.Value, UnityEngine.Random.Range(0f, 360f), -1, type);
            if (!r.TryGet(out NetworkObject no)) return;
            var ai = no.GetComponent<ForestGiantAI>();
            ids.Add(no.NetworkObjectId); giants.Add(ai);
            ai.removedPowerLevel = true;   // wurde nie zur Monster-Menge gezählt, also später auch nicht abziehen
            RoundManager.Instance.SpawnedEnemies.Remove(ai);
            scanAt = 0f;
            LethalFlowPlugin.Log.LogInfo($"Schattenwelt: Riese steht bei {at.Value:F1}, {Vector3.Distance(at.Value, ShadowPortals.Exit()):F0} m vom Haupteingang.");
        }

        private static Vector3? Spot()
        {
            var nodes = RoundManager.Instance != null ? RoundManager.Instance.outsideAINodes : null;
            if (nodes == null || nodes.Length == 0) nodes = GameObject.FindGameObjectsWithTag("OutsideAINode");
            var exit = ShadowPortals.Exit(); var ship = StartOfRound.Instance.elevatorTransform.position;
            var good = new List<Vector3>();
            foreach (var n in nodes)
                if (n != null && NavMesh.SamplePosition(n.transform.position, out var hit, 6f, NavMesh.AllAreas) && Vector3.Distance(hit.position, ship) > 25f) good.Add(hit.position);
            if (good.Count == 0) return null;
            // 45 m oder mehr weg, aber nicht am anderen Ende der Karte. Kleine Karte: so weit weg wie möglich
            var far = good.Where(v => Vector3.Distance(v, exit) >= 45f).OrderBy(v => Vector3.Distance(v, exit)).ToList();
            if (far.Count > 0) return far[UnityEngine.Random.Range(0, Mathf.Max(1, far.Count / 2))];
            return good.OrderByDescending(v => Vector3.Distance(v, exit)).First();
        }

        // ================= Ausblenden =================
        private static bool Keep(Component c) => c.GetComponentInParent<GrabbableObject>() != null || c.GetComponentInParent<PlayerControllerB>() != null;

        internal static void Tick(PlayerControllerB me)
        {
            if (!Active && hidden.Count == 0) return;
            if (Time.time < scanAt) return;
            scanAt = Time.time + 0.2f;
            bool full = Time.time > rescanAt;
            if (full) rescanAt = Time.time + 2f;
            try
            {
                int view = ViewWorld(me);
                var rm = RoundManager.Instance;
                if (ids.Count > 0)
                {
                    if (rm != null)
                        for (int i = rm.SpawnedEnemies.Count - 1; i >= 0; i--)
                            if (IsGiant(rm.SpawnedEnemies[i])) { if (rm.SpawnedEnemies[i] is ForestGiantAI g && !giants.Contains(g)) giants.Add(g); rm.SpawnedEnemies.RemoveAt(i); }
                    foreach (var g in giants) One(g, 1 != view, full);
                }
                if (rm != null) foreach (var e in rm.SpawnedEnemies) One(e, view != 0, full);
                foreach (var e in hidden.Keys.Where(e => e == null).ToList()) { hidden[e].Show(false); hidden.Remove(e); }
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogDebug("Schattenwelt Monster: " + e.Message); }
        }

        private static void One(EnemyAI e, bool hide, bool full)
        {
            if (e == null) return;
            if (hidden.TryGetValue(e, out var h))
            {
                if (!hide) { h.Show(!e.isEnemyDead); hidden.Remove(e); }
                else if (full) h.Hide(e.transform, Keep);
            }
            else if (hide) { h = new ShadowHide(); hidden[e] = h; h.Hide(e.transform, Keep); }
        }

        internal static void Clear()
        {
            foreach (var k in hidden) k.Value.Show(k.Key != null && !k.Key.isEnemyDead);
            hidden.Clear();
            var nm = NetworkManager.Singleton;
            if (nm != null && nm.IsListening && nm.IsServer)
                foreach (var g in giants)
                    try { if (g != null && g.NetworkObject != null && g.NetworkObject.IsSpawned) g.NetworkObject.Despawn(); }
                    catch (Exception e) { LethalFlowPlugin.Log.LogDebug("Schattenwelt Riese weg: " + e.Message); }
            giants.Clear(); ids.Clear();
        }
    }
}
