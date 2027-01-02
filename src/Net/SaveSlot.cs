// Gemeinsame Regeln für Host-Werte im Spielstand.
// Der Dateiname allein reicht nicht als Merker "schon geladen": Wer einen Spielstand im Hauptmenü löscht und auf demselben
// Platz neu beginnt, hat wieder denselben Namen. Und das Spiel speichert beim Beenden erst NACH StartDisconnect.

namespace LethalFlow.Net
{
    internal static class SaveSlot
    {
        internal static string File => GameNetworkManager.Instance != null ? GameNetworkManager.Instance.currentSaveFileName : null;

        /// <summary>Kennung aus Spielstand und Lobby. Jede neue Lobby hat ein neues StartOfRound, also wird neu geladen.</summary>
        internal static string Session => File + "#" + (StartOfRound.Instance != null ? StartOfRound.Instance.GetInstanceID() : 0);

        /// <summary>In einem Postfix auf SaveGameValues: Hat das Spiel gerade auch Credits und Quote gespeichert? (nur im Orbit)</summary>
        internal static bool ProgressSaved
        {
            get
            {
                var g = GameNetworkManager.Instance;
                var sor = StartOfRound.Instance;
                return g != null && g.isHostingGame && sor != null && !sor.isChallengeFile && sor.inShipPhase && !sor.beganLoadingNewLevel
                    && (RoundManager.Instance == null || !RoundManager.Instance.dungeonIsGenerating);
            }
        }
    }
}
