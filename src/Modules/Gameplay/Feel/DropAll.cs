// Gameplay-Modul: Alles fallen lassen (0.61 11.11.)
// Taste (Standard Q) legt alle Teile aus den Inventar-Plätzen ab, der Tab-Platz (Vanilla-Utility-Slot) bleibt.
// Hält man ein Teil, das Q selbst benutzt (Revolver, Schrotflinte, ...), muss Q kurz gehalten werden,
// damit ein normaler Q-Druck weiter beim Teil ankommt.
// Netz: wie Vanillas DropAllHeldItemsAndSyncNonexact, nur als LethalFlow-Nachricht (Client → Host → alle),
// damit jeder PC den Tab-Platz beim Ablegen auslässt.

using GameNetcodeStuff;
using HarmonyLib;
using LethalFlow.Net;
using UnityEngine;
using UnityEngine.InputSystem;
using BepInEx.Configuration;

namespace LethalFlow.Modules.Gameplay.Feel
{
    internal static class DropAll
    {
        private const string S = "Alles fallen lassen";
        private static Menu.FlowKey key;
        private static ConfigEntry<float> holdTime;
        private static InputAction action;
        private static float pressedAt = -1f;
        private static bool fired, blockedLogged;

        private static PlayerControllerB Me => GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;

        internal static void Install()
        {
            var c = LethalFlowPlugin.Cfg;
            // 0.68: Taste im Reiter „Tasten“ (alter Wert aus [Alles fallen lassen] Taste wird einmal übernommen)
            var old = Menu.FlowKeys.Adopt(c.Bind(S, "Taste", "<Keyboard>/q", "alt, steht jetzt unter [Tasten]"));
            key = Menu.FlowKeys.Register("alles-ablegen", "Alles fallen lassen", "Legt alle Teile ab, der Tab-Platz bleibt.", "Spieler", "<Keyboard>/q", "", old);
            holdTime = c.Bind(S, "Halten bei Q-Teilen (s)", 0.4f, new ConfigDescription("Hält man ein Teil, das die Taste selbst benutzt (z. B. Revolver), muss man so lange halten.", new AcceptableValueRange<float>(0.1f, 2f)));
            action = key.Action;
            Messages.OnHost("drop.all", (sender, r) => { r.ReadValueSafe(out int id); Relay(id); Drop(Player(id)); });
            Messages.On("drop.allc", r => { r.ReadValueSafe(out int id); var p = Player(id); if (p != null && p != Me) Drop(p); });
            // 0.69.6: Fäuste (Skill Griffbereit) – nur Plätze unter keepFrom fallen lassen
            Messages.OnHost("drop.keep", (sender, r) => { r.ReadValueSafe(out int id); r.ReadValueSafe(out int kf); RelayKeep(id, kf); DropKeep(Player(id), kf); });
            Messages.On("drop.keepc", r => { r.ReadValueSafe(out int id); r.ReadValueSafe(out int kf); var p = Player(id); if (p != null && p != Me) DropKeep(p, kf); });
            LethalFlowPlugin.H.PatchAll(typeof(DropAll));
            LethalFlowPlugin.Log.LogInfo("Alles fallen lassen: aktiv.");
        }

        private static PlayerControllerB Player(int id)
        {
            var all = StartOfRound.Instance != null ? StartOfRound.Instance.allPlayerScripts : null;
            return all != null && id >= 0 && id < all.Length ? all[id] : null;
        }

        private static void Relay(int id) => Messages.SendToClients("drop.allc", 8, w => w.WriteValueSafe(id));
        private static void RelayKeep(int id, int kf) => Messages.SendToClients("drop.keepc", 12, w => { w.WriteValueSafe(id); w.WriteValueSafe(kf); });

        /// <summary>Eigenen Spieler: Plätze 0..keepFrom-1 (und die Hand) fallen lassen, bei allen PCs gleich. Tab-Platz bleibt.</summary>
        internal static void DropSynced(PlayerControllerB p, int keepFrom)
        {
            if (p == null || !HasSlotItems(p)) return;
            DropKeep(p, keepFrom);
            if (HostSync.IsHost) RelayKeep((int)p.playerClientId, keepFrom);
            else Messages.SendToHost("drop.keep", 12, w => { w.WriteValueSafe((int)p.playerClientId); w.WriteValueSafe(keepFrom); });
        }

        /// <summary>Wie Drop, aber Plätze ab keepFrom bleiben. Ein Teil dort darf nicht in der Hand sein (vorher einstecken).</summary>
        /// <summary>1.5.6: keepFrom + KeepGloves = zusätzlich bleiben die Boxhandschuhe (Fäuste hoch), auf allen PCs gleich.</summary>
        internal const int KeepGloves = 1000;
        internal static void DropKeep(PlayerControllerB p, int keepFrom)
        {
            if (p == null || p.isPlayerDead) return;
            bool gloves = keepFrom >= KeepGloves;
            if (gloves) keepFrom -= KeepGloves;
            int n = p.ItemSlots.Length;
            if (keepFrom >= n && !gloves) { Drop(p); return; }
            var kept = new GrabbableObject[n];
            var inHand = p.currentlyHeldObjectServer;
            for (int i = 0; i < n; i++)
            {
                var g = p.ItemSlots[i];
                if (g == null) continue;
                if (i < keepFrom && !(gloves && Scrap.ScrapEffects.IsGloves(g))) continue;
                // 1.7.4: bleibt gerade das Teil in der Hand, erst einstecken – sonst hängt es sichtbar an der leeren Hand
                if (g == inHand) Ideas.Fists.Hold(p, true);
                kept[i] = g; p.ItemSlots[i] = null;
            }
            try { Drop(p); }
            finally
            {
                var hud = p.IsOwner ? HUDManager.Instance : null;
                for (int i = 0; i < n; i++)
                {
                    var g = kept[i]; if (g == null) continue;
                    p.ItemSlots[i] = g;
                    p.carryWeight = Mathf.Clamp(p.carryWeight + Mathf.Clamp(g.itemProperties.weight - 1f, 0f, 10f), 1f, 10f);
                    if (hud != null && i < hud.itemSlotIcons.Length) { hud.itemSlotIcons[i].sprite = g.itemProperties.itemIcon; hud.itemSlotIcons[i].enabled = true; }
                }
            }
        }

        [HarmonyPatch(typeof(PlayerControllerB), "Update"), HarmonyPostfix]
        private static void Poll(PlayerControllerB __instance)
        {
            if (action == null || __instance != Me) return;
            var p = __instance;
            if (!action.IsPressed()) { pressedAt = -1f; fired = false; blockedLogged = false; return; }
            if (Skills.Skills.Active && !Skills.Skills.Has("AUS-00")) return;
            if (Green.GreenJump.Locked) return;   // 1.7.0: grüne Pyramide springt gleich
            if (Ship.DronePilot.Piloting) return;   // 0.69.6: Q = aussteigen   // 0.69: Handgriffe Stufe 1 = Schnell ablegen
            if (pressedAt < 0f) pressedAt = Time.time;
            if (fired) return;
            if (!p.isPlayerControlled || p.isPlayerDead || p.isTypingChat || p.inTerminalMenu || p.inSpecialInteractAnimation || p.isGrabbingObjectAnimation
                || p.throwingObject || p.activatingItem || (p.quickMenuManager != null && p.quickMenuManager.isMenuOpen))
            {
                // Im Test blieb die Taste einmal ohne Wirkung (volle Plätze, Revolver in der Hand), Ursache offen: Grund einmal je Druck festhalten
                if (!blockedLogged && Time.time - pressedAt > 0.6f && !p.isTypingChat && !p.inTerminalMenu && (p.quickMenuManager == null || !p.quickMenuManager.isMenuOpen))
                {
                    blockedLogged = true;
                    LethalFlowPlugin.Log.LogInfo($"Alles fallen lassen: gesperrt (benutzt gerade={p.activatingItem}, hebt auf={p.isGrabbingObjectAnimation}, wirft={p.throwingObject}, Animation={p.inSpecialInteractAnimation}, "
                        + $"in der Hand={(p.currentlyHeldObjectServer != null ? p.currentlyHeldObjectServer.name : "nichts")}, Platz={p.currentItemSlot}).");
                }
                return;
            }
            // Tab-Teil in der Hand bleibt ohnehin, also gleich ablegen (Test 0.61.1: Walkie verlangte Halten)
            bool usesKey = p.isHoldingObject && p.currentlyHeldObjectServer != null && p.currentItemSlot != 50 && (p.equippedUsableItemQE || UsesQ(p.currentlyHeldObjectServer));
            if (usesKey && Time.time - pressedAt < holdTime.Value) return;
            fired = true;
            if (!HasSlotItems(p)) return;
            Drop(p);
            if (HostSync.IsHost) Relay((int)p.playerClientId);
            else Messages.SendToHost("drop.all", 8, w => w.WriteValueSafe((int)p.playerClientId));
        }

        // 0.61.1: Teile, die Q/E selbst auswerten (eigene ItemInteractLeftRight), auch wenn equippedUsableItemQE noch nicht gesetzt ist
        private static readonly System.Collections.Generic.Dictionary<System.Type, bool> qTypes = new System.Collections.Generic.Dictionary<System.Type, bool>();
        private static bool UsesQ(GrabbableObject g)
        {
            var t = g.GetType();
            if (!qTypes.TryGetValue(t, out var v))
            {
                var m = AccessTools.Method(t, "ItemInteractLeftRight", new[] { typeof(bool) });
                qTypes[t] = v = m != null && m.DeclaringType != typeof(GrabbableObject);
            }
            return v;
        }

        // 0.61.1: Liegt Vanillas „Ablegen“ (Discard) auf derselben Taste (Test: Q belegt), übernimmt dieses Modul die Taste ganz.
        // Sonst würde Vanilla das Teil in der Hand sofort fallen lassen (auch den Tab-Platz und Waffen beim kurzen Tippen).
        private static string discardCachedFor; private static bool discardSame; private static float discardCheckedAt = -99f;
        private static bool SameAsDiscard()
        {
            string sig = key.A.Value + "|" + key.B.Value;
            if (Time.unscaledTime - discardCheckedAt < 2f && discardCachedFor == sig) return discardSame;
            discardCheckedAt = Time.unscaledTime; discardCachedFor = sig; discardSame = false;
            try
            {
                var a = InputSystem.actions != null ? InputSystem.actions.FindAction("Discard") : null;
                if (a != null)
                    foreach (var b in a.bindings)
                        if (!b.isComposite && key.Uses(b.effectivePath)) { discardSame = true; break; }
            }
            catch { }
            return discardSame;
        }

        [HarmonyPatch(typeof(PlayerControllerB), "Discard_performed"), HarmonyPrefix]
        private static bool BlockVanillaDiscard(PlayerControllerB __instance) => !(__instance == Me && action != null && SameAsDiscard());

        private static bool HasSlotItems(PlayerControllerB p)
        {
            foreach (var g in p.ItemSlots) if (g != null) return true;
            return false;
        }

        /// <summary>Wie Vanilla DropAllHeldItems, aber der Tab-Platz bleibt (auch wenn man ihn gerade in der Hand hat).</summary>
        internal static void Drop(PlayerControllerB p)
        {
            if (p == null || p.isPlayerDead) return;
            try
            {
                var tab = p.ItemOnlySlot;
                bool holdingTab = tab != null && p.currentItemSlot == 50 && p.currentlyHeldObjectServer == tab;
                p.ItemOnlySlot = null;
                if (holdingTab) { p.currentlyHeldObjectServer = null; p.isHoldingObject = false; }
                try { p.DropAllHeldItems(); }
                finally
                {
                    p.ItemOnlySlot = tab;
                    if (tab != null)
                    {
                        p.carryWeight = Mathf.Clamp(p.carryWeight + Mathf.Clamp(tab.itemProperties.weight - 1f, 0f, 10f), 1f, 10f);
                        if (holdingTab)
                        {
                            p.currentlyHeldObjectServer = tab;
                            p.isHoldingObject = true;
                            p.playerBodyAnimator.SetBool("cancelHolding", false);
                            if (p.IsOwner) tab.SetControlTipsForItem();
                        }
                        if (p.IsOwner && HUDManager.Instance != null && HUDManager.Instance.itemOnlySlotIcon != null) HUDManager.Instance.itemOnlySlotIcon.enabled = true;
                    }
                }
            }
            catch (System.Exception e) { LethalFlowPlugin.Log.LogWarning("Alles fallen lassen: " + e.Message); }
        }
    }
}
