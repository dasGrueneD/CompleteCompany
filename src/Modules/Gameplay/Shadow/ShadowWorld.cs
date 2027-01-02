// LethalFlow – Schattenwelt (1.6.0, Stufe 4 / gelbe Pyramide; später auch für ein Monster)
// Plan: analyse/prompt-schattenwelt-monster.md ("Weg 1"), Darius-Antworten analyse/schrott-stufe4-antworten.md.
// Keine eigene Karte: Jeder Spieler hat eine Welt-Nummer (0 = normal, 1 = Schattenwelt), der Host verteilt sie.
// Spieler anderer Welten sind unsichtbar und stumm (auch über Funk), Jarvis hat keine Verbindung zum Schiff.
// Das Bild ist seitenverkehrt über den Vanilla-Spiegelmodus (IngamePlayerSettings.flipCamera: Bild,
// Steuerung und Ton). Gelbe Pyramide: Haupteingang raus = Schattenwelt, Gebäude betreten = zurück,
// Notausgang = normaler Mond. Abflug in der Schattenwelt = zurückgelassen.
using System;
using System.Collections.Generic;
using GameNetcodeStuff;
using HarmonyLib;
using LethalFlow.Net;
using Unity.Netcode;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay.Shadow
{
    internal static class ShadowWorld
    {
        internal const string MsgReq = "shadow.req", MsgSet = "shadow.set";
        private static readonly Dictionary<int, byte> worlds = new Dictionary<int, byte>();
        private static PlayerControllerB Me => GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
        private static bool installed;

        internal static void Install()
        {
            if (installed) return;
            installed = true;
            var h = LethalFlowPlugin.H;
            h.Patch(AccessTools.Method(typeof(EntranceTeleport), nameof(EntranceTeleport.TeleportPlayer)), postfix: new HarmonyMethod(typeof(ShadowWorld), nameof(AfterEntrance)));
            h.Patch(AccessTools.Method(typeof(ElevatorAnimationEvents), nameof(ElevatorAnimationEvents.ElevatorFullyRunning)), prefix: new HarmonyMethod(typeof(ShadowWorld), nameof(ShipGone)));
            ShadowScene.Install(h);
            ShadowPortals.Install();
            ShadowEnemies.Install(h);
            h.Patch(AccessTools.Method(typeof(StartOfRound), "EndOfGame"), prefix: new HarmonyMethod(typeof(ShadowWorld), nameof(ClearAll)));
            h.Patch(AccessTools.Method(typeof(HUDManager), "Update"), postfix: new HarmonyMethod(typeof(ShadowWorld), nameof(Tick)));
            Messages.OnHost(MsgReq, (sender, r) => { r.ReadValueSafe(out int idx); r.ReadValueSafe(out byte w); HostSet(idx, w); });
            Messages.On(MsgSet, r => { r.ReadValueSafe(out int idx); r.ReadValueSafe(out byte w); Apply(idx, w); });
            Messages.OnReset += ClearAll;
            LethalFlowPlugin.Log.LogInfo("Schattenwelt: bereit.");
        }

        // ---------- Abfragen ----------
        internal static byte World(PlayerControllerB p) => p != null && worlds.TryGetValue((int)p.playerClientId, out var w) ? w : (byte)0;
        internal static bool Any => worlds.Count > 0;
        internal static bool InShadow(PlayerControllerB p) => p != null && !p.isPlayerDead && World(p) != 0;
        /// <summary>a und b sind lebendig und in verschiedenen Welten (sehen und hören sich nicht).</summary>
        internal static bool Separated(PlayerControllerB a, PlayerControllerB b) =>
            a != null && b != null && a != b && !a.isPlayerDead && !b.isPlayerDead && World(a) != World(b);

        // ---------- Setzen ----------
        /// <summary>Eigenen Spieler in eine Welt schicken (geht über den Host).</summary>
        internal static void Request(PlayerControllerB p, byte w)
        {
            if (p == null || World(p) == w) return;
            int idx = (int)p.playerClientId;
            if (HostSync.IsHost) HostSet(idx, w);
            else { Apply(idx, w); Messages.SendToHost(MsgReq, 8, x => { x.WriteValueSafe(idx); x.WriteValueSafe(w); }); }
        }

        private static void HostSet(int idx, byte w)
        {
            bool first = worlds.Count == 0;
            if (w != 0) ShadowPortals.HostPlace();
            Apply(idx, w);
            if (w != 0) ShadowEnemies.HostGiant(first); else ShadowEnemies.HostLeft(idx);
            Messages.SendToClients(MsgSet, 8, x => { x.WriteValueSafe(idx); x.WriteValueSafe(w); });
        }

        private static void Apply(int idx, byte w)
        {
            if (w == 0) worlds.Remove(idx); else worlds[idx] = w;
            ShadowEnemies.Refresh();
            var all = StartOfRound.Instance != null ? StartOfRound.Instance.allPlayerScripts : null;
            string name = all != null && idx >= 0 && idx < all.Length && all[idx] != null ? all[idx].playerUsername : "#" + idx;
            LethalFlowPlugin.Log.LogInfo($"Schattenwelt: {name} ist jetzt in Welt {w}.");
        }

        // ---------- Eigene Wirkung (Spiegel) ----------
        private static bool flipOn, flipBefore;
        private static void Local(bool on)
        {
            if (on == flipOn) return;
            flipOn = on;
            var s = IngamePlayerSettings.Instance;
            if (s != null) try
            {
                if (on) { flipBefore = s.flipCamera; s.flipCamera = true; }
                else s.flipCamera = flipBefore;
                if (HUDManager.Instance != null) HUDManager.Instance.SetPlayerScreenFlip(s.flipCamera);
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Schattenwelt Spiegel: " + e.Message); }
            LethalFlowPlugin.Log.LogInfo("Schattenwelt: eigene Sicht " + (on ? "gespiegelt." : "wieder normal."));
            ShadowScene.Set(on);
            if (on) Entered?.Invoke();
        }

        private static void Tick()
        {
            var me = Me;
            if (me == null) return;
            // Tot oder auf anderem Weg im Gebäude (Rückwärts-Teleporter) oder vom Schiffs-Teleporter geholt = zurück in die normale Welt
            bool beaming = me.shipTeleporterId == 1;
            if (World(me) != 0 && (me.isPlayerDead || me.isInsideFactory || (wasBeaming && !beaming))) Request(me, 0);
            wasBeaming = beaming;
            Local(InShadow(me));
            if (flipOn) ShadowScene.Tick(me);
            ShadowPortals.Tick(me, flipOn);
            ShadowEnemies.Tick(me);
        }
        private static bool wasBeaming;
        /// <summary>Eigener Spieler hat die Schattenwelt gerade betreten.</summary>
        internal static Action Entered;

        // ---------- Auslöser gelbe Pyramide ----------
        internal static Func<PlayerControllerB, bool> CarriesYellow = p => false;

        private static void AfterEntrance(EntranceTeleport __instance)
        {
            var me = Me;
            if (me == null || me.isPlayerDead) return;
            try
            {
                if (__instance.isEntranceToBuilding) { if (InShadow(me)) Request(me, 0); return; }   // Gebäude betreten = zurück
                if ((__instance.entranceId == 0 || __instance.entranceId == Green.GreenBuilding.MainId) && !me.isInsideFactory && CarriesYellow(me)) Request(me, 1);                // Haupteingang raus
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Schattenwelt Eingang: " + e.Message); }
        }

        // ---------- Rundenende ----------
        // Vanilla entscheidet genau hier, wer zurückbleibt (Schiff ist oben). In der Schattenwelt zählt man nie als im Schiff.
        private static void ShipGone()
        {
            var me = Me;
            if (me == null || !InShadow(me)) return;
            LethalFlowPlugin.Log.LogInfo("Schattenwelt: Schiff ist weg, eigener Spieler bleibt zurück.");
            me.isInElevator = false;
            me.isInHangarShipRoom = false;
        }

        private static void ClearAll()
        {
            if (worlds.Count > 0) LethalFlowPlugin.Log.LogInfo("Schattenwelt: alle zurück in Welt 0.");
            worlds.Clear();
            Local(false);
            ShadowPortals.Clear();
            ShadowEnemies.Clear();
        }
    }
}
