// 0.55: Masken liefen in einer Testrunde durch die geschlossene Schiffstür.
// Im Spiel bewegen sich Masken per NavMesh; im Zustand "Schiff" (Zustand 2) laufen sie gezielt zu Plätzen im Schiff.
// Die Tür sperrt den Weg dabei offenbar nicht zuverlässig. Schutz: Ist die Schiffstür zu und würde eine Maske mit einem
// normalen Schritt (kein Teleporter-Sprung) in den Schiffsraum hinein oder aus ihm heraus gehen, wird sie zurückgesetzt
// und verliert das Interesse am Schiff. Läuft nur beim Besitzer der Maske (der bewegt sie), alle anderen bekommen die Position synchronisiert.

using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay.Ideas
{
    internal static class MaskedDoor
    {
        private static readonly Dictionary<int, (Vector3 pos, bool inside)> last = new Dictionary<int, (Vector3, bool)>();
        private static int blocked;

        internal static void Install()
        {
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(MaskedPlayerEnemy), "Update"), postfix: new HarmonyMethod(typeof(MaskedDoor), nameof(Guard)));
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(MaskedPlayerEnemy), "OnDestroy"), postfix: new HarmonyMethod(typeof(MaskedDoor), nameof(Gone)));
            LethalFlowPlugin.Log.LogInfo("Masken-Schiffstür: aktiv (geschlossene Schiffstür hält Masken auf).");
        }

        public static void Gone(MaskedPlayerEnemy __instance) { if (__instance != null) last.Remove(__instance.GetInstanceID()); }

        public static void Guard(MaskedPlayerEnemy __instance)
        {
            var m = __instance;
            var sor = StartOfRound.Instance;
            if (m == null || sor == null || sor.shipInnerRoomBounds == null || m.isEnemyDead) return;
            int id = m.GetInstanceID();
            var pos = m.transform.position;
            bool inside = sor.shipInnerRoomBounds.bounds.Contains(pos);
            if (!m.IsOwner) { last[id] = (pos, inside); return; }
            if (last.TryGetValue(id, out var l) && sor.hangarDoorsClosed && !sor.inShipPhase && sor.shipHasLanded && !sor.shipIsLeaving && l.inside != inside && Vector3.Distance(l.pos, pos) < 3f)
            {
                // normaler Schritt durch die geschlossene Tür → zurück
                if (m.agent != null && m.agent.enabled) m.agent.Warp(l.pos); else m.transform.position = l.pos;
                m.interestInShipCooldown = 0f;
                if (++blocked <= 5) LethalFlowPlugin.Log.LogInfo($"Masken-Schiffstür: Maske an der geschlossenen Tür aufgehalten ({(inside ? "rein" : "raus")}).");
                return;
            }
            last[id] = (pos, inside);
        }
    }
}
