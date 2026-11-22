// Gameplay-Modul: Inventar-Plus (0.31, ersetzt HotbarPlus 1.8.5 von FlipMods)
// - Anzahl Inventar-Plätze nach Host-Regel ("Plätze", Host-Sync, Standard 6; vor dem Sync 4 wie Vanilla).
//   Alle Spieler-Arrays (ItemSlots) und die HUD-Plätze werden angepasst; neue Plätze sind Kopien von Platz 1.
//   Der Tab-Platz (Modul "Tab-Platz sichtbar") rückt automatisch rechts neben den letzten Platz.
// - Wer später beitritt, bekommt vom Host, wer was in den Zusatz-Plätzen trägt (Nachricht inv.held).
// - Zahlentasten 1–9 wählen direkt einen Platz.
// - Schnell ablegen: nach dem Fallenlassen springt die Hand zum nächsten Teil (zuerst Scrap, dann schwerstes).
// - Schneller wechseln/benutzen/ablegen (kürzere Sperrzeiten wie im Original), Mausrad optional umgedreht.
// - Akku-Balken unter jedem Platz mit Akku-Gerät, Platz blinkt gelb, wenn das Metall-Teil gleich vom Blitz getroffen wird.
// - Ausblend-Deckkraft der Leiste einstellbar.
// Weggelassen: kaufbare Plätze am Terminal (im Original standardmäßig aus), Kompatibilität mit ReservedItemSlots.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using BepInEx.Configuration;
using GameNetcodeStuff;
using HarmonyLib;
using LethalFlow.Net;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Gameplay.Feel
{
    internal static class InventoryPlus
    {
        internal static ConfigEntry<int> slots;
        internal static ConfigEntry<bool> numberKeys, quickDrop, faster, invertScroll, energyBars, lightning;
        internal static ConfigEntry<float> fadeAlpha;
        internal const string SyncKey = "inv.slots";
        private const string MsgReq = "inv.req", MsgHeld = "inv.held";

        private static int vanillaSize = -1;     // Größe von ItemSlots beim ersten Awake (4)
        private static int curSize = -1;          // aktuell angewandte Größe (Spieler-Arrays)
        private static int hudSize = -1;          // aktuell angewandte Größe (HUD)
        private static Vector2 frameSize, iconSize; private static float slotY; private static float baseStep = -1f;
        private static InputAction[] keys;
        internal static bool droppingItem;

        private static readonly AccessTools.FieldRef<PlayerControllerB, float> timeSinceSwitching = AccessTools.FieldRefAccess<PlayerControllerB, float>("timeSinceSwitchingSlots");
        private static readonly AccessTools.FieldRef<PlayerControllerB, bool> throwingObject = AccessTools.FieldRefAccess<PlayerControllerB, bool>("throwingObject");
        private static readonly Func<PlayerControllerB, bool, int> nextItemSlot = AccessTools.MethodDelegate<Func<PlayerControllerB, bool, int>>(AccessTools.Method(typeof(PlayerControllerB), "NextItemSlot"));
        private static readonly Action<PlayerControllerB, int, GrabbableObject> switchToItemSlot = AccessTools.MethodDelegate<Action<PlayerControllerB, int, GrabbableObject>>(AccessTools.Method(typeof(PlayerControllerB), "SwitchToItemSlot"));
        private static readonly Action<PlayerControllerB, bool> switchItemSlotsServerRpc = AccessTools.MethodDelegate<Action<PlayerControllerB, bool>>(AccessTools.Method(typeof(PlayerControllerB), "SwitchItemSlotsServerRpc"));

        // 0.69 Skill-Tree: alle Spieler haben 7 Plätze im Speicher (gleiche Plätze auf jedem PC), nutzen darf jeder
        // nur 4 + Seitentasche (AUS-1.1) + Rückentasche (AUS-1.2) + Packesel (AUS-1.3). Die übrigen Plätze sind ausgeblendet.
        internal static int Wanted => Skills.Skills.Active ? 7 : Mathf.Clamp(Mathf.RoundToInt(HostSync.Get(SyncKey)), 1, 12);

        /// <summary>Wie viele Plätze dieser Spieler benutzen darf.</summary>
        internal static int Allowed(PlayerControllerB p)
        {
            if (p == null || p.ItemSlots == null) return 4;
            if (!Skills.Skills.Active) return p.ItemSlots.Length;
            int n = 4 + (Skills.Skills.Has("AUS-1.1", p) ? 1 : 0) + (Skills.Skills.Has("AUS-1.2", p) ? 1 : 0) + (Skills.Skills.Has("AUS-1.3", p) ? 1 : 0);
            return Mathf.Clamp(n, 1, p.ItemSlots.Length);
        }

        public static void FirstEmptyPost(PlayerControllerB __instance, ref int __result)
        {
            if (__result == 50 || __result < 0 || !Skills.Skills.Active) return;
            int a = Allowed(__instance);
            if (__result < a) return;
            __result = -1;
            for (int i = 0; i < a; i++) if (__instance.ItemSlots[i] == null) { __result = i; break; }
        }

        public static void NextPost(PlayerControllerB __instance, bool forward, ref int __result)
        {
            if (__result == 50 || !Skills.Skills.Active) return;
            int a = Allowed(__instance);
            if (__result < a) return;
            __result = forward ? 0 : a - 1;
        }

        /// <summary>Flinke Finger (AUS-2): kurze Sperrzeit nur mit Skill (ohne Skill-Tree wie eingestellt).</summary>
        public static float Iv(float from, float to) => Skills.Skills.Active && !Skills.Skills.Has("AUS-2") ? from : to;

        internal static void Install()
        {
            var c = LethalFlowPlugin.Cfg;
            slots = c.Bind("Inventar-Plus", "Plätze", 6, new ConfigDescription("Anzahl Inventar-Plätze (ohne Tab-Platz). Es gilt der Wert des Hosts; alle brauchen LethalFlow. 4 = wie im Spiel.", new AcceptableValueRange<int>(1, 12)));
            numberKeys = c.Bind("Inventar-Plus", "Zahlentasten", true, "Mit den Tasten 1 bis 9 direkt einen Platz wählen.");
            quickDrop = c.Bind("Inventar-Plus", "Schnell ablegen", true, "Nach dem Ablegen springt die Hand zum nächsten Teil (zuerst Scrap, dann das schwerste).");
            faster = c.Bind("Inventar-Plus", "Schneller wechseln", true, "Kürzere Sperrzeiten beim Wechseln, Benutzen und Ablegen (gilt nach Neustart).");
            invertScroll = c.Bind("Inventar-Plus", "Mausrad umdrehen", false, "Mausrad wechselt die Plätze in die andere Richtung (gilt nach Neustart).");
            energyBars = c.Bind("Inventar-Plus", "Akku-Balken", true, "Unter Plätzen mit Akku-Geräten zeigt ein Balken den Ladestand.");
            lightning = c.Bind("Inventar-Plus", "Blitz-Warnung", true, "Der Platz blinkt gelb, wenn dein Metall-Teil gleich vom Blitz getroffen wird.");
            fadeAlpha = c.Bind("Inventar-Plus", "Ausblend-Deckkraft", 0.13f, new ConfigDescription("So sichtbar bleibt die Leiste, wenn sie ausblendet (0 = ganz weg, 1 = nie ausblenden).", new AcceptableValueRange<float>(0f, 1f)));

            HostSync.Register(SyncKey, () => slots.Value, 4f);
            HostSync.OnSynced += Apply;
            Messages.OnHost(MsgReq, (cid, r) => SendHeld(cid));
            Messages.On(MsgHeld, ReadHeld);

            var h = LethalFlowPlugin.H;
            h.Patch(AccessTools.Method(typeof(StartOfRound), "Awake"), postfix: new HarmonyMethod(typeof(InventoryPlus), nameof(ResetSizes)));
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), "Awake"), postfix: new HarmonyMethod(typeof(InventoryPlus), nameof(PlayerAwake)));
            h.Patch(AccessTools.Method(typeof(HUDManager), "Awake"), postfix: new HarmonyMethod(typeof(InventoryPlus), nameof(HudAwake)));
            h.Patch(AccessTools.Method(typeof(HUDManager), "PingHUDElement"), prefix: new HarmonyMethod(typeof(InventoryPlus), nameof(OnPing)));
            h.Patch(AccessTools.Method(typeof(HUDManager), "Update"), postfix: new HarmonyMethod(typeof(InventoryPlus), nameof(HudUpdate)));
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), "DiscardHeldObject"), postfix: new HarmonyMethod(typeof(InventoryPlus), nameof(AfterDiscard)));
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), "DestroyItemInSlotAndSync"), postfix: new HarmonyMethod(typeof(InventoryPlus), nameof(AfterDestroy)));
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), "ScrollMouse_performed"), prefix: new HarmonyMethod(typeof(InventoryPlus), nameof(BlockScrollWhileDropping)));
            h.Patch(AccessTools.Method(typeof(StormyWeather), "Update"), postfix: new HarmonyMethod(typeof(InventoryPlus), nameof(StormUpdate)));
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), "FirstEmptyItemSlot"), postfix: new HarmonyMethod(typeof(InventoryPlus), nameof(FirstEmptyPost)));
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), "NextItemSlot"), postfix: new HarmonyMethod(typeof(InventoryPlus), nameof(NextPost)));
            Skills.Skills.Changed += () => { try { Apply(); } catch { } };
            if (faster.Value)
            {
                Interval(h, "ScrollMouse_performed", 0.3f, 0.05f, true);
                Interval(h, "ActivateItem_performed", 0.075f, 0.05f, true);
                Interval(h, "Discard_performed", 0.2f, 0.05f, false);
                Interval(h, "Interact_performed", 0.2f, 0.05f, true);
                Interval(h, "PerformEmote", 0.5f, 0.25f, true);
            }
            if (invertScroll.Value)
                h.Patch(AccessTools.Method(typeof(PlayerControllerB), "ScrollMouse_performed"), transpiler: new HarmonyMethod(typeof(InventoryPlus), nameof(InvertScroll)));

            if (numberKeys.Value)
            {
                keys = new InputAction[9];
                for (int i = 0; i < 9; i++)
                {
                    int slot = i;
                    // 0.68: Zahlentasten im Reiter „Tasten“ umstellbar (vorher fest 1–9)
                    keys[i] = Menu.FlowKeys.Register("platz-" + (i + 1), "Inventar-Platz " + (i + 1), "Inventar-Plus: wählt diesen Platz.", "Spieler", "<Keyboard>/" + (i + 1)).Action;
                    keys[i].performed += _ => NumberKey(slot);
                }
            }
            LethalFlowPlugin.Log.LogInfo("Inventar-Plus: aktiv.");
        }

        // ---------- Sperrzeiten ----------
        private static readonly Dictionary<string, (float from, float to, bool once)> intervals = new Dictionary<string, (float, float, bool)>();
        private static void Interval(Harmony h, string method, float from, float to, bool once)
        {
            intervals[method] = (from, to, once);
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), method), transpiler: new HarmonyMethod(typeof(InventoryPlus), nameof(IntervalTranspiler)));
        }

        public static IEnumerable<CodeInstruction> IntervalTranspiler(IEnumerable<CodeInstruction> instructions, System.Reflection.MethodBase original)
        {
            var list = instructions.ToList();
            if (!intervals.TryGetValue(original.Name, out var iv)) return list;
            int n = 0;
            foreach (var ins in list)
                if (ins.opcode == OpCodes.Ldc_R4 && ins.operand is float f && Mathf.Approximately(f, iv.from))
                {
                    ins.operand = iv.to; n++;
                    if (iv.once) break;
                }
            if (n == 0) LethalFlowPlugin.Log.LogWarning($"Inventar-Plus: Sperrzeit {iv.from} in {original.Name} nicht gefunden.");
            // 0.69: Wechseln/Ablegen kurz nur mit Flinke Finger (AUS-2): Konstante → Iv(alt, neu)
            if (original.Name == "ScrollMouse_performed" || original.Name == "Discard_performed")
            {
                var iv2 = AccessTools.Method(typeof(InventoryPlus), nameof(Iv));
                for (int i = 0; i < list.Count; i++)
                    if (list[i].opcode == OpCodes.Ldc_R4 && list[i].operand is float g && Mathf.Approximately(g, iv.to) && !(i + 2 < list.Count && list[i + 2].operand as System.Reflection.MethodInfo == iv2))
                    {
                        list.Insert(i, new CodeInstruction(OpCodes.Ldc_R4, iv.from));
                        list.Insert(i + 2, new CodeInstruction(OpCodes.Call, iv2));
                        break;
                    }
            }
            return list;
        }

        public static IEnumerable<CodeInstruction> InvertScroll(IEnumerable<CodeInstruction> instructions)
        {
            var list = instructions.ToList();
            for (int i = 1; i < list.Count; i++)
                if (list[i].opcode == OpCodes.Ble_Un && list[i - 1].opcode == OpCodes.Ldc_R4 && list[i - 1].operand is float f && f == 0f)
                { list[i].opcode = OpCodes.Bge_Un; return list; }
            LethalFlowPlugin.Log.LogWarning("Inventar-Plus: Mausrad-Stelle nicht gefunden, Richtung bleibt.");
            return list;
        }

        // ---------- Größe ----------
        public static void ResetSizes() { vanillaSize = -1; curSize = -1; }

        public static void PlayerAwake(PlayerControllerB __instance)
        {
            if (vanillaSize == -1) { vanillaSize = __instance.ItemSlots.Length; curSize = vanillaSize; }
        }

        public static void HudAwake(HUDManager __instance)
        {
            hudSize = __instance.itemSlotIconFrames.Length;
            baseStep = -1f;
            if (hudSize > 0)
            {
                frameSize = __instance.itemSlotIconFrames[0].rectTransform.sizeDelta;
                iconSize = __instance.itemSlotIcons[0].rectTransform.sizeDelta;
                slotY = __instance.itemSlotIconFrames[0].rectTransform.anchoredPosition.y;
                if (hudSize > 1) baseStep = __instance.itemSlotIconFrames[1].rectTransform.anchoredPosition.x - __instance.itemSlotIconFrames[0].rectTransform.anchoredPosition.x;
            }
        }

        internal static void Apply()
        {
            try
            {
                int want = Wanted;
                ResizePlayers(want);
                ResizeHud(want);
                var nm = NetworkManager.Singleton;
                if (nm != null && !nm.IsServer && want > vanillaSize) Messages.SendToHost(MsgReq, 4, w => w.WriteValueSafe(0));
                LethalFlowPlugin.Log.LogInfo($"Inventar-Plus: {want} Plätze.");
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogError("Inventar-Plus: Größe ändern fehlgeschlagen: " + e); }
        }

        private static void ResizePlayers(int want)
        {
            var sor = StartOfRound.Instance;
            if (sor == null) return;
            foreach (var p in sor.allPlayerScripts)
            {
                if (p == null || p.ItemSlots == null || p.ItemSlots.Length == want) continue;
                int old = p.ItemSlots.Length;
                var list = new List<GrabbableObject>(p.ItemSlots);
                while (list.Count < want) list.Add(null);
                if (list.Count > want)
                {
                    // Teile in wegfallenden Plätzen fallen lassen geht hier nicht sauber -> nur leere Plätze entfernen
                    for (int i = list.Count - 1; i >= want; i--)
                        if (list[i] == null) list.RemoveAt(i);
                    if (list.Count > want) LethalFlowPlugin.Log.LogWarning($"Inventar-Plus: {p.playerUsername} trägt noch etwas in Platz {want + 1}+, Plätze bleiben bis zum nächsten Mal.");
                }
                if (p.currentItemSlot >= list.Count) p.currentItemSlot = list.Count - 1;
                p.ItemSlots = list.ToArray();
            }
            curSize = want;
        }

        private static void ResizeHud(int want)
        {
            var hud = HUDManager.Instance;
            if (hud == null || hud.itemSlotIconFrames == null || hud.itemSlotIconFrames.Length == 0) return;
            var frames = new List<Image>(hud.itemSlotIconFrames);
            var icons = new List<Image>(hud.itemSlotIcons);
            if (frames.Count != want)
            {
                var rotF = frames[0].rectTransform.localEulerAngles;
                var rotI = icons[0].rectTransform.localEulerAngles;
                while (frames.Count > want && frames.Count > 1)
                {
                    int i = frames.Count - 1;
                    Object.Destroy(frames[i].gameObject);
                    frames.RemoveAt(i); icons.RemoveAt(i);
                }
                while (frames.Count < want)
                {
                    var src = frames[0];
                    var f = Object.Instantiate(src, src.transform.parent);
                    f.transform.SetSiblingIndex(frames[frames.Count - 1].transform.GetSiblingIndex() + 1);
                    f.name = "Slot" + frames.Count;
                    f.rectTransform.localEulerAngles = rotF;
                    var ic = f.transform.GetChild(0).GetComponent<Image>();
                    ic.sprite = null; ic.enabled = false; ic.name = "Icon";
                    ic.rectTransform.localEulerAngles = rotI;
                    // Kopien von LethalFlow-Kindern (Akku-Balken, Blitz) entfernen, werden neu gebaut
                    foreach (Transform ch in f.transform) if (ch.name.StartsWith("LF")) Object.Destroy(ch.gameObject);
                    var an = f.GetComponent<Animator>(); if (an != null && an.isActiveAndEnabled) an.SetBool("selectedSlot", false);
                    frames.Add(f); icons.Add(ic);
                }
                hud.itemSlotIconFrames = frames.ToArray();
                hud.itemSlotIcons = icons.ToArray();
            }
            // gleichmäßig verteilt und zentriert, Abstand wie im Spiel. 0.69: nur die erlaubten Plätze sichtbar (Skill-Tree)
            var meP = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
            int visible = meP != null && Skills.Skills.Active ? Mathf.Min(Allowed(meP), frames.Count) : frames.Count;
            shownSlots = visible;
            float step = baseStep > 0f ? baseStep : frameSize.x + 10f;
            float half = step * (visible - 1) / 2f;
            for (int i = 0; i < frames.Count; i++)
            {
                var r = frames[i].rectTransform;
                if (frames[i].gameObject.activeSelf != (i < visible)) frames[i].gameObject.SetActive(i < visible);
                r.anchoredPosition3D = new Vector3(i * step - half, slotY, r.anchoredPosition3D.z);
                r.sizeDelta = frameSize;
                icons[i].rectTransform.sizeDelta = iconSize;
            }
            hudSize = frames.Count;
            var me = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
            if (me != null && me.currentItemSlot >= 0 && me.currentItemSlot < frames.Count)
            {
                var an = frames[me.currentItemSlot].GetComponent<Animator>();
                if (an != null && an.isActiveAndEnabled) an.SetBool("selectedSlot", true);
            }
        }

        // ---------- Späte Mitspieler: wer trägt was in den Zusatz-Plätzen ----------
        private static void SendHeld(ulong clientId)
        {
            var sor = StartOfRound.Instance;
            if (sor == null || vanillaSize < 0) return;
            var rows = new List<(int player, int cur, List<(int slot, ulong id)> items)>();
            foreach (var p in sor.allPlayerScripts)
            {
                if (p == null || !p.isPlayerControlled || p.actualClientId == clientId) continue;
                var items = new List<(int, ulong)>();
                for (int j = vanillaSize; j < p.ItemSlots.Length; j++)
                    if (p.ItemSlots[j] != null && p.ItemSlots[j].NetworkObject != null) items.Add((j, p.ItemSlots[j].NetworkObjectId));
                if (items.Count > 0 || p.currentItemSlot >= vanillaSize) rows.Add(((int)p.playerClientId, p.currentItemSlot, items));
            }
            if (rows.Count == 0) return;
            int size = 8 + rows.Sum(r => 12 + r.items.Count * 12);
            Messages.SendToClient(clientId, MsgHeld, size, w =>
            {
                w.WriteValueSafe(rows.Count);
                foreach (var r in rows)
                {
                    w.WriteValueSafe(r.player); w.WriteValueSafe(r.cur); w.WriteValueSafe(r.items.Count);
                    foreach (var it in r.items) { w.WriteValueSafe(it.slot); w.WriteValueSafe(it.id); }
                }
            });
        }

        private static void ReadHeld(FastBufferReader r)
        {
            try
            {
                var sor = StartOfRound.Instance;
                r.ReadValueSafe(out int count);
                for (int i = 0; i < count; i++)
                {
                    r.ReadValueSafe(out int pid); r.ReadValueSafe(out int cur); r.ReadValueSafe(out int n);
                    var p = sor.allPlayerScripts.FirstOrDefault(x => (int)x.playerClientId == pid);
                    if (p != null && cur >= vanillaSize && cur < p.ItemSlots.Length && p.currentItemSlot != cur)
                    {
                        if (p.currentItemSlot >= 0 && p.currentItemSlot < p.ItemSlots.Length && p.ItemSlots[p.currentItemSlot] != null) p.ItemSlots[p.currentItemSlot].PocketItem();
                        p.currentItemSlot = cur;
                    }
                    for (int j = 0; j < n; j++)
                    {
                        r.ReadValueSafe(out int slot); r.ReadValueSafe(out ulong id);
                        if (p == null || slot < 0 || slot >= p.ItemSlots.Length) continue;
                        if (!NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(id, out var no)) continue;
                        var g = no.GetComponentInChildren<GrabbableObject>();
                        if (g == null) continue;
                        g.isHeld = true;
                        p.ItemSlots[slot] = g;
                        g.parentObject = p.serverItemHolder;
                        g.playerHeldBy = p;
                        g.EnablePhysics(false);
                        if (slot == cur)
                        {
                            g.EquipItem();
                            p.currentlyHeldObjectServer = g; p.isHoldingObject = true;
                            p.twoHanded = g.itemProperties.twoHanded; p.twoHandedAnimation = g.itemProperties.twoHandedAnimation;
                            p.currentItemSlot = slot;
                        }
                        else g.PocketItem();
                    }
                }
                LethalFlowPlugin.Log.LogInfo($"Inventar-Plus: Zusatz-Plätze von {count} Mitspieler(n) übernommen.");
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Inventar-Plus: Zusatz-Plätze nicht lesbar: " + e.Message); }
        }

        // ---------- Platz wechseln ----------
        private static PlayerControllerB Me => StartOfRound.Instance != null ? StartOfRound.Instance.localPlayerController : null;

        private static void NumberKey(int slot)
        {
            try
            {
                var p = Me;
                if (p == null || !p.IsOwner || !p.isPlayerControlled || p.isPlayerDead) return;
                if (slot >= p.ItemSlots.Length || slot >= Allowed(p) || slot == p.currentItemSlot) return;
                if (Ideas.Fists.Up) return;   // 0.61: Fäuste oben = Platzwechsel gesperrt
                if (throwingObject(p) || p.isTypingChat || p.inTerminalMenu || p.quickMenuManager.isMenuOpen || p.isGrabbingObjectAnimation ||
                    p.activatingItem || p.inSpecialInteractAnimation || p.twoHanded || p.jetpackControls || p.disablingJetpackControls) return;
                if (timeSinceSwitching(p) < (faster.Value ? Iv(0.3f, 0.05f) : 0.3f)) return;
                SwapTo(p, slot);
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Inventar-Plus: " + e.Message); }
        }

        private static void SwapTo(PlayerControllerB p, int slot)
        {
            if (slot < 0 || slot >= p.ItemSlots.Length || slot == p.currentItemSlot) return;
            // Server/andere erfahren den Wechsel über die Vanilla-RPC (Schritt für Schritt in eine Richtung)
            int diff = slot - p.currentItemSlot;
            for (int i = 0; i < Mathf.Abs(diff); i++) switchItemSlotsServerRpc(p, diff > 0);
            if (ShipBuildModeManager.Instance != null) ShipBuildModeManager.Instance.CancelBuildMode(true);
            p.playerBodyAnimator.SetBool("GrabValidated", false);
            switchToItemSlot(p, slot, null);
            timeSinceSwitching(p) = 0f;
            var held = p.currentlyHeldObjectServer;
            if (held != null && held.itemProperties != null && held.itemProperties.grabSFX != null)
            {
                var a = held.GetComponent<AudioSource>();
                if (a != null) a.PlayOneShot(held.itemProperties.grabSFX, 0.6f);
            }
        }

        // ---------- Schnell ablegen ----------
        public static void AfterDiscard(PlayerControllerB __instance)
        {
            try
            {
                if (droppingItem || __instance != Me || !quickDrop.Value || !HostSync.Synced || LethalFlow.Modules.Ship.OrbitOutside.BlockedDiscard) return;
                int best = -1; float bestScore = 0f;
                var seen = new HashSet<int>();
                int start = __instance.currentItemSlot;
                int saved = __instance.currentItemSlot;
                int i = Next(__instance, start);
                while (i != start && seen.Add(i))
                {
                    var g = __instance.ItemSlots[i];
                    if (g != null && g.itemProperties != null)
                    {
                        float s = 0f;
                        if (g.itemProperties.isScrap) { s += 1f; if (!g.itemProperties.isDefensiveWeapon) s += 1f; }
                        s = s * 100000f + g.itemProperties.weight;
                        if (s > bestScore) { bestScore = s; best = i; }
                    }
                    i = Next(__instance, i);
                }
                __instance.currentItemSlot = saved;
                if (best < 0 || best == __instance.currentItemSlot) return;
                droppingItem = true;
                __instance.playerBodyAnimator.SetBool("cancelGrab", false);
                timeSinceSwitching(__instance) = 0f;
                __instance.playerBodyAnimator.ResetTrigger("SwitchHoldAnimation");
                __instance.StartCoroutine(SwapAfterDrop(__instance, best));
            }
            catch (Exception e) { droppingItem = false; LethalFlowPlugin.Log.LogWarning("Inventar-Plus: " + e.Message); }
        }

        private static int Next(PlayerControllerB p, int from)
        {
            int cur = p.currentItemSlot;
            p.currentItemSlot = from;
            int r = nextItemSlot(p, true);
            p.currentItemSlot = cur;
            return r;
        }

        public static void AfterDestroy(PlayerControllerB __instance, int itemSlot)
        {
            if (__instance == Me && itemSlot == __instance.currentItemSlot) AfterDiscard(__instance);
        }

        private static IEnumerator SwapAfterDrop(PlayerControllerB p, int slot)
        {
            int old = p.currentItemSlot;
            float until = Time.time + 2f;
            while (p != null && p.currentlyHeldObjectServer != null && p.currentItemSlot == old && Time.time < until) yield return null;
            if (p != null && p.currentItemSlot == old && p.currentlyHeldObjectServer == null) SwapTo(p, slot);
            droppingItem = false;
        }

        public static bool BlockScrollWhileDropping(PlayerControllerB __instance) => !(droppingItem && __instance == Me);

        // ---------- Ausblenden ----------
        public static void OnPing(HUDManager __instance, HUDElement element, ref float startAlpha, ref float endAlpha)
        {
            if (element != __instance.Inventory || endAlpha != 0.13f) return;
            var me = Me;
            if (startAlpha == 0.13f && me != null && me.twoHanded) { endAlpha = 1f; return; }
            endAlpha = Mathf.Clamp01(fadeAlpha.Value);
            if (startAlpha == 0.13f) startAlpha = endAlpha;
        }

        // ---------- Akku-Balken + Blitz ----------
        private static readonly Dictionary<Image, (RectTransform bar, RectTransform fill)> bars = new Dictionary<Image, (RectTransform, RectTransform)>();
        private static Image warnSlot; private static Image warnImg; private static float warnSince;
        private static readonly AccessTools.FieldRef<StormyWeather, GameObject> staticObj = AccessTools.FieldRefAccess<StormyWeather, GameObject>("setStaticToObject");
        private static readonly AccessTools.FieldRef<StormyWeather, GrabbableObject> staticGrab = AccessTools.FieldRefAccess<StormyWeather, GrabbableObject>("setStaticGrabbableObject");

        public static void HudUpdate(HUDManager __instance)
        {
            try
            {
                var me = Me;
                var frames = __instance.itemSlotIconFrames;
                if (me == null || frames == null) return;
                // Größe nachziehen, falls das HUD neu gebaut wurde (neue Lobby) oder der Host-Wert erst jetzt da ist
                if (HostSync.Synced && Time.frameCount % 30 == 0 && NeedsApply(frames.Length)) Apply();
                if (warnImg != null && Time.frameCount - lastStormFrame > 10) { Object.Destroy(warnImg.gameObject); warnImg = null; warnSlot = null; }
                for (int i = 0; i < frames.Length; i++)
                {
                    var f = frames[i];
                    if (f == null) continue;
                    var g = i < me.ItemSlots.Length ? me.ItemSlots[i] : null;
                    bool show = energyBars.Value && (!Skills.Skills.Active || Skills.Skills.Has("AUS-7.1")) && !me.isPlayerDead && g != null && g.itemProperties != null && g.itemProperties.requiresBattery && g.insertedBattery != null;
                    if (!bars.TryGetValue(f, out var b) || b.bar == null)
                    {
                        if (!show) continue;
                        b = MakeBar(f); bars[f] = b;
                    }
                    if (b.bar.gameObject.activeSelf != show) b.bar.gameObject.SetActive(show);
                    if (show)
                    {
                        float v = Mathf.Clamp01(g.insertedBattery.charge);
                        b.fill.anchorMin = new Vector2(0f, 1f - v);   // lokal oben = sichtbar links (Plätze sind 90° gedreht)
                    }
                }
                if (warnImg != null)
                    warnImg.color = new Color(1f, 0.9f, 0.1f, 0.55f * (Mathf.Sin(Mathf.PI * 2f * (Time.time - warnSince - 0.25f)) + 1f) / 2f);
            }
            catch { }
        }

        private static (RectTransform, RectTransform) MakeBar(Image frame)
        {
            var go = new GameObject("LFAkku", typeof(RectTransform));
            go.transform.SetParent(frame.transform, false);
            var r = (RectTransform)go.transform;
            // lokal linke Kante = sichtbar Unterkante
            r.anchorMin = new Vector2(0f, 0.1f); r.anchorMax = new Vector2(0f, 0.9f);
            r.pivot = new Vector2(1f, 0.5f);
            r.sizeDelta = new Vector2(Mathf.Max(2f, frame.rectTransform.rect.width * 0.08f), 0f);
            r.anchoredPosition = new Vector2(-1f, 0f);
            var bg = go.AddComponent<Image>(); bg.color = new Color(0f, 0f, 0f, 0.55f); bg.raycastTarget = false;
            var fg = new GameObject("Stand", typeof(RectTransform));
            fg.transform.SetParent(r, false);
            var fr = (RectTransform)fg.transform;
            fr.anchorMin = Vector2.zero; fr.anchorMax = Vector2.one; fr.offsetMin = fr.offsetMax = Vector2.zero;
            var fi = fg.AddComponent<Image>(); fi.color = new Color(0.85f, 0.85f, 0f, 0.85f); fi.raycastTarget = false;
            go.SetActive(false);
            return (r, fr);
        }

        private static int lastStormFrame;
        private static int shownSlots = -1;

        private static bool NeedsApply(int hudFrames)
        {
            int want = Wanted;
            if (hudFrames != want || curSize != want) return true;
            var me0 = Me;
            if (me0 != null && Skills.Skills.Active && shownSlots != Mathf.Min(Allowed(me0), hudFrames)) return true;
            var sor = StartOfRound.Instance;
            if (sor == null) return false;
            foreach (var p in sor.allPlayerScripts)
                if (p != null && p.ItemSlots != null && p.ItemSlots.Length < want) return true;   // z. B. von MoreCompany später angelegte Spieler
            return false;
        }

        public static void StormUpdate(StormyWeather __instance)
        {
            lastStormFrame = Time.frameCount;
            try
            {
                var me = Me;
                var hud = HUDManager.Instance;
                Image slot = null;
                if (lightning.Value && (!Skills.Skills.Active || Skills.Skills.Has("AUS-7.2")) && me != null && hud != null)
                {
                    var obj = staticObj(__instance); var grab = staticGrab(__instance);
                    if (obj != null && grab != null && grab.playerHeldBy == me)
                        for (int i = 0; i < me.ItemSlots.Length && i < hud.itemSlotIconFrames.Length; i++)
                            if (me.ItemSlots[i] != null && me.ItemSlots[i].gameObject == obj) { slot = hud.itemSlotIconFrames[i]; break; }
                }
                if (slot == warnSlot) return;
                if (warnImg != null) Object.Destroy(warnImg.gameObject);
                warnImg = null; warnSlot = slot;
                if (slot == null) return;
                var go = new GameObject("LFBlitz", typeof(RectTransform));
                go.transform.SetParent(slot.transform, false);
                var r = (RectTransform)go.transform;
                r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
                warnImg = go.AddComponent<Image>(); warnImg.raycastTarget = false; warnImg.color = new Color(1f, 0.9f, 0.1f, 0f);
                warnSince = Time.time;
            }
            catch { }
        }
    }
}
