// Gameplay-Modul: Taschenlampen werden mit leerer Batterie dunkler
// Ersetzt DimmingFlashlights 1.0.1 (blink9803). Gleiche Formel wie im Original:
// unter 60 % Ladung wird das Licht linear schwächer, mindestens 15 % Helligkeit.
// Vanilla setzt die Helligkeit jeden Frame neu (initialIntensity), daher ist das Multiplizieren danach sicher.
// Rein lokal, jeder Client rechnet es für die Lampen, die er sieht.

using HarmonyLib;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay
{
    internal static class DimmingFlashlights
    {
        private static float threshold, minimum;

        internal static void Install()
        {
            threshold = LethalFlowPlugin.Cfg.Bind("Taschenlampen", "Dimmen ab Ladung", 0.6f, "Ab welcher Batterieladung (0–1) die Lampe dunkler wird (Original: 0,6).").Value;
            minimum = LethalFlowPlugin.Cfg.Bind("Taschenlampen", "Mindesthelligkeit", 0.15f, "Wie hell die Lampe mit fast leerer Batterie noch ist (0–1, Original: 0,15).").Value;
            if (threshold <= 0f) threshold = 0.6f;
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(FlashlightItem), "Update"), postfix: new HarmonyMethod(typeof(DimmingFlashlights), nameof(Postfix)));
            LethalFlowPlugin.Log.LogInfo("Taschenlampen: Dimmen aktiv.");
        }

        public static void Postfix(FlashlightItem __instance)
        {
            var battery = __instance.insertedBattery;
            if (battery == null || __instance.flashlightBulb == null) return;
            float th = threshold, min = minimum;
            if (Skills.Skills.Active)   // 0.69: Sparbirne (AUS-6.1) 60 % → 30 %, Restlicht (AUS-6.2) 15 % → 35 % (gilt für den Träger der Lampe)
            {
                var who = __instance.playerHeldBy;
                th = (who != null ? Skills.Skills.Has("AUS-6.1", who) : false) ? 0.3f : 0.6f;
                min = (who != null ? Skills.Skills.Has("AUS-6.2", who) : false) ? 0.35f : 0.15f;
            }
            float f = Mathf.Max(Mathf.Clamp01(battery.charge / th), min);
            __instance.flashlightBulb.intensity *= f;
        }
    }
}
