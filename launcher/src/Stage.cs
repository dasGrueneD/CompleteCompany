// Bilderbereich (16:9) mit den Knöpfen darüber: Bilder laufen alle 10 Sekunden von rechts nach links weiter,
// links/rechts große Klickflächen mit Pfeilen, Seitenpunkte oben mittig. Unten: Aktualisieren links, Versionen rechts,
// SPIELEN/STOPPEN mittig zwischen beiden. Fährt die Maus über SPIELEN, schleicht ein Monster-Schatten durch den Knopf.
// CPU-schonend: Bilder werden einmal auf Fenstergröße vorskaliert (Abdunklung schon eingebacken),
// gezeichnet wird nur während einer Bewegung und nur der Bereich, der sich ändert. Beim Verschieben des Fensters ruht alles.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LethalFlowLauncher
{
    internal sealed class Stage : Control
    {
        public enum PlayState { Disabled, Play, Starting, Running }

        public event EventHandler PlayClicked, VersionClicked, RefreshClicked;

        private readonly List<Bitmap> slides = new List<Bitmap>();
        private readonly List<string> slideFiles = new List<string>();
        private int index, next = -1, dir = 1;
        private double anim;                       // 0..1 während eines Wechsels
        private readonly Stopwatch animClock = new Stopwatch();
        private readonly Timer frame = new Timer { Interval = 10 };
        private readonly Timer auto = new Timer { Interval = 10000 };
        private const double SlideMs = 1100;
        private double spin;                       // Drehwinkel der Aktualisieren-Pfeile
        private bool spinning, paused, fastTimer;
        private string hot;                        // "left", "right", "play", "version", "refresh"
        private PlayState play = PlayState.Disabled;
        private string versionText = "", playText = "SPIELEN", stopText = "STOPPEN";
        private bool versionEnabled = true, refreshEnabled = true, refreshBusy;
        private const int ZoneW = 76, Strip = 96, Edge = 24, Radius = 10;

        // Monster im SPIELEN-Knopf
        private readonly Stopwatch monsterClock = new Stopwatch();
        private int monster = -1;
        private static readonly Random rnd = new Random();

        // Schriften einmal anlegen statt bei jedem Bild
        private readonly Font fontPlay = Theme.Mono(16f, FontStyle.Bold);
        private readonly Font fontVersion = Theme.Ui(9.5f);
        private readonly Font fontPlaceholder = Theme.Mono(44f, FontStyle.Bold);

        [DllImport("winmm.dll")] private static extern uint timeBeginPeriod(uint ms);
        [DllImport("winmm.dll")] private static extern uint timeEndPeriod(uint ms);

        public Stage()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Black;
            frame.Tick += (s, e) => Tick();
            auto.Tick += (s, e) => Go(1, false);
        }

        // ---------- Von außen ----------

        public PlayState Play { get => play; set { if (play == value) return; play = value; UpdateTimer(); Invalidate(); } }
        public string VersionText { get => versionText; set { versionText = value ?? ""; Invalidate(); } }
        public bool VersionEnabled { get => versionEnabled; set { versionEnabled = value; Invalidate(); } }
        public bool RefreshEnabled { get => refreshEnabled; set { refreshEnabled = value; Invalidate(); } }
        public bool RefreshBusy { get => refreshBusy; set { refreshBusy = value; UpdateTimer(); Invalidate(); } }
        public void SetTexts(string playT, string stopT) { playText = playT; stopText = stopT; Invalidate(); }

        /// <summary>Fenster wird verschoben: Bildwechsel und Animationen anhalten, damit das Fenster der Maus sofort folgt.</summary>
        public bool Paused
        {
            get => paused;
            set
            {
                if (paused == value) return;
                paused = value;
                if (paused)
                {
                    if (next >= 0) { index = next; next = -1; anim = 0; Invalidate(); }
                    auto.Stop();
                }
                else if (slides.Count > 1) { auto.Stop(); auto.Start(); }
                UpdateTimer();
            }
        }

        public Rectangle VersionRect
        {
            get
            {
                int w = TextRenderer.MeasureText(versionText, fontVersion).Width + 14 + 30;   // Text + Rand links + Pfeil rechts
                w = Math.Max(110, Math.Min(260, w));
                return new Rectangle(Width - Edge - w, Height - 30 - 44, w, 44);
            }
        }
        private Rectangle RefreshRect => new Rectangle(Edge, Height - 30 - 44, 44, 44);
        private Rectangle PlayRect
        {
            get
            {
                int left = RefreshRect.Right, right = VersionRect.Left;   // mittig zwischen den beiden Nachbarn
                return new Rectangle((left + right) / 2 - 120, Height - 30 - 54 + 5, 240, 54);
            }
        }
        private Rectangle LeftZone => new Rectangle(0, 0, ZoneW, Height - Strip);
        private Rectangle RightZone => new Rectangle(Width - ZoneW, 0, ZoneW, Height - Strip);

        /// <summary>Neue Bilder (Dateipfade). Gleiche Liste = nichts tun.</summary>
        public void SetSlides(IList<string> files)
        {
            if (files.Count == slideFiles.Count)
            {
                bool same = true;
                for (int i = 0; i < files.Count; i++) if (!string.Equals(files[i], slideFiles[i], StringComparison.OrdinalIgnoreCase)) same = false;
                if (same) return;
            }
            foreach (var b in slides) b.Dispose();
            slides.Clear();
            slideFiles.Clear();
            foreach (var f in files)
            {
                try
                {
                    using (var fs = new System.IO.FileStream(f, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.Read))
                    using (var img = Image.FromStream(fs)) slides.Add(Fit(img, Math.Max(16, Width), Math.Max(9, Height)));
                    slideFiles.Add(f);
                }
                catch (Exception ex) { Log.Warn("Bild nicht lesbar: " + f + " (" + ex.Message + ")"); }
            }
            index = 0; next = -1; anim = 0;
            auto.Enabled = slides.Count > 1 && !paused;
            Invalidate();
        }

        /// <summary>Auf Größe zuschneiden (Mitte, füllend), einmal skalieren und die Abdunklung gleich mit einbacken.</summary>
        private static Bitmap Fit(Image img, int w, int h)
        {
            var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                double s = Math.Max(w / (double)img.Width, h / (double)img.Height);
                int dw = (int)Math.Ceiling(img.Width * s), dh = (int)Math.Ceiling(img.Height * s);
                g.DrawImage(img, (w - dw) / 2, (h - dh) / 2, dw, dh);
                Shade(g, w, h);
            }
            return bmp;
        }

        /// <summary>Oben leicht und unten kräftig abdunkeln, damit Punkte und Knöpfe lesbar sind.</summary>
        private static void Shade(Graphics g, int w, int h)
        {
            var bottom = new Rectangle(0, h - 150, w, 150);
            using (var b = new LinearGradientBrush(bottom, Color.FromArgb(0, 0, 0, 0), Color.FromArgb(200, 0, 0, 0), LinearGradientMode.Vertical))
                g.FillRectangle(b, bottom.X, bottom.Y + 1, bottom.Width, bottom.Height);
            var top = new Rectangle(0, 0, w, 44);
            using (var b = new LinearGradientBrush(top, Color.FromArgb(90, 0, 0, 0), Color.FromArgb(0, 0, 0, 0), LinearGradientMode.Vertical))
                g.FillRectangle(b, top.X, top.Y, top.Width, top.Height - 1);
        }

        // ---------- Bewegung ----------

        private void Go(int d, bool manual)
        {
            if (slides.Count < 2 || paused) return;
            if (next >= 0) { index = next; next = -1; }   // laufenden Wechsel sofort beenden
            dir = d;
            next = (index + d + slides.Count) % slides.Count;
            animClock.Restart();
            anim = 0;
            if (manual) { auto.Stop(); auto.Start(); }
            UpdateTimer();
        }

        private bool MonsterActive => hot == "play" && play == PlayState.Play;

        private void UpdateTimer()
        {
            bool on = !paused && (next >= 0 || spinning || refreshBusy || MonsterActive);
            frame.Enabled = on;
            // Feinere Windows-Zeitscheibe nur solange etwas läuft: gleichmäßige Bildabstände statt 16/31-ms-Gestotter.
            if (on != fastTimer)
            {
                fastTimer = on;
                try { if (on) timeBeginPeriod(1); else timeEndPeriod(1); } catch { /* nicht unter Windows */ }
            }
        }

        private void Tick()
        {
            bool full = false;
            if (next >= 0)
            {
                anim = Math.Min(1, animClock.Elapsed.TotalMilliseconds / SlideMs);
                if (anim >= 1) { index = next; next = -1; anim = 0; }
                full = true;
            }
            if (spinning || refreshBusy) { spin = (spin + 4) % 360; if (!full) Invalidate(Grow(RefreshRect)); }
            if (MonsterActive && !full) Invalidate(Grow(PlayRect));
            if (full) Invalidate();
            UpdateTimer();
        }

        private static Rectangle Grow(Rectangle r) { r.Inflate(3, 3); return r; }

        // ---------- Maus ----------

        private string HitTest(Point p)
        {
            if (play != PlayState.Disabled && PlayRect.Contains(p)) return "play";
            if (versionEnabled && VersionRect.Contains(p)) return "version";
            if (refreshEnabled && RefreshRect.Contains(p)) return "refresh";
            if (slides.Count > 1 && LeftZone.Contains(p)) return "left";
            if (slides.Count > 1 && RightZone.Contains(p)) return "right";
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            string h = HitTest(e.Location);
            if (h != hot) SetHot(h);
        }

        private void SetHot(string h)
        {
            if (h == "play" && hot != "play")
            {
                int m;
                do m = rnd.Next(Monsters); while (m == monster);   // jedes Mal ein anderes
                monster = m;
                monsterClock.Restart();
            }
            hot = h;
            Cursor = h != null ? Cursors.Hand : Cursors.Default;
            spinning = h == "refresh";
            UpdateTimer();
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e) => SetHot(null);

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            switch (HitTest(e.Location))
            {
                case "left": Go(-1, true); break;
                case "right": Go(1, true); break;
                case "play": PlayClicked?.Invoke(this, EventArgs.Empty); break;
                case "version": VersionClicked?.Invoke(this, EventArgs.Empty); break;
                case "refresh": RefreshClicked?.Invoke(this, EventArgs.Empty); break;
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e) => OnMouseClick(e);   // schnelles Durchklicken

        // ---------- Zeichnen ----------

        protected override void OnPaint(PaintEventArgs e)
        {
            try { Paint(e.Graphics); }
            catch (Exception ex) { if (!paintFailed) { paintFailed = true; Log.Warn("Zeichnen: " + ex); } }
        }
        private bool paintFailed;

        private void Paint(Graphics g)
        {
            if (slides.Count == 0) DrawPlaceholder(g);
            else
            {
                g.CompositingMode = CompositingMode.SourceCopy;   // Bilder sind deckend: kopieren statt mischen
                if (next < 0) g.DrawImageUnscaled(slides[index], 0, 0);
                else
                {
                    // Das neue Bild schiebt sich über das alte; das alte weicht langsamer zurück und dunkelt ab.
                    double a = anim, t = a < 0.5 ? 4 * a * a * a : 1 - Math.Pow(-2 * a + 2, 3) / 2;
                    int off = (int)Math.Round(Width * t);
                    int oldX = -(int)Math.Round(off * 0.35) * dir;
                    int newX = dir * (Width - off);
                    g.DrawImageUnscaled(slides[index], oldX, 0);
                    g.CompositingMode = CompositingMode.SourceOver;
                    using (var dim = new SolidBrush(Color.FromArgb((int)(110 * t), 0, 0, 0)))
                    {
                        if (dir > 0) g.FillRectangle(dim, 0, 0, newX, Height);
                        else g.FillRectangle(dim, newX + Width, 0, -newX, Height);
                    }
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.DrawImageUnscaled(slides[next], newX, 0);
                }
                g.CompositingMode = CompositingMode.SourceOver;
            }

            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (slides.Count > 1)
            {
                DrawArrow(g, LeftZone, -1, hot == "left");
                DrawArrow(g, RightZone, 1, hot == "right");
                DrawDots(g);
            }
            DrawPlay(g);
            DrawVersion(g);
            DrawRefresh(g);
        }

        private void DrawPlaceholder(Graphics g)
        {
            using (var b = new LinearGradientBrush(ClientRectangle, Color.FromArgb(34, 26, 20), Color.Black, 60f)) g.FillRectangle(b, ClientRectangle);
            Shade(g, Width, Height);
            TextRenderer.DrawText(g, "LETHALFLOW", fontPlaceholder, new Rectangle(0, 0, Width, Height - 110), Theme.Orange, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        private static void DrawArrow(Graphics g, Rectangle zone, int d, bool isHot)
        {
            if (isHot)
                using (var b = new LinearGradientBrush(zone, Color.FromArgb(d < 0 ? 120 : 0, 0, 0, 0), Color.FromArgb(d < 0 ? 0 : 120, 0, 0, 0), LinearGradientMode.Horizontal))
                    g.FillRectangle(b, zone);
            float cx = zone.X + zone.Width / 2f, cy = zone.Y + zone.Height / 2f, s = isHot ? 15 : 13;
            var pts = new[] { new PointF(cx - d * s * 0.5f, cy - s), new PointF(cx + d * s * 0.5f, cy), new PointF(cx - d * s * 0.5f, cy + s) };
            using (var shadow = new Pen(Color.FromArgb(150, 0, 0, 0), 6f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(shadow, pts);
            using (var p = new Pen(isHot ? Theme.OrangeHot : Color.FromArgb(220, 255, 255, 255), 3.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(p, pts);
        }

        private void DrawDots(Graphics g)
        {
            float y = 18, w = slides.Count * 16 - 8, x = Width / 2f - w / 2;
            int cur = next >= 0 && anim > 0.5 ? next : index;
            using (var sh = new SolidBrush(Color.FromArgb(110, 0, 0, 0)))
            using (var on = new SolidBrush(Theme.Orange))
            using (var off = new SolidBrush(Color.FromArgb(150, 255, 255, 255)))
                for (int i = 0; i < slides.Count; i++)
                {
                    g.FillEllipse(sh, x + i * 16 - 1.5f, y - 5.5f, 11, 11);
                    g.FillEllipse(i == cur ? on : off, x + i * 16, y - 4, 8, 8);
                }
        }

        private void DrawPlay(Graphics g)
        {
            var r = PlayRect;
            bool h = hot == "play";
            bool stop = play == PlayState.Running || play == PlayState.Starting;
            bool beast = h && play == PlayState.Play && monster >= 0;
            Color fill, border, text;
            if (stop) { fill = h ? Color.FromArgb(40, 20, 12) : Color.Black; border = Theme.Orange; text = h ? Theme.OrangeHot : Theme.Orange; }
            else if (play == PlayState.Play)
            {
                if (h) { fill = Color.FromArgb(40, 40, 42); border = Theme.Orange; text = Theme.Orange; }
                else { fill = Theme.Orange; border = fill; text = Color.Black; }
            }
            else { fill = Theme.OrangeDim; border = fill; text = Color.FromArgb(40, 20, 10); }

            using (var path = Theme.Round(r, Radius))
            {
                using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                if (beast)
                {
                    var state = g.Save();
                    g.SetClip(path, CombineMode.Intersect);
                    DrawMonster(g, r, monster, monsterClock.Elapsed.TotalSeconds);
                    g.Restore(state);
                }
                using (var p = new Pen(border, 1.5f)) g.DrawPath(p, path);
            }
            var tr = r; if (beast) tr.Offset(0, 7);   // Text etwas tiefer, die Augen sitzen frei darüber
            TextRenderer.DrawText(g, stop ? stopText : playText, fontPlay, tr, text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        private void DrawVersion(Graphics g)
        {
            var r = VersionRect;
            bool h = hot == "version";
            using (var path = Theme.Round(r, Radius))
            {
                using (var b = new SolidBrush(h ? Color.FromArgb(220, 52, 34, 20) : Color.FromArgb(190, 12, 11, 10))) g.FillPath(b, path);
                using (var p = new Pen(versionEnabled ? (h ? Theme.Orange : Theme.OrangeDim) : Color.FromArgb(70, 60, 50), 1.2f)) g.DrawPath(p, path);
            }
            Color c = versionEnabled ? (h ? Theme.OrangeHot : Theme.Text) : Theme.Dim;
            TextRenderer.DrawText(g, versionText, fontVersion, new Rectangle(r.X + 8, r.Y, r.Width - 34, r.Height), c, TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            Theme.Caret(g, versionEnabled ? Theme.Orange : Theme.Dim, r.Right - 16, r.Y + r.Height / 2f, 4.5f);
        }

        private void DrawRefresh(Graphics g)
        {
            var r = RefreshRect;
            bool h = hot == "refresh";
            using (var path = Theme.Round(r, Radius))
            {
                using (var b = new SolidBrush(h ? Color.FromArgb(220, 52, 34, 20) : Color.FromArgb(190, 12, 11, 10))) g.FillPath(b, path);
                using (var p = new Pen(refreshEnabled ? (h ? Theme.Orange : Theme.OrangeDim) : Color.FromArgb(70, 60, 50), 1.2f)) g.DrawPath(p, path);
            }
            Color c = refreshEnabled || refreshBusy ? (h ? Theme.OrangeHot : Theme.Orange) : Theme.Dim;
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f, rad = 10f;
            var state = g.Save();
            g.TranslateTransform(cx, cy);
            g.RotateTransform((float)spin);
            using (var p = new Pen(c, 2.4f) { StartCap = LineCap.Round })
            using (var b = new SolidBrush(c))
            {
                for (int k = 0; k < 2; k++)
                {
                    float start = k * 180 + 20, sweep = 130;
                    g.DrawArc(p, -rad, -rad, rad * 2, rad * 2, start, sweep);
                    double a = (start + sweep) * Math.PI / 180;
                    float ex = (float)(rad * Math.Cos(a)), ey = (float)(rad * Math.Sin(a));
                    float tx = (float)-Math.Sin(a), ty = (float)Math.Cos(a);    // Laufrichtung
                    float nx = (float)Math.Cos(a), ny = (float)Math.Sin(a);     // nach außen
                    g.FillPolygon(b, new[]
                    {
                        new PointF(ex + tx * 5.5f, ey + ty * 5.5f),
                        new PointF(ex + nx * 4.5f - tx * 1.5f, ey + ny * 4.5f - ty * 1.5f),
                        new PointF(ex - nx * 4.5f - tx * 1.5f, ey - ny * 4.5f - ty * 1.5f)
                    });
                }
            }
            g.Restore(state);
        }

        // ---------- Monster ----------
        // Fünf eigene Schatten-Kreaturen, schwarz auf Dunkelgrau, mit roten Augen im oberen Knopfteil (über dem Text).
        // Koordinaten: Ursprung = Knopfmitte oben, y nach unten, Knopf 240 x 54.

        private const int Monsters = 5;
        private static readonly Color Body = Color.FromArgb(6, 6, 7);

        private static void DrawMonster(Graphics g, Rectangle r, int which, double t)
        {
            double rise = Math.Min(1, t / 0.35);                  // kriecht von unten herein
            rise = 1 - Math.Pow(1 - rise, 3);
            var state = g.Save();
            g.TranslateTransform(r.X + r.Width / 2f, r.Y + (float)((1 - rise) * r.Height));
            var eyes = new List<PointF>();
            float eyeW, eyeH;
            using (var b = new SolidBrush(Body))
            using (var p = new Pen(Body, 3f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                switch (which)
                {
                    case 0: Spider(g, b, p, t, eyes); eyeW = 3.2f; eyeH = 3.2f; break;
                    case 1: Wraith(g, b, p, t, eyes); eyeW = 5f; eyeH = 2.4f; break;
                    case 2: Blob(g, b, p, t, eyes); eyeW = 5f; eyeH = 5f; break;
                    case 3: Crawler(g, b, p, t, eyes); eyeW = 4.4f; eyeH = 2.8f; break;
                    default: Beetle(g, b, p, t, eyes); eyeW = 4f; eyeH = 3.4f; break;
                }
            }
            // Blinzeln: etwa alle 3,7 Sekunden kurz zu
            double ph = (t + which * 0.9) % 3.7;
            float open = ph > 3.57 ? 0.15f : 1f;
            float glow = (float)(0.75 + 0.25 * Math.Sin(t * 3.1));
            using (var halo = new SolidBrush(Color.FromArgb((int)(80 * glow * rise), 255, 20, 10)))
            using (var core = new SolidBrush(Color.FromArgb((int)(255 * rise), 235, 28, 18)))
            using (var hotB = new SolidBrush(Color.FromArgb((int)(230 * rise), 255, 160, 130)))
                foreach (var e in eyes)
                {
                    float hw = eyeW * 1.45f, hh = eyeH * 1.45f * open + 1;
                    g.FillEllipse(halo, e.X - hw, e.Y - hh, hw * 2, hh * 2);
                    g.FillEllipse(core, e.X - eyeW / 2, e.Y - eyeH * open / 2, eyeW, Math.Max(0.6f, eyeH * open));
                    if (open > 0.5f) g.FillEllipse(hotB, e.X - 0.8f, e.Y - 0.8f, 1.6f, 1.6f);
                }
            g.Restore(state);
        }

        private static float S(double v) => (float)Math.Sin(v);

        // 1: Spinne mit acht trippelnden Beinen und vier Augen
        private static void Spider(Graphics g, Brush b, Pen p, double t, List<PointF> eyes)
        {
            float bob = S(t * 5) * 1.2f;
            p.Width = 2.6f;
            for (int side = -1; side <= 1; side += 2)
                for (int i = 0; i < 4; i++)
                {
                    double ph = t * 7 + i * 1.4 + (side > 0 ? 0.7 : 0);
                    var a = new PointF(side * 10, 22 + i * 4 + bob);
                    var k = new PointF(side * (38 + i * 15), 3 + i * 5 + S(ph) * 4);
                    var f = new PointF(side * (58 + i * 15 + S(ph + 1) * 4), 56);
                    g.DrawLines(p, new[] { a, k, f });
                }
            g.FillEllipse(b, -30, 28 + bob, 60, 36);   // Hinterleib
            g.FillEllipse(b, -16, 7 + bob, 32, 26);    // Kopf
            eyes.Add(new PointF(-7.5f, 15 + bob)); eyes.Add(new PointF(-2.5f, 12.5f + bob));
            eyes.Add(new PointF(2.5f, 12.5f + bob)); eyes.Add(new PointF(7.5f, 15 + bob));
        }

        // 2: Hagere Schattengestalt mit langen, schwankenden Armen
        private static void Wraith(Graphics g, Brush b, Pen p, double t, List<PointF> eyes)
        {
            float sway = S(t * 1.3) * 4;
            g.FillPolygon(b, new[] { new PointF(-5 + sway, 20), new PointF(5 + sway, 20), new PointF(16, 60), new PointF(-16, 60) });
            g.FillEllipse(b, -9 + sway, 2, 18, 22);
            for (int side = -1; side <= 1; side += 2)
            {
                double ph = t * 1.9 + (side > 0 ? 1.6 : 0);
                var sh = new PointF(side * 9 + sway, 25);
                var el = new PointF(side * 52, 18 + S(ph) * 9);
                var ha = new PointF(side * 96, 30 + S(ph + 0.8) * 13);
                p.Width = 3.2f; g.DrawCurve(p, new[] { sh, el, ha }, 0.5f);
                p.Width = 1.6f;
                for (int k = -1; k <= 1; k++)   // lange Finger
                    g.DrawLine(p, ha, new PointF(ha.X + side * 13, ha.Y + k * 6 + S(ph * 2 + k) * 2));
            }
            eyes.Add(new PointF(-4 + sway, 12)); eyes.Add(new PointF(4 + sway, 12));
        }

        // 3: Wabbelnder Schleim-Klumpen mit wandernden Augen
        private static void Blob(Graphics g, Brush b, Pen p, double t, List<PointF> eyes)
        {
            const int n = 56;
            var pts = new PointF[n];
            for (int i = 0; i < n; i++)
            {
                double a = Math.PI * 2 * i / n;
                double w = 1 + 0.09 * Math.Sin(3 * a + t * 3) + 0.06 * Math.Sin(5 * a - t * 4.2) + 0.04 * Math.Sin(8 * a + t * 6);
                pts[i] = new PointF((float)(Math.Cos(a) * 80 * w), (float)(38 + Math.Sin(a) * 31 * w));
            }
            g.FillClosedCurve(b, pts);
            for (int k = 0; k < 3; k++)   // aufsteigende Blasen
            {
                double ph = (t * 0.6 + k * 0.33) % 1;
                float bx = -50 + k * 48 + S(t + k) * 6, by = 10 - (float)ph * 14, rr = 3 + k;
                g.FillEllipse(b, bx - rr, by - rr, rr * 2, rr * 2);
            }
            float dx = S(t * 0.9) * 14, dy = S(t * 1.7) * 1.5f;
            eyes.Add(new PointF(-11 + dx, 15 + dy)); eyes.Add(new PointF(11 + dx, 14 - dy));
        }

        // 4: Flacher Kriecher, der den Kopf hin und her schwenkt
        private static void Crawler(Graphics g, Brush b, Pen p, double t, List<PointF> eyes)
        {
            float hx = S(t * 1.5) * 62;
            p.Width = 2.4f;
            for (int i = 0; i < 6; i++)   // Beine
            {
                float x = -88 + i * 35;
                double ph = t * 6 + i * 1.1;
                g.DrawLines(p, new[] { new PointF(x, 44), new PointF(x + 8 + S(ph) * 5, 36), new PointF(x + 14 + S(ph) * 7, 58) });
            }
            g.FillEllipse(b, -105, 34, 210, 26);   // Rumpf
            for (int i = 0; i < 7; i++)   // Stacheln
            {
                float x = -72 + i * 24;
                g.FillPolygon(b, new[] { new PointF(x - 6, 38), new PointF(x + 2, 26 + S(t * 2 + i) * 2), new PointF(x + 6, 38) });
            }
            p.Width = 11f;
            g.DrawCurve(p, new[] { new PointF(hx * 0.3f, 40), new PointF(hx * 0.75f, 28), new PointF(hx, 18) }, 0.5f);   // Hals
            g.FillEllipse(b, hx - 15, 7, 30, 19);   // Kopf
            eyes.Add(new PointF(hx - 6, 14)); eyes.Add(new PointF(hx + 6, 14));
        }

        // 5: Käfer mit schnappenden Zangen und tastenden Fühlern
        private static void Beetle(Graphics g, Brush b, Pen p, double t, List<PointF> eyes)
        {
            float open = 0.25f + 0.25f * (1 + S(t * 5)) / 2;
            p.Width = 2.6f;
            for (int side = -1; side <= 1; side += 2)
                for (int i = 0; i < 3; i++)
                {
                    double ph = t * 6 + i * 2.1 + side;
                    g.DrawLines(p, new[] { new PointF(side * 30, 36 + i * 7), new PointF(side * (56 + i * 6), 30 + i * 8 + S(ph) * 3), new PointF(side * (70 + i * 8), 58) });
                }
            g.FillEllipse(b, -48, 24, 96, 50);   // Panzer
            g.FillEllipse(b, -15, 8, 30, 22);    // Kopf
            for (int side = -1; side <= 1; side += 2)
            {
                // Zangen
                var root = new PointF(side * 9, 14);
                var tip = new PointF(root.X + side * 20 * (float)Math.Cos(open * 2.2), root.Y - 12 + 14 * (float)Math.Sin(open));
                g.FillPolygon(b, new[] { new PointF(root.X - 3, root.Y + 3), new PointF(root.X + 3 * side, root.Y - 4), tip, new PointF(root.X + side * 8, root.Y + 2) });
                // Fühler
                double ph = t * 2.4 + (side > 0 ? 1 : 0);
                p.Width = 1.6f;
                g.DrawCurve(p, new[] { new PointF(side * 5, 9), new PointF(side * (18 + S(ph) * 4), -4), new PointF(side * (40 + S(ph + 0.6) * 8), -8 + S(ph * 1.3) * 4) }, 0.5f);
            }
            eyes.Add(new PointF(-6, 14)); eyes.Add(new PointF(6, 14));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (fastTimer) { try { timeEndPeriod(1); } catch { } fastTimer = false; }
                frame.Dispose(); auto.Dispose();
                foreach (var b in slides) b.Dispose();
                fontPlay.Dispose(); fontVersion.Dispose(); fontPlaceholder.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
