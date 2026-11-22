// Gameplay-Modul: Besessene Masken (0.35, Idee von Possessed Masks 2.1.1 von OE_Tweaks, eigener Code;
// Vergleich 22.11.: 0 % gleiche Zeilen. Netzwerk eigen: statt eigenem NetworkBehaviour (NetcodePatcher-RPCs) laufen die Befehle über LethalFlow-Messages).
// - Eine besessene Maske (maskIsHaunted) im Inventar drängt sich nach und nach in die Hand (Platzwechsel)
//   und setzt sich dann von selbst auf (Besessenheit) – immer öfter, je länger man sie trägt.
// - Fallenlassen erst, wenn genug Plätze belegt sind ("Ablegen ab belegten Plätzen", Host-Regel).
// - Masken (Comedy/Tragedy) mehr wert und auf allen Monden (einstellbar).
// Der HOST entscheidet (Zeitgeber pro Spieler), der betroffene Spieler führt aus. Sounds (0.82): Stimmfetzen von Mitspielern oder
// Geister-Geräusche aus dem Spiel, kein mitgeliefertes Bundle mehr. Jarvis (Idee aus dem Plan): wer eine besessene Maske lange trägt, hört "Du klingst anders als sonst."

using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using GameNetcodeStuff;
using HarmonyLib;
using LethalFlow.Net;
using Unity.Netcode;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay.Ideas
{
    internal static class PossessedMasks
    {
        internal static bool Active;
        private static ConfigEntry<bool> possession, switchSlots, twoHanded, scaling;
        private static ConfigEntry<int> spawnMode, dropSlots, rarity, minValue, maxValue;
        internal static ConfigEntry<float> startSwitch, startPossess, minSwitch, maxSwitch, deltaSwitch, floorSwitch,
            minPossess, maxPossess, deltaPossess, floorPossess, minHold, maxHold, deltaHold, capHold, scalingMul;

        private static readonly List<AudioClip> ghostSounds = new List<AudioClip>();
        private static bool registered;
        private static Terminal terminal;

        internal static int DropSlots => Mathf.RoundToInt(HostSync.Get("pm.drop"));
        internal static bool TwoHandedDrop => HostSync.GetBool("pm.two");
        internal static bool InLevel => StartOfRound.Instance != null && !StartOfRound.Instance.inShipPhase && StartOfRound.Instance.currentLevelID != 3;
        internal static bool IsHaunted(GrabbableObject g) => g != null && g is HauntedMaskItem m && m.maskIsHaunted;

        internal static void Install()
        {
            var c = LethalFlowPlugin.Cfg;
            const string S = "Besessene Masken";
            possession = c.Bind(S, "Besessenheit", true, "Die Maske setzt sich von selbst auf, wenn sie in der Hand ist.");
            switchSlots = c.Bind(S, "Drängt in die Hand", true, "Die Maske wechselt von selbst in den aktiven Platz.");
            spawnMode = c.Bind(S, "Spawn-Änderung", 2, new ConfigDescription("0 = wie im Spiel, 1 = Häufigkeit und Wert ändern, 2 = zusätzlich auf allen Monden, 3 = nur Wert ändern.", new AcceptableValueRange<int>(0, 3)));
            dropSlots = c.Bind(S, "Ablegen ab belegten Plätzen", 3, new ConfigDescription("Die Maske lässt sich erst fallen lassen, wenn so viele Plätze belegt sind (Host-Regel).", new AcceptableValueRange<int>(0, 12)));
            twoHanded = c.Bind(S, "Zweihänder fallen lassen", true, "Beim Platzwechsel werden zweihändige Teile fallen gelassen (Host-Regel).");
            startSwitch = c.Bind(S, "Platzwechsel ab (s)", 5f, "So lange nach dem Aufheben beginnt das Drängen.");
            startPossess = c.Bind(S, "Besessenheit ab (s)", 10f, "So lange nach dem Aufheben beginnt die Besessenheit.");
            minSwitch = c.Bind(S, "Platzwechsel min (s)", 12f, "Kürzester Abstand zwischen zwei Platzwechseln.");
            maxSwitch = c.Bind(S, "Platzwechsel max (s)", 20f, "Längster Abstand zwischen zwei Platzwechseln.");
            deltaSwitch = c.Bind(S, "Platzwechsel schneller um (s)", 0.5f, "Nach jedem Wechsel werden die Abstände so viel kürzer.");
            floorSwitch = c.Bind(S, "Platzwechsel mindestens (s)", 3f, "Kürzer werden die Abstände nicht.");
            minPossess = c.Bind(S, "Besessenheit min (s)", 20f, "Kürzester Abstand zwischen zwei Besessenheiten.");
            maxPossess = c.Bind(S, "Besessenheit max (s)", 30f, "Längster Abstand zwischen zwei Besessenheiten.");
            deltaPossess = c.Bind(S, "Besessenheit schneller um (s)", 1f, "Nach jeder Besessenheit werden die Abstände so viel kürzer.");
            floorPossess = c.Bind(S, "Besessenheit mindestens (s)", 10f, "Kürzer werden die Abstände nicht.");
            minHold = c.Bind(S, "Aufgesetzt min (s)", 2f, "Kürzeste Dauer, die die Maske aufgesetzt bleibt.");
            maxHold = c.Bind(S, "Aufgesetzt max (s)", 4f, "Längste Dauer, die die Maske aufgesetzt bleibt.");
            deltaHold = c.Bind(S, "Aufgesetzt länger um (s)", 1f, "Jedes Mal bleibt sie so viel länger auf.");
            capHold = c.Bind(S, "Aufgesetzt höchstens (s)", 9f, "Länger bleibt sie nie auf.");
            rarity = c.Bind(S, "Häufigkeit", 35, new ConfigDescription("Spawn-Häufigkeit der Masken (0–100).", new AcceptableValueRange<int>(0, 100)));
            scaling = c.Bind(S, "Häufiger auf reichen Monden", true, "Je mehr Beute ein Mond hat, desto häufiger die Masken.");
            scalingMul = c.Bind(S, "Faktor reiche Monde", 0.5f, "Stärke der Steigerung auf reichen Monden.");
            minValue = c.Bind(S, "Wert min", 100, "Kleinster Grundwert einer Maske.");
            maxValue = c.Bind(S, "Wert max", 150, "Größter Grundwert einer Maske.");

            HostSync.Register("pm.drop", () => dropSlots.Value, 0f);
            HostSync.Register("pm.two", () => twoHanded.Value ? 1f : 0f, 0f);

            // Befehle vom Host an den betroffenen Spieler: 0 = aufsetzen, 1 = absetzen, 2 = Platzwechsel
            Messages.On("pm.cmd", r =>
            {
                r.ReadValueSafe(out byte kind);
                r.ReadValueSafe(out bool forward);
                r.ReadValueSafe(out int slot);
                Execute(kind, forward, slot);
            });
            LethalFlowPlugin.H.PatchAll(typeof(PossessedMasks));
            Active = true;
            LethalFlowPlugin.Log.LogInfo("Besessene Masken: aktiv.");
        }

        // ---------- Host → Spieler ----------
        internal static void Command(PlayerControllerB p, byte kind, bool forward = false, int slot = 0)
        {
            if (p == null) return;
            if (p == GameNetworkManager.Instance.localPlayerController) { Execute(kind, forward, slot); return; }
            Messages.SendToClient(p.actualClientId, "pm.cmd", 16, w => { w.WriteValueSafe(kind); w.WriteValueSafe(forward); w.WriteValueSafe(slot); });
        }

        // 0.82 (Wunsch): statt der fremden Lach-Sounds ein unheimliches Geräusch beim Aufsetzen und beim Platzwechsel.
        // Zuerst ein Stimmfetzen eines Mitspielers aus den Monster-Stimmen (nur was dieser PC selbst gehört hat), sonst
        // ein Geräusch des Geister-Mädchens aus dem Spiel (Atmen / Anstarren). Das Aufsetz-Geräusch der Maske spielt das Spiel selbst.
        private static void Eerie(AudioSource src)
        {
            if (src == null) return;
            AudioClip clip = null;
            try { if (MonsterVoices.Active) clip = MonsterVoices.TakeSample(); } catch { }
            if (clip == null)
            {
                FindGhostSounds();
                if (ghostSounds.Count > 0) clip = ghostSounds[Random.Range(0, ghostSounds.Count)];
            }
            if (clip != null) src.PlayOneShot(clip, 0.9f);
        }

        private static void FindGhostSounds()
        {
            if (ghostSounds.Count > 0 || StartOfRound.Instance == null) return;
            try
            {
                foreach (var lvl in StartOfRound.Instance.levels)
                {
                    if (lvl == null || lvl.Enemies == null) continue;
                    foreach (var e in lvl.Enemies)
                    {
                        var g = e?.enemyType?.enemyPrefab != null ? e.enemyType.enemyPrefab.GetComponent<DressGirlAI>() : null;
                        if (g == null) continue;
                        if (g.breathingSFX != null) ghostSounds.Add(g.breathingSFX);
                        if (g.appearStaringSFX != null) foreach (var c in g.appearStaringSFX) if (c != null) ghostSounds.Add(c);
                        if (ghostSounds.Count > 0) return;
                    }
                }
            }
            catch (System.Exception ex) { LethalFlowPlugin.Log.LogWarning("Besessene Masken: Geister-Geräusche nicht gefunden: " + ex.Message); }
        }

        private static void Execute(byte kind, bool forward, int slot)
        {
            var me = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
            if (me == null || me.isPlayerDead) return;
            switch (kind)
            {
                case 0:
                    if (me.currentlyHeldObjectServer is HauntedMaskItem m0)
                    {
                        if (Random.value >= 0.33f) Eerie(m0.maskAudio);
                        m0.ActivateItemRpc(true, true);
                        m0.ItemActivate(true);
                        Jarvis_Possessed = true;
                    }
                    break;
                case 1:
                    if (me.currentlyHeldObjectServer is HauntedMaskItem m1)
                    {
                        m1.ActivateItemRpc(false, false);
                        m1.ItemActivate(false, false);
                    }
                    break;
                case 2:
                    me.StartCoroutine(SlotSwitch(me, forward, slot));
                    break;
            }
        }

        /// <summary>Für Jarvis: die Maske hat sich schon einmal aufgesetzt.</summary>
        internal static bool Jarvis_Possessed;

        private static IEnumerator SlotSwitch(PlayerControllerB me, bool forward, int slot)
        {
            // 0.74: hält der Spieler gerade den Tab-Platz (currentItemSlot = 50), keinen Platzwechsel (vorher IndexOutOfRange)
            if (me.currentItemSlot < 0 || me.currentItemSlot >= me.ItemSlots.Length) yield break;
            var mask = slot >= 0 && slot < me.ItemSlots.Length ? me.ItemSlots[slot] as HauntedMaskItem : null;
            if (mask != null && Random.value >= 0.33f) Eerie(mask.maskAudio);
            var act = me.playerActions.FindAction("ActivateItem");
            var sw = me.playerActions.FindAction("SwitchItem");
            act?.Disable(); sw?.Disable();
            try
            {
                var held = me.ItemSlots[me.currentItemSlot];
                if (held != null && (held.isBeingUsed || me.activatingItem))
                {
                    held.UseItemOnClient(false);
                    yield return new WaitForEndOfFrame();
                }
                if (TwoHandedDrop && me.twoHanded)
                {
                    var h = me.currentlyHeldObject;
                    yield return me.StartCoroutine(me.waitToEndOfFrameToDiscard());
                    yield return new WaitForEndOfFrame();
                    if (h != null) h.EnableItemMeshes(true);
                }
                me.SwitchToItemSlot(me.NextItemSlot(forward));
                me.SwitchItemSlotsServerRpc(forward);
            }
            finally { act?.Enable(); sw?.Enable(); }
        }

        // ---------- Host: Zeitgeber ----------
        [HarmonyPatch(typeof(StartOfRound), "Start"), HarmonyPostfix]
        private static void SorStart(StartOfRound __instance)
        {
            if (!HostSync.IsHost) return;
            if (__instance.GetComponent<PossessedManager>() == null) __instance.gameObject.AddComponent<PossessedManager>();
            Register();
        }

        [HarmonyPatch(typeof(Terminal), "Start"), HarmonyPostfix]
        private static void TermStart(Terminal __instance)
        {
            terminal = __instance;
            if (HostSync.IsHost) Register();
        }

        private static void Register()
        {
            if (registered || terminal == null || StartOfRound.Instance == null) return;
            registered = true;
            var items = StartOfRound.Instance.allItemsList.itemsList;
            var comedy = items.FirstOrDefault(i => i.itemName == "Comedy");
            var tragedy = items.FirstOrDefault(i => i.itemName == "Tragedy");
            foreach (var it in new[] { comedy, tragedy })
                if (it != null && spawnMode.Value != 0) { it.minValue = minValue.Value; it.maxValue = maxValue.Value; }
            if (spawnMode.Value == 0 || spawnMode.Value == 3) return;
            foreach (var lvl in terminal.moonsCatalogueList)
            {
                int r = Mathf.Clamp(Mathf.RoundToInt(rarity.Value + (scaling.Value ? scalingMul.Value * lvl.maxTotalScrapValue / 100f : 0f)), 0, 100);
                Set(comedy, r, lvl); Set(tragedy, r, lvl);
            }
        }

        private static void Set(Item item, int r, SelectableLevel lvl)
        {
            if (item == null) return;
            var entry = new SpawnableItemWithRarity(item, r);
            int idx = lvl.spawnableScrap.FindIndex(s => s.spawnableItem != null && s.spawnableItem.itemName == item.itemName);
            if (idx != -1) lvl.spawnableScrap[idx] = entry;
            else if (spawnMode.Value == 2) lvl.spawnableScrap.Add(entry);
        }

        [HarmonyPatch(typeof(GameNetworkManager), "StartDisconnect"), HarmonyPostfix]
        private static void Left() { registered = false; Jarvis_Possessed = false; }

        // ---------- Ablegen / Benutzen sperren ----------
        private static int Count(PlayerControllerB p) => p.ItemSlots.Count(i => i != null);

        [HarmonyPatch(typeof(PlayerControllerB), "Discard_performed"), HarmonyPrefix, HarmonyPriority(800)]
        private static bool NoDiscard()
        {
            var me = StartOfRound.Instance != null ? StartOfRound.Instance.localPlayerController : null;
            return !(me != null && InLevel && IsHaunted(me.currentlyHeldObjectServer) && Count(me) < DropSlots);
        }

        [HarmonyPatch(typeof(PlayerControllerB), "Interact_performed"), HarmonyPrefix, HarmonyPriority(800)]
        private static bool NoInteract()
        {
            var me = StartOfRound.Instance != null ? StartOfRound.Instance.localPlayerController : null;
            return !(me != null && InLevel && IsHaunted(me.currentlyHeldObjectServer) && (me.activatingItem || Count(me) < DropSlots));
        }

        internal static bool SwitchOn => switchSlots.Value;
        internal static bool PossessOn => possession.Value;
    }

    /// <summary>Host: geht reihum durch die Spieler und schickt Platzwechsel/Besessenheit (wie ServerManager im Original).</summary>
    internal class PossessedManager : MonoBehaviour
    {
        private class Props
        {
            public float switchIn, possessIn, unpossessIn, dSwitch, dPossess, dHold;
            public bool possessing;
            public Props()
            {
                switchIn = Random.Range(PossessedMasks.minSwitch.Value, PossessedMasks.maxSwitch.Value) + PossessedMasks.startSwitch.Value;
                possessIn = Random.Range(PossessedMasks.minPossess.Value, PossessedMasks.maxPossess.Value) + PossessedMasks.startPossess.Value;
            }
            public void NextSwitch()
            {
                dSwitch += PossessedMasks.deltaSwitch.Value;
                switchIn = Mathf.Max(Random.Range(PossessedMasks.minSwitch.Value - dSwitch, PossessedMasks.maxSwitch.Value - dSwitch), PossessedMasks.floorSwitch.Value);
            }
            public void NextPossess()
            {
                dPossess += PossessedMasks.deltaPossess.Value;
                possessIn = Mathf.Max(Random.Range(PossessedMasks.minPossess.Value - dPossess, PossessedMasks.maxPossess.Value - dPossess), PossessedMasks.floorPossess.Value);
            }
            public void NextUnpossess()
            {
                dHold += PossessedMasks.deltaHold.Value;
                unpossessIn = Mathf.Min(Random.Range(PossessedMasks.minHold.Value + dHold, PossessedMasks.maxHold.Value + dHold), PossessedMasks.capHold.Value);
            }
        }

        private readonly Dictionary<PlayerControllerB, Props> props = new Dictionary<PlayerControllerB, Props>();
        private readonly List<PlayerControllerB> active = new List<PlayerControllerB>();
        private int index;
        private float avgFrame;
        private bool wasInLevel;

        private static bool Alive(PlayerControllerB p) => p != null && p.isPlayerControlled && !p.isPlayerDead;

        private void Update()
        {
            avgFrame = (avgFrame + Time.deltaTime) / 2f;
            bool inLevel = PossessedMasks.InLevel;
            if (inLevel && !wasInLevel)
            {
                active.Clear(); props.Clear(); index = 0;
                foreach (var p in StartOfRound.Instance.allPlayerScripts.Where(Alive)) { active.Add(p); props[p] = new Props(); }
            }
            wasInLevel = inLevel;
            if (!inLevel || active.Count == 0) { if (active.Count > 0) { active.Clear(); index = 0; } return; }
            if (index >= active.Count) index = 0;
            var pl = active[index];
            if (!Alive(pl)) { active.RemoveAt(index); index = 0; return; }
            Interval(pl);
            index = (index + 1) % active.Count;
        }

        private void Interval(PlayerControllerB p)
        {
            var (slot, forward) = Closest(p);
            if (slot == -1 || !props.TryGetValue(p, out var v)) return;
            float dt = avgFrame * active.Count;
            if (PossessedMasks.SwitchOn) v.switchIn -= dt;
            if (PossessedMasks.PossessOn) { v.possessIn -= dt; v.unpossessIn -= dt; }
            if (v.possessing && v.unpossessIn <= 0f)
            {
                v.NextPossess(); v.NextSwitch();
                PossessedMasks.Command(p, 1);
                v.possessing = false;
            }
            else if (slot == p.currentItemSlot && !v.possessing && v.possessIn <= 0f)
            {
                v.NextUnpossess();
                PossessedMasks.Command(p, 0);
                v.possessing = true;
            }
            else if (slot != p.currentItemSlot && p.currentItemSlot < p.ItemSlots.Length && !v.possessing && v.switchIn <= 0f)
            {
                v.NextSwitch();
                PossessedMasks.Command(p, 2, forward, slot);
            }
        }

        private static (int, bool) Closest(PlayerControllerB p)
        {
            int cur = p.currentItemSlot, n = p.ItemSlots.Length;
            for (int i = 0; i <= n / 2; i++)
            {
                int a = ((cur + i) % n + n) % n;
                if (PossessedMasks.IsHaunted(p.ItemSlots[a])) return (a, true);
                int b = ((cur - i) % n + n) % n;
                if (PossessedMasks.IsHaunted(p.ItemSlots[b])) return (b, false);
            }
            return (-1, false);
        }
    }
}
