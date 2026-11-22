// Gameplay-Modul: Laserpointer-Minen (0.34, Idee von LaserPointerDetonator 1.0.1 von Kittenji, eigener Code;
// Vergleich 22.11.: nur Felddeklarationen gleich, Treffer-Geometrie und Netz eigen)
// Wer mit einem eingeschalteten Laserpointer eine Sekunde lang auf eine Landmine leuchtet, zündet sie aus der Ferne.
// Nur der Halter rechnet, die Explosion läuft über das Vanilla-RPC (ExplodeMineServerRpc) → alle sehen sie.
// Jarvis (eigene Idee): beim ersten Aufheben eines Laserpointers fragt er, was wohl mit einer Mine passiert.

using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay.Ideas
{
    internal static class LaserMines
    {
        internal static bool Active;

        internal static void Install()
        {
            LethalFlowPlugin.H.PatchAll(typeof(LaserMines));
            Active = true;
            LethalFlowPlugin.Log.LogInfo("Laserpointer-Minen: aktiv.");
        }

        internal static bool IsLaser(GrabbableObject g) =>
            g is FlashlightItem f && f.itemProperties != null && f.itemProperties.itemName != null && f.itemProperties.itemName.ToLowerInvariant().Contains("laser");

        [HarmonyPatch(typeof(Landmine), "Start"), HarmonyPostfix]
        private static void MineStart(Landmine __instance)
        {
            if (__instance.GetComponent<LaserMineTarget>() == null) __instance.gameObject.AddComponent<LaserMineTarget>();
        }

        [HarmonyPatch(typeof(FlashlightItem), "Start"), HarmonyPostfix]
        private static void LightStart(FlashlightItem __instance)
        {
            if (IsLaser(__instance) && __instance.GetComponent<LaserPointerRay>() == null) __instance.gameObject.AddComponent<LaserPointerRay>();
        }
    }

    internal class LaserPointerRay : MonoBehaviour
    {
        private FlashlightItem item;

        private Light Beam => item.usingPlayerHelmetLight && item.playerHeldBy != null ? item.playerHeldBy.helmetLight : item.flashlightBulb;

        private void Awake() => item = GetComponent<FlashlightItem>();
        internal static string LastBeam = "";

        private void Update()
        {
            if (item == null || !item.isBeingUsed || !item.IsOwner || LaserMineTarget.Instances.Count == 0) return;
            if (Skills.Skills.Active && !Skills.Skills.Has("AUS-11.2")) return;   // 0.69 Skill Fernzünder
            var b = Beam;
            if (b == null) return;
            LastBeam = $"{b.name} pos={b.transform.position} fwd={b.transform.forward} t={Time.time:F1}";   // 0.74: für AutoTest
            for (int i = LaserMineTarget.Instances.Count - 1; i >= 0; i--)
                LaserMineTarget.Instances[i].AddTemp(b.transform);
        }
    }

    internal class LaserMineTarget : MonoBehaviour
    {
        internal static readonly List<LaserMineTarget> Instances = new List<LaserMineTarget>();
        private const float Radius = 0.53f;
        private static readonly Vector3 Offset = Vector3.up * 0.1f;
        private float aimTime;
        private bool fired;
        private Landmine mine;
        private Vector3 hitPoint;

        private void Awake() { mine = GetComponent<Landmine>(); Instances.Add(this); }
        private void OnDestroy() => Instances.Remove(this);

        internal void AddTemp(Transform origin)
        {
            if (fired || mine == null || mine.hasExploded) return;
            if (!Hits(origin.position, origin.forward, transform.position + Offset)) return;
            if (Physics.Linecast(origin.position, hitPoint, 1051400, QueryTriggerInteraction.Ignore)) return;
            aimTime += Time.deltaTime;
            if (aimTime > 1f) { fired = true; mine.TriggerMineOnLocalClientByExiting(); }
        }

        /// <summary>0.74 Test-Hook (Gerätetest): Strahl von origin genau auf die Mine. Gibt zurück, woran es scheitert;
        /// bei freiem Strahl wird die Mine wie im Spiel gezündet (fire = true).</summary>
        internal string TestAim(Vector3 origin, bool fire)
        {
            if (mine == null) return "keine Landmine";
            if (mine.hasExploded || fired) return "schon explodiert";
            var center = transform.position + Offset;
            var dir = (center - origin).normalized;
            if (!Hits(origin, dir, center)) return $"kein Treffer (Strahl waagerecht?) dir={dir}";
            if (Physics.Linecast(origin, hitPoint, out var hit, 1051400, QueryTriggerInteraction.Ignore)) return $"verdeckt durch {hit.collider.name} bei {hit.point}";
            if (fire) { fired = true; mine.TriggerMineOnLocalClientByExiting(); return "gezündet"; }
            return "frei";
        }

        internal static string TestNearest(Vector3 origin, bool fire)
        {
            LaserMineTarget best = null; float bd = float.MaxValue;
            foreach (var m in Instances) { if (m == null) continue; float d = Vector3.Distance(origin, m.transform.position); if (d < bd) { bd = d; best = m; } }
            return best == null ? "keine Mine" : $"Mine {bd:F1} m: " + best.TestAim(origin, fire);
        }

        // Strahl schneidet die waagerechte Scheibe über der Mine
        private bool Hits(Vector3 point, Vector3 dir, Vector3 center)
        {
            float d = Vector3.Dot(dir, Vector3.up);
            if (Mathf.Abs(d) < 1e-5f) return false;
            float t = Vector3.Dot(center - point, Vector3.up) / d;
            hitPoint = point + dir * t;
            return t > 0f && Vector3.Distance(center, hitPoint) <= Radius;
        }
    }
}
