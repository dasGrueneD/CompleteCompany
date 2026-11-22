// Modify Flow – Terminal-Overlay über dem ganzen Menü (eigener Code, 0.73, Entwurf 08 18.11.).
// Aus / Scanlines / Phosphor-Leuchten / Röhrenmonitor / Lochmaske / Radar-Raster / Abtaststrahl, Leuchtfarbe, Stärke 10-100 %.
// Werte wie applyOv in p08.html. Reine Anzeige (fängt keine Klicks ab). Leuchtende Schrift (text-shadow) gibt es in uGUI nicht,
// „Phosphor-Leuchten“ nutzt dafür Tönung + Randleuchten.

using UnityEngine;
using UnityEngine.UI;

namespace LethalFlow.Modules.Menu
{
    internal sealed class MenuOverlay : MonoBehaviour
    {
        private RectTransform rt;
        private CanvasGroup group;
        private RawImage scan, mask, grid, sweep;
        private bool flicker;
        private float sweepT;

        internal static MenuOverlay Create(RectTransform parent)
        {
            var r = W.Stretch(W.Rect("TerminalOverlay", parent));
            var le = r.gameObject.AddComponent<LayoutElement>(); le.ignoreLayout = true;
            var o = r.gameObject.AddComponent<MenuOverlay>();
            o.rt = r;
            o.group = r.gameObject.AddComponent<CanvasGroup>();
            o.group.blocksRaycasts = false; o.group.interactable = false;
            o.Build();
            return o;
        }

        private static Color Rgba(Color c, float a) => new Color(c.r, c.g, c.b, Mathf.Clamp01(a));

        private RawImage Raw(string name, Texture tex, Color col)
        {
            var r = W.Stretch(W.Rect(name, rt));
            var ri = r.gameObject.AddComponent<RawImage>();
            ri.texture = tex; ri.color = col; ri.raycastTarget = false;
            return ri;
        }

        private void Tint(float a, Color g) { var i = W.Img(W.Stretch(W.Rect("Tint", rt)), Rgba(g, a), false); }

        private void Build()
        {
            string ov = Theme.Ov;
            float k = Theme.OvStrength / 100f;
            var g = Theme.Hex(Theme.OvGlow);
            var black = Color.black;
            gameObject.SetActive(ov != "aus");
            switch (ov)
            {
                case "scan":
                    scan = Raw("Scan", W.ScanTex(), Rgba(black, 0.28f * k));
                    Tint(0.05f * k, g);
                    break;
                case "glow":
                    Tint(0.06f * k, g);
                    Raw("Glow", W.InsetTex(), Rgba(g, 0.16f * k));
                    break;
                case "crt":
                    scan = Raw("Scan", W.ScanTex(), Rgba(black, 0.3f * k));
                    Raw("Vignette", W.VignetteTex(), Rgba(black, 0.75f * k));
                    Tint(0.06f * k, g);
                    Raw("Glow", W.InsetTex(), Rgba(g, 0.18f * k));
                    flicker = true;
                    break;
                case "mask":
                    mask = Raw("Mask", W.MaskTex(), Rgba(g, 0.12f * k));
                    scan = Raw("Scan", W.ScanTex(), Rgba(black, 0.12f * k));
                    break;
                case "grid":
                    grid = Raw("Grid", W.GridTex(48), Rgba(g, 0.10f * k));
                    Raw("Vignette", W.VignetteTex(), Rgba(black, 0.35f * k));
                    break;
                case "sweep":
                    scan = Raw("Scan", W.ScanTex(), Rgba(black, 0.18f * k));
                    Tint(0.04f * k, g);
                    var sr = W.Rect("Sweep", rt);
                    sr.anchorMin = new Vector2(0, 1); sr.anchorMax = new Vector2(1, 1); sr.pivot = new Vector2(0.5f, 1);
                    sweep = sr.gameObject.AddComponent<RawImage>();
                    sweep.texture = W.SweepTex(); sweep.color = Rgba(g, 0.30f * k); sweep.raycastTarget = false;
                    break;
            }
            Layout();
        }

        private void OnRectTransformDimensionsChange() { if (rt != null) Layout(); }

        private void Layout()
        {
            var size = rt.rect.size;
            if (size.x < 1 || size.y < 1) return;
            if (scan) scan.uvRect = new Rect(0, 0, 1, size.y / 4f);
            if (mask) mask.uvRect = new Rect(0, 0, size.x / 3f, 1);
            if (grid) grid.uvRect = new Rect(0, 0, size.x / 48f, size.y / 48f);
        }

        private void Update()
        {
            if (flicker)
            {
                float t = Mathf.Repeat(Time.unscaledTime, 3.2f) / 3.2f;   // steps(1): 0-48 % 1, 48-50 % .93, 50-73 % 1, danach .96
                group.alpha = t < 0.48f ? 1f : t < 0.50f ? 0.93f : t < 0.73f ? 1f : 0.96f;
            }
            if (sweep)
            {
                float h = rt.rect.height;
                sweepT = Mathf.Repeat(sweepT + Time.unscaledDeltaTime / 7f, 1f);
                float top = Mathf.Lerp(-200f, h + 20f, sweepT);
                var r = sweep.rectTransform;
                r.offsetMin = new Vector2(0, -(top + 180f) + 0); r.offsetMax = new Vector2(0, -top);
            }
        }
    }
}
