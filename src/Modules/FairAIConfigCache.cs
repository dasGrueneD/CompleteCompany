// Modul 2: FairAI Config-Cache
//
// Problem: FairAI fragt Einstellungen über Plugin.Can()/CanMob() ab. Jede Abfrage läuft über ALLE
// ~250 Config-Einträge und baut für jeden mehrere neue Strings (ToUpper, Split, Join, StringBuilder).
// Das passiert jeden Frame in StartOfRound.Update, pro Geschütz in Turret.Update, pro Mine usw.
// → 0,5 ms/Frame schon solo, wächst mit Geschützen/Minen (Late Game!) und erzeugt viel Müll für den GC.
//
// Lösung: Ergebnisse zwischenspeichern. Der Cache wird geleert, wenn sich FairAIs Config ändert
// (LethalConfig im Spiel, Reload) und bei jedem Rundenstart (FairAI legt dann neue Einträge an).

using System;
using System.Collections.Generic;
using BepInEx.Bootstrap;
using HarmonyLib;

namespace LethalFlow.Modules
{
    internal static class FairAIConfigCache
    {
        private static readonly Dictionary<string, bool> Can = new Dictionary<string, bool>();
        private static readonly Dictionary<(string, string, string), bool> CanMob = new Dictionary<(string, string, string), bool>();
        private static readonly Dictionary<(string, string), bool> Bools = new Dictionary<(string, string), bool>();
        private static readonly Dictionary<(string, string), int> Ints = new Dictionary<(string, string), int>();
        private static readonly Dictionary<(string, string), float> Floats = new Dictionary<(string, string), float>();

        internal static void Install()
        {
            if (!Chainloader.PluginInfos.TryGetValue("GoldenKitten.FairAI", out var info)) { LethalFlowPlugin.Log.LogInfo("FairAI nicht installiert – Cache-Modul übersprungen."); return; }
            if (!LethalFlowPlugin.Enabled("FairAI Config-Cache", "Speichert FairAIs Einstellungsabfragen zwischen statt jedes Mal alle Config-Einträge zu durchsuchen.")) return;

            var t = AccessTools.TypeByName("FairAI.Plugin");
            if (t == null) { LethalFlowPlugin.Log.LogWarning("FairAI: Typ FairAI.Plugin nicht gefunden – Modul aus."); return; }

            Patch(t, "Can", new[] { typeof(string) }, nameof(CanPre), nameof(CanPost));
            Patch(t, "CanMob", new[] { typeof(string), typeof(string), typeof(string) }, nameof(CanMobPre), nameof(CanMobPost));
            Patch(t, "GetBool", new[] { typeof(string), typeof(string) }, nameof(BoolPre), nameof(BoolPost));
            Patch(t, "GetInt", new[] { typeof(string), typeof(string) }, nameof(IntPre), nameof(IntPost));
            Patch(t, "GetFloat", new[] { typeof(string), typeof(string) }, nameof(FloatPre), nameof(FloatPost));

            var cfg = info.Instance?.Config;
            if (cfg != null)
            {
                cfg.SettingChanged += (_, __) => Clear();
                cfg.ConfigReloaded += (_, __) => Clear();
            }
            foreach (var m in new[] { "Start", "StartGame" })
            {
                var target = AccessTools.Method(AccessTools.TypeByName("StartOfRound"), m);
                if (target != null) LethalFlowPlugin.H.Patch(target, postfix: new HarmonyMethod(typeof(FairAIConfigCache), nameof(Clear)) { priority = Priority.Last });
            }
            LethalFlowPlugin.Log.LogInfo("FairAI: Config-Cache aktiv.");
        }

        private static void Patch(Type t, string name, Type[] args, string pre, string post)
        {
            var m = AccessTools.Method(t, name, args);
            if (m == null) { LethalFlowPlugin.Log.LogWarning($"FairAI: Methode {name} nicht gefunden – wird nicht gecacht."); return; }
            LethalFlowPlugin.H.Patch(m,
                prefix: new HarmonyMethod(typeof(FairAIConfigCache), pre) { priority = Priority.First },
                postfix: new HarmonyMethod(typeof(FairAIConfigCache), post));
        }

        public static void Clear()
        {
            Can.Clear(); CanMob.Clear(); Bools.Clear(); Ints.Clear(); Floats.Clear();
        }

        // Prefix: Treffer im Cache → Original überspringen. Postfix: Ergebnis merken.
        public static bool CanPre(string __0, ref bool __result) => !(__0 != null && Can.TryGetValue(__0, out __result));
        public static void CanPost(string __0, bool __result) { if (__0 != null) Can[__0] = __result; }

        public static bool CanMobPre(string __0, string __1, string __2, ref bool __result) => !CanMob.TryGetValue((__0, __1, __2), out __result);
        public static void CanMobPost(string __0, string __1, string __2, bool __result) => CanMob[(__0, __1, __2)] = __result;

        public static bool BoolPre(string __0, string __1, ref bool __result) => !Bools.TryGetValue((__0, __1), out __result);
        public static void BoolPost(string __0, string __1, bool __result) => Bools[(__0, __1)] = __result;

        public static bool IntPre(string __0, string __1, ref int __result) => !Ints.TryGetValue((__0, __1), out __result);
        public static void IntPost(string __0, string __1, int __result) => Ints[(__0, __1)] = __result;

        public static bool FloatPre(string __0, string __1, ref float __result) => !Floats.TryGetValue((__0, __1), out __result);
        public static void FloatPost(string __0, string __1, float __result) => Floats[(__0, __1)] = __result;
    }
}
