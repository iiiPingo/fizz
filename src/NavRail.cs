using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Fizz
{
    /// <summary>
    /// The settings window's collapsible side menu ("Tonic" style): 168 px wide with icons and names, or 52 px with icons
    /// only (both scaled by DPI). The width eases over 180 ms, the active pill glides on a spring with a 3 px accent bar,
    /// a plain Fizz glyph at the top toggles it, and the version sits centred at the bottom.
    /// </summary>
    internal sealed class NavRail : Control
    {
        public const int ExpandedDip = 168, CollapsedDip = 52;
        const int TopDip = 64, RowDip = 40, RowGapDip = 2;

        sealed class Item { public string Name, Glyph; }

        readonly List<Item> items = new List<Item>();
        readonly float scale;
        readonly TweenFloat width;       // current width in px
        readonly SpringFloat pill;       // active pill position, in rows
        readonly ToolTip tip = new ToolTip { InitialDelay = 400, ShowAlways = true };
        Font textFont, glyphFont, titleFont, versionFont;
        int selected, hover = -1;
        bool hoverToggle, collapsed;
        string tipShown;

        public event Action<string> Picked;
        public event Action<bool> CollapsedChanged;   // the user clicked the toggle
        public event Action<int> WidthChanged;        // every animation step (lay the rest of the window out)
        public string Version = "";

        public NavRail(float scale, bool startCollapsed)
        {
            this.scale = scale;
            collapsed = startCollapsed;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            width = new TweenFloat(this, collapsed ? S(CollapsedDip) : S(ExpandedDip), 180, TweenFloat.CubicOut);
            width.Changed += () => { int w = (int)Math.Round(width.Value); var h = WidthChanged; if (h != null) h(w); Invalidate(); };
            pill = new SpringFloat(this, 0, 0.2f);
            pill.Changed += Invalidate;
            Cursor = Cursors.Default;
        }

        int S(float v) { return (int)Math.Round(v * scale); }

        public int ExpandedWidth { get { return S(ExpandedDip); } }
        public int CollapsedWidth { get { return S(CollapsedDip); } }
        public int CurrentWidth { get { return (int)Math.Round(width.Value); } }
        public bool Collapsed { get { return collapsed; } }

        public void Add(string name, string glyph) { items.Add(new Item { Name = name, Glyph = glyph }); Invalidate(); }

        public string SelectedName { get { return selected >= 0 && selected < items.Count ? items[selected].Name : null; } }

        /// <summary>Highlights a page (the pill glides there unless <paramref name="animate"/> is false).</summary>
        public void Select(string name, bool animate)
        {
            int i = items.FindIndex(x => x.Name == name);
            if (i < 0) return;
            selected = i;
            if (animate && IsHandleCreated && Visible) pill.SetTarget(i); else pill.Jump(i);
            Invalidate();
        }

        public void SetCollapsed(bool c, bool animate)
        {
            collapsed = c;
            width.Start(c ? CollapsedWidth : ExpandedWidth);
            if (!animate) width.Snap();
            Invalidate();
        }

        Rectangle ToggleRect { get { return new Rectangle(S(8), S(12), S(36), S(36)); } }
        Rectangle Row(int i) { return new Rectangle(S(6), S(TopDip) + i * (S(RowDip) + S(RowGapDip)), Math.Max(S(40), Width - S(12)), S(RowDip)); }

        int HitRow(Point p)
        {
            for (int i = 0; i < items.Count; i++) if (Row(i).Contains(p)) return i;
            return -1;
        }

        void EnsureFonts()
        {
            if (textFont != null) return;
            textFont = Theme.Ui(10.5f);
            titleFont = Theme.UiTitle(14f);
            versionFont = Theme.Ui(8.5f);
            glyphFont = new Font(Theme.IconFont, 11.5f);
        }

        /// <summary>0 when collapsed, 1 when fully open (text fades with it).</summary>
        float Openness
        {
            get
            {
                float span = ExpandedWidth - CollapsedWidth;
                return span <= 0 ? 1f : Math.Max(0f, Math.Min(1f, (width.Value - CollapsedWidth) / span));
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            EnsureFonts();
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            // the page's gradient, shaded a little: the side menu and the page read as one window
            if (!Theme.Backdrop(g, this, Theme.Nav, ClientRectangle)) g.Clear(Theme.Nav);
            float open = Openness;

            // toggle: the plain Fizz glyph (white on Dark / OLED, ink on Light), no coloured box
            var tr = ToggleRect;
            if (hoverToggle) Ui.Fill(g, tr, Theme.NavHover, S(8));
            var gr = new RectangleF(tr.X + S(7), tr.Y + S(6), tr.Width - S(14), tr.Height - S(12));
            Surface.SidebarGlyph(g, gr, Theme.IsLight ? Theme.Text : Color.White);
            if (open > 0.05f)
            {
                using (var b = new SolidBrush(Color.FromArgb((int)(255 * open), Theme.Text)))
                {
                    var clip = new RectangleF(tr.Right + S(6), tr.Y, Math.Max(0, Width - tr.Right - S(10)), tr.Height);
                    var fmt = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.None, FormatFlags = StringFormatFlags.NoWrap };
                    g.DrawString("Fizz", titleFont, b, clip, fmt);
                    fmt.Dispose();
                }
            }

            // gliding active pill with its 3 px accent bar
            if (items.Count > 0)
            {
                var r0 = Row(0);
                float y = r0.Y + pill.Value * (S(RowDip) + S(RowGapDip));
                var pr = new RectangleF(r0.X, y, r0.Width, r0.Height);
                // a glass pill with a lit edge, and the accent bar glowing softly
                Ui.Fill(g, pr, Theme.NavSelected, S(7));
                Theme.Lit(g, pr, S(7));
                var bar = new RectangleF(pr.X + S(3), pr.Y + pr.Height * 0.28f, S(3), pr.Height * 0.44f);
                Theme.Halo(g, bar, S(1.5f), Theme.Accent, S(4), 90);
                Theme.AccentFill(g, bar, S(1.5f));
            }

            for (int i = 0; i < items.Count; i++)
            {
                var r = Row(i);
                bool sel = i == selected;
                if (i == hover && !sel) Ui.Fill(g, r, Theme.NavHover, S(7));
                var glyphBox = new Rectangle(r.X + (CollapsedWidth - S(12) - S(24)) / 2, r.Y, S(24), r.Height);
                Color gc = sel ? Theme.AccentText : Theme.Sub;
                if (Icons.Has(items[i].Glyph)) Icons.Draw(g, items[i].Glyph, glyphBox, gc, S(19));   // drawn: sharp at every scale
                else TextRenderer.DrawText(g, items[i].Glyph, glyphFont, glyphBox, gc, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                if (open > 0.05f)
                {
                    Color c = sel ? Theme.Text : Theme.Sub;
                    var textBox = new Rectangle(glyphBox.Right + S(10), r.Y, Math.Max(0, r.Right - glyphBox.Right - S(12)), r.Height);
                    TextRenderer.DrawText(g, items[i].Name, textFont, textBox, Theme.Mix(Theme.Solid(Theme.Nav), c, open),
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                }
            }

            // centred version at the bottom
            string ver = open > 0.5f ? "v" + Version : Version;
            var vr = new Rectangle(0, Height - S(30), Width, S(22));
            TextRenderer.DrawText(g, ver, versionFont, vr, Theme.Dim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

            using (var p = new Pen(Theme.Hairline)) g.DrawLine(p, Width - 1, 0, Width - 1, Height);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool onToggle = ToggleRect.Contains(e.Location);
            int h = onToggle ? -1 : HitRow(e.Location);
            if (h != hover || onToggle != hoverToggle) { hover = h; hoverToggle = onToggle; Invalidate(); }
            Cursor = onToggle || h >= 0 ? Cursors.Hand : Cursors.Default;
            string want = onToggle ? (collapsed ? "Expand sidebar" : "Collapse sidebar") : (h >= 0 && collapsed ? items[h].Name : null);
            if (want != tipShown)
            {
                tipShown = want;
                if (want == null) tip.Hide(this);
                else
                {
                    // beside the row it names (never under the cursor, where it covers the next row)
                    var r = onToggle ? ToggleRect : Row(h);
                    tip.Show(want, this, Width + S(6), r.Y + (r.Height - S(24)) / 2, 2500);
                }
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hover = -1; hoverToggle = false; tipShown = null;
            tip.Hide(this);
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            if (ToggleRect.Contains(e.Location))
            {
                SetCollapsed(!collapsed, true);
                tipShown = null; tip.Hide(this);
                var c = CollapsedChanged; if (c != null) c(collapsed);
                return;
            }
            int h = HitRow(e.Location);
            if (h < 0) return;
            Select(items[h].Name, true);
            var p = Picked; if (p != null) p(items[h].Name);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                tip.Dispose();
                if (textFont != null) textFont.Dispose();
                if (titleFont != null) titleFont.Dispose();
                if (versionFont != null) versionFont.Dispose();
                if (glyphFont != null) glyphFont.Dispose();
                textFont = titleFont = versionFont = glyphFont = null;
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>Fast page cross-fade: paints the old page over the new one and fades it out (about 140 ms).</summary>
    internal sealed class FadeCover : Control
    {
        Bitmap from, to;
        readonly TweenFloat t;
        public FadeCover(Bitmap from, Bitmap to)
        {
            this.from = from; this.to = to;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            t = new TweenFloat(this, 0f, 140, TweenFloat.CubicOut);
            t.Changed += () =>
            {
                Invalidate();
                if (t.Value >= 0.999f && !IsDisposed) BeginInvoke(new Action(Done));
            };
        }

        public void Run() { t.Start(1f); if (!Motion.Enabled) Done(); }

        void Done()
        {
            if (IsDisposed) return;
            var p = Parent;
            if (p != null) p.Controls.Remove(this);
            Dispose();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            if (to != null) g.DrawImageUnscaled(to, 0, 0);
            if (from == null) return;
            using (var ia = new System.Drawing.Imaging.ImageAttributes())
            {
                var cm = new System.Drawing.Imaging.ColorMatrix { Matrix33 = Math.Max(0f, 1f - t.Value) };
                ia.SetColorMatrix(cm);
                g.DrawImage(from, new Rectangle(0, 0, from.Width, from.Height), 0, 0, from.Width, from.Height, GraphicsUnit.Pixel, ia);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (from != null) { from.Dispose(); from = null; }
                if (to != null) { to.Dispose(); to = null; }
            }
            base.Dispose(disposing);
        }
    }
}
