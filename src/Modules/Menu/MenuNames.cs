// 0.74 (Punkt 8): englische Anzeigenamen für Menü-Gruppen und Abschnitte.
// Intern bleiben die deutschen Namen (Config-Abschnitte, Sortierung, Einklapp-Zustand), übersetzt wird nur die Anzeige.
using System;
using System.Collections.Generic;

namespace LethalFlow.Modules.Menu
{
    internal static class MenuNames
    {
        private static readonly Dictionary<string, string> Groups = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "Empfohlene Mods", "Recommended mods" }, { "Andere Mods", "Other mods" }, { "Steuerung", "Controls" },
        };

        // Abschnitte ohne Nummer; „3 · Stimme“ wird zu „3 · Voice“
        private static readonly Dictionary<string, string> Sections = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "Allgemein", "General" }, { "Befehle", "Commands" }, { "Status", "Status" }, { "Mods", "Mods" }, { "Module", "Modules" },
            { "Bibliotheken (Vorsicht)", "Libraries (careful)" }, { "Steckt in LethalFlow", "Built into LethalFlow" },
            { "Anrede", "Address" }, { "Aktivierung", "Activation" }, { "Stimme", "Voice" }, { "Mitspieler", "Teammates" },
            { "Schiff, Türen & Fallen", "Ship, doors & traps" }, { "Blackbox", "Black box" }, { "Erkennung", "Recognition" },
            { "KI (online)", "AI (online)" }, { "Masken-Jarvis", "Mask Jarvis" }, { "Weitere", "More" },
            { "Sprache", "Language" }, { "Bewegung", "Movement" }, { "Gegenstände", "Items" }, { "Kommunikation", "Communication" },
            { "Aktionen", "Actions" }, { "Schiff & Bauen", "Ship & building" }, { "Spiel (sonstige)", "Game (other)" }, { "Drohne", "Drone" }, { "Aussehen", "Look" }, { "Farben", "Colours" }, { "Winterlook", "Winter look" }, { "Pflanzen", "Plants" },
            // 0.76: Config-Abschnitte und Modulnamen
            { "Später beitreten", "Join later" }, { "Revolver und Axt", "Revolver and axe" }, { "Akkus", "Batteries" }, { "Alles fallen lassen", "Drop everything" }, { "Angebote beim Landen", "Sales on landing" }, { "Anzüge", "Suits" }, { "Ausdauer", "Stamina" }, { "Besessene Masken", "Possessed masks" }, { "Beute retten", "Save loot" }, { "Bunkerspinne", "Bunker spider" }, { "Chat im Rahmen", "Chat in frame" }, { "Drohnen-Ansicht", "Drone view" }, { "Fadenkreuz", "Crosshair" }, { "Fallen treffen Monster", "Traps hit monsters" }, { "Faustkampf", "Fist fight" }, { "Fundstücke", "Remnants" }, { "HD-Grafik", "HD graphics" }, { "HUD", "HUD" }, { "Im All nach draußen", "Outside in space" }, { "Inventar-Plus", "Inventory plus" }, { "Käufe behalten", "Keep purchases" }, { "Leichen", "Bodies" }, { "Letzter Schrei", "Last scream" }, { "Leuchtspuren", "Glowing trails" }, { "Licht vom Himmel", "Light from the sky" }, { "Masked-Crew", "Masked crew" }, { "Mond-Besuche", "Moon visits" }, { "Monster-Sounds", "Monster sounds" }, { "Monster-Stimmen", "Monster voices" }, { "Jester springt früher auf", "Jester pops earlier" }, { "Butler-Musik", "Butler music" }, { "Butler", "Butler" }, { "Jester", "Jester" }, { "Monstern zuschauen", "Watch monsters" }, { "Namensschilder", "Name tags" }, { "NavMesh", "NavMesh" }, { "Planeten-Look", "Planet look" }, { "Regeneration", "Regeneration" }, { "Riesen", "Giants" }, { "Scan-Liste", "Scan list" }, { "Schiffsfenster", "Ship windows" }, { "Shop", "Shop" }, { "Signaturfarbe", "Signature colour" }, { "Sounds", "Sounds" }, { "Sprühdose", "Spray can" }, { "Tab-Platz", "Utility slot" }, { "Taschenlampen", "Flashlights" }, { "Terminal", "Terminal" }, { "Terminal-Farben", "Terminal colours" }, { "Touchscreen", "Touchscreen" }, { "Trefferanzeige", "Hit marker" }, { "Vanilla-Fixes", "Vanilla fixes" }, { "Weltraum-Himmel", "Space sky" }, { "Wetter-Bonus", "Weather bonus" }, { "Wiederbeleben am Bett", "Revive at the bed" }, { "Zwei Radarkarten", "Two radar maps" }, { "Taschenlampen dimmen", "Dimming flashlights" }, { "Sturmgewehr", "Assault rifle" }, { "Poster", "Posters" }, { "Alones Emotes", "Alone's emotes" }, { "Emote-Fix", "Emote fix" }, { "Fairere Riesen", "Fairer giants" }, { "Größere Akkus", "Bigger batteries" }, { "Nahkampf-Fixes", "Melee fixes" }, { "Unkrautvernichter-Fixes", "Weed killer fixes" }, { "Mehr Sounds", "More sounds" }, { "Bunkerspinne-Fix", "Bunker spider fix" }, { "Scan halten", "Hold scan" }, { "Schiffsmonitore", "Ship monitors" }, { "Gegenstände-Fixes", "Item fixes" }, { "Laserpointer-Minen", "Laser pointer mines" }, { "Jagd-Auftrag", "Hunt contract" }, { "Versteckte Monde", "Hidden moons" }, { "Bodycam", "Bodycam" }, { "Landeanflug", "Landing approach" }, { "Masken-Schiffstür", "Mask ship door" }, { "Emotes global ohne Deckel", "Emotes global without cap" }, { "Tab-Platz sichtbar", "Utility slot visible" }, { "Skill-Tree", "Skill tree" }, { "Mod-Menü", "Mod menu" }, { "Sonstiges", "Other" }, { "Freischaltungen", "Unlocks" }, { "Tasten", "Keys" }, { "Tasten (Spiel)", "Keys (game)" }, { "FairAI Config-Cache", "FairAI config cache" }, { "HDLCPatch Einmal-Anwendung", "HDLCPatch apply once" }, { "CrossHair ohne Reflection", "CrossHair without reflection" }, { "More Suits Textur-Cache", "More Suits texture cache" }, { "UsualScrap Gasflaschen-Fix", "UsualScrap gas cylinder fix" }, { "Außen-NavMesh asynchron", "Outdoor NavMesh async" }, { "Skills", "Skills" }, { "Der Zurückgelassene", "The Left Behind" }, { "Springen", "Jumping" }, { "Tempo", "Speed" }, { "Jarvis", "Jarvis" }, { "Tasten (Spiel-Zweittaste)", "Keys (game second key)" }, { "Menü-Aussehen", "Menu look" }, { "Eigener Schrott", "Own scrap" }, { "Beta-Tasten", "Beta keys" }, { "Alles verkaufen", "Sell everything" }, 
        };

        internal static string Group(string g)
        {
            if (g == MenuPages.GroupFlow) return "Modify Flow";   // 0.79.9 (Wunsch 21.11.): Menüpunkt heißt wie das Menü
            if (!L.En || string.IsNullOrEmpty(g)) return g;
            return Groups.TryGetValue(g, out var e) ? e : g;
        }

        internal static string Section(string s, bool log = true)
        {
            if (!L.En || string.IsNullOrEmpty(s)) return s;
            if (Sections.TryGetValue(s, out var e)) return e;
            if (s.StartsWith("Du · ", StringComparison.Ordinal)) return "You · " + s.Substring(5);
            if (s.StartsWith("Andere Mods · ", StringComparison.Ordinal)) return "Other mods · " + s.Substring(14);
            int i = s.IndexOf(" · ", StringComparison.Ordinal);
            if (i > 0 && i <= 3 && Sections.TryGetValue(s.Substring(i + 3), out e)) return s.Substring(0, i) + " · " + e;
            if (log) MenuEn.Miss(s);
            return s;
        }
    }
}
