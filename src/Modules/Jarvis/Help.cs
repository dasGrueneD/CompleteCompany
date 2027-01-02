// 0.56: "Hilfe" / "Befehle" nennt nur noch die Kategorien und fragt nach.
// "Befehle Schiff" / "Hilfe Gebäude" springt direkt in eine Kategorie.

using System.Collections.Generic;
using System.Linq;

namespace LethalFlow.Modules.Jarvis
{
    internal static class Help
    {
        // 0.71 (Skill-Tree): jede Kategorie besteht aus Einträgen mit Skill. Gesperrte Einträge nennt Jarvis nicht,
        // eine Kategorie ohne freigeschalteten Eintrag fällt ganz weg. "" = gehört zum Funk-Grundmodul (immer, wenn Jarvis läuft).
        private sealed class Cat
        {
            public string Name; public string NameEn; public string Say => L.J(Name, NameEn ?? Name); public string[] Keys; public string Head; public string Tail = ""; public (string skill, string text)[] Items;
            public string[] Shown() => Items.Where(i => Ok(i.skill)).Select(i => i.text).ToArray();
            public bool Visible => Shown().Length > 0;
            public string Text
            {
                get
                {
                    var a = Shown();
                    string list = a.Length == 1 ? a[0] : string.Join(", ", a.Take(a.Length - 1)) + L.J(" und ", " and ") + a[a.Length - 1];
                    return Head + list + "." + Tail;
                }
            }
        }

        private static bool Ok(string skill) => string.IsNullOrEmpty(skill) || !Skills.Skills.Active || Skills.Skills.Has(skill);

        private static readonly Cat[] Cats =
        {
            new Cat { Name = "Ich", NameEn = "Me", Keys = new[] { "ich", "mich", "mir", "selbst", "status" }, Head = L.J("Zu dir: ", "About you: "),
                Items = new[] { ("JAR-2", L.J("Status, Leben, Gewicht, Inventar", "status, health, weight, inventory")), ("JAR-3", L.J("Akku", "battery")), ("", L.J("Uhrzeit", "time")), ("JAR-4", L.J("was ist das wert", "what is this worth")) } },
            new Cat { Name = "Runde", NameEn = "Round", Keys = new[] { "runde", "quote", "beute", "geld" }, Head = L.J("Zur Runde: ", "About the round: "),
                Items = new[] { ("JAR-5", L.J("Quote, Geld, wie viele Credits brauchen wir noch", "quota, money, how many credits do we still need")), ("JAR-4", L.J("Beute", "loot")), ("JAR-14", L.J("Wetter", "weather")), ("JAR-13", L.J("Sale", "sale")),
                    ("", L.J("Auftrag, Schiffsstatus, was sollen wir machen", "contract, ship status, what should we do")), ("JAR-6", L.J("wie gefährlich ist es hier", "how dangerous is it here")) } },
            new Cat { Name = "Schiff", NameEn = "Ship", Keys = new[] { "schiff", "orbit", "mond" }, Head = L.J("Am Schiff: ", "At the ship: "),
                Items = new[] { ("JAR-12", L.J("Licht an oder aus, Tür auf oder zu, neuer Anzug, zeig [Mitspieler] auf dem Terminal", "lights on or off, door open or close, new suit, show [Crewmate] on the terminal")),
                    ("JAR-15", L.J("Teleporter, Teleporter und ein Name, Inverse, Landen, Abheben", "teleporter, teleporter and a name, inverse, land, take off")),
                    ("", L.J("Hupe, wie lange hält die Tür, wo ist das Schiff", "horn, how long does the door hold, where is the ship")), ("JAR-14", L.J("im Orbit: flieg nach Titan oder zufälliger Mond", "in orbit: fly to Titan or random moon")) } },
            new Cat { Name = "Einkaufen", NameEn = "Shopping", Keys = new[] { "einkaufen", "einkauf", "kaufen", "bestellen", "shop", "laden" }, Head = L.J("Einkaufen am Schiff: ", "Shopping at the ship: "),
                Items = new[] { ("JAR-13", L.J("zum Beispiel bestelle zwei Taschenlampen, oder was kostet eine Schaufel", "for example buy two flashlights, or how much is a shovel")) }, Tail = L.J(" Vor dem Kauf nenne ich den Preis und frage nach.", " Before buying I tell you the price and ask.") },
            new Cat { Name = "Kommunikation", NameEn = "Communication", Keys = new[] { "kommunikation", "munition", "mitspieler", "nachrichten", "nachricht", "funk", "team", "crew" } /* Vosk hört "Kommunikation" oft als "munition" */,
                Head = L.J("Kommunikation: ", "Communication: "),
                Items = new[] { ("", L.J("Sag [Mitspieler], dass er kommen soll, Nachricht an [Mitspieler], an alle oder an mich, Nachricht erneut", "tell [Crewmate] that he should come, message to [Crewmate], to everyone or to me, repeat message")), ("JAR-10", L.J("Info und ein Name, Verbindung und ein Name, Mannschaft", "info and a name, connection and a name, crew")) },
                Tail = L.J(" Mit Walkie: Nachricht über den Übersetzer. Ohne eingeschaltetes Walkie speichere ich Nachrichten, bis du am Schiff bist.", " With a walkie: message via the translator. Without a switched-on walkie I keep messages until you are at the ship.") },
            new Cat { Name = "Gebäude", NameEn = "Building", Keys = new[] { "gebäude", "drinnen", "fabrik", "türen" } /* "fallen" nicht: "Notfall" wird oft "dort fallen" */,
                Head = L.J("Im Gebäude: ", "In the building: "),
                Items = new[] { ("", L.J("mit eingeschaltetem Walkie Tür auf, Tür zu, Geschütz aus, Mine aus, alle Fallen aus, blende die Monster, wo ist der Ausgang, ist der Strom an", "with a switched-on walkie door open, door close, turret off, mine off, all traps off, flash the monsters, where is the exit, is the power on")),
                    ("AUS-9.1", L.J("zeig mir den Rückweg", "show me the way back")), ("JAR-6", L.J("Monster, was ist hier los, was weißt du über die Bunkerspinne", "monsters, what is going on here, what do you know about the bunker spider")) } },
            new Cat { Name = "Drohne", NameEn = "Drone", Keys = new[] { "drohne", "drone" }, Head = "",
                Items = new[] { ("SCH-6", L.J("Drohne, hol die Beute", "drone, get the loot")), ("JAR-16", L.J("Drohne Sonar", "drone sonar")) }, Tail = L.J(" Das geht am Schiff oder mit eingeschaltetem Walkie.", " That works at the ship or with a switched-on walkie.") },
            new Cat { Name = "Notfall", NameEn = "Emergency", Keys = new[] { "notfall", "blackbox", "leiche", "tot", "wiederbeleben" }, Head = L.J("Notfall: ", "Emergency: "),
                Items = new[] { ("CRW-4", L.J("an einer Leiche Nachricht abspielen, Todesnachricht oder Log abspielen", "at a body play message, play death message or log")), ("CRW-8", L.J("am Bett: belebe [Mitspieler] wieder", "at the bed: revive [Crewmate]")), ("AUS-11", L.J("Leuchtfackel, oder mach auf mich aufmerksam", "flare, or draw attention to me")) } },
            new Cat { Name = "Spaß", NameEn = "Fun", Keys = new[] { "spaß", "spass", "fun", "musik", "witz", "witze" }, Head = L.J("Zum Spaß: ", "For fun: "),
                Items = new[] { ("", L.J("Erzähl einen Witz oder eine Geschichte, wie geht es dir, bist du da, sind wir allein, wer war vor uns hier, ich habe Angst, was hält die Firma von uns, Musik, anderes Lied, Musik aus", "tell me a joke or a story, how are you, are you there, are we alone, who was here before us, I am scared, what does the company think of us, music, another song, music off")) } },
            new Cat { Name = "Steuerung", NameEn = "Controls", Keys = new[] { "steuerung", "stopp", "still", "ki", "einstellungen" }, Head = L.J("Steuerung: ", "Controls: "),
                Items = new[] { ("", L.J("Stopp macht mich sofort still, sei still schaltet meine Warnungen ab, rede wieder schaltet sie ein, KI aus oder KI an", "stop makes me quiet at once, be quiet switches my warnings off, talk again switches them on, AI off or AI on")) } },
        };

        private static Cat[] Visible => Cats.Where(c => c.Visible).ToArray();

        internal static IEnumerable<string> Vocabulary() => Cats.SelectMany(c => c.Keys).Concat(new[] { "kategorie", "kategorien", "alle", "alles", "befehle", "hilfe" });

        internal static bool Wants(List<string> w) =>
            w.Contains("hilfe") || w.Contains("befehle") || w.Contains("befehl") || (w.Contains("was") && w.Contains("kannst") && w.Count <= 4);

        private static Cat Find(List<string> w)
        {
            // "ich" nur, wenn sonst nichts passt ("ich brauche hilfe" soll nicht die Kategorie Ich öffnen)
            var c = Cats.Skip(1).FirstOrDefault(x => x.Keys.Any(w.Contains)) ?? (w.Count <= 3 && Cats[0].Keys.Skip(1).Any(w.Contains) ? Cats[0] : null);
            return c != null && c.Visible ? c : null;   // 0.71: gesperrte Kategorie = unbekannt
        }

        internal static string Run(List<string> w)
        {
            var c = Find(w.Where(x => x != "hilfe" && x != "befehle" && x != "befehl").ToList());
            if (c != null) return c.Text;
            Dialog.Ask(Answer);
            var v = Visible;
            return L.J("Ich kenne Befehle zu: ", "I know commands about: ") + string.Join(", ", v.Take(v.Length - 1).Select(x => x.Say)) + L.J(" und ", " and ") + v.Last().Say + L.J(". Wo möchtest du mehr hören?", ". Which do you want to hear more about?");
        }

        private static string Answer(List<string> a)
        {
            if (a.Any(x => x == "nein" || x == "nichts" || x == "danke" || x == "abbrechen" || x == "vergiss")) return "Okay.";
            if (a.Contains("ich") && a.Count <= 2) return Cats[0].Text;
            var c = Find(a);
            if (c != null) return c.Text;
            if (a.Contains("alle") || a.Contains("alles")) return string.Join(" ", Visible.Select(x => x.Text));
            return null; // weiter zuhören
        }
    }
}
