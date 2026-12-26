// Live-Einstellungen (0.44.0): Welche Einstellung wirkt sofort, welche ab der nächsten Runde,
// welche erst nach einem Neustart? Das Menü „Modify Flow“ fragt hier nach (Übernehmen-Knopf, roter Hinweis).
//
// - Live.On(section, apply, keys): Modul hängt eine Übernehmen-Funktion an (läuft bei jeder Änderung dieser Einträge)
//   und meldet die Einträge damit als „sofort“.
// - Die Liste unten trägt die Einträge ein, die die Module ohnehin laufend lesen (im Update, beim Befehl usw.).
//   Geprüft am 10.11. am Quellcode 0.43.1: wo .Value nur in Install/Bind gelesen wird, steht der Eintrag NICHT drin.
// - Fremde Mods: „sofort“, wenn die Mod selbst auf SettingChanged des Eintrags hört, sonst „evtl. nach Neustart“.
// Alles, was nicht eingetragen ist, gilt als „nach Neustart“ (lieber ehrlich als zu optimistisch).

using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;

namespace LethalFlow.Modules.Menu
{
    internal enum LiveKind { Restart, Now, NextRound }

    internal static class Live
    {
        private static readonly Dictionary<string, LiveKind> keys = new Dictionary<string, LiveKind>();      // "Abschnitt/Schlüssel"
        private static readonly Dictionary<string, LiveKind> sections = new Dictionary<string, LiveKind>();  // ganzer Abschnitt
        private static readonly Dictionary<string, List<(string[] keys, Action apply)>> handlers = new Dictionary<string, List<(string[], Action)>>();
        private static bool hooked;

        /// <summary>Übernehmen-Funktion für einen Abschnitt (ohne keys = alle Einträge des Abschnitts). Meldet die Einträge als „sofort“.</summary>
        internal static void On(string section, Action apply, params string[] onlyKeys)
        {
            Mark(LiveKind.Now, section, onlyKeys);
            if (!handlers.TryGetValue(section, out var list)) handlers[section] = list = new List<(string[], Action)>();
            list.Add((onlyKeys, apply));
            if (hooked || LethalFlowPlugin.Cfg == null) return;
            hooked = true;
            LethalFlowPlugin.Cfg.SettingChanged += (_, e) =>
            {
                var d = e?.ChangedSetting?.Definition;
                if (d == null || !handlers.TryGetValue(d.Section, out var hs)) return;
                foreach (var (k, a) in hs)
                {
                    if (k != null && k.Length > 0 && Array.IndexOf(k, d.Key) < 0) continue;
                    try { a(); }
                    catch (Exception ex) { LethalFlowPlugin.Log.LogWarning($"[Live] {d.Section}/{d.Key}: {ex.Message}"); }
                }
            };
        }

        internal static void Mark(LiveKind kind, string section, params string[] onlyKeys)
        {
            if (onlyKeys == null || onlyKeys.Length == 0) { sections[section] = kind; return; }
            foreach (var k in onlyKeys) keys[section + "/" + k] = kind;
        }

        internal static LiveKind Of(ConfigEntryBase e)
        {
            if (e == null) return LiveKind.Restart;
            var d = e.Definition;
            if (ReferenceEquals(e.ConfigFile, LethalFlowPlugin.Cfg))
            {
                if (d.Section == "Module") return LiveKind.Restart;
                EnsureList();
                if (keys.TryGetValue(d.Section + "/" + d.Key, out var k)) return k;
                if (sections.TryGetValue(d.Section, out var s)) return s;
            }
            return HasOwnHandler(e) ? LiveKind.Now : LiveKind.Restart;
        }

        internal static string Text(LiveKind k) =>
            k == LiveKind.Now ? L.T("wirkt sofort", "takes effect now") : k == LiveKind.NextRound ? L.T("wirkt ab der nächsten Runde bzw. dem nächsten Mondwechsel", "takes effect from the next round or moon change") : L.T("wirkt erst nach einem Neustart", "only takes effect after a restart");

        // ConfigEntry<T>.SettingChanged hat Abonnenten? (z. B. Jarvis-Taste, Radar, fremde Mods)
        private static bool HasOwnHandler(ConfigEntryBase e)
        {
            try
            {
                for (var t = e.GetType(); t != null; t = t.BaseType)
                {
                    var f = t.GetField("SettingChanged", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                    if (f != null) return f.GetValue(e) is Delegate del && del.GetInvocationList().Length > 0;
                }
            }
            catch { }
            return false;
        }

        // ---------- Einträge, die die Module laufend lesen (Stand 0.43.1) ----------
        private static bool listed;
        private static void EnsureList()
        {
            if (listed) return;
            listed = true;
            var N = LiveKind.Now; var R = LiveKind.NextRound;
            Mark(N, "HD-Grafik"); keys["HD-Grafik/Steam-Profilbilder scharf"] = R;
            Mark(N, "HUD", "Ausblenden nach (Sekunden)", "Ausdauer-Text", "Gewicht in kg", "Leben anzeigen", "Restzeit anzeigen", "Taschenlampen-Akku");
            Mark(N, "Monstern zuschauen", "Geschütze", "Minen", "Tagsüber-Monster", "Tasten anzeigen");
            Mark(N, "Leuchtspuren", "Eigene Farbe", "Eigene Spuren (s)", "Immer sichtbar", "Mitspieler-Spuren (s)", "Mitspieler-Spuren", "Sichtweite (m)");
            Mark(N, "Trefferanzeige");
            Mark(N, "Inventar-Plus", "Akku-Balken", "Ausblend-Deckkraft", "Blitz-Warnung", "Schnell ablegen");
            Mark(N, "Namensschilder"); Mark(N, "Leuchtfackel");
            Mark(N, "Sprühdose", "Lautstärke", "Max. Farbflecken", "Sichtweite (m)");
            Mark(N, "Sounds"); Mark(N, "Bunkerspinne");
            Mark(R, "Masked-Crew", "Auch draußen", "Eigene Häufigkeit", "Häufigkeit", "Höchstzahl", "Lebenspunkte", "Mond-Budget erhöhen",
                "Stärke-Punkte", "Spawns wie im Spiel", "Ohne Maske", "Maske beim Angriff zeigen", "Ohne Zombie-Arme");
            Mark(N, "Besessene Masken", "Besessenheit", "Drängt in die Hand", "Platzwechsel ab (s)", "Besessenheit ab (s)", "Platzwechsel min (s)",
                "Platzwechsel max (s)", "Platzwechsel schneller um (s)", "Platzwechsel mindestens (s)", "Besessenheit min (s)", "Besessenheit max (s)",
                "Besessenheit schneller um (s)", "Besessenheit mindestens (s)", "Aufgesetzt min (s)", "Aufgesetzt max (s)", "Aufgesetzt länger um (s)", "Aufgesetzt höchstens (s)");
            Mark(N, "Angebote beim Landen"); Mark(N, "Scan-Liste");
            Mark(R, "Riesen"); Mark(R, "Käufe behalten"); Mark(R, "Beute retten");
            Mark(R, "Fundstücke", "Akku max %", "Akku min %", "Fundstücke pro Mond max", "Fundstücke pro Mond min", "Gefahren-Faktor", "Höchstens gleiche");
            Mark(R, "Leichen");
            Mark(N, "Jarvis", "Auslöser", "Taste", "Rufname", "Anrede", "Namen-Aliase", "Lautstärke", "Funk-Klang", "Warnungen", "Anzeige",
                "Chat ausblenden nach (Sekunden)", "Sale von allein ansagen (%)", "Monster-Warnungen", "Hotword-Sicherheit", "Zuhören nach Hotword (Sekunden)",
                "Erkanntes ins Log", "Nachrichten nur mit Walkie", "Rückfrage beim Kaufen", "Schiffsnähe (Meter)", "Schiffsbefehle erlaubt", "Hebel erlaubt",
                "Andere hören meinen Jarvis", "Jarvis der anderen hören", "Jarvis für andere hörbar erlaubt",
                "Blackbox: meine letzten Sekunden aufnehmen", "Blackbox: Aufnahmen anderer anbieten");
            Mark(N, "Drohne", "Sichtbar", "Größe", "Höhe über dem Dach (Mond)", "Kreis (Mond)", "Beute holen erlaubt", "Fluggeschwindigkeit (m/s)",
                "Kiwi-Eier holen", "Bienennest holen", "Werkzeug holen", "Leichen holen");
            Mark(N, "Drohnen-Ansicht", "Abstand zum Schiff", "Bilder pro Sekunde", "Schwenk (Grad)", "Schwenk-Dauer (Sekunden)", "Seitlicher Winkel (Grad)");
            Mark(R, "Drohnen-Ansicht", "Bildhöhe (Pixel)", "Bildschirm-Seitenverhältnis", "Drohnen-Scheinwerfer (Lumen)");
            Mark(N, "Schiffsfenster", "Glas", "Schalter scannbar", "Rollladen-Ton", "Rollladen-Lautstärke", "Rollladen-Ton max. Sekunden", "Ton bei automatischem Schließen",
                "Rollläden bei Landung schließen", "Rollläden bei Mondwechsel schließen");
            Mark(N, "Licht vom Himmel");
            Mark(N, "Weltraum-Himmel", "Funkeln", "Sterne-Helligkeit", "Sonnen-Helligkeit");
            Mark(N, "Zwei Radarkarten", "Pixel-Filter", "Start-Zoomstufe", "Zoom-Befehle", "Zoom-Stufen", "Befehl activate teleporter", "Kurzbefehl tp");
            Mark(N, "Terminal", "LethalFlow-Startbildschirm", "Hebel bestätigen", "Neustart erlaubt", "Zufalls-Mond Preis", "Zufalls-Mond ohne Wetter");
            Mark(N, "Touchscreen", "Taste Benutzen", "Taste Blitz");
        }
    }
}
