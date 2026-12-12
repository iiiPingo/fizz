using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace Fizz
{
    /// <summary>
    /// Fizz's own line icons (same style as Refill's), drawn as shapes so they look sharp on every PC and at every size and
    /// zoom (no icon font needed; an icon font's small glyphs snap to pixels and blur). Each sits on a 24 x 24 grid, written
    /// as a short path: M/L/H/V/Q/C/A/Z as in SVG (capitals only), plus "O cx cy r" (a circle outline), "D cx cy r" (a filled
    /// dot) and "G cx cy inner outer teeth" (a cog). A path that starts with "F:" is filled instead of outlined. The keys are
    /// the Segoe glyphs the code already uses, so a glyph without a drawing here still shows from the font.
    /// </summary>
    internal static class Icons
    {
        public const string Add = "";

        static readonly Dictionary<char, string> Paths = new Dictionary<char, string>
        {
            { '', "M4 20 H20 M7 16.5 V11 M12 16.5 V6 M17 16.5 V13.5" },                                                      // Stats
            { '', "M3.5 6 Q3.5 4.5 5 4.5 H19 Q20.5 4.5 20.5 6 V15.5 Q20.5 17 19 17 H5 Q3.5 17 3.5 15.5 Z M9 20.5 H15 M12 17 V20.5 M6.8 7.8 H11 M6.8 10.3 H9.5" },   // Overlay (a screen with readouts)
            { '', "M8 7.5 H16 Q21 7.5 21 13 V15 Q21 18.3 18.4 18.3 Q17 18.3 16.1 16.8 L15.4 15.6 H8.6 L7.9 16.8 Q7 18.3 5.6 18.3 Q3 18.3 3 15 V13 Q3 7.5 8 7.5 Z M8 10.6 V14 M6.3 12.3 H9.7 D15.4 11.4 1 D17.6 13.4 1" },   // Games (a controller)
            { '', "M8.5 7 H15.5 Q17 7 17 8.5 V15.5 Q17 17 15.5 17 H8.5 Q7 17 7 15.5 V8.5 Q7 7 8.5 7 Z M10.3 10.3 H13.7 V13.7 H10.3 Z M10 3.5 V7 M14 3.5 V7 M10 17 V20.5 M14 17 V20.5 M3.5 10 H7 M3.5 14 H7 M17 10 H20.5 M17 14 H20.5" },   // Sensors (a chip)
            { '', "M4.6 9 A8 8 0 1 1 4 12 M4.2 4.8 V9.2 H8.6 M12 8 V12 L15 14" },                                          // Sessions (history)
            { '', "M3.5 7 Q3.5 5.5 5 5.5 H19 Q20.5 5.5 20.5 7 V17 Q20.5 18.5 19 18.5 H5 Q3.5 18.5 3.5 17 Z D7.4 9.4 0.95 D10.5 9.4 0.95 D13.5 9.4 0.95 D16.6 9.4 0.95 D7.4 12.3 0.95 D10.5 12.3 0.95 D13.5 12.3 0.95 D16.6 12.3 0.95 M8.5 15.4 H15.5" },   // Shortcuts (a keyboard)
            { '', "M12 3.5 Q20.5 3.5 20.5 11 Q20.5 15 16.5 15 H14.5 Q13 15 13 16.5 Q13 17.3 13.6 18 Q14.2 18.8 13.6 19.6 Q13 20.5 12 20.5 Q3.5 20.5 3.5 12 Q3.5 3.5 12 3.5 Z D8 10.5 1.2 D11 7.2 1.2 D15.3 7.8 1.2" },   // Appearance (a palette)
            { '', "G12 12 6.6 8.8 8 O12 12 2.8" },                                                                           // Advanced (a cog)
            { '', "M6 14.5 L12 8.5 L18 14.5" },                                                                             // Up
            { '', "M6 9.5 L12 15.5 L18 9.5" },                                                                              // Down
            { '', "M5 12.5 L9.8 17.2 L19 7" },                                                                              // Check
            { '', "M12 5 V19 M5 12 H19" },                                                                                 // Add
        };

        sealed class Shape { public GraphicsPath Stroke, Fill; }
        static readonly Dictionary<char, Shape> cache = new Dictionary<char, Shape>();

        public static bool Has(string glyph) { return !string.IsNullOrEmpty(glyph) && glyph.Length == 1 && Paths.ContainsKey(glyph[0]); }

        /// <summary>Draws the icon <paramref name="size"/> pixels square, centred in <paramref name="box"/>.</summary>
        public static void Draw(Graphics g, string glyph, RectangleF box, Color color, float size) { Draw(g, glyph, box, color, size, 0.075f, 1.2f); }

        /// <param name="weight">the line width as a share of the size</param>
        /// <param name="least">the thinnest line in pixels (thin lines look broken on a low DPI screen)</param>
        public static void Draw(Graphics g, string glyph, RectangleF box, Color color, float size, float weight, float least)
        {
            if (!Has(glyph) || size < 4) return;
            var sh = Get(glyph[0]);
            var keepS = g.SmoothingMode; var keepP = g.PixelOffsetMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            var st = g.Save();
            try
            {
                float k = size / 24f;
                // whole pixels for the top left, so straight lines land crisply
                float x = (float)Math.Round(box.X + (box.Width - size) / 2f), y = (float)Math.Round(box.Y + (box.Height - size) / 2f);
                g.TranslateTransform(x, y);
                g.ScaleTransform(k, k);
                if (sh.Fill != null) using (var b = new SolidBrush(color)) g.FillPath(b, sh.Fill);
                if (sh.Stroke != null)
                    using (var p = new Pen(color, Math.Max(least, size * weight) / k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                        g.DrawPath(p, sh.Stroke);
            }
            finally { g.Restore(st); g.SmoothingMode = keepS; g.PixelOffsetMode = keepP; }
        }

        static Shape Get(char c)
        {
            lock (cache)
            {
                Shape hit;
                if (cache.TryGetValue(c, out hit)) return hit;
                string d = Paths[c];
                bool filled = d.StartsWith("F:", StringComparison.Ordinal);
                GraphicsPath main, dots;
                Parse(filled ? d.Substring(2) : d, out main, out dots);
                var v = new Shape { Stroke = filled ? null : main, Fill = filled ? main : null };
                if (dots.PointCount > 0) { if (v.Fill == null) v.Fill = dots; else { v.Fill.AddPath(dots, false); dots.Dispose(); } }
                else dots.Dispose();
                cache[c] = v;
                return v;
            }
        }

        /// <summary>The small path language above: the outline (or fill) and any filled dots.</summary>
        internal static void Parse(string d, out GraphicsPath main, out GraphicsPath dots)
        {
            var p = new GraphicsPath(FillMode.Winding);
            var dt = new GraphicsPath(FillMode.Winding);
            var t = new List<string>(d.Replace(",", " ").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
            int i = 0;
            PointF cur = PointF.Empty, start = PointF.Empty;
            bool open = false;
            Func<float> N = () => float.Parse(t[i++], CultureInfo.InvariantCulture);
            while (i < t.Count)
            {
                string tok = t[i++];
                char cmd = tok[0];
                if (tok.Length > 1) { i--; t[i] = tok.Substring(1); }   // "M3" written without a space
                switch (cmd)
                {
                    case 'M': p.StartFigure(); cur = start = new PointF(N(), N()); open = true; break;
                    case 'L': { var n = new PointF(N(), N()); p.AddLine(cur, n); cur = n; break; }
                    case 'H': { var n = new PointF(N(), cur.Y); p.AddLine(cur, n); cur = n; break; }
                    case 'V': { var n = new PointF(cur.X, N()); p.AddLine(cur, n); cur = n; break; }
                    case 'Q':
                        {
                            var q = new PointF(N(), N()); var n = new PointF(N(), N());
                            p.AddBezier(cur, new PointF(cur.X + 2f / 3 * (q.X - cur.X), cur.Y + 2f / 3 * (q.Y - cur.Y)), new PointF(n.X + 2f / 3 * (q.X - n.X), n.Y + 2f / 3 * (q.Y - n.Y)), n);
                            cur = n; break;
                        }
                    case 'C': { var a = new PointF(N(), N()); var b = new PointF(N(), N()); var n = new PointF(N(), N()); p.AddBezier(cur, a, b, n); cur = n; break; }
                    case 'A':
                        {
                            float rx = N(), ry = N(), rot = N(); bool large = N() != 0, sweep = N() != 0; var n = new PointF(N(), N());
                            Arc(p, cur, n, rx, ry, rot, large, sweep); cur = n; break;
                        }
                    case 'Z': if (open) { p.CloseFigure(); cur = start; open = false; } break;
                    case 'O': { float cx = N(), cy = N(), r = N(); p.StartFigure(); p.AddEllipse(cx - r, cy - r, 2 * r, 2 * r); open = false; break; }
                    case 'D': { float cx = N(), cy = N(), r = N(); dt.AddEllipse(cx - r, cy - r, 2 * r, 2 * r); break; }
                    case 'G':
                        {
                            float cx = N(), cy = N(), ri = N(), ro = N(); int teeth = (int)N();
                            var pts = new List<PointF>();
                            var parts = new[] { 0.0, 0.18, 0.5, 0.68 };
                            for (int k = 0; k < teeth; k++)
                            {
                                double a0 = (k - 0.5) * 2 * Math.PI / teeth, step = 2 * Math.PI / teeth;
                                for (int j = 0; j < 4; j++)
                                {
                                    double rad = j == 0 || j == 3 ? ri : ro;
                                    double a = a0 + step * (0.16 + parts[j] * 0.95);
                                    pts.Add(new PointF(cx + (float)(Math.Cos(a) * rad), cy + (float)(Math.Sin(a) * rad)));
                                }
                            }
                            p.StartFigure(); p.AddPolygon(pts.ToArray()); open = false; break;
                        }
                    default: throw new FormatException("icon path: " + tok);
                }
            }
            main = p; dots = dt;
        }

        // SVG's arc (end point form) as Béziers
        static void Arc(GraphicsPath p, PointF a, PointF b, float rx, float ry, float rotDeg, bool large, bool sweep)
        {
            if (rx == 0 || ry == 0) { p.AddLine(a, b); return; }
            double phi = rotDeg * Math.PI / 180, cos = Math.Cos(phi), sin = Math.Sin(phi);
            double dx = (a.X - b.X) / 2.0, dy = (a.Y - b.Y) / 2.0;
            double x1 = cos * dx + sin * dy, y1 = -sin * dx + cos * dy;
            double rxs = rx * rx, rys = ry * ry, l = x1 * x1 / rxs + y1 * y1 / rys;
            if (l > 1) { double sq = Math.Sqrt(l); rx = (float)(rx * sq); ry = (float)(ry * sq); rxs = rx * rx; rys = ry * ry; }
            double num = rxs * rys - rxs * y1 * y1 - rys * x1 * x1, den = rxs * y1 * y1 + rys * x1 * x1;
            double co = Math.Sqrt(Math.Max(0, num / den)) * (large == sweep ? -1 : 1);
            double cxp = co * rx * y1 / ry, cyp = -co * ry * x1 / rx;
            double cx = cos * cxp - sin * cyp + (a.X + b.X) / 2.0, cy = sin * cxp + cos * cyp + (a.Y + b.Y) / 2.0;
            double t1 = Ang(1, 0, (x1 - cxp) / rx, (y1 - cyp) / ry);
            double dt = Ang((x1 - cxp) / rx, (y1 - cyp) / ry, (-x1 - cxp) / rx, (-y1 - cyp) / ry);
            if (!sweep && dt > 0) dt -= 2 * Math.PI; else if (sweep && dt < 0) dt += 2 * Math.PI;
            int segs = (int)Math.Ceiling(Math.Abs(dt) / (Math.PI / 2));
            double seg = dt / segs, kk = 4.0 / 3 * Math.Tan(seg / 4);
            double tt = t1;
            var from = a;
            for (int s = 0; s < segs; s++)
            {
                double t2 = tt + seg;
                var q1 = Frame(cx, cy, cos, sin, rx * (Math.Cos(tt) - kk * Math.Sin(tt)), ry * (Math.Sin(tt) + kk * Math.Cos(tt)));
                var q2 = Frame(cx, cy, cos, sin, rx * (Math.Cos(t2) + kk * Math.Sin(t2)), ry * (Math.Sin(t2) - kk * Math.Cos(t2)));
                var to = s == segs - 1 ? b : Frame(cx, cy, cos, sin, rx * Math.Cos(t2), ry * Math.Sin(t2));
                p.AddBezier(from, q1, q2, to);
                from = to; tt = t2;
            }
        }

        static double Ang(double ux, double uy, double vx, double vy) { return Math.Atan2(ux * vy - uy * vx, ux * vx + uy * vy); }
        static PointF Frame(double cx, double cy, double cos, double sin, double x, double y) { return new PointF((float)(cx + cos * x - sin * y), (float)(cy + sin * x + cos * y)); }
    }
}
