// Skill-Tree Team: Teleporter-Gepäck (SCH-13). Beim normalen Teleporter bleibt das Teil in der Hand bei dir,
// alle anderen Teile fallen wie in Vanilla. Inverser Teleporter bleibt Vanilla.
// Netz: wie "Alles fallen lassen" als LethalFlow-Nachricht (Client -> Host -> alle), jeder PC lässt dieselben Teile fallen.

using GameNetcodeStuff;
using HarmonyLib;
using LethalFlow.Net;
using UnityEngine;

namespace LethalFlow.Modules.Skills
{
    internal static class TeleportKeep
    {
        private static bool inBeamUp;

        internal static void Install()
        {
            var h = LethalFlowPlugin.H;
            var mn = AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(ShipTeleporter), "beamUpPlayer"));
            h.Patch(mn, prefix: new HarmonyMethod(typeof(TeleportKeep), nameof(Enter)), finalizer: new HarmonyMethod(typeof(TeleportKeep), nameof(Leave)));
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), nameof(PlayerControllerB.DropAllHeldItemsAndSync)), prefix: new HarmonyMethod(typeof(TeleportKeep), nameof(DropPre)));
            Messages.OnHost("tp.keep", (sender, r) => { r.ReadValueSafe(out int id); Relay(id); Keep(Player(id)); });
            Messages.On("tp.keepc", r => { r.ReadValueSafe(out int id); var p = Player(id); if (p != null && p != Me) Keep(p); });
            SkillLogic.MarkDone("SCH-13");
        }

        private static PlayerControllerB Me => GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
        private static PlayerControllerB Player(int id)
        {
            var all = StartOfRound.Instance != null ? StartOfRound.Instance.allPlayerScripts : null;
            return all != null && id >= 0 && id < all.Length ? all[id] : null;
        }
        private static void Relay(int id) => Messages.SendToClients("tp.keepc", 8, w => w.WriteValueSafe(id));

        public static void Enter() => inBeamUp = true;

        /// <summary>AutoTest: Gepäck-Logik ohne Teleporter-Zielwahl prüfen (wie Vanillas Aufruf in beamUpPlayer).</summary>
        internal static string TestKeep()
        {
            var p = Me; if (p == null) return "kein Spieler";
            inBeamUp = true;
            try { p.DropAllHeldItemsAndSync(p.transform.position, p.localItemHolder.position, p.localItemHolder.eulerAngles, p.playerEye.transform.position, p.playerEye.transform.eulerAngles); }
            finally { inBeamUp = false; }
            var names = new System.Collections.Generic.List<string>();
            for (int i = 0; i < p.ItemSlots.Length; i++) if (p.ItemSlots[i] != null) names.Add(i + ":" + p.ItemSlots[i].itemProperties.itemName);
            return "Hand=" + (p.currentlyHeldObjectServer != null ? p.currentlyHeldObjectServer.itemProperties.itemName : "-") + " Plätze=" + string.Join(",", names);
        }
        public static System.Exception Leave(System.Exception __exception) { inBeamUp = false; return __exception; }

        public static bool DropPre(PlayerControllerB __instance)
        {
            if (!inBeamUp || !Skills.Active || !Skills.Has("SCH-13") || __instance != Me) return true;
            if (!__instance.isHoldingObject || __instance.currentlyHeldObjectServer == null) return true;
            LethalFlowPlugin.Log.LogInfo("Skill-Tree Teleporter-Gepäck: " + __instance.currentlyHeldObjectServer.itemProperties.itemName + " bleibt in der Hand.");
            Keep(__instance);
            if (HostSync.IsHost) Relay((int)__instance.playerClientId);
            else Messages.SendToHost("tp.keep", 8, w => w.WriteValueSafe((int)__instance.playerClientId));
            return false;
        }

        /// <summary>Alle Teile fallen lassen außer dem in der Hand (und dem Tab-Platz).</summary>
        internal static void Keep(PlayerControllerB p)
        {
            if (p == null || p.isPlayerDead) return;
            var held = p.currentlyHeldObjectServer;
            int slot = p.currentItemSlot;
            bool inSlot = held != null && slot >= 0 && slot < p.ItemSlots.Length && p.ItemSlots[slot] == held;
            if (!inSlot) { Gameplay.Feel.DropAll.Drop(p); return; }   // Tab-Teil in der Hand: bleibt ohnehin
            try
            {
                p.ItemSlots[slot] = null;
                p.currentlyHeldObjectServer = null; p.currentlyHeldObject = null; p.isHoldingObject = false;
                Gameplay.Feel.DropAll.Drop(p);
            }
            finally
            {
                p.ItemSlots[slot] = held;
                p.currentlyHeldObjectServer = held; p.isHoldingObject = true;
                if (p.IsOwner) p.currentlyHeldObject = held;
                p.twoHanded = held.itemProperties.twoHanded;
                p.carryWeight = Mathf.Clamp(p.carryWeight + Mathf.Clamp(held.itemProperties.weight - 1f, 0f, 10f), 1f, 10f);
                p.playerBodyAnimator.SetBool("cancelHolding", false);
                if (p.IsOwner)
                {
                    var hud = HUDManager.Instance;
                    if (hud != null && slot < hud.itemSlotIcons.Length) { hud.itemSlotIcons[slot].sprite = held.itemProperties.itemIcon; hud.itemSlotIcons[slot].enabled = true; }
                    if (hud != null) hud.holdingTwoHandedItem.enabled = held.itemProperties.twoHanded;
                    held.SetControlTipsForItem();
                }
            }
        }
    }
}
