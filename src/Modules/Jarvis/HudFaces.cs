// Modelle 2 und 3 der Jarvis-Anzeige: „Linse + Maske“ und „Visierrand“ (freigegebene Vorlage: entwuerfe/jarvis-hud-modelle, Artefakt v9).
// Beide zeigen Leben (rot), Ausdauer und Jarvis (orange), dazu Akku (gelb) und Gewicht, wenn es etwas zu zeigen gibt.
// Hier steht nur, was wohin gezeichnet wird, in Pixeln der Vorlage. Werte und Texte liefert JarvisHud.

using System;
using UnityEngine;

namespace LethalFlow.Modules.Jarvis
{
    internal enum HudState { Still, Listen, Speak, Wait }

    /// <summary>Alles, was ein Modell für ein Bild wissen muss.</summary>
    internal struct HudInput
    {
        internal HudState State;
        internal float T, Now, Dt;         // Zeit im Zustand, laufende Zeit, Zeit seit dem letzten Bild
        internal float Left;               // Rest der Wartezeit 0 bis 1, kleiner 0 = läuft noch nicht
        internal float Mic, Voice;         // Pegel 0 bis 1
        internal float Health, Stamina;    // Anteil vom Maximum
        internal float HealthAlpha;        // „Leben nur bei Schaden“
        internal float Battery, Weight;    // Sichtbarkeit von Akku und Gewicht 0 bis 1
        internal bool Jarvis;              // Funk-Grundmodul vorhanden
        internal bool Map;                 // Karte liegt im Modell
    }

    internal static class HudColors
    {
        internal static readonly Color Orange = new Color(1f, 0.353f, 0.12f), Red = new Color(0.878f, 0.125f, 0.106f), Yellow = new Color(1f, 0.824f, 0.227f);
        internal static readonly Color Bright = new Color(1f, 0.55f, 0.34f);   // helleres Orange für kleine Schrift
        internal static Color O(float a) => new Color(Orange.r, Orange.g, Orange.b, a);
        internal static Color R(float a) => new Color(Red.r, Red.g, Red.b, a);
        internal static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }
        internal static float To(float v, float target, float dt, float rate) => v + (target - v) * (1f - Mathf.Exp(-dt * rate));
    }

    // ---------- Modell 2: Linse + Maske ----------
    internal sealed class LensFace
    {
        internal const float R = 87f, Cx = 109f, Cy = 109f;   // R = Kartenrand
        private const int Seg = 12;
        private static readonly float[] Wear = { 1f, 1f, .82f, 1f, 1f, 1f, .9f, 1f, 1f, .75f, 1f, 1f };

        private readonly System.Random rnd = new System.Random();
        private readonly float[] seg = new float[Seg];
        private float ap = .12f, core = .35f, hous = .1f, rot, flick = 1f, dim, lvl, faceA;
        private HudState face = HudState.Speak;

        internal void Draw(HudPen p, in HudInput i)
        {
            if (!i.Map) p.Disc(Cx, Cy, R + 2f, new Color(.031f, .012f, .004f, .35f));
            HalfRing(p, i.Health, true, i.HealthAlpha);
            HalfRing(p, i.Stamina, false, 1f);
            // Jarvis aktiv: Fläche im Kreis um 50 % abdunkeln
            dim += ((i.State != HudState.Still ? .5f : 0f) - dim) * Mathf.Min(1f, i.Dt * 6f);
            if (dim > .01f) p.Disc(Cx, Cy, R, new Color(0f, 0f, 0f, dim));
            if (!i.Jarvis) return;
            Step(i);
            Lens(p, i);
            bool wants = i.State == HudState.Speak || i.State == HudState.Wait;
            if (wants) { if (face != i.State) { face = i.State; faceA = 0f; } }
            faceA = Mathf.MoveTowards(faceA, wants ? 1f : 0f, i.Dt * 5f);
            if (faceA > 0.01f) Face(p, i);
        }

        /// <summary>Ein Ring, waagerecht geteilt: oben Leben (rot), unten Ausdauer (orange), beide füllen sich von links.</summary>
        private static void HalfRing(HudPen p, float frac, bool top, float alpha)
        {
            const float gap = .07f, span = Mathf.PI - 2f * gap;
            float a0 = top ? Mathf.PI + gap : Mathf.PI - gap, dir = top ? span : -span;
            p.Arc(Cx, Cy, R + 5f, 4f, a0, a0 + dir, top ? HudColors.R(.16f * alpha) : HudColors.O(.14f * alpha));
            p.Arc(Cx, Cy, R + 5f, 4f, a0, a0 + dir * Mathf.Clamp01(frac), top ? HudColors.R(alpha) : HudColors.O(alpha), 7f);
        }

        private readonly float[] want = new float[Seg];
        private void Step(in HudInput i)
        {
            float apT, coreT, housT, spin = 0f, ms = i.Now * 1000f;
            float floor = Mathf.Max(0f, .04f + .03f * Mathf.Sin(ms / 170f) * Mathf.Sin(ms / 53f)), mic = Mathf.Min(1f, i.Mic + floor);
            Array.Clear(want, 0, Seg); flick = 1f;
            switch (i.State)
            {
                case HudState.Listen:
                    apT = .55f + .38f * mic; coreT = .55f + .45f * mic; housT = .5f;
                    float rem = (i.Left < 0f ? 1f : i.Left) * Seg;
                    for (int k = 0; k < Seg; k++) { float v = Mathf.Clamp01(rem - k); want[k] = v > 0f ? .2f + .75f * v : .07f; }
                    if (rem < 2.5f) flick = .85f + .15f * Mathf.Sin(ms / 45f);
                    break;
                case HudState.Speak:
                    lvl += (i.Voice - lvl) * (i.Voice > lvl ? .45f : .18f);
                    apT = .35f + .2f * lvl; coreT = .45f + .55f * lvl; housT = .5f; spin = 28f;
                    for (int k = 0; k < Seg; k++) { float d = Mathf.Max(0f, Mathf.Cos(k / (float)Seg * 2f * Mathf.PI)); want[k] = .12f + .55f * d * d + .2f * lvl; }
                    break;
                case HudState.Wait:
                    apT = .45f + .3f * mic; coreT = .5f + .4f * mic; housT = .5f;
                    bool first = Mathf.FloorToInt(i.T / .6f) % 2 == 0; float edge = i.T % .6f < .08f ? .7f : 1f;
                    for (int k = 0; k < Seg; k++) want[k] = first == k < Seg / 2 ? .9f * edge : .1f;
                    break;
                default:
                    apT = .1f; coreT = .28f + .06f * Mathf.Sin(ms / 1400f); housT = .1f; lvl = 0f;
                    break;
            }
            ap = HudColors.To(ap, apT, i.Dt, 14f); core = HudColors.To(core, coreT, i.Dt, 18f); hous = HudColors.To(hous, housT, i.Dt, 4f);
            if (spin > 0f) rot = (rot + spin * i.Dt) % 360f; else rot = HudColors.To(rot, rot > 180f ? 360f : 0f, i.Dt, 3f);
            for (int k = 0; k < Seg; k++) seg[k] = i.State == HudState.Wait ? want[k] * Wear[k] : HudColors.To(seg[k], want[k] * Wear[k], i.Dt, 12f);
        }

        private void Lens(HudPen p, in HudInput i)
        {
            if (i.State != HudState.Still)
                for (int k = 0; k < Seg; k++)
                {
                    float o = seg[k] * flick; if (o < .01f) continue;
                    p.Arc(Cx, Cy, R - 2.75f, 3.5f, (rot + k * 30f + 4f - 90f) * Mathf.Deg2Rad, (rot + (k + 1) * 30f - 4f - 90f) * Mathf.Deg2Rad, HudColors.O(Mathf.Min(1f, o)), 5f);
                }
            if (i.State == HudState.Listen)   // Blende
            {
                float r = R * (.12f + .36f * ap);
                p.Radial(Cx, Cy, r, 6, (0f, new Color(1f, .588f, .392f, .30f * flick)), (.5f, HudColors.O(.22f * flick)), (1f, new Color(.478f, .165f, .047f, .10f * flick)));
                p.PolyLine(Cx, Cy, r, 6, 1.4f, HudColors.O((.45f + .45f * core) * flick), 6f);
                var lam = HudColors.O(.5f * .35f * hous);
                for (int k = 0; k < 6; k++)
                {
                    float a = -Mathf.PI / 2f + k * Mathf.PI / 3f; var u = new Vector2(Mathf.Cos(a), Mathf.Sin(a)); var c = new Vector2(Cx, Cy);
                    p.Line(c + u * r * .35f, c + u * r, 1f, lam, lam);
                }
            }
            if (i.State == HudState.Still && !i.Map)   // Punkt als Platzhalter
                p.Radial(Cx, Cy, 10f, 24, (0f, new Color(1f, .851f, .769f, .95f * core)), (.3f, HudColors.O(.7f * core)), (1f, HudColors.O(0f)));
        }

        // Pixel-Gesicht 12x10: nur Augen, Brauen und Mund, keine Maskenplatte
        private const int FW = 12, FH = 10;
        private static readonly string[] Mask = { "...######...", ".##########.", "############", "############", "############", ".##########.", ".##########.", "..########..", "...######...", "....####...." };
        private readonly float[,] g = new float[FH, FW];
        private int mouth, glRow = -1, glDx; private bool wide; private float mouthUntil, glUntil;

        private void Set(int x, int y, float v) { if (x >= 0 && x < FW && y >= 0 && y < FH) g[y, x] = v; }
        private void Shift(int y, int dx)
        {
            if (dx > 0) { for (int x = FW - 1; x > 0; x--) g[y, x] = g[y, x - 1]; g[y, 0] = 0f; }
            else { for (int x = 0; x < FW - 1; x++) g[y, x] = g[y, x + 1]; g[y, FW - 1] = 0f; }
        }
        private static float Level(float v) => v < .05f ? 0f : v < .21f ? .1f : v < .46f ? .32f : v < .8f ? .6f : 1f;

        private void Face(HudPen p, in HudInput i)
        {
            Array.Clear(g, 0, g.Length);
            if (face == HudState.Speak)
            {
                foreach (int x in Eyes) Set(x, 3, .32f);
                Set(3, 4, .75f); Set(8, 4, .75f);
                if (i.Now >= mouthUntil)   // Mund folgt der Stimme, jede Stellung bleibt kurz stehen
                {
                    int m = i.State != HudState.Speak || i.Voice < .1f ? 0 : i.Voice < .45f ? 1 : 2;
                    if (m != mouth) { if (mouth == 0) wide = rnd.NextDouble() < .5; mouth = m; mouthUntil = i.Now + .08f; }
                }
                int x0 = wide ? 3 : 4, x1 = wide ? 8 : 7;
                if (mouth == 0) for (int x = 4; x <= 7; x++) Set(x, 7, .55f);
                else if (mouth == 1) { for (int x = x0; x <= x1; x++) Set(x, 7, .9f); Set(x0, 8, .7f); Set(x1, 8, .7f); }
                else { for (int x = x0; x <= x1; x++) Set(x, 7, 1f); for (int x = 4; x <= 7; x++) Set(x, 9, .9f); Set(x0, 8, .8f); Set(x1, 8, .8f); }
                if (i.Now > glUntil && rnd.NextDouble() < .72 * i.Dt) { glRow = rnd.Next(FH); glDx = rnd.NextDouble() < .5 ? -1 : 1; glUntil = i.Now + .05f + .06f * (float)rnd.NextDouble(); }
            }
            else
            {
                Set(4, 3, 1f); Set(9, 3, 1f);
                Set(2, 2, .35f); Set(3, 2, .35f); Set(4, 2, .35f); Set(7, 2, .7f); Set(8, 1, .8f); Set(9, 1, .8f);
                Set(4, 7, .45f); Set(5, 7, .45f); Set(6, 7, .45f); Set(7, 8, .45f);
                if (i.State == HudState.Wait && (i.T > .05f && i.T < .15f || i.T > .3f && i.T < .4f))   // zwei kurze Aufblitzer
                    for (int y = 0; y < FH; y++) for (int x = 0; x < FW; x++) if (Mask[y][x] == '#' && g[y, x] < .4f && !(y == 6 && (x == 5 || x == 6)) && !((y == 3 || y == 4) && Array.IndexOf(Eyes, x) >= 0)) g[y, x] = .4f;
                for (int y = 0; y <= 4; y++) Shift(y, 1);   // Kopf schief
            }
            if (i.Now < glUntil && glRow >= 0) Shift(glRow, glDx);
            const float cell = 9f, gap = 1.08f;
            float px = Cx - FW * cell / 2f, py = Cy - FH * cell / 2f;
            for (int y = 0; y < FH; y++)
                for (int x = 0; x < FW; x++)
                {
                    float v = Level(g[y, x]); if (v < .3f) continue;
                    p.Rect(px + x * cell, py + y * cell, cell - gap, cell - gap, HudColors.O(v * faceA), v > .5f ? cell * .7f : cell * .3f);
                }
        }
        private static readonly int[] Eyes = { 2, 3, 4, 7, 8, 9 };

        // ---------- Akku und Gewicht: kleine Kreise in den oberen Ecken ----------
        internal const float CornerX = 81f, CornerY = 81f;
        internal static void Corners(HudPen p, in HudInput i)
        {
            if (i.Battery > .01f) p.Arc(Cx - CornerX, Cy - CornerY, 14f, 1.6f, 0f, 2f * Mathf.PI, new Color(HudColors.Yellow.r, HudColors.Yellow.g, HudColors.Yellow.b, i.Battery), 5f);
            if (i.Weight > .01f) p.Arc(Cx + CornerX, Cy - CornerY, 14f, 1.6f, 0f, 2f * Mathf.PI, HudColors.O(i.Weight), 5f);
        }
    }

    // ---------- Modell 3: Visierrand ----------
    internal sealed class VisorFace
    {
        private const float C0 = 10f, Ix = 19f, Iy = 19f;
        private HudState last = HudState.Listen;
        private float env, leave, slide, lenHold = 1f;

        internal float LabelAlpha { get; private set; }   // „JARVIS“ und Zustand
        internal HudState Shown => last;                  // Zustand, der noch zu sehen ist (auch beim Ausblenden)
        internal Color Tone { get; private set; } = HudColors.Orange;
        internal float RowY => 36f + HudColors.Smooth(slide) * 31f;   // Zeile mit Akku und Gewicht

        internal void Draw(HudPen p, in HudInput i)
        {
            // Leben (rot) oben, Ausdauer (orange) links, Dreieck in der Ecke
            p.FadeLine(C0, C0, 330f * Mathf.Clamp01(i.Health) + 30f, 3f, false, HudColors.R(i.HealthAlpha), 9f, false);
            p.FadeLine(C0, C0, 240f * Mathf.Clamp01(i.Stamina) + 24f, 3f, true, HudColors.O(1f), 9f, false);
            Color o = HudColors.O(1f), h = HudColors.O(.3f), z = HudColors.O(0f);
            Vector2 a = new Vector2(C0, C0), b = new Vector2(C0 + 13f, C0), c = new Vector2(C0, C0 + 13f), oa = new Vector2(C0 - 5f, C0 - 5f), ob = new Vector2(C0 + 25f, C0 - 5f), oc = new Vector2(C0 - 5f, C0 + 25f);
            p.Tri(a, b, c, o, o, o);
            p.Tri(b, ob, oc, h, z, z); p.Tri(b, oc, c, h, z, h); p.Tri(a, oa, ob, h, z, z); p.Tri(a, ob, b, h, z, h); p.Tri(a, oa, oc, h, z, z); p.Tri(a, oc, c, h, z, h);

            bool active = i.Jarvis && i.State != HudState.Still;
            if (active) last = i.State;
            leave = Mathf.MoveTowards(leave, active ? 1f : 0f, i.Dt / .22f);
            slide += ((active ? 1f : 0f) - slide) * Mathf.Min(1f, i.Dt * 7f);
            LabelAlpha = 0f; Tone = HudColors.Orange;
            if (!i.Jarvis) return;

            float t = active ? i.T : 99f, glow = 0f, bar = 0f, len = 0f, thick = 2f, cor = .12f;
            if (leave > 0f)
                switch (last)
                {
                    case HudState.Listen:
                        env += ((active ? i.Mic : 0f) + .04f - env) * Mathf.Min(1f, i.Dt * 18f);
                        float fi = HudColors.Smooth(t / .25f) * leave;
                        if (active) lenHold = i.Left < 0f ? 1f : i.Left;
                        len = lenHold; bar = (.55f + env * .45f) * fi; glow = (.18f + env * .4f) * fi; thick = 2f + env * 1.4f; cor = Mathf.Max(.12f, .75f * fi); LabelAlpha = .85f * fi;
                        break;
                    case HudState.Speak:
                        env += ((active ? i.Voice : 0f) - env) * Mathf.Min(1f, i.Dt * 22f);
                        float f = HudColors.Smooth(t / .2f) * leave;
                        Tone = new Color(1f, (96f + 44f * env) / 255f, (38f + 32f * env) / 255f);
                        len = .6f + env * .4f; bar = (.7f + env * .3f) * f; glow = (.45f + env * .55f) * f; thick = 2f + env * 1.8f; cor = Mathf.Max(.12f, .95f * f); LabelAlpha = .9f * f;
                        break;
                    default:
                        float P(float c1) { float d = (t - c1) / .07f; return Mathf.Exp(-d * d); }
                        float pulse = Mathf.Max(P(.15f), P(.5f)), hold = HudColors.Smooth((t - .6f) / .3f), v = Mathf.Max(pulse, hold * .55f) * leave;
                        len = 1f; bar = v * .95f; glow = v * .5f; cor = Mathf.Max(.12f, v); LabelAlpha = Mathf.Max(pulse, hold) * .9f * leave;
                        break;
                }
            Color T(float al) => new Color(Tone.r, Tone.g, Tone.b, al);
            if (glow > .01f) p.Radial(Ix, Iy, 150f, 40, (0f, T(.55f * glow)), (.3f, T(.18f * glow)), (.62f, T(0f)));
            p.FadeLine(Ix, Iy, 190f * len, thick, false, T(bar), 8f, last == HudState.Wait);
            p.FadeLine(Ix, Iy, 130f * len, thick, true, T(bar), 8f, last == HudState.Wait);
            // feste Innenecke, im Stillzustand fast unsichtbar
            p.Line(new Vector2(Ix, Iy + 1f), new Vector2(Ix + 16f, Iy + 1f), 2f, T(cor), T(cor));
            p.Line(new Vector2(Ix + 1f, Iy + 2f), new Vector2(Ix + 1f, Iy + 16f), 2f, T(cor), T(cor));
        }
    }
}
