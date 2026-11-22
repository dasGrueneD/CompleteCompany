// Gameplay-Modul: Fairere Riesen (0.27, ersetzt FairGiants 1.1.2 von LegoMaster3650).
// 1. Sicht: Bei Nebel und auf Schnee-Monden (Dine, Rend, Titan) sehen Riesen nur ein Drittel so weit (70 m → 23 m).
// 2. Anti-Camping: Verliert ein Riese einen Spieler nahe am Schiff, läuft er wirklich weg (zufälliger Punkt
//    mindestens 102 m vom Schiff) statt ums Schiff zu kreisen.
// Eigener Code für v81: Die Transpiler des Originals passen nicht mehr. Der "Aggro"-Teil fehlt bewusst,
// v81 lässt die Entdeckung inzwischen selbst abklingen. Werte des HOSTS (der Host steuert die Riesen).

using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;
using LethalFlow.Net;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay.LateGame
{
    internal static class FairGiants
    {
        private const string Sec = "Riesen";
        private static BepInEx.Configuration.ConfigEntry<string> snowy;

        private static void Reg(string key, float def, float neutral, string desc)
        {
            var e = LethalFlowPlugin.Cfg.Bind(Sec, key, def, "[Host] " + desc);
            HostSync.Register("riesen." + key, () => e.Value, neutral);
        }
        private static float V(string key) => HostSync.Get("riesen." + key);

        internal static void Install()
        {
            Reg("Sicht bei Nebel kürzer", 1f, 1f, "1 = Riesen sehen bei Nebel weniger weit.");
            Reg("Sicht auf Schnee kürzer", 1f, 1f, "1 = Riesen sehen auf Schnee-Monden weniger weit.");
            Reg("Sicht teilen durch", 3f, 3f, "Sichtweite (70 m) wird durch diese Zahl geteilt (1–10).");
            Reg("Weg vom Schiff", 1f, 1f, "1 = Riesen laufen nach einer verlorenen Jagd am Schiff wirklich weg statt zu campen.");
            snowy = LethalFlowPlugin.Cfg.Bind(Sec, "Schnee-Monde", "Dine,Rend,Titan", "[Host] Monde, die für Riesen als verschneit gelten (Komma-getrennt). Gilt beim Host.");

            var tr = new HarmonyMethod(typeof(FairGiants), nameof(SightTranspiler));
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(ForestGiantAI), "LookForPlayers"), transpiler: tr);
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(ForestGiantAI), "GiantSeePlayerEffect"), transpiler: tr);
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(ForestGiantAI), "DoAIInterval"), prefix: new HarmonyMethod(typeof(FairGiants), nameof(LeaveShip)));
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(ForestGiantAI), "FinishedCurrentSearchRoutine"), prefix: new HarmonyMethod(typeof(FairGiants), nameof(FinishedSearch)));
            LethalFlowPlugin.Log.LogInfo("Riesen: aktiv.");
        }

        // Die Sichtweite 70 steht als ldc.i4.s 70 direkt vor dem Sicht-Aufruf: danach ClampRange einfügen.
        public static IEnumerable<CodeInstruction> SightTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            var list = instructions.ToList();
            int patched = 0;
            for (int i = 0; i < list.Count; i++)
            {
                var c = list[i];
                if (c.opcode != OpCodes.Call && c.opcode != OpCodes.Callvirt) continue;
                var m = c.operand as System.Reflection.MethodInfo;
                if (m == null || (m.Name != "GetAllPlayersInLineOfSightNonAlloc" && m.Name != "CheckLineOfSightForPosition" && m.Name != "GetAllPlayersInLineOfSight")) continue;
                for (int j = i - 1; j >= 0 && j >= i - 12; j--)
                {
                    var l = list[j];
                    bool is70 = (l.opcode == OpCodes.Ldc_I4_S && System.Convert.ToInt32(l.operand) == 70) || (l.opcode == OpCodes.Ldc_I4 && System.Convert.ToInt32(l.operand) == 70);
                    if (!is70) continue;
                    list.Insert(j + 1, new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(FairGiants), nameof(ClampRange))));
                    patched++; i++;
                    break;
                }
            }
            if (patched == 0) LethalFlowPlugin.Log.LogWarning("Riesen: Sichtweite nicht gefunden (Spiel-Update?), Sicht bleibt Vanilla.");
            return list;
        }

        public static int ClampRange(int range)
        {
            try
            {
                var tod = TimeOfDay.Instance;
                if (tod == null || tod.currentLevel == null) return range;
                bool fog = HostSync.GetBool("riesen.Sicht bei Nebel kürzer") && tod.currentLevelWeather == LevelWeatherType.Foggy;
                bool snow = HostSync.GetBool("riesen.Sicht auf Schnee kürzer") && IsSnowy(tod.currentLevel.PlanetName);
                if (!fog && !snow) return range;
                int div = Mathf.Clamp(Mathf.RoundToInt(V("Sicht teilen durch")), 1, 10);
                return Mathf.Max(1, range / div);
            }
            catch { return range; }
        }

        private static bool IsSnowy(string planet)
        {
            if (string.IsNullOrEmpty(planet) || snowy == null) return false;
            foreach (var s in snowy.Value.Split(','))
            {
                var n = s.Trim();
                if (n.Length > 0 && planet.IndexOf(n, System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }

        // Vanilla (Zustand 0, nach verlorener Jagd < 30 m vom Schiff): Ziel = entferntester Knoten vom Schiff, aber die
        // Suche bleibt eng und der Riese pendelt zurück. Hier: Suche frisch, eng um einen zufälligen fernen Punkt starten.
        public static void LeaveShip(ForestGiantAI __instance)
        {
            try
            {
                var ai = __instance;
                if (!ai.IsOwner || ai.isEnemyDead || !HostSync.GetBool("riesen.Weg vom Schiff")) return;
                if (ai.currentBehaviourStateIndex != 0 || ai.investigating || ai.previousBehaviourStateIndex != 1) return;
                if (ai.roamPlanet == null) ai.roamPlanet = new AISearchRoutine();
                if (ai.roamPlanet.inProgress) return;
                var sor = StartOfRound.Instance;
                if (sor == null || sor.livingPlayers == 0) return;
                Vector3 ship = sor.elevatorTransform.position;
                if (Vector3.Distance(ai.transform.position, ship) >= 30f) return;

                var farT = ai.ChooseFarthestNodeFromPosition(ship);
                Vector3 far = farT != null ? farT.position : ai.transform.position;
                ai.StopSearch(ai.roamPlanet, true);
                ai.roamPlanet.searchWidth = 35f;
                ai.StartSearch(FarNodeFromShip(ai, ship, far), ai.roamPlanet);
            }
            catch (System.Exception e) { LethalFlowPlugin.Log.LogDebug("Riesen: " + e.Message); }
        }

        private static Vector3 FarNodeFromShip(ForestGiantAI ai, Vector3 ship, Vector3 fallback)
        {
            if (ai.allAINodes == null || ai.allAINodes.Length == 0) return fallback;
            var rnd = new System.Random(Mathf.CeilToInt(ai.transform.position.x / 5f) * 5 + Mathf.CeilToInt(ai.transform.position.z / 5f) * 5 + (StartOfRound.Instance != null ? StartOfRound.Instance.randomMapSeed : 0));
            var nodes = ai.allAINodes.Where(n => n != null)
                .Select(n => (node: n, dist: Vector3.Distance(ship, n.transform.position)))
                .Where(x => x.dist >= 102f)
                .OrderByDescending(x => x.dist + rnd.Next(-12, 12))
                .ToList();
            if (nodes.Count == 0) return fallback;
            // Zufällig einen der fernen Knoten nehmen, den der Riese erreichen kann, ohne durch Spieler-Sicht zu laufen
            int start = rnd.Next(0, Mathf.Max(1, nodes.Count / 2));
            for (int k = 0; k < nodes.Count; k++)
            {
                var n = nodes[(start + k) % nodes.Count];
                if (!ai.PathIsIntersectedByLineOfSight(n.node.transform.position, false, false, false))
                {
                    ai.mostOptimalDistance = n.dist;
                    return n.node.transform.position;
                }
                if (k > 20) break;
            }
            return fallback;
        }

        public static void FinishedSearch(ForestGiantAI __instance)
        {
            if (!HostSync.GetBool("riesen.Weg vom Schiff")) return;
            if (__instance.roamPlanet != null && __instance.roamPlanet.searchWidth < 200f) __instance.roamPlanet.searchWidth = 200f;
        }
    }
}
