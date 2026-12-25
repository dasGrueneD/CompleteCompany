// Zeichenstift für die Jarvis-Anzeige: Linien, Bögen, Flächen und Leuchten als farbige Dreiecke, ohne Texturen und ohne Shader.
// Koordinaten wie in der Vorlage (entwuerfe/jarvis-hud-modelle): x nach rechts, y nach unten, Winkel im Uhrzeigersinn.
// Kennt absichtlich kein Unity-UI, damit sich die Modelle auch außerhalb des Spiels rechnen und als Bild prüfen lassen.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace LethalFlow.Modules.Jarvis
{
    internal sealed class HudPen
    {
        internal readonly List<Vector2> V = new List<Vector2>(4096);
        internal readonly List<Color> C = new List<Color>(4096);
        internal readonly List<int> I = new List<int>(12288);

        private const float Soft = 0.45f;   // weiche Kante (halbe Breite) gegen Treppchen
        private const float Halo = 0.38f;   // Stärke des Leuchtens direkt an der Kante

        /// <summary>Dunkler Schatten unter Strichen und Schrift, damit sie auch vor Schnee lesbar bleiben. Wird vor allem anderen gezeichnet.</summary>
        internal readonly HudPen Under;
        internal float Shade = 0.5f;

        internal const float Back = 0.65f;   // Deckkraft der Flächen hinter Schrift

        internal HudPen(bool shadow = true) { if (shadow) Under = new HudPen(false); }

        internal void Clear() { V.Clear(); C.Clear(); I.Clear(); Under?.Clear(); }

        private static float Shadow(float glow) => glow > 0f ? Mathf.Max(2f, glow * 0.7f) : -1.3f;
        private Color Dark(Color c) => new Color(0f, 0f, 0f, c.a * Shade);

        /// <summary>Weiche dunkle Fläche hinter einer Beschriftung.</summary>
        internal void Plate(float x, float y, float w, float h, float alpha) { if (Under != null && w > 0f) Under.Rect(x, y, w, h, new Color(0f, 0f, 0f, Back * alpha), 6f); }

        private static Color A(Color c, float a) { c.a *= a; return c; }

        private int Vert(Vector2 p, Color c) { V.Add(p); C.Add(c); return V.Count - 1; }

        internal void Tri(Vector2 a, Vector2 b, Vector2 c, Color ca, Color cb, Color cc)
        {
            int i = Vert(a, ca); Vert(b, cb); Vert(c, cc);
            I.Add(i); I.Add(i + 1); I.Add(i + 2);
        }

        private void Join(int a, int b)   // zwei Punktpaare (a, a+1) und (b, b+1) zu einem Viereck
        {
            I.Add(a); I.Add(a + 1); I.Add(b + 1); I.Add(a); I.Add(b + 1); I.Add(b);
        }

        // Querschnitt eines Strichs: Abstand von der Mitte und Deckkraft (Leuchten, weiche Kante, Kern)
        private readonly float[] off = new float[8], alp = new float[8];
        private int Profile(float half, float glow)
        {
            float s = Mathf.Min(Soft, half);
            if (glow < 0f)   // schlichter Schatten der Sonar-Linien: halb so viele Punkte wie mit Leuchten
            {
                off[0] = -half + glow; off[1] = -half; off[2] = half; off[3] = half - glow;
                alp[0] = alp[3] = 0f; alp[1] = alp[2] = 0.8f;
                return 4;
            }
            if (glow <= 0f)
            {
                off[0] = -half - s; off[1] = -half + s; off[2] = half - s; off[3] = half + s;
                alp[0] = alp[3] = 0f; alp[1] = alp[2] = 1f;
                return 4;
            }
            off[0] = -half - glow; off[1] = -half - glow * 0.45f; off[2] = -half - s; off[3] = -half + s;
            off[4] = half - s; off[5] = half + s; off[6] = half + glow * 0.45f; off[7] = half + glow;
            alp[0] = alp[7] = 0f; alp[1] = alp[6] = Halo * 0.3f; alp[2] = alp[5] = Halo; alp[3] = alp[4] = 1f;
            return 8;
        }

        /// <summary>Kreisbogen (Winkel im Bogenmaß, 0 = rechts, im Uhrzeigersinn).</summary>
        internal void Arc(float cx, float cy, float r, float width, float a0, float a1, Color c, float glow = 0f)
        {
            if (c.a < 0.005f || Mathf.Abs(a1 - a0) < 0.001f) return;
            Under?.Arc(cx, cy, r, width + 1f, a0, a1, Dark(c), Shadow(glow));
            int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Abs(a1 - a0) * r / 5f)), n = Profile(width / 2f, glow);
            for (int k = 0; k + 1 < n; k++)
            {
                Color c0 = A(c, alp[k]), c1 = A(c, alp[k + 1]);
                int prev = -1;
                for (int i = 0; i <= steps; i++)
                {
                    float a = Mathf.Lerp(a0, a1, i / (float)steps), x = Mathf.Cos(a), y = Mathf.Sin(a), ra = r + off[k], rb = r + off[k + 1];
                    int now = Vert(new Vector2(cx + x * ra, cy + y * ra), c0); Vert(new Vector2(cx + x * rb, cy + y * rb), c1);
                    if (prev >= 0) Join(prev, now);
                    prev = now;
                }
            }
        }

        /// <summary>Umriss eines regelmäßigen Vielecks, erste Ecke oben.</summary>
        internal void PolyLine(float cx, float cy, float r, int corners, float width, Color c, float glow)
        {
            int n = Profile(width / 2f, glow);
            float m = 1f / Mathf.Cos(Mathf.PI / corners);
            for (int k = 0; k + 1 < n; k++)
            {
                Color c0 = A(c, alp[k]), c1 = A(c, alp[k + 1]);
                int prev = -1;
                for (int i = 0; i <= corners; i++)
                {
                    float a = -Mathf.PI / 2f + i * 2f * Mathf.PI / corners, x = Mathf.Cos(a), y = Mathf.Sin(a), ra = r + off[k] * m, rb = r + off[k + 1] * m;
                    int now = Vert(new Vector2(cx + x * ra, cy + y * ra), c0); Vert(new Vector2(cx + x * rb, cy + y * rb), c1);
                    if (prev >= 0) Join(prev, now);
                    prev = now;
                }
            }
        }

        /// <summary>Gerader Strich von p nach q mit eigener Farbe an beiden Enden.</summary>
        internal void Line(Vector2 p, Vector2 q, float width, Color cp, Color cq, float glow = 0f)
        {
            var d = q - p; float len = Mathf.Sqrt(d.x * d.x + d.y * d.y);
            if (len < 0.01f || cp.a < 0.005f && cq.a < 0.005f) return;
            Under?.Line(p, q, width + 1f, Dark(cp), Dark(cq), Shadow(glow));
            var nrm = new Vector2(-d.y / len, d.x / len);
            int n = Profile(width / 2f, glow), prev = -1;
            for (int k = 0; k < n; k++)
            {
                int now = Vert(p + nrm * off[k], A(cp, alp[k])); Vert(q + nrm * off[k], A(cq, alp[k]));
                if (prev >= 0) Join(prev, now);
                prev = now;
            }
        }

        /// <summary>Scheibe mit Farbverlauf von innen nach außen. stops: Anteil am Radius (0 bis 1, aufsteigend, beginnt bei 0) und Farbe.</summary>
        internal void Radial(float cx, float cy, float r, int corners, params (float at, Color c)[] stops)
        {
            var mid = new Vector2(cx, cy);
            for (int s = 1; s < stops.Length; s++)
            {
                float ra = r * stops[s - 1].at, rb = r * stops[s].at;
                int prev = -1;
                for (int i = 0; i <= corners; i++)
                {
                    float a = -Mathf.PI / 2f + i * 2f * Mathf.PI / corners; var u = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    int now = Vert(mid + u * ra, stops[s - 1].c); Vert(mid + u * rb, stops[s].c);
                    if (prev >= 0) Join(prev, now);
                    prev = now;
                }
            }
        }

        /// <summary>Gleichmäßig gefüllte Scheibe mit weicher Kante.</summary>
        internal void Disc(float cx, float cy, float r, Color c)
        {
            if (c.a < 0.005f) return;
            float e = 0.5f / r;
            Radial(cx, cy, r, 64, (0f, c), (1f - e, c), (1f + e, A(c, 0f)));
        }

        /// <summary>Gefülltes Rechteck mit Leuchten.</summary>
        internal void Rect(float x, float y, float w, float h, Color c, float glow = 0f)
        {
            if (c.a < 0.005f) return;
            Vector2 a = new Vector2(x, y), b = new Vector2(x + w, y), d = new Vector2(x + w, y + h), e = new Vector2(x, y + h);
            Tri(a, b, d, c, c, c); Tri(a, d, e, c, c, c);
            if (glow <= 0f) return;
            Frame(x, y, w, h, 0f, glow * 0.45f, A(c, Halo), A(c, Halo * 0.3f));
            Frame(x, y, w, h, glow * 0.45f, glow, A(c, Halo * 0.3f), A(c, 0f));
        }

        private void Frame(float x, float y, float w, float h, float i, float o, Color ci, Color co)
        {
            int prev = -1;
            for (int k = 0; k <= 4; k++)
            {
                bool r = k % 4 == 1 || k % 4 == 2, d = k % 4 >= 2;
                int now = Vert(new Vector2(r ? x + w + i : x - i, d ? y + h + i : y - i), ci); Vert(new Vector2(r ? x + w + o : x - o, d ? y + h + o : y - o), co);
                if (prev >= 0) Join(prev, now);
                prev = now;
            }
        }

        /// <summary>Linie, die am Ende ausläuft: volle Deckkraft bis 55 % der Länge, dann Verlauf auf 0. x/y = linke obere Ecke wie in der Vorlage.</summary>
        internal void FadeLine(float x, float y, float len, float thick, bool down, Color c, float glow, bool dashed)
        {
            if (len < 1f || c.a < 0.01f) return;
            Vector2 o = down ? new Vector2(x + thick / 2f, y) : new Vector2(x, y + thick / 2f), u = down ? new Vector2(0, 1) : new Vector2(1, 0);
            float Al(float p) => p <= 0.55f * len ? 1f : Mathf.Clamp01((len - p) / (0.45f * len));
            if (!dashed)
            {
                float k = 0.55f * len;
                Line(o, o + u * k, thick, c, c, glow); Line(o + u * k, o + u * len, thick, c, A(c, 0f), glow);
                return;
            }
            for (float p = 0; p < len; p += 16f)   // 11 an, 5 aus
            {
                float q = Mathf.Min(p + 11f, len);
                Line(o + u * p, o + u * q, thick, A(c, Al(p)), A(c, Al(q)), glow);
            }
        }
    }
}
