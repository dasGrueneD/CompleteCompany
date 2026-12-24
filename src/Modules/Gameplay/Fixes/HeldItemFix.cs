// Schwebende Teile (1.7.3): eine Taschenlampe hing vor der Figur in der Luft, obwohl sie niemand in der Hand hatte.
//
// Ein Teil folgt der Hand, solange parentObject auf den Hand-Punkt eines Spielers zeigt. Hat der Spieler es laut Spiel nicht
// mehr in der Hand, bleibt es ohne diesen Fix sichtbar vor ihm hängen. Der bekannte Auslöser (Fäuste hoch mit einem Teil aus
// dem Tab-Platz in der Hand) ist in Fists behoben; hier ist das Netz für alles andere (verlorene Nachricht, Tod beim
// Aufheben, Fehler im Skript eines anderen Mods).
//
//  - Alle 1,5 s nachsehen; erst beim zweiten Mal hintereinander eingreifen, damit laufende Bewegungen nicht stören.
//  - Teil steckt noch in einem Platz des Spielers → unsichtbar machen wie eingesteckt.
//  - Teil steckt in keinem Platz → loslassen, es fällt zu Boden.
//  - Rein lokal: jeder PC räumt nur sein eigenes Bild auf, es geht keine Nachricht raus.
//  - Wirft ein Teil beim Ablegen einen Fehler, werden die übrigen Teile trotzdem abgelegt.

using System;
using System.Collections.Generic;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Gameplay.Fixes
{
    internal static class HeldItemFix
    {
        private static readonly HashSet<GrabbableObject> suspects = new HashSet<GrabbableObject>();
        private static readonly HashSet<GrabbableObject> found = new HashSet<GrabbableObject>();
        private static float next;

        internal static void Install()
        {
            var t = typeof(HeldItemFix);
            var h = LethalFlowPlugin.H;
            h.Patch(AccessTools.Method(typeof(StartOfRound), "LateUpdate"), postfix: new HarmonyMethod(t, nameof(Check)));
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), "DropHeldItem"), finalizer: new HarmonyMethod(t, nameof(DropFailed)));
            Net.Messages.OnReset += () => { suspects.Clear(); found.Clear(); };
            LethalFlowPlugin.Log.LogInfo("Schwebende Teile: aktiv.");
        }

        public static Exception DropFailed(Exception __exception, GrabbableObject dropItem)
        {
            if (__exception != null)
                LethalFlowPlugin.Log.LogWarning($"Schwebende Teile: {(dropItem != null ? dropItem.name : "Teil")} ließ sich nicht sauber ablegen, die übrigen werden trotzdem abgelegt: {__exception}");
            return null;
        }

        public static void Check(StartOfRound __instance)
        {
            if (Time.unscaledTime < next) return;
            next = Time.unscaledTime + 1.5f;
            try
            {
                found.Clear();
                foreach (var g in Object.FindObjectsByType<GrabbableObject>(FindObjectsSortMode.None))
                {
                    if (g.parentObject == null || g.isPocketed || g.isHeldByEnemy) continue;
                    var p = Holder(__instance, g.parentObject);
                    if (p == null || p.currentlyHeldObjectServer == g || p.isGrabbingObjectAnimation || p.throwingObject) continue;
                    found.Add(g);
                    if (suspects.Contains(g)) { Repair(__instance, p, g); found.Remove(g); }
                }
                suspects.Clear();
                suspects.UnionWith(found);
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Schwebende Teile: " + e.Message); suspects.Clear(); }
        }

        private static PlayerControllerB Holder(StartOfRound sor, Transform hand)
        {
            foreach (var p in sor.allPlayerScripts)
                if (p != null && (hand == p.localItemHolder || hand == p.serverItemHolder)) return p;
            return null;
        }

        private static void Repair(StartOfRound sor, PlayerControllerB p, GrabbableObject g)
        {
            bool inSlot = p.ItemOnlySlot == g || Array.IndexOf(p.ItemSlots, g) >= 0;
            LethalFlowPlugin.Log.LogWarning($"Schwebende Teile: {g.name} hing vor Spieler {p.playerClientId} (eigener={p.IsOwner}, tot={p.isPlayerDead}, Platz={p.currentItemSlot}, Tab={p.ItemOnlySlot == g}, "
                + $"Fäuste={(p.IsOwner && Ideas.Fists.Up)}, in der Hand={(p.currentlyHeldObjectServer != null ? p.currentlyHeldObjectServer.name : "nichts")}) → {(inSlot ? "eingesteckt" : "losgelassen")}.");
            if (inSlot && !p.isPlayerDead)
            {
                g.playerHeldBy = p;
                g.PocketItem();
                return;
            }
            g.parentObject = null;
            g.heldByPlayerOnServer = false;
            g.isHeld = false;
            g.isPocketed = false;
            g.playerHeldBy = null;
            bool ship = sor.shipBounds != null && sor.shipBounds.bounds.Contains(g.transform.position);
            g.transform.SetParent(ship ? sor.elevatorTransform : sor.propsContainer, true);
            g.transform.localScale = g.originalScale;
            g.EnablePhysics(true);
            g.EnableItemMeshes(true);
            g.startFallingPosition = g.transform.localPosition;
            g.FallToGround();
        }
    }
}
