using System.Globalization;

namespace LethalFlowLauncher
{
    /// <summary>Deutsch/Englisch. Standard: Windows-Sprache (Deutsch bei de-*, sonst Englisch), umschaltbar im Launcher.</summary>
    public static class L
    {
        public static bool En = !CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("de");

        public static string S(string de, string en) => En ? en : de;
    }
}
