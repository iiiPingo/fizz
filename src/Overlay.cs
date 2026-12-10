using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

namespace Fizz
{
    /// <summary>One label with its values, e.g. "GPU  64°C  57%".</summary>
    internal sealed class OverlayGroup
    {
        public string Label = "";
        public readonly List<string> Texts = new List<string>(4);
        public readonly List<string> Templates = new List<string>(4);
        public readonly List<Tone> Tones = new List<Tone>(4);
        public void Clear() { Label = ""; Texts.Clear(); Templates.Clear(); Tones.Clear(); }
    }

    /// <summary>Everything the overlay needs to draw one frame.</summary>
    internal sealed class OverlayContent
    {
        public readonly List<OverlayGroup> Groups = new List<OverlayGroup>();
        public int GroupCount;
        public bool Vertical, Background;
        public float FontPt;
        public int Opacity;
        public Color Accent;
        public string Corner;
        public int Margin;
        public int OffsetX, OffsetY;   // drag-to-place nudge from the corner, 96-dpi px
        public bool Frosted;           // frosted pill backdrop instead of the plain dark one

        // 2.0: optional live frametime graph (oldest first). GraphCount 0 = no graph.
        public const int GraphCap = 240;
        public readonly float[] Graph = new float[GraphCap];
        public int GraphCount;
        public long GraphStamp;        // bumped whenever Graph changes, so SameAs stays cheap

        public OverlayGroup NextGroup()
        {
            if (GroupCount == Groups.Count) Groups.Add(new OverlayGroup());
            var g = Groups[GroupCount++];
            g.Clear();
            return g;
        }

        public bool SameAs(OverlayContent o)
        {
            if (o == null || o.GroupCount != GroupCount || o.Vertical != Vertical || o.Background != Background || o.FontPt != FontPt ||
                o.Opacity != Opacity || o.Accent != Accent || o.Corner != Corner || o.Margin != Margin ||
                o.OffsetX != OffsetX || o.OffsetY != OffsetY || o.Frosted != Frosted ||
                o.GraphCount != GraphCount || (GraphCount > 0 && o.GraphStamp != GraphStamp)) return false;
            for (int i = 0; i < GroupCount; i++)
            {
                OverlayGroup a = Groups[i], b = o.Groups[i];
                if (!ReferenceEquals(a.Label, b.Label) && a.Label != b.Label) return false;
                if (a.Texts.Count != b.Texts.Count) return false;
                for (int k = 0; k < a.Texts.Count; k++)
                    if (a.Tones[k] != b.Tones[k] || (!ReferenceEquals(a.Texts[k], b.Texts[k]) && a.Texts[k] != b.Texts[k])) return false;
            }
            return true;
        }

        public void CopyFrom(OverlayContent o)
        {
            GroupCount = 0;
            for (int i = 0; i < o.GroupCount; i++)
            {
                var g = NextGroup(); var s = o.Groups[i];
                g.Label = s.Label;
                g.Texts.AddRange(s.Texts); g.Templates.AddRange(s.Templates); g.Tones.AddRange(s.Tones);
            }
            Vertical = o.Vertical; Background = o.Background; FontPt = o.FontPt; Opacity = o.Opacity; Accent = o.Accent; Corner = o.Corner; Margin = o.Margin;
            OffsetX = o.OffsetX; OffsetY = o.OffsetY; Frosted = o.Frosted;
            GraphCount = o.GraphCount; GraphStamp = o.GraphStamp;
            if (GraphCount > 0) Array.Copy(o.Graph, Graph, GraphCount);
        }

        /// <summary>
        /// Top of the graph's scale in ms: at least 33.3 ms (30 FPS) so a steady game reads as a flat calm line,
        /// and roomy enough for the worst spike shown, capped at 100 ms.
        /// </summary>
        public static float GraphTop(float[] ms, int n)
        {
            float max = 0;
            for (int i = 0; i < n; i++) if (!float.IsNaN(ms[i]) && ms[i] > max) max = ms[i];
            return Math.Min(100f, Math.Max(33.3f, max * 1.15f));
        }
    }

    /// <summary>
    /// Transparent, click-through, always-on-top, never-focused window drawn with UpdateLayeredWindow.
    /// GDI+ draws into one reusable DIB; it only redraws when the content actually changes.
    /// </summary>
    internal sealed class OverlayWindow : Form
    {
        IntPtr memDc, dib, oldBmp, bits;
        int dibW, dibH;
        Bitmap surface;
        Graphics g;
        Font valueFont, labelFont;
        float fontScaleKey = -1;
        readonly Dictionary<string, float> templateWidth = new Dictionary<string, float>();
        readonly OverlayContent last = new OverlayContent();
        bool hasLast, visible;
        Native.RECT lastAnchor;
        Size lastSize;
        uint lastDpi;
        DateTime lastTopmostUtc = DateTime.MinValue;
        static readonly StringFormat Typo = CreateTypo();

        static StringFormat CreateTypo()
        {
            var f = (StringFormat)StringFormat.GenericTypographic.Clone();
            f.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;
            return f;
        }

        public OverlayWindow()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Text = "Fizz overlay";
            Bounds = new Rectangle(-32000, -32000, 1, 1);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.Style = Native.WS_POPUP;
                cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TRANSPARENT | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        // ---- screen shares and recordings ----
        [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
        static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint affinity);
        const uint WDA_NONE = 0x0, WDA_EXCLUDEFROMCAPTURE = 0x11; // 0x11 needs Windows 10 2004 or later

        bool showInCapture;
        int appliedCapture = -1; // -1 not applied yet, 0 hidden, 1 shown

        /// <summary>
        /// Off (default): screen shares, recordings and screenshots skip the overlay; you still see it on your screen.
        /// On: it is captured like any other window. Cheap to call often: only a change reaches Windows.
        /// </summary>
        public void SetShowInCapture(bool show)
        {
            showInCapture = show;
            ApplyCapture();
        }

        void ApplyCapture()
        {
            if (!IsHandleCreated || Environment.OSVersion.Platform != PlatformID.Win32NT) return;
            int want = showInCapture ? 1 : 0;
            if (appliedCapture == want) return;
            try
            {
                // On Windows before 10 2004 exclusion is refused: the overlay just stays visible in captures, as before
                if (!SetWindowDisplayAffinity(Handle, showInCapture ? WDA_NONE : WDA_EXCLUDEFROMCAPTURE) && !showInCapture)
                    Log.Throttled("capture-affinity", "Hiding the overlay from screen capture isn't supported here (needs Windows 10 2004 or later).", 3600);
            }
            catch (Exception ex) { Log.Throttled("capture-affinity", "SetWindowDisplayAffinity: " + ex.Message, 3600); }
            appliedCapture = want;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            appliedCapture = -1;
            ApplyCapture();
        }

        // Never let anything make it visible the WinForms way (that could steal focus from the game).
        protected override void SetVisibleCore(bool value)
        {
            if (!IsHandleCreated) CreateHandle();
            base.SetVisibleCore(false);
        }

        public bool IsShown { get { return visible; } }

        public void HideOverlay()
        {
            if (!visible) return;
            Native.ShowWindow(Handle, Native.SW_HIDE);
            visible = false;
        }

        /// <summary>Forget cached content (e.g. after display/DPI changes) so the next Render redraws and repositions.</summary>
        public void ResetCache(bool fonts)
        {
            hasLast = false;
            lastAnchor = new Native.RECT();
            if (fonts) { fontScaleKey = -1; lastDpi = 0; }
        }

        /// <param name="anchor">Area to pin the overlay into: the game's client area (windowed) or the monitor.</param>
        /// <param name="glueTo">The game window to sit directly above, or zero for a free always-on-top overlay.</param>
        public void Render(OverlayContent c, IntPtr monitor, Native.RECT anchor, IntPtr glueTo)
        {
            if (!IsHandleCreated) CreateHandle();
            if (monitor == IntPtr.Zero) monitor = Native.MonitorFromPoint(new Native.POINT(0, 0), Native.MONITOR_DEFAULTTOPRIMARY);

            var mi = new Native.MONITORINFO { cbSize = 40 };
            Native.GetMonitorInfo(monitor, ref mi);
            if (anchor.Width <= 0 || anchor.Height <= 0) anchor = mi.rcMonitor;
            uint dpiX = 96, dpiY;
            try { if (Native.GetDpiForMonitor(monitor, 0, out dpiX, out dpiY) != 0) dpiX = 96; } catch { dpiX = 96; }
            float scale = dpiX / 96f;

            bool dpiChanged = dpiX != lastDpi;
            bool contentChanged = !hasLast || dpiChanged || !c.SameAs(last);
            bool moved = !RectEq(anchor, lastAnchor);

            if (contentChanged)
            {
                EnsureFonts(c.FontPt * scale);
                lastSize = Draw(c, scale);
                last.CopyFrom(c);
                hasLast = true;
                lastDpi = dpiX;
            }
            if (contentChanged || moved)
            {
                Point pos = Place(c, anchor, lastSize, scale);
                Push(pos, lastSize, c.Opacity);
                lastAnchor = anchor;
            }

            if (!visible)
            {
                Native.ShowWindow(Handle, Native.SW_SHOWNOACTIVATE);
                visible = true;
                lastTopmostUtc = DateTime.MinValue;
            }
            if (glueTo != IntPtr.Zero && !Native.IsTopmost(glueTo)) KeepAbove(glueTo);
            else if ((DateTime.UtcNow - lastTopmostUtc).TotalSeconds >= 2 || !Native.IsTopmost(Handle))
            {
                // No game to sit on, or the game is itself always-on-top: only topmost can stay above it.
                Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, ZFlags);
                lastTopmostUtc = DateTime.UtcNow;
            }
        }

        const uint ZFlags = Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER;

        /// <summary>
        /// Puts the overlay directly above the game in the normal window stack, so anything in front of the game
        /// is also in front of the overlay. Costs two cheap calls when it's already in place.
        /// </summary>
        public void KeepAbove(IntPtr game)
        {
            if (!visible || game == IntPtr.Zero || Native.IsTopmost(game)) return;
            // Windows can reorder while another app is being activated, so check the result and retry.
            for (int attempt = 0; attempt < 3; attempt++)
            {
                IntPtr prev = Native.GetWindow(game, Native.GW_HWNDPREV);
                bool selfTopmost = Native.IsTopmost(Handle);
                if (prev == Handle && !selfTopmost) return;
                bool prevTopmost = prev != IntPtr.Zero && prev != Handle && Native.IsTopmost(prev);
                if (selfTopmost && (prev == Handle || prev == IntPtr.Zero || prevTopmost))
                    Native.SetWindowPos(Handle, Native.HWND_NOTOPMOST, 0, 0, 0, 0, ZFlags); // lands right above the game
                else
                {
                    // going straight behind the window above the game, so the overlay never flashes over it
                    Native.SetWindowPos(Handle, InsertAfter(prev, prevTopmost), 0, 0, 0, 0, ZFlags);
                    if (Native.IsTopmost(Handle)) Native.SetWindowPos(Handle, Native.HWND_NOTOPMOST, 0, 0, 0, 0, ZFlags);
                }
            }
        }

        /// <summary>Raised on the UI thread when the follower sees the game window move.</summary>
        public event Action FollowRequested;

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_FIZZ_FOLLOW)
            {
                var a = FollowRequested;
                if (a != null) a();
                return;
            }
            base.WndProc(ref m);
        }

        /// <summary>Moves the already-drawn overlay to a new game position, with no redraw. False if it needs a full Render.</summary>
        public bool MoveToAnchor(Native.RECT anchor)
        {
            if (!visible || !hasLast) return false;
            var r = PlacedRect(last.Corner, last.Margin, last.OffsetX, last.OffsetY, anchor, lastSize, lastDpi > 0 ? lastDpi / 96f : 1f);
            if (!Native.SetWindowPos(Handle, IntPtr.Zero, r.Left, r.Top, 0, 0,
                Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER | Native.SWP_NOSENDCHANGING)) return false;
            lastAnchor = anchor;
            return true;
        }

        /// <summary>Which window to insert the overlay behind so it lands just above the game.</summary>
        public static IntPtr InsertAfter(IntPtr windowAboveGame, bool thatWindowIsTopmost)
        {
            // Inserting behind a topmost window would make the overlay topmost too.
            return windowAboveGame == IntPtr.Zero || thatWindowIsTopmost ? Native.HWND_TOP : windowAboveGame;
        }

        static bool RectEq(Native.RECT a, Native.RECT b)
        {
            return a.Left == b.Left && a.Top == b.Top && a.Right == b.Right && a.Bottom == b.Bottom;
        }

        static FontFamily overlayFamily;

        /// <summary>Bahnschrift SemiBold (ships with Windows 10/11): tabular digits, compact HUD look. Falls back to Segoe UI.</summary>
        static FontFamily OverlayFamily
        {
            get
            {
                if (overlayFamily != null) return overlayFamily;
                foreach (var name in new[] { "Bahnschrift SemiBold", "Bahnschrift", "Segoe UI Semibold", "Segoe UI" })
                {
                    try { overlayFamily = new FontFamily(name); break; } catch (ArgumentException) { }
                }
                return overlayFamily ?? (overlayFamily = FontFamily.GenericSansSerif);
            }
        }

        float valueAscent, labelAscent;
        float valueInkMid; // middle of the digits and capitals, from the top of the text cell (px)

        void EnsureFonts(float px)
        {
            float key = (float)Math.Round(px, 2);
            if (key == fontScaleKey && valueFont != null) return;
            if (valueFont != null) valueFont.Dispose();
            if (labelFont != null) labelFont.Dispose();
            float valuePx = px * 96f / 72f;
            var fam = OverlayFamily;
            valueFont = new Font(fam, valuePx, FontStyle.Regular, GraphicsUnit.Pixel);
            labelFont = new Font(fam, valuePx * 0.9f, FontStyle.Regular, GraphicsUnit.Pixel);
            float em = fam.GetEmHeight(FontStyle.Regular), asc = fam.GetCellAscent(FontStyle.Regular);
            valueAscent = valueFont.Size * asc / em;
            labelAscent = labelFont.Size * asc / em;
            valueInkMid = InkMid(fam, valueFont.Size, valueAscent);
            templateWidth.Clear();
            fontScaleKey = key;
        }

        /// <summary>
        /// Where the middle of the visible digits and capitals sits below the top of the text cell. The cell also holds room
        /// for descenders, so centering the cell leaves the text looking high; centering this point centers what you see.
        /// </summary>
        internal static float InkMid(FontFamily fam, float sizePx, float ascentPx)
        {
            try
            {
                using (var path = new GraphicsPath())
                {
                    path.AddString("0123456789HMGB%", fam, (int)FontStyle.Regular, sizePx, PointF.Empty, Typo);
                    var b = path.GetBounds();
                    if (b.Height > 0 && b.Bottom <= ascentPx * 1.5f) return (b.Top + b.Bottom) / 2f;
                }
            }
            catch { }
            return ascentPx * 0.62f; // typical: caps reach about 72% of the ascent
        }

        void EnsureSurface(int w, int h)
        {
            if (w <= dibW && h <= dibH && surface != null) return;
            FreeSurface();
            dibW = (w + 63) & ~63; dibH = (h + 31) & ~31;
            var bmi = new Native.BITMAPINFOHEADER { biSize = 40, biWidth = dibW, biHeight = -dibH, biPlanes = 1, biBitCount = 32 };
            IntPtr screen = Native.GetDC(IntPtr.Zero);
            try
            {
                memDc = Native.CreateCompatibleDC(screen);
                dib = Native.CreateDIBSection(screen, ref bmi, 0, out bits, IntPtr.Zero, 0);
                oldBmp = Native.SelectObject(memDc, dib);
            }
            finally { Native.ReleaseDC(IntPtr.Zero, screen); }
            surface = new Bitmap(dibW, dibH, dibW * 4, PixelFormat.Format32bppPArgb, bits);
            g = Graphics.FromImage(surface);
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        }

        void FreeSurface()
        {
            if (g != null) { g.Dispose(); g = null; }
            if (surface != null) { surface.Dispose(); surface = null; }
            if (memDc != IntPtr.Zero)
            {
                Native.SelectObject(memDc, oldBmp);
                Native.DeleteDC(memDc); memDc = IntPtr.Zero;
            }
            if (dib != IntPtr.Zero) { Native.DeleteObject(dib); dib = IntPtr.Zero; }
            dibW = dibH = 0;
        }

        float Measure(Font f, string s)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            using (var tmp = Graphics.FromHwnd(IntPtr.Zero))
            {
                tmp.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                return tmp.MeasureString(s, f, PointF.Empty, Typo).Width;
            }
        }

        float MeasureG(Font f, string s)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            return g != null ? g.MeasureString(s, f, PointF.Empty, Typo).Width : Measure(f, s);
        }

        float ValueWidth(string text, string template)
        {
            float w = MeasureG(valueFont, text);
            if (!string.IsNullOrEmpty(template))
            {
                float tw;
                if (!templateWidth.TryGetValue(template, out tw)) { tw = MeasureG(valueFont, template); templateWidth[template] = tw; }
                if (tw > w) w = tw;
            }
            return w;
        }

        // reusable layout scratch
        readonly List<float> labelW = new List<float>();
        readonly List<float> valW = new List<float>();

        Size Draw(OverlayContent c, float scale)
        {
            if (g == null) EnsureSurface(64, 32);
            float pad = 8 * scale, padV = 4 * scale, gapLV = 6 * scale, gapVV = 9 * scale, gapG = 14 * scale, rowGap = 1 * scale;
            float lineH = valueFont.GetHeight(g) * 0.98f;
            float labelLift = valueAscent - labelAscent; // labels share the values' baseline

            // ---- measure ----
            labelW.Clear(); valW.Clear();
            float maxLabel = 0;
            for (int i = 0; i < c.GroupCount; i++)
            {
                var grp = c.Groups[i];
                float lw = MeasureG(labelFont, grp.Label);
                labelW.Add(lw);
                if (lw > maxLabel) maxLabel = lw;
                for (int k = 0; k < grp.Texts.Count; k++) valW.Add(ValueWidth(grp.Texts[k], grp.Templates[k]));
            }

            float w, h;
            if (c.Vertical)
            {
                float maxRow = 0; int vi = 0;
                for (int i = 0; i < c.GroupCount; i++)
                {
                    float row = 0; var grp = c.Groups[i];
                    for (int k = 0; k < grp.Texts.Count; k++) row += valW[vi++] + (k > 0 ? gapVV : 0);
                    if (row > maxRow) maxRow = row;
                }
                w = pad * 2 + (maxLabel > 0 ? maxLabel + gapLV * 1.5f : 0) + maxRow;
                h = padV * 2 + c.GroupCount * lineH + Math.Max(0, c.GroupCount - 1) * rowGap;
            }
            else
            {
                w = pad * 2; int vi = 0;
                for (int i = 0; i < c.GroupCount; i++)
                {
                    var grp = c.Groups[i];
                    if (i > 0) w += gapG;
                    if (labelW[i] > 0) w += labelW[i] + gapLV;
                    for (int k = 0; k < grp.Texts.Count; k++) w += valW[vi++] + (k > 0 ? gapVV : 0);
                }
                h = padV * 2 + lineH;
            }
            // optional frametime graph: a strip under the rows (stacked) or at the end of the row (one line)
            bool graph = c.GraphCount >= 2;
            float graphW = 0, graphH = 0;
            if (graph)
            {
                if (c.Vertical) { graphH = lineH * 1.5f; h += graphH + rowGap * 3; graphW = Math.Max(w - pad * 2, 72 * scale); w = Math.Max(w, graphW + pad * 2); }
                else { graphW = 72 * scale; graphH = lineH * 0.8f; w += gapG + graphW; }
            }
            int iw = Math.Max(8, (int)Math.Ceiling(w)), ih = Math.Max(8, (int)Math.Ceiling(h));
            EnsureSurface(iw, ih);

            // ---- draw ----
            g.CompositingMode = CompositingMode.SourceCopy;
            g.FillRectangle(Brushes.Transparent, 0, 0, dibW, dibH);
            g.CompositingMode = CompositingMode.SourceOver;
            if (c.Background)
            {
                float radius = c.Vertical ? 8 * scale : ih / 2f;
                Color edgeColor = Color.FromArgb(60, c.Accent);
                float edgeW = Math.Max(1f, scale);
                if (edgePen == null || edgePen.Color != edgeColor || edgePen.Width != edgeW)
                {
                    if (edgePen != null) edgePen.Dispose();
                    edgePen = new Pen(edgeColor, edgeW);
                }
                using (var path = RoundRect(new RectangleF(0.5f, 0.5f, iw - 1, ih - 1), radius))
                {
                    if (c.Frosted)
                    {
                        // frosted pill: a lighter milky glass with a soft top sheen and a bright inner rim
                        using (var frost = new LinearGradientBrush(new RectangleF(0, 0, iw, ih), Color.FromArgb(178, 58, 60, 70), Color.FromArgb(196, 30, 31, 38), LinearGradientMode.Vertical))
                            g.FillPath(frost, path);
                        using (var rim = new Pen(Color.FromArgb(70, 255, 255, 255), Math.Max(1f, scale)))
                        using (var inner = RoundRect(new RectangleF(1.5f * scale, 1.5f * scale, iw - 3 * scale, ih - 3 * scale), Math.Max(1f, radius - 1.5f * scale)))
                            g.DrawPath(rim, inner);
                    }
                    else g.FillPath(bgBrush, path);
                    g.DrawPath(edgePen, path);
                }
            }

            int v = 0;
            // center the visible text (not the text cell) in each line, so it sits in the middle of the pill
            float x = pad, y = padV + (lineH / 2f - valueInkMid);
            for (int i = 0; i < c.GroupCount; i++)
            {
                var grp = c.Groups[i];
                if (c.Vertical) { x = pad; if (i > 0) y += lineH + rowGap; }
                else if (i > 0) x += gapG;

                if (!string.IsNullOrEmpty(grp.Label))
                {
                    DrawText(grp.Label, labelFont, c.Accent, x, y + labelLift, !c.Background);
                    x += (c.Vertical ? maxLabel + gapLV * 1.5f : labelW[i] + gapLV);
                }
                else if (c.Vertical && maxLabel > 0) x += maxLabel + gapLV * 1.5f;

                for (int k = 0; k < grp.Texts.Count; k++)
                {
                    if (k > 0) x += gapVV;
                    DrawText(grp.Texts[k], valueFont, ToneColor(grp.Tones[k]), x, y, !c.Background);
                    x += valW[v++];
                }
            }
            if (graph)
            {
                RectangleF gr = c.Vertical
                    ? new RectangleF(pad, padV + c.GroupCount * lineH + Math.Max(0, c.GroupCount - 1) * rowGap + rowGap * 3, graphW, graphH)
                    : new RectangleF(x + gapG, padV + (lineH - graphH) / 2f, graphW, graphH);
                DrawGraph(c, gr, scale);
            }
            g.Flush();
            return new Size(iw, ih);
        }

        readonly PointF[] graphPts = new PointF[OverlayContent.GraphCap];
        Pen graphPen, graphBase;

        void DrawGraph(OverlayContent c, RectangleF r, float scale)
        {
            int n = Math.Min(c.GraphCount, graphPts.Length);
            float top = OverlayContent.GraphTop(c.Graph, n);
            float lw = Math.Max(1f, 1.2f * scale);
            if (graphPen == null || graphPen.Color != c.Accent || graphPen.Width != lw)
            {
                if (graphPen != null) graphPen.Dispose();
                graphPen = new Pen(c.Accent, lw) { LineJoin = LineJoin.Round };
            }
            if (graphBase == null || graphBase.Width != Math.Max(1f, scale))
            {
                if (graphBase != null) graphBase.Dispose();
                graphBase = new Pen(Color.FromArgb(70, 255, 255, 255), Math.Max(1f, scale));
            }
            g.DrawLine(graphBase, r.Left, r.Bottom - 0.5f, r.Right, r.Bottom - 0.5f);
            float step = n > 1 ? r.Width / (OverlayContent.GraphCap - 1) : 0;
            float x0 = r.Right - step * (n - 1); // newest frame at the right edge
            for (int i = 0; i < n; i++)
            {
                float v = c.Graph[i];
                if (float.IsNaN(v) || v < 0) v = 0;
                float y = r.Bottom - 1 - Math.Min(1f, v / top) * (r.Height - 2);
                graphPts[i] = new PointF(x0 + step * i, y);
            }
            var oldMode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (n == graphPts.Length) g.DrawLines(graphPen, graphPts);
            else
            {
                var pts = new PointF[n];
                Array.Copy(graphPts, pts, n);
                g.DrawLines(graphPen, pts);
            }
            g.SmoothingMode = oldMode;
        }

        readonly SolidBrush brush = new SolidBrush(Color.White);
        readonly SolidBrush bgBrush = new SolidBrush(Color.FromArgb(200, 18, 19, 24));
        Pen edgePen;
        readonly SolidBrush shadow = new SolidBrush(Color.FromArgb(200, 0, 0, 0));

        void DrawText(string s, Font f, Color color, float x, float y, bool outline)
        {
            if (outline)
            {
                // no background: a soft dark halo keeps text readable over bright scenes
                g.DrawString(s, f, shadow, x + 1, y + 1, Typo);
                g.DrawString(s, f, shadow, x - 1, y, Typo);
                g.DrawString(s, f, shadow, x + 1, y, Typo);
                g.DrawString(s, f, shadow, x, y - 1, Typo);
            }
            brush.Color = color;
            g.DrawString(s, f, brush, x, y, Typo);
        }

        public static Color ToneColor(Tone t)
        {
            switch (t)
            {
                case Tone.Good: return Color.FromArgb(124, 227, 139);
                case Tone.Warn: return Color.FromArgb(255, 184, 0);
                case Tone.Bad: return Color.FromArgb(255, 82, 82);
                case Tone.Dim: return Color.FromArgb(150, 150, 158);
            }
            return Color.FromArgb(242, 242, 245);
        }

        static GraphicsPath RoundRect(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            if (d <= 0.5f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        static Point Place(OverlayContent c, Native.RECT anchor, Size size, float scale)
        {
            var r = PlacedRect(c.Corner, c.Margin, c.OffsetX, c.OffsetY, anchor, size, scale);
            return new Point(r.Left, r.Top);
        }

        /// <summary>
        /// Corner placement plus the drag-to-place offset (kept inside <paramref name="anchor"/>). With no offset this is
        /// exactly <see cref="PlacedRect(string, int, Native.RECT, Size, float)"/>, the 1.x placement.
        /// </summary>
        public static Native.RECT PlacedRect(string corner, int margin, int offsetX, int offsetY, Native.RECT anchor, Size size, float scale)
        {
            if (offsetX == 0 && offsetY == 0) return PlacedRect(corner, margin, anchor, size, scale);
            return OverlayPlacement.Place(corner, margin, offsetX, offsetY, anchor, size, scale);
        }

        /// <summary>Where an overlay of <paramref name="size"/> sits inside <paramref name="anchor"/> (screen pixels).</summary>
        public static Native.RECT PlacedRect(string corner, int margin, Native.RECT anchor, Size size, float scale)
        {
            int m = (int)Math.Round(margin * scale);
            bool right = corner == "TopRight" || corner == "BottomRight";
            bool bottom = corner == "BottomLeft" || corner == "BottomRight";
            int x = right ? anchor.Right - m - size.Width : anchor.Left + m;
            int y = bottom ? anchor.Bottom - m - size.Height : anchor.Top + m;
            return new Native.RECT { Left = x, Top = y, Right = x + size.Width, Bottom = y + size.Height };
        }

        /// <summary>
        /// Where the overlay sits (or would sit) when pinned to <paramref name="gameArea"/>, whatever it's showing right now.
        /// Before the first draw it's the whole game area.
        /// </summary>
        public Native.RECT BoundsPinnedTo(Native.RECT gameArea, string corner, int margin)
        {
            if (lastSize.Width <= 0 || lastSize.Height <= 0) return gameArea;
            return PlacedRect(corner, margin, last.OffsetX, last.OffsetY, gameArea, lastSize, lastDpi > 0 ? lastDpi / 96f : 1f);
        }

        /// <summary>
        /// Draws <paramref name="c"/> with the real overlay renderer into a new bitmap the caller owns (Settings preview and
        /// the Move overlay window). Use a separate OverlayWindow instance that is never shown for this.
        /// </summary>
        public Bitmap RenderPreview(OverlayContent c, float scale)
        {
            EnsureFonts(c.FontPt * scale);
            var size = Draw(c, scale);
            var bmp = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb);
            using (var bg = Graphics.FromImage(bmp))
            {
                bg.CompositingMode = CompositingMode.SourceCopy;
                bg.DrawImage(surface, new Rectangle(0, 0, size.Width, size.Height), 0, 0, size.Width, size.Height, GraphicsUnit.Pixel);
            }
            // the window version uses its own opacity setting when it's pushed to the screen: match it
            if (c.Opacity < 100) ApplyOpacity(bmp, c.Opacity);
            hasLast = false; // the next real Render must redraw
            return bmp;
        }

        static void ApplyOpacity(Bitmap bmp, int pct)
        {
            var rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
            var data = bmp.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                int n = data.Stride * data.Height;
                var buf = new byte[n];
                System.Runtime.InteropServices.Marshal.Copy(data.Scan0, buf, 0, n);
                for (int i = 3; i < n; i += 4) buf[i] = (byte)(buf[i] * pct / 100);
                System.Runtime.InteropServices.Marshal.Copy(buf, 0, data.Scan0, n);
            }
            finally { bmp.UnlockBits(data); }
        }

        void Push(Point pos, Size size, int opacityPct)
        {
            var dst = new Native.POINT(pos.X, pos.Y);
            var sz = new Native.SIZE(size.Width, size.Height);
            var src = new Native.POINT(0, 0);
            var blend = new Native.BLENDFUNCTION
            {
                BlendOp = Native.AC_SRC_OVER, SourceConstantAlpha = (byte)Math.Max(20, Math.Min(255, opacityPct * 255 / 100)), AlphaFormat = Native.AC_SRC_ALPHA
            };
            IntPtr screen = Native.GetDC(IntPtr.Zero);
            try
            {
                if (!Native.UpdateLayeredWindow(Handle, screen, ref dst, ref sz, memDc, ref src, 0, ref blend, Native.ULW_ALPHA))
                    Log.Throttled("ulw", "UpdateLayeredWindow failed: " + System.Runtime.InteropServices.Marshal.GetLastWin32Error(), 120);
            }
            finally { Native.ReleaseDC(IntPtr.Zero, screen); }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                FreeSurface();
                if (valueFont != null) valueFont.Dispose();
                if (labelFont != null) labelFont.Dispose();
                brush.Dispose(); shadow.Dispose(); bgBrush.Dispose();
                if (edgePen != null) edgePen.Dispose();
                if (graphPen != null) graphPen.Dispose();
                if (graphBase != null) graphBase.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
