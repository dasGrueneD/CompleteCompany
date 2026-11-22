// Gameplay-Modul: Größere Akkus (0.27, Idee von BiggeryBattery 1.0.2 von alexanderjoe; eigener Code, Vergleich 22.11.: 0 % gleiche Zeilen).
// Je höher der Wert, desto länger hält der Akku (Spiel-Wert "batteryUsage" = Sekunden für eine volle Ladung).
// Werte des HOSTS gelten für alle; ohne Host mit LethalFlow gelten die Vanilla-Werte.
// Anders als das Original: Werte werden schon beim Spawnen/Aufheben gesetzt (nicht erst beim Einschalten),
// damit auch der Akku-Balken im HUD und Jarvis "Akku?" von Anfang an stimmen.

using HarmonyLib;
using LethalFlow.Net;

namespace LethalFlow.Modules.Gameplay.LateGame
{
    internal static class Batteries
    {
        private const string Sec = "Akkus";

        private static void Reg(string key, float def, float vanilla, string what)
        {
            var e = LethalFlowPlugin.Cfg.Bind(Sec, key, def, $"[Host] Sekunden Laufzeit mit vollem Akku: {what} (Vanilla {vanilla}).");
            HostSync.Register("akku." + key, () => e.Value, vanilla);
        }
        private static float V(string key)
        {
            // 0.69 Skill-Tree (Ast Ausrüstung): Vanilla-Laufzeit, die Skills verlängern sie. Gilt für den Besitzer des Geräts
            // (nur dessen PC verbraucht Akku, Vanilla).
            if (Skills.Skills.Active)
            {
                int lamp = (Skills.Skills.Has("AUS-4.1") ? 1 : 0) + (Skills.Skills.Has("AUS-4.2") ? 1 : 0) + (Skills.Skills.Has("AUS-4.3") ? 1 : 0);
                switch (key)
                {
                    case "Taschenlampe": return new[] { 140f, 200f, 260f, 300f }[lamp];
                    case "Profi-Lampe": return new[] { 300f, 400f, 500f, 600f }[lamp];
                    case "Walkie-Talkie": return Skills.Skills.Has("AUS-5.1") ? 1500f : 820f;
                    case "Jetpack": return Skills.Skills.Level("AUS-5.2") >= 1 ? 140f : 60f;
                    case "Zap-Gun": return Skills.Skills.Level("AUS-5.2") >= 2 ? 66f : 22f;
                    case "Laserpointer": return Skills.Skills.Has("AUS-11.1") ? 450f : 300f;
                }
            }
            return HostSync.Get("akku." + key);
        }

        internal static void Install()
        {
            Reg("Taschenlampe", 300f, 140f, "Taschenlampe");
            Reg("Profi-Lampe", 600f, 300f, "Profi-Taschenlampe");
            Reg("Laserpointer", 450f, 300f, "Laserpointer");
            Reg("Walkie-Talkie", 1500f, 820f, "Walkie-Talkie");
            Reg("Jetpack", 140f, 60f, "Jetpack");
            Reg("Zap-Gun", 66f, 22f, "Zap-Gun");
            Reg("Boombox", 600f, 350f, "Boombox");

            var post = new HarmonyMethod(typeof(Batteries), nameof(Apply));
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(GrabbableObject), "Start"), postfix: post);
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(GrabbableObject), "EquipItem"), postfix: post);
            foreach (var t in new[] { typeof(FlashlightItem), typeof(WalkieTalkie), typeof(JetpackItem), typeof(PatcherTool), typeof(BoomboxItem) })
                LethalFlowPlugin.H.Patch(AccessTools.Method(t, "ItemActivate"), prefix: post);
            // 0.69: Laufzeit je Besitzer (Skill-Tree) → kurz vor dem Verbrauch im Update setzen
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(GrabbableObject), "Update"), prefix: new HarmonyMethod(typeof(Batteries), nameof(BeforeUpdate)));
            LethalFlowPlugin.Log.LogInfo("Akkus: aktiv.");
        }

        public static void BeforeUpdate(GrabbableObject __instance)
        {
            if (__instance.isBeingUsed && __instance.IsOwner && Skills.Skills.Active && __instance.itemProperties != null && __instance.itemProperties.requiresBattery) Apply(__instance);
        }

        public static void Apply(GrabbableObject __instance)
        {
            try
            {
                if (__instance == null || __instance.itemProperties == null || !__instance.itemProperties.requiresBattery) return;
                string key = null;
                switch (__instance)
                {
                    case FlashlightItem f: key = f.flashlightTypeID == 0 ? "Profi-Lampe" : f.flashlightTypeID == 2 ? "Laserpointer" : "Taschenlampe"; break;
                    case WalkieTalkie _: key = "Walkie-Talkie"; break;
                    case JetpackItem _: key = "Jetpack"; break;
                    case PatcherTool _: key = "Zap-Gun"; break;
                    case BoomboxItem _: key = "Boombox"; break;
                }
                if (key == null) return;
                float v = V(key);
                if (v >= 1f) __instance.itemProperties.batteryUsage = v;
            }
            catch { }
        }
    }
}
