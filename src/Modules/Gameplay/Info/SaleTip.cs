// Info-Modul: Angebote beim Landen (0.29, Idee von DiscountAlert 1.2.0 von Guilty; eigener Code, Vergleich 22.11.: 0 % gleiche Zeilen).
// Ein paar Sekunden nach dem Hebel zum Landen zeigt ein Hinweis-Fenster die heutigen Shop-Angebote mit Preis. Rein lokal.
// 0.45: Fenster standardmäßig aus, Jarvis sagt die Angebote dann bei jeder Landung an (wenn es welche gibt).

using System.Collections;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay.Info
{
    internal static class SaleTip
    {
        private static BepInEx.Configuration.ConfigEntry<float> delay;
        private static BepInEx.Configuration.ConfigEntry<bool> showNone, window;
        internal static bool Active;
        /// <summary>Jarvis übernimmt: Modul an, Fenster aus.</summary>
        internal static bool JarvisTakesOver => Active && window != null && !window.Value;
        private static float lastAt = -100f;

        internal static void Install()
        {
            delay = LethalFlowPlugin.Cfg.Bind("Angebote beim Landen", "Verzögerung (Sekunden)", 4f, "So viele Sekunden nach dem Hebel erscheint der Hinweis.");
            showNone = LethalFlowPlugin.Cfg.Bind("Angebote beim Landen", "Auch ohne Angebote zeigen", false, "Zeigt den Hinweis auch, wenn es heute keine Angebote gibt.");
            window = LethalFlowPlugin.Cfg.Bind("Angebote beim Landen", "Fenster zeigen", false, "Aus = kein Fenster, Jarvis sagt die Angebote bei jeder Landung an. An = altes Hinweis-Fenster.");
            Active = true;
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(StartMatchLever), "PlayLeverPullEffectsClientRpc"),
                postfix: new HarmonyMethod(typeof(SaleTip), nameof(Lever)));
            LethalFlowPlugin.Log.LogInfo("Angebote beim Landen: aktiv.");
        }

        private static void Lever()
        {
            var sor = StartOfRound.Instance;
            if (window == null || !window.Value) return;
            if (sor == null || !sor.inShipPhase || HUDManager.Instance == null) return;
            if (Time.unscaledTime - lastAt < 10f) return; // Host bekommt den Aufruf doppelt
            lastAt = Time.unscaledTime;
            HUDManager.Instance.StartCoroutine(Show());
        }

        private static IEnumerator Show()
        {
            yield return new WaitForSeconds(Mathf.Max(0f, delay.Value));
            var hud = HUDManager.Instance;
            var t = hud != null ? Object.FindObjectOfType<Terminal>() : null;
            if (t == null || t.buyableItemsList == null || t.itemSalesPercentages == null) yield break;
            var sb = new StringBuilder();
            for (int i = 0; i < t.buyableItemsList.Length && i < t.itemSalesPercentages.Length; i++)
            {
                var it = t.buyableItemsList[i];
                int pct = t.itemSalesPercentages[i];
                if (it == null || pct >= Skills.EconomySkills.ShopBase || pct <= 0) continue;   // Stammkunde: -10 % immer, kein "Angebot"
                int price = Mathf.RoundToInt(it.creditsWorth * pct / 100f);
                sb.Append($"\n<color=#7CFC00>* {it.itemName} ${price} (-{100 - pct}%)</color>");
            }
            if (sb.Length == 0)
            {
                if (!showNone.Value) yield break;
                sb.Append(L.T("Heute keine Angebote.", "No sales today."));
            }
            hud.DisplayTip(L.T("Heutige Angebote", "Today's sales"), sb.ToString().TrimStart('\n'), false, false, "LC_Tip1");
        }
    }
}
