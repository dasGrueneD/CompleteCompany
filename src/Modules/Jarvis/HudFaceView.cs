// Bringt „Linse + Maske“ und „Visierrand“ (HudFaces.cs) ins Spiel-HUD: Zeichenfläche, Beschriftung und die Werte des Spielers.
// Ein Panel in Pixeln der Vorlage hängt oben links in der Ecke und ist wie das Spiel-HUD angewinkelt. Der Chat hängt mit darin.
// Die Anzeigen, die das Modell ersetzt (Elads HUD bzw. die Figur des Spiels), sind so lange ausgeblendet.

using System;
using System.Collections.Generic;
using GameNetcodeStuff;
using LethalFlow.Modules.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LethalFlow.Modules.Jarvis
{
    /// <summary>Zeichenfläche: übernimmt die Dreiecke des Zeichenstifts (y zeigt in der Vorlage nach unten).</summary>
    internal sealed class HudPaint : MaskableGraphic
    {
        internal readonly HudPen Pen = new HudPen();
        internal float Power = 2f;   // siehe Linear

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Add(vh, Pen.Under); Add(vh, Pen);
        }

        private void Add(VertexHelper vh, HudPen p)
        {
            int n = vh.currentVertCount;
            for (int i = 0; i < p.V.Count; i++) vh.AddVert(new Vector3(p.V[i].x, -p.V[i].y), Linear(p.C[i]), Vector2.zero);
            for (int i = 0; i + 2 < p.I.Count; i += 3) vh.AddTriangle(n + p.I[i], n + p.I[i + 1], n + p.I[i + 2]);
        }

        /// <summary>Das Spiel mischt Farben linear, die Vorlage nicht. Ohne Umrechnung leuchten halbdurchsichtige Stellen viel zu stark und dunkle Flächen zu schwach.</summary>
        private Color Linear(Color c)
        {
            c.a = c.maxColorComponent < 0.1f ? 1f - (1f - c.a) * (1f - c.a) : Mathf.Pow(c.a, Power);
            return c;
        }
    }

    internal sealed class HudFaceView
    {
        internal const float Scale = 0.903f;   // Pixel der Vorlage in HUD-Einheiten
        /// <summary>Neigung um die Hochachse: 355 = wie das Spiel-HUD (zur Bildschirmmitte tiefer), 5 = wie die Vorlage (zur Bildschirmmitte höher).</summary>
        internal static float Yaw = 355f;
        private const float Step = 1f / 40f;   // Zeichentakt
        private static readonly string[] Replaced = { "Health", "Stamina", "BatteryLayout", "Self", "SelfRed", "SprintMeter", "WeightUI", "Batteries", "BatteriesOff" };

        private readonly LensFace lens;
        private readonly VisorFace visor;
        private readonly HudPaint paint;
        private readonly TextMeshProUGUI name, state, battery, weight;   // name fehlt bei der Linse, dort gibt es nur eine Zeile
        private readonly List<GameObject> hidden = new List<GameObject>();
        private float next, last, batteryA, weightA, labelA;

        internal RectTransform Root { get; }
        internal float ChatTop => lens != null ? 230f : 256f;

        internal HudFaceView(HUDManager hud, Transform parent, HudModel model)
        {
            Root = Child("LethalFlow.JarvisPanel", parent);
            Root.anchorMin = Root.anchorMax = Root.pivot = new Vector2(0, 1);
            Root.anchoredPosition = Vector2.zero; Root.sizeDelta = Vector2.zero;
            Root.localRotation = Quaternion.Euler(358f, Yaw, 0f);
            Root.localScale = Vector3.one * Scale;

            var area = Child("Paint", Root);
            area.gameObject.AddComponent<Canvas>();   // eigene Leinwand: das ständige Neuzeichnen baut nicht das ganze Spiel-HUD neu
            area.sizeDelta = Vector2.zero;
            paint = area.gameObject.AddComponent<HudPaint>(); paint.raycastTarget = false;

            var font = hud.chatText.font;
            if (model == HudModel.Linse)
            {
                lens = new LensFace();
                state = Label(font, LensFace.Cx, LensFace.Cy + LensFace.R + 26f, 13f, TextAlignmentOptions.Baseline, HudColors.Bright);
                battery = Label(font, LensFace.Cx - LensFace.CornerX, LensFace.Cy - LensFace.CornerY, 10.5f, TextAlignmentOptions.Midline, HudColors.Yellow);
                weight = Label(font, LensFace.Cx + LensFace.CornerX, LensFace.Cy - LensFace.CornerY, 10.5f, TextAlignmentOptions.Midline, HudColors.Bright);
            }
            else
            {
                visor = new VisorFace();
                name = Label(font, 31f, 36f, 10f, TextAlignmentOptions.BaselineLeft, HudColors.Orange);
                state = Label(font, 31f, 50f, 14f, TextAlignmentOptions.BaselineLeft, HudColors.Orange);
                battery = Label(font, 31f, 36f, 12f, TextAlignmentOptions.BaselineLeft, HudColors.Yellow);
                weight = Label(font, 31f, 36f, 12f, TextAlignmentOptions.BaselineLeft, HudColors.Bright);
            }
            foreach (var t in Root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = parent.gameObject.layer;

            var info = Hud.PlayerInfo(hud);
            if (info != null)
                foreach (Transform t in info)
                    if (t.gameObject.activeSelf && Array.IndexOf(Replaced, t.name) >= 0) { t.gameObject.SetActive(false); hidden.Add(t.gameObject); }
        }

        /// <summary>Holt die ersetzten Anzeigen zurück. Das Panel selbst räumt JarvisHud ab.</summary>
        internal void Restore()
        {
            foreach (var g in hidden) if (g != null) g.SetActive(true);
            hidden.Clear();
        }

        /// <param name="seconds">Restzeit für „HÖRT ZU 4“, kleiner 0 = keine Zahl.</param>
        internal void Tick(PlayerControllerB me, HudInput i, string jarvis, float seconds)
        {
            float now = Time.unscaledTime;
            if (now < next) return;
            next = now + Step;
            i.Now = now; i.Dt = Mathf.Min(0.1f, now - last); last = now;

            i.Health = me.health / (float)Skills.ThickSkin.Max(me);
            i.HealthAlpha = Hud.HealthAlpha;
            i.Stamina = me.sprintMeter;
            var item = me.currentlyHeldObjectServer;
            if (item == null || !item.itemProperties.requiresBattery) item = me.helmetLight != null && me.helmetLight.enabled ? me.pocketedFlashlight : null;
            bool hasBattery = item != null && item.itemProperties.requiresBattery && item.insertedBattery != null;
            int w = Hud.Weight(me, out var unit);
            i.Battery = batteryA = Mathf.MoveTowards(batteryA, hasBattery ? 1f : 0f, i.Dt / 0.15f);
            i.Weight = weightA = Mathf.MoveTowards(weightA, w > 0 ? 1f : 0f, i.Dt / 0.15f);
            // beim Ausblenden bleibt der letzte Wert stehen
            if (hasBattery) Put(battery, Mathf.CeilToInt(item.insertedBattery.charge * 100f) + "%");
            if (w > 0) Put(weight, lens != null ? w + unit : w + " " + unit);

            paint.Pen.Clear();
            string num = i.State == HudState.Listen && seconds >= 0f ? " " + Mathf.CeilToInt(seconds) : "";
            if (lens != null)
            {
                lens.Draw(paint.Pen, i);
                LensFace.Corners(paint.Pen, i);
                weight.fontSize = weight.text.Length > 4 ? 9f : 10.5f;
                Put(state, i.State == HudState.Still ? jarvis : JarvisHud.StateText(i.State) + num);
                labelA = Mathf.MoveTowards(labelA, !i.Jarvis ? 0f : i.State == HudState.Still ? 0.75f : 1f, i.Dt * 5f);
                Fade(state, labelA);
                Plate(state, LensFace.Cx - state.preferredWidth / 2f, LensFace.Cy + LensFace.R + 26f, Mathf.Min(1f, labelA * 1.35f));
                if (batteryA > 0f) paint.Pen.Under.Disc(LensFace.Cx - LensFace.CornerX, LensFace.Cy - LensFace.CornerY, 14f, new Color(0f, 0f, 0f, HudPen.Back * batteryA));
                if (weightA > 0f) paint.Pen.Under.Disc(LensFace.Cx + LensFace.CornerX, LensFace.Cy - LensFace.CornerY, 14f, new Color(0f, 0f, 0f, HudPen.Back * weightA));
            }
            else
            {
                visor.Draw(paint.Pen, i);
                Put(name, jarvis);
                if (i.State != HudState.Still) Put(state, i.State == HudState.Listen ? L.J("HÖRT", "LISTENING") + num : JarvisHud.StateText(i.State));
                name.color = new Color(visor.Tone.r, visor.Tone.g, visor.Tone.b, 0.6f); state.color = visor.Tone;
                Fade(name, visor.LabelAlpha); Fade(state, visor.LabelAlpha);
                battery.rectTransform.anchoredPosition = new Vector2(31f, -visor.RowY);
                weight.rectTransform.anchoredPosition = new Vector2(31f + (batteryA > 0f ? (battery.preferredWidth + 12f) * batteryA : 0f), -visor.RowY);
            }
            if (visor != null)
            {
                Plate(name, 31f, 36f, visor.LabelAlpha); Plate(state, 31f, 50f, visor.LabelAlpha);
                Plate(battery, 31f, visor.RowY, batteryA); Plate(weight, weight.rectTransform.anchoredPosition.x, visor.RowY, weightA);
            }
            Fade(battery, batteryA); Fade(weight, weightA);
            paint.SetVerticesDirty();
        }

        private void Plate(TMP_Text t, float x, float baseline, float alpha)
        {
            if (alpha > 0.01f && t.text.Length > 0) paint.Pen.Plate(x - 1f, baseline - t.fontSize * 0.72f, t.preferredWidth + 2f, t.fontSize * 0.78f, alpha);
        }

        private static void Put(TMP_Text t, string s) { if (t.text != s) t.text = s; }
        private static void Fade(TMP_Text t, float a) => t.GetComponent<CanvasGroup>().alpha = a;   // Gruppe statt Schriftfarbe: gilt auch für Umlaute aus der Ersatzschrift

        /// <summary>Schrift ohne eigenen Platzbedarf: x/y ist die Grundlinie (bzw. bei Midline die Mitte) in Pixeln der Vorlage.</summary>
        private TextMeshProUGUI Label(TMP_FontAsset font, float x, float y, float size, TextAlignmentOptions align, Color c)
        {
            var r = Child("T", Root);
            r.anchorMin = r.anchorMax = new Vector2(0, 1);
            r.pivot = new Vector2(align == TextAlignmentOptions.BaselineLeft ? 0f : 0.5f, 0.5f);
            r.sizeDelta = new Vector2(200f, 20f); r.anchoredPosition = new Vector2(x, -y);
            var t = r.gameObject.AddComponent<TextMeshProUGUI>();
            t.font = font; t.fontSize = size; t.alignment = align; t.color = c; t.text = "";
            t.fontStyle = FontStyles.Bold;   // die Spielschrift ist in dieser Größe sonst zu dünn
            t.enableWordWrapping = false; t.raycastTarget = false;
            r.gameObject.AddComponent<CanvasGroup>().alpha = 0f;
            return t;
        }

        private static RectTransform Child(string name, Transform parent)
        {
            var r = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
            r.anchoredPosition = Vector2.zero;
            return r;
        }
    }
}
