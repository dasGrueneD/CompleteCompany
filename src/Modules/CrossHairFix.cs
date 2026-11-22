// Modul 4: CrossHair ohne Reflection
//
// Problem: CrossHair prüft jeden Frame ~10 Spielerzustände (isWalking, isSprinting, …). Jede Prüfung
// sucht das Feld per Reflection neu (GetType().GetField(name)) und verpackt den Wert in ein Objekt (Boxing).
// → 0,13 ms/Frame und ständiger Müll für den GC – für ein Fadenkreuz.
//
// Lösung: Pro Feld einmal einen schnellen, typisierten Zugriff (FieldRef) erzeugen und wiederverwenden.

using System;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace LethalFlow.Modules
{
    internal static class CrossHairFix
    {
        private sealed class Entry
        {
            public object Player;
            public AccessTools.FieldRef<object, bool> Getter;
            public bool Target;
            public bool Valid;
        }

        private static readonly ConditionalWeakTable<object, Entry> Cache = new ConditionalWeakTable<object, Entry>();
        private static Type playerType;
        private static AccessTools.FieldRef<object, string> fieldName;
        private static AccessTools.FieldRef<object, object> targetValue;
        private static AccessTools.FieldRef<object, object> accessor;

        internal static void Install()
        {
            var hookType = AccessTools.TypeByName("CrossHair.Patches.TargetFieldHook");
            if (hookType == null) { LethalFlowPlugin.Log.LogInfo("CrossHair nicht installiert – Modul übersprungen."); return; }
            if (!LethalFlowPlugin.Enabled("CrossHair ohne Reflection", "Ersetzt CrossHairs Reflection-Abfragen pro Frame durch schnelle direkte Feldzugriffe.")) return;

            playerType = AccessTools.TypeByName("GameNetcodeStuff.PlayerControllerB");
            fieldName = AccessTools.FieldRefAccess<string>(hookType, "fieldName");
            targetValue = AccessTools.FieldRefAccess<object>(hookType, "targetValue");
            accessor = AccessTools.FieldRefAccess<object>(hookType, "field");

            LethalFlowPlugin.H.Patch(AccessTools.Method(hookType, "GetState"), prefix: new HarmonyMethod(typeof(CrossHairFix), nameof(GetStatePrefix)));
            LethalFlowPlugin.Log.LogInfo("CrossHair: schnelle Feldzugriffe aktiv.");
        }

        public static bool GetStatePrefix(object __instance, ref bool __result)
        {
            var e = Cache.GetValue(__instance, Build);
            if (!e.Valid || e.Player == null) return true; // unbekannter Fall → Original
            __result = e.Getter(e.Player) == e.Target;
            return false;
        }

        private static Entry Build(object hook)
        {
            var e = new Entry();
            try
            {
                if (!(targetValue(hook) is bool b)) return e;
                var acc = accessor(hook);
                e.Player = acc == null ? null : Traverse.Create(acc).Field("_instance").GetValue();
                e.Getter = AccessTools.FieldRefAccess<bool>(playerType, fieldName(hook));
                e.Target = b;
                e.Valid = e.Player != null && e.Getter != null;
            }
            catch (Exception ex)
            {
                LethalFlowPlugin.Log.LogDebug($"CrossHair: Feld '{SafeName(hook)}' bleibt beim Original: {ex.Message}");
            }
            return e;
        }

        private static string SafeName(object hook) { try { return fieldName(hook); } catch { return "?"; } }
    }
}
