// 0.82: Zwei kleine Monster-Einstellungen, die beim Entfernen von Meme-Sounds und Trump-Butler geblieben sind.
// - Jester springt früher auf: Idee von UnstableJester (Nebulaetrix), eigener Code. Jeder Rechner würfelt die Kurbelzeit
//   selbst, wie Vanilla. Vorher Teil des Moduls "Meme-Sounds".
// - Butler-Musik: eigene Einstellung (0.80, Wunsch eines Mitspielers). Aus = stumm, Spiel = die Angriffsmusik des Spiels.

using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay
{
    internal static class JesterEarly
    {
        private const string S = "Jester";
        private static ConfigEntry<float> popMin, popMax;

        internal static void Install()
        {
            var c = LethalFlowPlugin.Cfg;
            popMin = c.Bind(S, "Jester Zeit min (s)", 20f, "Kürzeste Kurbelzeit in Sekunden.");
            popMax = c.Bind(S, "Jester Zeit max (s)", 30f, "Längste Kurbelzeit in Sekunden (größer als min).");
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(JesterAI), "SetJesterInitialValues"), postfix: new HarmonyMethod(typeof(JesterEarly), nameof(Timer)));
            LethalFlowPlugin.Log.LogInfo("Jester springt früher auf: aktiv.");
        }

        public static void Timer(JesterAI __instance)
        {
            float lo = popMin.Value, hi = popMax.Value;
            if (lo < 1f || hi <= lo) { lo = 20f; hi = 30f; }
            __instance.popUpTimer = Random.Range(lo, hi);
        }
    }

    internal static class ButlerMusic
    {
        internal enum Music { Aus, Spiel }
        private static ConfigEntry<Music> music;

        internal static void Install()
        {
            music = LethalFlowPlugin.Cfg.Bind("Butler", "Angriffs-Musik", Music.Aus, "Musik, wenn der Butler angreift. Aus = keine Musik (Standard), Spiel = Musik des Spiels.");
            music.SettingChanged += (_, __) => Apply();
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(ButlerEnemyAI), "Start"), postfix: new HarmonyMethod(typeof(ButlerMusic), nameof(Apply)));
            LethalFlowPlugin.Log.LogInfo("Butler-Musik: aktiv.");
        }

        public static void Apply()
        {
            var a = ButlerEnemyAI.murderMusicAudio;
            if (a != null) a.mute = music.Value == Music.Aus;
        }
    }
}
