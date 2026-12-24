// Skill-Tree, Ast Körper: Wirkungen ohne eigenes Modul (eigener Code, 0.69).
// Ausdauer/Tempo/Sprung/Leiter/Poseidon stehen in Gameplay/Stamina.cs, Schiffsruhe in Gameplay/Regeneration.cs,
// Fäuste in Gameplay/Ideas/Fists.cs. Hier: Harte Knochen (KOE-9), Taucherlunge (KOE-10), Wundversorgung (KOE-8), Geerdet (KOE-14, 0.81).
// Alles nur für den eigenen Spieler (jeder PC rechnet seinen Spieler, wie Vanilla).

using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;

namespace LethalFlow.Modules.Skills
{
    internal static class BodySkills
    {
        private static bool wounded;        // Wundversorgung: war kritisch, heilt bis zur Grenze weiter
        private static float healTimer;

        internal static void Install()
        {
            var h = LethalFlowPlugin.H;
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), nameof(PlayerControllerB.DamagePlayer)), prefix: new HarmonyMethod(typeof(BodySkills), nameof(FallDamage)));
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), "SetFaceUnderwaterFilters"), postfix: new HarmonyMethod(typeof(BodySkills), nameof(Air)));
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), "LateUpdate"), postfix: new HarmonyMethod(typeof(BodySkills), nameof(SelfHeal)));
            // 0.81 Geerdet: Blitz = Landmine.SpawnExplosion innerhalb von StormyWeather.LightningStrike (Tötung/Schaden nur beim Besitzer)
            h.Patch(AccessTools.Method(typeof(StormyWeather), nameof(StormyWeather.LightningStrike)), prefix: new HarmonyMethod(typeof(BodySkills), nameof(StrikeStart)), finalizer: new HarmonyMethod(typeof(BodySkills), nameof(StrikeEnd)));
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), nameof(PlayerControllerB.KillPlayer)), prefix: new HarmonyMethod(typeof(BodySkills), nameof(NoLightningKill)) { priority = Priority.First });
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), nameof(PlayerControllerB.DamagePlayer)), prefix: new HarmonyMethod(typeof(BodySkills), nameof(NoLightningDamage)) { priority = Priority.First });
            foreach (var id in new[] { "KOE-0", "KOE-1", "KOE-2", "KOE-3", "KOE-4", "KOE-5", "KOE-6", "KOE-7", "KOE-8", "KOE-9", "KOE-10", "KOE-11", "KOE-12", "KOE-13", "KOE-14", "NEU-3" })
                SkillLogic.MarkDone(id);
        }

        private static bool Mine(PlayerControllerB p) => p != null && p.IsOwner && p.isPlayerControlled && p == GameNetworkManager.Instance?.localPlayerController;

        // Harte Knochen: Fallschaden -15/-30/-45 %, St.3 Todessturz 100 → 90
        public static void FallDamage(PlayerControllerB __instance, ref int damageNumber, CauseOfDeath causeOfDeath)
        {
            if (causeOfDeath != CauseOfDeath.Gravity || !Skills.Active || !Mine(__instance)) return;
            int lv = Skills.Level("KOE-9");
            if (lv < 3 && damageNumber >= 100) { damageNumber = Mathf.Max(damageNumber, __instance.health); return; }   // Todessturz bleibt tödlich, auch mit Dickem Fell
            if (lv <= 0) return;
            if (lv >= 3 && damageNumber >= 100) { damageNumber = 90; return; }
            damageNumber = Mathf.Max(1, Mathf.RoundToInt(damageNumber * (1f - 0.15f * lv)));
        }

        // Geerdet (KOE-14): Blitze bei Gewitter töten/verletzen den eigenen Spieler nicht mehr
        private static bool inStrike;
        public static void StrikeStart() => inStrike = true;
        public static System.Exception StrikeEnd(System.Exception __exception) { inStrike = false; return __exception; }
        private static bool Grounded(PlayerControllerB p) => inStrike && Skills.Active && Mine(p) && Skills.Has("KOE-14");
        public static bool NoLightningKill(PlayerControllerB __instance, CauseOfDeath causeOfDeath)
        {
            if (causeOfDeath != CauseOfDeath.Blast || !Grounded(__instance)) return true;
            LethalFlowPlugin.Log.LogInfo("Geerdet: Blitz abgeleitet.");
            return false;
        }
        public static bool NoLightningDamage(PlayerControllerB __instance, CauseOfDeath causeOfDeath) => causeOfDeath != CauseOfDeath.Blast || !Grounded(__instance);

        // Taucherlunge: Vanilla ca. 12 s Luft (drowningTimer 1 → 0 in 12 s). St.1-3 = 15/25/40 s.
        public static void Air(PlayerControllerB __instance)
        {
            if (!Skills.Active || !Mine(__instance) || !__instance.isUnderwater || __instance.underwaterCollider == null || __instance.isPlayerDead) return;
            var sor = StartOfRound.Instance;
            if (sor == null || sor.drowningTimer >= 1f) return;
            if (!__instance.underwaterCollider.bounds.Contains(__instance.gameplayCamera.transform.position)) return;
            float secs = Skills.Value("KOE-10", 12f, 15f, 25f, 40f);
            if (secs <= 12f) return;
            // Vanilla zog Time.deltaTime/12 ab; davon den Anteil zurückgeben, der zu "secs" fehlt
            sor.drowningTimer += Time.deltaTime / 12f - Time.deltaTime / secs;
        }

        // Wundversorgung: Vanilla heilt kritisch Verletzte bis 20 HP. St.1-3 heilt weiter bis 30/35/40 HP (1 HP pro Sekunde), mit Dickem Fell (KOE-15) bis zum vollen Maximum.
        public static void SelfHeal(PlayerControllerB __instance)
        {
            if (!Mine(__instance) || __instance.isPlayerDead) { if (__instance == GameNetworkManager.Instance?.localPlayerController) wounded = false; return; }
            if (__instance.health < 20) { wounded = true; return; }
            if (!wounded || !Skills.Active) return;
            int cap = Mathf.RoundToInt(Skills.Value("KOE-8", 20f, 30f, 35f, 40f));
            if (cap > 20 && Skills.Has(ThickSkin.Id)) cap = ThickSkin.Max(__instance);   // Dickes Fell: bis zum vollen Maximum (Entscheidung 10.12.)
            if (__instance.health >= cap) { wounded = false; return; }
            healTimer -= Time.deltaTime;
            if (healTimer > 0f) return;
            healTimer = 1f;
            __instance.health++;
            HUDManager.Instance?.UpdateHealthUI(__instance.health, false);
        }
    }
}
