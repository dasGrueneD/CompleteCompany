// Gameplay-Modul: TooManyEmotes-Addon-Fix
// Ersetzt TooManyEmotesAddonFix 0.1.0 (Davesco). Der Code ist 1:1 übernommen (Dateien in diesem Ordner),
// nur statt eigener Mod-DLL als LethalFlow-Modul eingebunden. Lädt nach TooManyEmotes und Alone's Emotes (Soft-Dependency).
// Rein lokal.

using HarmonyLib;

namespace LethalFlow.Modules.Gameplay.EmoteFix
{
    internal static class EmoteFixModule
    {
        internal static void Install()
        {
            if (AccessTools.TypeByName("TooManyEmotes.EmotesManager") == null) { LethalFlowPlugin.Log.LogInfo("TooManyEmotes nicht installiert – Emote-Fix übersprungen."); return; }
            Hook();
        }

        // Eigene Methode, damit TooManyEmotes-Typen nur geladen werden, wenn TooManyEmotes da ist
        private static void Hook()
        {
            var build = AccessTools.Method(typeof(TooManyEmotes.EmotesManager), "BuildEmotesList");
            LethalFlowPlugin.H.Patch(build,
                prefix: new HarmonyMethod(typeof(EmoteListRepair), nameof(EmoteListRepair.BeforeBuild)),
                postfix: new HarmonyMethod(typeof(EmoteListRepair), nameof(EmoteListRepair.AfterBuild)));
            EmoteListRepair.AtStartup();
            LethalFlowPlugin.Log.LogInfo("Emote-Fix: aktiv.");
        }
    }
}
