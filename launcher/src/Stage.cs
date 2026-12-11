// Bilderbereich (16:9) mit den Knöpfen darüber: Bilder laufen alle 10 Sekunden von rechts nach links weiter,
// links/rechts große Klickflächen mit Pfeilen, Seitenpunkte oben mittig. Unten: Aktualisieren links, Versionen rechts,
// SPIELEN/STOPPEN mittig. Fährt die Maus über SPIELEN, wird er schwarz und rote Augen tauchen darin auf.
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

        // Augen im SPIELEN-Knopf
        private readonly Stopwatch eyeClock = new Stopwatch();
        private readonly List<EyePair> eyePairs = new List<EyePair>();
        private double nextEyeAt;
        private static readonly Random rnd = new Random();

        // Schriften einmal anlegen statt bei jedem Bild
        private readonly Font fontPlay = Theme.Mono(16f, FontStyle.Bold);
        private readonly Font fontVersion = Theme.Ui(9.5f);
        private readonly Font fontPlaceholder = Theme.Mono(44f, FontStyle.Bold);
        private readonly Font fontCaption = Theme.Mono(15f, FontStyle.Bold);

        // Text oben links auf den Bildern (aus dem Release), mit dunklem Hintergrund, der weich ins Bild ausläuft
        private string caption;
        private Bitmap captionBack;
        private Rectangle captionText;
        private const int CapPad = 14, CapFadeX = 90, CapFadeY = 46, CapMaxW = 380;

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

        public string Caption
        {
            get => caption;
            set
            {
                value = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
                if (value == caption) return;
                caption = value;
                BuildCaption();
                Invalidate();
            }
        }

        /// <summary>Hintergrund für den Bildtext einmal berechnen: dunkel unter dem Text, nach rechts und unten sanft auslaufend.</summary>
        private void BuildCaption()
        {
            captionBack?.Dispose(); captionBack = null;
            if (caption == null) return;
            var size = TextRenderer.MeasureText(caption, fontCaption, new Size(CapMaxW, 400), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            captionText = new Rectangle(Edge, CapPad + 2, Math.Min(CapMaxW, size.Width), size.Height);
            int coreW = captionText.Right + CapPad, coreH = captionText.Bottom + CapPad - 4;
            int w = coreW + CapFadeX, h = coreH + CapFadeY;
            var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            var px = new int[w * h];
            for (int y = 0; y < h; y++)
            {
                double fy = y <= coreH ? 1 : Smooth(1 - (y - coreH) / (double)CapFadeY);
                for (int x = 0; x < w; x++)
                {
                    double fx = x <= coreW ? 1 : Smooth(1 - (x - coreW) / (double)CapFadeX);
                    int a = (int)(175 * fx * fy);
                    px[y * w + x] = a << 24;   // schwarz mit Deckkraft a
                }
            }
            Marshal.Copy(px, 0, data.Scan0, px.Length);
            bmp.UnlockBits(data);
            captionBack = bmp;
        }

        private static double Smooth(double t) { t = Math.Max(0, Math.Min(1, t)); return t * t * (3 - 2 * t); }

        private void DrawCaption(Graphics g)
        {
            if (captionBack == null) return;
            g.DrawImageUnscaled(captionBack, 0, 0);
            TextRenderer.DrawText(g, caption, fontCaption, captionText, Theme.Orange, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }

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
                // waagerecht mittig im Bild, senkrecht mittig zu Aktualisieren und Version
                return new Rectangle(Width / 2 - 120, Height - 30 - 54 + 5, 240, 54);
            }
        }
        private Rectangle LeftZone => new Rectangle(0, 0, ZoneW, Height - Strip);
        private Rectangle RightZone => new Rectangle(Width - ZoneW, 0, ZoneW, Height - Strip);

        /// <summary>Neue Bilder (Dateipfade). Gleiche Liste = nichts tun.</summary>
        public void SetSlides(IList<string> files)
        {
#if NOIMAGES
            return;
#endif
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

        private bool EyesActive => hot == "play" && play == PlayState.Play;

        private void UpdateTimer()
        {
            bool on = !paused && (next >= 0 || spinning || refreshBusy || EyesActive);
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
            if (EyesActive)
            {
                UpdateEyes(PlayRect, eyeClock.Elapsed.TotalSeconds);
                if (!full) Invalidate(Grow(PlayRect));
            }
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
            if (h == "play" && hot != "play") { eyePairs.Clear(); eyeClock.Restart(); nextEyeAt = 0.15; }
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
            try { PaintStage(e.Graphics); }
            catch (Exception ex) { if (!paintFailed) { paintFailed = true; Log.Warn("Zeichnen: " + ex); } }
        }
        private bool paintFailed;

        private void PaintStage(Graphics g)
        {
            if (slides.Count == 0) DrawPlaceholder(g);
            else
            {
                if (next < 0) g.DrawImageUnscaled(slides[index], 0, 0);
                else
                {
                    // Das neue Bild schiebt sich über das alte; das alte weicht langsamer zurück und dunkelt ab.
                    double a = anim, t = a < 0.5 ? 4 * a * a * a : 1 - Math.Pow(-2 * a + 2, 3) / 2;
                    int off = (int)Math.Round(Width * t);
                    int oldX = -(int)Math.Round(off * 0.35) * dir;
                    int newX = dir * (Width - off);
                    g.DrawImageUnscaled(slides[index], oldX, 0);
                    using (var dim = new SolidBrush(Color.FromArgb((int)(110 * t), 0, 0, 0)))
                    {
                        if (dir > 0) g.FillRectangle(dim, 0, 0, newX, Height);
                        else g.FillRectangle(dim, newX + Width, 0, -newX, Height);
                    }
                    g.DrawImageUnscaled(slides[next], newX, 0);
                }
            }

            DrawCaption(g);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (slides.Count > 1)
            {
                DrawArrow(g, LeftZone, -1, hot == "left", Height);
                DrawArrow(g, RightZone, 1, hot == "right", Height);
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

        private static void DrawArrow(Graphics g, Rectangle zone, int d, bool isHot, int fullH)
        {
            if (isHot)
            {
                // Schatten über die ganze Bildhöhe; Pinsel etwas breiter, sonst zeichnet GDI+ am Rand eine Linie (Kachel-Effekt)
                var shade = new Rectangle(zone.X, 0, zone.Width, fullH);
                var brushRect = new RectangleF(shade.X - 2, 0, shade.Width + 4, shade.Height);
                using (var b = new LinearGradientBrush(brushRect, Color.FromArgb(d < 0 ? 120 : 0, 0, 0, 0), Color.FromArgb(d < 0 ? 0 : 120, 0, 0, 0), LinearGradientMode.Horizontal) { WrapMode = WrapMode.TileFlipX })
                    g.FillRectangle(b, shade);
            }
            float cx = zone.X + zone.Width / 2f, cy = zone.Y + zone.Height / 2f, s = isHot ? 15 : 13;
            var pts = new[] { new PointF(cx - d * s * 0.5f, cy - s), new PointF(cx + d * s * 0.5f, cy), new PointF(cx - d * s * 0.5f, cy + s) };
            using (var glow = new Pen(Color.FromArgb(isHot ? 0 : 70, 255, 255, 255), 6.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(glow, pts);   // schwacher heller Rand, damit der schwarze Pfeil auch auf dunklen Bildern sichtbar bleibt
            using (var p = new Pen(isHot ? Theme.OrangeHot : Color.Black, 3.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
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
            bool eyesOn = h && play == PlayState.Play;
            Color fill, border, text;
            if (stop) { fill = h ? Color.FromArgb(40, 20, 12) : Color.Black; border = Theme.Orange; text = h ? Theme.OrangeHot : Theme.Orange; }
            else if (play == PlayState.Play)
            {
                if (h) { fill = Color.Black; border = Theme.Orange; text = Theme.Orange; }
                else { fill = Theme.Orange; border = fill; text = Color.Black; }
            }
            else { fill = Theme.OrangeDim; border = fill; text = Color.FromArgb(40, 20, 10); }

            using (var path = Theme.Round(r, Radius))
            {
                using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                if (eyesOn) DrawEyes(g, r, eyeClock.Elapsed.TotalSeconds);
                using (var p = new Pen(border, 1.5f)) g.DrawPath(p, path);
            }
            TextRenderer.DrawText(g, stop ? stopText : playText, fontPlay, r, text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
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

        // ---------- Augen im SPIELEN-Knopf ----------
        // Schwarzer Knopf, in dem zufällig leuchtend rote Augenpaare auftauchen, blinzeln und wieder verschwinden.
        // Der Schriftzug bleibt frei: Augen erscheinen nur links und rechts davon.

        private sealed class EyePair { public float X, Y, Size, Gap; public double Born, Life, BlinkAt; }

        private void UpdateEyes(Rectangle r, double now)
        {
            eyePairs.RemoveAll(e => now - e.Born > e.Life);
            if (now < nextEyeAt || eyePairs.Count >= 3) return;
            nextEyeAt = now + 0.35 + rnd.NextDouble() * 0.8;
            for (int tries = 0; tries < 12; tries++)
            {
                float size = 2.6f + (float)rnd.NextDouble() * 2.2f, gap = size * (2.2f + (float)rnd.NextDouble() * 1.2f);
                float x = 14 + gap + (float)rnd.NextDouble() * (r.Width - 28 - gap * 2);
                float y = 9 + (float)rnd.NextDouble() * (r.Height - 18);
                float cx = r.Width / 2f;
                bool onText = Math.Abs(x - cx) < 60 + gap;   // nur links und rechts vom Schriftzug
                bool crowded = eyePairs.Exists(e => Math.Abs(e.X - x) < 30 && Math.Abs(e.Y - y) < 14);
                if (onText || crowded) continue;
                double life = 1.3 + rnd.NextDouble() * 1.6;
                eyePairs.Add(new EyePair { X = x, Y = y, Size = size, Gap = gap, Born = now, Life = life, BlinkAt = life * (0.35 + rnd.NextDouble() * 0.3) });
                break;
            }
        }

        private void DrawEyes(Graphics g, Rectangle r, double now)
        {
            using (var halo = new SolidBrush(Color.Black))
            using (var core = new SolidBrush(Color.Black))
                foreach (var e in eyePairs)
                {
                    double age = now - e.Born;
                    double fade = Math.Min(1, Math.Min(age / 0.35, (e.Life - age) / 0.45));
                    if (fade <= 0) continue;
                    float open = Math.Abs(age - e.BlinkAt) < 0.07 ? 0.15f : 1f;
                    halo.Color = Color.FromArgb((int)(70 * fade), 255, 20, 10);
                    core.Color = Color.FromArgb((int)(255 * fade), 240, 30, 20);
                    for (int k = -1; k <= 1; k += 2)
                    {
                        float x = r.X + e.X + k * e.Gap / 2, y = r.Y + e.Y;
                        float w = e.Size * 1.5f, h = e.Size * open;
                        g.FillEllipse(halo, x - w * 1.2f, y - h * 1.2f - 1, w * 2.4f, h * 2.4f + 2);
                        g.FillEllipse(core, x - w / 2, y - h / 2, w, Math.Max(0.6f, h));
                    }
                }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (fastTimer) { try { timeEndPeriod(1); } catch { } fastTimer = false; }
                frame.Dispose(); auto.Dispose();
                foreach (var b in slides) b.Dispose();
                fontPlay.Dispose(); fontVersion.Dispose(); fontPlaceholder.Dispose(); fontCaption.Dispose(); captionBack?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
