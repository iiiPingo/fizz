using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Fizz
{
    /// <summary>
    /// Fizz 2.0 surfaces: cards, pills and primary buttons with a soft sheen and a 1px top catch-light on Dark/OLED
    /// (a warm top rim on Light), plus the accent-following Fizz logo. Every GDI object is disposed right away.
    /// </summary>
    internal static class Surface
    {
        static readonly Color LightRim = Color.FromArgb(0xFC, 0xF9, 0xF4);

        /// <summary>A raised card: fill, sheen, top light and a 1px border.</summary>
        public static void Card(Graphics g, RectangleF r, float radius, Color fill)
        {
            if (r.Width < 1 || r.Height < 1) return;
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Ui.Round(r, radius))
            {
                using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                if (!Theme.IsLight) Sheen(g, path, r, 14);
                TopLight(g, r, radius);
                using (var p = new Pen(Theme.Border)) g.DrawPath(p, path);
            }
            g.SmoothingMode = old;
        }

        /// <summary>A fully rounded pill (radius = half the height).</summary>
        public static void Pill(Graphics g, RectangleF r, Color fill, bool sheen)
        {
            if (r.Width < 1 || r.Height < 1) return;
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float radius = r.Height / 2f;
            using (var path = Ui.Round(r, radius))
            {
                using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                if (sheen && !Theme.IsLight) Sheen(g, path, r, 16);
                if (sheen) TopLight(g, r, radius);
            }
            g.SmoothingMode = old;
        }

        /// <summary>The accent "do it" button.</summary>
        public static void PrimaryButton(Graphics g, RectangleF r, Color accent, bool hover, bool pressed, float radius)
        {
            if (r.Width < 1 || r.Height < 1) return;
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color fill = pressed ? Theme.Mix(accent, Color.Black, 0.14f) : hover ? Theme.Mix(accent, Color.White, 0.10f) : accent;
            using (var path = Ui.Round(r, radius))
            {
                using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                if (!pressed)
                {
                    Sheen(g, path, r, Theme.IsLight ? 18 : 26);
                    if (!Theme.IsLight) CatchLight(g, r, radius, 70);
                }
            }
            g.SmoothingMode = old;
        }

        /// <summary>Top few percent a touch lighter, fading out by ~45% of the height.</summary>
        static void Sheen(Graphics g, GraphicsPath clip, RectangleF r, int alpha)
        {
            float h = Math.Max(2f, r.Height * 0.45f);
            var band = new RectangleF(r.X, r.Y, r.Width, h);
            using (var b = new LinearGradientBrush(new PointF(0, r.Y - 0.5f), new PointF(0, r.Y + h), Color.FromArgb(alpha, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)))
            {
                var state = g.Save();
                g.SetClip(clip, CombineMode.Intersect);
                g.FillRectangle(b, band);
                g.Restore(state);
            }
        }

        static void TopLight(Graphics g, RectangleF r, float radius)
        {
            if (Theme.IsLight)
            {
                float inset = Math.Min(radius, r.Width / 2f);
                using (var p = new Pen(LightRim)) g.DrawLine(p, r.X + inset, r.Y + 1, r.Right - inset, r.Y + 1);
            }
            else CatchLight(g, r, radius, Theme.Mode == ThemeMode.Oled ? 34 : 40);
        }

        /// <summary>1px white line along the top edge, fading out toward the corners.</summary>
        static void CatchLight(Graphics g, RectangleF r, float radius, int alpha)
        {
            float inset = Math.Min(radius * 0.7f, r.Width / 3f);
            float x1 = r.X + inset, x2 = r.Right - inset;
            if (x2 - x1 < 2) return;
            using (var b = new LinearGradientBrush(new PointF(x1 - 0.5f, 0), new PointF(x2 + 0.5f, 0), Color.Transparent, Color.Transparent))
            {
                var blend = new ColorBlend(4)
                {
                    Colors = new[] { Color.FromArgb(0, 255, 255, 255), Color.FromArgb(alpha, 255, 255, 255), Color.FromArgb(alpha, 255, 255, 255), Color.FromArgb(0, 255, 255, 255) },
                    Positions = new[] { 0f, 0.25f, 0.75f, 1f }
                };
                b.InterpolationColors = blend;
                using (var p = new Pen(b, 1f)) g.DrawLine(p, x1, r.Y + 0.5f, x2, r.Y + 0.5f);
            }
        }

        // ---------- logo ----------

        static readonly object LogoGate = new object();
        static readonly Dictionary<long, Bitmap> LogoCache = new Dictionary<long, Bitmap>();

        /// <summary>The Fizz mark (a rounded can with three rising bubbles) in <paramref name="color"/>. Caller owns the bitmap.</summary>
        public static Bitmap Logo(int sizePx, Color color)
        {
            sizePx = Math.Max(4, Math.Min(512, sizePx));
            long key = ((long)sizePx << 32) | (uint)color.ToArgb();
            lock (LogoGate)
            {
                Bitmap cached;
                if (!LogoCache.TryGetValue(key, out cached))
                {
                    if (LogoCache.Count >= 16) ClearCacheLocked();
                    cached = RenderLogo(sizePx, color);
                    LogoCache[key] = cached;
                }
                return new Bitmap(cached); // a copy: the cache can be cleared while callers still show theirs
            }
        }

        /// <summary>The logo as an icon the caller owns (safe to keep after <see cref="ClearCache"/>).</summary>
        public static Icon LogoIcon(int sizePx, Color color)
        {
            using (var bmp = Logo(sizePx, color))
            {
                IntPtr h = bmp.GetHicon();
                try
                {
                    using (var tmp = Icon.FromHandle(h)) return (Icon)tmp.Clone();
                }
                finally { Native.DestroyIcon(h); }
            }
        }

        public static void ClearCache()
        {
            lock (LogoGate) ClearCacheLocked();
        }

        static void ClearCacheLocked()
        {
            foreach (var b in LogoCache.Values) b.Dispose();
            LogoCache.Clear();
        }

        static Bitmap RenderLogo(int size, Color color)
        {
            int big = size * 4;
            using (var hi = new Bitmap(big, big, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(hi))
                {
                    g.Clear(Color.Transparent);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    DrawMark(g, new RectangleF(0, 0, big, big), color, true);
                }
                var outBmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(outBmp))
                {
                    g.Clear(Color.Transparent);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    g.DrawImage(hi, new Rectangle(0, 0, size, size), 0, 0, big, big, GraphicsUnit.Pixel);
                }
                return outBmp;
            }
        }

        /// <summary>The mark as vector paths (sidebar toggle): no box, no bitmap.</summary>
        public static void SidebarGlyph(Graphics g, RectangleF r, Color color)
        {
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            DrawMark(g, r, color, false);
            g.SmoothingMode = old;
        }

        /// <summary>Can body in the lower ~65% of a square, with a lid line and three bubbles rising out of the top.</summary>
        static void DrawMark(Graphics g, RectangleF r, Color color, bool cutStripe)
        {
            float s = Math.Min(r.Width, r.Height);
            float ox = r.X + (r.Width - s) / 2f, oy = r.Y + (r.Height - s) / 2f;
            Func<float, float> X = v => ox + v * s;
            Func<float, float> Y = v => oy + v * s;

            // body: a rounded can
            var body = new RectangleF(X(0.24f), Y(0.36f), 0.52f * s, 0.60f * s);
            using (var b = new SolidBrush(color))
            using (var path = Ui.Round(body, 0.13f * s))
            {
                g.FillPath(b, path);
                // lid: a slim rounded bar just above the body
                using (var lid = Ui.Round(new RectangleF(X(0.29f), Y(0.29f), 0.42f * s, 0.05f * s), 0.025f * s)) g.FillPath(b, lid);
                // bubbles, smallest highest
                g.FillEllipse(b, X(0.40f), Y(0.17f), 0.09f * s, 0.09f * s);
                g.FillEllipse(b, X(0.53f), Y(0.08f), 0.065f * s, 0.065f * s);
                g.FillEllipse(b, X(0.44f), Y(0.01f), 0.045f * s, 0.045f * s);
            }
            if (!cutStripe) return;
            // a cut-out stripe across the can so it reads as a can, not a box (bitmap renders only)
            var state = g.Save();
            g.CompositingMode = CompositingMode.SourceCopy;
            using (var clear = new SolidBrush(Color.FromArgb(0, 0, 0, 0)))
            using (var stripe = Ui.Round(new RectangleF(X(0.24f), Y(0.58f), 0.52f * s, 0.045f * s), 0.02f * s))
                g.FillPath(clear, stripe);
            g.Restore(state);
        }
    }
}
