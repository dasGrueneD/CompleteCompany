// Röhrenfernseher (M9): Sätze über die Crew aus den Statistiken dieser Lobby (M5).
// Jeder PC baut die Liste selbst aus den abgeglichenen Zahlen, in fester Reihenfolge. Zusammen mit der Netz-Uhr
// läuft so bei allen derselbe Satz, jeder in seiner Sprache.

using System;
using System.Collections.Generic;
using System.Linq;
using LethalFlow.Modules.Stats;

namespace LethalFlow.Modules.Gameplay.Scrap
{
    internal static class TvLines
    {
        private const int NameLength = 14;   // eine Bildschirmzeile

        /// <summary>Satz Nummer slot. Jeder Satz kommt einmal dran, bevor sich einer wiederholt.</summary>
        internal static string Pick(long slot)
        {
            var all = All();
            return all[(int)(slot % all.Count)];
        }

        internal static List<string> All()
        {
            var crew = StatBook.Crew().Where(s => s.Name.Length > 0).OrderBy(s => s.Id).ToList();
            var list = new List<(string key, string text)>();
            void Add(string key, string de, string en) => list.Add((key, L.T(de, en)));

            var most = crew.OrderByDescending(s => s[Stat.Deaths]).FirstOrDefault();
            if (most != null && crew.Count > 1 && most[Stat.Deaths] >= 1f) Add("tode", $"{Short(most)} hatte die meisten Tode", $"{Short(most)} died the most");
            int dead = Sum(crew, Stat.Deaths), rounds = Max(crew, Stat.Rounds), quotas = Max(crew, Stat.Quotas);
            if (dead >= 2) Add("crew.tode", $"Die Crew ist {dead} Mal gestorben", $"The crew died {dead} times");
            if (rounds >= 1) Add("crew.runden", rounds == 1 ? "Die Crew hat eine Runde geschafft" : $"Die Crew hat {rounds} Runden geschafft", rounds == 1 ? "The crew made it through one round" : $"The crew made it through {rounds} rounds");
            if (quotas >= 1) Add("crew.quoten", quotas == 1 ? "Die Crew hat eine Quote geschafft" : $"Die Crew hat {quotas} Quoten geschafft", quotas == 1 ? "The crew met one quota" : $"The crew met {quotas} quotas");

            foreach (var s in crew)
            {
                string n = Short(s);
                int N(string key) => (int)Math.Round(s[key]);
                void Player(string key, string de, string en) => Add(key + s.Id, n + " " + de, n + " " + en);

                if (N(Stat.Scrap) > 0) Player("schrott", $"hat {N(Stat.Scrap)} Credits zum Schiff gebracht", $"brought {N(Stat.Scrap)} credits to the ship");
                if (N(Stat.Mines) > 0) Player("minen", N(Stat.Mines) == 1 ? "trat in eine Landmine" : $"trat in {Word(N(Stat.Mines))} Landminen", N(Stat.Mines) == 1 ? "stepped on a landmine" : $"stepped on {Word(N(Stat.Mines))} landmines");
                if (N(Stat.Emotes) > 0) Player("emotes", $"hat {Times(N(Stat.Emotes))} geemotet", $"emoted {Times(N(Stat.Emotes))}");
                if (N(Stat.Kills) > 0) Player("monster", $"hat {Word(N(Stat.Kills))} Monster erledigt", $"took down {Word(N(Stat.Kills))} monster" + (N(Stat.Kills) == 1 ? "" : "s"));
                if (N(Stat.Falls) > 0) Player("stuerze", $"ist {Times(N(Stat.Falls))} hart gelandet", $"landed hard {Times(N(Stat.Falls))}");
                if (N(Stat.Spent) > 0) Player("credits", $"hat {N(Stat.Spent)} Credits verprasst", $"blew {N(Stat.Spent)} credits");
                if (N(Stat.Door) > 0) Player("tuer", $"hat {Times(N(Stat.Door))} jemanden ausgesperrt", $"locked someone out {Times(N(Stat.Door))}");
                float walked = s[Stat.In] + s[Stat.Out];
                if (walked >= 500f) Player("meter", $"ist {StatNames.Format(Stat.Out, walked)} gelaufen", $"walked {StatNames.Format(Stat.Out, walked)}");
                if (N(Stat.Deaths) == 0 && N(Stat.Rounds) >= 2) Player("lebt", "ist noch nie gestorben. Verdächtig", "has never died. Suspicious");

                var (by, times) = s.Top(Stat.By);
                string whom = by != null ? StatNames.ByWhom(by) : null;
                if (whom != null) Player("durch", times < 2f ? $"wurde {whom} erwischt" : $"wurde am häufigsten {whom} erwischt", times < 2f ? $"was taken out by {whom}" : $"was mostly taken out by {whom}");
            }
            if (list.Count < 3)
            {
                Add("leer1", "Kein Signal", "No signal");
                Add("leer2", "Über euch gibt es noch nichts zu berichten", "Nothing to report about you yet");
                Add("leer3", "Die Firma schaut zu", "The Company is watching");
            }
            // gemischt, aber auf allen PCs gleich
            return list.OrderBy(x => OwnScrap.StableHash(x.key)).Select(x => x.text).ToList();
        }

        private static string Short(StatSet s) => s.Name.Length <= NameLength ? s.Name : s.Name.Substring(0, NameLength).TrimEnd();
        private static int Sum(List<StatSet> c, string key) => (int)Math.Round(c.Sum(s => s[key]));
        private static int Max(List<StatSet> c, string key) => c.Count == 0 ? 0 : (int)Math.Round(c.Max(s => s[key]));

        private static string Times(int n) => n == 1 ? L.T("einmal", "once") : n == 2 && L.En ? "twice" : L.T(n + " Mal", n + " times");
        private static string Word(int n)
        {
            var w = L.En ? new[] { "one", "two", "three", "four", "five" } : new[] { "ein", "zwei", "drei", "vier", "fünf" };
            return n >= 1 && n <= w.Length ? w[n - 1] : n.ToString();
        }
    }
}
