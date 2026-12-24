// 0.75 (Punkt 8, Stufe 3): Jarvis versteht Englisch.
// Statt alle Befehle doppelt zu schreiben, übersetzt diese Schicht das Gehörte (englisches Vosk-Modell bzw. Whisper -l en)
// in die deutschen Befehlswörter, die der vorhandene Befehls-Parser kennt ("turn the lights off" -> "licht aus").
// Erst Wortgruppen, dann einzelne Wörter. Unbekannte Wörter (Namen, Monde) bleiben, englische Füllwörter fallen weg.
// Diktierte Nachrichten werden NICHT übersetzt (siehe JarvisBehaviour.Handle / Whisper.Words).

using System;
using System.Collections.Generic;
using System.Linq;

namespace LethalFlow.Modules.Jarvis
{
    internal static class EnInput
    {
        // Wortgruppen zuerst (längste zuerst geprüft)
        private static readonly (string en, string de)[] Phrases =
        {
            ("what does the company think of us", "was hält die firma von uns"), ("what does the company think", "was hält die firma von uns"),
            ("who was here before us", "wer war vor uns hier"), ("how many credits do we still need", "wie viele credits brauchen wir noch"),
            ("how long does the door hold", "wie lange hält die tür"), ("how long will the door hold", "wie lange hält die tür"),
            ("what do you know about", "was weißt du über"), ("what is going on here", "was ist hier los"), ("what's going on here", "was ist hier los"),
            ("what is going on", "was ist hier los"), ("what's going on", "was ist hier los"), ("what should we do", "was sollen wir machen"),
            ("how dangerous is it here", "wie gefährlich ist es hier"), ("how dangerous is it", "wie gefährlich ist es hier"),
            ("what is this worth", "was ist das wert"), ("what's this worth", "was ist das wert"), ("what is it worth", "was ist das wert"), ("how much is this worth", "was ist das wert"),
            ("show me the way back", "zeig mir den rückweg"), ("get us out of here", "wir müssen hier raus"), ("we have to get out", "wir müssen hier raus"),
            ("we need to get out", "wir müssen hier raus"), ("we are lost", "wir sind verloren"), ("we're lost", "wir sind verloren"), ("i am lost", "verloren"), ("i'm lost", "verloren"),
            ("tell me a joke", "erzähl einen witz"), ("tell a joke", "erzähl einen witz"), ("tell me a story", "erzähl eine geschichte"), ("tell a story", "erzähl eine geschichte"),
            ("what can you do", "was kannst du"), ("how are you", "wie geht es dir"), ("how is it going", "wie geht es dir"), ("how's it going", "wie geht es dir"), ("how am i doing", "wie geht es mir"), ("how am i", "wie geht es mir"), ("merry christmas", "frohe weihnachten"),
            ("are you there", "bist du da"), ("are we alone", "sind wir allein"), ("i am scared", "ich habe angst"), ("i'm scared", "ich habe angst"),
            ("i am afraid", "ich habe angst"), ("i'm afraid", "ich habe angst"), ("is the power on", "ist der strom an"),
            ("where is the exit", "wo ist der ausgang"), ("where's the exit", "wo ist der ausgang"), ("where is the ship", "wo ist das schiff"), ("where's the ship", "wo ist das schiff"),
            ("where are you", "wo bist du"), ("i am coming", "ich komme"), ("i'm coming", "ich komme"), ("on my way", "ich komme"),
            ("i am in the building", "ich bin im gebäude"), ("i'm in the building", "ich bin im gebäude"), ("come to the ship", "komm zum schiff"),
            ("get out it's getting late", "geh raus"), ("get out", "geh raus"), ("thank you", "danke"), ("watch out", "pass auf"), ("look out", "vorsicht"),
            ("who is alive", "wer lebt"), ("who's alive", "wer lebt"), ("is anyone alive", "lebt noch wer"), ("anyone alive", "lebt noch wer"),
            ("shut up", "sei still"), ("be quiet", "sei still"), ("talk again", "rede wieder"), ("speak again", "rede wieder"), ("you can talk", "rede wieder"),
            ("never mind", "vergiss es"), ("forget it", "vergiss es"), ("take off", "abheben"), ("lift off", "abheben"),
            ("draw attention to me", "leuchtfackel"), ("get their attention", "leuchtfackel"), ("signal flare", "leuchtfackel"), ("fire a flare", "leuchtfackel"), ("launch a flare", "leuchtfackel"),
            ("way back", "rückweg"), ("fire exit", "notausgang"), ("emergency exit", "notausgang"), ("main entrance", "haupteingang"), ("front door", "haupteingang"),
            ("ship status", "schiffsstatus"), ("black box", "blackbox"), ("death message", "todesnachricht"), ("last message", "letzte nachricht"),
            ("play the message", "nachricht abspielen"), ("play message", "nachricht abspielen"), ("play the recording", "aufnahme abspielen"), ("play recording", "aufnahme abspielen"),
            ("play the log", "log abspielen"), ("play log", "log abspielen"),
            ("another song", "anderes lied"), ("next song", "nächstes lied"), ("other song", "anderes lied"), ("music off", "musik aus"), ("stop the music", "musik aus"), ("stop music", "musik aus"),
            ("random moon", "zufälliger mond"), ("random suit", "zufälliger anzug"), ("new suit", "neuer anzug"), ("inverse teleporter", "inverse"),
            ("radar booster", "radar"), ("weed killer", "unkraut"), ("belt bag", "gürteltasche"), ("stun grenade", "blendgranate"), ("zap gun", "elektroschocker"),
            ("lock picker", "dietrich"), ("lockpicker", "dietrich"), ("jet pack", "jet"), ("spray paint", "sprühdose"), ("pro flashlight", "profi taschenlampe"),
            ("extension ladder", "leiter"), ("kitchen knife", "messer"), ("walkie talkie", "walkie"), ("walkie talkies", "funkgeräte"),
            ("bunker spider", "bunkerspinne"), ("hoarding bug", "plünderkäfer"), ("snare flea", "schlingfloh"), ("spore lizard", "sporenechse"), ("coil head", "coil"),
            ("baboon hawk", "pavianfalke"), ("old bird", "roboter"), ("tulip snake", "tulpenschlange"), ("eyeless dog", "hund"), ("forest giant", "riese"), ("earth leviathan", "sandwurm"),
            ("fuse box", "sicherungskasten"), ("breaker box", "sicherungskasten"), ("how many", "wie viele"), ("how much", "wieviel"), ("how much is", "was kostet"), ("how much does", "was kostet"), ("how much are", "was kosten"), ("how much do", "was kosten"),
            ("a i", "ki"), ("all traps off", "alle fallen aus"), ("drone get the loot", "drohne hol die beute"), ("drone sonar", "drohne sonar"), ("drone camera", "drohne kamera"), ("drone's camera", "drohne kamera"), ("camera of the drone", "drohne kamera"), ("how is the drone doing", "drohne sonar"), ("how does it look at the ship", "drohne sonar"), ("how does the ship look", "drohne sonar"), ("follow me", "folge mir"),
            ("light on", "licht an"), ("lights on", "licht an"), ("light off", "licht aus"), ("lights off", "licht aus"),
            ("turn on", "an"), ("turn off", "aus"), ("switch on", "an"), ("switch off", "aus"), ("shut down", "aus"),
            ("note to myself", "nachricht an mich"), ("note to self", "nachricht an mich"), ("message to myself", "nachricht an mich"), ("message to me", "nachricht an mich"),
            ("message to everyone", "nachricht an alle"), ("message to all", "nachricht an alle"), ("repeat the message", "nachricht erneut"), ("repeat message", "nachricht erneut"),
            ("save it for later", "speichern später"), ("for later", "später"),
        };

        private static readonly Dictionary<string, string> Words = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            // Zahlen und Artikel
            { "a", "eine" }, { "an", "eine" }, { "one", "ein" }, { "two", "zwei" }, { "three", "drei" }, { "four", "vier" }, { "five", "fünf" }, { "six", "sechs" },
            { "seven", "sieben" }, { "eight", "acht" }, { "nine", "neun" }, { "ten", "zehn" }, { "eleven", "elf" }, { "twelve", "zwölf" },
            // Ja / Nein / Steuerung
            { "yes", "ja" }, { "yeah", "ja" }, { "yep", "jap" }, { "yup", "jap" }, { "sure", "sicher" }, { "correct", "richtig" }, { "okay", "okay" }, { "ok", "okay" },
            { "confirm", "bestätige" }, { "confirmed", "bestätigt" }, { "affirmative", "jawohl" }, { "please", "bitte" }, { "go", "los" },
            { "no", "nein" }, { "nope", "nein" }, { "cancel", "abbrechen" }, { "abort", "abbrechen" }, { "wrong", "falsch" }, { "not", "nicht" }, { "don't", "nicht" },
            { "stop", "stopp" }, { "halt", "stopp" }, { "now", "sofort" }, { "immediately", "sofort" }, { "quiet", "still" }, { "silence", "ruhe" }, { "silent", "still" },
            { "again", "nochmal" }, { "repeat", "wiederholen" }, { "help", "hilfe" }, { "commands", "befehle" }, { "command", "befehl" }, { "category", "kategorie" }, { "categories", "kategorien" },
            { "settings", "einstellungen" }, { "controls", "steuerung" }, { "ai", "ki" },
            // Ich / Status
            { "status", "status" }, { "health", "gesundheit" }, { "life", "leben" }, { "hp", "leben" }, { "weight", "gewicht" }, { "heavy", "gewicht" }, { "inventory", "inventar" },
            { "battery", "batterie" }, { "charge", "ladestand" }, { "time", "uhrzeit" }, { "clock", "uhrzeit" }, { "late", "spät" },
            { "i", "ich" }, { "me", "mich" }, { "my", "mir" }, { "myself", "selbst" }, { "self", "selbst" }, { "am", "bin" }, { "you", "du" }, { "your", "dein" },
            { "we", "wir" }, { "us", "uns" }, { "our", "uns" }, { "he", "er" }, { "him", "ihn" }, { "his", "seine" }, { "they", "sie" }, { "everyone", "alle" }, { "everybody", "alle" },
            { "all", "alle" }, { "everything", "alles" }, { "someone", "jemand" }, { "anyone", "jemand" }, { "somebody", "jemand" }, { "nobody", "niemand" },
            // Runde
            { "quota", "quote" }, { "money", "geld" }, { "cash", "geld" }, { "credits", "credits" }, { "credit", "credits" }, { "balance", "kontostand" },
            { "loot", "beute" }, { "scrap", "schrott" }, { "weather", "wetter" }, { "moon", "mond" }, { "moons", "monde" }, { "planet", "planet" },
            { "sale", "sale" }, { "sales", "sales" }, { "discount", "rabatt" }, { "discounts", "rabatte" }, { "offer", "angebot" }, { "offers", "angebote" }, { "deals", "angebote" }, { "deal", "angebot" },
            { "missing", "fehlt" }, { "enough", "genug" }, { "need", "brauchen" }, { "still", "noch" }, { "left", "links" }, { "have", "haben" }, { "round", "runde" },
            { "contract", "auftrag" }, { "contracts", "aufträge" }, { "hunt", "jagd" }, { "target", "ziel" }, { "mission", "mission" }, { "bounty", "auftrag" },
            { "dangerous", "gefährlich" }, { "danger", "gefahr" }, { "monster", "monster" }, { "monsters", "monster" }, { "enemy", "feind" }, { "enemies", "feinde" },
            { "ghost", "geist" }, { "ghosts", "geister" }, { "alive", "lebt" }, { "living", "lebendig" }, { "players", "spieler" }, { "player", "spieler" },
            { "people", "leute" }, { "others", "anderen" }, { "other", "anderer" }, { "another", "anderer" }, { "team", "team" }, { "crew", "mannschaft" }, { "teammates", "mitspieler" },
            // Kommunikation
            { "connection", "verbindung" }, { "connections", "verbindungen" }, { "signal", "signal" }, { "message", "nachricht" }, { "messages", "nachrichten" }, { "note", "nachricht" },
            { "to", "an" }, { "send", "sende" }, { "write", "schreibe" }, { "tell", "sag" }, { "say", "sag" }, { "info", "info" }, { "information", "info" },
            { "save", "speichern" }, { "later", "später" }, { "communication", "kommunikation" }, { "radio", "funk" },
            { "should", "sollen" }, { "do", "machen" }, { "that", "dass" }, { "come", "komm" }, { "coming", "kommen" }, { "comes", "kommt" }, { "hurry", "beeil" },
            { "careful", "vorsicht" }, { "attention", "achtung" }, { "behind", "hinter" }, { "front", "vor" }, { "next", "neben" }, { "near", "nähe" }, { "nearby", "nähe" },
            { "entrance", "eingang" }, { "exit", "ausgang" }, { "stairs", "treppe" }, { "outside", "draußen" }, { "inside", "drinnen" }, { "building", "gebäude" }, { "facility", "gebäude" },
            { "basement", "keller" }, { "hallway", "gang" }, { "room", "raum" }, { "hall", "halle" }, { "factory", "fabrik" }, { "waiting", "wartet" }, { "wait", "warten" },
            { "found", "gefunden" }, { "find", "finde" }, { "looking", "suche" }, { "dead", "tot" }, { "died", "gestorben" }, { "hurt", "verletzt" }, { "injured", "verletzt" },
            { "fast", "schnell" }, { "quick", "schnell" }, { "quickly", "schnell" }, { "slow", "langsam" }, { "slowly", "langsam" }, { "run", "renn" }, { "away", "weg" },
            { "there", "dort" }, { "here", "hier" }, { "where", "wo" }, { "when", "wann" }, { "why", "warum" }, { "what", "was" }, { "who", "wer" }, { "how", "wie" },
            { "ready", "bereit" }, { "done", "fertig" }, { "good", "gut" }, { "thanks", "danke" }, { "up", "oben" }, { "down", "unten" }, { "right", "rechts" }, { "straight", "geradeaus" },
            { "something", "etwas" }, { "anything", "irgendwas" }, { "key", "schlüssel" }, { "following", "verfolgt" }, { "chasing", "verfolgt" },
            // Notfall / Blackbox
            { "blackbox", "blackbox" }, { "recording", "aufnahme" }, { "play", "abspielen" }, { "listen", "hören" }, { "hear", "hören" }, { "last", "letzte" }, { "log", "log" }, { "logs", "logs" },
            { "revive", "belebe" }, { "resurrect", "belebe" }, { "revival", "wiederbelebung" }, { "bed", "bett" }, { "bunk", "etagenbett" }, { "body", "leiche" }, { "corpse", "leiche" },
            { "emergency", "notfall" },
            // Drohne / Anzeige
            { "drone", "drohne" }, { "get", "hol" }, { "fetch", "holen" }, { "collect", "einsammeln" }, { "gather", "sammle" }, { "items", "items" }, { "stuff", "sachen" },
            { "hand", "hand" }, { "holding", "hand" }, { "show", "zeig" }, { "terminal", "terminal" }, { "radar", "radar" }, { "map", "karte" }, { "screen", "bildschirm" }, { "monitor", "bildschirm" },
            { "follow", "verfolge" }, { "track", "verfolge" },
            // Rückweg
            { "flare", "leuchtfackel" }, { "flares", "leuchtfackel" }, { "lost", "verloren" }, { "out", "raus" }, { "trail", "spur" }, { "trails", "spuren" }, { "glow", "leuchten" }, { "must", "müssen" },
            // Schiff
            { "ship", "schiff" }, { "light", "licht" }, { "lights", "licht" }, { "on", "an" }, { "off", "aus" }, { "door", "tür" }, { "doors", "türen" }, { "gate", "tor" },
            { "open", "öffne" }, { "close", "schließe" }, { "shut", "schließe" }, { "teleport", "teleport" }, { "teleporter", "teleport" }, { "beam", "beamen" },
            { "inverse", "inverse" }, { "reverse", "invers" }, { "lever", "hebel" }, { "land", "landen" }, { "landing", "landen" }, { "launch", "abheben" }, { "start", "starten" },
            { "suit", "anzug" }, { "costume", "kostüm" }, { "outfit", "outfit" }, { "random", "zufälliger" }, { "new", "neuer" }, { "horn", "hupe" }, { "honk", "hupe" },
            { "long", "lange" }, { "hold", "hält" }, { "holds", "hält" }, { "last's", "hält" }, { "power", "strom" }, { "electricity", "strom" }, { "breaker", "sicherung" },
            { "fly", "flieg" }, { "route", "route" }, { "course", "kurs" }, { "travel", "reise" }, { "orbit", "orbit" }, { "company", "firma" },
            // Einkaufen
            { "buy", "kaufe" }, { "order", "bestelle" }, { "purchase", "kaufe" }, { "shop", "shop" }, { "shopping", "einkaufen" }, { "store", "shop" },
            { "cost", "kostet" }, { "costs", "kostet" }, { "price", "preis" }, { "many", "viele" }, { "much", "viel" }, { "pieces", "stück" }, { "want", "möchte" }, { "would", "möchte" },
            { "pro", "profi" }, { "big", "große" }, { "large", "große" }, { "flashlight", "taschenlampe" }, { "flashlights", "taschenlampen" }, { "torch", "taschenlampe" },
            { "walkie", "walkie" }, { "walkies", "funkgeräte" }, { "shovel", "schaufel" }, { "shovels", "schaufeln" }, { "grenade", "granate" }, { "grenades", "granaten" },
            { "boombox", "boombox" }, { "speaker", "lautsprecher" }, { "tzp", "droge" }, { "inhalant", "droge" }, { "ladder", "leiter" }, { "ladders", "leitern" },
            { "booster", "radar" }, { "spray", "sprühdose" }, { "paint", "farbe" }, { "bag", "tasche" }, { "bags", "taschen" }, { "rifle", "sturmgewehr" }, { "magazine", "magazin" },
            { "magazines", "magazine" }, { "revolver", "revolver" }, { "pistol", "pistole" }, { "gun", "gun" }, { "bullet", "kugel" }, { "bullets", "kugeln" }, { "axe", "axt" },
            { "shotgun", "schrotflinte" }, { "ammo", "munition" }, { "ammunition", "munition" }, { "shell", "patrone" }, { "shells", "patronen" }, { "knife", "messer" }, { "jetpack", "jet" },
            // Gebäude / Fallen
            { "turret", "geschütz" }, { "turrets", "geschütze" }, { "mine", "mine" }, { "mines", "minen" }, { "landmine", "landmine" }, { "landmines", "landminen" },
            { "spike", "stachelfalle" }, { "spikes", "stacheln" }, { "trap", "falle" }, { "traps", "fallen" }, { "disable", "deaktiviere" }, { "deactivate", "deaktiviere" }, { "block", "blockiere" },
            { "flash", "blende" }, { "blind", "blende" }, { "stun", "betäube" }, { "worth", "wert" }, { "valuable", "wertvoll" }, { "translator", "übersetzer" },
            { "know", "weißt" }, { "about", "über" }, { "bestiary", "bestiarium" }, { "alone", "allein" }, { "scared", "angst" }, { "afraid", "angst" }, { "creepy", "gruselig" },
            { "story", "geschichte" }, { "stories", "geschichten" }, { "mood", "stimmung" }, { "this", "das" }, { "it", "es" }, { "is", "ist" }, { "are", "sind" }, { "was", "war" },
            // Spaß
            { "joke", "witz" }, { "jokes", "witze" }, { "funny", "lustig" }, { "fun", "spaß" }, { "music", "musik" }, { "song", "lied" }, { "songs", "lieder" }, { "christmas", "weihnachten" },
            // Monster
            { "spider", "spinne" }, { "spiders", "spinnen" }, { "bug", "käfer" }, { "flea", "floh" }, { "slime", "schleim" }, { "blob", "schleim" }, { "lizard", "echse" },
            { "nutcracker", "nussknacker" }, { "dog", "hund" }, { "dogs", "hunde" }, { "giant", "riese" }, { "giants", "riesen" }, { "worm", "wurm" }, { "baboon", "pavian" },
            { "hawk", "falke" }, { "hawks", "falken" }, { "robot", "roboter" }, { "barber", "barbier" }, { "fox", "fuchs" }, { "snake", "schlange" }, { "snakes", "schlangen" },
            { "maneater", "menschenfresser" }, { "bee", "biene" }, { "bees", "bienen" }, { "locust", "heuschrecke" }, { "locusts", "heuschrecken" }, { "clown", "clown" },
        };

        // Englische Füllwörter: werden gehört (fängt Gerede ab), aber nicht weitergegeben
        private const string Filler = "the of and or but also just really some any very so then because if well oh hey hi hello um uh hmm yo dude bro guys man like actually maybe " +
            "can could will would shall may might be been being has had does did doing let lets let's gonna wanna gotta ok please sorry bye see look go going went into onto from with " +
            "without for by at in over under between before after around back these those its turn switch put make give take bring it's i'm you're we're they're he's she's there's that's what's where's";

        private static readonly HashSet<string> FillerSet = new HashSet<string>(Filler.Split(' '), StringComparer.Ordinal);

        /// <summary>Alle englischen Wörter, die Vosk hören soll (Grammatik).</summary>
        // 0.85 (Wunsch 22.11.): Wörter, die nur der deutsche Parser kennt (nicht englisch, kein Spielername), fallen im englischen Modus weg.
        private static readonly List<string> dropped = new List<string>();
        private static HashSet<string> deOnly;
        private static bool IsGermanOnly(string w)
        {
            if (deOnly == null)
            {
                var en = new HashSet<string>(Vocabulary(), StringComparer.Ordinal);
                deOnly = new HashSet<string>(StringComparer.Ordinal);
                foreach (var d in Commands.Vocabulary()) { var x = (d ?? "").ToLowerInvariant(); if (x.Length > 0 && !en.Contains(x)) deOnly.Add(x); }
            }
            if (!deOnly.Contains(w) && w.IndexOfAny(new[] { 'ä', 'ö', 'ü', 'ß' }) < 0) return false;
            try { if (Names.Find(new List<string> { w }, JarvisBehaviour.Local) != null) return false; } catch { }
            return true;
        }

        internal static IEnumerable<string> Vocabulary()
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            foreach (var k in Words.Keys) set.Add(k);
            foreach (var p in Phrases) foreach (var t in p.en.Split(' ')) set.Add(t);
            foreach (var f in FillerSet) set.Add(f);
            // Namen, die auf Englisch gleich bleiben (Monde, Monster, Waren)
            foreach (var x in new[] { "titan", "rend", "dine", "vow", "march", "offense", "assurance", "experimentation", "adamance", "artifice", "embrion", "gordion",
                                      "bracken", "thumper", "jester", "coil", "butler", "hygrodere", "jarvis", "walkie", "boombox", "jet", "pack", "lock", "pick", "zap", "weed", "killer" })
                set.Add(x);
            return set;
        }

        /// <summary>Zuletzt gehörter englischer Satz (für die KI).</summary>
        internal static string LastOriginal = "";

        /// <summary>Gehörte englische Wörter (mit Sicherheit je Wort) in deutsche Befehlswörter umsetzen.</summary>
        internal static void Map(List<string> words, List<float> conf)
        {
            LastOriginal = string.Join(" ", words.Where(x => x != Jarvis.Hotword));
            var outW = new List<string>(); var outC = new List<float>();
            int i = 0;
            while (i < words.Count)
            {
                bool hit = false;
                foreach (var (en, de) in PhrasesByLength)
                {
                    var parts = en.Split(' ');
                    if (i + parts.Length > words.Count) continue;
                    bool ok = true;
                    for (int k = 0; k < parts.Length && ok; k++) ok = words[i + k] == parts[k];
                    if (!ok) continue;
                    float c = 1f;
                    for (int k = 0; k < parts.Length; k++) c = Math.Min(c, k + i < conf.Count ? conf[i + k] : 1f);
                    foreach (var d in de.Split(' ')) { outW.Add(d); outC.Add(c); }
                    i += parts.Length; hit = true; break;
                }
                if (hit) continue;
                var w = words[i]; float wc = i < conf.Count ? conf[i] : 1f;
                i++;
                if (w == Jarvis.Hotword) { outW.Add(w); outC.Add(wc); continue; }
                if (Words.TryGetValue(w, out var g)) { outW.Add(g); outC.Add(wc); continue; }
                if (FillerSet.Contains(w)) continue;
                if (IsGermanOnly(w)) { dropped.Add(w); continue; }   // 0.85: englischer Jarvis versteht keine deutschen Befehlswörter
                outW.Add(w); outC.Add(wc);   // Name o. Ä.
            }
            if (dropped.Count > 0) { LethalFlowPlugin.Log.LogInfo("[Jarvis] Englisch: deutsche Wörter ignoriert: " + string.Join(" ", dropped)); dropped.Clear(); }
            words.Clear(); words.AddRange(outW);
            conf.Clear(); conf.AddRange(outC);
        }

        private static readonly HashSet<string> MsgLead = new HashSet<string>(StringComparer.Ordinal)
        { "jarvis", "tell", "say", "send", "write", "message", "a", "an", "the", "to", "that", "please", "note", "everyone", "everybody", "all", "me", "myself", "him", "her", "them", "and" };
        private static readonly Dictionary<string, string> MsgSwap = new Dictionary<string, string>(StringComparer.Ordinal)
        { { "he", "you" }, { "she", "you" }, { "his", "your" }, { "her", "your" }, { "him", "you" }, { "he's", "you're" }, { "she's", "you're" }, { "himself", "yourself" }, { "herself", "yourself" }, { "is", "are" }, { "was", "were" }, { "has", "have" } };

        /// <summary>0.75: Nachrichtentext („tell Sam that he should come“ -> „You should come.“) aus dem englischen Original.</summary>
        internal static string MessageText(HashSet<string> names)
        {
            var w = (LastOriginal ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            int i = 0;
            while (i < w.Count && (MsgLead.Contains(w[i]) || (names != null && names.Contains(w[i])))) i++;
            var rest = w.Skip(i).ToList();
            if (rest.Count == 0) return null;
            bool you = false;
            for (int k = 0; k < rest.Count; k++)
            {
                var x = rest[k];
                if ((x == "is" || x == "was" || x == "has") && !you) continue;   // nur direkt nach „he/she“ umstellen
                if (MsgSwap.TryGetValue(x, out var y)) { rest[k] = y; you = y == "you"; } else you = false;
            }
            var t = string.Join(" ", rest);
            if (t.Length > 100) t = t.Substring(0, 100);
            return char.ToUpperInvariant(t[0]) + t.Substring(1) + ".";
        }

        /// <summary>Für Whisper: ganzen Text umsetzen.</summary>
        internal static string MapText(string text)
        {
            var w = (text ?? "").ToLowerInvariant().Replace("’", "'").Split(new[] { ' ', '\t', ',', '.', '!', '?', ';', ':', '"' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            var c = w.Select(_ => 1f).ToList();
            Map(w, c);
            return string.Join(" ", w);
        }

        private static (string en, string de)[] byLen;
        private static (string en, string de)[] PhrasesByLength => byLen ?? (byLen = Phrases.OrderByDescending(p => p.en.Split(' ').Length).ToArray());
    }
}
