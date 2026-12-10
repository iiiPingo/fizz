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
        /// <summary>"Live preview" under the stage (off when the card around it already has a title).</summary>
        public bool ShowCaption = true;
        // the stage stays dark on every theme: the overlay is made to sit over a game
        static readonly Color StageA = Color.FromArgb(0x15, 0x15, 0x19), StageB = Color.FromArgb(0x1A, 0x1A, 0x1F);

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
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1 - (ShowCaption ? S(24) : 0));
            // a neutral matte stage with a faint checkerboard: reads as "a screen" without a fake scene behind the overlay
            using (var path = Ui.Round(r, S(10)))
            {
                Ui.Smooth(g);
                using (var stage = new SolidBrush(StageA)) g.FillPath(stage, path);
                var old = g.Clip;
                g.SetClip(path, CombineMode.Intersect);
                int cell = Math.Max(6, S(14));
                using (var check = new SolidBrush(StageB))
                    for (int yy = 0; yy * cell < r.Height + cell; yy++)
                        for (int xx = (yy & 1); xx * cell < r.Width + cell; xx += 2)
                            g.FillRectangle(check, r.X + xx * cell, r.Y + yy * cell, cell, cell);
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
            Ui.Stroke(g, r, Theme.Border, S(10));
            if (!ShowCaption) return;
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
