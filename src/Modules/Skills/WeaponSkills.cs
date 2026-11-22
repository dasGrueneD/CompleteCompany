// Skill-Tree, Ast Ausrüstung: Waffen-Schaden (eigener Code, 0.69).
// Schießeisen (NEU-4, Revolver) und Das ist ne Knarre! (NEU-7, Gewehr): Schaden an Monstern 1 → 2 / 3 / 5 (Faktor auf den eingestellten Schaden).
// Flotte Flinte (NEU-5, Schrotflinte): 1 → 2,5 / 4 / 6. Vanilla-Schrotflinte: Faktor auf die Trefferkraft, nur Schüsse des eigenen Spielers.
// Nur Monster, nicht Mitspieler.

using HarmonyLib;
using UnityEngine;

namespace LethalFlow.Modules.Skills
{
    internal static class WeaponSkills
    {
        private static bool inShot;   // gerade schießt die eigene Schrotflinte

        internal static float Mult(string id)
        {
            if (!Skills.Active) return 1f;
            switch (id)
            {
                case "NEU-5": return Skills.Value(id, 1f, 2.5f, 4f, 6f);
                default: return Skills.Value(id, 1f, 2f, 3f, 5f);
            }
        }

        internal static void Install()
        {
            var h = LethalFlowPlugin.H;
            h.Patch(AccessTools.Method(typeof(ShotgunItem), nameof(ShotgunItem.ShootGun)), prefix: new HarmonyMethod(typeof(WeaponSkills), nameof(ShotStart)), finalizer: new HarmonyMethod(typeof(WeaponSkills), nameof(ShotEnd)));
            h.Patch(AccessTools.Method(typeof(EnemyAICollisionDetect), "IHittable.Hit") ?? AccessTools.Method(typeof(EnemyAICollisionDetect), "Hit"),
                prefix: new HarmonyMethod(typeof(WeaponSkills), nameof(EnemyHit)));
            foreach (var id in new[] { "NEU-4", "NEU-5", "NEU-7" }) SkillLogic.MarkDone(id);
        }

        public static void ShotStart(ShotgunItem __instance)
        {
            inShot = __instance.playerHeldBy != null && __instance.playerHeldBy == GameNetworkManager.Instance?.localPlayerController;
        }
        public static System.Exception ShotEnd(System.Exception __exception) { inShot = false; return __exception; }

        public static void EnemyHit(ref int force)
        {
            if (!inShot || !Skills.Active) return;
            force = Mathf.Max(1, Mathf.RoundToInt(force * Mult("NEU-5")));
        }
    }
}
