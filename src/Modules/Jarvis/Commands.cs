// Jarvis: feste Befehle (eigener Code, 0.14). Erster Umfang nach Katalog-Vorschlag:
// Status, Leben, Gewicht, Inventar, Batterie, Uhrzeit (drinnen nur vage), Quote, Geld, Beute im Schiff, Wetter,
// Verbindung <Name> / Mannschaft (nur mit Schiffsverbindung), Nachrichten an Mitspieler, sei still / rede wieder.
// Rückgabe: Antworttext, "" = erledigt ohne Antwort, null = nicht verstanden.

using System;
using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;
using LethalFlow.Net;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Jarvis
{
    internal static class Commands
    {
        // Feste Nachrichten (Index geht übers Netzwerk, nie freier Text)
        internal static readonly (string[] keys, string text)[] Phrases =
        {
            (new[] { "hilfe" }, L.J("Hilfe!", "Help!")),
            (new[] { "komm", "schiff" }, L.J("Komm zum Schiff.", "Come to the ship.")),
            (new[] { "gebäude" }, L.J("Ich bin im Gebäude.", "I'm in the building.")),
            (new[] { "danke" }, L.J("Danke!", "Thanks!")),
            (new[] { "wo", "bist" }, L.J("Wo bist du?", "Where are you?")),
            (new[] { "geh", "raus" }, L.J("Geh raus, es wird spät.", "Get out, it's getting late.")),
            (new[] { "vorsicht" }, L.J("Vorsicht!", "Careful!")),
            (new[] { "ich", "komme" }, L.J("Ich komme.", "I'm coming.")),
        };

        private static readonly string[] Extra =
        {
            "credits", "fehlt", "fehlen", "genug", "brauchen", "noch", "haben", "wieviele",
            "musik", "lied", "lieder", "song", "musikstück", "nächstes", "anderes", "beenden", "ende", "vor",
            "status", "leben", "gesundheit", "gewicht", "inventar", "batterie", "akku", "taschenlampe", "lampe",
            "uhrzeit", "wie", "spät", "ist", "es", "zeit", "quote", "geld", "kontostand", "beute", "schrott", "schiff", "im",
            "wetter", "mond", "verbindung", "verbindungen", "mannschaft", "nachricht", "an", "alle", "sei", "still", "ruhe",
            "rede", "wieder", "ich", "bin", "zum", "du", "blackbox", "aufnahme", "signal", "abspielen", "hören", "letzte", "todesnachricht", "log", "logs", "erneut", "nochmal", "wiederholen", "spiele", "befehle", "befehl", "sale", "sales", "angebot", "angebote", "rabatt", "rabatte", "lebt", "lebendig", "spieler", "mitspieler", "leute", "andere", "anderen", "team", "crew", "stopp", "sofort", "kannst", "monster", "gefährlich", "gefahr", "geister", "geist", "gegner", "feinde", "feind", "nachrichten", "sende", "senden", "schick", "schicke", "schicken", "schreib", "schreibe", "schreiben", "sag", "sage",
            "info", "infos", "information", "informationen", "selbst", "speichern", "später",
            "sonar", "kamera", "sieht", "siehts", "zeigen", "drohne", "drone", "loot", "holen", "sammle", "sammel", "sammeln", "einsammeln", "items", "sachen", "teile",
            "belebe", "beleben", "wiederbeleben", "wiederbelebung", "wiederbelebt", "bett", "betten", "etagenbett", "ladestand", "hand", "zeig", "terminal", "radar", "karte", "bildschirm", "schirm", "verfolge", "folge", "mich",
            "leuchtfackel", "leucht", "leuchte", "fackel", "fackeln", "leuchtrakete", "rakete", "flair", "aufmerksam", "aufmerksamkeit",
            "rückweg", "zurück", "verloren", "raus", "heraus", "ausgang", "spuren", "spur", "leuchten", "verlaufen",
            "auftrag", "aufträge", "jagd", "ziel", "mission", "zielperson",
            // 0.48: Wörter aus einer Testrunde (Nachrichten, Schiffsstatus, Tipps)
            "schiffsstatus", "tun", "mache", "sollen", "dass", "seiner", "seine", "seinen", "seinem", "deiner", "deine", "deinen", "deinem", "dein", "nähe", "er", "ihn", "sich", "bist",
            "kommen", "komm", "kommt", "kommst", "beeil", "beeilen", "pass", "passt", "auf", "aufpassen", "achtung", "hinter", "vor", "neben", "eingang", "haupteingang", "notausgang", "feuerausgang", "treppe",
            "falle", "mine", "minen", "geschütz", "turret", "laser", "draußen", "drinnen", "gebäude", "keller", "gang", "raum", "zimmer", "halle", "fabrik", "liegt", "steht", "wartet", "warten", "brauche", "brauchst", "braucht",
            "gefunden", "finde", "suche", "sucht", "tot", "gestorben", "verletzt", "helfen", "hilf", "mir", "uns", "zurück", "gleich", "schnell", "langsam", "leise", "still", "lauf", "renn", "weg", "dort", "drüben",
            "fliegen", "abflug", "abheben", "sofort", "etwas", "irgendwas", "jemand", "niemand", "viel", "beute", "sachen", "tasche", "schlüssel", "licht", "lampe", "tür", "offen", "zu", "verfolgt", "verfolgen", "hinterher",
            "ki", "ausschalten", "einschalten", "anschalten", "abschalten", "beim", "links", "rechts", "geradeaus", "oben", "unten", "allen", "euch", "ihr", "wo", "bist", "wann", "warum", "kommst", "hörst", "hört", "siehst", "sieht", "los", "fertig", "bereit", "gut", "okay", "danke",
        };
        private static readonly string[] ReviveWords = { "belebe", "beleben", "wiederbeleben", "wiederbelebung", "wiederbelebt" };

        // Füllwörter: Damit normales Gerede im Sprachchat auf diese Wörter fällt und nicht auf Befehle oder das Hotword.
        // (Getestet: ohne sie wurde aus "Ey was geht ab Leute" schon "jarvis geh beute lampe".)
        private const string Filler = "der die das den dem des ein eine einen einem einer und oder aber auch noch schon nur mal ja nein nicht kein keine er sie wir ihr mich mir dich dir uns euch man was wer warum weil wenn dann denn so da dort hier jetzt gleich gerade halt eben doch also okay hallo hey ey los lass lasst mach macht machen gehen geht gehe ging gut schlecht sehr viel mehr weniger alles nichts etwas hat habe hast haben hatte war waren sein ist sind wird werden kann kannst können muss musst müssen soll will willst wollen gib gibt nimm nehmen hol holen schau guck sieh siehe warte wart lauf laufen renn rennen schnell langsam oben unten links rechts vorne hinten rein drin drauf runter hoch weg hin her mit ohne für von bei nach aus über unter vor hinter neben zwischen leute alter digga bro krass geil scheiße mist verdammt oh ah äh hm haha lol tür monster ding sache teil bude tag nacht heute morgen gestern wieder immer nie bitte sorry tschüss ciao spiel runde boss firma";

        internal static IEnumerable<string> Vocabulary() =>
            Extra.Concat(World.Vocabulary()).Concat(Fun.Vocabulary()).Concat(Phrases.SelectMany(p => p.keys)).Concat(Filler.Split(' ')).Concat(Ship.Vocabulary()).Concat(Facility.Vocabulary()).Concat(Help.Vocabulary()).Concat(Extras.Vocabulary());

        private static bool Has(List<string> w, params string[] any) => any.Any(w.Contains);

        private static bool WantsMusic(List<string> w) =>
            Has(w, "musik", "lied", "lieder", "song", "musikstück") || (Has(w, "spiel", "spiele") && w.Contains("vor") && !w.Contains("nachricht"));

        // 0.31 Leuchtspuren: drei Arten zu fragen, Vosk zerlegt "Rückweg" evtl. in "rück weg" / "zurück weg"
        private static bool WantsWayBack(List<string> w) =>
            Has(w, "rückweg", "verloren", "verlaufen", "ausgang", "spuren", "spur") ||
            ((w.Contains("raus") || w.Contains("heraus")) && Has(w, "hier", "müssen", "muss", "wir", "wie")) ||
            (Has(w, "zurück", "rück") && w.Contains("weg") && Names.Find(w, JarvisBehaviour.Local) == null);

        // Leuchtfackel (AUS-11): Vosk kennt nur "leucht" + "fackel", Whisper schreibt es zusammen. "Flare" klingt für das deutsche Modell wie "Flair"
        private static bool WantsFlare(List<string> w) =>
            w.Any(x => x.Contains("fackel")) || Has(w, "leuchtrakete", "signalrakete", "flare", "flares", "flair", "aufmerksam", "aufmerksamkeit") || (Has(w, "leucht", "leuchte") && w.Contains("rakete"));

        private static string WayBack(List<string> w, PlayerControllerB me)
        {
            if (!Gameplay.Feel.GlowTrails.Active) return L.J("Die Leuchtspuren sind ausgeschaltet.", "The glowing trails are switched off.");
            if (InOrbit) return L.J("Wir sind im All.", "We are in space.");
            if (!me.isInsideFactory) return L.J("Leuchtende Spuren gibt es nur im Gebäude. Draußen bringt dich das Schiffslicht zurück.", "Glowing trails only exist in the building. Outside, the ship's light brings you back.");
            if (Skills.Skills.Active && !Skills.Skills.Has("AUS-9.1")) return L.J("Dafür fehlen mir deine Brotkrumen. Schalte sie im Skill-Tree frei.", "I'm missing your breadcrumbs for that. Unlock them in the skill tree.");   // 0.69
            Gameplay.Feel.GlowTrails.Reveal();
            int s = Mathf.RoundToInt(Gameplay.Feel.GlowTrails.RevealSeconds);
            string time = s == 60 ? L.J("eine Minute", "one minute") : s + L.J(" Sekunden", " seconds");
            if (Has(w, "verloren", "verlaufen")) return L.J($"Keine Panik. Folge den leuchtenden Spuren, sie führen dich zurück. Ich zeige sie dir {time} lang.", $"Don't panic. Follow the glowing trails, they lead you back. I'll show them to you for {time}.");
            if (w.Contains("raus") || w.Contains("heraus")) return L.J($"Folge den leuchtenden Spuren, dann findest du raus. Ich zeige sie dir {time} lang.", $"Follow the glowing trails and you'll find your way out. I'll show them to you for {time}.");
            return L.J($"Ich zeige dir den Rückweg. Folge den leuchtenden Spuren, {time} lang.", $"I'll show you the way back. Follow the glowing trails, for {time}.");
        }

        /// <summary>0.69 Skill-Tree: Jarvis-Modul gesperrt? Dann eine Antwort statt des Befehls (sonst null).</summary>
        internal static string Lock(string id)
        {
            if (!Skills.Skills.Active || Skills.Skills.Has(id)) return null;
            var d = Skills.SkillTreeData.Get(id);
            return L.J($"Dafür fehlt mir das Modul {(d != null ? d.Name : id)}. Du kannst es im Skill-Tree freischalten.", $"I'm missing the module {(d != null ? Skills.SkillEn.NameEn(d) ?? d.Name : id)} for that. You can unlock it in the skill tree.");
        }

        public static string Execute(List<string> w, out bool handled)
        {
            handled = true;
            var me = JarvisBehaviour.Local;
            if (me == null) { handled = false; return null; }

            // Blackbox vor "Nachricht": "Nachricht abspielen", "Todesnachricht abspielen", "Log abspielen", "Aufnahme erneut abspielen"
            // 0.49: "KI aus" / "KI an"
            if (IsKiToggle(w)) return Ki.Toggle(w);
            // 0.48: "Sag Sam, dass …" zuerst, damit Wörter wie "Drohne" im Text keinen Befehl auslösen
            if (TellsSomeone(w, me)) return Message(w, me);
            // 0.56: "Hilfe"/"Befehle" = Kategorien mit Rückfrage, "Befehle Schiff" direkt (vor Drohne/Schiff, sonst löst "Befehle Drohne" die Drohne aus)
            if (Help.Wants(w)) return Help.Run(w);
            if (WantsFlare(w)) return Gameplay.Feel.Flare.Command(me);
            // 0.51.1 (vor Bestellen/Drohne, sonst öffnet "brauchen" den Kaufdialog): "Wie viele Credits brauchen wir noch?" / "Haben wir genug Beute?" / "Wie viel Geld brauchen wir noch?"
            if (Has(w, "credits", "geld", "beute", "quote") && Has(w, "brauchen", "brauche", "fehlt", "fehlen", "genug")) return Lock("JAR-5") ?? ShipPa.LootLine();
            // 0.59: "Schick eine Nachricht über den Übersetzer" (vor "Nachricht")
            if (Extras.WantsTranslator(w)) return Extras.Translator(w, me);
            // 0.48: "Nachricht erneut" / "Nachricht nochmal" ohne "abspielen" = letzte empfangene Nachricht wiederholen
            if (w.Contains("nachricht") && Has(w, "erneut", "nochmal", "wiederholen", "letzte") && !Has(w, "abspielen", "spiel", "spiele", "blackbox", "aufnahme", "todesnachricht", "log", "logs") )
                return JarvisNet.LastIncoming ?? L.J("Du hast noch keine Nachricht bekommen.", "You haven't received a message yet.");
            if (Has(w, "blackbox", "aufnahme", "signal", "todesnachricht", "log", "logs") || (w.Contains("nachricht") && Has(w, "abspielen", "erneut", "nochmal", "wiederholen", "spiel", "spiele")))
                return InOrbit ? L.J("Wir sind im All.", "We are in space.") : Blackbox.Command(me);
            // 0.50: "Musik" / "Spiel mir etwas vor" (Emote-Musik an der eigenen Figur), "Musik aus", "anderes Lied"
            if (WantsMusic(w))
            {
                if (Has(w, "aus", "stopp", "beenden", "halt", "ende")) return Music.StopOwn() ? L.J("Musik ist aus.", "Music is off.") : L.J("Es läuft gerade keine Musik.", "No music is playing right now.");
                return Music.Start(me);
            }
            if (Sonar.Wants(w)) return Sonar.Command(me);   // vor „Drohne“, sonst holt sie Beute
            // 0.43: "Drohne, hol die Beute" (Modul Drohne) – nur in Schiffsnähe oder mit eingeschaltetem Walkie
            if (Has(w, "drohne", "drone")) return Drone(w, me);
            if (w.Contains("nachricht")) return Message(w, me);
            // 0.59: neue Befehle aus dem Ideen-Dokument (vor Rückweg, "gefährlich" und Schiffsbefehlen)
            var extra = Extra59(w, me);
            if (extra != null) return extra;
            // 0.48: "Schiffsstatus" / "Status Schiff" und "Was sollen wir machen?"
            if (w.Contains("status") && Has(w, "schiff", "schiffsstatus")) return ShipStatus(me);
            if (w.Contains("schiffsstatus")) return ShipStatus(me);
            // 0.55: "Was ist hier los?" / "Siehst du das?" / "Was sollen wir machen?" – Maske in der Nähe = bösartiges Signal
            bool whatsUp = (w.Contains("was") && w.Contains("los")) || (Has(w, "siehst", "sieht") && Has(w, "das", "dass", "es", "was"));
            bool whatNow = w.Contains("was") && Has(w, "machen", "tun", "mache", "jetzt") && Has(w, "sollen", "soll", "wir", "ich", "machen", "tun");
            if ((whatsUp || whatNow) && !InOrbit && World.MaskNear(me, MaskJarvis.CfgRange != null ? MaskJarvis.CfgRange.Value : 20f)) return World.MaliciousLine();
            if (whatsUp)
            {
                if (InOrbit) return L.J("Hier oben ist alles ruhig.", "All quiet up here.");
                var lk = Lock("JAR-6"); if (lk != null) return lk;
                var th = World.Threats(me);
                return World.NothingNear(th) ? L.J("Ich sehe nichts Ungewöhnliches.", "I don't see anything unusual.") : th;
            }
            if (whatNow) return WhatNow(me);
            // 0.24: "Info Sam" / "Was ist mit Sam?" – nur, was dieser PC weiß (ShipLog)
            if (Has(w, "info", "infos", "information", "informationen") || (w.Contains("was") && w.Contains("mit") && Names.Find(w, me) != null))
                return Lock("JAR-10") ?? Info(w, me);
            // 0.27: "Jarvis, belebe Sam wieder" am Etagenbett (Modul Wiederbeleben am Bett), mit Preis-Rückfrage
            if (Has(w, ReviveWords)) return Revive(w, me);
            // 0.31: "Zeig mir den Rückweg" / "Wir sind verloren" / "Wir müssen hier raus" → Leuchtspuren eine Minute zeigen
            if (WantsWayBack(w)) return WayBack(w, me);
            var fun = Fun.Try(w, me);
            if (fun != null) return fun;
            if (Has(w, "sale", "sales", "angebot", "angebote", "rabatt", "rabatte")) return Lock("JAR-13") ?? World.Sales();
            if (Gameplay.Ideas.HuntBridge.Active && Has(w, "auftrag", "aufträge", "jagd", "ziel", "mission", "zielperson")) return Gameplay.Ideas.HuntBridge.Status();
            // 0.52: Gebäudetüren und Fallen per Terminal-Code (mit Walkie). Am Schiff bleibt "Tür auf/zu" die Schiffstür.
            if (Facility.IsDoor(w) && (me.isInsideFactory || !Ship.NearShip(me))) return Facility.Door(w, me);
            if (Facility.IsHazard(w)) return Facility.Hazard(w, me);
            var ship = Ship.Try(w, me);
            if (ship != null) return ship;
            if (Has(w, "monster", "gefährlich", "gefahr", "geister", "geist", "gegner", "feinde", "feind")) return Lock("JAR-6") ?? World.Threats(me);
            if (Has(w, "verbindung", "verbindungen", "mannschaft")) return Lock("JAR-10") ?? Connection(w, me);
            if ((w.Contains("sei") && w.Contains("still")) || w.Contains("ruhe")) { Warnings.Muted = true; return L.J("Okay, ich bin still.", "Okay, I'll be quiet."); }
            if (w.Contains("rede") && w.Contains("wieder")) { Warnings.Muted = false; return L.J("Ich bin wieder da.", "I'm back."); }
            if (w.Contains("status")) return Lock("JAR-2") ?? Status(me);
            // "Wie viele Spieler leben noch?" / "Lebt Sam noch?" → Schiffsverbindung (Mystery-Regel: keine direkten Todesmeldungen)
            if (Has(w, "leben", "lebt", "lebendig") && (Has(w, "spieler", "mitspieler", "leute", "alle", "wer", "andere", "anderen", "team", "crew") || Names.Find(w, me) != null))
                return Lock("JAR-10") ?? Connection(Names.Find(w, me) != null ? w : new List<string> { "mannschaft" }, me);
            if (Has(w, "leben", "gesundheit") || Fun.WantsOwnHealth(w)) return Lock("JAR-2") ?? Health(me);
            if (w.Contains("gewicht") && Lock("JAR-2") != null) return Lock("JAR-2");
            if (w.Contains("inventar") && Lock("JAR-2") != null) return Lock("JAR-2");
            if (w.Contains("gewicht")) return L.J($"Du trägst {Weight(me)} Pfund{(Weight(me) > 60 ? ", das bremst dich" : "")}.", $"You are carrying {Weight(me)} pounds{(Weight(me) > 60 ? ", that slows you down" : "")}.");
            if (w.Contains("inventar")) return Inventory(me);
            if (Has(w, "batterie", "akku", "taschenlampe", "lampe", "ladestand")) return Lock("JAR-3") ?? Batteries(me);
            if (w.Contains("uhrzeit") || w.Contains("spät") || (w.Contains("zeit") && !w.Contains("quote"))) return Clock(me);
            if (Has(w, "beute", "schrott")) return Lock("JAR-4") ?? Loot(me);
            if (w.Contains("quote")) return Lock("JAR-5") ?? Quota();
            if (Has(w, "geld", "kontostand")) return Lock("JAR-5") ?? Credits();
            if (Has(w, "wetter", "mond")) return Lock("JAR-14") ?? Weather();
            handled = false;
            return null;
        }

        private static string Extra59(List<string> w, PlayerControllerB me)
        {
            if (Extras.WantsBeast(w, out int bi)) return Lock("JAR-6") ?? Extras.Beast(bi);
            if (Extras.WantsExit(w)) return Extras.Exit(me);
            if (Extras.WantsShip(w)) return Extras.ShipWhere(me);
            if (Extras.WantsValue(w)) return Lock("JAR-4") ?? Extras.Value(me);
            if (Extras.WantsDoorTime(w)) return Extras.DoorTime(me);
            if (Extras.WantsPower(w)) return Extras.Power(me);
            if (Extras.WantsHorn(w)) return Extras.Horn(me);
            if (Extras.WantsFlash(w)) return Extras.Flash(me);
            if (Extras.WantsMood(w)) return Extras.Mood(me);
            if (Extras.WantsAlone(w)) return Extras.Alone(me);
            if (Extras.WantsBefore(w)) return Extras.Before(me);
            if (Extras.WantsStory(w)) return Extras.Story();
            if (Extras.WantsAfraid(w)) return Extras.Afraid();
            if (Extras.WantsCompany(w)) return Extras.Company();
            if (Extras.WantsThere(w)) return Extras.There();
            return null;
        }

        // ---------- Ich selbst ----------
        internal static int Weight(PlayerControllerB me) => Mathf.RoundToInt(Mathf.Clamp(me.carryWeight - 1f, 0f, 100f) * 105f);

        private static string Drone(List<string> w, PlayerControllerB me)
        {
            if (!global::LethalFlow.Modules.Ship.DroneLoot.Installed) return L.J("Die Drohne ist ausgeschaltet.", "The drone is switched off.");
            var lk = Lock("SCH-6"); if (lk != null) return lk;   // 0.71 Lastendrohne
            if (InOrbit) return L.J("Wir sind im All.", "We are in space.");
            if (!(Link.AtShip(me) || Link.Walkie(me))) return NoLinkHint(me);
            // Drohnen-Befehle laufen ohne Rückfrage, auch „Drohne“ allein
            return global::LethalFlow.Modules.Ship.DroneLoot.JarvisCmd();
        }

        private static string Status(PlayerControllerB me)
        {
            string stamina = me.sprintMeter > 0.8f ? L.J("voll", "full") : me.sprintMeter > 0.4f ? L.J("halb", "half") : L.J("fast leer", "almost empty");
            var s = L.J($"{me.health} Leben, Ausdauer {stamina}, {Weight(me)} Pfund.", $"{me.health} health, stamina {stamina}, {Weight(me)} pounds.");
            if (me.criticallyInjured || me.bleedingHeavily) s += L.J(" Du bist schwer verletzt.", " You are badly hurt.");
            return s;
        }

        private static string Health(PlayerControllerB me)
        {
            if (me.criticallyInjured || me.bleedingHeavily) return L.J($"Du hast {me.health} Leben und blutest. Ab ins Schiff!", $"You have {me.health} health and you're bleeding. Get to the ship!");
            if (me.health >= Skills.ThickSkin.Max(me)) return L.J("Du bist kerngesund.", "You are perfectly healthy.");
            int max = Skills.ThickSkin.Max(me);
            if (max > 100) return L.J($"Du hast {me.health} von {max} Leben.", $"You have {me.health} of {max} health.");
            return L.J($"Du hast {me.health} Leben.", $"You have {me.health} health.");
        }

        private static string Inventory(PlayerControllerB me)
        {
            var items = Link.Items(me).Where(i => i != null && i.itemProperties != null).Select(i => ItemName(i.itemProperties.itemName)).ToList();
            if (items.Count == 0) return L.J("Deine Taschen sind leer.", "Your pockets are empty.");
            return L.J("Du hast: ", "You have: ") + string.Join(", ", items) + ".";
        }

        private static string Batteries(PlayerControllerB me)
        {
            // 0.27: "Akku?" sagt zuerst den Ladestand des Geräts in der Hand
            var held = me.currentlyHeldObjectServer;
            if (held != null && held.itemProperties != null && held.itemProperties.requiresBattery && held.insertedBattery != null)
                return BatteryText(held) + ".";
            var list = new List<string>();
            foreach (var i in Link.Items(me))
            {
                if (i == null || i.itemProperties == null || !i.itemProperties.requiresBattery || i.insertedBattery == null) continue;
                list.Add(BatteryText(i));
            }
            string start = held != null && held.itemProperties != null ? L.J($"{ItemName(held.itemProperties.itemName)} hat keinen Akku. ", $"{ItemName(held.itemProperties.itemName)} has no battery. ") : "";
            if (list.Count == 0) return start + L.J("Du trägst nichts mit Akku.", "You aren't carrying anything with a battery.");
            return start + string.Join(", ", list) + ".";
        }

        private static string BatteryText(GrabbableObject i)
        {
            int pct = Mathf.RoundToInt(Mathf.Clamp01(i.insertedBattery.charge) * 100f);
            return i.insertedBattery.empty || pct <= 0 ? L.J($"{ItemName(i.itemProperties.itemName)} ist leer", $"{ItemName(i.itemProperties.itemName)} is empty") : L.J($"{ItemName(i.itemProperties.itemName)} {pct} Prozent", $"{ItemName(i.itemProperties.itemName)} {pct} percent");
        }

        // ---------- 0.27: Wiederbeleben am Bett ----------
        private static bool reviveHooked;

        private static string Revive(List<string> w, PlayerControllerB me)
        {
            if (!Gameplay.LateGame.BedRevive.Active) return L.J("Wiederbeleben am Bett ist ausgeschaltet.", "Reviving at the bed is switched off.");
            var lk = Lock("CRW-8"); if (lk != null) return lk;   // Skill-Tree: Jarvis-Sanitäter
            if (!reviveHooked)
            {
                reviveHooked = true;
                Gameplay.LateGame.BedRevive.OnResult += (ok, text) => ShipLog.Say(text);
            }
            if (InOrbit) return L.J("Im All wachen alle von selbst wieder auf.", "In space everyone wakes up on their own.");
            var named = Names.Find(w, me);
            var body = Gameplay.LateGame.BedRevive.HeldBody(me);
            var target = Gameplay.LateGame.BedRevive.BodyPlayer(body);
            // 0.71 Jarvis-Sanitäter (CRW-8): ohne Körper in der Hand reicht eine Leiche, die im Schiff liegt
            if (body == null || target == null)
            {
                var inShip = Gameplay.LateGame.BedRevive.BodiesInShip();
                var pick = named != null ? inShip.FirstOrDefault(b => Gameplay.LateGame.BedRevive.BodyPlayer(b) == named) : (inShip.Count == 1 ? inShip[0] : null);
                if (pick != null) return ReviveInShip(pick, me);
                if (named == null && inShip.Count > 1) return L.J("Im Schiff liegen mehrere. Wen soll ich zurückholen?", "There are several in the ship. Who should I bring back?");
                // Mystery-Regel: ohne Leiche im Schiff verrät Jarvis nicht, ob jemand tot ist
                return named != null ? L.J($"Dafür muss {Names.SpokenName(named)} im Schiff liegen.", $"{Names.SpokenName(named)} has to be lying in the ship for that.") : L.J("Dafür muss eine Leiche im Schiff liegen.", "There has to be a body in the ship for that.");
            }
            string who = Names.SpokenName(target);
            if (named != null && named != target) return L.J($"Du trägst nicht {Names.SpokenName(named)}, sondern {who}.", $"You are not carrying {Names.SpokenName(named)}, but {who}.");
            if (!target.isPlayerDead) return L.J($"{who} braucht keine Wiederbelebung.", $"{who} doesn't need reviving.");
            if (!Gameplay.LateGame.BedRevive.NearBed(me)) return L.J($"Bring {who} zum Bett im Schiff.", $"Bring {who} to the bed in the ship.");
            int cost = Gameplay.LateGame.BedRevive.Cost();
            var t = Object.FindObjectOfType<Terminal>();
            int credits = t != null ? t.groupCredits : 0;
            if (credits < cost) return L.J($"{who} wiederbeleben kostet {cost} Credits, ihr habt nur {credits}.", $"Reviving {who} costs {cost} credits, you only have {credits}.");
            int id = Gameplay.LateGame.BedRevive.BodyId(body);
            Dialog.Ask(ans => Ship.IsYes(ans) || Has(ans, ReviveWords) ? DoRevive(id, me) : null);
            return cost > 0 ? L.J($"{who} wiederbeleben kostet {cost} Credits. Soll ich?", $"Reviving {who} costs {cost} credits. Shall I?") : L.J($"{who} wiederbeleben ist gratis. Soll ich?", $"Reviving {who} is free. Shall I?");
        }

        private static string ReviveInShip(RagdollGrabbableObject body, PlayerControllerB me)
        {
            var target = Gameplay.LateGame.BedRevive.BodyPlayer(body);
            string who = Names.SpokenName(target);
            if (!Ship.NearShip(me)) return L.J($"Komm erst zum Schiff, dann hole ich {who} zurück.", $"Come to the ship first, then I'll bring {who} back.");
            int cost = Gameplay.LateGame.BedRevive.Cost();
            var t = Object.FindObjectOfType<Terminal>();
            int credits = t != null ? t.groupCredits : 0;
            if (credits < cost) return L.J($"{who} wiederbeleben kostet {cost} Credits, ihr habt nur {credits}.", $"Reviving {who} costs {cost} credits, you only have {credits}.");
            int id = Gameplay.LateGame.BedRevive.BodyId(body);
            Dialog.Ask(ans => Ship.IsYes(ans) || Has(ans, ReviveWords) ? DoReviveInShip(id) : null);
            return cost > 0 ? L.J($"{who} wiederbeleben kostet {cost} Credits. Soll ich?", $"Reviving {who} costs {cost} credits. Shall I?") : L.J($"{who} wiederbeleben ist gratis. Soll ich?", $"Reviving {who} is free. Shall I?");
        }

        private static string DoReviveInShip(int id)
        {
            if (Gameplay.LateGame.BedRevive.BodyInShip(id) == null) return L.J("Die Leiche liegt nicht mehr im Schiff.", "The body is no longer in the ship.");
            Gameplay.LateGame.BedRevive.Request(id, true, inShip: true);
            return "";
        }

        private static string DoRevive(int id, PlayerControllerB me)
        {
            var body = Gameplay.LateGame.BedRevive.HeldBody(me);
            if (body == null || Gameplay.LateGame.BedRevive.BodyId(body) != id) return L.J("Du hast den Körper nicht mehr in der Hand.", "You're not holding the body anymore.");
            if (!Gameplay.LateGame.BedRevive.NearBed(me)) return L.J("Du bist zu weit vom Bett weg.", "You are too far from the bed.");
            Gameplay.LateGame.BedRevive.Request(id, true);
            return "";   // Antwort kommt vom Host: "Sam ist wieder da." oder der Grund
        }

        internal static string ItemName(string n)
        {
            switch ((n ?? "").ToLowerInvariant())
            {
                case "flashlight": return "Taschenlampe";
                case "pro-flashlight": return "Profi-Lampe";
                case "walkie-talkie": return "Walkie-Talkie";
                case "shovel": return "Schaufel";
                case "stun grenade": return "Blendgranate";
                case "spray paint": return "Sprühdose";
                case "lockpicker": return "Dietrich";
                case "key": return "Schlüssel";
                case "extension ladder": return "Ausziehleiter";
                case "tzp-inhalant": return "T Z P";
                case "zap gun": return "Elektro-Pistole";
                case "shotgun": return "Schrotflinte";
                case "ammo": return "Munition";
                case "kitchen knife": return "Messer";
                case "laser pointer": return "Laserpointer";
                case "radar-booster": return "Radar-Booster";
                case "weed killer": return "Unkrautvernichter";
                case "belt bag": return "Gürteltasche";
                default: return n;
            }
        }

        // ---------- Zeit, Schiff, Quote ----------
        internal static bool InOrbit => StartOfRound.Instance != null && StartOfRound.Instance.inShipPhase;

        internal static int ClockMinutes()
        {
            var t = TimeOfDay.Instance;
            if (t == null) return -1;
            return (int)(t.normalizedTimeOfDay * (60f * t.numberOfHours)) + 360;
        }

        private static string Clock(PlayerControllerB me)
        {
            if (InOrbit) return L.J("Wir sind im Orbit, hier läuft keine Uhr.", "We are in orbit, no clock runs here.");
            int m = ClockMinutes();
            if (m < 0) return L.J("Ich weiß es nicht.", "I don't know.");
            if (me.isInsideFactory) return L.J("Hier drin sehe ich keine Uhr. ", "I can't see a clock in here. ") + VagueTime(m / 60);
            int h = m / 60, min = m % 60;
            if (h >= 24) return L.J("Es ist Mitternacht.", "It's midnight.");
            return min == 0 ? L.J($"Es ist {h} Uhr.", $"It's {h} o'clock.") : L.J($"Es ist {h} Uhr {min}.", $"It's {h}:{min:00}.");
        }

        internal static string VagueTime(int hour)
        {
            if (hour < 11) return L.J("Draußen dürfte noch Vormittag sein.", "Outside it should still be morning.");
            if (hour < 14) return L.J("Ich schätze, Mittag.", "I'd guess noon.");
            if (hour < 17) return L.J("Ich schätze, Nachmittag.", "I'd guess afternoon.");
            if (hour < 20) return L.J("Draußen wird es wohl Abend.", "Outside it's probably getting evening.");
            if (hour < 22) return L.J("Ich glaube, es wird spät.", "I think it's getting late.");
            return L.J("Ich hab das Gefühl, wir sollten gehen.", "I have a feeling we should go.");
        }

        private static string Quota()
        {
            var t = TimeOfDay.Instance;
            if (t == null) return L.J("Ich weiß es nicht.", "I don't know.");
            string days = t.daysUntilDeadline <= 0 ? L.J("heute ist der letzte Tag", "today is the last day") : t.daysUntilDeadline == 1 ? L.J("noch ein Tag", "one day left") : L.J($"noch {t.daysUntilDeadline} Tage", $"{t.daysUntilDeadline} days left");
            if (t.quotaFulfilled >= t.profitQuota) return L.J($"Die Quote ist erfüllt, {t.quotaFulfilled} von {t.profitQuota}.", $"The quota is met, {t.quotaFulfilled} of {t.profitQuota}.");
            return L.J($"{t.quotaFulfilled} von {t.profitQuota} Credits, {days}.", $"{t.quotaFulfilled} of {t.profitQuota} credits, {days}.");
        }

        private static Terminal terminal;
        private static string Credits()
        {
            if (terminal == null) terminal = Object.FindObjectOfType<Terminal>();
            if (terminal == null) return L.J("Ich erreiche das Terminal nicht.", "I can't reach the terminal.");
            return L.J($"Ihr habt {terminal.groupCredits} Credits.", $"You have {terminal.groupCredits} credits.");
        }

        internal static bool ShipLink(PlayerControllerB me) => me != null && (InOrbit || Ship.NearShip(me)); // 0.24: Schiffsnähe wie beim Bestellen

        internal static int ShipScrap() => LethalFlow.Common.ShipActions.ShipScrap();

        private static string Loot(PlayerControllerB me)
        {
            if (!ShipLink(me)) return World.LootHere(me) + " " + ShipLoot();
            return ShipLoot();
        }

        private static string ShipLoot()
        {
            int sum = ShipScrap();
            var t = TimeOfDay.Instance;
            var s = sum == 0 ? L.J("Im Schiff liegt keine Beute.", "There's no loot in the ship.") : L.J($"Im Schiff liegt Beute für {sum} Credits.", $"There's loot worth {sum} credits in the ship.");
            if (t != null && sum > 0 && t.quotaFulfilled < t.profitQuota)
            {
                int missing = t.profitQuota - t.quotaFulfilled - sum;
                s += missing > 0 ? L.J($" Für die Quote fehlen noch {missing}.", $" {missing} still missing for the quota.") : L.J(" Das reicht für die Quote.", " That's enough for the quota.");
            }
            return s;
        }

        internal static string MoonName()
        {
            var lvl = StartOfRound.Instance != null ? StartOfRound.Instance.currentLevel : null;
            var name = lvl != null ? lvl.PlanetName ?? "" : "";
            int sp = name.IndexOf(' ');
            if (sp > 0 && char.IsDigit(name[0])) name = name.Substring(sp + 1);
            return name.Length > 0 ? name : L.J("dem Mond", "the moon");
        }

        internal static string WeatherWord(LevelWeatherType t)
        {
            switch (t)
            {
                case LevelWeatherType.DustClouds: return L.J("Staubwolken", "dust clouds");
                case LevelWeatherType.Rainy: return L.J("Regen", "rain");
                case LevelWeatherType.Stormy: return L.J("Gewitter", "thunderstorms");
                case LevelWeatherType.Foggy: return L.J("Nebel", "fog");
                case LevelWeatherType.Flooded: return L.J("Überflutung", "flooding");
                case LevelWeatherType.Eclipsed: return L.J("Sonnenfinsternis", "an eclipse");
                default: return L.J("klar", "clear");
            }
        }

        private static string Weather()
        {
            var lvl = StartOfRound.Instance != null ? StartOfRound.Instance.currentLevel : null;
            if (lvl == null) return L.J("Ich weiß es nicht.", "I don't know.");
            // 0.77.9: ohne reparierte Antenne keine Wetterdaten
            if (!LethalFlow.Modules.Ship.AntennaWeather.Known) return L.J("Keine Wetterdaten. Die Antenne auf dem Dach ist kaputt.", "No weather data. The antenna on the roof is broken.");
            var name = MoonName();
            string w;
            switch (lvl.currentWeather)
            {
                case LevelWeatherType.DustClouds: w = L.J("Staubwolken", "dust clouds"); break;
                case LevelWeatherType.Rainy: w = L.J("Regen", "rain"); break;
                case LevelWeatherType.Stormy: w = L.J("Gewitter", "thunderstorms"); break;
                case LevelWeatherType.Foggy: w = L.J("Nebel", "fog"); break;
                case LevelWeatherType.Flooded: w = L.J("Überflutung", "flooding"); break;
                case LevelWeatherType.Eclipsed: w = L.J("Sonnenfinsternis", "an eclipse"); break;
                default: w = L.J("klares Wetter", "clear weather"); break;
            }
            w += Gameplay.LateGame.WeatherBonus.Spoken(lvl.currentWeather); // 0.42.8: Wetter-Bonus mit ansagen
            if (lvl.currentWeather == LevelWeatherType.Eclipsed) w += L.J(". Viel Glück", ". Good luck");
            // 0.29: im Orbit auch, wie oft die Crew schon dort war
            string seen = InOrbit ? World.Visits(lvl, name) : "";
            return seen.Length > 0 ? $"{name}, {w}. {seen}" : $"{name}, {w}.";
        }

        // ---------- Andere Spieler ----------
        // 0.52: Walkie dabei, aber aus → daran erinnern
        internal static string NoLinkHint(PlayerControllerB me) =>
            Link.Items(me).Any(i => i is WalkieTalkie) ? Facility.WalkieHint(me) ?? NoLink : NoLink;
        internal const string NoLink = "Kein Kontakt zum Schiff, das kann ich hier nicht abrufen.";

        private static string Connection(List<string> w, PlayerControllerB me)
        {
            if (!ShipLink(me)) return NoLink;
            var target = Names.Find(w, me);
            if (target != null) return Tracker.Describe(target);
            if (w.Contains("verbindung") && !w.Contains("verbindungen") && !w.Contains("mannschaft")) return L.J("Wen meinst du?", "Who do you mean?");
            var lines = new List<string>();
            foreach (var p in Names.Others(me)) lines.Add(Tracker.Short(p));
            if (lines.Count == 0) return L.J("Außer dir ist niemand an Bord.", "Nobody but you is on board.");
            return string.Join(", ", lines) + ".";
        }

        // ---------- Nachrichten (0.19: freier Text, Rückfragen "An wen?" / "Was soll ich schreiben?") ----------
        private static readonly string[] MsgFill = { "dann", "denn", "jetzt", "schnell", "ne", "einer", "folgende", "folgendes", "die", "der", "den", "dem", "zu", "für" };
        private static readonly string[] MsgWords = { "nachricht", "nachrichten", "an", "alle", "allen", "sende", "senden", "send", "schick", "schicke", "schicken", "schreib", "schreibe", "schreiben", "sag", "sage", "sagen", "ihm", "ihr", "bitte", "eine", "kannst", "du", "mal" };

        private static string MsgText(List<string> w, PlayerControllerB me, bool strip)
        {
            int idx = -1, best = 0;
            for (int i = 0; i < Phrases.Length; i++)
            {
                int hits = Phrases[i].keys.Count(w.Contains);
                if (hits == Phrases[i].keys.Length && hits > best) { best = hits; idx = i; }
            }
            // feste Sätze nur, wenn sonst kaum etwas gesagt wurde ("Nachricht an Sam Hilfe")
            var nameWords = new HashSet<string>(Names.AllSpokenWords());
            // 0.48: nur den Befehlsteil vorne abschneiden ("sag Sam, dass …"), damit "an", "du", "ihm" im Text bleiben
            var rest = w.Where(x => x != Jarvis.Hotword).ToList();
            if (strip)
            {
                // 0.64 (Runde 12.11.: "schreibe eine nachricht an alle" ging als Text raus, weil Whisper "schaibereine" hörte):
                // alles bis einschließlich "Nachricht" vorne abschneiden, danach Befehlswörter, Namen und Füllwörter
                int n = rest.FindIndex(x => x == "nachricht" || x == "nachrichten");
                if (n >= 0 && n <= 3) rest = rest.Skip(n + 1).ToList();
                rest = rest.SkipWhile(x => MsgWords.Contains(x) || nameWords.Contains(x) || MsgFill.Contains(x) || SelfWords.Contains(x)).ToList();
            }
            if (idx >= 0 && rest.Count <= Phrases[idx].keys.Length + 1) return Phrases[idx].text;
            if (rest.Count == 0) return "";
            if (L.JarvisEn && strip) { var en = EnInput.MessageText(nameWords); if (!string.IsNullOrEmpty(en)) return en; }   // 0.75: englische Nachricht aus dem Original
            if (L.JarvisEn) { var t = string.Join(" ", rest); return t.Length == 0 ? "" : char.ToUpperInvariant(t[0]) + t.Substring(1) + "."; }   // 0.75: diktiert (englisch, unverändert)
            return Rephrase.Make(rest, strip);
        }

        // 0.48: "Jarvis, sag Sam, dass …" / "schreib allen …" ohne das Wort "Nachricht"
        private static readonly string[] TellWords = { "sag", "sage", "sagen", "schreib", "schreibe", "schick", "schicke", "frag", "frage", "richte", "melde" };
        private static bool TellsSomeone(List<string> w, PlayerControllerB me)
        {
            int i = w.FindIndex(x => TellWords.Contains(x));
            if (i < 0 || i > 2 || w.Count < i + 2) return false;
            var after = w.Skip(i + 1).Take(3).ToList();
            return after.Contains("alle") || after.Contains("allen") || Names.Find(after, me) != null;
        }

        // ---------- 0.49: KI ----------
        internal static bool IsKiToggle(List<string> w) => w.Contains("ki") && w.Count <= 5;

        /// <summary>Nachricht, die die KI formuliert hat. an = Name, "alle" oder "mich".</summary>
        internal static string KiMessage(string an, string text, PlayerControllerB me)
        {
            text = (text ?? "").Trim();
            if (text.Length > 120) text = text.Substring(0, 120);
            var key = (an ?? "").Trim().ToLowerInvariant();
            PlayerControllerB target;
            if (key == "alle" || key == "allen") target = null;
            else if (key == "mich" || key == "mir" || key == "ich") target = me;
            else
            {
                target = Names.Others(me).FirstOrDefault(p => string.Equals(Names.SpokenName(p), an.Trim(), StringComparison.OrdinalIgnoreCase))
                         ?? Names.Find(key.Split(' ').ToList(), me);
                if (target == null) return Names.Others(me).Any() ? L.J("Ich weiß nicht, wen du meinst.", "I don't know who you mean.") : L.J("Außer dir ist niemand da.", "Nobody but you is here.");
            }
            if (text.Length == 0) return AskText(target, "", me);   // 0.64: Text fehlt -> nachfragen statt erfinden
            return Deliver(target, text, me);
        }

        // ---------- 0.48: Schiffsstatus und Tipp ----------
        private static string ShipStatus(PlayerControllerB me)
        {
            if (!(InOrbit || Link.AtShip(me) || Link.Walkie(me))) return NoLinkHint(me);
            var parts = new List<string>();
            parts.Add(InOrbit ? L.J($"Wir sind im Orbit über {MoonName()}.", $"We are in orbit above {MoonName()}.") : L.J($"Wir stehen auf {MoonName()}.", $"We are standing on {MoonName()}."));
            if (!InOrbit) parts.Add(Clock(me));
            parts.Add(ShipLoot());
            parts.Add(Quota());
            parts.Add(Credits());
            return string.Join(" ", parts);
        }

        private static string WhatNow(PlayerControllerB me)
        {
            var t = TimeOfDay.Instance;
            var sor = StartOfRound.Instance;
            if (t == null || sor == null) return L.J("Ich weiß es auch nicht.", "I don't know either.");
            int open = t.profitQuota - t.quotaFulfilled;
            bool company = sor.currentLevel != null && !sor.currentLevel.planetHasTime;
            if (InOrbit)
            {
                if (open > 0 && t.daysUntilDeadline <= 0) return L.J("Heute ist der letzte Tag. Fliegt zur Firma und verkauft die Beute.", "Today is the last day. Fly to the Company and sell the loot.");
                return L.J("Sucht euch einen Mond aus und landet. Sag zum Beispiel: zufälliger Mond.", "Pick a moon and land. Say for example: random moon.");
            }
            if (company) return open > 0 ? L.J("Bringt die Beute zum Schalter und verkauft sie.", "Bring the loot to the counter and sell it.") : L.J("Die Quote ist erfüllt. Wir können wieder los.", "The quota is met. We can go again.");
            int m = ClockMinutes();
            if (m >= 21 * 60) return L.J("Es wird spät. Alle zurück zum Schiff.", "It's getting late. Everyone back to the ship.");
            if (me.isInsideFactory) return L.J("Sucht weiter nach Beute und merkt euch den Rückweg. Wenn ihr euch verlauft, sag: zeig mir den Rückweg.", "Keep looking for loot and remember the way back. If you get lost, say: show me the way back.");
            if (open > 0 && ShipScrap() >= open) return L.J("Im Schiff liegt genug für die Quote. Jede weitere Beute ist Bonus.", "There's enough in the ship for the quota. Every extra piece of loot is a bonus.");
            return L.J("Rein ins Gebäude und Beute suchen. Ich passe auf das Schiff auf.", "Into the building and look for loot. I'll watch the ship.");
        }

        private static readonly string[] SelfWords = { "mich", "mir", "selbst" };

        private static string Info(List<string> w, PlayerControllerB me)
        {
            if (InOrbit) return L.J("Wir sind im All.", "We are in space.");
            var target = Names.Find(w, me);
            if (target != null) return ShipLog.Info(target, me);
            if (!Names.Others(me).Any()) return L.J("Außer dir ist niemand da.", "Nobody but you is here.");
            Dialog.Ask(a => { var t = Names.Find(a, me); return t == null ? null : ShipLog.Info(t, me); });
            return L.J("Über wen willst du etwas wissen?", "Who do you want to know about?");
        }

        private static string Message(List<string> w, PlayerControllerB me)
        {
            bool all = w.Contains("alle") || w.Contains("allen");
            PlayerControllerB target = all ? null : Names.Find(w, me);
            // 0.24: "Nachricht an mich" = Notiz in den eigenen Chat (gleiche Regel wie für andere)
            if (!all && target == null && Has(w, SelfWords)) return AskText(me, MsgText(w.Where(x => !SelfWords.Contains(x)).ToList(), me, true), me);
            if (!all && target == null)
            {
                var others = Names.Others(me).ToList();
                if (others.Count == 0) return L.J("Außer dir ist niemand da. Sag Nachricht an mich, dann schreibe ich dir eine Notiz.", "Nobody but you is here. Say message to me, and I'll write you a note.");
                if (others.Count == 1) target = others[0];
                else
                {
                    var text0 = MsgText(w, me, true);
                    Dialog.Ask(a =>
                    {
                        bool toAll = a.Contains("alle") || a.Contains("allen");
                        var t = toAll ? null : Names.Find(a, me);
                        if (!toAll && t == null && Has(a, SelfWords)) t = me;
                        if (!toAll && t == null) return null;
                        return AskText(t, text0, me);
                    });
                    return L.J("An wen soll die Nachricht gehen?", "Who should the message go to?");
                }
            }
            return AskText(target, MsgText(w, me, true), me);
        }

        private static string Who(PlayerControllerB target, PlayerControllerB me) =>
            target == null ? "allen" : target == me ? "dir" : Names.SpokenName(target);

        private static string AskText(PlayerControllerB target, string text, PlayerControllerB me)
        {
            if (text.Length > 0) return Deliver(target, text, me);
            // 0.24: Diktat – Jarvis hört bis zu 10 Sekunden zu und schickt nach 2 Sekunden Stille ab
            Dialog.AskDictation(a =>
            {
                var t = MsgText(a, me, false);
                return t.Length == 0 ? null : Deliver(target, t, me);
            });
            // 0.64: immer dieselbe Rückfrage
            return L.J("Wie lautet die Nachricht?", "What's the message?");
        }

        /// <summary>Mit Verbindung sofort senden, sonst fragen, ob für später speichern.</summary>
        internal static string Deliver(PlayerControllerB target, string text, PlayerControllerB me)
        {
            if (JarvisNet.CanRadio(me)) return SendMsg(target, text, me);
            // 0.48: ohne Walkie sofort speichern, ohne Rückfrage
            Link.Queue(() => JarvisNet.Send(target, text), true);
            var hint = Link.Items(me).Any(i => i is WalkieTalkie) ? Facility.WalkieHint(me) : null; // 0.52: Walkie dabei, aber aus
            return L.J("Nachricht gespeichert! Sende ich, wenn du in der Nähe des Schiffes bist!", "Message saved! I'll send it when you're near the ship!") + (hint != null ? " " + hint : "");
        }

        private static string SendMsg(PlayerControllerB target, string text, PlayerControllerB me)
        {
            if (!JarvisNet.Send(target, text)) return L.J("Warte kurz, die letzte Nachricht ist noch unterwegs.", "Wait a moment, the last message is still on its way.");
            return target == me ? L.J("Notiz ist in deinem Chat.", "The note is in your chat.") : L.J($"Nachricht an {Who(target, me)} raus.", $"Message to {Who(target, me)} sent.");
        }
    }
}
