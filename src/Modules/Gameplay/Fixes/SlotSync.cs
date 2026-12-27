// Platz-Abgleich: hält die Inventar-Plätze der Mitspieler auf allen PCs gleich.
//
// Vanilla schickt beim Aufheben nur das Teil, nicht den Platz. Jeder PC rechnet selbst aus, in welchen Platz es kommt.
// Steht der gewählte Platz eines Mitspielers einmal falsch, landet jedes weitere Teil im falschen Platz. Folgen im Host-Log
// vom 27.12.: der Host warf falsche Teile ab, ließ "Alles ablegen" falsche Teile behalten und lehnte dann jedes Aufheben ab
// ("another player was already grabbing the same object"), obwohl das Teil beim Spieler sichtbar am Boden lag.
//
//  - Platzwechsel mit dem Mausrad schickt den Ziel-Platz statt "einen weiter". Ein falscher Stand heilt so beim nächsten Wechsel.
//  - Will ein Spieler ein Teil aufheben, das er laut Host schon selbst trägt, stimmt der Host-Stand nicht: Host räumt auf und erlaubt es.
//  - Vor jedem Aufheben wird das Teil aus alten Plätzen der Mitspieler gestrichen.
//  - Sind laut diesem PC alle Plätze eines Mitspielers voll, obwohl er etwas aufhebt, gibt es einen Ausweichplatz statt eines Fehlers.

using GameNetcodeStuff;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay.Fixes
{
    internal static class SlotSync
    {
        private const int Belt = 50;

        internal static void Install()
        {
            var t = typeof(SlotSync);
            var h = LethalFlowPlugin.H;
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), "SwitchItemSlotsServerRpc"), prefix: new HarmonyMethod(t, nameof(SendTarget)));
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), "GrabObjectServerRpc"), prefix: new HarmonyMethod(t, nameof(BeforeGrabCheck)));
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), "GrabObjectClientRpc"), prefix: new HarmonyMethod(t, nameof(BeforeGrab)));
            // nach InventoryPlus und Gürtel-Sperre
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), "FirstEmptyItemSlot"), postfix: new HarmonyMethod(t, nameof(NeverFull)) { priority = Priority.Last });
            LethalFlowPlugin.Log.LogInfo("Platz-Abgleich: aktiv.");
        }

        /// <summary>Alle Aufrufer haben lokal schon gewechselt, currentItemSlot ist also das Ziel.</summary>
        public static bool SendTarget(PlayerControllerB __instance)
        {
            if (__instance.__rpc_exec_stage == NetworkBehaviour.__RpcExecStage.Execute || !__instance.IsOwner) return true;
            __instance.SwitchToSlotServerRpc(__instance.currentItemSlot);
            return false;
        }

        public static void BeforeGrabCheck(PlayerControllerB __instance, NetworkObjectReference grabbedObject)
        {
            if (__instance.__rpc_exec_stage != NetworkBehaviour.__RpcExecStage.Execute || !__instance.IsServer) return;
            if (!grabbedObject.TryGet(out var no)) return;
            var g = no.GetComponentInChildren<GrabbableObject>();
            if (g == null || !g.heldByPlayerOnServer) return;

            PlayerControllerB holder = null;
            int slot = -1;
            foreach (var p in StartOfRound.Instance.allPlayerScripts)
                if (p != null && (slot = SlotOf(p, g)) >= 0) { holder = p; break; }

            // Der Spieler fragt nur an, wenn das Teil bei ihm frei liegt. Trägt er es laut Host selbst, ist der Host-Stand alt.
            bool stale = holder == __instance || (holder == null && no.OwnerClientId == __instance.actualClientId && !InBag(g));
            string where = holder != null ? $"laut Host bei Spieler {holder.playerClientId}, Platz {slot}" : "laut Host in keinem Platz";
            LethalFlowPlugin.Log.LogWarning($"Platz-Abgleich: Spieler {__instance.playerClientId} hebt {g.name} ({no.NetworkObjectId}) auf, {where} → {(stale ? "alter Stand, freigegeben" : "abgelehnt")}.");
            if (!stale) return;
            if (holder != null)
            {
                Forget(holder, g);
                holder.carryWeight = Mathf.Clamp(holder.carryWeight - (g.itemProperties.weight - 1f), 1f, 10f);
            }
            g.heldByPlayerOnServer = false;
        }

        public static void BeforeGrab(PlayerControllerB __instance, bool grabValidated, NetworkObjectReference grabbedObject)
        {
            if (__instance.__rpc_exec_stage != NetworkBehaviour.__RpcExecStage.Execute || !grabValidated) return;
            if (!grabbedObject.TryGet(out var no)) return;
            var g = no.GetComponentInChildren<GrabbableObject>();
            if (g == null) return;
            foreach (var p in StartOfRound.Instance.allPlayerScripts)
                if (p != null && !p.IsLocalPlayerHere()) Forget(p, g);
        }

        public static void NeverFull(PlayerControllerB __instance, GrabbableObject attemptingGrab, ref int __result)
        {
            if (__result != -1 || attemptingGrab == null || __instance.IsLocalPlayerHere()) return;
            var slots = __instance.ItemSlots;
            int use = System.Array.FindIndex(slots, x => x == null);
            if (use < 0)
            {
                use = __instance.currentItemSlot >= 0 && __instance.currentItemSlot < slots.Length ? __instance.currentItemSlot : 0;
                slots[use] = null;
            }
            LethalFlowPlugin.Log.LogWarning($"Platz-Abgleich: Spieler {__instance.playerClientId} hebt {attemptingGrab.name} auf, hier sind aber alle Plätze voll → Ausweichplatz {use}.");
            __result = use;
        }

        // Nicht IsOwner: unbesetzte Spieler gehören dem Host
        private static bool IsLocalPlayerHere(this PlayerControllerB p) => GameNetworkManager.Instance != null && p == GameNetworkManager.Instance.localPlayerController;

        private static int SlotOf(PlayerControllerB p, GrabbableObject g)
        {
            if (p.ItemOnlySlot == g) return Belt;
            int i = System.Array.IndexOf(p.ItemSlots, g);
            if (i >= 0) return i;
            return p.currentlyHeldObjectServer == g ? p.currentItemSlot : -1;
        }

        private static void Forget(PlayerControllerB p, GrabbableObject g)
        {
            for (int i = 0; i < p.ItemSlots.Length; i++) if (p.ItemSlots[i] == g) p.ItemSlots[i] = null;
            if (p.ItemOnlySlot == g) p.ItemOnlySlot = null;
            if (p.currentlyHeldObjectServer == g) { p.currentlyHeldObjectServer = null; p.isHoldingObject = false; }
        }

        private static bool InBag(GrabbableObject g)
        {
            foreach (var bag in Object.FindObjectsByType<BeltBagItem>(FindObjectsSortMode.None))
                if (bag.objectsInBag != null && bag.objectsInBag.Contains(g)) return true;
            return false;
        }
    }
}
