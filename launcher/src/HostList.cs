// Liste der Host-Einstellungen (Advanced Settings), komplett selbst gezeichnet.
// Früher war jede Zeile aus 3 echten Windows-Elementen gebaut (über 500 Stück): Aufbau dauerte Sekunden und belastete das Fenster.
// Jetzt ist es ein einziges Element; nur beim Bearbeiten einer Zahl/eines Textes liegt kurz ein echtes Eingabefeld darüber.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace LethalFlowLauncher
{
    internal sealed class HostList : Control
    {
        private sealed class Row
        {
            public HostEntry E;          // null = Abschnittsüberschrift
            public string Title, Desc;
            public int Y, H, DescH;
        }

        private static readonly Font FSec = Theme.Mono(10.5f, FontStyle.Bold), FLabel = Theme.Ui(10f), FDesc = Theme.Ui(8.5f), FBox = Theme.Ui(9f);
        private const int BarW = 6, BarZone = 20, BoxW = 200, NumW = 110;

        private readonly List<Row> rows = new List<Row>();
        private readonly Dictionary<HostEntry, string> values = new Dictionary<HostEntry, string>();
        private readonly HashSet<HostEntry> invalid = new HashSet<HostEntry>();
        private readonly TextBox editor = new TextBox { Visible = false, BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Back, ForeColor = Theme.Text, Font = FLabel };
        private HostEntry editing;
        private string message;
        private int scroll, contentH;
        private HostEntry hotEntry;
        private bool barHot;
        private int dragStart = -1, dragScroll;


        public HostList()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Theme.Panel;
            Controls.Add(editor);
            editor.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { CommitEdit(); e.SuppressKeyPress = true; Focus(); }
                else if (e.KeyCode == Keys.Escape) { editing = null; editor.Visible = false; e.SuppressKeyPress = true; Focus(); Invalidate(); }
                else if (e.KeyCode == Keys.Tab) { var nx = NextEditable(editing, e.Shift ? -1 : 1); CommitEdit(); if (nx != null) BeginEdit(nx); e.SuppressKeyPress = true; }
            };
            editor.Leave += (s, e) => CommitEdit();
            editor.MouseWheel += (s, e) => OnMouseWheel(e);
        }

        // ---------- Daten ----------

        public void ShowMessage(string text)
        {
            CancelEdit();
            rows.Clear(); values.Clear(); invalid.Clear();
            message = text; scroll = 0; contentH = 0;
            Invalidate();
        }

        public void SetEntries(IList<HostEntry> entries, Func<HostEntry, string> current, Func<HostEntry, string> info)
        {
            CancelEdit();
            message = null;
            rows.Clear(); values.Clear(); invalid.Clear();
            string lastSec = null;
            foreach (var e in entries)
            {
                if (e.section != lastSec)
                {
                    lastSec = e.section;
                    rows.Add(new Row { Title = e.Section.ToUpperInvariant() });
                }
                rows.Add(new Row { E = e, Title = e.Label, Desc = info(e) });
                values[e] = current(e);
            }
            scroll = 0;
            Relayout();
        }

        public string Get(HostEntry e) => values.TryGetValue(e, out var v) ? v : null;
        public void Set(HostEntry e, string v) { values[e] = v; invalid.Remove(e); if (editing == e) editor.Text = v ?? ""; Invalidate(); }

        public void MarkInvalid(HostEntry e)
        {
            invalid.Add(e);
            var r = rows.Find(x => x.E == e);
            if (r != null) ScrollTo(r.Y - 20);
            BeginEdit(e);
        }

        // ---------- Aufbau ----------

        private int ListW => Width - BarZone;
        private int CtlX => ListW - BoxW - 4;
        private int TextW => CtlX - 20;

        private void Relayout()
        {
            int y = 4;
            bool first = true;
            foreach (var r in rows)
            {
                if (r.E == null)
                {
                    y += first ? 0 : 14;
                    r.Y = y; r.H = 26; y += 26;
                }
                else
                {
                    r.DescH = string.IsNullOrEmpty(r.Desc) ? 0 : TextRenderer.MeasureText(r.Desc, FDesc, new Size(Math.Max(50, TextW), 2000), TextFormatFlags.WordBreak).Height;
                    r.Y = y; r.H = 20 + r.DescH + 2; y += 20 + r.DescH + 14;
                }
                first = false;
            }
            contentH = y + 8;
            ScrollTo(scroll);
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); if (rows.Count > 0) Relayout(); }

        private int MaxScroll => Math.Max(0, contentH - Height);

        public void ScrollTo(int v)
        {
            int nv = Math.Max(0, Math.Min(MaxScroll, v));
            if (editing != null) CommitEdit();
            scroll = nv;
            Invalidate();
        }

        private Rectangle BoxRect(Row r)
        {
            var e = r.E;
            int y = r.Y - scroll;
            if (e.type == "bool") return new Rectangle(CtlX, y + 1, 120, 26);
            if (e.options != null && e.options.Count > 0) return new Rectangle(CtlX, y - 2, BoxW, 30);
            return new Rectangle(CtlX, y, e.type == "string" ? BoxW : NumW, 24);
        }

        private bool IsText(HostEntry e) => e.type != "bool" && (e.options == null || e.options.Count == 0);

        private HostEntry NextEditable(HostEntry from, int d)
        {
            int i = rows.FindIndex(x => x.E == from);
            for (int k = i + d; k >= 0 && k < rows.Count; k += d)
                if (rows[k].E != null && IsText(rows[k].E)) return rows[k].E;
            return null;
        }

        // ---------- Bearbeiten ----------

        private void BeginEdit(HostEntry e)
        {
            if (!IsText(e)) return;
            var r = rows.Find(x => x.E == e);
            if (r == null) return;
            var b = BoxRect(r);
            if (b.Top < 0) { ScrollTo(scroll + b.Top - 8); b = BoxRect(r); }
            else if (b.Bottom > Height) { ScrollTo(scroll + b.Bottom - Height + 8); b = BoxRect(r); }
            editing = e;
            editor.Bounds = b;
            editor.Text = Get(e) ?? "";
            editor.ForeColor = invalid.Contains(e) ? Theme.Red : Theme.Text;
            editor.Visible = true;
            editor.Focus();
            editor.SelectAll();
            Invalidate();
        }

        /// <summary>Offenes Eingabefeld übernehmen (vor dem Speichern aufrufen).</summary>
        public void CommitEdit()
        {
            if (editing == null) return;
            var e = editing;
            editing = null;
            if (editor.Text != Get(e)) { values[e] = editor.Text; invalid.Remove(e); }
            editor.Visible = false;
            Invalidate();
        }

        private void CancelEdit() { editing = null; editor.Visible = false; }

        // ---------- Maus ----------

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

        private Row RowAt(Point p)
        {
            foreach (var r in rows)
                if (r.E != null && BoxRect(r).Contains(p)) return r;
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (dragStart >= 0)
            {
                int track = Height - 8 - Thumb.Height;
                if (track > 0) ScrollTo(dragScroll + (int)((e.Y - dragStart) * (MaxScroll / (double)track)));
                return;
            }
            var r = RowAt(e.Location);
            bool bh = e.X >= Width - BarZone;
            if (r?.E != hotEntry || bh != barHot)
            {
                hotEntry = r?.E; barHot = bh;
                Cursor = r != null ? (IsText(r.E) ? Cursors.IBeam : Cursors.Hand) : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e) { hotEntry = null; barHot = false; Cursor = Cursors.Default; Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            if (e.X >= Width - BarZone)
            {
                var th = Thumb;
                if (th.IsEmpty) return;
                if (e.Y >= th.Top && e.Y <= th.Bottom) { dragStart = e.Y; dragScroll = scroll; Capture = true; }
                else ScrollTo(scroll + (e.Y < th.Y ? -Height : Height) * 9 / 10);
                return;
            }
            var r = RowAt(e.Location);
            if (r == null) { CommitEdit(); Focus(); return; }
            var en = r.E;
            if (en.type == "bool")
            {
                CommitEdit();
                Set(en, string.Equals(Get(en), "true", StringComparison.OrdinalIgnoreCase) ? "false" : "true");
            }
            else if (en.options != null && en.options.Count > 0)
            {
                CommitEdit();
                var menu = DarkMenu.Create();
                string cur = Get(en);
                foreach (var o in en.options)
                {
                    string opt = o;
                    var it = new ToolStripMenuItem(opt) { Checked = opt == cur };
                    it.Click += (s, a) => Set(en, opt);
                    menu.Items.Add(it);
                }
                var b = BoxRect(r);
                menu.Show(this, new Point(b.X, b.Bottom));
            }
            else BeginEdit(en);
        }

        protected override void OnMouseUp(MouseEventArgs e) { dragStart = -1; Capture = false; }
        protected override void OnMouseWheel(MouseEventArgs e) => ScrollTo(scroll - e.Delta / 120 * 48);

        // ---------- Zeichnen ----------

        protected override void OnPaint(PaintEventArgs pe)
        {
            var g = pe.Graphics;
            g.Clear(BackColor);
            if (message != null)
            {
                TextRenderer.DrawText(g, message, FLabel, new Rectangle(0, 8, ListW, 80), Theme.Text, TextFormatFlags.WordBreak);
                return;
            }
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var clip = pe.ClipRectangle;
            foreach (var r in rows)
            {
                int y = r.Y - scroll;
                if (y > clip.Bottom || y + r.H + 6 < clip.Top) continue;
                if (r.E == null)
                {
                    TextRenderer.DrawText(g, r.Title, FSec, new Point(0, y), Theme.Orange);
                    continue;
                }
                TextRenderer.DrawText(g, r.Title, FLabel, new Rectangle(0, y, TextW, 20), Theme.Text, TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
                if (r.DescH > 0)
                    TextRenderer.DrawText(g, r.Desc, FDesc, new Rectangle(0, y + 20, TextW, r.DescH + 2), Theme.Dim, TextFormatFlags.WordBreak);
                DrawBox(g, r);
            }
            // Scrollbalken
            var th = Thumb;
            if (!th.IsEmpty)
            {
                using (var track = new SolidBrush(Color.FromArgb(40, 34, 28))) g.FillRectangle(track, th.X, 4, th.Width, Height - 8);
                using (var path = Theme.Round(th, BarW / 2f - 0.5f))
                using (var b = new SolidBrush(barHot || dragStart >= 0 ? Theme.OrangeHot : Theme.Orange)) g.FillPath(b, path);
            }
        }

        private void DrawBox(Graphics g, Row r)
        {
            var e = r.E;
            var b = BoxRect(r);
            bool hot = e == hotEntry;
            string v = Get(e) ?? "";
            if (e.type == "bool")
            {
                bool on = string.Equals(v, "true", StringComparison.OrdinalIgnoreCase);
                Color c = hot ? Theme.OrangeHot : Theme.Orange;
                var box = new Rectangle(b.X + 2, b.Y + (b.Height - 18) / 2, 18, 18);
                using (var p = new Pen(c, 1.4f)) g.DrawRectangle(p, box);
                if (on) using (var br = new SolidBrush(c)) g.FillRectangle(br, box.X + 4, box.Y + 4, box.Width - 7, box.Height - 7);
                TextRenderer.DrawText(g, on ? L.S("an", "on") : L.S("aus", "off"), FLabel, new Point(box.Right + 8, box.Y), Theme.Text);
            }
            else if (e.options != null && e.options.Count > 0)
            {
                using (var br = new SolidBrush(hot ? Theme.Hover : Theme.Panel)) g.FillRectangle(br, b);
                using (var p = new Pen(Theme.Orange)) g.DrawRectangle(p, b.X, b.Y, b.Width - 1, b.Height - 1);
                TextRenderer.DrawText(g, v, FBox, new Rectangle(b.X + 8, b.Y, b.Width - 30, b.Height), Theme.Orange, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
                Theme.Caret(g, Theme.Orange, b.Right - 14, b.Y + b.Height / 2f, 4f);
            }
            else if (e != editing)
            {
                bool bad = invalid.Contains(e);
                using (var br = new SolidBrush(Theme.Back)) g.FillRectangle(br, b);
                using (var p = new Pen(bad ? Theme.Red : hot ? Theme.Orange : Color.FromArgb(90, 84, 76))) g.DrawRectangle(p, b.X, b.Y, b.Width - 1, b.Height - 1);
                TextRenderer.DrawText(g, v, FLabel, new Rectangle(b.X + 3, b.Y, b.Width - 6, b.Height), bad ? Theme.Red : Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }
    }
}
