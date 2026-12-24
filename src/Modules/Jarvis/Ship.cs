// Jarvis: Schiffsbefehle und Einkaufen (eigener Code, 0.15).
// Alles nur in Schiffsnähe (im Schiff, im Orbit oder draußen nahe am Schiff, nicht im Gebäude).
// Ausgelöst wird über die vorhandenen Spielfunktionen, also so, als hätte jemand den Knopf gedrückt oder am Terminal gekauft.
// Rückfragen ("Wie viele?", "Bestellen?") laufen über Dialog: die nächste Antwort ohne Hotword wird dorthin geleitet.

using LethalFlow.Common;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;
using LethalFlow.Net;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Jarvis
{
    // ---------- Rückfragen ----------
    internal static class Dialog
    {
        /// <summary>Antwort-Auswertung: null = keine passende Antwort (weiter warten), sonst Antworttext ("" = still).</summary>
        private static Func<List<string>, string> handler;
        internal static float Until;          // Ablauf (Time.unscaledTime), wird nach dem Sprechen verlängert
        internal static bool Active => handler != null;

        internal static float AskedAt;        // für den Hinweis-Piep nach der Frage
        internal static bool Beeped;
        internal static void Ask(Func<List<string>, string> onAnswer) { handler = onAnswer; Until = -1f; AskedAt = UnityEngine.Time.unscaledTime; Beeped = false; Dictating = false; }
        internal static void Clear() { handler = null; Dictating = false; Collected.Clear(); }

        // 0.24: Diktat (Nachrichtentext). Alles Gehörte wird gesammelt; Ende nach 2 s Stille oder spätestens 10 s (JarvisBehaviour).
        internal static bool Dictating;
        internal static float DictStart = -1f, LastHeard = -1f;
        internal static readonly List<string> Collected = new List<string>();
        internal static void AskDictation(Func<List<string>, string> onText)
        {
            Ask(onText);
            Dictating = true; DictStart = -1f; LastHeard = -1f; Collected.Clear();
        }

        /// <summary>Diktat beenden: Rückgabe null = nichts Verwertbares gehört.</summary>
        internal static string FinishDictation()
        {
            var words = Collected.ToList();
            var h = handler;
            Clear();
            if (h == null || words.Count == 0) return null;
            if (words.All(x => x == "nein" || x == "abbrechen" || x == "stopp" || x == "vergiss" || x == "es" || x == "no" || x == "cancel" || x == "stop" || x == "forget" || x == "it")) return L.J("Okay, abgebrochen.", "Okay, cancelled.");
            return h(words);
        }

        /// <summary>Gibt die Antwort zurück, oder null, wenn die Wörter keine Antwort auf die Frage sind.</summary>
        internal static string Answer(List<string> words)
        {
            if (handler == null) return null;
            if (Ship.IsNo(words)) { handler = null; return L.J("Okay, abgebrochen.", "Okay, cancelled."); }
            var h = handler;
            handler = null;
            var r = h(words);
            if (r == null && handler == null) handler = h; // keine Antwort: Frage bleibt offen
            return r;
        }
    }

    internal static class Ship
    {
        // ---------- Wortschatz ----------
        private static readonly string[] Verbs = { "bestelle", "bestell", "bestellen", "bestellt", "kaufe", "kauf", "kaufen", "brauche", "brauchen", "besorge", "besorg", "liefer", "liefere", "lieferung", "order", "ordern", "buy" };
        private static readonly string[] PriceWords = { "kostet", "kosten", "preis" };
        private static readonly string[] YesWords = { "ja", "jawohl", "genau", "bestätigt", "bestätige", "klar", "gerne", "gern", "sicher", "richtig", "okay", "mach", "macht", "yes", "jo", "jap", "los", "logo", "jawoll", "bitte" };
        private static readonly string[] NoWords = { "nein", "abbrechen", "stopp", "vergiss", "falsch", "no" };

        private static readonly Dictionary<string, int> Numbers = new Dictionary<string, int>
        {
            { "ein", 1 }, { "eine", 1 }, { "einen", 1 }, { "eins", 1 }, { "zwei", 2 }, { "drei", 3 }, { "vier", 4 }, { "fünf", 5 },
            { "sechs", 6 }, { "sieben", 7 }, { "acht", 8 }, { "neun", 9 }, { "zehn", 10 }, { "elf", 11 }, { "zwölf", 12 },
        };

        private sealed class Ware
        {
            public string Name;            // itemName im Spiel (englisch)
            public string AltName;         // 0.45: zweiter möglicher itemName (z. B. "Shells" aus dem Shop-Modul)
            public string One, Many;       // gesprochen: Einzahl, Mehrzahl
            public string Article;         // "eine"/"einen"/"ein" (Akkusativ)
            public string[] Singular, Plural;
            public string[] Need = new string[0]; // Wörter, die zusätzlich vorkommen müssen (z. B. "profi")
        }

        internal static IEnumerable<string> WareNames() => Wares.Select(w => w.One).Distinct(); // 0.49: für die KI

        private static readonly Ware[] Wares =
        {
            new Ware { Name = "Pro-flashlight", One = L.J("Profi-Taschenlampe", "pro flashlight"), Many = L.J("Profi-Taschenlampen", "pro flashlights"), Article = "eine", Singular = new[] { "taschenlampe", "lampe", "flash", "light", "lamp" }, Plural = new[] { "taschenlampen", "lampen", "lights" }, Need = new[] { "profi", "große", "grosse", "groß", "pro" } },
            new Ware { Name = "Flashlight", One = L.J("Taschenlampe", "flashlight"), Many = L.J("Taschenlampen", "flashlights"), Article = "eine", Singular = new[] { "taschenlampe", "lampe", "flash", "light", "lamp" }, Plural = new[] { "taschenlampen", "lampen", "lights" } },
            new Ware { Name = "Walkie-talkie", One = L.J("Walkie-Talkie", "walkie-talkie"), Many = L.J("Walkie-Talkies", "walkie-talkies"), Article = "ein", Singular = new[] { "walkie", "funkgerät" }, Plural = new[] { "funkgeräte" } },
            new Ware { Name = "Shovel", One = L.J("Schaufel", "shovel"), Many = L.J("Schaufeln", "shovels"), Article = "eine", Singular = new[] { "schaufel", "spaten" }, Plural = new[] { "schaufeln" } },
            new Ware { Name = "Lockpicker", One = L.J("Dietrich", "lockpicker"), Many = L.J("Dietriche", "lockpickers"), Article = "einen", Singular = new[] { "dietrich", "lock", "pick" }, Plural = new[] { "dietriche" } },
            new Ware { Name = "Stun grenade", One = L.J("Blendgranate", "stun grenade"), Many = L.J("Blendgranaten", "stun grenades"), Article = "eine", Singular = new[] { "granate", "blendgranate" }, Plural = new[] { "granaten", "blendgranaten" } },
            new Ware { Name = "Boombox", One = "Boombox", Many = L.J("Boomboxen", "boomboxes"), Article = "eine", Singular = new[] { "boombox", "musikbox", "radio", "lautsprecher", "box" }, Plural = new string[0] },
            new Ware { Name = "TZP-Inhalant", One = "T Z P", Many = "T Z P", Article = "ein", Singular = new[] { "droge", "drogen" }, Plural = new string[0] },
            new Ware { Name = "Zap gun", One = L.J("Elektroschocker", "zap gun"), Many = L.J("Elektroschocker", "zap guns"), Article = "einen", Singular = new[] { "elektroschocker", "schocker", "elektro", "gun" }, Plural = new string[0] },
            new Ware { Name = "Extension ladder", One = L.J("Leiter", "ladder"), Many = L.J("Leitern", "ladders"), Article = "eine", Singular = new[] { "leiter", "ladder", "extension" }, Plural = new[] { "leitern" } },
            new Ware { Name = "Radar-booster", One = L.J("Radar-Booster", "radar booster"), Many = L.J("Radar-Booster", "radar boosters"), Article = "einen", Singular = new[] { "radar", "verstärker" }, Plural = new string[0] },
            new Ware { Name = "Spray paint", One = L.J("Sprühdose", "spray can"), Many = L.J("Sprühdosen", "spray cans"), Article = "eine", Singular = new[] { "sprühdose", "spraydose", "farbe", "spray", "dose", "paint" }, Plural = new[] { "sprühdosen", "farben", "dosen" } },
            new Ware { Name = "Weed killer", One = L.J("Unkrautvernichter", "weed killer"), Many = L.J("Unkrautvernichter", "weed killers"), Article = "einen", Singular = new[] { "unkraut", "gift", "weed", "killer" }, Plural = new string[0] },
            new Ware { Name = "Belt bag", One = L.J("Gürteltasche", "belt bag"), Many = L.J("Gürteltaschen", "belt bags"), Article = "eine", Singular = new[] { "tasche", "gürtel", "belt", "bag" }, Plural = new[] { "taschen", "bags" } },
            // 0.45: Piggys Variety Mod (eigenes Paket): M4 heißt im Laden "Rifle"
            new Ware { Name = "Rifle", One = L.J("Sturmgewehr", "rifle"), Many = L.J("Sturmgewehre", "rifles"), Article = "ein", Singular = new[] { "sturmgewehr", "maschinengewehr", "rifle" }, Plural = new[] { "sturmgewehre" } },
            new Ware { Name = "Magazine", One = L.J("Magazin", "magazine"), Many = L.J("Magazine", "magazines"), Article = "ein", Singular = new[] { "magazin" }, Plural = new[] { "magazine" } },
            // 0.47: Revolver, Patronen und Axt (ebenfalls aus Piggys Variety Mod)
            new Ware { Name = "Revolver", One = "Revolver", Many = "Revolver", Article = "einen", Singular = new[] { "revolver", "pistole", "colt" }, Plural = new[] { "pistolen" } },
            new Ware { Name = "Bullet", One = L.J("Revolver-Patrone", "revolver bullet"), Many = L.J("Revolver-Patronen", "revolver bullets"), Article = "eine", Singular = new[] { "kugel", "bullet" }, Plural = new[] { "kugeln", "bullets" } },
            new Ware { Name = "Axe", One = L.J("Axt", "axe"), Many = L.J("Äxte", "axes"), Article = "eine", Singular = new[] { "axt", "beil", "axe" }, Plural = new[] { "äxte", "beile" } },
            new Ware { Name = "Shotgun", One = L.J("Schrotflinte", "shotgun"), Many = L.J("Schrotflinten", "shotguns"), Article = "eine", Singular = new[] { "schrotflinte", "flinte", "gewehr", "shotgun", "shot" }, Plural = new string[0] },
            new Ware { Name = "Ammo", AltName = "Shells", One = L.J("Packung Munition", "box of ammo"), Many = L.J("Packungen Munition", "boxes of ammo"), Article = "eine", Singular = new[] { "munition", "patrone", "shell" }, Plural = new[] { "patronen", "shells" } },
            // Jetpack zuletzt: "jetzt" ist ein Alltagswort und soll keine andere Ware verdrängen
            new Ware { Name = "Kitchen knife", One = L.J("Messer", "kitchen knife"), Many = L.J("Messer", "kitchen knives"), Article = "ein", Singular = new[] { "messer", "knife" }, Plural = new string[0] },
            new Ware { Name = "Jetpack", One = "Jetpack", Many = L.J("Jetpacks", "jetpacks"), Article = "ein", Singular = new[] { "jet", "jetzt", "rakete", "rucksack", "pack" }, Plural = new[] { "raketen" } },
        };

        private static readonly string[] ShipWords =
        {
            "licht", "lichter", "an", "aus", "einschalten", "ausschalten", "anmachen", "ausmachen",
            "tür", "türen", "tor", "auf", "zu", "öffnen", "öffne", "schließen", "schließe",
            "teleport", "beamen", "beam", "zurückholen", "zurück", "inverse", "invers", "umgekehrt",
            "hebel", "abheben", "abfliegen", "starten", "landen", "start", "anzug", "zufall", "zufällig", "kostüm", "outfit", "zufälliger", "zufälligen", "irgendein", "irgendeinen", "monde", "planet", "neuen", "neuer", "anderer", "zieh", "starte",
            "wie", "viele", "viel", "wieviel", "stück", "möchte", "möchtest", "kannst", "könntest", "bitte", "mir", "uns", "profi", "große", "grosse", "groß", "order", "buy", "please", "yes", "no",
        };

        internal static IEnumerable<string> Vocabulary() =>
            Verbs.Concat(PriceWords).Concat(YesWords).Concat(NoWords).Concat(Numbers.Keys).Concat(ShipWords)
                 .Concat(Wares.SelectMany(w => w.Singular.Concat(w.Plural).Concat(w.Need)));

        private static bool Has(List<string> w, params string[] any) => any.Any(w.Contains);
        internal static bool IsYes(List<string> w) => Has(w, YesWords) && !Has(w, NoWords) && !w.Contains("nicht");
        internal static bool IsNo(List<string> w) => Has(w, NoWords) || (w.Contains("nicht") && !Has(w, YesWords));

        private static int Number(List<string> w)
        {
            foreach (var x in w) if (Numbers.TryGetValue(x, out var n)) return n;
            return 0;
        }

        // ---------- Wo bin ich? ----------
        internal static bool NearShip(PlayerControllerB me)
        {
            if (me == null || me.isPlayerDead) return false;
            if (Commands.InOrbit || me.isInHangarShipRoom) return true;
            if (me.isInsideFactory) return false;
            var sor = StartOfRound.Instance;
            if (sor == null) return false;
            Vector3 p = me.transform.position;
            float d = sor.shipBounds != null ? Vector3.Distance(p, sor.shipBounds.ClosestPoint(p))
                    : sor.elevatorTransform != null ? Vector3.Distance(p, sor.elevatorTransform.position) : 999f;
            return d <= (Jarvis.CfgShipRange != null ? Jarvis.CfgShipRange.Value : 25f);
        }

        private const string TooFar = "Dafür musst du in der Nähe vom Schiff sein.";
        private static bool Allowed => HostSync.GetBool("jarvis.ship");
        private const string NotAllowed = "Der Host hat Schiffsbefehle für Jarvis abgeschaltet.";

        // ---------- Einstieg aus Commands.Execute ----------
        /// <summary>null = kein Schiffsbefehl.</summary>
        internal static string Try(List<string> w, PlayerControllerB me)
        {
            var ware = FindWare(w, out bool plural);
            if (ware != null && Has(w, PriceWords)) return Commands.Lock("JAR-13") ?? Price(ware, me, Math.Max(1, Number(w)));
            // Ohne Kauf-Wort nur bei klarer Menge ab zwei ("zwei Taschenlampen"), damit "ein"/"jetzt" nichts bestellen
            bool numberOnly = Number(w) >= 2 && !Has(w, "akku", "batterie", "jetzt", "licht", "lichter");
            if (ware != null && (Has(w, Verbs) || numberOnly)) return Commands.Lock("JAR-13") ?? Buy(ware, plural, Number(w), me);
            if (Has(w, Verbs) && ware == null) return L.J("Was soll ich bestellen? Zum Beispiel Taschenlampen, Schaufeln oder ein Walkie-Talkie.", "What should I order? For example flashlights, shovels or a walkie-talkie.");

            if (Has(w, "licht", "lichter")) return Commands.Lock("JAR-12") ?? Guard(me) ?? Lights(w);
            if (Has(w, "tür", "türen", "tor") && Has(w, "auf", "zu", "öffnen", "öffne", "schließen", "schließe")) return Commands.Lock("JAR-12") ?? Guard(me) ?? Door(w);
            // 0.30: "Jarvis, zeig Sam auf dem Terminal" (Modul Zwei Radarkarten: nur die Terminal-Karte) / "… auf dem Bildschirm" (großer Monitor)
            if (Has(w, "zeig", "verfolge", "folge") && Has(w, "terminal", "radar", "karte", "bildschirm", "schirm")) return Commands.Lock("JAR-12") ?? Guard(me) ?? ShowOnMap(w, me);
            if (Has(w, "inverse", "invers", "umgekehrt")) return Commands.Lock("JAR-15") ?? Guard(me) ?? Teleport(true, null, me);
            if (Has(w, "teleport", "beamen", "beam", "zurückholen") || (w.Contains("zurück") && Names.Find(w, me) != null))
                return Commands.Lock("JAR-15") ?? Guard(me) ?? Teleport(false, Names.Find(w, me), me);
            // 0.48: "Jarvis, zufälliger Mond" – Zufallsroute (billig oder gratis), mit Preis-Frage
            if (Has(w, "zufall", "zufällig", "zufälliger", "zufälligen", "irgendein", "irgendeinen") && Has(w, "mond", "monde", "flieg", "fliege", "fliegen", "route", "kurs", "planet"))
                return Commands.Lock("JAR-14") ?? Guard(me) ?? World.RandomRoute(me);
            var moon = World.FindMoon(w);
            if (World.WantsRoute(moon, w)) return Commands.Lock("JAR-14") ?? Guard(me) ?? World.Route(moon, me);
            if (Has(w, "hebel", "abheben", "abfliegen", "starten", "landen", "start")) return Commands.Lock("JAR-15") ?? Guard(me) ?? Lever(me, w.Contains("sofort"));
            if (Has(w, "anzug", "kostüm", "outfit") && Has(w, "zufall", "zufällig", "neuen", "neuer", "anderen", "anderer", "wechsel", "wechsle", "zieh")) return Commands.Lock("JAR-12") ?? Guard(me) ?? RandomSuit(me); // 0.48: "Anzug" allein reicht nicht mehr
            return null;
        }

        private static string ShowOnMap(List<string> w, PlayerControllerB me)
        {
            var target = Names.Find(w, me) ?? (Has(w, "mich", "mir") ? me : null);
            if (target == null) return L.J("Wen soll ich zeigen?", "Who should I show?");
            string who = target == me ? "dich" : Names.SpokenName(target);
            var tr = LethalFlow.Modules.Ship.TwoRadar.TwoRadar.Active ? LethalFlow.Modules.Ship.TwoRadar.TwoRadar.TerminalMapRenderer : null;
            bool term = w.Contains("terminal") && tr != null;
            var map = term ? tr : StartOfRound.Instance.mapScreen;
            if (map == null) return L.J("Ich erreiche den Monitor nicht.", "I can't reach the monitor.");
            int idx = map.radarTargets.FindIndex(r => r != null && r.transform == target.transform);
            if (idx < 0) return L.J($"{(target == me ? "Du bist" : who + " ist")} nicht auf dem Radar.", $"{(target == me ? "You are" : who + " is")} not on the radar.");
            if (term) LethalFlow.Modules.Ship.TwoRadar.TwoRadar.StartTargetTransition(tr, idx);
            else map.SwitchRadarTargetAndSync(idx);
            return term ? L.J($"Auf dem Terminal siehst du jetzt {(target == me ? "dich selbst" : who)}.", $"The terminal now shows {(target == me ? "you" : who)}.") : L.J($"Der Monitor zeigt jetzt {who}.", $"The monitor now shows {who}.");
        }

        private static string Guard(PlayerControllerB me)
        {
            if (!Allowed) return NotAllowed;
            if (!NearShip(me)) return TooFar;
            return null;
        }

        // ---------- Einkaufen ----------
        private static Terminal terminal;
        private static Terminal Term => terminal != null ? terminal : (terminal = Object.FindObjectOfType<Terminal>());

        private static Ware FindWare(List<string> w, out bool plural)
        {
            plural = false;
            foreach (var ware in Wares)
            {
                if (ware.Need.Length > 0 && !Has(w, ware.Need)) continue;
                if (Has(w, ware.Plural)) { plural = true; return ware; }
                if (Has(w, ware.Singular)) return ware;
            }
            return null;
        }

        private static int Index(Ware ware)
        {
            var t = Term;
            if (t == null || t.buyableItemsList == null) return -1;
            for (int i = 0; i < t.buyableItemsList.Length; i++)
            {
                var it = t.buyableItemsList[i];
                if (it != null && (string.Equals(it.itemName, ware.Name, StringComparison.OrdinalIgnoreCase) || (ware.AltName != null && string.Equals(it.itemName, ware.AltName, StringComparison.OrdinalIgnoreCase)))) return i;
            }
            return -1;
        }

        private static int Cost(int idx, int n)
        {
            var t = Term;
            int sale = t.itemSalesPercentages != null && idx < t.itemSalesPercentages.Length ? t.itemSalesPercentages[idx] : 100;
            return (int)(t.buyableItemsList[idx].creditsWorth * (sale / 100f) * n);
        }

        private static string Amount(Ware ware, int n) => n == 1 ? $"{(L.JarvisEn ? ("aeiou".IndexOf(char.ToLowerInvariant(ware.One[0])) >= 0 ? "an" : "a") : ware.Article)} {ware.One}" : $"{n} {ware.Many}";

        private static string Cap(string t) => string.IsNullOrEmpty(t) ? t : char.ToUpperInvariant(t[0]) + t.Substring(1);

        private static string Price(Ware ware, PlayerControllerB me, int n = 1)
        {
            int idx = Index(ware);
            if (idx < 0) return L.J($"{ware.Many} gibt es im Laden gerade nicht.", $"{ware.Many} aren't in the shop right now.");
            int sale = Term.itemSalesPercentages != null && idx < Term.itemSalesPercentages.Length ? Term.itemSalesPercentages[idx] : 100;
            var s = n > 1 ? L.J($"{n} {ware.Many} kosten {Cost(idx, n)} Credits.", $"{n} {ware.Many} cost {Cost(idx, n)} credits.")
                : L.J($"{ware.One} kostet {Cost(idx, 1)} Credits.", Cap(Amount(ware, 1)) + $" costs {Cost(idx, 1)} credits.");
            if (sale < 100) s += L.J($" Gerade {100 - sale} Prozent im Angebot.", $" Currently {100 - sale} percent off.");
            return s;
        }

        private static string Buy(Ware ware, bool plural, int n, PlayerControllerB me)
        {
            var g = Guard(me);
            if (g != null) return g;
            int idx = Index(ware);
            if (idx < 0) return L.J($"{ware.Many} gibt es im Laden gerade nicht.", $"{ware.Many} aren't in the shop right now.");
            if (n <= 0 && plural)
            {
                Dialog.Ask(ans =>
                {
                    int k = Number(ans);
                    if (k <= 0) return null;
                    return Buy(ware, false, k, JarvisBehaviour.Local);
                });
                return L.J($"Wie viele {ware.Many} möchtest du haben?", $"How many {ware.Many} would you like?");
            }
            if (n <= 0) n = 1;
            var t = Term;
            int free = 12 - t.numberOfItemsInDropship;
            if (t.vehicleInDropship) return L.J("Im Lieferschiff ist gerade ein Fahrzeug, da passt nichts mehr rein.", "There's a vehicle in the dropship right now, nothing else fits.");
            if (free <= 0) return L.J("Das Lieferschiff ist voll, mehr als zwölf Teile gehen nicht.", "The dropship is full, no more than twelve items.");
            if (n > free) return L.J($"Ins Lieferschiff passen nur noch {free} Teile.", $"Only {free} more items fit into the dropship.");
            int cost = Cost(idx, n);
            if (t.groupCredits < cost) return L.J($"{Amount(ware, n)} kosten {cost} Credits, ihr habt nur {t.groupCredits}.", $"{Amount(ware, n)} cost {cost} credits, you only have {t.groupCredits}.");
            if (!Jarvis.CfgBuyConfirm.Value) return DoBuy(ware, idx, n);
            Dialog.Ask(ans => IsYes(ans) || (FindWare(ans, out _) == ware && Has(ans, Verbs)) ? DoBuy(ware, idx, n) : null);
            return L.J($"{Amount(ware, n)} für {cost} Credits. Soll ich bestellen?", $"{Amount(ware, n)} for {cost} credits. Shall I order?");
        }

        private static string DoBuy(Ware ware, int idx, int n)
        {
            var me = JarvisBehaviour.Local;
            var g = Guard(me);
            if (g != null) return g;
            var t = Term;
            if (t == null) return L.J("Ich erreiche das Terminal nicht.", "I can't reach the terminal.");
            if (t.useCreditsCooldown) return L.J("Die letzte Bestellung wird noch bearbeitet, versuch es gleich nochmal.", "The last order is still being processed, try again in a moment.");
            int cost = Cost(idx, n);
            if (t.groupCredits < cost) return L.J($"Dafür reicht das Geld nicht mehr, ihr habt {t.groupCredits} Credits.", $"There's not enough money anymore, you have {t.groupCredits} credits.");
            if (12 - t.numberOfItemsInDropship < n) return L.J("Das Lieferschiff ist inzwischen zu voll.", "The dropship is too full by now.");

            t.groupCredits = Mathf.Clamp(t.groupCredits - cost, 0, 10000000);
            Stats.StatTracker.Spent(cost);
            for (int i = 0; i < n; i++) t.orderedItemsFromTerminal.Add(idx);
            t.numberOfItemsInDropship += n;
            if (!t.IsServer)
            {
                t.useCreditsCooldown = true;
                t.BuyItemsServerRpc(t.orderedItemsFromTerminal.ToArray(), t.groupCredits, t.numberOfItemsInDropship);
                t.orderedItemsFromTerminal.Clear();
            }
            else t.SyncGroupCreditsClientRpc(t.groupCredits, t.numberOfItemsInDropship);
            LethalFlowPlugin.Log.LogInfo($"[Jarvis] bestellt: {n}x {ware.Name} für {cost} Credits.");
            var when = Commands.InOrbit ? L.J("Kommt bei der nächsten Landung.", "Arrives at the next landing.") : L.J("Das Lieferschiff ist unterwegs.", "The dropship is on its way.");
            return L.J($"Bestellt: {Amount(ware, n)}. {when} Noch {t.groupCredits} Credits.", $"Ordered: {Amount(ware, n)}. {when} {t.groupCredits} credits left.");
        }

        // ---------- Licht ----------
        private static string Lights(List<string> w)
        {
            var l = ShipActions.Lights;
            if (l == null) return L.J("Ich finde den Lichtschalter nicht.", "I can't find the light switch.");
            bool on;
            if (Has(w, "aus", "ausschalten", "ausmachen")) on = false;
            else if (Has(w, "an", "einschalten", "anmachen")) on = true;
            else on = !l.areLightsOn;
            if (on == l.areLightsOn) return on ? L.J("Das Licht ist schon an.", "The light is already on.") : L.J("Das Licht ist schon aus.", "The light is already off.");
            ShipActions.SetLights(on);
            return on ? L.J("Licht an.", "Lights on.") : L.J("Licht aus.", "Lights off.");
        }

        // ---------- Tür ----------
        private static string Door(List<string> w)
        {
            bool close = Has(w, "zu", "schließen", "schließe");
            switch (ShipActions.Door(close, JarvisBehaviour.Local))
            {
                case ShipActions.DoorResult.NotLanded: return L.J("Die Tür lässt sich nur nach der Landung bedienen.", "The door only works after landing.");
                case ShipActions.DoorResult.Already: return close ? L.J("Die Tür ist schon zu.", "The door is already closed.") : L.J("Die Tür ist schon offen.", "The door is already open.");
                case ShipActions.DoorResult.NoButton: return L.J("Ich finde den Türknopf nicht.", "I can't find the door button.");
            }
            return close ? L.J("Tür geht zu.", "Door closing.") : L.J("Tür geht auf.", "Door opening.");
        }

        // ---------- Teleporter ----------
        private static ShipTeleporter FindTeleporter(bool inverse) => ShipActions.Teleporter(inverse);

        private static string Teleport(bool inverse, PlayerControllerB target, PlayerControllerB me)
        {
            var tp = FindTeleporter(inverse);
            if (tp == null) return inverse ? L.J("Wir haben keinen inversen Teleporter.", "We don't have an inverse teleporter.") : L.J("Wir haben keinen Teleporter.", "We don't have a teleporter.");
            if (ShipActions.Charging(tp)) return L.J("Der Teleporter lädt noch.", "The teleporter is still charging.");
            if (inverse)
            {
                if (Commands.InOrbit || !StartOfRound.Instance.shipHasLanded) return L.J("Der inverse Teleporter geht nur nach der Landung.", "The inverse teleporter only works after landing.");
                Dialog.Ask(ans => IsYes(ans) || Has(ans, "inverse", "invers", "umgekehrt") ? PressInverse() : null);
                return L.J("Wer auf der Platte steht, landet irgendwo im Gebäude. Soll ich den inversen Teleporter auslösen?", "Whoever stands on the pad ends up somewhere in the building. Shall I activate the inverse teleporter?");
            }
            var map = StartOfRound.Instance.mapScreen;
            if (map == null) return L.J("Ich erreiche den Monitor nicht.", "I can't reach the monitor.");
            int idx = -1;
            string who;
            if (target != null)
            {
                idx = map.radarTargets.FindIndex(r => r != null && r.transform == target.transform);
                if (idx < 0) return L.J($"{Names.SpokenName(target)} ist nicht auf dem Radar.", $"{Names.SpokenName(target)} is not on the radar.");
                who = Names.SpokenName(target);
            }
            else
            {
                var cur = map.targetTransformIndex >= 0 && map.targetTransformIndex < map.radarTargets.Count ? map.radarTargets[map.targetTransformIndex] : null;
                var p = cur != null && cur.transform != null ? cur.transform.GetComponent<PlayerControllerB>() : null;
                who = p != null ? (p == me ? "dich" : Names.SpokenName(p)) : L.J("das Ziel auf dem Monitor", "the target on the monitor");
            }
            int targetIdx = idx;
            Dialog.Ask(ans => IsYes(ans) || Has(ans, "teleport", "beamen", "beam", "zurückholen", "zurück") ? PressTeleport(targetIdx) : null);
            return L.J($"Soll ich {who} zurückholen?", $"Shall I bring {who} back?");
        }

        private static string PressTeleport(int radarIdx)
        {
            var g = Guard(JarvisBehaviour.Local);
            if (g != null) return g;
            var tp = FindTeleporter(false);
            if (tp == null) return L.J("Der Teleporter ist weg.", "The teleporter is gone.");
            if (ShipActions.Charging(tp)) return L.J("Der Teleporter lädt noch.", "The teleporter is still charging.");
            ShipActions.PressTeleport(JarvisBehaviour.Instance, tp, radarIdx);
            return L.J("Teleporter läuft.", "Teleporter running.");
        }

        private static string PressInverse()
        {
            var g = Guard(JarvisBehaviour.Local);
            if (g != null) return g;
            var tp = FindTeleporter(true);
            if (tp == null) return L.J("Der inverse Teleporter ist weg.", "The inverse teleporter is gone.");
            tp.PressTeleportButtonOnLocalClient();
            return L.J("Inverser Teleporter läuft.", "Inverse teleporter running.");
        }

        // ---------- Hebel ----------
        private static string Lever(PlayerControllerB me, bool sofort = false)
        {
            if (!HostSync.GetBool("jarvis.lever")) return L.J("Der Host hat den Hebel für Jarvis abgeschaltet.", "The host has disabled the lever for Jarvis.");
            var sor = StartOfRound.Instance;
            switch (ShipActions.CanPullLever())
            {
                case ShipActions.LeverResult.Missing: return L.J("Ich finde den Hebel nicht.", "I can't find the lever.");
                case ShipActions.LeverResult.Travelling: return L.J("Wir sind noch unterwegs zum Mond, warte kurz.", "We are still on our way to the moon, wait a moment.");
                case ShipActions.LeverResult.Leaving: return L.J("Wir fliegen doch schon ab.", "We are already taking off.");
                case ShipActions.LeverResult.HostFirst: return L.J("Die erste Landung kann nur der Host starten.", "Only the host can start the first landing.");
            }
            // 0.21.1: Quote in Gefahr (letzter Tag, nicht genug verkauft) → Warnung, auch bei "sofort" immer mit Rückfrage
            string risk = QuotaRisk(sor);
            if (sofort && risk == null) return PullLever(false); // "Sofort landen/abheben": ohne Gegenfrage und ohne Countdown
            string q = sor.inShipPhase
                ? (risk != null ? L.J($"{risk} Soll ich wirklich auf {Commands.MoonName()} landen?", $"{risk} Do you really want me to land on {Commands.MoonName()}?") : L.J($"Soll ich auf {Commands.MoonName()} landen?", $"Shall I land on {Commands.MoonName()}?"))
                : (risk != null ? L.J($"{risk} Wirklich abheben?", $"{risk} Really take off?") : L.J("Wer nicht an Bord ist, bleibt zurück. Wirklich abheben?", "Anyone not on board stays behind. Really take off?"));
            Dialog.Ask(ans => IsYes(ans) || Has(ans, "hebel", "abheben", "abfliegen", "starten", "landen", "start", "sofort") ? PullLever() : null); // Befehl wiederholen zählt als Ja
            return q;
        }

        /// <summary>Warnsatz, wenn Landen/Abheben die Quote kostet; sonst null.</summary>
        private static string QuotaRisk(StartOfRound sor)
        {
            var t = TimeOfDay.Instance;
            if (t == null || sor == null || sor.currentLevel == null || sor.isChallengeFile) return null;
            if (t.daysUntilDeadline > 0 || t.quotaFulfilled >= t.profitQuota) return null;
            bool company = sor.currentLevel.levelID == 3 || (sor.currentLevel.PlanetName ?? "").IndexOf("Gordion", StringComparison.OrdinalIgnoreCase) >= 0;
            if (sor.inShipPhase && !company)
                return L.J($"Heute ist der letzte Tag. Auf {Commands.MoonName()} können wir nichts verkaufen, wir werden unsere Quote nicht erfüllen.", $"Today is the last day. We can't sell anything on {Commands.MoonName()}, we won't meet our quota.");
            if (!sor.inShipPhase && company)
                return L.J("Heute ist der letzte Tag, und die Quote ist noch nicht erfüllt.", "Today is the last day, and the quota isn't met yet.");
            return null;
        }

        private static string PullLever(bool countdown = true)
        {
            var g = Guard(JarvisBehaviour.Local);
            if (g != null) return g;
            if (Object.FindObjectOfType<StartMatchLever>() == null) return L.J("Ich finde den Hebel nicht.", "I can't find the lever.");
            // 0.59: beim Abheben erst "Drei, zwei, eins." über den Schiffslautsprecher, dann der Hebel
            if (countdown && !StartOfRound.Instance.inShipPhase && Extras.Countdown(() =>
                {
                    var sor = StartOfRound.Instance;
                    if (sor == null || sor.inShipPhase || Guard(JarvisBehaviour.Local) != null || ShipActions.CanPullLever() != ShipActions.LeverResult.Ok) return;
                    ShipActions.PullLever(JarvisBehaviour.Instance);
                })) return "";
            ShipActions.PullLever(JarvisBehaviour.Instance);
            return StartOfRound.Instance.inShipPhase ? L.J("Landeanflug.", "Landing approach.") : L.J("Wir heben ab.", "Taking off.");
        }

        // ---------- Anzug ----------
        private static string RandomSuit(PlayerControllerB me)
        {
            string name = ShipActions.RandomSuit(me);
            if (name == null) return L.J("Ich finde keinen anderen Anzug.", "I can't find another suit.");
            return string.IsNullOrEmpty(name) ? L.J("Neuer Anzug.", "New suit.") : L.J($"Neuer Anzug: {name}.", $"New suit: {name}.");
        }
    }
}
