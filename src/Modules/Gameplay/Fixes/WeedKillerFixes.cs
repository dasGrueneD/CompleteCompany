// Fix-Modul: Unkrautvernichter (0.28, ersetzt WeedKillerFixes 1.2.0 von ButteryStancakes, Code weitgehend übernommen).
// - Cruiser-Auftanken/Reparieren mit dem Spray hat wieder die richtige Abklingzeit (vorher ging das meiste verloren).
// - Kein schwerer Lag mehr beim Sprühen, wenn keine Cadaver-Pflanzen existieren (auch im Orbit).
// - Kleinere Hänger beim ersten Sprühen weg (Skripte werden zwischengespeichert statt jedes Mal gesucht).

using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay.Fixes
{
    internal static class WeedKillerFixes
    {
        private static MoldSpreadManager mold;
        public static VehicleController vehicle;
        public static CadaverGrowthAI cadaver;

        public static MoldSpreadManager Mold => mold != null ? mold : (mold = Object.FindAnyObjectByType<MoldSpreadManager>());

        internal static void Install()
        {
            var h = LethalFlowPlugin.H;
            h.Patch(AccessTools.Method(typeof(SprayPaintItem), "TrySprayingWeedKillerBottle"), transpiler: new HarmonyMethod(typeof(WeedKillerFixes), nameof(TransBottle)));
            var moldT = new HarmonyMethod(typeof(WeedKillerFixes), nameof(TransMold));
            h.Patch(AccessTools.Method(typeof(SprayPaintItem), "Start"), transpiler: moldT);
            h.Patch(AccessTools.Method(typeof(SprayPaintItem), "CheckForWeedsInSprayPath"), transpiler: moldT);
            var cadT = new HarmonyMethod(typeof(WeedKillerFixes), nameof(TransCadaver));
            foreach (var m in new[] { "LateUpdate", "TrySprayingWeedKillerOnLocalPlayer", "CheckForCadaverPlantsInSprayPath", "KillCadaverPlantRpc" })
            {
                var mi = AccessTools.Method(typeof(SprayPaintItem), m);
                if (mi != null) h.Patch(mi, transpiler: cadT);
            }
            h.Patch(AccessTools.Method(typeof(VehicleController), "Awake"), postfix: new HarmonyMethod(typeof(WeedKillerFixes), nameof(VehicleAwake)));
            h.Patch(AccessTools.Method(typeof(CadaverGrowthAI), "Start"), postfix: new HarmonyMethod(typeof(WeedKillerFixes), nameof(CadaverStart)));
            LethalFlowPlugin.Log.LogInfo("Unkrautvernichter-Fixes: aktiv.");
        }

        public static IEnumerable<CodeInstruction> TransBottle(IEnumerable<CodeInstruction> instructions)
        {
            var list = instructions.ToList();
            var deltaTime = AccessTools.DeclaredPropertyGetter(typeof(Time), "deltaTime");
            for (int i = 2; i < list.Count - 3; i++)
            {
                if (list[i].opcode != OpCodes.Call) continue;
                if (Equals(list[i].operand, deltaTime))
                {
                    list[i].opcode = OpCodes.Ldfld;
                    list[i].operand = AccessTools.Field(typeof(SprayPaintItem), "sprayIntervalSpeed");
                    list.Insert(i, new CodeInstruction(OpCodes.Ldarg_0));
                    continue;
                }
                var s = list[i].operand?.ToString() ?? "";
                if (s.Contains("FindObjectOfType") && s.Contains("VehicleController"))
                {
                    list[i].opcode = OpCodes.Ldsfld;
                    list[i].operand = AccessTools.Field(typeof(WeedKillerFixes), nameof(vehicle));
                }
            }
            return list;
        }

        public static IEnumerable<CodeInstruction> TransMold(IEnumerable<CodeInstruction> instructions)
        {
            var list = instructions.ToList();
            foreach (var c in list)
            {
                if (c.opcode != OpCodes.Call) continue;
                var s = c.operand?.ToString() ?? "";
                if (s.Contains("FindObjectOfType") && s.Contains("MoldSpreadManager"))
                    c.operand = AccessTools.DeclaredPropertyGetter(typeof(WeedKillerFixes), nameof(Mold));
            }
            return list;
        }

        public static IEnumerable<CodeInstruction> TransCadaver(IEnumerable<CodeInstruction> instructions)
        {
            var list = instructions.ToList();
            foreach (var c in list)
            {
                if (c.opcode != OpCodes.Call) continue;
                var s = c.operand?.ToString() ?? "";
                if (s.Contains("FindObjectOfType") && s.Contains("CadaverGrowthAI"))
                {
                    c.opcode = OpCodes.Ldsfld;
                    c.operand = AccessTools.Field(typeof(WeedKillerFixes), nameof(cadaver));
                }
            }
            return list;
        }

        public static void VehicleAwake(VehicleController __instance) { if (vehicle == null) vehicle = __instance; }
        public static void CadaverStart(CadaverGrowthAI __instance) { if (cadaver == null) cadaver = __instance; }
    }
}
