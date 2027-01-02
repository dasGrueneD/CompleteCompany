// Tod-Modul: „Früher losfliegen“ erst ab 2 Toten, wenn mindestens 3 Spieler verbunden sind.
// Vanilla verlangt schon, dass ALLE Toten stimmen; mit 1–2 Spielern bleibt alles wie im Spiel.
// Der Host entscheidet (HostSync "leave.min2"): er zählt gesperrte Stimmen nicht. Clients mit LethalFlow zeigen den Grund an
// und schicken gar keine Stimme; Clients ohne Update sehen nur, dass nichts passiert.

using HarmonyLib;
using LethalFlow.Net;

namespace LethalFlow.Modules.Gameplay.Death
{
    internal static class EarlyLeave
    {
        internal static void Install()
        {
            HostSync.Register("leave.min2", () => 1f, 0f);
            var h = LethalFlowPlugin.H;
            var gate = new HarmonyMethod(typeof(EarlyLeave), nameof(Gate));
            h.Patch(AccessTools.Method(typeof(TimeOfDay), "VoteShipToLeaveEarly"), prefix: gate);
            h.Patch(AccessTools.Method(typeof(TimeOfDay), "SetShipLeaveEarlyServerRpc"), prefix: gate);
            // vor „Monstern zuschauen“: das hängt seine Tasten an denselben Text an
            h.Patch(AccessTools.Method(typeof(HUDManager), "Update"), postfix: new HarmonyMethod(typeof(EarlyLeave), nameof(Hud)) { priority = Priority.High });
        }

        private static bool Blocked()
        {
            var sor = StartOfRound.Instance;
            if (sor == null || !HostSync.GetBool("leave.min2")) return false;
            int players = sor.connectedPlayersAmount + 1;
            return players >= 3 && players - sor.livingPlayers < 2;
        }

        private static bool Gate() => !Blocked();

        private static void Hud(HUDManager __instance)
        {
            var me = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
            var sor = StartOfRound.Instance;
            var tod = TimeOfDay.Instance;
            if (me == null || !me.isPlayerDead || sor == null || tod == null || !Blocked()) return;
            if (sor.shipIsLeaving || sor.currentLevel == null || !sor.currentLevel.planetHasTime || tod.shipLeavingAlertCalled) return;
            __instance.holdButtonToEndGameEarlyText.text = L.T("Früher losfliegen: erst ab 2 Toten", "Leave early: needs 2 dead players");
            __instance.holdButtonToEndGameEarlyVotesText.text = "";
            __instance.holdButtonToEndGameEarlyHoldTime = 0f;
            __instance.holdButtonToEndGameEarlyMeter.gameObject.SetActive(false);
        }
    }
}
