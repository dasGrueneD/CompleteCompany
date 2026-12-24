// Modify Flow – Menüpunkt „Skill-Tree“ = Aussehen (eigener Code, 0.73 18.11., Entwurf 08).
// A · White Mode (Standard „Standard“), B · Dark Mode (Standard „Phosphor P1“): Vorlage wählen + 4 eigene Farben
// (Papier, Karteikarte, Tinte, Stempel), Zurücksetzen, Kontrast-Warnung. C · Terminal-Overlay (Standard „Aus“):
// Effekt, Leuchtfarbe, Stärke. Alles wirkt sofort (ohne „Übernehmen“) und gilt nur auf diesem PC.

using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LethalFlow.Modules.Menu
{
    internal sealed partial class FlowMenuUI
    {
        private static string LookInfo => L.En ? "Look of the skill tree and menu: white mode, dark mode, terminal overlay, font size and font weight. Switch directly with the LIGHT MODE / DARK MODE button at the top right. Open the skill tree itself with the SKILL TREE > button at the top right. Everything here takes effect now and only on your PC." : "Aussehen von Skill-Tree und Menü: White Mode, Dark Mode, Terminal-Overlay, Schriftgröße und Schriftdicke. " +
            "Oben rechts schaltest du mit dem Knopf LIGHT MODE / DARK MODE direkt um. Den Skill-Tree selbst öffnest du mit dem Knopf SKILL TREE > oben rechts. " +
            "Alles hier wirkt sofort und gilt nur auf deinem PC.";
        private const string LookWords = "Skill-Tree White Mode Dark Mode Farben Aussehen Vorlage Papier Karteikarte Tinte Stempel Terminal-Overlay Scanlines Phosphor Röhrenmonitor Lochmaske Radar Abtaststrahl Leuchtfarbe Schrift Schriftgröße Schriftdicke groß klein lesbar dick dünn Font size weight";

        private bool LookMatches() => Has(LookWords, filter) || Theme.PresetNames.Any(n => Has(n, filter));

        private void BuildLook()
        {
            ThemeSection(Theme.White, "WHITE MODE", L.T("Helles Aussehen. Standard: „" + Theme.DefWhite + "“.", "Light look. Default: \"" + Theme.DefWhite + "\"."), Theme.DefWhite);
            ThemeSection(Theme.Dark, "DARK MODE", L.T("Dunkles Aussehen. Standard: „" + Theme.DefDark + "“.", "Dark look. Default: \"" + Theme.DefDark + "\"."), Theme.DefDark);
            OverlaySection();
            FontSection();
        }

        // Schriftgröße und Schriftdicke des ganzen Menüs, wirkt sofort.
        private void FontSection()
        {
            var P = Theme.C;
            LookHead(L.T("SCHRIFT", "FONT"), false);
            var b = LookBody();
            W.Para(b, L.T($"Gilt für das ganze Modify-Flow-Menü mit Skill-Tree. Standard: Größe {Theme.DefFontScale} %, Dicke {Theme.DefFontWeight} %. Bei Dicke 0 % sieht die Schrift aus wie in den Spiel-Einstellungen.", $"Applies to the whole Modify Flow menu including the skill tree. Default: size {Theme.DefFontScale} %, weight {Theme.DefFontWeight} %. At weight 0 % the text looks like the game's own settings."), 20, P.Ink2, "Desc");
            var sz = W.Rect("FontScale", b); W.HRow(sz, 14).childForceExpandHeight = false;
            W.Size(sz, minH: 44, prefH: 44);
            var zl = W.Text(sz, L.T("Schriftgröße", "Font size"), 20, P.Ink, TextAlignmentOptions.MidlineLeft, "FontScaleLabel");
            W.Size(zl, minW: 170, prefW: 170, minH: 30, prefH: 30);
            var zs = W.Slider(sz, Theme.MinFontScale, Theme.MaxFontScale, Theme.FontScale, true);
            W.Size(zs, minW: 400, prefW: 560, minH: 40, prefH: 40);
            var zv = ValueBox(sz, Theme.FontScale + " %", 96, false);
            ((RectTransform)zv.transform.parent).GetComponent<LayoutElement>().minHeight = 40;
            int Snap(float v) => Mathf.Clamp(Mathf.RoundToInt(v / 5f) * 5, Theme.MinFontScale, Theme.MaxFontScale);
            zs.onValueChanged.AddListener(v => zv.text = Snap(v) + " %");
            // erst beim Loslassen: sonst wandert der Regler unter der Maus weg
            zs.gameObject.AddComponent<SliderRelease>().Released = () =>
            {
                int v = Snap(zs.value);
                if (v == Theme.FontScale) return;
                Theme.FontScale = v; Look(L.T("Schriftgröße ", "Font size ") + v + " %.");
            };
            W.Size(W.Rect("Spacer", sz), flexW: 1);

            var rr = W.Rect("FontWeight", b); var rh = W.HRow(rr, 14); rh.childForceExpandHeight = false;
            W.Size(rr, minH: 44, prefH: 44);
            var rl = W.Text(rr, L.T("Schriftdicke", "Font weight"), 20, P.Ink, TextAlignmentOptions.MidlineLeft, "FontWeightLabel");
            W.Size(rl, minW: 170, prefW: 170, minH: 30, prefH: 30);
            var s = W.Slider(rr, 0, 100, Theme.FontWeight, true);
            W.Size(s, minW: 400, prefW: 560, minH: 40, prefH: 40);
            var val = ValueBox(rr, Theme.FontWeight + " %", 96, false);
            ((RectTransform)val.transform.parent).GetComponent<LayoutElement>().minHeight = 40;
            s.onValueChanged.AddListener(v =>
            {
                int iv = Mathf.Clamp(Mathf.RoundToInt(v / 5f) * 5, 0, 100);
                val.text = iv + " %";
                if (iv != Theme.FontWeight) { Theme.FontWeight = iv; W.ApplyDilate(); }   // Vorschau live beim Ziehen
            });
            s.gameObject.AddComponent<SliderRelease>().Released = () => Look(L.T("Schriftdicke ", "Font weight ") + Theme.FontWeight + " %.");
            W.Size(W.Rect("Spacer", rr), flexW: 1);

            var acts = W.Rect("Actions", b); var ah = W.HRow(acts, 10); ah.childForceExpandHeight = false;
            W.Size(acts, minH: 44, prefH: 44);
            var rs = W.Btn(acts, L.T("SCHRIFT ZURÜCKSETZEN", "RESET FONT"), 16, () => { Theme.FontWeight = Theme.DefFontWeight; Theme.FontScale = Theme.DefFontScale; W.ApplyDilate(); Look(L.T("Schrift zurückgesetzt.", "Font reset.")); }, out var rt, BtnStyle.Normal);
            rs.name = "ResetFont";
            W.Size(rs, minW: rt.GetPreferredValues(rt.text).x + 40, prefW: rt.GetPreferredValues(rt.text).x + 40, minH: 44, prefH: 44);
            SectionEnd(true);
        }

        private void LookHead(string title, bool active)
        {
            var P = Theme.C;
            var h = W.Rect("Section", rowsContent);
            W.Img(h, P.Paper2, false);
            W.Size(h, minH: 44, prefH: 44);
            W.Frame(h, P.Ink, 2f);
            var row = W.HRow(h, 12, 16, 16, 0, 0); row.childForceExpandHeight = false;
            var badge = W.Rect("Letter", h); W.Img(badge, P.Ink, false); W.Size(badge, minW: 26, prefW: 26, minH: 24, prefH: 24);
            var lt = W.Text(badge, ((char)('A' + secNo++)).ToString(), 16, P.Paper, TextAlignmentOptions.Center, "LetterText"); lt.fontStyle = FontStyles.Bold; W.Stretch(lt.rectTransform);
            var t = W.Text(h, title, 20, P.Ink, TextAlignmentOptions.MidlineLeft, "HeaderText"); t.fontStyle = FontStyles.Bold;
            W.Size(t, minH: 28, prefH: 28, minW: t.GetPreferredValues(title).x + 4, prefW: t.GetPreferredValues(title).x + 4);
            if (active)
            {
                var st = W.Rect("Active", h); W.Size(st, minW: 80, prefW: 80, minH: 26, prefH: 26);
                W.Frame(st, P.StampInk, 2f);
                var at = W.Text(st, L.T("AKTIV", "ACTIVE"), 16, P.StampInk, TextAlignmentOptions.Center, "ActiveText"); at.fontStyle = FontStyles.Bold; W.Stretch(at.rectTransform);
                st.localRotation = Quaternion.Euler(0, 0, 3f);
            }
            W.Size(W.Rect("Spacer", h), flexW: 1);
        }

        private RectTransform LookBody()
        {
            var P = Theme.C;
            var b = W.Rect("LookBody", rowsContent);
            W.Img(b, P.Card, false);
            W.Edge(b, 2, P.Ink, 2f); W.Edge(b, 3, P.Ink, 2f);
            W.VCol(b, 14, 20, 20, 16, 22);
            return b;
        }

        private void Label(RectTransform parent, string s)
        {
            var t = W.Text(parent, s, 16, Theme.C.Ink2, TextAlignmentOptions.MidlineLeft, "Label"); t.fontStyle = FontStyles.Bold;
            W.Size(t, minH: 22, prefH: 22);
        }

        private static int ChipCols => Mathf.Clamp(Mathf.FloorToInt((ContentW - 40f + 8f) / 294f), 1, 4);

        private static GridLayoutGroup Grid(RectTransform parent, float cw, float ch, int cols, string name = "Grid")
        {
            var g = W.Rect(name, parent);
            var gl = g.gameObject.AddComponent<GridLayoutGroup>();
            gl.cellSize = new Vector2(cw, ch); gl.spacing = new Vector2(8, 8);
            gl.constraint = GridLayoutGroup.Constraint.FixedColumnCount; gl.constraintCount = cols;
            gl.startCorner = GridLayoutGroup.Corner.UpperLeft; gl.childAlignment = TextAnchor.UpperLeft;
            return gl;
        }

        private ThemeColors ThemeOf(string m) => m == Theme.Dark ? Theme.DarkT : Theme.WhiteT;
        private void SetTheme(string m, ThemeColors t) { if (m == Theme.Dark) Theme.DarkT = t; else Theme.WhiteT = t; }

        private void ThemeSection(string m, string title, string desc, string defName)
        {
            var P = Theme.C;
            var t = ThemeOf(m);
            LookHead(title, Theme.Mode == m);
            var b = LookBody();
            var d = W.Para(b, desc, 20, P.Ink2, "Desc");

            Label(b, L.T("VORLAGE", "PRESET"));
            var chips = Grid(b, 286, 42, ChipCols, "Presets");
            foreach (var name in Theme.PresetNames)
            {
                var n = name;
                bool sel = Theme.Same(t, n);
                var btn = W.Btn(chips.transform, MenuEn.Word(n), 18, () => { SetTheme(m, Theme.FromPreset(n)); Look(MenuEn.Word(n) + L.T(" für ", " for ") + title + L.T(" gewählt.", " chosen.")); }, out var tx, sel ? BtnStyle.Primary : BtnStyle.Normal);
                btn.name = "Preset";
                tx.alignment = TextAlignmentOptions.MidlineLeft; tx.margin = new Vector4(56, 0, 4, 0);
                if (!sel) tx.fontStyle = FontStyles.Normal;
                var sw = W.Rect("Swatch", btn.transform); W.Place(sw, 0, 0.5f, 12, 0, 40, 22);
                var cols = Theme.Swatch(n);
                for (int i = 0; i < 4; i++) { var s = W.Rect("S", sw); W.Img(s, cols[i], false); W.Place(s, 0, 0.5f, i * 10, 0, 10, 22); }
                W.Frame(sw, P.Ink, 1f);
            }

            Label(b, L.T("EIGENE FARBEN", "CUSTOM COLOURS"));
            var grid = Grid(b, Mathf.Min(560f, (ContentW - 40f - 28f) / 2f), 56, 2, "Colors");
            grid.spacing = new Vector2(28, 10);
            (string k, string n, string d)[] cols4 =
            {
                ("paper", L.T("Papier", "Paper"), L.T("Grund und Seitenfläche", "Background and page")), ("card", L.T("Karteikarte", "Card"), L.T("Karten, Abschnitte, Knöpfe", "Cards, sections, buttons")),
                ("ink", L.T("Tinte", "Ink"), L.T("Schrift, Rahmen, Kopfleiste", "Text, frames, header")), ("stamp", L.T("Stempel", "Stamp"), L.T("Auswahl, kaufbar, Knöpfe", "Selection, buyable, buttons")),
            };
            foreach (var (k, n, cd) in cols4)
            {
                var key = k;
                var cell = W.Rect("Color_" + k, grid.transform);
                var h = W.HRow(cell, 12); h.childForceExpandHeight = false;
                var lc = W.Rect("Text", cell); W.VCol(lc, 0); W.Size(lc, flexW: 1);
                var ln = W.Text(lc, n, 20, P.Ink, TextAlignmentOptions.MidlineLeft, "Name"); ln.fontStyle = FontStyles.Bold; W.Size(ln, minH: 26, prefH: 26);
                var ld = W.Text(lc, cd, 16, P.Ink2, TextAlignmentOptions.MidlineLeft, "Desc"); W.Size(ld, minH: 22, prefH: 22);
                var sw = W.Rect("Swatch", cell); W.Img(sw, Theme.Hex(t[key]), false); W.Frame(sw, P.Ink, 2f);
                W.Size(sw, minW: 72, prefW: 72, minH: 44, prefH: 44);
                var f = W.Input(cell, t[key].ToUpperInvariant(), 18);
                f.characterLimit = 7; f.textComponent.fontStyle = FontStyles.Bold;
                W.Size(f, minW: 124, prefW: 124, minH: 44, prefH: 44);
                f.onEndEdit.AddListener(v =>
                {
                    v = (v ?? "").Trim(); if (v.Length > 0 && v[0] != '#') v = "#" + v;
                    if (!Theme.IsHex(v)) { statusText.text = L.T($"<color={Red}>„{v}“ ist keine Farbe. Bitte als #RRGGBB eingeben, z. B. #E9E4D8.</color>", $"<color={Red}>\"{v}\" is not a colour. Please enter it as #RRGGBB, e.g. #E9E4D8.</color>"); f.SetTextWithoutNotify(ThemeOf(m)[key]); return; }
                    v = v.ToUpperInvariant();
                    if (string.Equals(v, ThemeOf(m)[key], StringComparison.OrdinalIgnoreCase)) return;
                    var c = ThemeOf(m).Copy(); c[key] = v; SetTheme(m, c);
                    Look($"{n} ({title}) = {v}");
                });
            }

            string warn = Theme.Warning(t);
            if (warn.Length > 0) { var w = W.Para(b, warn, 18, P.Red, "Warning"); }

            var acts = W.Rect("Actions", b); var ah = W.HRow(acts, 10); ah.childForceExpandHeight = false;
            W.Size(acts, minH: 44, prefH: 44);
            var rs = W.Btn(acts, L.T("AUF „" + defName.ToUpperInvariant() + "“ ZURÜCKSETZEN", "RESET TO \"" + defName.ToUpperInvariant() + "\""), 16, () => { SetTheme(m, Theme.FromPreset(defName)); Look(title + L.T(" zurückgesetzt.", " reset.")); }, out var rt, BtnStyle.Normal);
            rs.name = "Reset";
            W.Size(rs, minW: rt.GetPreferredValues(rt.text).x + 40, prefW: rt.GetPreferredValues(rt.text).x + 40, minH: 44, prefH: 44);
            if (Theme.Mode != m)
            {
                var tr = W.Btn(acts, L.T("JETZT AUSPROBIEREN", "TRY IT NOW"), 16, () => { Theme.Mode = m; Look(title + L.T(" an.", " on.")); }, out var trt, BtnStyle.Dark);
                tr.name = "TryMode";
                W.Size(tr, minW: trt.GetPreferredValues(trt.text).x + 40, prefW: trt.GetPreferredValues(trt.text).x + 40, minH: 44, prefH: 44);
            }
            SectionEnd(true);
        }

        private void OverlaySection()
        {
            var P = Theme.C;
            LookHead("TERMINAL-OVERLAY", false);
            var b = LookBody();
            W.Para(b, L.T("Effekt über dem ganzen Menü, wie ein alter Terminal-Bildschirm. Gilt für White und Dark Mode. Standard: „Aus“.", "Effect over the whole menu, like an old terminal screen. Applies to white and dark mode. Default: \"Off\"."), 20, P.Ink2, "Desc");

            Label(b, L.T("EFFEKT", "EFFECT"));
            var chips = Grid(b, 286, 42, ChipCols, "Overlays");
            foreach (var (id, name) in Theme.Overlays)
            {
                var oid = id; var on = name;
                bool sel = Theme.Ov == id;
                var btn = W.Btn(chips.transform, MenuEn.Word(name), 18, () => { if (Theme.Ov == oid) return; Theme.Ov = oid; Look("Terminal-Overlay: " + MenuEn.Word(on) + "."); }, out var tx, sel ? BtnStyle.Primary : BtnStyle.Normal);
                btn.name = "Overlay_" + id;
                if (!sel) tx.fontStyle = FontStyles.Normal;
            }

            Label(b, L.T("LEUCHTFARBE", "GLOW COLOUR"));
            var gl = W.Rect("Glow", b); var gh = W.HRow(gl, 14); gh.childForceExpandHeight = false;
            W.Size(gl, minH: 48, prefH: 48);
            foreach (var (hex, name) in Theme.Glows)
            {
                var hx = hex; var gn = name;
                bool sel = string.Equals(Theme.OvGlow, hex, StringComparison.OrdinalIgnoreCase);
                var cell = W.Rect("GlowCell", gl); W.Size(cell, minW: 70, prefW: 70, minH: 48, prefH: 48);
                if (sel) W.Frame(cell, P.Stamp, 3f, "Sel");
                var btn = W.Btn(cell, "", 14, () => { Theme.OvGlow = hx; Look(L.T("Leuchtfarbe: ", "Glow colour: ") + MenuEn.Word(gn) + "."); }, out _, BtnStyle.Normal);
                btn.name = "Glow_" + name;
                var br = (RectTransform)btn.transform; br.anchorMin = Vector2.zero; br.anchorMax = Vector2.one; br.offsetMin = new Vector2(7, 6); br.offsetMax = new Vector2(-7, -6);
                var c = Theme.Hex(hex);
                btn.GetComponent<BtnLook>().SetColors(c, P.Ink); btn.GetComponent<BtnLook>().SetHover(c, P.Ink);
            }
            var names = W.Text(b, string.Join("   ·   ", Theme.Glows.Select(g => MenuEn.Word(g.name))), 16, P.Ink2, TextAlignmentOptions.MidlineLeft, "GlowNames");
            W.Size(names, minH: 20, prefH: 20);

            var rr = W.Rect("Strength", b); var rh = W.HRow(rr, 14); rh.childForceExpandHeight = false;
            W.Size(rr, minH: 44, prefH: 44);
            var rl = W.Text(rr, L.T("Stärke", "Strength"), 20, P.Ink, TextAlignmentOptions.MidlineLeft, "StrengthLabel"); W.Size(rl, minW: 90, prefW: 90, minH: 30, prefH: 30);
            var s = W.Slider(rr, 10, 100, Theme.OvStrength, true);
            W.Size(s, minW: 400, prefW: 560, minH: 40, prefH: 40);
            var val = ValueBox(rr, Theme.OvStrength + " %", 96, false);
            ((RectTransform)val.transform.parent).GetComponent<LayoutElement>().minHeight = 40;
            s.onValueChanged.AddListener(v => val.text = (Mathf.RoundToInt(v / 5f) * 5) + " %");
            s.gameObject.AddComponent<SliderRelease>().Released = () =>
            {
                int v = Mathf.Clamp(Mathf.RoundToInt(s.value / 5f) * 5, 10, 100);
                if (v == Theme.OvStrength) return;
                Theme.OvStrength = v; Look(L.T("Overlay-Stärke ", "Overlay strength ") + v + " %.");
            };
            W.Size(W.Rect("Spacer", rr), flexW: 1);

            var acts = W.Rect("Actions", b); var ah = W.HRow(acts, 10); ah.childForceExpandHeight = false;
            W.Size(acts, minH: 44, prefH: 44);
            var rs = W.Btn(acts, L.T("AUF „AUS“ ZURÜCKSETZEN", "RESET TO \"OFF\""), 16, () => { Theme.Ov = "aus"; Theme.OvStrength = 50; Theme.OvGlow = Theme.Glows[0].hex; Look(L.T("Terminal-Overlay zurückgesetzt.", "Terminal overlay reset.")); }, out var rt, BtnStyle.Normal);
            rs.name = "ResetOverlay";
            W.Size(rs, minW: rt.GetPreferredValues(rt.text).x + 40, prefW: rt.GetPreferredValues(rt.text).x + 40, minH: 44, prefH: 44);
            SectionEnd(true);
        }

        /// <summary>Speichern und sofort neu zeichnen (Theme.Changed baut das ganze Menü neu, Seite und Scroll bleiben).</summary>
        private void Look(string msg)
        {
            Theme.Save();
            if (statusText != null) statusText.text = msg + L.T(" Gilt sofort, nur auf deinem PC.", " Applies now, only on your PC.");
        }

        /// <summary>Für AutoTest: White/Dark umschalten, Vorlage setzen, Overlay setzen.</summary>
        internal void TestLook(string mode, string whitePreset = null, string darkPreset = null, string overlay = null, int strength = 0)
        {
            if (mode == Theme.White || mode == Theme.Dark) Theme.Mode = mode;
            if (whitePreset != null) Theme.WhiteT = Theme.FromPreset(whitePreset);
            if (darkPreset != null) Theme.DarkT = Theme.FromPreset(darkPreset);
            if (overlay != null) Theme.Ov = overlay;
            if (strength > 0) Theme.OvStrength = strength;
            Theme.Save();
        }
        /// <summary>Für AutoTest: Schriftgröße 100..140 % setzen.</summary>
        internal void TestFontScale(int scale) { Theme.FontScale = Mathf.Clamp(scale, Theme.MinFontScale, Theme.MaxFontScale); Theme.Save(); }
        /// <summary>Für AutoTest (0.79.9): Schriftdicke 0..100 % setzen.</summary>
        internal void TestFont(int weight) { Theme.FontWeight = Mathf.Clamp(weight, 0, 100); W.ApplyDilate(); Theme.Save(); }
        internal string TestLookInfo => $"mode={Theme.Mode} white={Theme.WhiteT.Base}({Theme.WhiteT.Paper}) dark={Theme.DarkT.Base}({Theme.DarkT.Paper}) ov={Theme.Ov} {Theme.OvStrength}% {Theme.OvGlow} font={Theme.FontWeight}% size={Theme.FontScale}% inSkill={inSkill} page={current?.Id}";
    }
}
