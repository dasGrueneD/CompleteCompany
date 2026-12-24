// Hortkäfer-Fehlerflut (1.7.4): "Hoarder bug: my held item is null when attempting to drop it!!" bis über 1000x in einer Runde.
//
// Ursache: Beim Jagd-Auftrag ("Bug Mafia", "Blunderbug", "Stabbin' Bros") darf der Käfer seine Waffe nicht fallen lassen.
// Gesperrt war beim Host aber nur DropItem. Der Käfer behielt das Teil, DoAIInterval wollte es bei jedem KI-Schritt wieder
// ablegen und schickte jedes Mal die Ablegen-Nachricht. Die Mitspieler legten es einmal ab (Waffe lag am Boden statt in der
// Käferhand) und meldeten danach bei jeder weiteren Nachricht den Fehler.
//
// Lösung:
//  - Host/Besitzer: schon DropItemAndCallDropRPC sperren – dann geht gar keine Nachricht raus.
//  - Alle: kommt trotzdem eine Ablegen-Nachricht ohne gehaltenes Teil an (Host mit älterer Version), wird sie still
//    übersprungen und nur einmal je Käfer gemeldet.
//  - Alle: Teile, die es nicht mehr gibt (verkauft, gelöscht), aus der Hand und aus der gemeinsamen Käfer-Liste nehmen.
//    Das Spiel greift sonst jedes Mal ins Leere und die Käfer-KI bleibt stehen.
//  - Lässt ein Auftrags-Käfer seine Waffe fallen (Tod), wird sie wieder ein normales Teil. Der Auftrag stellt sie beim Host auf
//    "vom Gegner gehalten" und die Schrotflinte auf "nicht greifbar", das Spiel setzt beides beim Käfer nie zurück.

using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay.Fixes
{
    internal static class HoarderBugFix
    {
        private static readonly AccessTools.FieldRef<HoarderBugAI, bool> sending = AccessTools.FieldRefAccess<HoarderBugAI, bool>("sendingGrabOrDropRPC");
        private static readonly HashSet<int> reported = new HashSet<int>();
        private static readonly System.Predicate<HoarderBugItem> gone = x => x == null || x.itemGrabbableObject == null;

        internal static void Install()
        {
            var t = typeof(HoarderBugFix);
            var h = LethalFlowPlugin.H;
            h.Patch(AccessTools.Method(typeof(HoarderBugAI), "DropItemAndCallDropRPC"), prefix: new HarmonyMethod(t, nameof(BeforeDropAndSend)));
            h.Patch(AccessTools.Method(typeof(HoarderBugAI), "DropItem"), prefix: new HarmonyMethod(t, nameof(BeforeDrop)), postfix: new HarmonyMethod(t, nameof(AfterDrop)));
            // Update deckt Host und Mitspieler ab, DoAIInterval läuft daraus; GrabItem und KillEnemy kommen als Nachricht dazwischen
            foreach (var m in new[] { "Update", "GrabItem", "KillEnemy" })
                h.Patch(AccessTools.Method(typeof(HoarderBugAI), m), prefix: new HarmonyMethod(t, nameof(Clean)));
            Net.Messages.OnReset += reported.Clear;
            LethalFlowPlugin.Log.LogInfo("Hortkäfer-Fix: aktiv.");
        }

        public static void Clean(HoarderBugAI __instance)
        {
            if (__instance.heldItem != null && __instance.heldItem.itemGrabbableObject == null)
            {
                __instance.heldItem = null;
                Report(__instance, "gehaltenes Teil gibt es nicht mehr, Hand geleert");
            }
            if (HoarderBugAI.HoarderBugItems.Count > 0) HoarderBugAI.HoarderBugItems.RemoveAll(gone);
        }

        public static bool BeforeDropAndSend(HoarderBugAI __instance)
        {
            if (!Ext.Huntdown.Patches.HoarderBugAIPatch.KeepsItem(__instance)) return true;
            __instance.targetItem = null;
            return false;
        }

        public static bool BeforeDrop(HoarderBugAI __instance, out GrabbableObject __state)
        {
            __state = __instance.heldItem?.itemGrabbableObject;
            if (sending(__instance) || __instance.heldItem != null) return true;   // sending = eigene Nachricht kommt zurück, das Spiel setzt nur den Merker zurück
            Report(__instance, "sollte ein Teil ablegen, hält aber keins (übersprungen)");
            return false;
        }

        public static void AfterDrop(HoarderBugAI __instance, GrabbableObject __state)
        {
            if (__state == null || __instance.heldItem != null || !__state.isHeldByEnemy) return;   // noch in der Hand, oder ein gewöhnliches Teil
            __state.isHeldByEnemy = false;
            __state.grabbable = true;
        }

        private static void Report(HoarderBugAI bug, string what)
        {
            if (reported.Add(bug.GetInstanceID())) LethalFlowPlugin.Log.LogInfo($"Hortkäfer-Fix: {bug.name} {what}. Weitere Fälle bei diesem Käfer werden nicht gemeldet.");
        }
    }
}
