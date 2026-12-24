// Terminal: "jarvis" zeigt alle Jarvis-Befehle, aufgeteilt in Seiten (0.45).
// "jarvis" = Übersicht, "jarvis schiff" / "jarvis runde" / ... = eine Seite. Terminal ist ca. 50 Zeichen breit.

using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace LethalFlow.Modules.Term
{
    internal static class JarvisHelp
    {
        private static readonly (string key, string[] alias, string title, string about, string[] lines)[] Pages =
        {
            ("ich", new[] { "du", "mich" }, "ZU DIR", "Leben, Akku, Gewicht", new[]
            {
                "JAR-2|Status ............ alles kurz zu dir",
                "JAR-2|Leben / Gesundheit  wie es dir geht",
                "JAR-2|Gewicht ........... was du trägst",
                "JAR-2|Inventar .......... was du dabei hast",
                "JAR-3|Akku / Batterie ... Ladestand in der Hand",
                "Uhrzeit ........... drinnen nur ungefähr",
                "JAR-4|Was ist das wert? . Wert in der Hand",
                "Sei still / Ruhe .. keine Warnungen mehr",
                "Rede wieder ....... Warnungen wieder an",
                "Stopp / Halt ...... sofort still sein",
                "Hilfe / Befehle ... kurze Übersicht",
            }),
            ("runde", new[] { "info", "infos" }, "ZUR RUNDE", "Quote, Geld, Beute, Wetter", new[]
            {
                "JAR-5|Quote ............. Ziel und Resttage",
                "JAR-5|Geld / Kontostand . Credits der Crew",
                "JAR-4|Beute / Schrott ... Wert im Schiff",
                "JAR-5|Wie viele Credits brauchen wir noch?",
                "JAR-5|  -> 640 Credits im Schiff, es fehlen 100",
                "JAR-14|Wetter / Mond ..... Wetter und Bonus",
                "JAR-6|Monster / Gefahr .. was hier herumläuft",
                "Auftrag / Jagd .... der Jagd-Auftrag",
                "JAR-13|Sale / Angebote ... heutige Rabatte",
                "Status Schiff ..... Mond, Beute, Quote",
                "Was sollen wir machen?  kurzer Tipp",
                "JAR-6|Wie gefährlich ist es hier? / Stimmung",
                "",
                "Schiffslautsprecher (einmal für alle):",
                "Landen: Auftrag, Wetter, Angebote",
                "Abheben: Credits im Schiff",
                "Von selbst: Warnungen bei Gefahr.",
            }),
            ("schiff", new[] { "ship" }, "AM SCHIFF", "Licht, Tür, Teleporter, Hebel", new[]
            {
                "Nur im Schiff oder nah dran (25 m).",
                "JAR-12|Licht an / aus",
                "JAR-12|Tür auf / zu",
                "JAR-15|Teleporter / beam [Mitspieler] zurück",
                "JAR-15|Inverse ........... inverser Teleporter",
                "JAR-15|Landen / Abheben .. mit Rückfrage",
                "JAR-15|Sofort landen ..... ohne Rückfrage",
                "JAR-14|Flieg nach Titan .. im Orbit, mit Preis",
                "JAR-14|Zufälliger Mond ... gratis oder billig",
                "JAR-12|Neuer Anzug / Zufälliger Anzug",
                "Hupe .............. am Schiff / Walkie",
                "Wie lange hält die Tür?",
                "Wo ist das Schiff?  Richtung, Meter",
                "Countdown beim Abheben (Menü-Schalter)",
                "JAR-12|Zeig [Mitspieler] auf dem Terminal / Bildschirm",
                "SCH-6|Drohne (hol die Beute)  mit Walkie",
                "CRW-8|Belebe [Mitspieler] wieder  am Bett, kostet",
            }),
            ("shop", new[] { "kaufen", "einkaufen" }, "EINKAUFEN", "Bestellen, Preise, Angebote", new[]
            {
                "JAR-13|Bestelle zwei Taschenlampen",
                "JAR-13|Kaufe eine Schaufel",
                "JAR-13|Was kostet ein Walkie-Talkie?",
                "JAR-13|Bestelle ein Sturmgewehr / Magazin",
                "JAR-13|Bestelle einen Revolver / drei Kugeln / eine Axt",
                "JAR-13|Sale / Angebote ... heutige Rabatte",
                "",
                "JAR-13|Ohne Zahl fragt Jarvis: Wie viele?",
                "JAR-13|Vor dem Kauf nennt er den Preis",
                "JAR-13|und fragt nach. Nur am Schiff.",
            }),
            ("crew", new[] { "team", "nachrichten" }, "MITSPIELER", "Nachrichten, Info, Verbindung", new[]
            {
                "Sag [Mitspieler], dass er kommen soll",
                "  -> Du sollst kommen.",
                "Nachricht an [Mitspieler] . danach diktieren",
                "Nachricht erneut .. letzte nochmal",
                "Nachricht an alle",
                "Nachricht an mich . Notiz für später",
                "JAR-10|Info [Mitspieler] ........ letzte Meldung",
                "JAR-10|Verbindung [Mitspieler] .. Schiffsverbindung",
                "JAR-10|Mannschaft ........ alle Verbindungen",
                "Nachricht über den Übersetzer (Walkie)",
                "  -> max. 10 Zeichen pro Teil, 3 Teile",
                "JAR-10|Wer lebt? ......... über das Schiff",
                "",
                "Mit Walkie (an): überall senden.",
                "Ohne Walkie speichert Jarvis sie und",
                "sendet am Schiff.",
                "Kurz: Hilfe, Komm zum Schiff, Vorsicht,",
                "Danke, Wo bist du, Ich komme.",
            }),
            ("notfall", new[] { "hilfe", "not" }, "NOTFALL", "Türen, Fallen, Rückweg, Blackbox", new[]
            {
                "Tür auf / Tür zu .. nächste Tür, 15 m",
                "Geschütz aus / Mine aus / Falle aus",
                "  (Mehrzahl = alle in der Nähe)",
                "  nur mit eingeschaltetem Walkie",
                "AUS-9.1|Zeig mir den Rückweg  Leuchtspur 60 s",
                "AUS-9.1|Wir sind verloren / Wir müssen hier raus",
                "AUS-11|Leuchtfackel ...... rot, 25 s, sehr laut",
                "AUS-11|Mach auf mich aufmerksam  dasselbe",
                "CRW-4|Nachricht abspielen  Blackbox an Leiche",
                "CRW-4|Todesnachricht .... letzte Worte",
                "CRW-4|Log abspielen ..... Blackbox-Log",
                "CRW-8|Belebe [Mitspieler] wieder  am Bett, kostet",
                "JAR-6|Monster ........... was in der Nähe ist",
                "Wo ist der Ausgang? Richtung, Meter",
                "Blende die Monster  Radar-Booster, 3 min",
                "Ist der Strom an?",
                "JAR-6|Was weißt du über die Bunkerspinne?",
                "JAR-6|  (nur gescannte Monster)",
            }),
            ("spass", new[] { "spaß", "fun" }, "SPASS", "Witze, Plaudern, Musik", new[]
            {
                "Erzähl einen Witz",
                "Wie geht es dir?",
                "Frohe Weihnachten",
                "Erzähl eine Geschichte",
                "Bist du da? / Sind wir allein?",
                "Wer war vor uns hier?",
                "Ich habe Angst / Was hält die Firma von uns?",
                "Musik / Spiel mir etwas vor",
                "  -> Emote-Lied, alle in der Nähe",
                "Anderes Lied ...... nächstes Lied",
                "Stopp / Musik aus . Musik beenden",
            }),
        };

        // 0.75 (Punkt 8): dieselben Seiten auf Englisch (gleiche Reihenfolge wie Pages), für englischen Jarvis
        private static readonly (string key, string[] alias, string title, string about, string[] lines)[] PagesEn =
        {
            ("me", new[] { "you", "self" }, "ABOUT YOU", "health, battery, weight", new[]
            {
                "JAR-2|Status ............ short summary",
                "JAR-2|Health ............ how you are",
                "JAR-2|Weight ............ what you carry",
                "JAR-2|Inventory ......... what you have",
                "JAR-3|Battery ........... charge in hand",
                "Time .............. inside only roughly",
                "JAR-4|What is this worth? value in hand",
                "Be quiet / Shut up  no more warnings",
                "Talk again ........ warnings back on",
                "Stop .............. quiet at once",
                "Help / Commands ... short overview",
            }),
            ("round", new[] { "infos" }, "ABOUT THE ROUND", "quota, money, loot, weather", new[]
            {
                "JAR-5|Quota ............. goal and days left",
                "JAR-5|Money / Balance ... crew credits",
                "JAR-4|Loot / Scrap ...... value in the ship",
                "JAR-5|How many credits do we still need?",
                "JAR-5|  -> 640 credits in the ship, 100 missing",
                "JAR-14|Weather / Moon .... weather and bonus",
                "JAR-6|Monsters / Danger . what is around",
                "Contract / Hunt ... the hunt contract",
                "JAR-13|Sale / Deals ...... today's discounts",
                "Ship status ....... moon, loot, quota",
                "What should we do?  short tip",
                "JAR-6|How dangerous is it here? / Mood",
                "",
                "Ship speaker (once for everyone):",
                "Landing: contract, weather, deals",
                "Take off: credits in the ship",
                "On its own: warnings when in danger.",
            }),
            ("ship", new string[0], "AT THE SHIP", "lights, door, teleporter, lever", new[]
            {
                "Only in the ship or close to it (25 m).",
                "JAR-12|Lights on / off",
                "JAR-12|Open door / Close door",
                "JAR-15|Teleporter / teleport [Crewmate]",
                "JAR-15|Inverse ........... inverse teleporter",
                "JAR-15|Land / Take off ... with confirmation",
                "JAR-15|Land now .......... no confirmation",
                "JAR-14|Fly to Titan ...... in orbit, with price",
                "JAR-14|Random moon ....... free or cheap",
                "JAR-12|New suit / Random suit",
                "Horn .............. at the ship / walkie",
                "How long does the door hold?",
                "Where is the ship?  direction, metres",
                "Countdown at take off (menu switch)",
                "JAR-12|Show [Crewmate] on the terminal / screen",
                "SCH-6|Drone, get the loot  with walkie",
                "CRW-8|Revive [Crewmate] .. at the bed, costs",
            }),
            ("store", new[] { "buy", "shopping" }, "SHOPPING", "orders, prices, deals", new[]
            {
                "JAR-13|Buy two flashlights",
                "JAR-13|Order a shovel",
                "JAR-13|How much is a walkie-talkie?",
                "JAR-13|Order a rifle / magazine",
                "JAR-13|Order a revolver / three bullets / an axe",
                "JAR-13|Sale / Deals ...... today's discounts",
                "",
                "JAR-13|Without a number Jarvis asks: how many?",
                "JAR-13|Before buying he tells you the price",
                "JAR-13|and asks. Only at the ship.",
            }),
            ("mates", new[] { "messages", "players" }, "TEAMMATES", "messages, info, connection", new[]
            {
                "Tell [Crewmate] that he should come",
                "  -> You should come.",
                "Message to [Crewmate] . then dictate",
                "Repeat message .... last one again",
                "Message to everyone",
                "Message to me ..... note for later",
                "JAR-10|Info [Crewmate] ........ last report",
                "JAR-10|Connection [Crewmate] .. ship connection",
                "JAR-10|Crew .............. all connections",
                "Message via the translator (walkie)",
                "  -> max. 10 letters per part, 3 parts",
                "JAR-10|Who is alive? ..... via the ship",
                "",
                "With walkie (on): send anywhere.",
                "Without walkie Jarvis stores them and",
                "sends them at the ship.",
                "Short: Help, Come to the ship, Careful,",
                "Thanks, Where are you, I'm coming.",
            }),
            ("emergency", new[] { "sos" }, "EMERGENCY", "doors, traps, way back, black box", new[]
            {
                "Open door / Close door  nearest, 15 m",
                "Turret off / Mine off / Trap off",
                "  (plural = all nearby)",
                "  only with switched-on walkie",
                "AUS-9.1|Show me the way back  trail 60 s",
                "AUS-9.1|We are lost / Get us out of here",
                "AUS-11|Flare ............. red, 25 s, very loud",
                "AUS-11|Draw attention to me  the same",
                "CRW-4|Play message ...... black box at body",
                "CRW-4|Death message ..... last words",
                "CRW-4|Play log .......... black box log",
                "CRW-8|Revive [Crewmate] .. at the bed, costs",
                "JAR-6|Monsters .......... what is nearby",
                "Where is the exit?  direction, metres",
                "Flash the monsters  radar booster, 3 min",
                "Is the power on?",
                "JAR-6|What do you know about the bunker spider?",
                "JAR-6|  (scanned monsters only)",
            }),
            ("fun", new[] { "jokes" }, "FUN", "jokes, chat, music", new[]
            {
                "Tell me a joke",
                "How are you?",
                "Merry Christmas",
                "Tell me a story",
                "Are you there? / Are we alone?",
                "Who was here before us?",
                "I'm scared / What does the company think of us?",
                "Music / Play something",
                "  -> emote song, everyone nearby",
                "Another song ...... next song",
                "Stop / Music off .. end music",
            }),
        };

        private static (string key, string[] alias, string title, string about, string[] lines)[] Cur => L.JarvisEn ? PagesEn : Pages;

        internal static void Register()
        {
            TerminalPlus.AddCommand("Alle Jarvis-Befehle", t => Overview(), "jarvis", "jarvis befehle", "jarvis help");
            TerminalPlus.SkillOf("jarvis", "JAR-1");   // 0.71: erst mit Funk-Grundmodul in der Liste
            for (int n = 0; n < Pages.Length; n++)
            {
                int idx = n;
                var words = new List<string>();
                foreach (var set in new[] { Pages[idx], PagesEn[idx] })
                {
                    if (!words.Contains("jarvis " + set.key)) words.Add("jarvis " + set.key);
                    foreach (var a in set.alias) if (!words.Contains("jarvis " + a)) words.Add("jarvis " + a);
                }
                TerminalPlus.AddHiddenCommand(t => Page(Cur[idx].title, Cur[idx].lines), words.ToArray());
            }
        }

        private static string Overview()
        {
            var sb = new StringBuilder();
            if (!Jarvis.Jarvis.Unlocked) return L.T("\n\nGESPERRT: Erst im Skill-Tree freischalten (Funk-Grundmodul).\n\n", "\n\nLOCKED: unlock it in the skill tree first (radio base module).\n\n");
            sb.Append(TerminalLook.Title(L.T("JARVIS-BEFEHLE", "JARVIS COMMANDS")) + "\n\n");
            sb.Append(L.JarvisEn ? "Say \"Jarvis\" or press [J],\nthen the command. Pages:\n\n" : "Sag \"Jarvis\" oder drück [J],\ndann den Befehl. Seiten:\n\n");
            foreach (var p in Cur)
                if (Lines(p.lines).Any(l => l.Length > 0))   // 0.71: Seite ohne freigeschalteten Befehl fällt weg
                    sb.Append($">{TerminalLook.Accent(("JARVIS " + p.key.ToUpperInvariant()).PadRight(15))} {p.about}\n");
            return sb.ToString();
        }

        // 0.71 Skill-Tree: "JAR-2|Status ..." = Zeile nur mit diesem Skill. Ohne Funk-Grundmodul (JAR-1) gar nichts.
        private static IEnumerable<string> Lines(string[] lines)
        {
            if (!Jarvis.Jarvis.Unlocked) yield break;
            foreach (var raw in lines)
            {
                int bar = raw.IndexOf('|');
                if (bar > 0 && bar < 9)
                {
                    var id = raw.Substring(0, bar);
                    if (Skills.Skills.Active && !Skills.Skills.Has(id)) continue;
                    yield return raw.Substring(bar + 1);
                }
                else yield return raw;
            }
        }

        private static string Page(string title, string[] lines)
        {
            var sb = new StringBuilder();
            sb.Append(TerminalLook.Title("JARVIS: " + title) + "\n\n");
            var shown = Lines(lines).ToList();
            if (!shown.Any(l => l.Length > 0)) return L.T("\n\nGESPERRT: Erst im Skill-Tree freischalten.\n\n", "\n\nLOCKED: unlock it in the skill tree first.\n\n");
            foreach (var l in shown) sb.Append(l.Length == 0 ? "\n" : "* " + l + "\n");
            sb.Append("\n" + TerminalLook.Gold(">JARVIS") + L.T(" = alle Seiten\n", " = all pages\n"));
            return sb.ToString();
        }
    }
}
