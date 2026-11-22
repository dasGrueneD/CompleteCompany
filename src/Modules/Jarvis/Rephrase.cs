// Jarvis 0.48 (eigener Code): Nachrichten umformen.
// "sag Sam, dass da etwas in seiner Nähe ist" -> "Da ist etwas in deiner Nähe."
// "sag Sam, er soll zum Schiff kommen" -> "Du sollst zum Schiff kommen."

using System.Collections.Generic;
using System.Linq;

namespace LethalFlow.Modules.Jarvis
{
    internal static class Rephrase
    {
        // er/sein... -> du/dein...
        private static readonly Dictionary<string, string> Swap = new Dictionary<string, string>
        {
            { "er", "du" }, { "sein", "dein" }, { "seine", "deine" }, { "seiner", "deiner" }, { "seinen", "deinen" }, { "seinem", "deinem" }, { "seines", "deines" },
            { "ihm", "dir" }, { "ihn", "dich" }, { "sich", "dich" },
        };

        private static readonly Dictionary<string, string> DuForm = new Dictionary<string, string>
        {
            { "ist", "bist" }, { "hat", "hast" }, { "soll", "sollst" }, { "kann", "kannst" }, { "muss", "musst" }, { "will", "willst" },
            { "darf", "darfst" }, { "wird", "wirst" }, { "weiß", "weißt" }, { "war", "warst" }, { "sei", "sollst" },
        };

        private static readonly HashSet<string> Finite = new HashSet<string>
        {
            "ist", "bin", "bist", "sind", "hat", "haben", "soll", "sollen", "kann", "können", "muss", "müssen", "will", "wollen", "wird", "werden", "darf", "war", "waren", "gibt", "sei",
        };
        private static readonly HashSet<string> NotVerb = new HashSet<string> { "nicht", "jetzt", "licht", "mit", "gut", "tot", "mist", "oft", "sofort", "bett", "nacht", "geht's", "rechts", "links", "etwas", "acht", "zeit", "welt", "angst", "hilft" };

        private static readonly HashSet<string> Nouns = new HashSet<string>
        {
            "nähe", "schiff", "tür", "eingang", "haupteingang", "notausgang", "feuerausgang", "treppe", "falle", "mine", "minen", "geschütz", "gebäude", "keller", "gang", "raum", "zimmer", "halle",
            "fabrik", "beute", "sachen", "tasche", "schlüssel", "licht", "lampe", "taschenlampe", "monster", "hilfe", "hund", "hunde", "drohne", "terminal", "firma", "quote", "leiter", "schaufel", "walkie", "ausgang",
        };

        private static bool IsFinite(string w) => Finite.Contains(w) || (w.Length > 3 && w.EndsWith("t") && !NotVerb.Contains(w));

        private static string Du(string v)
        {
            if (DuForm.TryGetValue(v, out var d)) return d;
            if (v.EndsWith("st")) return v;
            if (v.EndsWith("t")) return v.Substring(0, v.Length - 1) + "st";
            return v;
        }

        /// <summary>toOther = Nachricht an eine andere Person (dann er/sein -> du/dein).</summary>
        internal static string Make(List<string> words, bool toOther)
        {
            var w = words.ToList();
            bool sub = false;
            if (w.Count >= 3 && (w[0] == "dass" || w[0] == "das") && IsFinite(w[w.Count - 1])) { w.RemoveAt(0); sub = true; }
            bool swapped = false;
            if (toOther)
                for (int i = 0; i < w.Count; i++)
                    if (Swap.TryGetValue(w[i], out var r)) { w[i] = r; swapped = true; }
            // Nebensatz: Verb vom Ende an die zweite Stelle ("da etwas in deiner nähe ist" -> "da ist etwas in deiner nähe")
            if (sub && w.Count >= 2)
            {
                var v = w[w.Count - 1];
                w.RemoveAt(w.Count - 1);
                w.Insert(1, v);
            }
            if (swapped && w.Count >= 2 && w[0] == "du") w[1] = Du(w[1]);
            for (int i = 0; i < w.Count; i++) if (Nouns.Contains(w[i])) w[i] = char.ToUpper(w[i][0]) + w[i].Substring(1);
            var t = string.Join(" ", w);
            if (t.Length == 0) return "";
            t = char.ToUpper(t[0]) + t.Substring(1);
            if (!t.EndsWith("!") && !t.EndsWith("?") && !t.EndsWith(".")) t += ".";
            return t;
        }
    }
}
