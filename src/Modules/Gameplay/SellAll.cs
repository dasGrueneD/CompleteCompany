// Gameplay-Modul: Alles verkaufen (1.3.15, eigene Idee).
// An der Firma zählt sonst nur Schrott (und der Schlüssel). Mit diesem Modul bringt JEDER Gegenstand Credits:
//  - Schrott und Schlüssel: wie im Spiel (Scan-Wert)
//  - Gegenstände aus dem Shop (auch Waffen, Munition, LethalLib-Items): 50 % des normalen Kaufpreises
//  - alles andere ohne Preis: 10 Credits
// Der Kurs der Firma (companyBuyingRate) wirkt wie bei Schrott, das Geld zählt zur Quote.
// Rechnet nur beim HOST. Bei den anderen setzt die Anzeige (HUD-Liste) dieselben Werte, damit dort keine 0 steht.

using System.Collections.Generic;
using HarmonyLib;

namespace LethalFlow.Modules.Gameplay
{
    internal static class SellAll
    {
        private const string Sec = "Alles verkaufen";
        private const int KeyId = 14;   // Spiel: Schlüssel zählt schon in Vanilla
        private static BepInEx.Configuration.ConfigEntry<int> shopPercent, fallback;
        private static readonly List<Item> flipped = new List<Item>();
        private static bool logged;

        internal static void Install()
        {
            var c = LethalFlowPlugin.Cfg;
            shopPercent = c.Bind(Sec, "Shop-Items (% vom Kaufpreis)", 50, "[Host] Gegenstände aus dem Shop bringen an der Firma so viel Prozent ihres normalen Kaufpreises.");
            fallback = c.Bind(Sec, "Ohne Preis (Credits)", 10, "[Host] So viele Credits bringt ein Gegenstand, der weder Schrott ist noch im Shop steht.");
            var h = LethalFlowPlugin.H;
            h.Patch(AccessTools.Method(typeof(DepositItemsDesk), "SellItemsOnServer"),
                prefix: new HarmonyMethod(typeof(SellAll), nameof(BeforeSell)),
                finalizer: new HarmonyMethod(typeof(SellAll), nameof(AfterSell)));
            h.Patch(AccessTools.Method(typeof(HUDManager), "DisplayCreditsEarning"), prefix: new HarmonyMethod(typeof(SellAll), nameof(BeforeDisplay)));
            h.Patch(AccessTools.Method(typeof(Terminal), "Start"), postfix: new HarmonyMethod(typeof(SellAll), nameof(LogPrices)));
            LethalFlowPlugin.Log.LogInfo("Alles verkaufen: aktiv.");
        }

        private static bool Counts(GrabbableObject g) =>
            g != null && g.itemProperties != null && !g.itemProperties.isScrap && g.itemProperties.itemId != KeyId;

        internal static int Price(Item it)
        {
            var t = UnityEngine.Object.FindObjectOfType<Terminal>();
            if (t != null && t.buyableItemsList != null)
                foreach (var b in t.buyableItemsList)
                    if (b != null && (b == it || b.itemName == it.itemName) && b.creditsWorth > 0)
                        return UnityEngine.Mathf.Max(1, (int)(b.creditsWorth * shopPercent.Value / 100f + 0.5f));
            return fallback.Value;
        }

        private static void BeforeSell(DepositItemsDesk __instance)
        {
            flipped.Clear();
            if (__instance == null || !__instance.IsServer) return;
            foreach (var g in __instance.itemsOnCounter)
            {
                if (!Counts(g)) continue;
                g.scrapValue = Price(g.itemProperties);
                LethalFlowPlugin.Log.LogInfo($"Alles verkaufen: {g.itemProperties.itemName} = {g.scrapValue} (vor Firmenkurs).");
                if (!flipped.Contains(g.itemProperties)) { flipped.Add(g.itemProperties); g.itemProperties.isScrap = true; }
            }
        }

        // Finalizer: Item-Daten sind geteilt → isScrap immer zurücksetzen, auch bei Fehlern
        private static System.Exception AfterSell(System.Exception __exception)
        {
            foreach (var it in flipped) if (it != null) it.isScrap = false;
            flipped.Clear();
            return __exception;
        }

        private static void BeforeDisplay(GrabbableObject[] objectsSold)
        {
            if (objectsSold == null) return;
            foreach (var g in objectsSold)
                if (Counts(g) && g.scrapValue <= 0) g.scrapValue = Price(g.itemProperties);
        }

        private static void LogPrices(Terminal __instance)
        {
            if (logged || __instance == null || __instance.buyableItemsList == null) return;
            logged = true;
            var parts = new List<string>();
            foreach (var b in __instance.buyableItemsList)
                if (b != null) parts.Add($"{b.itemName} {Price(b)}");
            LethalFlowPlugin.Log.LogInfo($"Alles verkaufen: Shop-Preise beim Verkauf ({shopPercent.Value} %): {string.Join(", ", parts)}; ohne Preis {fallback.Value}.");
        }
    }
}
