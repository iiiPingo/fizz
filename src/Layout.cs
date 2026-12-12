using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Fizz
{
    /// <summary>
    /// One settings page: scrolls when the window is smaller than its content (dark native scrollbar), glides on the
    /// wheel with the same spring as the lists, and re-lays its cards out when the window is resized.
    /// </summary>
    internal sealed class ScrollPage : SPanel
    {
        SpringFloat glide;
        /// <summary>Called with the usable width whenever the page is resized (cards stretch to fit).</summary>
        public Action<int> Relayout;
        public float UiScale = 1f;

        public ScrollPage()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            AutoScroll = true;
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Ui.DarkScrollbars(this); }

        public int MaxScroll { get { return Math.Max(0, DisplayRectangle.Height - ClientSize.Height); } }

        /// <summary>Smooth pixel scrolling: each notch moves the target, the page glides there (instant when Smooth UI is off).</summary>
        public void Wheel(int delta)
        {
            int max = MaxScroll;
            if (max <= 0) return;
            int cur = -AutoScrollPosition.Y;
            if (glide == null)
            {
                glide = new SpringFloat(this, cur, 0.2f);
                glide.Changed += () =>
                {
                    if (IsDisposed) return;
                    int y = Math.Max(0, Math.Min(MaxScroll, (int)Math.Round(glide.Value)));
                    if (y != -AutoScrollPosition.Y) AutoScrollPosition = new Point(-AutoScrollPosition.X, y);
                };
            }
            if (!glide.Active) glide.Jump(cur);
            float step = WheelStep(UiScale) * delta / 120f;
            glide.SetTarget(Math.Max(0, Math.Min(max, glide.Target - step)));
        }

        /// <summary>Pixels per wheel notch: about three 16px lines at 100%, following Windows' "lines per notch".</summary>
        internal static float WheelStep(float scale)
        {
            int lines = SystemInformation.MouseWheelScrollLines;
            if (lines <= 0) lines = 3;
            return Math.Min(lines, 12) * 18f * Math.Max(0.5f, scale);
        }

        protected override void OnMouseWheel(MouseEventArgs e) { Wheel(e.Delta); }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            var r = Relayout;
            if (r != null) r(ClientSize.Width);
        }
    }

    /// <summary>
    /// Flat matte card: a rounded Card-coloured block with an optional title and one-line subtitle, crisp 1px edge and
    /// optional hairline row dividers. Child controls blend in because the card's BackColor is the card colour.
    /// </summary>
    internal sealed class MatteCard : Panel
    {
        readonly float k;
        public string Title, Subtitle;
        public Font TitleFont, SubFont;
        /// <summary>Height the card's rows need (side-by-side cards are stretched to the tallest, then restored).</summary>
        public int NaturalHeight;
        /// <summary>Y positions (in card pixels) of hairlines between rows.</summary>
        public readonly List<int> Dividers = new List<int>();

        public MatteCard(float scale)
        {
            k = scale <= 0 ? 1f : scale;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Card;
            ForeColor = Theme.Text;
        }

        int S(float v) { return (int)Math.Round(v * k); }

        public int Pad { get { return S(16); } }
        public float Radius { get { return 10f * k; } }

        /// <summary>Where the first row starts (under the title and subtitle).</summary>
        public int ContentTop
        {
            get
            {
                if (string.IsNullOrEmpty(Title)) return Pad;
                return Pad + HeaderHeight + S(12);
            }
        }

        int HeaderHeight
        {
            get
            {
                int h = TitleFont != null ? TitleFont.Height : S(20);
                if (!string.IsNullOrEmpty(Subtitle)) h += S(4) + (SubFont != null ? SubFont.Height : S(16));
                return h;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            // a drawing error must never turn the card into a red X for good: log it and try again next paint
            try { PaintCard(e); }
            catch (Exception ex) { Log.Throttled("paint-MatteCard", "MatteCard paint: " + ex.Message, 300); }
        }

        void PaintCard(PaintEventArgs e)
        {
            var g = e.Graphics;
            Ui.ParentBg(g, this);
            var st = Ui.Smooth(g);
            var r = Ui.StrokeRect(Width, Height);
            // glass over the page's gradient, with a lit top edge (the premium look)
            Ui.Fill(g, r, Theme.Card, Radius);
            Theme.Lit(g, r, Radius);
            g.Restore(st);
            if (Dividers.Count > 0)
            {
                using (var pen = new Pen(Theme.Hairline))
                    foreach (int y in Dividers) g.DrawLine(pen, Pad, y, Width - Pad, y);
            }
            if (!string.IsNullOrEmpty(Title))
            {
                var f = TitleFont ?? Font;
                TextRenderer.DrawText(g, Title, f, new Rectangle(Pad, Pad, Width - 2 * Pad, f.Height), Theme.Text,
                    TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                if (!string.IsNullOrEmpty(Subtitle))
                {
                    var sf = SubFont ?? Font;
                    TextRenderer.DrawText(g, Subtitle, sf, new Rectangle(Pad, Pad + f.Height + S(4), Width - 2 * Pad, sf.Height), Theme.Sub,
                        TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                }
            }
        }
    }

    /// <summary>A clickable mini preview of one theme (OLED, Dark or Light) for the Appearance page.</summary>
    internal sealed class ThemeCard : Control
    {
        readonly Palette pal;
        readonly float k;
        readonly TweenFloat hot;
        public bool Selected;
        public event Action Picked;

        public ThemeCard(Palette pal, string name, float scale)
        {
            this.pal = pal;
            k = scale <= 0 ? 1f : scale;
            Text = name;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
            hot = new TweenFloat(this, 0f, 140);
            hot.Changed += Invalidate;
        }

        public Palette Palette { get { return pal; } }

        float S(float v) { return v * k; }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hot.Start(1f); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot.Start(0f); }
        protected override void OnClick(EventArgs e) { base.OnClick(e); var h = Picked; if (h != null && !Selected) h(); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) OnClick(EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            // a drawing error must never turn the card into a red X for good: log it and try again next paint
            try { PaintCard(e); }
            catch (Exception ex) { Log.Throttled("paint-ThemeCard", "ThemeCard paint: " + ex.Message, 300); }
        }

        void PaintCard(PaintEventArgs e)
        {
            var g = e.Graphics;
            Ui.ParentBg(g, this);
            var st = Ui.Smooth(g);
            float labelH = Font.Height + S(10);
            var outer = Ui.StrokeRect(Width, Height);
            Color edge = Selected ? Theme.Accent : Theme.Mix(Theme.Border, Theme.EdgeHover, hot.Value);
            Ui.Fill(g, outer, Theme.Mix(Theme.ControlBg, Theme.ControlHover, Selected ? 0f : hot.Value * 0.6f), S(10));
            if (Selected) Theme.Halo(g, outer, S(10), Theme.Accent, S(5), 70);
            Ui.Stroke(g, outer, edge, S(10), Selected ? 2f : 1f);

            // the mini window: side menu, a card with two text lines, an accent switch
            var win = new RectangleF(S(10) + 0.5f, S(10) + 0.5f, Width - S(20) - 1, Height - labelH - S(14));
            if (win.Width > 4 && win.Height > 4)
            {
                // that theme's own gradient page, shaded side menu and glass card (solid colours: this is another palette)
                using (var path = Ui.Round(win, S(6)))
                using (var b = new LinearGradientBrush(new RectangleF(win.X, win.Y - 1, win.Width, win.Height + 2), pal.CanvasTop, pal.CanvasBottom, 90f))
                    g.FillPath(b, path);
                Ui.Stroke(g, win, Palette.Over(pal.CanvasTop, pal.Hairline), S(6));
                var nav = new RectangleF(win.X + 1, win.Y + 1, win.Width * 0.24f, win.Height - 2);
                using (var b = new SolidBrush(pal.NavShade)) g.FillRectangle(b, nav.X + S(2), nav.Y + S(2), nav.Width - S(2), nav.Height - S(4));
                var card = new RectangleF(nav.Right + S(8), win.Y + S(8), win.Right - nav.Right - S(16), win.Height - S(16));
                if (card.Width > 8 && card.Height > 8)
                {
                    Ui.Fill(g, card, Palette.Over(pal.Bg, pal.GCard), S(4));
                    Ui.Stroke(g, card, Palette.Over(pal.Bg, pal.Hairline), S(4));
                    float lh = Math.Max(2f, S(4));
                    Ui.Fill(g, new RectangleF(card.X + S(8), card.Y + S(8), card.Width * 0.55f, lh), pal.Text, lh / 2);
                    Ui.Fill(g, new RectangleF(card.X + S(8), card.Y + S(8) + lh * 2.2f, card.Width * 0.38f, lh), pal.Sub, lh / 2);
                    float th = S(10), tw = S(18);
                    Theme.AccentFill(g, new RectangleF(card.Right - tw - S(8), card.Bottom - th - S(8), tw, th), th / 2);
                }
            }
            g.Restore(st);
            var lr = new Rectangle(S96i(12), Height - (int)labelH, Width - S96i(24), (int)labelH - S96i(4));
            TextRenderer.DrawText(g, Text, Font, lr, Selected ? Theme.Text : Theme.Sub,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if (Selected)
            {
                // a small check dot on the right of the name
                float d = S(8);
                using (var b = new SolidBrush(Theme.Accent)) { Ui.Smooth(g); g.FillEllipse(b, Width - S(14) - d, lr.Y + (lr.Height - d) / 2f, d, d); }
            }
        }

        int S96i(float v) { return (int)Math.Round(v * k); }
    }

    /// <summary>In-window zoom shortcuts (Ctrl+= / Ctrl+- / Ctrl+0 and their number-pad twins).</summary>
    internal static class ZoomKeys
    {
        /// <summary>+1 zoom in, -1 zoom out, 0 reset to 100%, null when <paramref name="keyData"/> is not a zoom shortcut.</summary>
        public static int? Command(Keys keyData)
        {
            Keys mods = keyData & Keys.Modifiers, key = keyData & Keys.KeyCode;
            if ((mods & Keys.Control) == 0 || (mods & Keys.Alt) != 0) return null;
            bool shift = (mods & Keys.Shift) != 0;
            switch (key)
            {
                case Keys.Oemplus: case Keys.Add: return 1;          // Ctrl+= (and Ctrl+Shift+= which types "+")
                case Keys.OemMinus: case Keys.Subtract: return shift ? (int?)null : -1;
                case Keys.D0: case Keys.NumPad0: return shift ? (int?)null : 0;
            }
            return null;
        }

        /// <summary>The zoom after <paramref name="command"/> (from <see cref="Command"/>) is applied to <paramref name="percent"/>.</summary>
        public static int Apply(int percent, int command)
        {
            return command == 0 ? Theme.ZoomDefault : Theme.StepZoom(percent, command);
        }
    }

    /// <summary>
    /// Mouse wheel routing for the settings window while it is active: Ctrl+wheel zooms the UI, otherwise the wheel goes
    /// to the list under the pointer (when it can scroll) or glides the page under the pointer.
    /// </summary>
    internal sealed class WheelRouter : IMessageFilter
    {
        const int WM_MOUSEWHEEL = 0x020A, MK_CONTROL = 0x0008;
        readonly Form form;
        readonly Action<int> zoom;

        public WheelRouter(Form form, Action<int> zoom) { this.form = form; this.zoom = zoom; }

        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != WM_MOUSEWHEEL || form.IsDisposed || !form.Visible) return false;
            try
            {
                long wp = m.WParam.ToInt64(), lp = m.LParam.ToInt64();
                int delta = (short)((wp >> 16) & 0xFFFF);
                var pt = new Native.POINT((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF));
                var hit = Control.FromChildHandle(Native.WindowFromPoint(pt));
                if (hit == null || hit.FindForm() != form) return false;
                if ((wp & MK_CONTROL) != 0) { zoom(delta > 0 ? 1 : -1); return true; }
                for (var c = hit; c != null; c = c.Parent)
                {
                    if (TakesWheel(c))
                    {
                        if (c.Handle != m.HWnd) Native.SendMessage(c.Handle, m.Msg, m.WParam, m.LParam);
                        else return false;
                        return true;
                    }
                    var page = c as ScrollPage;
                    if (page != null) { page.Wheel(delta); return true; }
                }
            }
            catch (Exception ex) { Log.Error("WheelRouter", ex); }
            return false;
        }

        /// <summary>Controls that use the wheel themselves: lists that can scroll, the session views, a focused slider.</summary>
        static bool TakesWheel(Control c)
        {
            var list = c as ListBox;
            if (list != null) return list.Items.Count * Math.Max(1, list.ItemHeight) > list.ClientSize.Height;
            if (c is SessionList || c is SessionDetail) return true;
            if (c is Slider || c is NumericUpDown) return c.Focused;
            if (c is TextBoxBase) return ((TextBoxBase)c).Multiline;
            return false;
        }
    }
}
