// Bilderbereich (16:9) mit den Knöpfen darüber: Bilder laufen alle 5 Sekunden von rechts nach links weiter,
// links/rechts große Klickflächen mit Pfeilen. Unten: SPIELEN/STOPPEN in der Mitte, rechts Versionen und Aktualisieren.
// CPU-schonend: Bilder werden einmal auf Fenstergröße vorskaliert, gezeichnet wird nur während einer Bewegung.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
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
        private DateTime animStart;
        private readonly Timer frame = new Timer { Interval = 16 };
        private readonly Timer auto = new Timer { Interval = 5000 };
        private double spin;                       // Drehwinkel der Aktualisieren-Pfeile
        private bool spinning;
        private string hot;                        // "left", "right", "play", "version", "refresh"
        private PlayState play = PlayState.Disabled;
        private string versionText = "", playText = "SPIELEN", stopText = "STOPPEN";
        private bool versionEnabled = true, refreshEnabled = true, refreshBusy;
        private const int ZoneW = 76, Strip = 96, Edge = 24;

        public Stage()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Black;
            frame.Tick += (s, e) => Tick();
            auto.Tick += (s, e) => Go(1, false);
        }

        // ---------- Von außen ----------

        public PlayState Play { get => play; set { if (play == value) return; play = value; Invalidate(); } }
        public string VersionText { get => versionText; set { versionText = value ?? ""; Invalidate(); } }
        public bool VersionEnabled { get => versionEnabled; set { versionEnabled = value; Invalidate(); } }
        public bool RefreshEnabled { get => refreshEnabled; set { refreshEnabled = value; Invalidate(); } }
        public bool RefreshBusy { get => refreshBusy; set { refreshBusy = value; UpdateTimer(); Invalidate(); } }
        public void SetTexts(string playT, string stopT) { playText = playT; stopText = stopT; Invalidate(); }

        public Rectangle VersionRect => new Rectangle(Width - Edge - 230, Height - 30 - 44, 230, 44);
        private Rectangle RefreshRect => new Rectangle(Edge, Height - 30 - 44, 44, 44);   // links, gleicher Randabstand wie Versionen rechts
        private Rectangle PlayRect => new Rectangle(Width / 2 - 120, Height - 30 - 54, 240, 54);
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
            auto.Enabled = slides.Count > 1;
            Invalidate();
        }

        /// <summary>Auf Größe zuschneiden (Mitte, füllend) und einmal skalieren, damit das Zeichnen später billig ist.</summary>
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
            }
            return bmp;
        }

        // ---------- Bewegung ----------

        private void Go(int d, bool manual)
        {
            if (slides.Count < 2) return;
            if (next >= 0) { index = next; next = -1; }   // laufenden Wechsel sofort beenden
            dir = d;
            next = (index + d + slides.Count) % slides.Count;
            animStart = DateTime.UtcNow;
            anim = 0;
            if (manual) { auto.Stop(); auto.Start(); }
            UpdateTimer();
        }

        private void UpdateTimer() => frame.Enabled = next >= 0 || spinning || refreshBusy;

        private void Tick()
        {
            if (next >= 0)
            {
                anim = Math.Min(1, (DateTime.UtcNow - animStart).TotalMilliseconds / 650.0);
                if (anim >= 1) { index = next; next = -1; anim = 0; }
            }
            if (spinning || refreshBusy) spin = (spin + 6) % 360;
            UpdateTimer();
            Invalidate();
        }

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
            if (h == hot) return;
            hot = h;
            Cursor = h != null ? Cursors.Hand : Cursors.Default;
            spinning = h == "refresh";
            UpdateTimer();
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hot = null; spinning = false; Cursor = Cursors.Default; UpdateTimer(); Invalidate();
        }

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
            var g = e.Graphics;
            g.Clear(Color.Black);
            if (slides.Count == 0) DrawPlaceholder(g);
            else if (next < 0) g.DrawImageUnscaled(slides[index], 0, 0);
            else
            {
                double t = anim < 0.5 ? 4 * anim * anim * anim : 1 - Math.Pow(-2 * anim + 2, 3) / 2;   // weich an- und auslaufen
                int off = (int)(Width * t) * dir;
                g.DrawImageUnscaled(slides[index], -off, 0);
                g.DrawImageUnscaled(slides[next], dir * Width - off, 0);
            }

            g.SmoothingMode = SmoothingMode.AntiAlias;
            // Abdunkeln unten, damit die Knöpfe lesbar sind
            var shade = new Rectangle(0, Height - 150, Width, 150);
            using (var b = new LinearGradientBrush(shade, Color.FromArgb(0, 0, 0, 0), Color.FromArgb(200, 0, 0, 0), LinearGradientMode.Vertical))
                g.FillRectangle(b, shade.X, shade.Y + 1, shade.Width, shade.Height);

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
            using (var f = Theme.Mono(44f, FontStyle.Bold))
                TextRenderer.DrawText(g, "LETHALFLOW", f, new Rectangle(0, 0, Width, Height - 110), Theme.Orange, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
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
            float y = Height - 14, w = slides.Count * 16 - 8, x = Width / 2f - w / 2;
            int cur = next >= 0 && anim > 0.5 ? next : index;
            for (int i = 0; i < slides.Count; i++)
                using (var b = new SolidBrush(i == cur ? Theme.Orange : Color.FromArgb(110, 255, 255, 255)))
                    g.FillEllipse(b, x + i * 16, y - 4, 8, 8);
        }

        private void DrawPlay(Graphics g)
        {
            var r = PlayRect;
            bool h = hot == "play";
            Color fill, border, text;
            switch (play)
            {
                case PlayState.Running:
                case PlayState.Starting:
                    fill = h ? Color.FromArgb(40, 20, 12) : Color.Black; border = Theme.Orange; text = h ? Theme.OrangeHot : Theme.Orange; break;
                case PlayState.Play:
                    fill = h ? Theme.OrangeHot : Theme.Orange; border = fill; text = Color.Black; break;
                default:
                    fill = Theme.OrangeDim; border = fill; text = Color.FromArgb(40, 20, 10); break;
            }
            using (var path = Theme.Round(r, 4))
            {
                using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                using (var p = new Pen(border, 1.5f)) g.DrawPath(p, path);
            }
            using (var f = Theme.Mono(16f, FontStyle.Bold))
                TextRenderer.DrawText(g, play == PlayState.Running || play == PlayState.Starting ? stopText : playText, f, r, text,
                                      TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        private void DrawVersion(Graphics g)
        {
            var r = VersionRect;
            bool h = hot == "version";
            using (var path = Theme.Round(r, 4))
            {
                using (var b = new SolidBrush(h ? Color.FromArgb(220, 52, 34, 20) : Color.FromArgb(190, 12, 11, 10))) g.FillPath(b, path);
                using (var p = new Pen(versionEnabled ? (h ? Theme.Orange : Theme.OrangeDim) : Color.FromArgb(70, 60, 50), 1.2f)) g.DrawPath(p, path);
            }
            Color c = versionEnabled ? (h ? Theme.OrangeHot : Theme.Text) : Theme.Dim;
            using (var f = Theme.Ui(9.5f))
                TextRenderer.DrawText(g, versionText, f, new Rectangle(r.X + 10, r.Y, r.Width - 34, r.Height), c, TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            Theme.Caret(g, versionEnabled ? Theme.Orange : Theme.Dim, r.Right - 15, r.Y + r.Height / 2f, 4.5f);
        }

        private void DrawRefresh(Graphics g)
        {
            var r = RefreshRect;
            bool h = hot == "refresh";
            using (var path = Theme.Round(r, 4))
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

        protected override void Dispose(bool disposing)
        {
            if (disposing) { frame.Dispose(); auto.Dispose(); foreach (var b in slides) b.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
