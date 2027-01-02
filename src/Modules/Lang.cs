// 0.74 (Punkt 8 Abschlussliste): Sprache Deutsch/Englisch für Schrift und Jarvis.
// Einstellung pro PC in der persönlichen cfg (LocalLow, wandert beim Profil-Teilen nicht mit), Abschnitt [Sprache].
// Texte stehen direkt im Code: L.T("deutsch", "english"). Config-Namen bleiben deutsch (sonst gehen Einstellungen verloren).

using System;
using BepInEx.Configuration;

namespace LethalFlow.Modules
{
    internal enum Language { Deutsch, English }

    internal static class L
    {
        private static ConfigEntry<Language> cfg;
        internal static event Action Changed;

        internal static ConfigEntry<Language> Entry
        {
            get
            {
                if (cfg == null)
                {
                    cfg = Jarvis.Mates.Personal.Bind("Sprache", "Sprache", Language.Deutsch,
                        "Sprache von LethalFlow auf diesem PC: Schrift und Jarvis (Stimme und Erkennung). Deutsch oder English.");
                    LethalFlowPlugin.Log.LogInfo("[Sprache] beim Start: " + cfg.Value);
                    cfg.SettingChanged += (s, a) => { LethalFlowPlugin.Log.LogInfo("[Sprache] geändert auf " + cfg.Value + "\n" + Environment.StackTrace); try { Changed?.Invoke(); } catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Sprache: " + e.Message); } };
                }
                return cfg;
            }
        }

        internal static Language Current => Entry.Value;
        internal static bool En => ForceEn ?? Current == Language.English;

        /// <summary>1.2.3: nur für den Launcher-Export (englische Texte holen, ohne die Sprache umzustellen).</summary>
        internal static bool? ForceEn;

        /// <summary>Text in der eingestellten Sprache.</summary>
        /// <summary>0.75: Sprache von Jarvis (Stimme, Erkennung, Antworten). Wird beim Start festgelegt, weil Stimme und
        /// Sprachmodell nur beim Laden gewählt werden. Umschalten im Menü wirkt für Jarvis nach einem Neustart.</summary>
        internal static bool JarvisEn
        {
            get
            {
                if (jarvisEn == null)
                {
                    try
                    {
                        var dir = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(typeof(LethalFlowPlugin).Assembly.Location), "jarvis");
                        var onnx = System.IO.Path.Combine(dir, "voice", "en_US-bryce-medium.onnx");
                        jarvisEn = En && System.IO.Directory.Exists(System.IO.Path.Combine(dir, "model-en")) && (System.IO.File.Exists(onnx) || System.IO.File.Exists(onnx + ".part01"));   // Teile setzt Jarvis beim Start zusammen
                    }
                    catch { jarvisEn = false; }
                }
                return jarvisEn.Value;
            }
        }
        private static bool? jarvisEn;
        internal static string J(string de, string en) => JarvisEn && !string.IsNullOrEmpty(en) ? en : de;

        internal static string T(string de, string en) => En && !string.IsNullOrEmpty(en) ? en : de;

        internal static void Set(Language l)
        {
            if (Entry.Value == l) return;
            Entry.Value = l;
            try { Jarvis.Mates.Personal.Save(); } catch { }
        }
    }
}
