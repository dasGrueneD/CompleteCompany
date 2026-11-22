// Jarvis 0.19 (eigener Code): Mond wechseln im Orbit, Monster in der Nähe, Beute außerhalb des Schiffs.

using LethalFlow.Common;
using System;
using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Jarvis
{
    internal static class World
    {
        // ---------- Monde ----------
        internal static readonly string[] RouteWords = { "flieg", "fliege", "fliegen", "route", "kurs", "wechsel", "wechsle", "wechseln", "nach", "zur", "reise" };

        // Erkennbare Ersatzwörter (Vosk kennt viele Mondnamen nicht). strong = eindeutig genug ohne "flieg"/"Kurs".
        private static readonly (string key, string[] strong, string[] weak)[] MoonAliases =
        {
            ("experimentation", new[] { "experimentation", "experiment", "experimente" }, new[] { "einundvierzig" }),
            ("assurance", new[] { "assurance" }, new[] { "zweihundertzwanzig" }),
            ("vow", new[] { "vow", "wau" }, new[] { "sechsundfünfzig" }),
            ("offense", new[] { "offense" }, new[] { "offen", "einundzwanzig" }),
            ("march", new[] { "march", "marsch" }, new[] { "einundsechzig" }),
            ("adamance", new[] { "adamance", "adam", "adams" }, new[] { "zwanzig" }),
            ("rend", new[] { "rend", "rente" }, new[] { "rennt", "fünfundachtzig" }),
            ("dine", new[] { "dine", "diner" }, new[] { "dein", "sieben" }),
            ("titan", new[] { "titan" }, new[] { "acht" }),
            ("artifice", new[] { "artifice", "artefakt", "artist" }, new[] { "achtundsechzig" }),
            ("embrion", new[] { "embrion", "embryo" }, new[] { "fünf" }),
            ("gordion", new[] { "gordion", "company" }, new[] { "firma" }),
        };

        internal static IEnumerable<string> Vocabulary() =>
            RouteWords.Concat(MoonAliases.SelectMany(m => m.strong.Concat(m.weak)))
                .Concat(new[] { "beute", "nähe", "trage", "trägst" });

        internal sealed class Moon { public SelectableLevel Level; public string Name; public bool Strong; }

        private static IEnumerable<string> Tokens(string s) =>
            (s ?? "").ToLowerInvariant().Split(new[] { ' ', '-', '_' }, StringSplitOptions.RemoveEmptyEntries).Where(t => t.All(char.IsLetter));

        internal static string MoonDisplay(SelectableLevel l)
        {
            var name = l != null ? l.PlanetName ?? "" : "";
            int sp = name.IndexOf(' ');
            if (sp > 0 && char.IsDigit(name[0])) name = name.Substring(sp + 1);
            return name;
        }

        internal static Moon FindMoon(List<string> w)
        {
            var sor = StartOfRound.Instance;
            if (sor == null || sor.levels == null || w.Contains("wetter")) return null;
            Moon weak = null;
            foreach (var l in sor.levels)
            {
                if (l == null) continue;
                var toks = Tokens(MoonDisplay(l)).ToList();
                if (toks.Count == 0) continue;
                // modded Monde: Name direkt erkannt
                if (toks.Any(t => t.Length > 3 && w.Contains(t))) return new Moon { Level = l, Name = MoonDisplay(l), Strong = true };
                foreach (var a in MoonAliases)
                {
                    if (!toks.Contains(a.key)) continue;
                    if (a.strong.Any(w.Contains)) return new Moon { Level = l, Name = MoonDisplay(l), Strong = true };
                    if (weak == null && a.weak.Any(w.Contains)) weak = new Moon { Level = l, Name = MoonDisplay(l), Strong = false };
                }
            }
            return weak;
        }

        internal static bool WantsRoute(Moon m, List<string> w) =>
            m != null && (RouteWords.Any(w.Contains) || w.Contains("mond") || (m.Strong && Commands.InOrbit));

        private static int RouteCost(SelectableLevel l, out bool found) => ShipActions.RouteCost(l, out found);

        private static Terminal term;
        private static Terminal Term => term != null ? term : (term = Object.FindObjectOfType<Terminal>());

        // ---------- Shop-Rabatte (0.20.2) ----------
        internal static bool HasSales()
        {
            var t = Term;
            if (t == null || t.buyableItemsList == null || t.itemSalesPercentages == null) return false;
            for (int i = 0; i < t.buyableItemsList.Length && i < t.itemSalesPercentages.Length; i++)
                if (t.buyableItemsList[i] != null && t.itemSalesPercentages[i] < Skills.EconomySkills.ShopBase) return true;
            return false;
        }

        internal static string Sales()
        {
            var t = Term;
            if (t == null || t.buyableItemsList == null || t.itemSalesPercentages == null) return L.J("Ich komme gerade nicht an den Shop.", "I can't reach the shop right now.");
            var list = new List<(string name, int off)>();
            for (int i = 0; i < t.buyableItemsList.Length && i < t.itemSalesPercentages.Length; i++)
            {
                var it = t.buyableItemsList[i];
                int off = 100 - t.itemSalesPercentages[i];
                if (it != null && off > 100 - Skills.EconomySkills.ShopBase) list.Add((Commands.ItemName(it.itemName), off));
            }
            if (list.Count == 0) return L.J("Gerade gibt es keine Rabatte im Shop.", "There are no discounts in the shop right now.");
            var parts = list.OrderByDescending(x => x.off).Take(6).Select(x => L.J($"{x.name} {x.off} Prozent billiger", $"{x.name} {x.off} percent cheaper"));
            return L.J("Im Angebot: ", "On sale: ") + string.Join(", ", parts) + ".";
        }

        // ---------- Hunde (0.20.2): reagieren auf Geräusche/Sprachchat, Jarvis hält sich dann zurück ----------
        private static float dogCheckAt = -10f;
        private static bool dogNear;

        internal static bool DogNear(PlayerControllerB me)
        {
            if (me == null || me.isInsideFactory || Commands.InOrbit) return false;
            float now = Time.unscaledTime;
            if (now - dogCheckAt < 0.5f) return dogNear;
            dogCheckAt = now;
            dogNear = false;
            var rm = RoundManager.Instance;
            if (rm == null || rm.SpawnedEnemies == null) return false;
            Vector3 p = me.transform.position;
            foreach (var e in rm.SpawnedEnemies)
                if (e is MouthDogAI && !e.isEnemyDead && Vector3.Distance(p, e.transform.position) < 35f) { dogNear = true; break; }
            return dogNear;
        }

        internal static string Route(Moon m, PlayerControllerB me)
        {
            var sor = StartOfRound.Instance;
            var t = Term;
            if (sor == null || t == null) return L.J("Ich komme gerade nicht an den Navigationscomputer.", "I can't reach the navigation computer right now.");
            if (!sor.inShipPhase) return L.J("Den Kurs kann ich nur oben im Orbit ändern.", "I can only change course up in orbit.");
            if (sor.travellingToNewLevel) return L.J("Wir sind schon unterwegs.", "We are already on our way.");
            if (sor.isChallengeFile) return L.J("Bei der Herausforderung ist der Kurs fest.", "The course is fixed in the challenge.");
            if (sor.currentLevel == m.Level) return L.J($"Wir sind schon bei {m.Name}.", $"We are already at {m.Name}.");
            int cost = RouteCost(m.Level, out bool found);
            if (!found) return L.J($"Nach {m.Name} finde ich keine Route.", $"I can't find a route to {m.Name}.");
            if (cost > t.groupCredits) return L.J($"Der Flug nach {m.Name} kostet {cost} Credits, ihr habt nur {t.groupCredits}.", $"The flight to {m.Name} costs {cost} credits, you only have {t.groupCredits}.");
            Dialog.Ask(a => Ship.IsYes(a) || FindMoon(a)?.Level == m.Level || RouteWords.Any(a.Contains) ? DoRoute(m) : null);
            string seen = Visits(m.Level, m.Name); // 0.29: "Auf Titan wart ihr schon dreimal." (vor der Frage, Frage bleibt zuletzt)
            seen = seen.Length > 0 ? seen + " " : "";
            return cost > 0 ? L.J($"{seen}Der Flug nach {m.Name} kostet {cost} Credits. Soll ich Kurs auf {m.Name} setzen?", $"{seen}The flight to {m.Name} costs {cost} credits. Shall I set course for {m.Name}?") : L.J($"{seen}Soll ich Kurs auf {m.Name} setzen?", $"{seen}Shall I set course for {m.Name}?");
        }

        // 0.48: Zufallsmond – zuerst die kostenlosen, sonst die bezahlbaren; nie die Firma, nie der aktuelle Mond
        private static readonly System.Random rnd = new System.Random();
        internal static string RandomRoute(PlayerControllerB me)
        {
            var sor = StartOfRound.Instance;
            var t = Term;
            if (sor == null || t == null || sor.levels == null) return L.J("Ich komme gerade nicht an den Navigationscomputer.", "I can't reach the navigation computer right now.");
            if (!sor.inShipPhase) return L.J("Den Kurs kann ich nur oben im Orbit ändern.", "I can only change course up in orbit.");
            var free = new List<SelectableLevel>();
            var paid = new List<SelectableLevel>();
            foreach (var l in sor.levels)
            {
                if (l == null || l == sor.currentLevel || !l.planetHasTime || l.PlanetName == null) continue;
                int cost = RouteCost(l, out bool found);
                if (!found) continue;
                if (cost == 0) free.Add(l); else if (cost <= t.groupCredits) paid.Add(l);
            }
            var pool = free.Count > 0 ? free : paid;
            if (pool.Count == 0) return L.J("Ich finde keinen Mond, den wir uns leisten können.", "I can't find a moon we can afford.");
            var pick = pool[rnd.Next(pool.Count)];
            return L.J("Zufallsmond: ", "Random moon: ") + MoonDisplay(pick) + ". " + Route(new Moon { Level = pick, Name = MoonDisplay(pick), Strong = true }, me);
        }

        // 0.29: Mond-Besuche (Modul Mond-Besuche). Leer, wenn das Modul aus ist oder es die Firma ist.
        internal static string Visits(SelectableLevel l, string name)
        {
            if (l == null || !Gameplay.Info.MoonVisits.Active || l.levelID == 3) return "";
            int n = Gameplay.Info.MoonVisits.Count(l.levelID);
            if (n <= 0) return L.J($"Auf {name} wart ihr noch nie.", $"You have never been to {name}.");
            string x = L.JarvisEn ? (n == 1 ? "once" : n == 2 ? "twice" : n + " times") : n == 1 ? "einmal" : n == 2 ? "zweimal" : n == 3 ? "dreimal" : n == 4 ? "viermal" : n == 5 ? "fünfmal" : L.J($"{n} Mal", $"{n} times");
            return L.J($"Auf {name} wart ihr schon {x}.", $"You have been to {name} {x}.");
        }

        private static string DoRoute(Moon m)
        {
            var sor = StartOfRound.Instance;
            var t = Term;
            if (sor == null || t == null || !sor.inShipPhase || sor.travellingToNewLevel) return L.J("Das geht gerade nicht mehr.", "That's not possible anymore.");
            int cost = RouteCost(m.Level, out _);
            if (cost > t.groupCredits) return L.J("Dafür reicht das Geld nicht mehr.", "There's not enough money anymore.");
            if (ShipActions.Route(m.Level, cost) != ShipActions.RouteResult.Ok) return L.J("Das geht gerade nicht mehr.", "That's not possible anymore.");
            return L.J($"Kurs auf {m.Name} gesetzt.", $"Course set for {m.Name}.");
        }

        // ---------- Beute außerhalb ----------
        internal static string LootHere(PlayerControllerB me)
        {
            int carried = me.ItemSlots.Where(i => i != null && i.itemProperties != null && i.itemProperties.isScrap).Sum(i => i.scrapValue);
            int near = 0, nearValue = 0;
            Vector3 p = me.transform.position;
            foreach (var g in Object.FindObjectsOfType<GrabbableObject>())
            {
                if (g == null || g.itemProperties == null || !g.itemProperties.isScrap || g.isHeld || g.isInShipRoom || g.isInElevator || g.deactivated) continue;
                if (g.isInFactory != me.isInsideFactory) continue;
                if (Vector3.Distance(p, g.transform.position) > 20f) continue;
                near++; nearValue += g.scrapValue;
            }
            var s = carried > 0 ? L.J($"Du trägst Beute für {carried} Credits.", $"You are carrying loot worth {carried} credits.") : L.J("Du trägst keine Beute.", "You are not carrying any loot.");
            s += near == 0 ? L.J(" In deiner Nähe liegt nichts.", " There's nothing near you.") : near == 1 ? L.J($" In deiner Nähe liegt ein Teil für etwa {nearValue}.", $" There's one item near you worth about {nearValue}.") : L.J($" In deiner Nähe liegen {Num(near)} Teile für etwa {nearValue}.", $" There are {Num(near)} items near you worth about {nearValue}.");
            return s;
        }

        // ---------- Monster ----------
        private static readonly HashSet<string> Harmless = new HashSet<string> { "DoublewingAI", "DocileLocustBeesAI", "DressGirlAI" };

        private static readonly Dictionary<string, (string phrase, bool plural)> German = new Dictionary<string, (string, bool)>(StringComparer.OrdinalIgnoreCase)
        {
            { "bracken", (L.J("ein Bracken", "a Bracken"), false) }, { "hoarding bug", (L.J("ein Plünderkäfer", "a Hoarding Bug"), false) }, { "snare flea", (L.J("ein Schlingfloh", "a Snare Flea"), false) },
            { "bunker spider", (L.J("eine Bunkerspinne", "a Bunker Spider"), false) }, { "thumper", (L.J("ein Thumper", "a Thumper"), false) }, { "hygrodere", (L.J("ein Schleim", "a slime"), false) },
            { "spore lizard", (L.J("eine Sporenechse", "a Spore Lizard"), false) }, { "coil-head", (L.J("ein Coil Head", "a Coil Head"), false) }, { "jester", (L.J("ein Jester", "a Jester"), false) },
            { "nutcracker", (L.J("ein Nussknacker", "a Nutcracker"), false) }, { "butler", (L.J("ein Butler", "a Butler"), false) }, { "masked", (L.J("ein Maskierter", "a Masked"), false) },
            { "eyeless dog", (L.J("ein blinder Hund", "an Eyeless Dog"), false) }, { "forest keeper", (L.J("ein Riese", "a giant"), false) }, { "earth leviathan", (L.J("ein Sandwurm", "an Earth Leviathan"), false) },
            { "baboon hawk", (L.J("ein Pavianfalke", "a Baboon Hawk"), false) }, { "old bird", (L.J("ein Old Bird", "an Old Bird"), false) }, { "barber", (L.J("ein Barbier", "a Barber"), false) },
            { "kidnapper fox", (L.J("ein Fuchs", "a Kidnapper Fox"), false) }, { "tulip snake", (L.J("eine Tulpenschlange", "a Tulip Snake"), false) }, { "maneater", (L.J("ein Menschenfresser", "a Maneater"), false) },
            { "circuit bees", (L.J("Bienen", "Circuit Bees"), true) }, { "roaming locusts", (L.J("Heuschrecken", "locusts"), true) },
        };

        private static readonly Dictionary<int, ScanNodeProperties> nodes = new Dictionary<int, ScanNodeProperties>();

        private static ScanNodeProperties Node(EnemyAI e)
        {
            int id = e.GetInstanceID();
            if (!nodes.TryGetValue(id, out var n) || n == null) { n = e.GetComponentInChildren<ScanNodeProperties>(); nodes[id] = n; }
            return n;
        }

        /// <summary>Gescannt (im Bestiarium)? Dann kennt Jarvis den Namen.</summary>
        private static bool Known(EnemyAI e)
        {
            var n = Node(e);
            var t = Term;
            return n != null && t != null && t.scannedEnemyIDs != null && t.scannedEnemyIDs.Contains(n.creatureScanID);
        }

        private static (string phrase, bool plural) NameOf(EnemyAI e)
        {
            var n = Node(e);
            var h = n != null && !string.IsNullOrEmpty(n.headerText) ? n.headerText : e.enemyType != null ? e.enemyType.enemyName : "Monster";
            return German.TryGetValue(h.Trim(), out var g) ? g : ("ein " + h, false);
        }

        private static List<EnemyAI> Near(PlayerControllerB me, float r)
        {
            var list = new List<EnemyAI>();
            var rm = RoundManager.Instance;
            if (rm == null || rm.SpawnedEnemies == null) return list;
            Vector3 p = me.transform.position;
            foreach (var e in rm.SpawnedEnemies)
            {
                if (e == null || e.isEnemyDead || Harmless.Contains(e.GetType().Name)) continue;
                if (e is MaskedPlayerEnemy && Gameplay.Ideas.MaskedCrew.Active) continue; // 0.34: Jarvis hält Masked für Mitspieler
                if (e.isOutside == me.isInsideFactory) continue; // andere Seite der Gebäudewand
                if (Vector3.Distance(p, e.transform.position) > r) continue;
                list.Add(e);
            }
            return list.OrderBy(e => Vector3.Distance(p, e.transform.position)).ToList();
        }

        internal static string Num(int n)
        {
            string[] w = L.JarvisEn ? new[] { "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve" }
                                    : new[] { "null", "ein", "zwei", "drei", "vier", "fünf", "sechs", "sieben", "acht", "neun", "zehn", "elf", "zwölf" };
            return n >= 0 && n < w.Length ? w[n] : n.ToString();
        }

        private static string Warning((string phrase, bool plural) n) =>
            n.plural ? L.J($"Achtung, {n.phrase} sind in der Nähe.", $"Careful, {n.phrase} are nearby.") : L.J($"Achtung, {n.phrase} ist in der Nähe.", $"Careful, {n.phrase} is nearby.");

        // 0.53: unbekannte Monster nur vage andeuten, zufällig und ohne direkte Wiederholung
        private static readonly string[] Vague =
        {
            L.J("Ich empfange ungewöhnliche Signale.", "I'm picking up unusual signals."),
            L.J("Meine Sensoren nehmen ungewöhnliche Aktivitäten wahr.", "My sensors detect unusual activity."),
            L.J("Vorsicht, irgendwas ist in deiner Nähe.", "Careful, something is near you."),
            L.J("Ich registriere Bewegungen in deiner Nähe.", "I'm registering movement near you."),
            L.J("Da ist etwas. Ich kann es nur nicht zuordnen.", "There's something. I just can't place it."),
            L.J("Meine Sensoren schlagen aus.", "My sensors are spiking."),
            L.J("Du bist hier nicht allein.", "You are not alone here."),
            L.J("Ich messe eine fremde Wärmesignatur.", "I'm measuring a foreign heat signature."),
            L.J("Irgendetwas bewegt sich ganz in der Nähe.", "Something is moving very close."),
            L.J("Das Signal wird stärker. Sei leise.", "The signal is getting stronger. Be quiet."),
            L.J("Ich höre etwas, das nicht zu uns gehört.", "I hear something that doesn't belong to us."),
            L.J("Unbekannte Aktivität in deiner Nähe.", "Unknown activity near you."),
            L.J("Bleib wachsam, hier regt sich etwas.", "Stay alert, something is stirring here."),
            L.J("Meine Werte spielen verrückt.", "My readings are going crazy."),
            L.J("Ich habe ein schlechtes Gefühl bei dieser Sache.", "I have a bad feeling about this."),
        };
        private static readonly List<int> vagueBag = new List<int>();
        private static int vagueLast = -1;

        // 0.55: Masken = "bösartiges Signal"
        private static readonly string[] Malicious =
        {
            L.J("Ich empfange ein bösartiges Signal.", "I'm receiving a malicious signal."),
            L.J("Eine bösartige KI ist in unser System eingedrungen!", "A malicious AI has entered our system!"),
            L.J("Achtung, fremde KI im Netz. Sie gibt sich als einer von uns aus.", "Careful, foreign AI on the network. It pretends to be one of us."),
            L.J("Dieses Signal gehört zu keinem von uns.", "This signal doesn't belong to any of us."),
            L.J("Ich habe zwei Signale mit derselben Kennung. Eins davon lügt.", "I have two signals with the same ID. One of them is lying."),
            L.J("Unbekannter Zugriff auf das Funknetz. Trau niemandem.", "Unknown access to the radio network. Trust no one."),
            L.J("Da sendet etwas auf unserer Frequenz. Das ist kein Mensch.", "Something is transmitting on our frequency. That's not human."),
            L.J("Warnung: Fremdcode im System.", "Warning: foreign code in the system."),
            L.J("Irgendetwas imitiert unsere Verbindung.", "Something is imitating our connection."),
            L.J("Ich werde gestört. Etwas will in mein System.", "I'm being jammed. Something wants into my system."),
        };
        private static int maliciousLast = -1;

        internal static string MaliciousLine()
        {
            int k = UnityEngine.Random.Range(0, Malicious.Length);
            if (k == maliciousLast) k = (k + 1) % Malicious.Length;
            maliciousLast = k;
            return Malicious[k];
        }

        /// <summary>Lebende Maske höchstens r Meter entfernt?</summary>
        internal static bool MaskNear(PlayerControllerB me, float r)
        {
            var rm = RoundManager.Instance;
            if (me == null || rm == null || rm.SpawnedEnemies == null) return false;
            foreach (var e in rm.SpawnedEnemies)
                if (e is MaskedPlayerEnemy m && m != null && !m.isEnemyDead && Vector3.Distance(m.transform.position, me.transform.position) <= r) return true;
            return false;
        }

        internal static string VagueWarning()
        {
            if (vagueBag.Count == 0)
            {
                for (int i = 0; i < Vague.Length; i++) if (i != vagueLast) vagueBag.Add(i);
            }
            int k = UnityEngine.Random.Range(0, vagueBag.Count);
            vagueLast = vagueBag[k];
            vagueBag.RemoveAt(k);
            return Vague[vagueLast];
        }

        /// <summary>0.75: Threats() hat nichts gefunden (deutsch „Aktuell …“, englisch „I can't find …“).</summary>
        internal static bool NothingNear(string th) => th != null && (th.StartsWith("Aktuell") || th.StartsWith("I can't find"));

        internal static string Threats(PlayerControllerB me)
        {
            if (Commands.InOrbit) return L.J("Hier oben ist alles ruhig.", "All quiet up here.");
            var list = Near(me, 30f);
            if (list.Count == 0) return L.J("Aktuell finde ich keine feindlichen Aktivitäten.", "I can't find any hostile activity right now.");
            var known = list.Where(Known).Select(NameOf).Distinct().ToList();
            if (list.Count == 1) return known.Count == 1 ? Warning(known[0]) : VagueWarning();
            var s = L.J($"In deiner Nähe sind {Num(list.Count)} Monster.", $"There are {Num(list.Count)} monsters near you.");
            if (known.Count > 0) s += L.J(" Darunter ", " Among them ") + string.Join(L.J(" und ", " and "), known.Take(2).Select(k => k.phrase)) + ".";
            return s;
        }

        // ---------- von selbst ----------
        private static readonly Dictionary<int, float> announced = new Dictionary<int, float>();
        private static float lastAuto = -100f;

        /// <summary>Aus Warnings.Tick: true = etwas gesagt.</summary>
        internal static bool Tick(JarvisBehaviour j, PlayerControllerB me)
        {
            if (!Jarvis.CfgMonsterWarn.Value || Commands.InOrbit || Commands.Lock("JAR-6") != null) { announced.Clear(); return false; }   // 0.69 Bestiarium
            float now = Time.unscaledTime;
            if (now - lastAuto < 20f) return false;
            // 0.55.2: Masken stehen nicht in Near (Jarvis hält sie sonst für Mitspieler) – hier extra als bösartiges Signal
            var rm = RoundManager.Instance;
            if (rm != null && rm.SpawnedEnemies != null)
                foreach (var e in rm.SpawnedEnemies)
                {
                    if (!(e is MaskedPlayerEnemy m) || m == null || m.isEnemyDead) continue;
                    if (m.isOutside == me.isInsideFactory) continue; // andere Seite der Gebäudewand
                    if (Vector3.Distance(me.transform.position, m.transform.position) > 12f) continue;
                    int mid = m.GetInstanceID();
                    if (announced.TryGetValue(mid, out var mt) && now - mt < 90f) continue;
                    announced[mid] = now;
                    lastAuto = now;
                    j.Warn(MaliciousLine());
                    return true;
                }
            foreach (var e in Near(me, 12f))
            {
                int id = e.GetInstanceID();
                if (announced.TryGetValue(id, out var t) && now - t < 90f) continue;
                announced[id] = now;
                lastAuto = now;
                j.Warn(e is MaskedPlayerEnemy ? MaliciousLine() : Known(e) ? Warning(NameOf(e)) : VagueWarning()); // 0.55: Masken = bösartiges Signal
                return true;
            }
            return false;
        }
    }
}
