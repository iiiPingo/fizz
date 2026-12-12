using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace Fizz
{
    // The premium look (same family look as Refill 2.0): every window's page is one deep gradient, lit by the accent in the
    // top right corner and by a partner colour in the bottom left, with a fine grain so the dark tones don't band. Cards,
    // buttons and pills are glass laid over it. The picture is made once per window size (in 64 px steps, so dragging a
    // window's edge doesn't rebuild it every pixel), theme and accent, then only copied: nothing runs while idle.
    // The overlay never uses any of this.
    internal static partial class Theme
    {
        /// <summary>A see-through fill for a surface stand-in (Card, ControlBg and the rest); any other colour as it is.</summary>
        public static Color Glass(Color c)
        {
            if (c.A != 255) return c;
            int v = c.ToArgb();
            var q = p;
            if (v == q.Card.ToArgb()) return q.GCard;
            if (v == q.CardHover.ToArgb()) return q.GCardHover;
            if (v == q.ControlBg.ToArgb()) return q.GControl;
            if (v == q.ControlHover.ToArgb()) return q.GControlHover;
            if (v == q.Hover.ToArgb()) return q.GHover;
            if (v == q.Selected.ToArgb()) return q.GSelected;
            if (v == q.NavSelected.ToArgb()) return q.GNavSelected;
            if (v == q.NavHover.ToArgb()) return q.GNavHover;
            if (v == q.Nav.ToArgb()) return q.NavShade;
            return c;
        }

        /// <summary>True for the page (Bg) and every glass stand-in: a control with this BackColor sits on the gradient.</summary>
        public static bool IsSurface(Color c) { return c.A == 255 && (c.ToArgb() == p.Bg.ToArgb() || Glass(c) != c); }

        // a stand-in or the page itself (Theme.Mix blends these as glass)
        static bool IsGlassy(Color c) { return IsSurface(c); }

        // what a colour is worth in a blend: the page and the side menu are clear glass, a stand-in its glass
        static Color MixGlass(Color c)
        {
            if (c.A == 255 && (c.ToArgb() == p.Bg.ToArgb() || c.ToArgb() == p.Nav.ToArgb())) return Color.FromArgb(0, Glass(Color.FromArgb(255, 255, 255, 255)));
            return Glass(c);
        }

        /// <summary>Mixes two colours including how see-through they are.</summary>
        public static Color MixA(Color a, Color b, float t)
        {
            t = Math.Max(0, Math.Min(1, t));
            // a fully clear end takes the other end's colour, so a fade from nothing doesn't pass through grey
            if (a.A == 0) a = Color.FromArgb(0, b);
            if (b.A == 0) b = Color.FromArgb(0, a);
            return Color.FromArgb((int)Math.Round(a.A + (b.A - a.A) * t), (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t), (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        /// <summary>A solid colour that looks like <paramref name="c"/> laid on the middle of the page (for text, which can't be see-through).</summary>
        public static Color Solid(Color c) { return Palette.Over(p.Bg, Glass(c)); }

        /// <summary>The accent's partner for the second glow: the accent turned round the colour wheel, a little softer.</summary>
        public static Color Partner
        {
            get
            {
                float h = Accent.GetHue(), sat = Accent.GetSaturation(), l = Accent.GetBrightness();
                if (sat < 0.12f) return Color.FromArgb(150, 140, 200);   // silver: a cool lilac
                return FromHsl((h + 310f) % 360f, Math.Min(1f, sat * 0.9f), Math.Max(0.45f, Math.Min(0.62f, l)));
            }
        }

        public static Color FromHsl(float h, float s, float l)
        {
            float c = (1 - Math.Abs(2 * l - 1)) * s, x = c * (1 - Math.Abs(h / 60f % 2 - 1)), m = l - c / 2;
            float r, g, b;
            if (h < 60) { r = c; g = x; b = 0; } else if (h < 120) { r = x; g = c; b = 0; } else if (h < 180) { r = 0; g = c; b = x; }
            else if (h < 240) { r = 0; g = x; b = c; } else if (h < 300) { r = x; g = 0; b = c; } else { r = c; g = 0; b = x; }
            return Color.FromArgb(255, Clamp255((r + m) * 255), Clamp255((g + m) * 255), Clamp255((b + m) * 255));
        }

        static int Clamp255(float v) { return Math.Max(0, Math.Min(255, (int)Math.Round(v))); }

        // ------------------------------------------------------------ the page picture (a few sizes kept, the oldest dropped)
        static readonly List<KeyValuePair<long, Bitmap>> canvases = new List<KeyValuePair<long, Bitmap>>();
        static readonly object canvasLock = new object();
        internal static int CanvasBuildsForTest;
        internal const int CanvasStep = 64;

        /// <summary>The size the picture is made at for a window: rounded up to 64 px steps.</summary>
        internal static Size CanvasSize(Size window)
        {
            int w = Math.Max(1, window.Width), h = Math.Max(1, window.Height);
            return new Size((w + CanvasStep - 1) / CanvasStep * CanvasStep, (h + CanvasStep - 1) / CanvasStep * CanvasStep);
        }

        static long CanvasKey(Size z) { return ((long)z.Width << 44) ^ ((long)z.Height << 24) ^ ((long)p.Mode << 62) ^ (uint)Accent.ToArgb(); }

        /// <summary>Forget every cached page picture (theme or accent changed; the next paint builds new ones).</summary>
        public static void ClearCanvases()
        {
            lock (canvasLock) { foreach (var kv in canvases) kv.Value.Dispose(); canvases.Clear(); }
        }

        // draws the page picture for a window of this size into r, as if the window's (0,0) sat at origin
        static void DrawCanvas(Graphics g, Size window, Rectangle r, Point origin)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            var size = CanvasSize(window);
            lock (canvasLock)
            {
                long key = CanvasKey(size);
                Bitmap bmp = null;
                foreach (var kv in canvases) if (kv.Key == key) { bmp = kv.Value; break; }
                if (bmp == null)
                {
                    bmp = BuildCanvas(size);
                    canvases.Add(new KeyValuePair<long, Bitmap>(key, bmp));
                    long bytes = 0;
                    foreach (var kv in canvases) bytes += (long)kv.Value.Width * kv.Value.Height * 4;
                    // a few sizes, and never much memory (a maximized 4K window's picture is big)
                    while (canvases.Count > 1 && (canvases.Count > 4 || bytes > 64L << 20))
                    {
                        bytes -= (long)canvases[0].Value.Width * canvases[0].Value.Height * 4;
                        canvases[0].Value.Dispose(); canvases.RemoveAt(0);
                    }
                }
                var src = new Rectangle(r.X + origin.X, r.Y + origin.Y, r.Width, r.Height);
                var inside = Rectangle.Intersect(src, new Rectangle(0, 0, bmp.Width, bmp.Height));
                if (inside != src)
                {
                    // scrolled far past the window's height: the bottom of the gradient carries on, grain and all, with
                    // no seam (the picture already runs on below the window until the lower glow has faded out)
                    using (var b = new SolidBrush(p.CanvasBottom)) g.FillRectangle(b, r);
                    if (p.Grain > 0)
                        using (var tb = new TextureBrush(GrainTile()) { WrapMode = WrapMode.Tile })
                        {
                            tb.TranslateTransform(-origin.X % 96, -origin.Y % 96);
                            g.FillRectangle(tb, r);
                        }
                }
                if (inside.Width <= 0 || inside.Height <= 0) return;
                // one to one, no scaling (the picture is opaque, so plain drawing is exact); the modes are put back by hand
                var im = g.InterpolationMode; var po = g.PixelOffsetMode;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.None;
                g.DrawImage(bmp, new Rectangle(inside.X - origin.X, inside.Y - origin.Y, inside.Width, inside.Height), inside, GraphicsUnit.Pixel);
                g.InterpolationMode = im; g.PixelOffsetMode = po;
            }
        }

        // the lower glow's size for a window (kept in proportion on very wide windows, so it never runs far below the page)
        static float GlowBig(int w, int h) { return Math.Min(Math.Max(w, h), 1.6f * h); }

        /// <summary>How far the picture runs on below the window: until the lower glow has faded to nothing.</summary>
        internal static int CanvasTail(Size z) { return (int)Math.Ceiling(z.Height * 0.06f + GlowBig(z.Width, z.Height) * 0.38f) + 2; }

        static Bitmap BuildCanvas(Size z)
        {
            CanvasBuildsForTest++;
            int w = z.Width, h = z.Height, full = h + CanvasTail(z);
            var bmp = new Bitmap(w, full, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                using (var b = new SolidBrush(p.CanvasBottom)) g.FillRectangle(b, 0, h, w, full - h);
                using (var b = new LinearGradientBrush(new Rectangle(0, -1, w, h + 2), p.CanvasTop, p.CanvasBottom, 90f))
                    g.FillRectangle(b, 0, 0, w, h);
                float big = GlowBig(w, h), wide = Math.Max(w, h);
                if (p.GlowA > 0) Glow(g, new PointF(w * 0.86f, -h * 0.10f), wide * 0.62f, wide * 0.46f, Color.FromArgb(p.GlowA, Accent));
                if (p.GlowB > 0) Glow(g, new PointF(w * 0.04f, h * 1.06f), big * 0.52f, big * 0.38f, Color.FromArgb(p.GlowB, Partner));
                if (p.Grain > 0)
                    using (var tb = new TextureBrush(GrainTile()) { WrapMode = WrapMode.Tile })
                        g.FillRectangle(tb, 0, 0, w, full);
            }
            return bmp;
        }

        // a soft round light: strong in the middle, fading smoothly to nothing at its edge
        static void Glow(Graphics g, PointF c, float rx, float ry, Color col)
        {
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(c.X - rx, c.Y - ry, rx * 2, ry * 2);
                using (var pb = new PathGradientBrush(path))
                {
                    pb.CenterPoint = c;
                    pb.CenterColor = col;
                    pb.SurroundColors = new[] { Color.FromArgb(0, col) };
                    // positions run from the edge (0) to the middle (1): an ease, so there's no visible rim
                    pb.Blend = new Blend { Factors = new[] { 0f, 0.08f, 0.3f, 0.62f, 0.88f, 1f }, Positions = new[] { 0f, 0.2f, 0.45f, 0.7f, 0.9f, 1f } };
                    g.FillPath(pb, path);
                }
            }
        }

        static Bitmap grain;
        static int grainFor = -1;
        // a 96 px tile of faint light and dark specks (the same every time, so a page never shimmers)
        static Bitmap GrainTile()
        {
            if (grain != null && grainFor == p.Grain) return grain;
            if (grain != null) grain.Dispose();
            var rnd = new Random(1407);
            var t = new Bitmap(96, 96, PixelFormat.Format32bppArgb);
            for (int y = 0; y < 96; y++)
                for (int x = 0; x < 96; x++)
                {
                    int v = rnd.Next(-p.Grain, p.Grain + 1);
                    t.SetPixel(x, y, v >= 0 ? Color.FromArgb(v, 255, 255, 255) : Color.FromArgb(-v, 0, 0, 0));
                }
            grainFor = p.Grain;
            return grain = t;
        }

        // ------------------------------------------------------------ painting behind a control
        /// <summary>
        /// Where a control's (0,0) falls on its window's page picture, and the window itself. A scrolled panel carries the
        /// picture with its content, so scrolling copies pixels that still line up.
        /// </summary>
        public static Point Origin(Control c, out Control top)
        {
            int x = 0, y = 0;
            Control k = c;
            while (true)
            {
                var sc = k as ScrollableControl;
                if (sc != null && sc.AutoScroll && !(k is Form)) { x -= sc.AutoScrollPosition.X; y -= sc.AutoScrollPosition.Y; }
                if (k is Form || k.Parent == null) break;
                x += k.Left; y += k.Top;
                k = k.Parent;
            }
            top = k;
            return new Point(x, y);
        }

        /// <summary>Paints what lies behind a control: the page's gradient, plus a surface's glass. False for a plain colour.</summary>
        public static bool Backdrop(Graphics g, Control c, Rectangle area) { return Backdrop(g, c, c.BackColor, area); }

        public static bool Backdrop(Graphics g, Control c, Color key, Rectangle area)
        {
            if (!IsSurface(key)) return false;
            try
            {
                Control top;
                var o = Origin(c, out top);
                var f = top as Form;
                var size = f != null ? f.ClientSize : top.Size;
                DrawCanvas(g, size, area, o);
                var glass = Glass(key);
                if (glass != key) using (var b = new SolidBrush(glass)) g.FillRectangle(b, area);
            }
            catch (Exception ex)
            {
                Log.Throttled("paint-backdrop", "backdrop: " + ex.Message, 300);
                using (var b = new SolidBrush(key)) g.FillRectangle(b, area);
            }
            return true;
        }

        /// <summary>The whole background of an owner-drawn control: its surface, or its plain colour.</summary>
        public static void Back(Graphics g, Control c)
        {
            var r = new Rectangle(0, 0, c.Width, c.Height);
            if (!Backdrop(g, c, r)) using (var b = new SolidBrush(c.BackColor)) g.FillRectangle(b, r);
        }

        /// <summary>What a control sits on (its parent's surface), painted behind it, so rounded corners blend in.</summary>
        public static void BehindControl(Graphics g, Control c)
        {
            var r = new Rectangle(0, 0, c.Width, c.Height);
            Color key = c.Parent != null ? c.Parent.BackColor : p.Bg;
            if (key.A != 255 && c.Parent != null)   // a see-through parent (a label or a transparent panel): what's behind it
            {
                var gp = c.Parent;
                while (gp != null && gp.BackColor.A != 255) gp = gp.Parent;
                key = gp != null ? gp.BackColor : p.Bg;
            }
            if (!Backdrop(g, c, key, r)) using (var b = new SolidBrush(key)) g.FillRectangle(b, r);
        }

        // ------------------------------------------------------------ the juice
        /// <summary>A primary button, an on switch, a slider's fill: the accent as a gradient, brighter at the top, with a lit rim.</summary>
        public static void AccentFill(Graphics g, RectangleF r, float rad, float hover = 0f, int alpha = 255, Color? accent = null)
        {
            if (r.Width < 1 || r.Height < 1) return;
            var a = accent ?? Accent;
            var top = Mix(a, Color.White, 0.20f + 0.10f * hover);
            var bottom = Mix(a, Color.Black, 0.06f - 0.04f * hover);
            var st = Fizz.Ui.Smooth(g);
            using (var path = Fizz.Ui.Round(r, rad))
            using (var b = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2), Color.FromArgb(alpha, top), Color.FromArgb(alpha, bottom), 90f))
                g.FillPath(b, path);
            if (r.Height >= 6 && alpha > 200)
            {
                var e = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1);
                using (var path = Fizz.Ui.Round(e, Math.Max(0, rad - 0.5f)))
                using (var b = new LinearGradientBrush(new RectangleF(e.X, e.Y - 1, e.Width, e.Height + 2), Color.FromArgb(110, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                using (var pen = new Pen(b, 1f))
                    g.DrawPath(pen, path);
            }
            g.Restore(st);
        }

        /// <summary>A soft light round a shape, drawn behind it (the chosen page's bar, a hovered primary button).</summary>
        public static void Halo(Graphics g, RectangleF r, float rad, Color c, float spread, int alpha)
        {
            for (int i = 3; i >= 1; i--)
            {
                float d = spread * i / 3f;
                var e = RectangleF.Inflate(r, d, d);
                Fizz.Ui.Fill(g, e, Color.FromArgb(Math.Max(0, Math.Min(255, alpha / (i + 1))), c), rad + d);
            }
        }

        /// <summary>A sunken well: switch tracks, slider tracks, the segmented picker's groove.</summary>
        public static void Well(Graphics g, RectangleF r, float rad, float scale)
        {
            Fizz.Ui.Fill(g, r, p.Well, rad);
            var e = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1);
            if (e.Width < 1 || e.Height < 1) return;
            var st = Fizz.Ui.Smooth(g);
            using (var path = Fizz.Ui.Round(e, Math.Max(0, rad - 0.5f)))
            using (var b = new LinearGradientBrush(new RectangleF(e.X, e.Y - 1, e.Width, e.Height + 2), IsLight ? Color.FromArgb(34, 0, 0, 0) : Color.FromArgb(70, 0, 0, 0), IsLight ? Color.FromArgb(150, 255, 255, 255) : Color.FromArgb(22, 255, 255, 255), 90f))
            using (var pen = new Pen(b, Math.Max(1f, scale)))
                g.DrawPath(pen, path);
            g.Restore(st);
        }

        /// <summary>The lit edge of raised glass: bright along the top, fading down the sides.</summary>
        public static void Lit(Graphics g, RectangleF r, float rad)
        {
            if (r.Width < 2 || r.Height < 2) return;
            var st = Fizz.Ui.Smooth(g);
            using (var path = Fizz.Ui.Round(r, rad))
            using (var b = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2), p.LitTop, p.LitBottom, 90f))
            using (var pen = new Pen(b, 1f))
                g.DrawPath(pen, path);
            g.Restore(st);
        }
    }

    /// <summary>A label on the page's gradient or a card's glass (any other background colour paints as a normal label).</summary>
    internal class SLabel : Label
    {
        public SLabel() { SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true); }
        protected override void OnPaintBackground(PaintEventArgs e) { if (!Theme.Backdrop(e.Graphics, this, ClientRectangle)) base.OnPaintBackground(e); }
    }

    /// <summary>A panel on the page's gradient (the page body, the footer, rows of controls).</summary>
    internal class SPanel : Panel
    {
        public SPanel() { SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); }
        protected override void OnPaintBackground(PaintEventArgs e) { if (!Theme.Backdrop(e.Graphics, this, ClientRectangle)) base.OnPaintBackground(e); }
    }

    /// <summary>A window on the page's gradient (Settings, the pickers, the update and colour dialogs).</summary>
    internal class GlassForm : Form
    {
        public GlassForm()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
        }
        protected override void OnPaintBackground(PaintEventArgs e) { if (!Theme.Backdrop(e.Graphics, this, ClientRectangle)) base.OnPaintBackground(e); }
        // labels made on the page's colour show the gradient behind them instead
        protected override void OnLoad(EventArgs e) { base.OnLoad(e); SettingsForm.Glassify(this); }
    }
}
