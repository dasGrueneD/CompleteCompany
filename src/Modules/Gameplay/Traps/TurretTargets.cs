// Fallen treffen Monster – Geschütze.
// Anders als FairAI (kompletter Nachbau von Turret.Update + eigenes Netzwerk-Objekt) bleibt hier die
// Vanilla-Steuerung: Zielen, Drehen, Laden, Feuern, Sounds, Berserk. Ergänzt wird nur:
//  - Host: sucht im Erkennungs-Modus nach Monstern, wenn kein Spieler im Visier ist (Spieler haben Vorrang)
//  - Host: schickt "zielt auf Monster X" / "Ziel weg" an alle, damit sich das Geschütz überall gleich dreht
//  - Host: im Feuer-Modus Schaden am Monster im Schussfeld (HitEnemyOnLocalClient synct das Spiel selbst)
// Spieler im Schussfeld bekommen weiterhin den Vanilla-Schaden.

using System.Collections.Generic;
using GameNetcodeStuff;
using HarmonyLib;
using LethalFlow.Net;
using Unity.Netcode;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay.Traps
{
    internal static class TurretTargets
    {
        private const string Msg = "traps.turret";
        private const float ScanInterval = 0.25f, FireInterval = 0.21f, LostSightTime = 2f, Range = 30f, AimTolerance = 12f;
        private const int EnemyLayerMask = 1 << 19;

        private class State { public EnemyAI enemy; public float scan, shot, lostSight; }
        private static readonly Dictionary<Turret, State> states = new Dictionary<Turret, State>();
        private static readonly RaycastHit[] hits = new RaycastHit[16];

        private static readonly AccessTools.FieldRef<Turret, bool> hasLineOfSight = AccessTools.FieldRefAccess<Turret, bool>("hasLineOfSight");
        private static readonly System.Action<Turret, int> switchMode =
            AccessTools.MethodDelegate<System.Action<Turret, int>>(AccessTools.Method(typeof(Turret), "SwitchTurretMode"));

        internal static void Install()
        {
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(Turret), "Update"), prefix: new HarmonyMethod(typeof(TurretTargets), nameof(BeforeUpdate)));
            Messages.On(Msg, OnTargetMessage);
            Messages.OnReset += states.Clear;
        }

        internal static void ClearAll() => states.Clear();

        private static State Get(Turret t)
        {
            if (!states.TryGetValue(t, out var s)) states[t] = s = new State();
            return s;
        }

        private static bool Gone(EnemyAI e) => e == null || e.isEnemyDead || !e.gameObject.activeInHierarchy;

        public static void BeforeUpdate(Turret __instance)
        {
            var t = __instance;
            bool busyWithOther = !t.turretActive || t.turretMode == TurretMode.Berserk || t.targetPlayerWithRotation != null;
            if (busyWithOther && !states.ContainsKey(t)) return;
            var s = Get(t);
            if (busyWithOther) { if (s.enemy != null) Drop(t, s, resetMode: false); return; }

            if (t.IsServer) HostThink(t, s);
            else if (s.enemy != null && Gone(s.enemy)) s.enemy = null;
            if (s.enemy != null) Aim(t, s);
        }

        private static void HostThink(Turret t, State s)
        {
            s.scan += Time.deltaTime;
            if (s.enemy == null)
            {
                if (t.turretMode != TurretMode.Detection || s.scan < ScanInterval || !TrapRules.MortalTurret && !TrapRules.ImmortalTriggers) return;
                s.scan = 0f;
                if (t.CheckForPlayersInLineOfSight(1.35f, angleRangeCheck: true) != null) return; // Vanilla nimmt gleich den Spieler
                var found = Sweep(t);
                if (found == null) return;
                SetEnemy(t, s, found);
                switchMode(t, (int)TurretMode.Charging);
                t.SetToModeClientRpc((int)TurretMode.Charging);
                return;
            }

            if (Gone(s.enemy) || !TrapRules.CanTarget(s.enemy) || s.lostSight >= LostSightTime || t.turretMode == TurretMode.Detection)
            {
                Drop(t, s, resetMode: true);
                return;
            }
            if (s.scan >= ScanInterval)
            {
                s.scan = 0f;
                var player = t.CheckForPlayersInLineOfSight(1.35f, angleRangeCheck: true);
                if (player != null && !player.isPlayerDead)
                {   // Spieler hat Vorrang: wie Vanilla im Erkennungs-Modus auf ihn umschalten
                    Drop(t, s, resetMode: false);
                    t.targetPlayerWithRotation = player;
                    switchMode(t, (int)TurretMode.Charging);
                    t.SwitchTargetedPlayerClientRpc((int)player.playerClientId, setModeToCharging: true);
                    return;
                }
            }
            if (t.turretMode == TurretMode.Firing)
            {
                s.shot += Time.deltaTime;
                if (s.shot >= FireInterval) { s.shot = 0f; Shoot(t, s); }
            }
        }

        // Dreht das Geschütz zum Monster (Host und Clients gleich). Vanilla dreht danach den Turm zum Kompass.
        private static void Aim(Turret t, State s)
        {
            var e = s.enemy;
            Vector3 target = TargetPoint(e);
            bool sight = Vector3.Angle(target - t.centerPoint.position, t.forwardFacingPos.forward) <= t.rotationRange
                && !Physics.Linecast(t.aimPoint.position, target, StartOfRound.Instance.collidersAndRoomMask, QueryTriggerInteraction.Ignore);
            hasLineOfSight(t) = sight;
            if (!sight) { s.lostSight += Time.deltaTime; return; }
            s.lostSight = 0f;
            t.tempTransform.position = target - Vector3.up * 0.15f;
            t.turnTowardsObjectCompass.LookAt(t.tempTransform);
        }

        // Fächer aus 7 Strahlen wie Vanilla CheckForPlayersInLineOfSight, nur auf Monster
        private static EnemyAI Sweep(Turret t)
        {
            float radius = 1.35f;
            Vector3 dir = Quaternion.Euler(0f, (int)(-t.rotationRange) / radius, 0f) * t.aimPoint.forward;
            float step = t.rotationRange / radius * 2f;
            for (int i = 0; i <= 6; i++)
            {
                var e = FirstEnemy(new Ray(t.centerPoint.position, dir), requireTargetable: true);
                if (e != null && Vector3.Angle(e.transform.position + Vector3.up - t.centerPoint.position, t.forwardFacingPos.forward) <= t.rotationRange)
                    return e;
                dir = Quaternion.Euler(0f, step / 6f, 0f) * dir;
            }
            return null;
        }

        private static void Shoot(Turret t, State s)
        {
            if (TrapRules.TurretDamage <= 0) return;
            var e = FirstEnemy(new Ray(t.aimPoint.position, t.aimPoint.forward), requireTargetable: false);
            // 0.10.1: Kleine Monster (Hoarding bug) verfehlt der dünne Strahl oft. Zeigt der Lauf grob aufs Ziel
            // und ist keine Wand dazwischen, trifft der Schuss das Ziel trotzdem.
            if (e == null && s.enemy != null && !Gone(s.enemy))
            {
                Vector3 target = TargetPoint(s.enemy);
                if (Vector3.Angle(t.aimPoint.forward, target - t.aimPoint.position) <= AimTolerance
                    && !Physics.Linecast(t.aimPoint.position, target, StartOfRound.Instance.collidersAndRoomMask, QueryTriggerInteraction.Ignore))
                    e = s.enemy;
            }
            if (e != null && TrapRules.CanDamage(e))
                e.HitEnemyOnLocalClient(TrapRules.TurretDamage, t.aimPoint.forward, null, playHitSFX: true);
        }

        private static Vector3 TargetPoint(EnemyAI e) => e.eye != null ? e.eye.position : e.transform.position + Vector3.up;

        // Erstes Monster entlang des Strahls, bevor eine Wand kommt (Monster-Collider sind Trigger)
        private static EnemyAI FirstEnemy(Ray ray, bool requireTargetable)
        {
            int n = Physics.RaycastNonAlloc(ray, hits, Range, EnemyLayerMask | StartOfRound.Instance.collidersAndRoomMask, QueryTriggerInteraction.Collide);
            System.Array.Sort(hits, 0, n, HitComparer.Instance);
            for (int i = 0; i < n; i++)
            {
                var col = hits[i].collider;
                var detect = col.GetComponent<EnemyAICollisionDetect>();
                if (detect == null) detect = col.GetComponentInParent<EnemyAICollisionDetect>();
                if (detect != null)
                {
                    var e = detect.mainScript;
                    if (e != null && (!requireTargetable || TrapRules.CanTarget(e))) return e;
                    continue;
                }
                if (!col.isTrigger) return null; // Wand
            }
            return null;
        }

        private class HitComparer : IComparer<RaycastHit>
        {
            internal static readonly HitComparer Instance = new HitComparer();
            public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
        }

        private static void SetEnemy(Turret t, State s, EnemyAI e)
        {
            s.enemy = e; s.lostSight = 0f; s.shot = 0f;
            LethalFlowPlugin.Log.LogInfo($"Fallen: Geschütz zielt auf {e.enemyType?.enemyName}.");
            Send(t, e);
        }

        private static void Drop(Turret t, State s, bool resetMode)
        {
            s.enemy = null; s.lostSight = 0f;
            hasLineOfSight(t) = false;
            if (!t.IsServer) return;
            Send(t, null);
            if (resetMode && t.turretMode != TurretMode.Detection)
            {
                switchMode(t, (int)TurretMode.Detection);
                t.SetToModeClientRpc((int)TurretMode.Detection);
            }
        }

        private static void Send(Turret t, EnemyAI e)
        {
            ulong turretId = t.NetworkObjectId, enemyId = e != null ? e.NetworkObjectId : ulong.MaxValue;
            Messages.SendToClients(Msg, 16, w => { w.WriteValueSafe(turretId); w.WriteValueSafe(enemyId); });
        }

        private static void OnTargetMessage(FastBufferReader r)
        {
            r.ReadValueSafe(out ulong turretId);
            r.ReadValueSafe(out ulong enemyId);
            var spawned = NetworkManager.Singleton.SpawnManager.SpawnedObjects;
            if (!spawned.TryGetValue(turretId, out var turretObj)) return;
            var t = turretObj.GetComponentInChildren<Turret>();
            if (t == null) return;
            EnemyAI e = null;
            if (enemyId != ulong.MaxValue && spawned.TryGetValue(enemyId, out var enemyObj)) e = enemyObj.GetComponent<EnemyAI>();
            var s = Get(t);
            s.enemy = e; s.lostSight = 0f;
        }
    }
}
