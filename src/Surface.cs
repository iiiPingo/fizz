using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Fizz
{
    /// <summary>
    /// Fizz 2.0 surfaces: flat matte cards, pills and primary buttons. Solid fills and a crisp 1px border, no gradients
    /// or sheens. Plus the accent-following Fizz logo. Every GDI object is disposed right away.
    /// </summary>
    internal static class Surface
    {
        /// <summary>A matte card: one solid fill and a 1px <see cref="Theme.Border"/> on the half pixel (crisp, never blurry).</summary>
        public static void Card(Graphics g, RectangleF r, float radius, Color fill)
        {
            Card(g, r, radius, fill, Theme.Border);
        }

        public static void Card(Graphics g, RectangleF r, float radius, Color fill, Color border)
        {
            if (r.Width < 1 || r.Height < 1) return;
            var st = Ui.Smooth(g);
            Ui.Fill(g, r, fill, radius);
            if (!border.IsEmpty) Ui.Stroke(g, r, border, radius);
            g.Restore(st);
        }

        /// <summary>A fully rounded pill (radius = half the height), flat.</summary>
        public static void Pill(Graphics g, RectangleF r, Color fill, bool border)
        {
            if (r.Width < 1 || r.Height < 1) return;
            var st = Ui.Smooth(g);
            Ui.Fill(g, r, fill, r.Height / 2f);
            if (border) Ui.Stroke(g, r, Theme.Border, r.Height / 2f);
            g.Restore(st);
        }

        /// <summary>The accent fill for a primary button: a touch brighter on hover, darker while pressed.</summary>
        public static Color PrimaryFill(Color accent, bool hover, bool pressed)
        {
            return pressed ? Theme.Mix(accent, Color.Black, 0.14f) : hover ? Theme.Mix(accent, Color.White, 0.10f) : accent;
        }

        /// <summary>The accent "do it" button: one solid accent fill, nothing else.</summary>
        public static void PrimaryButton(Graphics g, RectangleF r, Color accent, bool hover, bool pressed, float radius)
        {
            if (r.Width < 1 || r.Height < 1) return;
            var st = Ui.Smooth(g);
            Ui.Fill(g, r, PrimaryFill(accent, hover, pressed), radius);
            g.Restore(st);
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
                finally { try { Native.DestroyIcon(h); } catch (EntryPointNotFoundException) { } } // Mono render harness has no user32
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
