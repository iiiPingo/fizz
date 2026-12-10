using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Fizz
{
    /// <summary>
    /// Settings > Overlay: a small "screen" showing the overlay drawn by Fizz's real renderer, so layout, colours, opacity,
    /// font size, order and the frosted backdrop update live. It asks for a fresh picture only when something changed
    /// (or once a second while it's on screen, for live numbers), never while hidden.
    /// </summary>
    internal sealed class OverlayPreviewCard : Control
    {
        readonly Func<float, Bitmap> render;
        readonly float k;
        Bitmap shot;
        bool dirty = true;
        Timer live;
        Font small;
        public string Corner = "TopLeft";
        public int MarginPx = 12, OffsetX, OffsetY;

        /// <param name="render">Draws the overlay at a DPI scale (caller-owned bitmap, we dispose it).</param>
        public OverlayPreviewCard(Func<float, Bitmap> render, float scale)
        {
            this.render = render;
            k = scale;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        int S(float v) { return (int)Math.Round(v * k); }

        /// <summary>Something that changes the overlay's look changed: redraw on the next paint.</summary>
        public void Changed() { dirty = true; Invalidate(); }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            // live numbers only while you can see the card; nothing runs when Settings is closed or on another page
            bool on = Visible && Parent != null && Parent.Visible;
            if (on && live == null) { live = new Timer { Interval = 1000 }; live.Tick += (s, a) => { if (Visible) Changed(); }; }
            if (live != null) { if (on) live.Start(); else live.Stop(); }
        }

        protected override void OnParentVisibleChanged(EventArgs e) { base.OnParentVisibleChanged(e); OnVisibleChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - S(24));
            // a stand-in game scene: dusk gradient with a horizon, so the overlay's backdrop and text read as in a game
            using (var path = Ui.Round(r, S(10)))
            {
                using (var sky = new LinearGradientBrush(r, Color.FromArgb(46, 58, 92), Color.FromArgb(196, 120, 92), LinearGradientMode.Vertical))
                    g.FillPath(sky, path);
                var old = g.Clip;
                g.SetClip(path, CombineMode.Intersect);
                using (var ground = new SolidBrush(Color.FromArgb(34, 38, 44)))
                    g.FillRectangle(ground, r.X, r.Y + r.Height * 0.68f, r.Width, r.Height);
                using (var sun = new SolidBrush(Color.FromArgb(120, 255, 214, 160)))
                    g.FillEllipse(sun, r.X + r.Width * 0.62f, r.Y + r.Height * 0.48f, r.Width * 0.18f, r.Width * 0.18f);
                if (dirty || shot == null)
                {
                    try
                    {
                        var fresh = render(k);
                        if (shot != null) shot.Dispose();
                        shot = fresh;
                    }
                    catch (Exception ex) { Log.Error("Preview", ex); }
                    dirty = false;
                }
                if (shot != null)
                {
                    // same placement maths as the real overlay, inside this little "screen" (scaled down if it doesn't fit)
                    float fit = Math.Min(1f, Math.Min((r.Width - S(12)) / shot.Width, (r.Height - S(12)) / shot.Height));
                    var size = new Size(Math.Max(1, (int)(shot.Width * fit)), Math.Max(1, (int)(shot.Height * fit)));
                    var area = new Native.RECT { Left = (int)r.X, Top = (int)r.Y, Right = (int)r.Right, Bottom = (int)r.Bottom };
                    var at = OverlayWindow.PlacedRect(Corner, Math.Min(MarginPx, 24), OffsetX == 0 && OffsetY == 0 ? 0 : Math.Sign(OffsetX) * Math.Min(Math.Abs(OffsetX), 40),
                        OffsetX == 0 && OffsetY == 0 ? 0 : Math.Sign(OffsetY) * Math.Min(Math.Abs(OffsetY), 40), area, size, k * Math.Min(1f, fit + 0.25f));
                    g.InterpolationMode = fit < 1f ? InterpolationMode.HighQualityBicubic : InterpolationMode.NearestNeighbor;
                    g.DrawImage(shot, new Rectangle(at.Left, at.Top, size.Width, size.Height));
                }
                g.Clip = old;
                old.Dispose();
            }
            using (var p = Ui.Round(r, S(10))) using (var pen = new Pen(Theme.Border)) g.DrawPath(pen, p);
            if (small == null) small = Theme.Ui(8.5f);
            TextRenderer.DrawText(g, "Live preview", small, new Rectangle(0, Height - S(20), Width, S(18)), Theme.Dim,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (live != null) { live.Dispose(); live = null; }
                if (shot != null) { shot.Dispose(); shot = null; }
                if (small != null) { small.Dispose(); small = null; }
            }
            base.Dispose(disposing);
        }
    }
}
