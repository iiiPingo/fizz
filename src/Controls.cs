using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Fizz
{
    internal static class Ui
    {
        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            if (d < 1) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        /// <summary>Anti-aliased, half-pixel-correct drawing: with this, a 1px stroke on x.5 lands on exactly one pixel row.</summary>
        public static GraphicsState Smooth(Graphics g)
        {
            var st = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            return st;
        }

        /// <summary>The rectangle a 1px border should be stroked on inside a <paramref name="w"/> x <paramref name="h"/> control.</summary>
        public static RectangleF StrokeRect(int w, int h) { return new RectangleF(0.5f, 0.5f, Math.Max(0, w - 1), Math.Max(0, h - 1)); }

        /// <summary><paramref name="r"/> moved in by <paramref name="by"/> on every side (keeps a rounded outline off the control's edge).</summary>
        public static RectangleF Inset(RectangleF r, float by) { return new RectangleF(r.X + by, r.Y + by, Math.Max(0, r.Width - 2 * by), Math.Max(0, r.Height - 2 * by)); }

        public static void Fill(Graphics g, RectangleF r, Color c, float rad)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            if (c.A == 0) return;
            // a surface stand-in (Card, ControlBg...) fills as its glass
            using (var p = Round(r, rad)) using (var b = new SolidBrush(Theme.Glass(c))) g.FillPath(b, p);
        }

        public static void Stroke(Graphics g, RectangleF r, Color c, float rad, float w = 1f)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            using (var p = Round(r, rad)) using (var pen = new Pen(c, w)) g.DrawPath(pen, p);
        }

        /// <summary>A switch or slider knob: a solid disc with a soft shadow under it.</summary>
        public static void Knob(Graphics g, RectangleF r, Color c)
        {
            var st = Smooth(g);
            using (var sh = new SolidBrush(Color.FromArgb(Theme.IsLight ? 40 : 90, 0, 0, 0))) g.FillEllipse(sh, r.X, r.Y + Math.Max(1f, r.Height * 0.08f), r.Width, r.Height);
            using (var b = new SolidBrush(c)) g.FillEllipse(b, r);
            g.Restore(st);
        }

        /// <summary>Paints what the control sits on (the page's gradient, a card's glass or a plain colour), so rounded corners blend in.</summary>
        public static void ParentBg(Graphics g, Control c) { Theme.BehindControl(g, c); }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        /// <summary>Title bar that follows the theme (dark caption buttons on Dark / OLED, light on Light), Windows 11 caption colour.</summary>
        public static void DarkTitleBar(Form f)
        {
            try
            {
                int on = Theme.IsLight ? 0 : 1;
                if (DwmSetWindowAttribute(f.Handle, 20, ref on, 4) != 0) DwmSetWindowAttribute(f.Handle, 19, ref on, 4); // DWMWA_USE_IMMERSIVE_DARK_MODE
                // the caption is the top of the page's gradient, so title bar and page read as one surface
                int caption = Theme.ColorRef(Theme.P.CanvasTop);
                DwmSetWindowAttribute(f.Handle, 35, ref caption, 4); // DWMWA_CAPTION_COLOR (Win11)
                // a faint outline so a dark window's edge shows (like Discord)
                int border = Theme.ColorRef(Palette.Over(Theme.P.CanvasTop, Theme.Hairline));
                DwmSetWindowAttribute(f.Handle, 34, ref border, 4); // DWMWA_BORDER_COLOR
                int text = Theme.IsLight ? Theme.ColorRef(Theme.Text) : unchecked((int)0xFFFFFFFF);
                DwmSetWindowAttribute(f.Handle, 36, ref text, 4); // DWMWA_TEXT_COLOR: dark on Light, default otherwise
            }
            catch { }
        }

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr hwnd, string app, string idList);

        /// <summary>Windows 10/11 dark scrollbars for a native control (best effort).</summary>
        public static void DarkScrollbars(Control c)
        {
            try { SetWindowTheme(c.Handle, Theme.IsLight ? "Explorer" : "DarkMode_Explorer", null); } catch { }
        }

        /// <summary>Dark, owner-drawn combo box (closed box and dropdown list).</summary>
        public static void StyleCombo(ComboBox c)
        {
            c.DrawMode = DrawMode.OwnerDrawFixed;
            c.FlatStyle = FlatStyle.Flat;
            c.BackColor = Theme.ControlBg;
            c.ForeColor = Theme.Text;
            c.DrawItem += (s, e) =>
            {
                if (e.Index < 0) return;
                bool sel = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
                using (var b = new SolidBrush(sel ? Theme.Selected : Theme.ControlBg)) e.Graphics.FillRectangle(b, e.Bounds);
                var r = new Rectangle(e.Bounds.X + 6, e.Bounds.Y, e.Bounds.Width - 6, e.Bounds.Height);
                TextRenderer.DrawText(e.Graphics, Convert.ToString(c.Items[e.Index]), c.Font, r, c.Enabled ? Theme.Text : Theme.Dim,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            };
        }
    }

    /// <summary>Rounded flat matte button (fill eases between rest, hover and press; no gradients).</summary>
    internal class RoundButton : Button
    {
        bool hover, down;
        public bool Selected;     // nav buttons: accent bar + highlight
        public bool NavStyle;
        public Color HoverColor = Theme.ControlHover;   // read when the button is made (the settings window is rebuilt on a theme change)
        public string Glyph;          // optional Segoe Fluent Icons glyph (nav buttons, arrow buttons)
        public bool Flat;             // no outline or fill until hovered (the − / + inside number boxes, the x on shortcut rows)
        public char Sign;             // '-', '+' or 'x': drawn as lines, exactly centred (font glyphs sit off-centre)
        public bool Primary;          // accent-filled main action (auto-contrast text)
        public bool Borderless;       // no 1px outline (buttons that sit inside another control)
        Font glyphFont;
        SpringFloat press;            // tactile press bounce: 1 = resting, ~0.95 = pressed
        TweenFloat hot;               // 0 = resting fill, 1 = hover fill (eases, so hover never snaps)

        public RoundButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            BackColor = Theme.ControlBg;
            ForeColor = Theme.Text;
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Hot(1f); Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = down = false; Hot(0f); Press(1f); Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; if (e.Button == MouseButtons.Left) Press(0.95f); Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Press(1f); Invalidate(); base.OnMouseUp(e); }

        void Hot(float target)
        {
            if (hot == null)
            {
                if (target == 0f) return;
                hot = new TweenFloat(this, 0f, 140, TweenFloat.CubicOut);
                hot.Changed += Invalidate;
            }
            hot.Start(target);
        }

        void Press(float target)
        {
            if (NavStyle || Flat) return;
            if (press == null)
            {
                if (target == 1f) return;
                press = new SpringFloat(this, 1f, 0.16f);
                press.Changed += Invalidate;
            }
            press.SetTarget(target);
        }

        float PressScale { get { return press == null ? 1f : press.Value; } }
        float HotT { get { return hot == null ? (hover ? 1f : 0f) : Math.Max(0f, Math.Min(1f, hot.Value)); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Ui.ParentBg(g, this);
            Ui.Smooth(g);
            var r = Ui.StrokeRect(Width, Height);
            float ps = PressScale;
            if (ps < 0.999f) r.Inflate(-(1 - ps) * Width / 2f, -(1 - ps) * Height / 2f);
            float rad = Math.Min(8f * Height / 32f + 1, Height * 0.3f);
            float t = HotT;
            Color navBg = Parent != null ? Parent.BackColor : Theme.Nav;
            if (Flat)
            {
                if (t > 0.01f || down)
                    Ui.Fill(g, Ui.Inset(new RectangleF(0, 0, Width, Height), 2), down ? Theme.Selected : Theme.Mix(Theme.Bg, Theme.ControlHover, t), Math.Min(6, Height * 0.25f));
            }
            else if (Primary && !Enabled)
            {
                // not available yet: plain glass with dim text, so it never reads as a pressable accent button
                Ui.Fill(g, r, Theme.ControlBg, rad);
                Theme.Lit(g, r, rad);
            }
            else if (Primary)
            {
                // the juice: the accent as a gradient with a lit rim, a soft glow while hovered
                Color acc = Theme.Accent;
                if (t > 0.01f && Enabled && !down) Theme.Halo(g, r, rad, acc, Math.Max(2f, Height * 0.12f), (int)(70 * t));
                Theme.AccentFill(g, r, rad, down ? 0f : t, 255, down ? Surface.PrimaryFill(acc, false, true) : acc);
            }
            else if (NavStyle)
            {
                rad = Height * 0.18f;
                Color fill = Selected ? Theme.NavSelected : Theme.Mix(navBg, Theme.NavHover, t);
                Ui.Fill(g, r, fill, rad);
                if (Selected && !Theme.Hairline.IsEmpty) Ui.Stroke(g, r, Theme.Hairline, rad);
            }
            else
            {
                Color fill = down ? Theme.Selected : Theme.Mix(BackColor, HoverColor, t);
                Ui.Fill(g, r, fill, rad);
                if (!Borderless)
                {
                    // raised glass: a lit top edge, a clearer outline while hovered
                    if (Theme.IsSurface(BackColor)) Theme.Lit(g, r, rad); else Ui.Stroke(g, r, Theme.Border, rad);
                    if (t > 0.01f) Ui.Stroke(g, r, Color.FromArgb((int)(Theme.EdgeHover.A * t * 0.7f), Theme.EdgeHover), rad);
                }
            }
            if (NavStyle && Selected)
                Ui.Fill(g, new RectangleF(2, Height * 0.3f, 3, Height * 0.4f), Theme.Accent, 1.5f);
            Color fg = !Enabled ? Theme.Dim : NavStyle && Selected ? Theme.Text : Primary ? Theme.OnColor(Theme.Accent) : ForeColor;
            if (Sign == '-' || Sign == '+' || Sign == 'x')
            {
                float cx = Width / 2f, cy = Height / 2f, k = (float)Math.Round(Math.Max(4f, Height * 0.2f));
                using (var p = new Pen(fg, Math.Max(1.5f, Height / 18f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    if (Sign == 'x')
                    {
                        float d = k * 0.72f;
                        g.DrawLine(p, cx - d, cy - d, cx + d, cy + d);
                        g.DrawLine(p, cx - d, cy + d, cx + d, cy - d);
                    }
                    else
                    {
                        g.DrawLine(p, cx - k, cy, cx + k, cy);
                        if (Sign == '+') g.DrawLine(p, cx, cy - k, cx, cy + k);
                    }
                }
                return;
            }
            int textX = NavStyle ? (int)(Height * 0.42f) : 0;
            if (!string.IsNullOrEmpty(Glyph))
            {
                float gs = Math.Max(8f, Font.SizeInPoints * (NavStyle ? 1.1f : 1f));
                var gr = NavStyle ? new Rectangle(textX, 0, (int)(Height * 0.6f), Height) : string.IsNullOrEmpty(Text) ? ClientRectangle : new Rectangle(0, 0, Height, Height);
                Color gc = !Enabled ? Theme.Dim : NavStyle && Selected ? Theme.AccentText : fg;
                if (Icons.Has(Glyph)) Icons.Draw(g, Glyph, gr, gc, gs * g.DpiY / 72f * 1.25f);   // drawn: sharp at any size
                else
                {
                    if (glyphFont == null || Math.Abs(glyphFont.SizeInPoints - gs) > 0.01f) { if (glyphFont != null) glyphFont.Dispose(); glyphFont = new Font(Theme.IconFont, gs); }
                    TextRenderer.DrawText(g, Glyph, glyphFont, gr, gc, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
                if (NavStyle) textX += (int)(Height * 0.6f) + (int)(Height * 0.2f);
            }
            if (string.IsNullOrEmpty(Text)) return;
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | (NavStyle ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter);
            var tr = NavStyle ? new Rectangle(textX, 0, Width - textX, Height) : new Rectangle(4, 0, Width - 8, Height);
            TextRenderer.DrawText(g, Text, Font, tr, fg, flags);
        }

        /// <summary>Width that fits the text with comfortable side padding.</summary>
        public int FitWidth(int minWidth)
        {
            int w = TextRenderer.MeasureText(Text ?? "", Font).Width + Height + (string.IsNullOrEmpty(Glyph) ? 0 : Height);
            return Math.Max(minWidth, w);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && glyphFont != null) { glyphFont.Dispose(); glyphFont = null; }
            base.Dispose(disposing);
        }
    }

    /// <summary>On/off switch that replaces checkboxes (same Checked / CheckedChanged API).</summary>
    internal sealed class Toggle : CheckBox
    {
        public Toggle()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            AutoSize = false;
            Cursor = Cursors.Hand;
        }

        public void FitWidth(int height)
        {
            Height = height;
            Width = (int)(height * 1.9f) + 12 + TextRenderer.MeasureText(Text ?? "", Font).Width + 6;
        }

        TweenFloat knob; // 0 = off, 1 = on (slides)

        float KnobPos { get { return knob == null ? (Checked ? 1f : 0f) : knob.Value; } }

        protected override void OnCheckedChanged(EventArgs e)
        {
            if (knob == null) { knob = new TweenFloat(this, Checked ? 0f : 1f, 160, TweenFloat.CubicOut); knob.Changed += Invalidate; }
            if (IsHandleCreated && Visible) knob.Start(Checked ? 1f : 0f); else { knob.Start(Checked ? 1f : 0f); knob.Snap(); }
            Invalidate();
            base.OnCheckedChanged(e);
        }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Ui.ParentBg(g, this);
            Ui.Smooth(g);
            float h = (float)Math.Round(Height * 0.62f), w = (float)Math.Round(h * 1.8f), y = (float)Math.Round((Height - h) / 2f) + 0.5f;
            var track = new RectangleF(1.5f, y, w, h - 1);
            Color on = Enabled ? Theme.Accent : Theme.AccentDark;
            float t = Math.Max(0f, Math.Min(1f, KnobPos));
            // off: a sunken well; on: the accent fills it in (fades with the knob's slide)
            Theme.Well(g, track, track.Height / 2, 1f);
            if (t < 0.99f) Ui.Stroke(g, track, Color.FromArgb((int)(Theme.Edge.A * (1 - t)), Theme.Edge), track.Height / 2); // off: still reads as a switch
            if (t > 0.01f) Theme.AccentFill(g, track, track.Height / 2, 0f, (int)(255 * t), on);
            float k = track.Height - 6, kx = track.X + 3 + (track.Width - k - 6) * t;
            Ui.Knob(g, new RectangleF(kx, track.Y + 3, k, k), Theme.Mix(Theme.Sub, Theme.OnColor(on), t));
            var tr = new Rectangle((int)(w + 12), 0, Width - (int)(w + 12), Height);
            TextRenderer.DrawText(g, Text, Font, tr, Enabled ? Theme.Text : Theme.Dim, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>Flat slider (drop-in for the TrackBar members Fizz uses).</summary>
    internal sealed class Slider : Control
    {
        int min, max = 100, val;
        bool drag, hover;
        public event EventHandler ValueChanged;

        public Slider()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        public int Minimum { get { return min; } set { min = value; Value = val; } }
        public int Maximum { get { return max; } set { max = value; Value = val; } }
        public int Value
        {
            get { return val; }
            set
            {
                int v = Math.Max(min, Math.Min(max, value));
                if (v == val) return;
                val = v;
                Invalidate();
                var h = ValueChanged; if (h != null) h(this, EventArgs.Empty);
            }
        }

        float Pad { get { return Height * 0.32f; } }

        void SetFromX(int x)
        {
            float t = (x - Pad) / Math.Max(1f, Width - 2 * Pad);
            Value = min + (int)Math.Round(Math.Max(0, Math.Min(1, t)) * (max - min));
        }

        protected override void OnMouseDown(MouseEventArgs e) { Focus(); drag = true; SetFromX(e.X); base.OnMouseDown(e); }
        protected override void OnMouseMove(MouseEventArgs e) { if (drag) SetFromX(e.X); base.OnMouseMove(e); }
        protected override void OnMouseUp(MouseEventArgs e) { drag = false; base.OnMouseUp(e); }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnMouseWheel(MouseEventArgs e) { Value += e.Delta > 0 ? 1 : -1; base.OnMouseWheel(e); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Down) Value--;
            else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Up) Value++;
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Ui.ParentBg(g, this);
            Ui.Smooth(g);
            float pad = Pad, th = Math.Max(4f, (float)Math.Round(Height * 0.16f)), cy = (float)Math.Round(Height / 2f);
            float t = max > min ? (val - min) / (float)(max - min) : 0;
            float x = pad + t * (Width - 2 * pad);
            Theme.Well(g, new RectangleF(pad, cy - th / 2, Width - 2 * pad, th), th / 2, 1f);
            if (x - pad > 0.5f) Theme.AccentFill(g, new RectangleF(pad, cy - th / 2, Math.Max(th, x - pad), th), th / 2);
            float r = (float)Math.Round(Height * (hover || drag ? 0.3f : 0.26f));
            if (hover || drag || FocusRing.Show(this)) Theme.Halo(g, new RectangleF(x - r, cy - r, r * 2, r * 2), r, Theme.Accent, r * 0.5f, 60);
            Ui.Knob(g, new RectangleF(x - r, cy - r, r * 2, r * 2), Theme.IsLight ? Color.White : Theme.Text);
            Ui.Smooth(g);
            using (var p = new Pen(Theme.Accent, Math.Max(2f, r * 0.2f))) g.DrawEllipse(p, x - r + 1, cy - r + 1, r * 2 - 2, r * 2 - 2);
        }
    }
}

namespace Fizz
{
    /// <summary>
    /// Accent picker, same as Minibar's: the family colours plus a last circle that opens a custom colour
    /// (shows "+" until a custom colour is picked, then that colour).
    /// </summary>
    internal sealed class SwatchRow : Control
    {
        Color value = Theme.Accent;
        int hover = -1, grown = -1;
        Font iconFont;
        SpringFloat grow; // hover-scaling swatch
        public event EventHandler Picked;

        public SwatchRow()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }

        public Color Value
        {
            get { return value; }
            set { this.value = Color.FromArgb(255, value.R, value.G, value.B); Invalidate(); }
        }

        public int Count { get { return Theme.Swatches.Length + 1; } }
        int CustomIndex { get { return Theme.Swatches.Length; } }
        bool IsPreset { get { return Array.Exists(Theme.Swatches, p => p.ToArgb() == value.ToArgb()); } }
        /// <summary>Space between circles, so the row breathes.</summary>
        public int Gap;
        Rectangle Cell(int i) { return new Rectangle(i * (Height + Gap), 0, Height, Height); }
        int Hit(Point p) { for (int i = 0; i < Count; i++) if (Cell(i).Contains(p)) return i; return -1; }

        /// <summary>Width that fits every circle at the current height.</summary>
        public int PreferredWidth { get { return Count * Height + (Count - 1) * Gap; } }

        static void Disc(Graphics g, PointF c, float r, Color col)
        {
            using (var b = new SolidBrush(col)) g.FillEllipse(b, c.X - r, c.Y - r, 2 * r, 2 * r);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Ui.ParentBg(g, this);
            Ui.Smooth(g);
            float k = Height / 36f;
            for (int i = 0; i < Count; i++)
            {
                var c = Cell(i);
                var center = new PointF(c.X + c.Width / 2f, c.Y + c.Height / 2f);
                bool custom = i == CustomIndex;
                Color col = custom ? (IsPreset ? Theme.ControlHover : value) : Theme.Swatches[i];
                bool sel = custom ? !IsPreset : Theme.Swatches[i].ToArgb() == value.ToArgb();
                float big = i == grown && grow != null ? 1f + 0.14f * grow.Value : 1f;
                // the ring is a stroke with a clear gap inside it, so the gradient and glass show through (no solid cut-out)
                if (sel || i == hover)
                {
                    float ring = 14 * k * Math.Min(big, 1.06f), pw = Math.Max(1.5f, 2f * k);
                    if (sel) Theme.Halo(g, new RectangleF(center.X - ring, center.Y - ring, ring * 2, ring * 2), ring, col, 3f * k, 60);
                    using (var pen = new Pen(sel ? Theme.Text : Theme.EdgeHover, pw)) g.DrawEllipse(pen, center.X - ring, center.Y - ring, ring * 2, ring * 2);
                }
                if (custom && IsPreset)
                {
                    float rr = 11 * k * big;
                    Ui.Fill(g, new RectangleF(center.X - rr, center.Y - rr, rr * 2, rr * 2), Theme.ControlHover, rr);
                    Icons.Draw(g, Icons.Add, c, Theme.Sub, 15f * k);
                }
                else
                {
                    var dr = new RectangleF(center.X - 11 * k * big, center.Y - 11 * k * big, 22 * k * big, 22 * k * big);
                    // a little depth: lighter at the top, a faint lit rim
                    using (var path = Ui.Round(dr, dr.Width / 2))
                    using (var lb = new LinearGradientBrush(new RectangleF(dr.X, dr.Y - 1, dr.Width, dr.Height + 2), Theme.Mix(col, Color.White, 0.16f), Theme.Mix(col, Color.Black, 0.08f), 90f))
                        g.FillPath(lb, path);
                    Ui.Stroke(g, dr, Color.FromArgb(60, 255, 255, 255), dr.Width / 2);
                }
            }
        }

        void Hover(int h)
        {
            if (h == hover) return;
            hover = h;
            if (grow == null) { grow = new SpringFloat(this, 0f, 0.14f); grow.Changed += Invalidate; }
            if (h >= 0) { grown = h; grow.Jump(0f); grow.SetTarget(1f); }
            else grow.SetTarget(0f);
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); Hover(Hit(e.Location)); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Hover(-1); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            int h = Hit(e.Location);
            if (h < 0 || e.Button != MouseButtons.Left) return;
            if (h < CustomIndex) { Value = Theme.Swatches[h]; Fire(); return; }
            // our own dark colour picker (never the white Windows colour dialog)
            using (var dlg = new ColorPickerForm(value))
            {
                if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;
                Value = dlg.Value;
                Fire();
            }
        }

        void Fire() { var p = Picked; if (p != null) p(this, EventArgs.Empty); }

        protected override void Dispose(bool disposing)
        {
            if (disposing && iconFont != null) { iconFont.Dispose(); iconFont = null; }
            base.Dispose(disposing);
        }
    }

    /// <summary>Dark | OLED | Light: a segmented picker, same as Minibar's (one rounded track, the chosen part raised).</summary>
    internal sealed class Segmented : Control
    {
        public readonly string[] Items;
        int index, hover = -1;
        SpringFloat glide; // where the raised part sits, in cells (glides between them)
        public event Action<int> Picked;

        public Segmented(params string[] items)
        {
            Items = items;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        public int Index
        {
            get { return index; }
            set
            {
                value = Math.Max(0, Math.Min(Items.Length - 1, value));
                if (index == value) return;
                index = value;
                if (glide == null) { glide = new SpringFloat(this, value, 0.2f); glide.Changed += Invalidate; }
                if (IsHandleCreated && Visible) glide.SetTarget(value); else glide.Jump(value);
                Invalidate();
            }
        }

        int Pad { get { return Math.Max(3, Height / 9); } }
        Rectangle Cell(int i)
        {
            int pad = Pad, w = (Width - pad * 2) / Items.Length;
            return new Rectangle(pad + i * w, pad, w, Height - pad * 2);
        }
        int Hit(Point pt) { for (int i = 0; i < Items.Length; i++) if (Cell(i).Contains(pt)) return i; return -1; }
        void Pick(int i)
        {
            if (i < 0 || i >= Items.Length) return;
            bool changed = i != index;
            Index = i;
            var h = Picked; if (changed && h != null) h(i);
        }

        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); int h = Hit(e.Location); if (h != hover) { hover = h; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); Focus(); if (e.Button == MouseButtons.Left) Pick(Hit(e.Location)); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Left) { Pick(index - 1); e.Handled = true; }
            else if (e.KeyCode == Keys.Right) { Pick(index + 1); e.Handled = true; }
        }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        /// <summary>Recessed track colour (darker than the card on OLED / Dark, a deeper sand on Light).</summary>
        public static Color TrackColor { get { return Theme.P.Well; } }
        public static Color PillColor { get { return Theme.IsLight ? Theme.Card : Theme.ControlHover; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Ui.ParentBg(g, this);
            Ui.Smooth(g);
            float rad = Math.Min(9, Height * 0.28f);
            var track = Ui.StrokeRect(Width, Height);
            Theme.Well(g, track, rad, 1f);
            if (FocusRing.Show(this)) Ui.Stroke(g, track, Theme.EdgeHover, rad); // keyboard only (see FocusRing)
            // the raised pill glides to the picked cell (flat fill, crisp 1px edge, no underline)
            float at = glide != null ? glide.Value : index;
            var c0 = Cell(0);
            var sc = new RectangleF(c0.X + at * c0.Width + 0.5f, c0.Y + 0.5f, c0.Width - 1, c0.Height - 1);
            for (int i = 0; i < Items.Length; i++)
                if (i == hover && i != index)
                {
                    var hc = Cell(i);
                    Ui.Fill(g, new RectangleF(hc.X + 0.5f, hc.Y + 0.5f, hc.Width - 1, hc.Height - 1), Theme.Mix(Theme.Bg, PillColor, Theme.IsLight ? 0.55f : 0.45f), rad - 2);
                }
            Ui.Fill(g, sc, PillColor, rad - 2);
            Theme.Lit(g, sc, rad - 2);
            for (int i = 0; i < Items.Length; i++)
            {
                var c = Cell(i);
                bool sel = i == index;
                TextRenderer.DrawText(g, Items[i], Font, c, sel ? Theme.Text : i == hover ? Theme.Text : Theme.Sub,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }
        }
    }

    /// <summary>Rounded card panel that hosts inputs/lists (paints its own rounded background).</summary>
    internal class RoundHost : Panel
    {
        public float Radius = 8;
        public Color Fill = Theme.ControlBg;
        public Color Edge = Theme.Border;
        /// <summary>A sunken input well (text boxes, lists): a faint inner shadow along the top instead of a lit edge.</summary>
        public bool Sunken;
        public RoundHost()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Ui.ParentBg(g, this);
            var r = Ui.StrokeRect(Width, Height);
            Ui.Fill(g, r, Fill, Radius);
            Ui.Stroke(g, r, Edge, Radius);
            if (Sunken && r.Height > 6)
            {
                var st = Ui.Smooth(g);
                var e2 = Ui.Inset(r, 1f);
                using (var path = Ui.Round(e2, Math.Max(0, Radius - 1)))
                using (var b = new LinearGradientBrush(new RectangleF(e2.X, e2.Y - 1, e2.Width, Math.Min(e2.Height, 10f) + 2), Color.FromArgb(Theme.IsLight ? 22 : 60, 0, 0, 0), Color.FromArgb(0, 0, 0, 0), 90f) { WrapMode = WrapMode.TileFlipX })
                using (var pen = new Pen(b, 1f))
                    g.DrawPath(pen, path);
                g.Restore(st);
            }
        }
    }

    /// <summary>Thin scroll thumb for a <see cref="ListBox"/> whose own (white) scrollbar is hidden.</summary>
    internal sealed class ScrollRail : Control
    {
        readonly ListBox list;
        bool drag, hot;
        int dragOffset;
        readonly TweenFloat fade;   // slim thumb fades in while you scroll or point at it, then fades out
        Timer hideTimer;
        public ScrollRail(ListBox list)
        {
            this.list = list;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            fade = new TweenFloat(this, 0.35f, 220);
            fade.Changed += Invalidate;
        }

        /// <summary>The list scrolled: show the thumb now, fade it out after a moment.</summary>
        public void Ping()
        {
            fade.Start(1f);
            if (hideTimer == null) { hideTimer = new Timer { Interval = 900 }; hideTimer.Tick += (s, e) => { hideTimer.Stop(); if (!hot && !drag) fade.Start(0.35f); }; }
            hideTimer.Stop(); hideTimer.Start();
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hot = true; fade.Start(1f); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = false; Ping(); }

        protected override void Dispose(bool disposing)
        {
            if (disposing && hideTimer != null) { hideTimer.Dispose(); hideTimer = null; }
            base.Dispose(disposing);
        }
        int Visible_ { get { return Math.Max(1, list.ClientSize.Height / Math.Max(1, list.ItemHeight)); } }
        bool Needed { get { return list.Items.Count > Visible_; } }
        RectangleF Thumb()
        {
            int n = list.Items.Count, vis = Visible_;
            float h = Math.Max(Height * vis / (float)Math.Max(1, n), 24);
            int maxTop = Math.Max(1, n - vis);
            float y = (Height - h) * Math.Min(1f, list.TopIndex / (float)maxTop);
            return new RectangleF(1, y, Width - 2, h);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Ui.ParentBg(g, this);
            Ui.Smooth(g);
            if (!Needed) return;
            var t = Thumb();
            int a = (int)(Theme.Thumb.A * Math.Max(0f, Math.Min(1f, fade.Value)));
            Ui.Fill(g, t, drag ? Theme.Accent : Color.FromArgb(a, Theme.Thumb), t.Width / 2);
        }
        void ScrollTo(int y)
        {
            int n = list.Items.Count, vis = Visible_;
            var t = Thumb();
            float span = Math.Max(1, Height - t.Height);
            int top = (int)Math.Round((y - dragOffset) / span * Math.Max(0, n - vis));
            list.TopIndex = Math.Max(0, Math.Min(Math.Max(0, n - vis), top));
            Invalidate();
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (!Needed) return;
            var t = Thumb();
            drag = true;
            dragOffset = t.Contains(e.Location) ? (int)(e.Y - t.Y) : (int)(t.Height / 2);
            ScrollTo(e.Y);
        }
        protected override void OnMouseMove(MouseEventArgs e) { if (drag) ScrollTo(e.Y); }
        protected override void OnMouseUp(MouseEventArgs e) { drag = false; Invalidate(); }
    }

    /// <summary>Dark dropdown (replaces ComboBox, whose arrow box stays white).</summary>
    internal sealed class DarkCombo : Control
    {
        public readonly List<object> Items = new List<object>();
        int index = -1;
        bool hover;
        public event EventHandler SelectedIndexChanged;
        public int ItemHeight { get; set; }

        public DarkCombo()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        public int SelectedIndex
        {
            get { return index; }
            set
            {
                if (value < -1 || value >= Items.Count) throw new ArgumentOutOfRangeException("value");
                if (value == index) return;
                index = value;
                Invalidate();
                var h = SelectedIndexChanged; if (h != null) h(this, EventArgs.Empty);
            }
        }

        public object SelectedItem
        {
            get { return index >= 0 && index < Items.Count ? Items[index] : null; }
            set
            {
                int i = -1;
                for (int k = 0; k < Items.Count; k++) if (Equals(Items[k], value)) { i = k; break; }
                SelectedIndex = i;
            }
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (!Enabled || Items.Count == 0) return;
            var m = new ContextMenuStrip { Renderer = new DarkMenuRenderer(), ShowImageMargin = false, ShowCheckMargin = true, Font = Font };
            DarkMenuRenderer.Prepare(m);
            int pad = m.Padding.Horizontal;
            for (int i = 0; i < Items.Count; i++)
            {
                int k = i;
                var it = new ToolStripMenuItem(Convert.ToString(Items[i])) { Checked = i == index, ForeColor = Theme.Text, AutoSize = false, Width = Math.Max(10, Width - pad), Height = (int)(Height * 1.02f) };
                it.Click += (s, a) => SelectedIndex = k;
                m.Items.Add(it);
            }
            m.Closed += (s, a) => BeginInvoke(new Action(m.Dispose));
            m.Show(this, new Point(0, Height + 4));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Ui.ParentBg(g, this);
            var r = Ui.StrokeRect(Width, Height);
            float rad = Math.Min(8f * Height / 32f + 1, Height * 0.3f);
            Ui.Fill(g, r, hover && Enabled ? Theme.ControlHover : Theme.ControlBg, rad);
            Theme.Lit(g, r, rad);
            if (hover && Enabled) Ui.Stroke(g, r, Color.FromArgb(Theme.EdgeHover.A * 7 / 10, Theme.EdgeHover), rad);
            int pad = (int)(Height * 0.35f);
            var tr = new Rectangle(pad, 0, Width - pad * 2 - Height / 2, Height);
            TextRenderer.DrawText(g, Convert.ToString(SelectedItem), Font, tr, Enabled ? Theme.Text : Theme.Dim, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            float cx = Width - pad - Height * 0.15f, cy = Height / 2f + 1, s = Height * 0.12f;
            using (var p = new Pen(Enabled ? Theme.Sub : Theme.Dim, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLines(p, new[] { new PointF(cx - s, cy - s / 2), new PointF(cx, cy + s / 2), new PointF(cx + s, cy - s / 2) });
        }
    }

    /// <summary>Dark number box with − / + (replaces NumericUpDown and its white spinner).</summary>
    internal sealed class DarkNum : RoundHost
    {
        readonly TextBox box = new TextBox();
        readonly RoundButton minus = new RoundButton(), plus = new RoundButton();
        decimal val, min, max = 100, inc = 1;
        int decimals;
        bool settingText;
        public event EventHandler ValueChanged;

        public DarkNum()
        {
            BackColor = Theme.Field; Fill = Theme.Field; Sunken = true;
            box.BorderStyle = BorderStyle.None;
            box.BackColor = Theme.Field;
            box.ForeColor = Theme.Text;
            box.TextAlign = HorizontalAlignment.Center;
            Edge = Theme.NumEdge;
            foreach (var b in new[] { minus, plus }) { b.BackColor = Theme.Field; b.ForeColor = Theme.Text; b.TabStop = false; b.Flat = true; }
            minus.Sign = '-'; plus.Sign = '+';
            minus.Click += (s, e) => Value -= inc;
            plus.Click += (s, e) => Value += inc;
            box.Leave += (s, e) => Commit();
            box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { Commit(); e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Up) { Value += inc; e.Handled = true; }
                else if (e.KeyCode == Keys.Down) { Value -= inc; e.Handled = true; }
            };
            box.MouseWheel += (s, e) => Value += e.Delta > 0 ? inc : -inc;
            Controls.Add(box); Controls.Add(minus); Controls.Add(plus);
            ShowText();
        }

        public decimal Minimum { get { return min; } set { min = value; Value = val; } }
        public decimal Maximum { get { return max; } set { max = value; Value = val; } }
        public decimal Increment { get { return inc; } set { inc = value; } }
        public int DecimalPlaces { get { return decimals; } set { decimals = value; ShowText(); } }
        public decimal Value
        {
            get { return val; }
            set
            {
                decimal v = Math.Max(min, Math.Min(max, Math.Round(value, decimals)));
                if (v == val) { ShowText(); return; }
                val = v;
                ShowText();
                var h = ValueChanged; if (h != null) h(this, EventArgs.Empty);
            }
        }

        void ShowText()
        {
            settingText = true;
            box.Text = val.ToString(decimals == 0 ? "0" : "0." + new string('#', decimals), System.Globalization.CultureInfo.CurrentCulture);
            settingText = false;
        }

        void Commit()
        {
            if (settingText) return;
            decimal d;
            if (decimal.TryParse(box.Text, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.CurrentCulture, out d) ||
                decimal.TryParse(box.Text, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out d)) Value = d;
            else ShowText();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int h = Height, bw = (int)(h * 0.9f);
            minus.SetBounds(1, 1, bw, h - 2);
            plus.SetBounds(Width - bw - 1, 1, bw, h - 2);
            box.SetBounds(bw + 4, (h - box.PreferredHeight) / 2 + 1, Width - 2 * bw - 8, box.PreferredHeight);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            // thin dividers between − | value | +
            int bw = (int)(Height * 0.9f) + 1, inset = Math.Max(5, Height / 5);
            using (var p = new Pen(Theme.NumDivider))
            {
                e.Graphics.DrawLine(p, bw, inset, bw, Height - inset - 1);
                e.Graphics.DrawLine(p, Width - bw - 1, inset, Width - bw - 1, Height - inset - 1);
            }
        }
    }
}
