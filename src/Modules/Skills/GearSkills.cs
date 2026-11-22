// Skill-Tree, Ast Ausrüstung (eigener Code, 0.69). Die meisten Wirkungen stecken in den Modulen:
// Plätze 5-7 + Flinke Finger + Ladeanzeige + Blitz-Warnung: Feel/InventoryPlus.cs; Akkus: LateGame/Batteries.cs;
// Sparbirne/Restlicht: DimmingFlashlights.cs; Handgriffe: Feel/DropAll.cs + Info/HoldScan.cs; Beutezettel: Info/ScanList.cs;
// Leuchtspuren: Feel/GlowTrails.cs (+ Jarvis); Graffiti: Feel/SprayPaint.cs; Fernzünder: Ideas/LaserMines.cs.
// Gürtel (AUS-0, 0.77.3): ohne Skill ist der Tab-Platz gesperrt. Werkzeug landet beim Aufheben in normalen Plätzen,
// TAB wechselt nicht hinein (nur heraus, falls dort noch etwas liegt). Klassik-Modus: Platz wie in Vanilla.
// Hier: Weitblick-Scanner (AUS-8.2) = Scan-Reichweite für Beute +50 % (St.2 +100 %), nur für den eigenen Scan.

using System.Collections.Generic;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;

namespace LethalFlow.Modules.Skills
{
    internal static class GearSkills
    {
        private static readonly Dictionary<ScanNodeProperties, int> baseRange = new Dictionary<ScanNodeProperties, int>();
        private static float nextScan;
        private static float lastMult = 1f;

        internal static void Install()
        {
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(HUDManager), "PingScan_performed"), prefix: new HarmonyMethod(typeof(GearSkills), nameof(BeforeScan)));
            // Gürtel: nach InventoryPlus (Priority.Low), damit die Platz-Grenze der Skills schon gilt
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(PlayerControllerB), "FirstEmptyItemSlot"), postfix: new HarmonyMethod(typeof(GearSkills), nameof(NoBeltSlot)) { priority = Priority.Low });
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(PlayerControllerB), "UseUtilitySlot_performed"), prefix: new HarmonyMethod(typeof(GearSkills), nameof(NoBeltKey)));
            foreach (var id in new[] { "AUS-00", "AUS-1.1", "AUS-1.2", "AUS-1.3", "AUS-2", "AUS-4.1", "AUS-4.2", "AUS-4.3", "AUS-5.1", "AUS-5.2",
                "AUS-6.1", "AUS-6.2", "AUS-7.1", "AUS-7.2", "AUS-8.1", "AUS-8.2", "AUS-9.1", "AUS-9.2", "AUS-9.3", "AUS-10.1", "AUS-11.1", "AUS-11.2" })
                SkillLogic.MarkDone(id);
            // Jarvis-Module (Sperren in Jarvis/Commands.cs, Ship.cs, Support.cs, World.cs, Extras.cs)
            foreach (var id in new[] { "JAR-2", "JAR-3", "JAR-4", "JAR-5", "JAR-6", "JAR-7", "JAR-10", "JAR-12", "JAR-13", "JAR-14", "JAR-15" })
                SkillLogic.MarkDone(id);
        }

        /// <summary>Tab-Platz gesperrt? (Skill-Tree an, Gürtel AUS-0 nicht gekauft)</summary>
        internal static bool BeltLocked(PlayerControllerB p) => p != null && Skills.Active && !Skills.Has("AUS-0", p);

        public static void NoBeltSlot(PlayerControllerB __instance, ref int __result)
        {
            try
            {
                if (__result != 50 || !BeltLocked(__instance)) return;
                var slots = __instance.ItemSlots;
                int a = Mathf.Min(Gameplay.Feel.InventoryPlus.Allowed(__instance), slots.Length);
                int cur = __instance.currentItemSlot;
                __result = -1;
                if (cur >= 0 && cur < a && slots[cur] == null) { __result = cur; return; }
                for (int i = 0; i < a; i++) if (slots[i] == null) { __result = i; return; }
            }
            catch { }
        }

        public static bool NoBeltKey(PlayerControllerB __instance)
        {
            try { return !(BeltLocked(__instance) && __instance.currentItemSlot != 50); }
            catch { return true; }
        }

        public static void BeforeScan()
        {
            try
            {
                float mult = Skills.Active ? Skills.Value("AUS-8.2", 1f, 1.5f, 2f) : 1f;
                if (Time.time < nextScan && Mathf.Approximately(mult, lastMult)) return;
                nextScan = Time.time + 3f; lastMult = mult;
                foreach (var n in Object.FindObjectsOfType<ScanNodeProperties>())
                {
                    if (n == null || n.nodeType != 2) continue;
                    if (!baseRange.TryGetValue(n, out int b)) { b = n.maxRange; baseRange[n] = b; }
                    n.maxRange = Mathf.RoundToInt(b * mult);
                }
                if (baseRange.Count > 2000) { var dead = new List<ScanNodeProperties>(); foreach (var k in baseRange.Keys) if (k == null) dead.Add(k); foreach (var k in dead) baseRange.Remove(k); }
            }
            catch { }
        }
    }
}
