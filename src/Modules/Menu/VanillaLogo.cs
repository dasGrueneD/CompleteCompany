// 0.72 (17.11.): Im Hauptmenü und auf dem Ladebildschirm wieder das Original-Logo von Lethal Company statt des
// More-Company-Schriftzugs. More Company tauscht nur das Bild (MenuManager.Awake-Postfix); wir merken uns das Original
// vorher (Awake-Prefix) und setzen es in MenuManager.Start zurück. More Company selbst läuft unverändert weiter.

using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace LethalFlow.Modules.Menu
{
    internal static class VanillaLogo
    {
        private static Sprite header, loading;
        private static Vector3 loadingScale = Vector3.one;

        internal static void Install()
        {
            var h = LethalFlowPlugin.H;
            h.Patch(AccessTools.Method(typeof(MenuManager), "Awake"), prefix: new HarmonyMethod(typeof(VanillaLogo), nameof(Before)) { priority = Priority.First });
            h.Patch(AccessTools.Method(typeof(MenuManager), "Start"), postfix: new HarmonyMethod(typeof(VanillaLogo), nameof(Restore)) { priority = Priority.Last });
            LethalFlowPlugin.Log.LogInfo("Original-Logo: aktiv.");
        }

        private static Transform Find(MenuManager m, string path) => m != null && m.transform.parent != null ? m.transform.parent.Find(path) : null;

        public static void Before(MenuManager __instance)
        {
            try
            {
                if (__instance.isInitScene) return;
                var hi = Find(__instance, "MenuContainer/MainButtons/HeaderImage")?.GetComponent<Image>();
                if (hi != null) header = hi.sprite;
                var ls = Find(__instance, "MenuContainer/LoadingScreen");
                if (ls != null)
                {
                    loadingScale = ls.localScale;
                    var li = ls.Find("Image")?.GetComponent<Image>();
                    if (li != null) loading = li.sprite;
                }
            }
            catch (System.Exception e) { LethalFlowPlugin.Log.LogWarning("Original-Logo: " + e.Message); }
        }

        public static void Restore(MenuManager __instance)
        {
            try
            {
                if (__instance.isInitScene) return;
                var hi = Find(__instance, "MenuContainer/MainButtons/HeaderImage")?.GetComponent<Image>();
                if (hi != null && header != null) hi.sprite = header;
                var ls = Find(__instance, "MenuContainer/LoadingScreen");
                if (ls != null)
                {
                    ls.localScale = loadingScale;
                    var li = ls.Find("Image")?.GetComponent<Image>();
                    if (li != null && loading != null) li.sprite = loading;
                }
            }
            catch (System.Exception e) { LethalFlowPlugin.Log.LogWarning("Original-Logo: " + e.Message); }
        }
    }
}
