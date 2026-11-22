// Jarvis 0.48 (eigener Code): Ersatzwörter für Namen, die das deutsche Vosk-Modell nicht kennt.
// Beispiel: einen englischen Namen hörte Vosk als "nähe". Mit ähnlich klingenden Ersatzwörtern in der Grammatik erkennt es den Namen (Test mit Piper-Stimme).
// Erzeugt Schreibvarianten nach englischer/deutscher Aussprache und nimmt die ersten, die im Modell stehen.

using System;
using System.Collections.Generic;
using System.Linq;

namespace LethalFlow.Modules.Jarvis
{
    internal static class SoundAlike
    {
        private static readonly Dictionary<string, List<string>> cache = new Dictionary<string, List<string>>();
        private static HashSet<string> taken;
        private const string Vowels = "aeiouyäöü";

        private static readonly Dictionary<string, string[]> VowelMap = new Dictionary<string, string[]>
        {
            { "a", new[] { "a", "ä", "e" } }, { "e", new[] { "e", "ee", "ä", "i" } }, { "i", new[] { "i", "ie", "ei" } }, { "o", new[] { "o", "oh", "u" } },
            { "u", new[] { "u", "a", "ju" } }, { "y", new[] { "i", "ei", "ü" } }, { "ee", new[] { "ie", "i", "ee" } }, { "oo", new[] { "u", "uh" } },
            { "ea", new[] { "ie", "i", "ee" } }, { "ai", new[] { "ee", "ei", "eh" } }, { "ay", new[] { "ee", "ei", "eh" } }, { "ey", new[] { "ee", "ei", "i" } },
            { "ie", new[] { "ie", "ei", "i" } }, { "ou", new[] { "au", "u" } }, { "ow", new[] { "au", "o" } }, { "au", new[] { "au", "o" } },
        };
        // englisches "magisches e" (Kate, Mike, Jake): Vokal davor lang
        private static readonly Dictionary<string, string[]> MagicMap = new Dictionary<string, string[]>
        {
            { "a", new[] { "ee", "eh", "ei", "e", "ä" } }, { "i", new[] { "ei", "ai" } }, { "o", new[] { "oh", "o", "ou" } }, { "u", new[] { "u", "ju" } }, { "e", new[] { "ie", "i" } },
        };

        private static string[] Cons(string c, bool last)
        {
            var o = new List<string> { c };
            if (c == "th") o.AddRange(new[] { "t", "s" });
            if (c == "c") o.AddRange(new[] { "k", "z" });
            if (c == "ck") o.Add("k");
            if (c == "ph") o.Add("f");
            if (c == "j") o.Add("dsch");
            if (c == "w") o.Add("v");
            if (c.Length == 2 && c[0] == c[1]) o.Add(c.Substring(1));
            if (last)
            {
                if (c == "t") o.AddRange(new[] { "d", "tt", "dt" });
                if (c == "d") o.AddRange(new[] { "t", "dt" });
                if (c == "k") o.AddRange(new[] { "g", "ck" });
                if (c == "s") o.AddRange(new[] { "ss", "z" });
                if (c == "n") o.Add("nn");
                if (c == "m") o.Add("mm");
            }
            return o.Distinct().ToArray();
        }

        internal static List<string> For(string tok)
        {
            if (string.IsNullOrEmpty(tok) || tok.Length < 2 || Jarvis.Model == IntPtr.Zero) return new List<string>();
            if (cache.TryGetValue(tok, out var hit)) return hit;
            var res = new List<string>();
            try
            {
                if (!Vosk.HasWord(Jarvis.Model, tok))
                {
                    if (taken == null) taken = new HashSet<string>(Commands.Vocabulary());
                    foreach (var v in Variants(tok))
                    {
                        if (v == tok || taken.Contains(v) || res.Contains(v) || !Vosk.HasWord(Jarvis.Model, v)) continue;
                        res.Add(v);
                        if (res.Count >= 3) break;
                    }
                    if (res.Count > 0) LethalFlowPlugin.Log.LogInfo($"[Jarvis] Name '{tok}' kennt die Spracherkennung nicht, höre auf: {string.Join(", ", res)}");
                }
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("[Jarvis] Ersatzwörter: " + e.Message); }
            cache[tok] = res;
            return res;
        }

        private static IEnumerable<string> Variants(string tok)
        {
            // in Konsonanten- und Vokalgruppen zerlegen
            var segs = new List<string>();
            foreach (var ch in tok)
            {
                bool v = Vowels.IndexOf(ch) >= 0;
                if (segs.Count > 0 && (Vowels.IndexOf(segs[segs.Count - 1][0]) >= 0) == v) segs[segs.Count - 1] += ch;
                else segs.Add(ch.ToString());
            }
            bool magic = segs.Count >= 4 && segs[segs.Count - 1] == "e" && Vowels.IndexOf(segs[segs.Count - 3][0]) >= 0 && segs[segs.Count - 3].Length == 1;
            if (magic) segs.RemoveAt(segs.Count - 1);
            var opts = new List<string[]>();
            for (int i = 0; i < segs.Count; i++)
            {
                var s = segs[i];
                bool vowel = Vowels.IndexOf(s[0]) >= 0;
                if (!vowel) { opts.Add(Cons(s, i == segs.Count - 1)); continue; }
                string[] m;
                if (magic && i == segs.Count - 2 && MagicMap.TryGetValue(s, out m)) opts.Add(m);
                else if (VowelMap.TryGetValue(s, out m)) opts.Add(new[] { s }.Concat(m).Distinct().ToArray());
                else opts.Add(new[] { s });
            }
            // Kreuzprodukt, Reihenfolge = nächstliegende zuerst, höchstens 600 Varianten
            IEnumerable<string> acc = new[] { "" };
            foreach (var o in opts)
            {
                var cur = o;
                acc = acc.SelectMany(a => cur.Select(x => a + x));
            }
            return acc.Take(600);
        }
    }
}
