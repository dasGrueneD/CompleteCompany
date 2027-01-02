// Gemeinsame Schiffsaktionen für Jarvis (Sprache) und das Terminal (0.20.0).
// Vorher steckte das in Modules/Jarvis/Ship.cs und World.cs. Jetzt eine Stelle, damit Terminal und Jarvis
// genau gleich handeln. Texte schreibt jeder Aufrufer selbst (Jarvis spricht Deutsch, das Terminal zeigt Text).

using System.Collections;
using System.Linq;
using GameNetcodeStuff;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalFlow.Common
{
    internal static class ShipActions
    {
        private static Terminal terminal;
        internal static Terminal Term => terminal != null ? terminal : (terminal = Object.FindObjectOfType<Terminal>());

        // ---------- Licht ----------
        internal static ShipLights Lights => StartOfRound.Instance != null ? StartOfRound.Instance.shipRoomLights : null;

        internal static void SetLights(bool on)
        {
            var l = Lights;
            if (l != null && l.areLightsOn != on) l.SetShipLightsServerRpc(on);
        }

        // ---------- Tür ----------
        internal enum DoorResult { Ok, NotLanded, Already, NoButton }

        internal static DoorResult Door(bool close, PlayerControllerB actor)
        {
            var sor = StartOfRound.Instance;
            if (sor == null || !sor.shipDoorsEnabled) return DoorResult.NotLanded;
            if (close == sor.hangarDoorsClosed) return DoorResult.Already;
            var go = GameObject.Find(sor.hangarDoorsClosed ? "StartButton" : "StopButton");
            var trig = go != null ? go.GetComponentInChildren<InteractTrigger>() : null;
            if (trig == null || trig.onInteract == null) return DoorResult.NoButton;
            Modules.Stats.StatTracker.DoorPressed();
            trig.onInteract.Invoke(actor);
            return DoorResult.Ok;
        }

        // ---------- Teleporter ----------
        internal static ShipTeleporter Teleporter(bool inverse) =>
            Object.FindObjectsOfType<ShipTeleporter>().FirstOrDefault(t => t != null && t.isInverseTeleporter == inverse);

        internal static bool Charging(ShipTeleporter tp) => tp != null && tp.buttonTrigger != null && !tp.buttonTrigger.interactable;

        // radarIdx < 0: wen der Monitor gerade zeigt
        internal static void PressTeleport(MonoBehaviour runner, ShipTeleporter tp, int radarIdx = -1) =>
            runner.StartCoroutine(TeleportRoutine(tp, radarIdx));

        private static IEnumerator TeleportRoutine(ShipTeleporter tp, int radarIdx)
        {
            var map = StartOfRound.Instance.mapScreen;
            int before = map.targetTransformIndex;
            if (radarIdx >= 0 && radarIdx != before)
            {
                map.SwitchRadarTargetAndSync(radarIdx);
                yield return new WaitForSeconds(0.25f);
            }
            tp.PressTeleportButtonOnLocalClient();
            if (radarIdx >= 0 && radarIdx != before)
            {
                yield return new WaitForSeconds(0.25f);
                map.SwitchRadarTargetAndSync(before);
            }
        }

        internal static bool InverseAllowed => StartOfRound.Instance != null && StartOfRound.Instance.shipHasLanded && !StartOfRound.Instance.inShipPhase;

        // ---------- Hebel ----------
        internal enum LeverResult { Ok, Missing, Travelling, Leaving, HostFirst }

        internal static LeverResult CanPullLever()
        {
            var sor = StartOfRound.Instance;
            if (sor == null || Object.FindObjectOfType<StartMatchLever>() == null) return LeverResult.Missing;
            if (sor.travellingToNewLevel) return LeverResult.Travelling;
            if (sor.shipIsLeaving) return LeverResult.Leaving;
            bool started = GameNetworkManager.Instance != null && GameNetworkManager.Instance.gameHasStarted;
            var nm = Unity.Netcode.NetworkManager.Singleton;
            if (!started && (nm == null || !nm.IsHost)) return LeverResult.HostFirst;
            return LeverResult.Ok;
        }

        internal static void PullLever(MonoBehaviour runner)
        {
            var lever = Object.FindObjectOfType<StartMatchLever>();
            if (lever != null) runner.StartCoroutine(LeverRoutine(lever));
        }

        private static IEnumerator LeverRoutine(StartMatchLever lever)
        {
            yield return new WaitForSeconds(0.3f);
            lever.LeverAnimation();
            yield return new WaitForSeconds(0.3f);
            lever.PullLever();
        }

        // ---------- Anzug ----------
        // Gibt den Namen des neuen Anzugs zurück ("" wenn unbekannt) oder null, wenn es keinen anderen gibt.
        internal static string RandomSuit(PlayerControllerB me)
        {
            var suits = Object.FindObjectsOfType<UnlockableSuit>().Where(s => s != null && s.syncedSuitID.Value >= 0 && s.syncedSuitID.Value != me.currentSuitID).ToList();
            if (suits.Count == 0) return null;
            var s = suits[Random.Range(0, suits.Count)];
            s.SwitchSuitToThis(me);
            try { return StartOfRound.Instance.unlockablesList.unlockables[s.syncedSuitID.Value].unlockableName ?? ""; } catch { return ""; }
        }

        // ---------- Beute ----------
        internal static int ShipScrap()
        {
            int sum = 0;
            foreach (var g in Object.FindObjectsOfType<GrabbableObject>())
                if (g != null && g.isInShipRoom && g.itemProperties != null && g.itemProperties.isScrap) sum += g.scrapValue;
            return sum;
        }

        // ---------- Route ----------
        internal static int RouteCost(SelectableLevel l, out bool found)
        {
            found = false;
            int cost = 0;
            bool bought = Modules.Gameplay.Info.MoonVisits.Active && Modules.Gameplay.Info.MoonVisits.Bought(l.levelID);
            foreach (var n in Resources.FindObjectsOfTypeAll<TerminalNode>())
            {
                if (n == null || n.buyRerouteToMoon != l.levelID) continue;
                found = true;
                cost = Mathf.Max(cost, n.itemCost);
            }
            return bought ? 0 : cost;
        }

        internal enum RouteResult { Ok, NoTerminal, NotInOrbit, Travelling, Challenge, NoMoney }

        internal static RouteResult CanRoute()
        {
            var sor = StartOfRound.Instance;
            if (sor == null || Term == null) return RouteResult.NoTerminal;
            if (!sor.inShipPhase) return RouteResult.NotInOrbit;
            if (sor.travellingToNewLevel) return RouteResult.Travelling;
            if (sor.isChallengeFile) return RouteResult.Challenge;
            return RouteResult.Ok;
        }

        // Zieht die Kosten ab und fliegt los (wie der Vanilla-Terminal-Befehl "route").
        internal static RouteResult Route(SelectableLevel level, int cost)
        {
            var r = CanRoute();
            if (r != RouteResult.Ok) return r;
            var t = Term;
            if (cost > t.groupCredits) return RouteResult.NoMoney;
            t.groupCredits = Mathf.Clamp(t.groupCredits - cost, 0, 10000000);
            Modules.Stats.StatTracker.Spent(cost);
            t.useCreditsCooldown = true;
            Modules.Gameplay.Info.MoonVisits.RoutePrice = cost;
            try { StartOfRound.Instance.ChangeLevelServerRpc(level.levelID, t.groupCredits); }
            finally { Modules.Gameplay.Info.MoonVisits.RoutePrice = null; }
            LethalFlowPlugin.Log.LogInfo($"Kurs auf {level.PlanetName} (Level {level.levelID}, {cost} Credits).");
            return RouteResult.Ok;
        }
    }
}
