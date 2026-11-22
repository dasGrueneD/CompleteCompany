// Info-Modul: Scan halten (0.29, ersetzt HoldScanButton 1.1.1 von FutureSavior).
// Solange die Scan-Taste gedrückt bleibt, scannt das Spiel immer wieder (so oft, wie Vanilla es erlaubt). Rein lokal.

using System;
using HarmonyLib;
using UnityEngine.InputSystem;

namespace LethalFlow.Modules.Gameplay.Info
{
    internal static class HoldScan
    {
        private static InputAction.CallbackContext lastContext;
        private static InputAction action;
        private static Action<HUDManager, InputAction.CallbackContext> ping;

        internal static void Install()
        {
            var m = AccessTools.Method(typeof(HUDManager), "PingScan_performed");
            ping = AccessTools.MethodDelegate<Action<HUDManager, InputAction.CallbackContext>>(m);
            var h = LethalFlowPlugin.H;
            h.Patch(m, prefix: new HarmonyMethod(typeof(HoldScan), nameof(Remember)));
            h.Patch(AccessTools.Method(typeof(HUDManager), "Update"), postfix: new HarmonyMethod(typeof(HoldScan), nameof(Tick)));
            LethalFlowPlugin.Log.LogInfo("Scan halten: aktiv.");
        }

        private static void Remember(InputAction.CallbackContext context) => lastContext = context;

        private static void Tick(HUDManager __instance)
        {
            if (action == null)
            {
                var s = IngamePlayerSettings.Instance;
                if (s == null || s.playerInput == null || s.playerInput.actions == null) return;
                action = s.playerInput.actions.FindAction("PingScan", false);
                if (action == null) return;
            }
            if (Skills.Skills.Active && Skills.Skills.Level("AUS-00") < 2) return;   // 0.69: Handgriffe Stufe 2
            if (action.IsPressed()) ping(__instance, lastContext);
        }
    }
}
