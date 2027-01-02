using System;
using System.Globalization;

namespace LethalFlowLauncher
{
    /// <summary>Deutsch/Englisch. Standard: Windows-Sprache (Deutsch bei de-*, sonst Englisch), umschaltbar im Launcher.</summary>
    public static class L
    {
        public static bool En = !CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("de");

        /// <summary>Zuletzt geholter Text in beiden Sprachen (für die Statuszeile, siehe MainForm.SetStatus).</summary>
        [ThreadStatic] public static (string de, string en) Last;

        public static string S(string de, string en) { Last = (de, en); return En ? en : de; }
    }
}
