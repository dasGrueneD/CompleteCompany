// Modify Flow – kleine UI-Bausteine aus Code (uGUI + TextMeshPro), ohne eigenes AssetBundle.
// 0.73: Aussehen „Firmen-Formular“ (Entwurf 08): Farben aus Theme (MenuTheme.cs), harte Rahmen, Ankreuzfelder.
// Schrift wird vom Spielmenü übernommen (FlowMenu.Inject), Größe über Theme.FontScale (ganzes Menü).

using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LethalFlow.Modules.Menu
{
    internal enum BtnStyle { Normal, Primary, Dark, Ghost, HeadGhost }

    internal static class W
    {
        internal static TMP_FontAsset Font;

        // 0.79.8: ganze Menü-Schrift etwas kräftiger (Face Dilate auf einer Kopie des Font-Materials, Breite bleibt gleich)
        // 0.79.9: einstellbar unter Modify Flow > Skill-Tree > D · Schrift (0..100 %, 20 % = 0.1 Dilate)
        // 0.85 (Wunsch 22.11.: „lässt sich nicht spürbar verändern“): Face Dilate allein bringt bei der Spielschrift (kleiner SDF-Rand)
        // kaum Unterschied. Darum zusätzlich eine zweite, leicht versetzte Kopie jedes Menütexts (FauxBold) – deutlich sichtbar.
        internal static float Dilate => Mathf.Clamp(Theme.FontWeight, 0, 100) / 200f;
        /// <summary>Versatz der Kopie in Menü-Pixeln: 0 % = keine Kopie, 50 % = 0,6, 100 % = 1,6.</summary>
        internal static float GhostOffset { get { float w = Mathf.Clamp(Theme.FontWeight, 0, 100); return w <= 20f ? 0f : w <= 50f ? (w - 20f) / 30f * 0.6f : 0.6f + (w - 50f) / 50f * 1.0f; } }
        internal static int WeightVersion;
        internal static void ApplyDilate()
        {
            foreach (var m in thick.Values) if (m != null && m.HasProperty(ShaderUtilities.ID_FaceDilate)) m.SetFloat(ShaderUtilities.ID_FaceDilate, Dilate);
            WeightVersion++;
        }
        private static readonly Dictionary<TMP_FontAsset, Material> thick = new Dictionary<TMP_FontAsset, Material>();
        internal static void Thick(TMP_Text t)
        {
            if (t == null || t.font == null || t.font.material == null) return;
            if (!thick.TryGetValue(t.font, out var m) || m == null)
            {
                m = new Material(t.font.material) { name = t.font.material.name + " (LF kraeftig)" };
                if (m.HasProperty(ShaderUtilities.ID_FaceDilate)) m.SetFloat(ShaderUtilities.ID_FaceDilate, Dilate);
                thick[t.font] = m;
            }
            t.fontSharedMaterial = m;
        }
        private static Pal P => Theme.C;

        // Grundtöne (0.73)
        internal static Color Paper => P.Paper;
        internal static Color Card => P.Card;
        internal static Color Ink => P.Ink;
        internal static Color Ink2 => P.Ink2;
        internal static Color Stamp => P.Stamp;
        internal static Color OnStamp => P.OnStamp;
        // alte Namen (Tasten-Reiter usw.)
        internal static Color Accent => P.Ink;
        internal static Color Bg => P.Paper;
        internal static Color Panel => P.Card;
        internal static Color Field => P.White;
        internal static Color Dim => P.Ink2;
        internal static Color Faint => P.Muted;
        internal static Color Dark => P.Paper;

        internal static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = 5 };
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        internal static RectTransform Stretch(RectTransform r, float l = 0, float t = 0, float rr = 0, float b = 0)
        {
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
            r.offsetMin = new Vector2(l, b); r.offsetMax = new Vector2(-rr, -t);
            return r;
        }

        /// <summary>Feste Größe, verankert an (ax, ay) mit Pivot gleich Anker.</summary>
        internal static RectTransform Place(RectTransform r, float ax, float ay, float x, float y, float w, float h)
        {
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(ax, ay);
            r.anchoredPosition = new Vector2(x, y); r.sizeDelta = new Vector2(w, h);
            return r;
        }

        /// <summary>Oben über die ganze Breite, Höhe h, Abstand top von oben.</summary>
        internal static RectTransform TopBar(RectTransform r, float top, float h, float l = 0, float rr = 0)
        {
            r.anchorMin = new Vector2(0, 1); r.anchorMax = new Vector2(1, 1); r.pivot = new Vector2(0.5f, 1);
            r.offsetMin = new Vector2(l, -top - h); r.offsetMax = new Vector2(-rr, -top);
            return r;
        }

        internal static Image Img(Component c, Color col, bool raycast = true)
        {
            var i = c.gameObject.GetComponent<Image>();
            if (i == null) i = c.gameObject.AddComponent<Image>();
            i.color = col; i.raycastTarget = raycast;
            return i;
        }

        /// <summary>Alt (0.22): weicher Rand über Outline. 0.73: harter Rahmen.</summary>
        internal static void Border(Component c, Color col, float px = 1.5f) => Frame((RectTransform)c.transform, col, px);

        /// <summary>Rahmen aus vier dünnen Bildern (scharf). Liegt innen am Rand.</summary>
        internal static RectTransform Frame(RectTransform r, Color c, float px, string name = "Frame")
        {
            var f = Stretch(Rect(name, r));
            var le = f.gameObject.AddComponent<LayoutElement>(); le.ignoreLayout = true;
            void Side(string n, Vector2 amin, Vector2 amax, Vector2 omin, Vector2 omax)
            {
                var s = Rect(n, f); Img(s, c, false);
                s.anchorMin = amin; s.anchorMax = amax; s.offsetMin = omin; s.offsetMax = omax;
            }
            Side("T", new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -px), Vector2.zero);
            Side("B", Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, px));
            Side("L", Vector2.zero, new Vector2(0, 1), Vector2.zero, new Vector2(px, 0));
            Side("R", new Vector2(1, 0), Vector2.one, new Vector2(-px, 0), Vector2.zero);
            return f;
        }

        /// <summary>Nur eine Linie an einer Seite (0 = oben, 1 = unten, 2 = links, 3 = rechts).</summary>
        internal static RectTransform Edge(RectTransform r, int side, Color c, float px)
        {
            var s = Rect("Edge", r); Img(s, c, false);
            var le = s.gameObject.AddComponent<LayoutElement>(); le.ignoreLayout = true;
            switch (side)
            {
                case 0: s.anchorMin = new Vector2(0, 1); s.anchorMax = Vector2.one; s.offsetMin = new Vector2(0, -px); s.offsetMax = Vector2.zero; break;
                case 1: s.anchorMin = Vector2.zero; s.anchorMax = new Vector2(1, 0); s.offsetMin = Vector2.zero; s.offsetMax = new Vector2(0, px); break;
                case 2: s.anchorMin = Vector2.zero; s.anchorMax = new Vector2(0, 1); s.offsetMin = Vector2.zero; s.offsetMax = new Vector2(px, 0); break;
                default: s.anchorMin = new Vector2(1, 0); s.anchorMax = Vector2.one; s.offsetMin = new Vector2(-px, 0); s.offsetMax = Vector2.zero; break;
            }
            return s;
        }

        internal static TextMeshProUGUI Text(Transform parent, string s, float size, Color col, TextAlignmentOptions al = TextAlignmentOptions.MidlineLeft, string name = "Text")
        {
            var r = Rect(name, parent);
            var t = r.gameObject.AddComponent<TextMeshProUGUI>();
            if (Font != null) t.font = Font;
            t.textPreprocessor = MenuGlyphs.Instance;
            Thick(t);
            r.gameObject.AddComponent<FauxBold>().Src = t;   // 0.85
            t.text = s; t.fontSize = size; t.color = col; t.alignment = al;
            t.enableWordWrapping = false; t.overflowMode = TextOverflowModes.Ellipsis; t.raycastTarget = false; t.richText = false;
            return t;
        }

        /// <summary>Mehrzeiliger Text, Höhe richtet sich nach dem Inhalt (für Layout-Gruppen).</summary>
        internal static TextMeshProUGUI Para(Transform parent, string s, float size, Color col, string name = "Para")
        {
            var t = Text(parent, s, size, col, TextAlignmentOptions.TopLeft, name);
            t.enableWordWrapping = true; t.overflowMode = TextOverflowModes.Overflow;
            return t;
        }

        internal static LayoutElement Size(Component c, float minH = -1, float prefH = -1, float minW = -1, float prefW = -1, float flexW = -1)
        {
            var le = c.gameObject.GetComponent<LayoutElement>();
            if (le == null) le = c.gameObject.AddComponent<LayoutElement>();
            le.minHeight = minH; le.preferredHeight = prefH; le.minWidth = minW; le.preferredWidth = prefW; le.flexibleWidth = flexW;
            return le;
        }

        internal static HorizontalLayoutGroup HRow(Component c, float spacing = 6, int padL = 0, int padR = 0, int padT = 0, int padB = 0)
        {
            var h = c.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = spacing; h.padding = new RectOffset(padL, padR, padT, padB);
            h.childControlWidth = true; h.childControlHeight = true; h.childForceExpandWidth = false; h.childForceExpandHeight = true;
            h.childAlignment = TextAnchor.MiddleLeft;
            return h;
        }

        internal static VerticalLayoutGroup VCol(Component c, float spacing = 4, int padL = 0, int padR = 0, int padT = 0, int padB = 0)
        {
            var v = c.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = spacing; v.padding = new RectOffset(padL, padR, padT, padB);
            v.childControlWidth = true; v.childControlHeight = true; v.childForceExpandWidth = true; v.childForceExpandHeight = false;
            return v;
        }

        /// <summary>Abschnittskopf (Formular): Papier-2-Fläche, fette Tinte, Rahmen.</summary>
        internal static RectTransform Header(Transform parent, string text, float size, float height, string name)
        {
            var r = Rect(name, parent);
            Img(r, P.Paper2, false);
            Size(r, minH: height, prefH: height);
            Frame(r, P.Ink, 2f);
            var t = Text(r, text, size, P.Ink, name: "HeaderText");
            t.fontStyle = FontStyles.Bold; t.richText = true;
            Stretch(t.rectTransform, 14, 0, 14, 0);
            return r;
        }

        internal static Button Btn(Transform parent, string label, float size, Action onClick, out TextMeshProUGUI text, bool filled = false) =>
            Btn(parent, label, size, onClick, out text, filled ? BtnStyle.Primary : BtnStyle.Normal);

        internal static Button Btn(Transform parent, string label, float size, Action onClick, out TextMeshProUGUI text, BtnStyle style, float border = 2f)
        {
            var r = Rect("Button", parent);
            Color bg, fg, hb, hf, bc;
            switch (style)
            {
                case BtnStyle.Primary: bg = P.Stamp; fg = P.OnStamp; hb = P.StampHover; hf = P.OnStamp; bc = P.Ink; break;
                case BtnStyle.Dark: bg = P.Ink; fg = P.Paper; hb = P.Stamp; hf = P.OnStamp; bc = P.Ink; break;
                case BtnStyle.Ghost: bg = new Color(0, 0, 0, 0); fg = P.Ink; hb = P.Paper2; hf = P.Ink; bc = P.Ink; break;
                case BtnStyle.HeadGhost: bg = new Color(0, 0, 0, 0); fg = P.HeadFg; hb = P.HeadFg; hf = P.Head; bc = P.HeadFg; break;
                default: bg = P.Card; fg = P.Ink; hb = P.Paper2; hf = P.Ink; bc = P.Ink; break;
            }
            var img = Img(r, bg);
            var b = r.gameObject.AddComponent<Button>();
            b.targetGraphic = img; b.transition = Selectable.Transition.None;
            var nav = b.navigation; nav.mode = Navigation.Mode.None; b.navigation = nav;
            if (border > 0) Frame(r, bc, border);
            text = Text(r, label, size, fg, TextAlignmentOptions.Center);
            text.fontStyle = FontStyles.Bold;
            Stretch(text.rectTransform, 6, 0, 6, 0);
            var look = r.gameObject.AddComponent<BtnLook>();
            look.Set(b, img, text, bg, fg, hb, hf);
            if (onClick != null) b.onClick.AddListener(() => { try { onClick(); } catch (Exception e) { LethalFlowPlugin.Log.LogError("[Modify Flow] " + e); } });
            return b;
        }

        internal static Button Btn(Transform parent, string label, float size, Action onClick, bool filled = false) => Btn(parent, label, size, onClick, out _, filled);
        internal static Button Btn(Transform parent, string label, float size, Action onClick, BtnStyle style) => Btn(parent, label, size, onClick, out _, style);

        /// <summary>Farben eines Knopfs nachträglich ändern (z. B. ausgewählt).</summary>
        internal static void Recolor(Button b, Color bg, Color fg)
        {
            var l = b.GetComponent<BtnLook>();
            if (l != null) l.SetColors(bg, fg); else { var i = b.GetComponent<Image>(); if (i) i.color = bg; var t = b.GetComponentInChildren<TextMeshProUGUI>(); if (t) t.color = fg; }
        }

        /// <summary>Ankreuzfeld (Kästchen, angekreuzt = Stempelfarbe mit X, oder volle Tinte).</summary>
        internal static RectTransform Check(Transform parent, bool on, float s, Color line, bool filledInk = false)
        {
            var r = Rect("Check", parent);
            Img(r, on ? (filledInk ? P.Ink : P.Stamp) : new Color(0, 0, 0, 0), false);
            Frame(r, line, 2f);
            if (on && !filledInk)
            {
                var x = Text(r, "X", s * 0.72f, P.OnStamp, TextAlignmentOptions.Center, "X");
                x.fontStyle = FontStyles.Bold; Stretch(x.rectTransform);
            }
            return r;
        }

        internal static TMP_InputField Input(Transform parent, string value, float size, string placeholder = "")
        {
            var r = Rect("Input", parent);
            r.gameObject.SetActive(false); // erst fertig bauen, dann aktivieren (sonst meckert TMP_InputField)
            var bg = Img(r, P.White);
            Frame(r, P.Ink, 2f);
            var area = Stretch(Rect("Text Area", r), 10, 2, 10, 2);
            area.gameObject.AddComponent<RectMask2D>();
            var txt = Text(area, "", size, P.Ink); Stretch(txt.rectTransform); txt.overflowMode = TextOverflowModes.Overflow;
            var ph = Text(area, placeholder, size, P.Muted, name: "Placeholder"); Stretch(ph.rectTransform); ph.fontStyle = FontStyles.Italic;
            var f = r.gameObject.AddComponent<TMP_InputField>();
            f.textViewport = area; f.textComponent = txt; f.placeholder = ph; f.targetGraphic = bg;
            f.transition = Selectable.Transition.None;
            if (Font != null) f.fontAsset = Font;
            txt.textPreprocessor = null;   // Textfeld: Zeichen nicht ersetzen, sonst stimmt der Cursor nicht
            Thick(txt); Thick(ph);
            f.pointSize = size; f.lineType = TMP_InputField.LineType.SingleLine; f.richText = false;
            f.customCaretColor = true; f.caretColor = P.Ink; f.caretWidth = 2;
            f.selectionColor = new Color(P.Stamp.r, P.Stamp.g, P.Stamp.b, 0.45f);
            var nav = f.navigation; nav.mode = Navigation.Mode.None; f.navigation = nav;
            r.gameObject.SetActive(true);
            f.text = value ?? "";
            return f;
        }

        internal static Slider Slider(Transform parent, float min, float max, float value, bool whole)
        {
            var r = Rect("Slider", parent);
            Img(r, new Color(0, 0, 0, 0));    // ganze Fläche greift
            var bg = Rect("Background", r); Img(bg, P.Ink, false);
            bg.anchorMin = new Vector2(0, 0.5f); bg.anchorMax = new Vector2(1, 0.5f); bg.offsetMin = new Vector2(0, -3); bg.offsetMax = new Vector2(0, 3);
            var fillArea = Rect("Fill Area", r);
            fillArea.anchorMin = new Vector2(0, 0.5f); fillArea.anchorMax = new Vector2(1, 0.5f); fillArea.offsetMin = new Vector2(0, -3); fillArea.offsetMax = new Vector2(0, 3);
            var fill = Rect("Fill", fillArea); Img(fill, P.Stamp, false);
            fill.anchorMin = Vector2.zero; fill.anchorMax = new Vector2(0, 1); fill.offsetMin = fill.offsetMax = Vector2.zero;
            var area = Stretch(Rect("Handle Slide Area", r), 11, 0, 11, 0);
            var handle = Rect("Handle", area); var hi = Img(handle, P.Stamp);
            handle.anchorMin = new Vector2(0, 0.5f); handle.anchorMax = new Vector2(0, 0.5f); handle.sizeDelta = new Vector2(22, 30);
            Frame(handle, P.Ink, 3f);
            var s = r.gameObject.AddComponent<Slider>();
            s.fillRect = fill; s.handleRect = handle; s.targetGraphic = hi; s.transition = Selectable.Transition.None;
            s.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
            var nav = s.navigation; nav.mode = Navigation.Mode.None; s.navigation = nav;
            s.minValue = min; s.maxValue = max; s.wholeNumbers = whole; s.SetValueWithoutNotify(value);
            return s;
        }

        /// <summary>ScrollRect mit Maske und schmaler Leiste. Rückgabe: Inhalt (vertikale Liste).</summary>
        internal static RectTransform Scroll(RectTransform area, float spacing, out ScrollRect sr, int padL = 2, int padR = 2, int padT = 2, int padB = 6)
        {
            sr = area.gameObject.AddComponent<FlowScrollRect>();
            sr.horizontal = false; sr.vertical = true; sr.scrollSensitivity = 1f; sr.movementType = ScrollRect.MovementType.Clamped; sr.inertia = false;
            var vp = Stretch(Rect("Viewport", area), 0, 0, 16, 0);
            vp.gameObject.AddComponent<RectMask2D>();
            Img(vp, new Color(0, 0, 0, 0.001f));
            var content = Rect("Content", vp);
            content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1); content.pivot = new Vector2(0.5f, 1);
            content.offsetMin = content.offsetMax = Vector2.zero;
            var v = content.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = spacing; v.padding = new RectOffset(padL, padR, padT, padB);
            v.childControlWidth = true; v.childControlHeight = true; v.childForceExpandWidth = true; v.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var bar = Rect("Scrollbar", area);
            bar.anchorMin = new Vector2(1, 0); bar.anchorMax = new Vector2(1, 1); bar.pivot = new Vector2(1, 0.5f);
            bar.sizeDelta = new Vector2(10, 0); bar.anchoredPosition = Vector2.zero;
            Img(bar, P.Paper2);
            var slide = Stretch(Rect("Sliding Area", bar));
            var handle = Stretch(Rect("Handle", slide)); Img(handle, P.Ink2);
            var sb = bar.gameObject.AddComponent<Scrollbar>();
            sb.handleRect = handle; sb.targetGraphic = handle.GetComponent<Image>(); sb.direction = Scrollbar.Direction.BottomToTop; sb.transition = Selectable.Transition.None;
            var nav = sb.navigation; nav.mode = Navigation.Mode.None; sb.navigation = nav;
            sr.viewport = vp; sr.content = content; sr.verticalScrollbar = sb;
            sr.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
            return content;
        }

        // ---------- kleine Texturen für Raster und Overlay ----------
        private static readonly Dictionary<string, Texture2D> texCache = new Dictionary<string, Texture2D>();

        /// <summary>Weiße Kachel-Textur: Gitterlinie (1 px) oben und links, Kantenlänge n.</summary>
        internal static Texture2D GridTex(int n) => Tex("grid" + n, n, n, (x, y) => x == 0 || y == n - 1 ? 1f : 0f, TextureWrapMode.Repeat);
        /// <summary>Scanlines: 2 px frei, 2 px Linie.</summary>
        internal static Texture2D ScanTex() => Tex("scan", 1, 4, (x, y) => y < 2 ? 1f : 0f, TextureWrapMode.Repeat);
        /// <summary>Lochmaske: 1 px Linie, 2 px frei (senkrecht).</summary>
        internal static Texture2D MaskTex() => Tex("mask", 3, 1, (x, y) => x == 0 ? 1f : 0f, TextureWrapMode.Repeat);
        /// <summary>Vignette: Mitte frei, Rand voll (ab 55 % des Radius, elliptisch).</summary>
        internal static Texture2D VignetteTex() => Tex("vig", 128, 128, (x, y) =>
        {
            float dx = (x + 0.5f) / 64f - 1f, dy = (y + 0.5f) / 64f - 1f;
            float d = Mathf.Min(1f, Mathf.Sqrt(dx * dx + dy * dy) / 1.4142f);
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1.0f, d));
        }, TextureWrapMode.Clamp);
        /// <summary>Rand-Leuchten innen (wie box-shadow inset): außen voll, nach innen weg.</summary>
        internal static Texture2D InsetTex() => Tex("inset", 128, 128, (x, y) =>
        {
            float ex = Mathf.Min(x + 0.5f, 128f - x - 0.5f) / 64f, ey = Mathf.Min(y + 0.5f, 128f - y - 0.5f) / 64f;
            float e = Mathf.Min(ex, ey);   // 0 am Rand, 1 in der Mitte
            return Mathf.Pow(1f - Mathf.Clamp01(e / 0.35f), 2f);
        }, TextureWrapMode.Clamp);
        /// <summary>Senkrechter Verlauf für den Abtaststrahl (unten hell, oben weg).</summary>
        internal static Texture2D SweepTex() => Tex("sweep", 1, 64, (x, y) =>
        {
            float v = 1f - y / 63f;         // 0 = oben, 1 = unten
            if (v < 0.7f) return Mathf.Lerp(0f, 0.53f, v / 0.7f);
            if (v < 0.96f) return Mathf.Lerp(0.53f, 1f, (v - 0.7f) / 0.26f);
            return Mathf.Lerp(1f, 0f, (v - 0.96f) / 0.04f);
        }, TextureWrapMode.Clamp);

        private static Texture2D Tex(string key, int w, int h, Func<int, int, float> alpha, TextureWrapMode wrap)
        {
            if (texCache.TryGetValue(key, out var t) && t != null) return t;
            bool smooth = key == "vig" || key == "sweep" || key == "inset";
            t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = wrap, filterMode = smooth ? FilterMode.Bilinear : FilterMode.Point, name = "LF_" + key };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) px[y * w + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha(x, y)) * 255));
            t.SetPixels32(px); t.Apply(false, false);
            UnityEngine.Object.DontDestroyOnLoad(t);
            texCache[key] = t;
            return t;
        }
    }

    /// <summary>Zeichen, die in der Spielschrift fehlen (sonst leere Kästchen), beim Zeichnen durch vorhandene ersetzen.</summary>
    internal sealed class MenuGlyphs : ITextPreprocessor
    {
        internal static readonly MenuGlyphs Instance = new MenuGlyphs();
        private static readonly char[] Missing = { '→', '←', '↑', '↓', '✓', '✗' };
        public string PreprocessText(string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOfAny(Missing) < 0) return text;
            return text.Replace("→", "->").Replace("←", "<-").Replace("↑", "^").Replace("↓", "v").Replace("✓", "x").Replace("✗", "-");
        }
    }

    /// <summary>0.73: Knopf-Farben für normal, Maus darüber und gesperrt (statt Farbmultiplikation, die auf hellen Flächen nichts zeigt).</summary>
    internal sealed class BtnLook : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private Button b; private Image img; private TextMeshProUGUI txt;
        private Color bg, fg, hb, hf; private bool over, lastOn = true, init;

        public void Set(Button button, Image i, TextMeshProUGUI t, Color bg, Color fg, Color hb, Color hf)
        { b = button; img = i; txt = t; this.bg = bg; this.fg = fg; this.hb = hb; this.hf = hf; init = true; Paint(); }

        public void SetColors(Color bg, Color fg) { this.bg = bg; this.fg = fg; Paint(); }
        public void SetHover(Color hb, Color hf) { this.hb = hb; this.hf = hf; Paint(); }

        public void OnPointerEnter(PointerEventData e) { over = true; Paint(); }
        public void OnPointerExit(PointerEventData e) { over = false; Paint(); }
        private void OnDisable() { over = false; }

        private void LateUpdate()
        {
            if (!init || b == null) return;
            if (b.interactable != lastOn) Paint();
        }

        private void Paint()
        {
            if (!init || img == null) return;
            lastOn = b == null || b.interactable;
            if (!lastOn) { img.color = bg.a < 0.01f ? bg : Theme.C.Paper2; if (txt) txt.color = Theme.C.Muted; return; }
            img.color = over ? hb : bg;
            if (txt) txt.color = over ? hf : fg;
        }
    }

    /// <summary>Maus über einer Zeile: Hintergrund hervorheben und Beschreibung zeigen.</summary>
    internal sealed class RowHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public Image Bg; public Action Enter, Exit; public Color Normal = new Color(0, 0, 0, 0);
        public void OnPointerEnter(PointerEventData e) { if (Bg) Bg.color = Theme.C.Paper2; Enter?.Invoke(); }
        public void OnPointerExit(PointerEventData e) { if (Bg) Bg.color = Normal; Exit?.Invoke(); }
    }

    /// <summary>Mausrad: ein Raster = feste Strecke, egal ob das Eingabesystem 1 oder 120 pro Raster meldet
    /// (das neue Input System meldet 120 → mit fester Empfindlichkeit sprang die Liste sofort ans Ende).</summary>
    internal sealed class FlowScrollRect : ScrollRect
    {
        public float PixelsPerNotch = 60f;
        public override void OnScroll(PointerEventData e)
        {
            float d = Mathf.Abs(e.scrollDelta.y);
            if (d > 0.0001f) scrollSensitivity = d >= 30f ? PixelsPerNotch / 120f : PixelsPerNotch; // 120er-Raster oder 1er-Raster
            base.OnScroll(e);
        }
    }

    /// <summary>Regler: erst beim Loslassen speichern (sonst feuert SettingChanged bei jedem Pixel).</summary>
    internal sealed class SliderRelease : MonoBehaviour, IPointerUpHandler
    {
        public Action Released;
        public void OnPointerUp(PointerEventData e) => Released?.Invoke();
    }

    /// <summary>0.24: Text, der sich alle 0,5 s selbst aktualisiert (z. B. Totenmeldungen auf der Seite Mitspieler).</summary>
    internal sealed class LiveText : MonoBehaviour
    {
        public Func<string> Source; public TMPro.TextMeshProUGUI Target;
        private float next;
        private void Update()
        {
            if (Time.unscaledTime < next || Source == null || Target == null) return;
            next = Time.unscaledTime + 0.5f;
            try { var v = Source() ?? ""; if (Target.text != v) Target.text = v; } catch { }
        }
    }

    /// <summary>0.73: Linien aus Strecken (durchgezogen oder gestrichelt), z. B. Fäden im Skill-Tree oder gestrichelte Rahmen.</summary>
    internal sealed class LineGfx : MaskableGraphic
    {
        private struct L { public Vector2 a, b; public Color c; public float w; public float dash, gap; }
        private readonly List<L> list = new List<L>();

        public void Clear() { list.Clear(); SetVerticesDirty(); }
        public void Add(Vector2 a, Vector2 b, Color c, float w, float dash = 0, float gap = 0) { list.Add(new L { a = a, b = b, c = c, w = w, dash = dash, gap = gap }); SetVerticesDirty(); }

        /// <summary>Gestrichelter Rechteck-Rahmen (lokale Koordinaten, Pivot links oben, y nach unten negativ).</summary>
        public void DashRect(float w, float h, Color c, float px, float dash, float gap)
        {
            float o = px / 2f;
            Add(new Vector2(0, -o), new Vector2(w, -o), c, px, dash, gap);
            Add(new Vector2(0, -h + o), new Vector2(w, -h + o), c, px, dash, gap);
            Add(new Vector2(o, 0), new Vector2(o, -h), c, px, dash, gap);
            Add(new Vector2(w - o, 0), new Vector2(w - o, -h), c, px, dash, gap);
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            foreach (var l in list)
            {
                if (l.dash <= 0) { Seg(vh, l.a, l.b, l.w, l.c, true); continue; }
                float len = (l.b - l.a).magnitude; if (len < 0.01f) continue;
                var dir = (l.b - l.a) / len;
                for (float s = 0; s < len; s += l.dash + l.gap)
                    Seg(vh, l.a + dir * s, l.a + dir * Mathf.Min(len, s + l.dash), l.w, l.c, false);
            }
        }

        private static void Seg(VertexHelper vh, Vector2 a, Vector2 b, float w, Color c, bool caps)
        {
            var d = b - a; if (d.sqrMagnitude < 0.0001f) return;
            Vector2 n = new Vector2(-d.y, d.x).normalized * (w / 2f);
            if (caps) { Vector2 e = d.normalized * (w / 2f); a -= e; b += e; }   // Ecken geschlossen
            int i = vh.currentVertCount;
            var v = UIVertex.simpleVert; v.color = c;
            v.position = a - n; vh.AddVert(v);
            v.position = a + n; vh.AddVert(v);
            v.position = b + n; vh.AddVert(v);
            v.position = b - n; vh.AddVert(v);
            vh.AddTriangle(i, i + 1, i + 2); vh.AddTriangle(i + 2, i + 3, i);
        }
    }

    /// <summary>0.85: zweite, um ein paar Zehntelpixel versetzte Kopie eines Menütexts = kräftigere Schrift (Schriftdicke-Regler).</summary>
    internal sealed class FauxBold : MonoBehaviour
    {
        internal TextMeshProUGUI Src;
        private TextMeshProUGUI dst;
        private RectTransform dr;
        private string lastText; private Color lastCol; private float lastSize, lastOff = -1f; private FontStyles lastStyle; private TextAlignmentOptions lastAl;
        private int lastVer = -1; private Material lastMat; private bool lastEn, lastWrap, lastRich; private TextOverflowModes lastOv;

        private void LateUpdate()
        {
            if (Src == null) return;
            float off = W.GhostOffset;
            bool en = off > 0.01f && Src.enabled && !string.IsNullOrEmpty(Src.text) && Src.color.a > 0.01f;
            if (!en) { if (dst != null && dst.enabled) dst.enabled = false; lastEn = false; return; }
            if (dst == null)
            {
                var go = new GameObject("Bold", typeof(RectTransform));
                go.layer = gameObject.layer;
                dr = (RectTransform)go.transform; dr.SetParent(Src.rectTransform, false);
                dr.anchorMin = Vector2.zero; dr.anchorMax = Vector2.one; dr.pivot = Src.rectTransform.pivot;
                var le = go.AddComponent<LayoutElement>(); le.ignoreLayout = true;
                dst = go.AddComponent<TextMeshProUGUI>();
                dst.raycastTarget = false; dst.textPreprocessor = Src.textPreprocessor;
                lastText = null;
            }
            if (!dst.enabled) dst.enabled = true;
            if (!lastEn || off != lastOff || lastVer != W.WeightVersion) { dr.offsetMin = new Vector2(off, 0f); dr.offsetMax = new Vector2(off, 0f); lastOff = off; lastVer = W.WeightVersion; }
            lastEn = true;
            if (lastMat != Src.fontSharedMaterial || dst.font != Src.font) { dst.font = Src.font; dst.fontSharedMaterial = Src.fontSharedMaterial; lastMat = Src.fontSharedMaterial; lastText = null; }
            if (!ReferenceEquals(lastText, Src.text) || lastSize != Src.fontSize || lastStyle != Src.fontStyle || lastAl != Src.alignment || lastWrap != Src.enableWordWrapping || lastRich != Src.richText || lastOv != Src.overflowMode)
            {
                dst.enableWordWrapping = Src.enableWordWrapping; dst.overflowMode = Src.overflowMode; dst.richText = Src.richText;
                dst.enableAutoSizing = Src.enableAutoSizing; dst.fontSizeMin = Src.fontSizeMin; dst.fontSizeMax = Src.fontSizeMax;
                dst.characterSpacing = Src.characterSpacing; dst.lineSpacing = Src.lineSpacing; dst.wordSpacing = Src.wordSpacing; dst.margin = Src.margin;
                dst.fontSize = Src.fontSize; dst.fontStyle = Src.fontStyle; dst.alignment = Src.alignment;
                dst.text = Src.text;
                lastText = Src.text; lastWrap = Src.enableWordWrapping; lastRich = Src.richText; lastOv = Src.overflowMode; lastSize = Src.fontSize; lastStyle = Src.fontStyle; lastAl = Src.alignment;
            }
            if (lastCol != Src.color) { dst.color = Src.color; lastCol = Src.color; }
        }
    }
}
