// 0.87 (Wunsch 22.11.): Welche Einstellungen gehören dem HOST?
// Regel: Alles, was sich auf das Spiel für alle auswirkt, darf nur der Host ändern. Was nur dich betrifft
// (Anzeige, Grafik, Ton, Tasten, eigene Farben, eigener Jarvis), bleibt bei jedem selbst.
// Im Menü steht vor Host-Einstellungen „HOST:“, als Mitspieler in einer Lobby sind sie gesperrt und zeigen den Wert des Hosts
// (siehe HostConfig.cs: der Host schickt seine Werte, sie gelten nur im Speicher und werden nicht in deine Datei geschrieben).

using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using Unity.Netcode;

namespace LethalFlow.Modules.Menu
{
    internal static class HostRules
    {
        // ganze Abschnitte, die das Spiel für alle verändern
        private static readonly HashSet<string> HostSections = new HashSet<string>(StringComparer.Ordinal)
        {
            "Akkus", "Alles verkaufen", "Ausdauer", "Besessene Masken", "Beute retten", "Bunkerspinne", "Der Zurückgelassene", "Fallen treffen Monster",
            "Faustkampf", "Freischaltungen", "Fundstücke", "Gegenstände-Fixes", "Jester", "Käufe behalten", "Leichen", "Masked-Crew", "Mond-Besuche",
            "Monster-Stimmen", "Regeneration", "Revolver und Axt", "Riesen", "Shop", "Skill-Tree", "Später beitreten", "Springen", "Sturmgewehr",
            "Tempo", "Versteckte Monde", "Wetter-Bonus", "Wiederbeleben am Bett", "Masken-Schiffstür",
        };

        // einzelne Host-Einträge in sonst persönlichen Abschnitten ("Abschnitt/Schlüssel")
        private static readonly HashSet<string> HostKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            "Inventar-Plus/Plätze", "Meme-Sounds/Jester springt früher auf", "Meme-Sounds/Jester Zeit min (s)", "Meme-Sounds/Jester Zeit max (s)",
            "Terminal/Zufalls-Mond Preis", "Terminal/Zufalls-Mond ohne Wetter", "Terminal/Hebel bestätigen", "Terminal/Neustart erlaubt",
            "Zwei Radarkarten/Befehl activate teleporter", "Zwei Radarkarten/Kurzbefehl tp",
        };

        // persönliche Einträge in Host-Abschnitten
        private static readonly HashSet<string> PersonalKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            "Faustkampf/Taste", "Monster-Stimmen/Max. Stimmfetzen im Speicher", "Sturmgewehr/Eigene Gewehr-Animation", "Anzüge/Seitenanzeige Größe",
            "Gegenstände-Fixes/Debug: Mesh Verbosity Level", "Gegenstände-Fixes/Debug: Cupboard Verbosity Level", "Gegenstände-Fixes/Debug: Item Verbosity Level",
            "Gegenstände-Fixes/ReadableMeshes: enabled", "Gegenstände-Fixes/Particles: lightning", "Gegenstände-Fixes/Particles: flies",
        };

        // Module, die nur bei dir etwas ändern (Anzeige, Grafik, Ton, Menü, eigener Jarvis); alle anderen Module = Host
        private static readonly HashSet<string> PersonalModules = new HashSet<string>(StringComparer.Ordinal)
        {
            "Außen-NavMesh asynchron", "Taschenlampen dimmen", "Fadenkreuz", "Poster", "HD-Grafik", "HUD", "Mehr Sounds", "Scan halten", "Scan-Liste",
            "Angebote beim Landen", "Schiffsmonitore", "Touchscreen", "Zwei Radarkarten", "Monstern zuschauen", "Letzter Schrei", "Leuchtspuren",
            "Trefferanzeige", "Namensschilder", "Ping", "Monster-Sounds", "Butler-Musik", "Planeten-Look", "Drohnen-Ansicht", "Bodycam", "Licht vom Himmel",
            "Landeanflug", "Weltraum-Himmel", "Winterlook", "Jarvis", "Chat im Rahmen", "Tab-Platz sichtbar", "Mod-Menü", "Sound-Pack", "Trump-Butler", "Meme-Sounds",
            "FairAI Config-Cache", "HDLCPatch Einmal-Anwendung", "More Suits Textur-Cache", "CrossHair ohne Reflection", "Alones Emotes", "Emote-Fix",
        };

        /// <summary>Gehört dieser Eintrag dem Host? (LethalFlow-Config und Jagd-Auftrag; andere Mods: nein)</summary>
        internal static bool IsHostEntry(ConfigFile cfg, ConfigEntryBase e)
        {
            if (e == null) return false;
            try { if (cfg != null && cfg == Ext.Huntdown.Huntdown.Config) return true; } catch { }
            if (cfg != LethalFlowPlugin.Cfg) return false;
            string sec = e.Definition.Section, key = e.Definition.Key, id = sec + "/" + key;
            if (sec == "Module") return !PersonalModules.Contains(key);
            if (sec == "Sprache" || sec.StartsWith("Tasten", StringComparison.Ordinal)) return false;
            if (PersonalKeys.Contains(id)) return false;
            if (HostKeys.Contains(id) || HostSections.Contains(sec)) return true;
            string d = e.Description?.Description ?? "";
            return d.StartsWith("[Host]", StringComparison.Ordinal) || d.Contains("HOST-Einstellung") || d.Contains("Host-Regel") || d.Contains("Host entscheidet")
                   || d.Contains("Nur der Host zählt") || d.Contains("Es gilt der Wert des Hosts");
        }

        /// <summary>Als Mitspieler in einer Lobby (nicht Host).</summary>
        internal static bool IsGuest { get { var nm = NetworkManager.Singleton; return nm != null && nm.IsClient && !nm.IsServer; } }

        internal static string GuestLock => L.T("Nur der Host kann das ändern. Hier steht sein Wert.", "Only the host can change this. This shows the host's value.");

        internal const string Prefix = "HOST: ";

        /// <summary>Menüzeile als Host-Einstellung markieren und für Mitspieler sperren.</summary>
        internal static void Mark(MenuRow r)
        {
            if (r == null) return;
            if (!r.Label.StartsWith("HOST", StringComparison.OrdinalIgnoreCase)) r.Label = Prefix + r.Label;
            var old = r.LockedReason;
            r.LockedReason = () => IsGuest ? GuestLock : old?.Invoke();
        }
    }
}
