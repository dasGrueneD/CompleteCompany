// Modify Flow: Befehlslisten je Seite (0.71: "Drohne -> Befehl drone -> Auswahlliste mit allen Befehlen").
// Jede Seite bekommt oben den Abschnitt "Befehle" (eingeklappt, Zahl = freigeschaltete Befehle). Ein Eintrag = ein Befehl:
// links der Befehl, rechts wo er gilt (Terminal / Jarvis / Taste), die Beschreibung steht im Infotext der Zeile.
// Gesperrte Befehle stehen nicht in der Liste (Skills.Visible). Nur Daten, das Vollbild-Menü kann sie genauso anzeigen.

using System.Collections.Generic;
using System.Linq;

namespace LethalFlow.Modules.Menu
{
    internal static class CommandCatalog
    {
        internal sealed class Cmd
        {
            public string Page, Where, Command, Text, Skill;
            public Cmd(string page, string where, string command, string text, string skill = null)
            { Page = page; Where = where; Command = command; Text = text; Skill = skill; }
        }

        private const string T = "Terminal", J = "Jarvis", K = "Taste", M = "Monitor";

        internal static Cmd[] All => new[] // 0.76: Property, damit die Sprache live wechselt
        {
            // ---------- Drohne ----------
            new Cmd("lf-drohne", T, "drone", L.T("Übersicht aller freigeschalteten Drohnen-Befehle im Terminal.", "Overview of all unlocked drone commands in the terminal."), "SCH-6,SCH-7"),
            new Cmd("lf-drohne", T, "switch drohne", L.T("Radarkarte auf die Drohne stellen (auch mit dem Knopf am Monitor).", "Set the radar map to the drone (also with the button on the monitor)."), "SCH-6,SCH-7"),
            new Cmd("lf-drohne", M, L.T("Rechter Monitor", "Right monitor"), L.T("Zeigt das Live-Bild der Drohne, wenn sie auf der Karte gewählt ist.", "Shows the drone's live image when it is selected on the map."), "SCH-6"),
            new Cmd("lf-drohne", T, "drone loot", L.T("Die Drohne holt Beute, die draußen frei herumliegt (nur gelandet).", "The drone fetches loot lying freely outside (only when landed)."), "SCH-6"),
            new Cmd("lf-drohne", J, L.T("Drohne, hol die Beute", "Drone, get the loot"), L.T("Wie 'drone loot'. Am Schiff oder mit eingeschaltetem Walkie.", "Like 'drone loot'. At the ship or with a switched-on walkie."), "JAR-1+SCH-6"),
            new Cmd("lf-drohne", T, "drohne fliegen", L.T("Selbst fliegen (nur gelandet, draußen). Tasten im Reiter Tasten, Gruppe Drohne.", "Fly yourself (only landed, outside). Keys in the Keys tab, group Drone."), "SCH-7"),
            new Cmd("lf-drohne", K, "W / A / S / D", L.T("Drohne fliegen: vor, links, zurück, rechts.", "Fly the drone: forward, left, back, right."), "SCH-7"),
            new Cmd("lf-drohne", K, L.T("Leertaste / Strg", "Space / Ctrl"), L.T("Drohne steigen / sinken.", "Drone climb / descend."), "SCH-7"),
            new Cmd("lf-drohne", K, "E", L.T("Teil unter der Drohne greifen oder ablegen. Lastenpilot: auch Leichen, Nester, Eier, Werkzeug.", "Grab or drop the item below the drone. Cargo pilot: also bodies, nests, eggs, tools."), "SCH-7"),
            new Cmd("lf-drohne", K, L.T("Linke Maustaste", "Left mouse button"), L.T("Kampfpilot: schießen, 10 Schuss pro Mond.", "Combat pilot: shoot, 10 shots per moon."), "NEU-2"),
            new Cmd("lf-drohne", K, "Q", L.T("Drohne verlassen, sie fliegt zurück aufs Dach.", "Leave the drone, it flies back to the roof."), "SCH-7"),

            // ---------- Terminal ----------
            new Cmd("lf-terminal", T, "flow", L.T("Liste aller LethalFlow-Befehle (nur freigeschaltete).", "List of all LethalFlow commands (only unlocked ones).")),
            new Cmd("lf-terminal", T, "jarvis", L.T("Alle Jarvis-Befehle, in Seiten (jarvis schiff, jarvis runde ...).", "All Jarvis commands, in pages (jarvis ship, jarvis round ...)."), "JAR-1"),
            new Cmd("lf-terminal", T, "drone", L.T("Alle Drohnen-Befehle.", "All drone commands."), "SCH-6,SCH-7"),
            new Cmd("lf-terminal", T, "door / lights", L.T("Schiffstür auf/zu, Schiffslicht an/aus.", "Ship door open/close, ship lights on/off."), "SCH-9"),
            new Cmd("lf-terminal", T, "tp / itp", L.T("Teleporter / inversen Teleporter auslösen.", "Trigger teleporter / inverse teleporter."), "SCH-9"),
            new Cmd("lf-terminal", T, "lever", L.T("Hebel ziehen (landen/abheben), mit Rückfrage.", "Pull the lever (land/take off), with confirmation."), "SCH-9"),
            new Cmd("lf-terminal", T, "loot / loot detail", L.T("Beute im Schiff: Summe oder Liste.", "Loot in the ship: total or list."), "SCH-10"),
            new Cmd("lf-terminal", T, "show items", L.T("Ausrüstung im Schiff.", "Gear in the ship."), "SCH-10"),
            new Cmd("lf-terminal", T, "auftrag neu", L.T("Jagd-Auftrag 1x pro Tag neu würfeln.", "Reroll the hunt contract once per day."), "WIR-8"),
            new Cmd("lf-terminal", T, "refund", L.T("Bestellung stornieren, solange der Abwurf noch nicht da ist.", "Cancel an order while the drop hasn't arrived yet.")),
            new Cmd("lf-terminal", T, "randomsuit", L.T("Zufälliger Anzug.", "Random suit.")),
            new Cmd("lf-terminal", T, "route random", L.T("Zufälliger Mond (Preis in den Einstellungen).", "Random moon (price in the settings).")),
            new Cmd("lf-terminal", T, "restart", L.T("Spiel neu aufsetzen wie nach dem Feuern (nur Host, im Orbit).", "Reset the game like after being fired (host only, in orbit).")),
            new Cmd("lf-terminal", T, "clear / quit", L.T("Bildschirm leeren / Terminal verlassen.", "Clear the screen / leave the terminal.")),

            // ---------- Jarvis ----------
            new Cmd("jarvis", J, L.T("Hilfe / Befehle", "Help / Commands"), L.T("Jarvis nennt die Kategorien, die du schon hast.", "Jarvis names the categories you already have.")),
            new Cmd("jarvis", J, L.T("Stopp / Sei still / Rede wieder", "Stop / Be quiet / Talk again"), L.T("Sofort still, Warnungen aus oder wieder an.", "Quiet at once, warnings off or on again.")),
            new Cmd("jarvis", J, L.T("Uhrzeit, Witz, Wie geht es dir?", "Time, joke, How are you?"), L.T("Plaudern (drinnen ist die Uhrzeit nur ungefähr).", "Chat (inside, the time is only approximate).")),
            new Cmd("jarvis", J, L.T("Sag [Mitspieler], dass ... / Nachricht an ...", "Tell [Crewmate] that ... / Message to ..."), L.T("Nachrichten nach den Funkregeln (Walkie oder am Schiff).", "Messages by the radio rules (walkie or at the ship).")),
            new Cmd("jarvis", J, L.T("Status, Leben, Gewicht, Inventar", "Status, health, weight, inventory"), L.T("Selbstdiagnose, warnt bei wenig Leben oder viel Gewicht.", "Self-diagnosis, warns at low health or heavy weight."), "JAR-2"),
            new Cmd("jarvis", J, L.T("Akku?", "Battery?"), L.T("Ladestand deiner Geräte, warnt unter 15 %.", "Charge of your devices, warns below 15 %."), "JAR-3"),
            new Cmd("jarvis", J, L.T("Beute? / Was ist das wert?", "Loot? / What is this worth?"), L.T("Getragener Wert und Teile im Umkreis.", "Carried value and items nearby."), "JAR-4"),
            new Cmd("jarvis", J, L.T("Quote, Geld, Reicht das?", "Quota, money, Is that enough?"), L.T("Quotenrechner (in Schiffsnähe).", "Quota calculator (near the ship)."), "JAR-5"),
            new Cmd("jarvis", J, L.T("Monster? / Wie gefährlich ist es hier?", "Monsters? / How dangerous is it here?"), L.T("Bestiarium, Monster in der Nähe, Auto-Warnung.", "Bestiary, monsters nearby, auto warning."), "JAR-6"),
            new Cmd("jarvis", J, L.T("(von selbst) Jester-Warnung", "(on its own) Jester warning"), L.T("Gefahrensinn: warnt vor dem Jester, kennt alle Monster, stottert bei Angst.", "Danger sense: warns about the jester, knows all monsters, stutters when scared."), "JAR-7"),
            new Cmd("jarvis", J, L.T("Verbindung [Mitspieler] / Mannschaft / Info [Mitspieler]", "Connection [Crewmate] / Crew / Info [Crewmate]"), L.T("Letzter Schiffskontakt, nur in Schiffsnähe.", "Last ship contact, only near the ship."), "JAR-10"),
            new Cmd("jarvis", J, L.T("Licht, Tür, neuer Anzug, Zeig [Mitspieler] auf dem Terminal", "Lights, door, new suit, Show [Crewmate] on the terminal"), L.T("Schiffs-Schnittstelle.", "Ship interface."), "JAR-12"),
            new Cmd("jarvis", J, L.T("Flieg nach Titan / Zufälliger Mond / Wetter", "Fly to Titan / Random moon / Weather"), L.T("Navigator (Route im Orbit mit Rückfrage).", "Navigator (route in orbit with confirmation)."), "JAR-14"),
            new Cmd("jarvis", J, L.T("Bestelle zwei Taschenlampen / Sale", "Buy two flashlights / Sale"), L.T("Lieferdienst mit Preis-Rückfrage.", "Delivery service with price confirmation."), "JAR-13"),
            new Cmd("jarvis", J, L.T("Landen, Abheben, Teleporter, Inverse", "Land, take off, teleporter, inverse"), L.T("Brücken-Zugriff, immer mit Rückfrage.", "Bridge access, always with confirmation."), "JAR-15"),
            new Cmd("jarvis", J, L.T("Zeig mir den Rückweg", "Show me the way back"), L.T("Brotkrumen: 60 s deine Leuchtspuren.", "Breadcrumbs: your glowing trails for 60 s."), "AUS-9.1"),
            new Cmd("jarvis", J, L.T("Leuchtfackel! / Mach auf mich aufmerksam", "Flare! / Draw attention to me"), L.T("Schießt eine rote Leuchtfackel aus deiner Rückenflasche.", "Fires a red flare from the tank on your back."), "AUS-11"),
            new Cmd("jarvis", J, L.T("Nachricht abspielen / Todesnachricht / Log", "Play message / Death message / Log"), L.T("Blackbox an einer Leiche.", "Blackbox at a body."), "CRW-4"),
            new Cmd("jarvis", J, L.T("Belebe [Mitspieler] wieder", "Revive [Crewmate]"), L.T("Jarvis-Sanitäter: Leiche liegt im Schiff oder du trägst sie zum Bett.", "Jarvis medic: the body lies in the ship or you carry it to the bed."), "CRW-8"),
            new Cmd("jarvis", J, L.T("Drohne, hol die Beute", "Drone, get the loot"), L.T("Lastendrohne.", "Cargo drone."), "SCH-6"),
            new Cmd("jarvis", J, L.T("Drohne Sonar / Wie sieht's beim Schiff aus?", "Drone sonar / How does it look at the ship?"), L.T("Die Sonar-Karte zeigt 5 Sekunden lang die Umgebung der Drohne, mit Monstern.", "The sonar map shows the drone's surroundings for 5 seconds, including monsters."), "JAR-16+SCH-6"),

            // ---------- Schiff ----------
            new Cmd("lf-schiff", M, L.T("Radar-Monitor antippen", "Tap the radar monitor"), L.T("Geschütz/Mine aus, Tür, Spieler wählen, Booster-Ping/Blitz.", "Turret/mine off, door, select player, booster ping/flash."), "SCH-12"),
            new Cmd("lf-schiff", K, L.T("Touchscreen: Benutzen / Blitz", "Touchscreen: use / flash"), L.T("Tasten am großen Radar-Monitor.", "Keys at the big radar monitor."), "SCH-12"),
            new Cmd("lf-schiff", M, L.T("Fenster-Schalter", "Window switch"), L.T("Rollläden der Bullaugen/Panoramafenster.", "Shutters of the portholes/panorama windows."), "SCH-1,SCH-2"),
            new Cmd("lf-schiff", M, L.T("Tür im All", "Door in space"), L.T("Im Orbit raus auf den Laufsteg (Skill Sphere), über die Leiter aufs Dach.", "In orbit out onto the catwalk (Sphere skill), roof ladder onto the roof."), "SCH-3"),
            new Cmd("lf-schiff", M, L.T("Teleporter-Gepäck", "Teleporter luggage"), L.T("Was du in der Hand hältst, kommt beim Teleporter mit.", "What you hold in your hand comes along with the teleporter."), "SCH-13"),

            // ---------- Spieler & Ausrüstung ----------
            new Cmd("lf-spiel", K, "F", L.T("Fäuste hoch/runter (Faustkampf).", "Fists up/down (fist fight)."), "KOE-0"),
            new Cmd("lf-spiel", K, "Q", L.T("Alles fallen lassen, der Tab-Platz bleibt.", "Drop everything, the utility slot stays."), "AUS-00"),
            new Cmd("lf-spiel", K, "L", L.T("Leuchtfackel abschießen (1-3 pro Tag), Monster hören den Knall.", "Fire a flare (1-3 per day), monsters hear the bang."), "AUS-11"),
            new Cmd("lf-spiel", K, L.T("Scan halten", "Hold scan"), L.T("Scan-Taste gedrückt halten scannt weiter.", "Holding the scan key keeps scanning."), "AUS-00"),
            new Cmd("lf-spiel", K, "TAB", L.T("Tab-Platz (Gürtel) neben den Plätzen.", "Utility slot (belt) next to the slots."), "AUS-0"),
            new Cmd("lf-spiel", K, "1 - 7", L.T("Inventar-Plätze direkt wählen (Plätze 5-7 mit den Taschen-Skills).", "Pick inventory slots directly (slots 5-7 with the bag skills)."), null),
            new Cmd("lf-spiel", K, "T / + / -", L.T("Sprühdose: Farbe wechseln, größer, kleiner.", "Spray can: change colour, bigger, smaller."), "AUS-10.1"),
            new Cmd("lf-spiel", K, "R", L.T("Sturmgewehr nachladen.", "Reload assault rifle.")),

            // ---------- Monster & Fallen ----------
            new Cmd("lf-monster", K, L.T("E (tot)", "E (dead)"), L.T("Zuschauen: zwischen Spielern und Monstern wechseln.", "Spectate: switch between players and monsters."), "CRW-13"),
            new Cmd("lf-monster", K, L.T("Rechte Maustaste halten (tot)", "Hold right mouse button (dead)"), L.T("Früher losfliegen (ab 3 Spielern erst bei 2 Toten).", "Leave early (with 3+ players only once 2 are dead).")),
            new Cmd("lf-monster", K, L.T("F (tot)", "F (dead)"), L.T("Zuschauen: Lampe.", "Spectate: light."), "CRW-13"),
            new Cmd("lf-monster", K, L.T("Mausrad (tot)", "Mouse wheel (dead)"), L.T("Zuschauen: näher / weiter weg.", "Spectate: closer / further away."), "CRW-13"),

            // ---------- Late Game ----------
            new Cmd("lf-fair", M, L.T("Bett im Schiff", "Bed in the ship"), L.T("Leiche zum Bett tragen und wiederbeleben (kostet Prozent der Quote).", "Carry the body to the bed and revive (costs a percentage of the quota)."), "CRW-6"),
            new Cmd("lf-fair", J, L.T("Belebe [Mitspieler] wieder", "Revive [Crewmate]"), L.T("Mit Jarvis-Sanitäter reicht es, wenn die Leiche im Schiff liegt.", "With Jarvis medic it's enough if the body lies in the ship."), "JAR-1+CRW-8"),
            new Cmd("lf-fair", J, L.T("Nachricht abspielen (an der Leiche)", "Play message (at the body)"), L.T("Blackbox: die letzten Sekunden des Toten.", "Blackbox: the dead player's last seconds."), "JAR-1+CRW-4"),

            // ---------- Jagd-Auftrag ----------
            new Cmd("jagd", T, "auftrag neu", L.T("Jagd-Auftrag 1x pro Tag neu würfeln, jeder darf.", "Reroll the hunt contract once per day, anyone may."), "WIR-8"),
            new Cmd("jagd", J, L.T("Auftrag?", "Contract?"), L.T("Jarvis nennt den Jagd-Auftrag.", "Jarvis names the hunt contract."), "JAR-1"),

            // ---------- Mitspieler ----------
            new Cmd("players", "Chat", L.T("![Name] Nachricht", "![Name] message"), L.T("Nachricht nur an einen Spieler (Flüstern), Regeln wie beim Funk.", "Message to one player only (whisper), same rules as radio.")),
            new Cmd("players", J, L.T("Nachricht an [Mitspieler] / an alle / an mich", "Message to [Crewmate] / to everyone / to me"), L.T("Diktieren, max. 10 s.", "Dictate, max 10 s."), "JAR-1"),
        };

        /// <summary>"a,b" = einer reicht, "a+b" = beide nötig.</summary>
        internal static bool Visible(string skill)
        {
            if (string.IsNullOrEmpty(skill)) return true;
            return skill.Split('+').All(Skills.Skills.Visible);
        }

        private static string Wh(string w) => w == K ? L.T("Taste", "Key") : w;

        internal static List<MenuRow> Rows(string pageId)
        {
            return All.Where(c => c.Page == pageId && Visible(c.Skill)).Select(c => new MenuRow
            {
                Section = "Befehle", Label = c.Command, Desc = Wh(c.Where) + ": " + c.Text, Live = () => Wh(c.Where),
            }).ToList();
        }
    }
}
