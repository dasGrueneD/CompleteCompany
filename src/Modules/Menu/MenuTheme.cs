// Modify Flow – Farben im Stil „Firmen-Formular“ (eigener Code, 0.73, Entwurf 08 freigegeben 18.11.).
// Vier Grundfarben (Papier, Karteikarte, Tinte, Stempel), alle anderen Töne werden daraus gemischt (wie MIX in p08.html).
// Vorlagen mit dunklem Grund überschreiben einzelne Töne direkt (X), z. B. die Kopfleiste.
// Zwei Themes: White Mode (Standard „Standard“) und Dark Mode (Standard „Phosphor P1“), Umschalten oben im Menü.
// Dazu ein Terminal-Overlay (Standard „Aus“). Alles nur auf diesem PC: LocalLow\…\lethalflow.persoenlich.cfg.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;

namespace LethalFlow.Modules.Menu
{
    internal sealed class ThemeColors
    {
        public string Base;                       // Name der Vorlage, deren Zusatz-Töne (X) gelten
        public string Paper, Card, Ink, Stamp;    // #RRGGBB
        public ThemeColors Copy() => (ThemeColors)MemberwiseClone();
        public string this[string k]
        {
            get => k == "paper" ? Paper : k == "card" ? Card : k == "ink" ? Ink : Stamp;
            set { if (k == "paper") Paper = value; else if (k == "card") Card = value; else if (k == "ink") Ink = value; else Stamp = value; }
        }
    }

    /// <summary>Alle fertig gemischten Töne der aktuellen Anzeige.</summary>
    internal sealed class Pal
    {
        public Color Paper, Card, Ink, Stamp, Paper2, White, Ink2, Muted, Pencil, StampInk, Head, Head2, HeadFg, HeadDim, HeadStamp,
            StampHover, Hover, RowLine, DupBg, Grid, LockBg, Hit, LinkDim, Red, OnStamp, Outer;
        public bool DarkPaper;
    }

    internal static class Theme
    {
        internal const string White = "white", Dark = "dark";
        internal const string DefWhite = "Standard", DefDark = "Phosphor P1";

        private sealed class Preset
        {
            public string Name, Paper, Ink, Stamp, Card; public Dictionary<string, string> X;
        }

        private static Dictionary<string, string> X(params string[] kv)
        {
            var d = new Dictionary<string, string>();
            for (int i = 0; i + 1 < kv.Length; i += 2) d[kv[i]] = kv[i + 1];
            return d;
        }

        // Werte 1:1 aus PRE in p08.html
        private static readonly Preset[] Presets =
        {
            new Preset { Name = "Standard", Paper = "#E9E4D8", Ink = "#141414", Stamp = "#E8590C", Card = "#F7F4EC" },
            new Preset { Name = "Schiffsterminal Grün", Paper = "#06140C", Ink = "#DDFBE6", Stamp = "#74E894", Card = "#0A1F13",
                X = X("dark", "#030A06", "dark2", "#06140C", "headfg", "#74E894", "headdim", "#9CC9AB", "headorange", "#FFB547", "orange-ink", "#FFB547", "ink2", "#9CC9AB", "muted", "#7FA88D", "pencil", "#4F8A63", "red", "#FF6E5A", "outer", "#020604", "onor", "#030A06") },
            new Preset { Name = "Phosphor P1", Paper = "#020A04", Ink = "#B8FFC9", Stamp = "#33FF66", Card = "#06180B",
                X = X("dark", "#000000", "dark2", "#020A04", "headfg", "#33FF66", "headdim", "#7FD69A", "headorange", "#33FF66", "orange-ink", "#33FF66", "ink2", "#7FD69A", "muted", "#5DAA74", "pencil", "#2E7A45", "red", "#FF5F4F", "outer", "#000000", "onor", "#000000") },
            new Preset { Name = "Oliv-Militär", Paper = "#10140A", Ink = "#E4EBC6", Stamp = "#A8C25A", Card = "#192011",
                X = X("dark", "#0A0D06", "dark2", "#10140A", "headfg", "#C6DB7E", "headdim", "#9EAB7A", "headorange", "#E0B341", "orange-ink", "#E0B341", "ink2", "#B3BE92", "muted", "#8C966D", "pencil", "#5E6B3A", "red", "#FF6E4A", "outer", "#060804", "onor", "#0A0D06") },
            new Preset { Name = "Matrix", Paper = "#000300", Ink = "#D6FFD6", Stamp = "#00E33D", Card = "#021208",
                X = X("dark", "#000000", "dark2", "#000300", "headfg", "#00FF41", "headdim", "#6FCF7F", "headorange", "#00FF41", "orange-ink", "#00FF41", "ink2", "#8FDF9C", "muted", "#5FAF6C", "pencil", "#1F7A34", "red", "#FF4F5E", "outer", "#000000", "onor", "#000000") },
            new Preset { Name = "Grau & Blau", Paper = "#DDE1E6", Ink = "#11161C", Stamp = "#2F7DE1", Card = "#F4F6F8" },
            new Preset { Name = "Grün-Formular", Paper = "#DCE5D3", Ink = "#13201A", Stamp = "#C8A400", Card = "#F2F6EE" },
            new Preset { Name = "Rosa Durchschlag", Paper = "#F0DCDC", Ink = "#1E1214", Stamp = "#C2185B", Card = "#FAF0F0" },
            new Preset { Name = "Dunkel", Paper = "#22201D", Ink = "#F1ECE2", Stamp = "#FF8A1F", Card = "#2E2B27" },
        };

        internal static IEnumerable<string> PresetNames => Presets.Select(p => p.Name);

        internal static ThemeColors FromPreset(string name)
        {
            var p = Presets.FirstOrDefault(x => x.Name == name) ?? Presets[0];
            return new ThemeColors { Base = p.Name, Paper = p.Paper, Card = p.Card, Ink = p.Ink, Stamp = p.Stamp };
        }

        /// <summary>Entspricht das Theme genau einer Vorlage (vier Farben + Zusatz-Töne)?</summary>
        internal static bool Same(ThemeColors t, string preset)
        {
            var p = Presets.FirstOrDefault(x => x.Name == preset);
            if (p == null || t == null) return false;
            bool xSame = p.X != null ? t.Base == p.Name : Presets.FirstOrDefault(x => x.Name == t.Base)?.X == null;
            return Eq(t.Paper, p.Paper) && Eq(t.Card, p.Card) && Eq(t.Ink, p.Ink) && Eq(t.Stamp, p.Stamp) && xSame;
        }
        private static bool Eq(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        /// <summary>Vier Farben einer Vorlage für die kleinen Farbstreifen.</summary>
        internal static Color[] Swatch(string preset)
        {
            var p = Presets.FirstOrDefault(x => x.Name == preset) ?? Presets[0];
            return new[] { Hex(p.Paper), Hex(p.Card), Hex(p.Ink), Hex(p.Stamp) };
        }

        // ---------- Overlay ----------
        internal static readonly (string id, string name)[] Overlays =
        {
            ("aus", "Aus"), ("scan", "Scanlines"), ("glow", "Phosphor-Leuchten"), ("crt", "Röhrenmonitor"),
            ("mask", "Lochmaske"), ("grid", "Radar-Raster"), ("sweep", "Abtaststrahl"),
        };
        internal static readonly (string hex, string name)[] Glows =
        {
            ("#4DFF8A", "Phosphor"), ("#00FF41", "Matrix"), ("#9CFF57", "Gelbgrün"), ("#2BD9A0", "Smaragd"), ("#B6FFD8", "Mint"),
        };

        // ---------- Zustand ----------
        internal static string Mode = White;
        internal static ThemeColors WhiteT = FromPreset(DefWhite), DarkT = FromPreset(DefDark);
        internal static string Ov = "aus";
        internal static int OvStrength = 50;
        // Schrift lesbar wie in den Spiel-Einstellungen: dieselbe Schriftart, aber so groß wie dort und kaum verdickt.
        internal const int DefFontWeight = 20, DefFontScale = 125, MinFontScale = 100, MaxFontScale = 140;
        internal static int FontWeight = DefFontWeight;   // Schriftdicke im Menü, 0..100 % (0 = genau wie das Spiel)
        internal static int FontScale = DefFontScale;     // Schriftgröße, 100..140 %: vergrößert das ganze Menü, damit nichts abgeschnitten wird
        internal static string OvGlow = Glows[0].hex;
        internal static Pal C = new Pal();
        internal static event Action Changed;

        private static ConfigEntry<string> cMode, cWhite, cDark, cOv, cOvGlow;
        private static ConfigEntry<int> cOvS, cFont, cScale;
        private static bool loaded;
        internal const string Section = "Menü-Aussehen";

        internal static ThemeColors Active => Mode == Dark ? DarkT : WhiteT;

        internal static void Load()
        {
            if (loaded) return;
            loaded = true;
            try
            {
                var f = Jarvis.Mates.Personal;
                cMode = f.Bind(Section, "Modus", White, "white = White Mode, dark = Dark Mode (Knopf oben im Modify-Flow-Menü).");
                cWhite = f.Bind(Section, "White Mode", Ser(FromPreset(DefWhite)), "Vorlage|Papier|Karteikarte|Tinte|Stempel");
                cDark = f.Bind(Section, "Dark Mode", Ser(FromPreset(DefDark)), "Vorlage|Papier|Karteikarte|Tinte|Stempel");
                cOv = f.Bind(Section, "Terminal-Overlay", "aus", "aus, scan, glow, crt, mask, grid, sweep");
                cOvS = f.Bind(Section, "Overlay-Stärke", 50, "10 bis 100 %");
                cOvGlow = f.Bind(Section, "Overlay-Leuchtfarbe", Glows[0].hex, "#RRGGBB");
                // neuer Name: der alte Wert („Schriftdicke“) galt für die kleine Schrift und soll nicht weiter wirken
                cFont = f.Bind(Section, "Schriftdicke 2", DefFontWeight, "0 bis 100 % (0 = genau wie in den Spiel-Einstellungen).");
                cScale = f.Bind(Section, "Schriftgröße", DefFontScale, "100 bis 140 %.");
                FontWeight = Mathf.Clamp(cFont.Value, 0, 100);
                FontScale = Mathf.Clamp(cScale.Value, MinFontScale, MaxFontScale);
                Mode = cMode.Value == Dark ? Dark : White;
                WhiteT = De(cWhite.Value) ?? FromPreset(DefWhite);
                DarkT = De(cDark.Value) ?? FromPreset(DefDark);
                Ov = Overlays.Any(o => o.id == cOv.Value) ? cOv.Value : "aus";
                OvStrength = Mathf.Clamp(cOvS.Value, 10, 100);
                OvGlow = IsHex(cOvGlow.Value) ? cOvGlow.Value.ToUpperInvariant() : Glows[0].hex;
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("[Modify Flow] Aussehen nicht geladen: " + e.Message); }
            Compute();
        }

        /// <summary>Speichern und neu mischen. Das Menü baut sich danach über Changed neu auf.</summary>
        internal static void Save()
        {
            try
            {
                Load();
                if (cMode != null)
                {
                    cMode.Value = Mode; cWhite.Value = Ser(WhiteT); cDark.Value = Ser(DarkT);
                    cOv.Value = Ov; cOvS.Value = OvStrength; cOvGlow.Value = OvGlow; cFont.Value = FontWeight; cScale.Value = FontScale;
                    if (!Jarvis.Mates.Personal.SaveOnConfigSet) Jarvis.Mates.Personal.Save();
                }
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("[Modify Flow] Aussehen nicht gespeichert: " + e.Message); }
            Compute();
            try { Changed?.Invoke(); } catch (Exception e) { LethalFlowPlugin.Log.LogError("[Modify Flow] " + e); }
        }

        private static string Ser(ThemeColors t) => $"{t.Base}|{t.Paper}|{t.Card}|{t.Ink}|{t.Stamp}";
        private static ThemeColors De(string s)
        {
            var p = (s ?? "").Split('|');
            if (p.Length != 5 || !IsHex(p[1]) || !IsHex(p[2]) || !IsHex(p[3]) || !IsHex(p[4])) return null;
            return new ThemeColors { Base = Presets.Any(x => x.Name == p[0]) ? p[0] : "Standard", Paper = p[1].ToUpperInvariant(), Card = p[2].ToUpperInvariant(), Ink = p[3].ToUpperInvariant(), Stamp = p[4].ToUpperInvariant() };
        }

        internal static bool IsHex(string v) => v != null && v.Length == 7 && v[0] == '#' && v.Skip(1).All(Uri.IsHexDigit);

        // ---------- Mischen (wie applyCol in p08.html) ----------
        internal static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out var c); c.a = 1f; return c; }
        internal static string ToHex(Color c) => "#" + ColorUtility.ToHtmlStringRGB(c);
        private static Color Mix(Color a, float p, Color b) => new Color(a.r * p / 100f + b.r * (100f - p) / 100f, a.g * p / 100f + b.g * (100f - p) / 100f, a.b * p / 100f + b.b * (100f - p) / 100f, 1f);

        private static float Lin(float v) => v <= 0.03928f ? v / 12.92f : Mathf.Pow((v + 0.055f) / 1.055f, 2.4f);
        internal static float Lum(Color c) => 0.2126f * Lin(c.r) + 0.7152f * Lin(c.g) + 0.0722f * Lin(c.b);
        internal static float Contrast(Color a, Color b) { float x = Lum(a), y = Lum(b); return (Mathf.Max(x, y) + 0.05f) / (Mathf.Min(x, y) + 0.05f); }

        /// <summary>Kontrast-Warnung (leer = alles gut lesbar).</summary>
        internal static string Warning(ThemeColors t)
        {
            var msg = new List<string>();
            float c1 = Contrast(Hex(t.Card), Hex(t.Ink));
            float c2 = Mathf.Max(Contrast(Hex(t.Stamp), Hex(t.Ink)), Contrast(Hex(t.Stamp), Hex(t.Paper)));
            if (c1 < 4.5f) msg.Add($"Tinte auf Karteikarte hat nur {c1.ToString("0.0", CultureInfo.GetCultureInfo("de-DE"))}:1 Kontrast (mind. 4,5:1).");
            if (c2 < 3f) msg.Add($"Text auf Stempel hat nur {c2.ToString("0.0", CultureInfo.GetCultureInfo("de-DE"))}:1 Kontrast.");
            return string.Join(" ", msg);
        }

        internal static void Compute()
        {
            var t = Active;
            Color paper = Hex(t.Paper), ink = Hex(t.Ink), orange = Hex(t.Stamp), card = Hex(t.Card), red = Hex("#B3141B"), white = Lum(paper) < 0.35f ? Mix(paper, 55, ink) : Color.white;
            var p = new Pal { Paper = paper, Ink = ink, Stamp = orange, Card = card, DarkPaper = Lum(paper) < 0.35f };
            p.Paper2 = Mix(paper, 88, ink);          // m0
            p.White = Mix(paper, 25, white);         // m2
            p.Ink2 = Mix(ink, 80, paper);            // m3
            p.Muted = Mix(ink, 62, paper);           // m4
            p.Pencil = Mix(ink, 72, paper);          // m5
            p.StampInk = Mix(orange, 70, ink);       // m6
            p.Head = Mix(ink, 92, paper);            // m7 (dark)
            p.Head2 = Mix(ink, 84, paper);           // m8
            p.HeadDim = Mix(paper, 78, ink);         // m9
            p.HeadStamp = Mix(orange, 75, paper);    // m10
            p.StampHover = Mix(orange, 85, Color.white); // m11
            p.Hover = Mix(paper, 80, ink);           // m12
            p.RowLine = Mix(paper, 70, ink);         // m13
            p.DupBg = Mix(card, 80, red);            // m14
            p.Grid = Mix(paper, 90, ink);            // m15
            p.LockBg = Mix(paper, 70, card);         // m16
            p.Hit = Mix(card, 70, orange);           // m17
            p.LinkDim = Mix(ink, 50, paper);         // m18
            p.HeadFg = paper;
            p.Red = red;
            p.Outer = Hex("#121110");
            p.OnStamp = Contrast(orange, ink) >= Contrast(orange, paper) ? ink : paper;
            var x = Presets.FirstOrDefault(q => q.Name == t.Base)?.X;
            if (x != null)
                foreach (var kv in x)
                {
                    var c = Hex(kv.Value);
                    switch (kv.Key)
                    {
                        case "dark": p.Head = c; break;
                        case "dark2": p.Head2 = c; break;
                        case "headfg": p.HeadFg = c; break;
                        case "headdim": p.HeadDim = c; break;
                        case "headorange": p.HeadStamp = c; break;
                        case "orange-ink": p.StampInk = c; break;
                        case "ink2": p.Ink2 = c; break;
                        case "muted": p.Muted = c; break;
                        case "pencil": p.Pencil = c; break;
                        case "red": p.Red = c; break;
                        case "outer": p.Outer = c; break;
                        case "onor": p.OnStamp = c; break;
                    }
                }
            C = p;
        }

        internal static string RichHex(Color c) => "#" + ColorUtility.ToHtmlStringRGB(c);
    }
}
