// Gameplay-Modul: TooManyEmotes "PersistentUnlocksGlobal" ohne Deckel (eigene Idee 05.11.)
// TooManyEmotes erzwingt im Global-Modus (Emotes bleiben über ALLE Spielstände) Standardwerte: Start-Credits 49,
// Standard-Preise, Standard-Gewichte, höchstens 6 Emotes im Shop, keine dauerhaften Emote-Credits.
// Dieses Modul lässt den Global-Modus an, übernimmt aber wieder die Werte aus der TooManyEmotes-Config des HOSTS
// (gleiche Rechnung wie im normalen Modus). Läuft nur beim Host, die Clients bekommen die Werte von TooManyEmotes' eigenem Sync.

using HarmonyLib;
using TooManyEmotes.Config;
using TooManyEmotes.Networking;

namespace LethalFlow.Modules.Gameplay.EmoteFix
{
    internal static class GlobalUnlocksNoCap
    {
        internal static void Install()
        {
            if (AccessTools.TypeByName("TooManyEmotes.Networking.ConfigSync") == null) { LethalFlowPlugin.Log.LogInfo("TooManyEmotes nicht installiert – Global-ohne-Deckel übersprungen."); return; }
            Hook();
        }

        private static void Hook()
        {
            LethalFlowPlugin.H.Patch(AccessTools.Constructor(typeof(ConfigSync)), postfix: new HarmonyMethod(typeof(GlobalUnlocksNoCap), nameof(Uncap)));
            LethalFlowPlugin.Log.LogInfo("Emotes: Global-Modus ohne Deckel aktiv.");
        }

        public static void Uncap(ConfigSync __instance)
        {
            if (!__instance.syncPersistentUnlocksGlobal) return;
            var s = __instance;
            s.syncPersistentEmoteCredits = ConfigSettings.persistentEmoteCredits.Value;
            s.syncDisableRaritySystem = ConfigSettings.disableRaritySystem.Value;
            s.syncStartingEmoteCredits = ConfigSettings.startingEmoteCredits.Value;
            s.syncAddEmoteCreditsMultiplier = ConfigSettings.addEmoteCreditsMultiplier.Value;
            s.syncPriceMultiplierEmotesStore = ConfigSettings.priceMultiplierEmotesStore.Value;
            s.syncNumEmotesStoreRotation = ConfigSettings.numEmotesStoreRotation.Value;
            s.syncRotationChanceEmoteTier0 = ConfigSettings.rotationChanceEmoteTier0.Value;
            s.syncRotationChanceEmoteTier1 = ConfigSettings.rotationChanceEmoteTier1.Value;
            s.syncRotationChanceEmoteTier2 = ConfigSettings.rotationChanceEmoteTier2.Value;
            s.syncRotationChanceEmoteTier3 = ConfigSettings.rotationChanceEmoteTier3.Value;
            s.syncPurchaseEmotesWithDefaultCurrency = ConfigSettings.purchaseEmotesWithDefaultCurrency.Value && s.syncShareEverything;
            bool flat = s.syncDisableRaritySystem;
            int flatPrice = ConfigSettings.basePriceEmoteRaritySystemDisabled.Value;
            s.syncBasePriceEmoteTier0 = flat ? flatPrice : ConfigSettings.basePriceEmoteTier0.Value;
            s.syncBasePriceEmoteTier1 = flat ? flatPrice : ConfigSettings.basePriceEmoteTier1.Value;
            s.syncBasePriceEmoteTier2 = flat ? flatPrice : ConfigSettings.basePriceEmoteTier2.Value;
            s.syncBasePriceEmoteTier3 = flat ? flatPrice : ConfigSettings.basePriceEmoteTier3.Value;
            LethalFlowPlugin.Log.LogInfo($"Emotes: Global-Modus ohne Deckel (Start-Credits {s.syncStartingEmoteCredits}, Shop {s.syncNumEmotesStoreRotation} Emotes, Credits bleiben: {s.syncPersistentEmoteCredits}).");
        }
    }
}
