// Bausteine für das Launcher-Aussehen (Lethal-Company-Stil: schwarz, orange Schrift).
// Alles selbst gezeichnet, damit es leicht bleibt: keine Bibliotheken, Animationen laufen nur, wenn sich etwas bewegt.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace LethalFlowLauncher
{
    internal static class Theme
    {
        public static readonly Color Back = Color.FromArgb(12, 11, 10);
        public static readonly Color Panel = Color.FromArgb(24, 21, 18);
        public static readonly Color Orange = Color.FromArgb(255, 106, 19);
        public static readonly Color OrangeHot = Color.FromArgb(255, 140, 60);
        public static readonly Color OrangeDim = Color.FromArgb(150, 66, 18);
        public static readonly Color Hover = Color.FromArgb(52, 34, 20);
        public static readonly Color Text = Color.FromArgb(232, 226, 214);
        public static readonly Color Dim = Color.FromArgb(140, 133, 120);
        public static readonly Color Red = Color.FromArgb(224, 64, 47);
        public static readonly Color CloseRed = Color.FromArgb(232, 17, 35);
        public static readonly Color Discord = Color.FromArgb(0x58, 0x65, 0xF2);   // Discord-Blau
        public static readonly Color DiscordHot = Color.FromArgb(0x71, 0x7C, 0xF5);
        public static readonly Color Green = Color.FromArgb(120, 200, 90);

        public static Font Mono(float size, FontStyle st = FontStyle.Regular) => new Font("Consolas", size, st);
        public static Font Ui(float size, FontStyle st = FontStyle.Regular) => new Font("Segoe UI", size, st);

        public static Button Btn(string text, int width, bool primary = false, bool danger = false)
        {
            Color fg = danger ? Red : Orange;
            var b = new Button
            {
                Text = text, Width = width, Height = primary ? 44 : 34, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
                BackColor = primary ? Orange : Panel, ForeColor = primary ? Back : fg,
                Font = primary ? Mono(13f, FontStyle.Bold) : Ui(9f), Margin = new Padding(0, 4, 8, 4), UseVisualStyleBackColor = false
            };
            b.FlatAppearance.BorderColor = fg;
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.MouseOverBackColor = primary ? OrangeHot : danger ? Color.FromArgb(70, 20, 16) : Hover;
            b.FlatAppearance.MouseDownBackColor = danger ? Color.FromArgb(110, 30, 22) : OrangeDim;
            b.EnabledChanged += (s, e) =>
            {
                b.BackColor = primary ? (b.Enabled ? Orange : OrangeDim) : Panel;
                b.ForeColor = primary ? Back : (b.Enabled ? fg : Dim);
            };
            return b;
        }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        /// <summary>Kleines Dreieck nach unten (für Aufklapp-Knöpfe).</summary>
        public static void Caret(Graphics g, Color c, float cx, float cy, float s = 4f)
        {
            using (var b = new SolidBrush(c))
                g.FillPolygon(b, new[] { new PointF(cx - s, cy - s / 2), new PointF(cx + s, cy - s / 2), new PointF(cx, cy + s / 2 + 1) });
        }
    }

    /// <summary>Orangefarbener Fortschrittsbalken (der Windows-Balken lässt sich nicht färben). Value -1 = Lauflicht.</summary>
    internal sealed class OrangeBar : Control
    {
        private double value;
        private int marquee;
        private readonly Timer timer = new Timer { Interval = 30 };

        public OrangeBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Height = 8;
            timer.Tick += (s, e) => { marquee = (marquee + 6) % Math.Max(1, Width + 120); Invalidate(); };
        }

        public double Value
        {
            get => value;
            set { if (this.value == value) return; this.value = value; timer.Enabled = value < 0; Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Panel);
            using (var b = new SolidBrush(Theme.Orange))
            {
                if (value < 0) e.Graphics.FillRectangle(b, marquee - 120, 0, 120, Height);
                else e.Graphics.FillRectangle(b, 0, 0, (int)(Width * Math.Min(1, value)), Height);
            }
        }

        protected override void Dispose(bool disposing) { if (disposing) timer.Dispose(); base.Dispose(disposing); }
    }

    /// <summary>Randloses Fenster mit eigener schwarzer Titelleiste: nur Schließen (rot beim Drüberfahren), feste Größe.</summary>
    internal class DarkForm : Form
    {
        protected readonly Panel TitleBar = new Panel { Dock = DockStyle.Top, Height = 34, BackColor = Color.Black };
        private readonly Label title = new Label { Dock = DockStyle.Fill, AutoSize = false, ForeColor = Theme.Dim, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(10, 0, 0, 0) };
        private readonly CloseBox close = new CloseBox { Dock = DockStyle.Right, Width = 46 };

        [DllImport("user32.dll")] private static extern bool ReleaseCapture();
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wp, IntPtr lp);

        public DarkForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            BackColor = Theme.Back;
            ForeColor = Theme.Text;
            Font = Theme.Ui(9f);
            Padding = new Padding(1);   // 1 Pixel Rand, siehe OnPaint
            DoubleBuffered = true;
            title.Font = Theme.Ui(9f);
            TitleBar.Controls.Add(title);
            TitleBar.Controls.Add(close);
            Controls.Add(TitleBar);
            title.MouseDown += Drag;
            TitleBar.MouseDown += Drag;
            close.Click += (s, e) => Close();
        }

        public override string Text { get => base.Text; set { base.Text = value; if (title != null) title.Text = value; } }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            TitleBar.SendToBack();   // zuletzt im Stapel = wird zuerst angedockt = ganz oben
        }

        private void Drag(object s, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            ReleaseCapture();
            SendMessage(Handle, 0xA1 /* WM_NCLBUTTONDOWN */, (IntPtr)2 /* HTCAPTION */, IntPtr.Zero);
        }

        /// <summary>true während das Fenster mit der Maus verschoben wird (Animationen pausieren dann).</summary>
        public event Action<bool> MovingChanged;

        // ---- Messung beim Verschieben (Fehlersuche Ruckeln): eine Zeile pro Verschiebung in launcher.log ----
        [DllImport("user32.dll")] private static extern uint GetGuiResources(IntPtr process, uint flags);
        private readonly System.Diagnostics.Stopwatch moveClock = new System.Diagnostics.Stopwatch();
        private bool moving;
        private int moveSteps, slowMsg;
        private double lastStep, maxGap, ownMs, maxOwn;
        private string startInfo;

        internal static string Resources()
        {
            try
            {
                using (var p = System.Diagnostics.Process.GetCurrentProcess())
                {
                    IntPtr h = p.Handle;
                    return $"GDI {GetGuiResources(h, 0)}, USER {GetGuiResources(h, 1)}, Handles {p.HandleCount}, RAM {p.PrivateMemorySize64 / 1048576} MB, CPU {p.TotalProcessorTime.TotalSeconds:0.0} s";
                }
            }
            catch (Exception ex) { return "Ressourcen unbekannt (" + ex.Message + ")"; }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x231 /* WM_ENTERSIZEMOVE */)
            {
                moving = true; moveSteps = 0; maxGap = 0; ownMs = 0; maxOwn = 0; slowMsg = 0; lastStep = 0;
                startInfo = Resources();
                moveClock.Restart();
                MovingChanged?.Invoke(true);
            }
            else if (m.Msg == 0x232 /* WM_EXITSIZEMOVE */ && moving)
            {
                moving = false;
                double total = moveClock.Elapsed.TotalMilliseconds;
                MovingChanged?.Invoke(false);
                if (total > 300)
                    Log.Info($"Verschieben: {total:0} ms, {moveSteps} Schritte, größte Lücke {maxGap:0} ms, eigene Arbeit {ownMs:0} ms (max {maxOwn:0} ms bei 0x{slowMsg:X}) | Start: {startInfo} | Ende: {Resources()}");
            }
            if (!moving) { base.WndProc(ref m); return; }

            double t0 = moveClock.Elapsed.TotalMilliseconds;
            if (m.Msg == 0x216 /* WM_MOVING */)
            {
                moveSteps++;
                if (lastStep > 0) maxGap = Math.Max(maxGap, t0 - lastStep);
                lastStep = t0;
            }
            base.WndProc(ref m);
            double d = moveClock.Elapsed.TotalMilliseconds - t0;
            ownMs += d;
            if (d > maxOwn) { maxOwn = d; slowMsg = m.Msg; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
#if !NOSHADOW
                cp.ClassStyle |= 0x20000;   // CS_DROPSHADOW
#endif
                cp.Style |= 0x20000;        // WS_MINIMIZEBOX: Klick in der Taskleiste minimiert trotzdem
                return cp;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var p = new Pen(Color.FromArgb(60, 50, 40))) e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }

        private sealed class CloseBox : Control
        {
            private bool hot;
            public CloseBox()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
                Cursor = Cursors.Hand;
            }
            protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(hot ? Theme.CloseRed : Color.Black);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float cx = Width / 2f, cy = Height / 2f, s = 5.5f;
                using (var p = new Pen(hot ? Color.Black : Theme.Text, 1.6f))
                {
                    g.DrawLine(p, cx - s, cy - s, cx + s, cy + s);
                    g.DrawLine(p, cx - s, cy + s, cx + s, cy - s);
                }
            }
        }
    }

    /// <summary>Dunkle Farben für Aufklapp-Menüs (Versionen, Sprache).</summary>
    internal sealed class DarkMenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Theme.Panel;
        public override Color ImageMarginGradientBegin => Theme.Panel;
        public override Color ImageMarginGradientMiddle => Theme.Panel;
        public override Color ImageMarginGradientEnd => Theme.Panel;
        public override Color MenuBorder => Theme.OrangeDim;
        public override Color MenuItemBorder => Theme.Orange;
        public override Color MenuItemSelected => Theme.Hover;
        public override Color MenuItemSelectedGradientBegin => Theme.Hover;
        public override Color MenuItemSelectedGradientEnd => Theme.Hover;
        public override Color CheckBackground => Theme.Hover;
        public override Color CheckSelectedBackground => Theme.Hover;
        public override Color CheckPressedBackground => Theme.Hover;
        public override Color SeparatorDark => Theme.OrangeDim;
        public override Color SeparatorLight => Theme.Panel;
    }

    internal sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkMenuColors()) { RoundedEdges = false; }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = !e.Item.Enabled ? Theme.Dim : e.Item.Selected ? Theme.Orange : Theme.Text;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var r = e.ImageRectangle;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = new Pen(Theme.Orange, 2f))
                e.Graphics.DrawLines(p, new[] { new PointF(r.X + 3, r.Y + r.Height / 2f), new PointF(r.X + r.Width / 2.6f, r.Bottom - 4), new PointF(r.Right - 3, r.Y + 4) });
        }
    }

    internal static class DarkMenu
    {
        private static readonly Font MenuFont = Theme.Ui(10f);   // eine Schrift für alle Menüs, nicht pro Öffnen eine neue
        public static ContextMenuStrip Create()
        {
            var m = new ContextMenuStrip { Renderer = new DarkMenuRenderer(), BackColor = Theme.Panel, ForeColor = Theme.Text, Font = MenuFont, ShowImageMargin = true };
            m.Closed += (s, e) => BeginDispose(m);
            return m;
        }

        private static void BeginDispose(ContextMenuStrip m)
        {
            var t = new Timer { Interval = 50 };
            t.Tick += (s, e) => { t.Dispose(); m.Dispose(); };
            t.Start();
        }
    }

    /// <summary>Kleiner gezeichneter Knopf oben rechts (Zahnrad, Sprache).</summary>
    internal sealed class IconButton : Control
    {
        public enum Kind { Gear, Text, Discord, Label }
        public Kind Glyph;
        public bool Active;
        private bool hot;

        public IconButton(Kind glyph)
        {
            Glyph = glyph;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            Cursor = Cursors.Hand;
            Size = new Size(36, 32);
            Font = Theme.Mono(10f, FontStyle.Bold);
        }

        public override string Text { get => base.Text; set { base.Text = value; Invalidate(); } }
        protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent?.BackColor ?? Theme.Back);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color c = hot || Active ? Theme.OrangeHot : Theme.Orange;
            using (var path = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 2f, Height - 2f), 7))
            {
                using (var b = new SolidBrush(hot || Active ? Theme.Hover : Theme.Back)) g.FillPath(b, path);
                using (var p = new Pen(hot || Active ? Theme.Orange : Theme.OrangeDim)) g.DrawPath(p, path);
            }
            if (Glyph == Kind.Discord)
            {
                using (var path = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 2f, Height - 2f), 7))
                using (var b = new SolidBrush(hot ? Theme.DiscordHot : Theme.Discord)) g.FillPath(b, path);
                DrawDiscordLogo(g, new RectangleF(10, 6, Width - 21, Height - 13));
            }
            else if (Glyph == Kind.Gear) DrawGear(g, c, Width / 2f, Height / 2f, 9f);
            else if (Glyph == Kind.Label) TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, Width - 1, Height), c, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            else
            {
                var r = new Rectangle(0, 0, Width - 14, Height);
                TextRenderer.DrawText(g, Text, Font, r, c, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                Theme.Caret(g, c, Width - 12, Height / 2f, 3.5f);
            }
        }

        /// <summary>Offizielles Discord-Logo (Zeichen + Schriftzug, weiß) von discord.com/branding. Unverändert lassen: nicht umfärben, nicht verzerren.</summary>
        private static readonly Lazy<Image> DiscordLogo = new Lazy<Image>(() => Image.FromStream(typeof(IconButton).Assembly.GetManifestResourceStream("discord-logo.png")));

        private static void DrawDiscordLogo(Graphics g, RectangleF box)
        {
            var img = DiscordLogo.Value;
            float k = Math.Min(box.Width / img.Width, box.Height / img.Height), w = img.Width * k, h = img.Height * k;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(img, box.X + (box.Width - w) / 2, box.Y + (box.Height - h) / 2, w, h);
        }

        public static void DrawGear(Graphics g, Color c, float cx, float cy, float r)
        {
            using (var path = new GraphicsPath())
            {
                const int teeth = 8;
                for (int i = 0; i < teeth * 2; i++)
                {
                    double a0 = Math.PI * 2 * i / (teeth * 2), a1 = Math.PI * 2 * (i + 1) / (teeth * 2);
                    float rr = i % 2 == 0 ? r : r * 0.72f;
                    path.AddLine((float)(cx + rr * Math.Cos(a0)), (float)(cy + rr * Math.Sin(a0)), (float)(cx + rr * Math.Cos(a1)), (float)(cy + rr * Math.Sin(a1)));
                }
                path.CloseFigure();
                float h = r * 0.34f;
                path.AddEllipse(cx - h, cy - h, h * 2, h * 2);   // Loch (alternierende Füllung)
                using (var b = new SolidBrush(c)) g.FillPath(b, path);
            }
        }
    }

    /// <summary>Häkchen im Launcher-Stil (oranges Kästchen).</summary>
    internal sealed class DarkCheck : Control
    {
        private bool on, hot;
        public event EventHandler CheckedChanged;

        public DarkCheck()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Cursor = Cursors.Hand;
            Height = 30;
            Font = Theme.Ui(10f);
        }

        public bool Checked { get => on; set { if (on == value) return; on = value; Invalidate(); CheckedChanged?.Invoke(this, EventArgs.Empty); } }
        public override string Text { get => base.Text; set { base.Text = value; Invalidate(); } }
        protected override void OnClick(EventArgs e) { base.OnClick(e); if (Enabled) Checked = !Checked; }
        protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent?.BackColor ?? Theme.Back);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var box = new RectangleF(1, (Height - 18) / 2f, 18, 18);
            Color c = !Enabled ? Theme.Dim : hot ? Theme.OrangeHot : Theme.Orange;
            using (var p = new Pen(c, 1.4f)) g.DrawRectangle(p, box.X, box.Y, box.Width, box.Height);
            if (on)
            {
                using (var b = new SolidBrush(c)) g.FillRectangle(b, box.X + 3, box.Y + 3, box.Width - 6, box.Height - 6);
                using (var p = new Pen(Theme.Back, 2f))
                    g.DrawLines(p, new[] { new PointF(box.X + 5, box.Y + 9.5f), new PointF(box.X + 8, box.Y + 12.5f), new PointF(box.X + 13.5f, box.Y + 6) });
            }
            TextRenderer.DrawText(g, Text, Font, new Rectangle(28, 0, Width - 28, Height), Enabled ? Theme.Text : Theme.Dim, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
        }
    }

    /// <summary>Text mit eigener oranger Scrollleiste (die Windows-Leiste lässt sich nicht färben). Versteht einfaches Markdown.</summary>
    internal sealed class TextView : Control
    {
        private sealed class Line { public string Text; public Font Font; public Color Color; public int Y, H, Indent; }

        private readonly List<Line> lines = new List<Line>();
        private readonly Font body = Theme.Ui(10f), bold = Theme.Ui(10f, FontStyle.Bold), h1 = Theme.Mono(15f, FontStyle.Bold), h2 = Theme.Mono(12f, FontStyle.Bold), code = Theme.Mono(9.5f);
        private string markdown = "";
        private int scroll, contentH, dragStart = -1, dragScroll;
        private bool barHot;
        private const int BarW = 8, Pad = 14;

        public TextView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Theme.Panel;
        }

        public string Markdown { get => markdown; set { markdown = value ?? ""; scroll = 0; Relayout(); } }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Relayout(); }

        private void Relayout()
        {
            lines.Clear();
            int y = Pad, width = Math.Max(50, Width - Pad * 2 - BarW - 6);
            bool inCode = false;
            foreach (var raw0 in markdown.Replace("\r", "").Split('\n'))
            {
                string raw = raw0.TrimEnd();
                if (raw.TrimStart().StartsWith("```")) { inCode = !inCode; continue; }
                Font f = body; Color c = Theme.Text; int indent = 0; string t = raw;
                if (inCode) { f = code; c = Theme.Dim; }
                else if (t.StartsWith("# ")) { f = h1; c = Theme.Orange; t = t.Substring(2); y += 6; }
                else if (t.StartsWith("##")) { f = h2; c = Theme.Orange; t = t.TrimStart('#').Trim(); y += 8; }
                else if (Regex.IsMatch(t, @"^\s*[-*] ")) { indent = 14 + (t.Length - t.TrimStart().Length) * 4; t = "•  " + t.TrimStart().Substring(2); }
                else if (t.StartsWith(">")) { c = Theme.Dim; t = t.TrimStart('>', ' '); }
                if (!inCode) t = Clean(t);
                if (Regex.IsMatch(raw, @"^\s*(---|\*\*\*|___)\s*$")) { y += 8; continue; }
                if (t.Length == 0) { y += body.Height / 2 + 2; continue; }
                foreach (var part in Wrap(t, f, width - indent))
                {
                    int h = TextRenderer.MeasureText(part, f).Height;
                    lines.Add(new Line { Text = part, Font = f, Color = c, Y = y, H = h, Indent = indent });
                    y += h;
                }
                if (f == h1 || f == h2) y += 4;
            }
            contentH = y + Pad;
            scroll = Math.Max(0, Math.Min(scroll, contentH - Height));
            Invalidate();
        }

        private static string Clean(string t)
        {
            t = Regex.Replace(t, @"!\[[^\]]*\]\([^)]*\)", "");           // Bilder
            t = Regex.Replace(t, @"\[([^\]]+)\]\([^)]*\)", "$1");          // Links -> Text
            t = Regex.Replace(t, @"(\*\*|__)(.+?)\1", "$2");
            t = Regex.Replace(t, @"(?<![\w*])\*(?!\s)(.+?)\*", "$1");
            t = t.Replace("`", "");
            t = Regex.Replace(t, @"<[^>]+>", "");
            return t;
        }

        private static IEnumerable<string> Wrap(string text, Font f, int width)
        {
            var words = text.Split(' ');
            string cur = "";
            foreach (var w in words)
            {
                string next = cur.Length == 0 ? w : cur + " " + w;
                if (cur.Length > 0 && TextRenderer.MeasureText(next, f, Size.Empty, TextFormatFlags.NoPadding).Width > width) { yield return cur; cur = w; }
                else cur = next;
            }
            if (cur.Length > 0) yield return cur;
        }

        private int MaxScroll => Math.Max(0, contentH - Height);

        private Rectangle Thumb
        {
            get
            {
                if (MaxScroll == 0) return Rectangle.Empty;
                int track = Height - 8;
                int h = Math.Max(30, (int)(track * (Height / (double)contentH)));
                int y = 4 + (int)((track - h) * (scroll / (double)MaxScroll));
                return new Rectangle(Width - BarW - 4, y, BarW, h);
            }
        }

        private void ScrollTo(int v) { v = Math.Max(0, Math.Min(MaxScroll, v)); if (v != scroll) { scroll = v; Invalidate(); } }

        protected override void OnMouseWheel(MouseEventArgs e) { ScrollTo(scroll - e.Delta / 120 * 48); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Focus(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            var th = Thumb;
            if (th.IsEmpty || e.X < Width - BarW - 8) return;
            if (th.Contains(e.Location)) { dragStart = e.Y; dragScroll = scroll; Capture = true; }
            else ScrollTo(scroll + (e.Y < th.Y ? -Height : Height) * 9 / 10);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool hot = e.X >= Width - BarW - 8;
            if (hot != barHot) { barHot = hot; Invalidate(); }
            if (dragStart < 0) return;
            var th = Thumb;
            int track = Height - 8 - th.Height;
            if (track > 0) ScrollTo(dragScroll + (int)((e.Y - dragStart) * (MaxScroll / (double)track)));
        }

        protected override void OnMouseUp(MouseEventArgs e) { dragStart = -1; Capture = false; }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (barHot) { barHot = false; Invalidate(); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            foreach (var l in lines)
            {
                int y = l.Y - scroll;
                if (y + l.H < 0 || y > Height) continue;
                TextRenderer.DrawText(g, l.Text, l.Font, new Point(Pad + l.Indent, y), l.Color, TextFormatFlags.NoPrefix);
            }
            var th = Thumb;
            if (th.IsEmpty) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var track = new SolidBrush(Color.FromArgb(40, 34, 28))) g.FillRectangle(track, th.X, 4, th.Width, Height - 8);
            using (var path = Theme.Round(th, BarW / 2f - 0.5f))
            using (var b = new SolidBrush(barHot || dragStart >= 0 ? Theme.OrangeHot : Theme.Orange)) g.FillPath(b, path);
        }
    }
}

namespace LethalFlowLauncher
{
    /// <summary>Senkrecht scrollbarer Bereich mit oranger Leiste (für Listen mit Eingabefeldern).</summary>
    internal sealed class ScrollPanel : Control
    {
        public readonly Panel Inner = new Panel { Location = Point.Empty };
        private readonly Bar bar;
        private int scroll;
        private const int BarW = 8;

        public ScrollPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            bar = new Bar(this) { Width = BarW + 8 };
            Controls.Add(Inner);
            Controls.Add(bar);
            Inner.ControlAdded += (s, e) => HookWheel(e.Control);
            HookWheel(Inner);
        }

        public int ContentHeight { get => Inner.Height; set { Inner.Height = value; Layout2(); } }
        private int MaxScroll => Math.Max(0, Inner.Height - Height);

        protected override void OnResize(EventArgs e) { base.OnResize(e); Layout2(); }
        protected override void OnBackColorChanged(EventArgs e) { base.OnBackColorChanged(e); Inner.BackColor = BackColor; bar.BackColor = BackColor; }

        private void Layout2()
        {
            Inner.Width = Width - BarW - 12;
            bar.SetBounds(Width - BarW - 8, 0, BarW + 8, Height);
            ScrollTo(scroll);
        }

        public void ScrollTo(int v)
        {
            scroll = Math.Max(0, Math.Min(MaxScroll, v));
            Inner.Top = -scroll;
            bar.Invalidate();
        }

        private void HookWheel(Control c)
        {
            c.MouseWheel += (s, e) => { ScrollTo(scroll - e.Delta / 120 * 48); if (e is HandledMouseEventArgs h) h.Handled = true; };
            c.ControlAdded += (s, e) => HookWheel(e.Control);
            foreach (Control k in c.Controls) HookWheel(k);
        }

        protected override void OnMouseWheel(MouseEventArgs e) => ScrollTo(scroll - e.Delta / 120 * 48);

        private sealed class Bar : Control
        {
            private readonly ScrollPanel owner;
            private int dragStart = -1, dragScroll;
            private bool hot;

            public Bar(ScrollPanel o)
            {
                owner = o;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            }

            private Rectangle Thumb
            {
                get
                {
                    if (owner.MaxScroll == 0) return Rectangle.Empty;
                    int track = Height - 8;
                    int h = Math.Max(30, (int)(track * (owner.Height / (double)owner.Inner.Height)));
                    int y = 4 + (int)((track - h) * (owner.scroll / (double)owner.MaxScroll));
                    return new Rectangle(Width - BarW - 2, y, BarW, h);
                }
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                var th = Thumb;
                if (th.IsEmpty) return;
                if (th.Contains(e.Location)) { dragStart = e.Y; dragScroll = owner.scroll; Capture = true; }
                else owner.ScrollTo(owner.scroll + (e.Y < th.Y ? -owner.Height : owner.Height) * 9 / 10);
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                if (dragStart < 0) return;
                int track = Height - 8 - Thumb.Height;
                if (track > 0) owner.ScrollTo(dragScroll + (int)((e.Y - dragStart) * (owner.MaxScroll / (double)track)));
            }

            protected override void OnMouseUp(MouseEventArgs e) { dragStart = -1; Capture = false; }
            protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); }
            protected override void OnMouseWheel(MouseEventArgs e) => owner.ScrollTo(owner.scroll - e.Delta / 120 * 48);

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(BackColor);
                var th = Thumb;
                if (th.IsEmpty) return;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var track = new SolidBrush(Color.FromArgb(40, 34, 28))) g.FillRectangle(track, th.X, 4, th.Width, Height - 8);
                using (var path = Theme.Round(th, BarW / 2f - 0.5f))
                using (var b = new SolidBrush(hot || dragStart >= 0 ? Theme.OrangeHot : Theme.Orange)) g.FillPath(b, path);
            }
        }
    }
}
