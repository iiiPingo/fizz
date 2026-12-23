using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Windows.Forms;

namespace Fizz
{
    /// <summary>
    /// The Sessions page: recent sessions on the left, a simple summary (4 cards + an FPS and temps chart) on the right,
    /// and a collapsed "Advanced details" section with more numbers, a spikes chart, notes and a compare table.
    /// Everything is custom drawn, so there are no native white controls.
    /// </summary>
    internal sealed class SessionsView : Panel
    {
        readonly SessionStore store;
        readonly float scale;
        readonly SessionList list;
        readonly SessionDetail detail;
        readonly RoundButton delBtn, clearBtn, copyBtn, exportBtn;
        readonly Timer clearTimer = new Timer { Interval = 3000 };
        bool clearArmed, trackingEnabled;
        List<SessionRecord> records = new List<SessionRecord>();
        internal readonly Font FTitle, FSemi, FBody, FSmall, FBig;

        public event Action<SessionRecord> ExportRequested;
        public event Action<string> StatusMessage;

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        int S(float v) { return (int)Math.Round(v * scale); }

        public SessionsView(SessionStore store, float scale)
        {
            this.store = store;
            this.scale = scale <= 0 ? 1f : scale;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            FTitle = Theme.UiTitle(13f);
            FSemi = Theme.UiSemi(10f);
            FBody = Theme.Ui(9.5f);
            FSmall = Theme.Ui(8.5f);
            FBig = Theme.UiSemi(16f);
            Font = FBody;

            list = new SessionList(this, this.scale);
            detail = new SessionDetail(this, this.scale);
            delBtn = Btn("Delete");
            clearBtn = Btn("Clear all");
            copyBtn = Btn("Copy image");
            exportBtn = Btn("Export diagnostic");
            Controls.Add(list);
            Controls.Add(detail);

            list.SelectionChanged += () => detail.SetRecord(Full(list.Selected), records);
            list.DeleteRequested += DeleteSelected;
            delBtn.Click += (s, e) => DeleteSelected();
            clearBtn.Click += (s, e) => ClearClicked();
            clearTimer.Tick += (s, e) => DisarmClear();
            copyBtn.Click += (s, e) => CopyImage();
            exportBtn.Click += (s, e) =>
            {
                var r = detail.Record;
                var h = ExportRequested;
                if (r != null && h != null) h(r);
            };
            if (store != null) store.Changed += OnStoreChanged;
            DoLayout();
            Reload();
        }

        RoundButton Btn(string text)
        {
            var b = new RoundButton { Text = text, ForeColor = Theme.Text, BackColor = Theme.ControlBg, Font = FBody, Height = S(30) };
            Controls.Add(b);
            return b;
        }

        public bool TrackingEnabled
        {
            get { return trackingEnabled; }
            set { trackingEnabled = value; detail.Invalidate(); Invalidate(); }
        }

        void OnStoreChanged()
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                if (InvokeRequired) BeginInvoke(new Action(Reload));
                else Reload();
            }
            catch (InvalidOperationException) { }
        }

        /// <summary>Re-reads the list of sessions and keeps the selected one (by Id) when it still exists.</summary>
        public void Reload()
        {
            if (IsDisposed) return;
            string keep = list.Selected != null ? list.Selected.Id : null;
            List<SessionRecord> fresh = null;
            try { if (store != null) fresh = store.List(); }
            catch (Exception ex) { Log.Error("SessionsView.Reload", ex); }
            records = fresh ?? new List<SessionRecord>();
            records.RemoveAll(r => r == null);
            records.Sort((a, b) => b.StartedUtc.CompareTo(a.StartedUtc));
            int sel = records.Count > 0 ? 0 : -1;
            if (keep != null)
                for (int i = 0; i < records.Count; i++) if (records[i].Id == keep) { sel = i; break; }
            list.SetItems(records, sel);
            detail.SetRecord(Full(list.Selected), records);
            bool any = records.Count > 0;
            delBtn.Enabled = any; clearBtn.Enabled = any; copyBtn.Enabled = any; exportBtn.Enabled = any;
            Invalidate();
        }

        /// <summary>Selects a run and, when there is an earlier benchmark to compare it with, scrolls to the comparison.</summary>
        public void ShowRun(string id)
        {
            Reload();
            int i = records.FindIndex(r => r.Id == id);
            if (i < 0) return;
            list.SetItems(records, i);
            detail.SetRecord(Full(list.Selected), records);
            detail.ShowComparison();
            Invalidate();
        }

        /// <summary>The list may hold light records; load the full one (with points) when needed.</summary>
        SessionRecord Full(SessionRecord r)
        {
            if (r == null) return null;
            if ((r.Points == null || r.Points.Count == 0) && store != null && !string.IsNullOrEmpty(r.Id))
            {
                try
                {
                    var full = store.Load(r.Id);
                    if (full != null)
                    {
                        int i = records.IndexOf(r);
                        if (i >= 0) records[i] = full;
                        list.Replace(r, full);
                        return full;
                    }
                }
                catch (Exception ex) { Log.Error("SessionsView.Load", ex); }
            }
            return r;
        }

        void DeleteSelected()
        {
            var r = list.Selected;
            if (r == null || store == null) return;
            bool ok = false;
            try { ok = store.Delete(r.Id); } catch (Exception ex) { Log.Error("SessionsView.Delete", ex); }
            Reload();
            Say(ok ? "Session deleted." : "Couldn't delete that session.");
        }

        void ClearClicked()
        {
            if (!clearArmed)
            {
                clearArmed = true;
                clearBtn.Text = "Click again to clear";
                clearBtn.Invalidate();
                clearTimer.Stop(); clearTimer.Start();
                return;
            }
            DisarmClear();
            int n = 0;
            try { if (store != null) n = store.ClearAll(); } catch (Exception ex) { Log.Error("SessionsView.ClearAll", ex); }
            Reload();
            Say(n == 1 ? "Cleared 1 session." : "Cleared " + n + " sessions.");
        }

        void DisarmClear()
        {
            clearTimer.Stop();
            clearArmed = false;
            clearBtn.Text = "Clear all";
            clearBtn.Invalidate();
        }

        void Say(string text) { var h = StatusMessage; if (h != null) h(text); }

        void CopyImage()
        {
            var r = detail.Record;
            if (r == null) return;
            try
            {
                using (var bmp = RenderSummaryImage(r))
                    Clipboard.SetImage(bmp);
                Say("Summary image copied to the clipboard.");
            }
            catch (Exception ex)
            {
                Log.Error("SessionsView.CopyImage", ex);
                Say("Couldn't copy the image.");
            }
        }

        // ---------------- layout ----------------

        internal int LeftWidth { get { return S(196); } }
        internal int HeaderHeight { get { return S(52); } }

        protected override void OnResize(EventArgs e) { base.OnResize(e); DoLayout(); }

        void DoLayout()
        {
            if (list == null) return;
            int w = ClientSize.Width, h = ClientSize.Height, pad = S(16), gap = S(16);
            int lw = LeftWidth, btnY = h - pad - S(30);
            list.SetBounds(pad, pad, lw, Math.Max(S(40), btnY - pad - S(8)));
            int half = (lw - S(8)) / 2;
            delBtn.SetBounds(pad, btnY, half, S(30));
            clearBtn.SetBounds(pad + half + S(8), btnY, lw - half - S(8), S(30));
            int rx = pad + lw + gap, rw = Math.Max(S(80), w - rx - pad);
            int ew = S(132), cw = S(100);
            exportBtn.SetBounds(rx + rw - ew, pad + S(6), ew, S(30));
            copyBtn.SetBounds(exportBtn.Left - S(8) - cw, pad + S(6), cw, S(30));
            detail.SetBounds(rx, pad + HeaderHeight, rw, Math.Max(S(40), h - pad * 2 - HeaderHeight));
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            Theme.Back(g, this);
            var r = detail.Record;
            int x = detail.Left, y = S(16);
            if (r == null) return;
            float maxW = Math.Max(10, copyBtn.Left - x - S(8));
            Draw.Text(g, string.IsNullOrEmpty(r.GameLabel) ? "Unknown game" : r.GameLabel, FTitle, Theme.Text, new RectangleF(x, y, maxW, S(24)));
            Draw.Text(g, (r.Benchmark ? "Benchmark · " : "") + WhenText(r) + " · " + FormatDuration(r.DurationS) + (r.Finished ? "" : " · still recording"), FSmall, Theme.Sub,
                new RectangleF(x, y + S(25), maxW, S(18)));
        }

        // ---------------- summary image (Copy image) ----------------

        internal Bitmap RenderSummaryImage(SessionRecord r)
        {
            const int W = 900, H = 420;
            var bmp = new Bitmap(W, H);
            try
            {
                using (var g = Graphics.FromImage(bmp))
                using (var fTitle = new Font(FTitle.FontFamily, 20f, FTitle.Style, GraphicsUnit.Pixel))
                using (var fSub = new Font(FBody.FontFamily, 13f, FBody.Style, GraphicsUnit.Pixel))
                using (var fSmall = new Font(FSmall.FontFamily, 11f, FSmall.Style, GraphicsUnit.Pixel))
                using (var fBig = new Font(FBig.FontFamily, 22f, FBig.Style, GraphicsUnit.Pixel))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    using (var b = new SolidBrush(Theme.IsLight ? Theme.Bg : Color.FromArgb(24, 24, 26))) g.FillRectangle(b, 0, 0, W, H);
                    Draw.Text(g, string.IsNullOrEmpty(r.GameLabel) ? "Unknown game" : r.GameLabel, fTitle, Theme.Text, new RectangleF(24, 18, 600, 28));
                    Draw.Text(g, WhenText(r) + " · " + FormatDuration(r.DurationS), fSub, Theme.Sub, new RectangleF(24, 48, 600, 20));
                    Draw.Cards(g, new RectangleF(24, 80, W - 48, 74), r, fSmall, fBig, 12f);
                    Draw.Text(g, "FPS & Temps", fSub, Theme.Sub, new RectangleF(24, 168, 300, 20));
                    var chart = new RectangleF(24, 192, W - 48, 186);
                    var series = ChartSeries.Build(r, (int)chart.Width);
                    Draw.TimelineChart(g, chart, r, series, fSmall, 1f);
                    Draw.Text(g, "Fizz", fSub, Theme.AccentText, new RectangleF(W - 80, H - 32, 56, 20), StringAlignment.Far);
                }
            }
            catch { bmp.Dispose(); throw; }
            return bmp;
        }

        // ---------------- formatting (pure) ----------------

        /// <summary>"45 s", "42 min", "1 h 5 min", "2 h".</summary>
        internal static string FormatDuration(int seconds)
        {
            if (seconds < 0) seconds = 0;
            if (seconds < 60) return seconds.ToString(Inv) + " s";
            int mins = seconds / 60;
            if (mins < 60) return mins.ToString(Inv) + " min";
            int h = mins / 60, m = mins % 60;
            return m == 0 ? h.ToString(Inv) + " h" : h.ToString(Inv) + " h " + m.ToString(Inv) + " min";
        }

        /// <summary>"01:15" under an hour, "1:01:15" from an hour on.</summary>
        internal static string MmSs(int seconds)
        {
            if (seconds < 0) seconds = 0;
            int h = seconds / 3600, m = (seconds / 60) % 60, s = seconds % 60;
            if (h > 0) return h.ToString(Inv) + ":" + m.ToString("00", Inv) + ":" + s.ToString("00", Inv);
            return m.ToString("00", Inv) + ":" + s.ToString("00", Inv);
        }

        internal static string WhenText(SessionRecord r)
        {
            if (r.StartedUtc == DateTime.MinValue) return "--";
            var t = r.StartedUtc.Kind == DateTimeKind.Local ? r.StartedUtc : DateTime.SpecifyKind(r.StartedUtc, DateTimeKind.Utc).ToLocalTime();
            return t.ToString("MMM d, HH:mm", Inv);
        }

        internal static string Whole(float v) { return float.IsNaN(v) || float.IsInfinity(v) ? "--" : Math.Round(v).ToString("0", Inv); }
        internal static string Deg(float v) { return float.IsNaN(v) ? "--" : Whole(v) + "°"; }
        internal static string Ms(float v) { return float.IsNaN(v) ? "--" : v.ToString("0.0", Inv) + " ms"; }
        internal static string Gb(float mb) { return float.IsNaN(mb) ? "--" : (mb / 1024f).ToString("0.0", Inv) + " GB"; }
        internal static string Watts(float v) { return float.IsNaN(v) ? "--" : Whole(v) + " W"; }
        internal static string Pct(float v) { return float.IsNaN(v) ? "--" : Whole(v) + "%"; }
        internal static string Pair(string a, string b) { return a == "--" && b == "--" ? "--" : a + " / " + b; }

        internal static string TempsText(SessionSummaryStats s)
        {
            if (s == null || (float.IsNaN(s.MaxCpuTemp) && float.IsNaN(s.MaxGpuTemp))) return "--";
            return "CPU " + Deg(s.MaxCpuTemp) + " · GPU " + Deg(s.MaxGpuTemp);
        }

        internal string EmptyHint
        {
            get
            {
                return trackingEnabled ? "No sessions yet. Play a game for at least a minute."
                                       : "Session tracking is off. Turn it on above, or use the benchmark shortcut in a game.";
            }
        }

        internal bool HasRecords { get { return records.Count > 0; } }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (store != null) store.Changed -= OnStoreChanged;
                clearTimer.Dispose();
                FTitle.Dispose(); FSemi.Dispose(); FBody.Dispose(); FSmall.Dispose(); FBig.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>Shared drawing for the view and the copied summary image.</summary>
    internal static class Draw
    {
        static readonly StringFormat Ellipsis = MakeFormat(StringAlignment.Near);
        static readonly StringFormat EllipsisFar = MakeFormat(StringAlignment.Far);
        static readonly StringFormat EllipsisCenter = MakeFormat(StringAlignment.Center);
        internal static readonly Color Cool = Color.FromArgb(76, 168, 255);
        internal static readonly Color Good = Color.FromArgb(95, 208, 104);

        static StringFormat MakeFormat(StringAlignment a)
        {
            return new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter, Alignment = a, LineAlignment = StringAlignment.Near };
        }

        public static void Text(Graphics g, string s, Font f, Color c, RectangleF r, StringAlignment align = StringAlignment.Near)
        {
            if (string.IsNullOrEmpty(s) || r.Width <= 0) return;
            using (var b = new SolidBrush(c))
                g.DrawString(s, f, b, r, align == StringAlignment.Far ? EllipsisFar : align == StringAlignment.Center ? EllipsisCenter : Ellipsis);
        }

        public static Color GoodColor { get { return Theme.IsLight ? Color.FromArgb(30, 130, 60) : Good; } }

        public static Color TempCpu { get { return Color.FromArgb(Theme.IsLight ? 230 : 190, Theme.Warn); } }
        public static Color TempGpu { get { return Color.FromArgb(Theme.IsLight ? 230 : 190, Cool); } }

        /// <summary>The 4 summary cards in one row.</summary>
        public static void Cards(Graphics g, RectangleF area, SessionRecord r, Font label, Font value, float gap)
        {
            var s = r.Summary ?? new SessionSummaryStats();
            string[] names = { "Avg FPS", "1% Low", "Max Temps", "Smoothness" };
            string[] vals = { SessionsView.Whole(s.AvgFps), SessionsView.Whole(s.Low1), SessionsView.TempsText(s), SessionsView.Pct(s.Smoothness) };
            float w = (area.Width - gap * 3) / 4f;
            for (int i = 0; i < 4; i++)
            {
                var c = new RectangleF(area.X + i * (w + gap), area.Y, w, area.Height);
                float rad = Math.Min(10f, c.Height * 0.18f);
                Surface.Card(g, c, rad, Theme.Card);
                Ui.Stroke(g, c, Theme.Border, rad);
                float pad = c.Height * 0.16f;
                Text(g, names[i], label, Theme.Sub, new RectangleF(c.X + pad, c.Y + pad * 0.9f, c.Width - pad * 2, label.GetHeight(g) + 2));
                // the temps card holds more text: use a smaller font so it fits
                if (i == 2 && vals[i].Length > 8)
                {
                    using (var small = new Font(value.FontFamily, value.Size * 0.62f, value.Style, value.Unit))
                        Text(g, vals[i], small, Theme.Text, new RectangleF(c.X + pad, c.Bottom - pad - small.GetHeight(g) - c.Height * 0.04f, c.Width - pad * 2, small.GetHeight(g) + 2));
                }
                else Text(g, vals[i], value, Theme.Text, new RectangleF(c.X + pad, c.Bottom - pad - value.GetHeight(g), c.Width - pad * 2, value.GetHeight(g) + 2));
            }
        }

        static float NiceMax(float max)
        {
            if (float.IsNaN(max) || max <= 0) return 60;
            float step = max <= 60 ? 10 : max <= 150 ? 30 : max <= 300 ? 60 : 120;
            return (float)Math.Ceiling(max / step) * step;
        }

        /// <summary>FPS (left axis, accent) and CPU / GPU temps (right axis 30..100°C) over time, with gridlines and time labels.</summary>
        public static void TimelineChart(Graphics g, RectangleF area, SessionRecord r, ChartSeries s, Font small, float k)
        {
            float left = 34 * k, right = 34 * k, bottom = 18 * k, top = 6 * k;
            var plot = new RectangleF(area.X + left, area.Y + top, Math.Max(10, area.Width - left - right), Math.Max(10, area.Height - top - bottom));
            float fpsMax = NiceMax(s.MaxFps);
            var oldSmooth = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.None;
            using (var grid = new Pen(Theme.Border, 1f))
            {
                for (int i = 0; i <= 4; i++)
                {
                    float y = (float)Math.Round(plot.Bottom - plot.Height * i / 4f);
                    g.DrawLine(grid, plot.Left, y, plot.Right, y);
                    Text(g, ((int)(fpsMax * i / 4f)).ToString(CultureInfo.InvariantCulture), small, Theme.Dim,
                        new RectangleF(area.X, y - small.GetHeight(g) / 2, left - 6 * k, small.GetHeight(g) + 2), StringAlignment.Far);
                    Text(g, ((int)(30 + 70 * i / 4f)).ToString(CultureInfo.InvariantCulture) + "°", small, Theme.Dim,
                        new RectangleF(plot.Right + 6 * k, y - small.GetHeight(g) / 2, right - 6 * k, small.GetHeight(g) + 2));
                }
            }
            int dur = Math.Max(1, s.Duration);
            for (int i = 0; i <= 4; i++)
            {
                float x = plot.Left + plot.Width * i / 4f;
                var align = i == 0 ? StringAlignment.Near : i == 4 ? StringAlignment.Far : StringAlignment.Center;
                float bw = 60 * k;
                float bx = align == StringAlignment.Near ? x : align == StringAlignment.Far ? x - bw : x - bw / 2;
                Text(g, SessionsView.MmSs(s.T0 + dur * i / 4), small, Theme.Dim, new RectangleF(bx, plot.Bottom + 3 * k, bw, small.GetHeight(g) + 2), align);
            }
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (s.Count > 0)
            {
                var oldClip = g.Clip;
                g.SetClip(new RectangleF(plot.X - 1, plot.Y - 2, plot.Width + 2, plot.Height + 4));
                Line(g, plot, s, s.Cpu, 30, 100, TempCpu, Math.Max(1f, 1.2f * k));
                Line(g, plot, s, s.Gpu, 30, 100, TempGpu, Math.Max(1f, 1.2f * k));
                Line(g, plot, s, s.Fps, 0, fpsMax, Theme.Accent, Math.Max(1.5f, 2f * k));
                g.Clip = oldClip;
                oldClip.Dispose();
            }
            g.SmoothingMode = oldSmooth;
        }

        static void Line(Graphics g, RectangleF plot, ChartSeries s, float[] v, float lo, float hi, Color c, float width)
        {
            var pts = new List<PointF>(s.Count);
            using (var p = new Pen(c, width) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                for (int i = 0; i <= s.Count; i++)
                {
                    bool ok = i < s.Count && !float.IsNaN(v[i]);
                    if (ok)
                    {
                        float x = s.X(i, plot), y = plot.Bottom - plot.Height * Math.Max(0, Math.Min(1, (v[i] - lo) / (hi - lo)));
                        pts.Add(new PointF(x, y));
                    }
                    else if (pts.Count > 0)
                    {
                        if (pts.Count == 1) g.DrawLine(p, pts[0].X - 0.5f, pts[0].Y, pts[0].X + 0.5f, pts[0].Y);
                        else g.DrawLines(p, pts.ToArray());
                        pts.Clear();
                    }
                }
            }
        }

        /// <summary>Bars of the worst frame per bucket; bars above 2x the median frametime in red, a dashed 2x line.</summary>
        public static void SpikesChart(Graphics g, RectangleF area, ChartSeries s, Font small, float k)
        {
            float left = 34 * k, bottom = 4 * k;
            var plot = new RectangleF(area.X + left, area.Y + 4 * k, Math.Max(10, area.Width - left - 6 * k), Math.Max(10, area.Height - 8 * k - bottom));
            float limit = float.IsNaN(s.MedianMs) ? float.NaN : s.MedianMs * 2;
            float max = Math.Max(float.IsNaN(s.PeakMs) ? 0 : s.PeakMs, float.IsNaN(limit) ? 0 : limit * 1.25f);
            if (max <= 0) max = 33.3f;
            max = (float)Math.Ceiling(max / 5) * 5;
            using (var grid = new Pen(Theme.Border, 1f))
            {
                g.DrawLine(grid, plot.Left, plot.Bottom, plot.Right, plot.Bottom);
                g.DrawLine(grid, plot.Left, plot.Top, plot.Right, plot.Top);
            }
            Text(g, max.ToString("0", CultureInfo.InvariantCulture) + " ms", small, Theme.Dim, new RectangleF(area.X, plot.Top - small.GetHeight(g) / 2, left - 4 * k, small.GetHeight(g) + 2), StringAlignment.Far);
            Text(g, "0", small, Theme.Dim, new RectangleF(area.X, plot.Bottom - small.GetHeight(g) / 2, left - 4 * k, small.GetHeight(g) + 2), StringAlignment.Far);
            if (s.Count == 0) return;
            float bw = Math.Max(1f, plot.Width / s.Count - (s.Count < plot.Width / 3 ? 1 : 0));
            using (var calm = new SolidBrush(Color.FromArgb(110, Theme.Sub)))
            using (var hot = new SolidBrush(Theme.Red))
            {
                for (int i = 0; i < s.Count; i++)
                {
                    float v = s.Spike[i];
                    if (float.IsNaN(v) || v <= 0) continue;
                    float h = plot.Height * Math.Min(1f, v / max);
                    float x = plot.Left + plot.Width * i / s.Count;
                    g.FillRectangle(!float.IsNaN(limit) && v > limit ? hot : calm, x, plot.Bottom - h, bw, h);
                }
            }
            if (!float.IsNaN(limit) && limit < max)
            {
                float y = plot.Bottom - plot.Height * limit / max;
                using (var dash = new Pen(Color.FromArgb(160, Theme.Red), 1f) { DashStyle = DashStyle.Dash })
                    g.DrawLine(dash, plot.Left, y, plot.Right, y);
                Text(g, "2x median", small, Theme.Dim, new RectangleF(plot.Right - 90 * k, y - small.GetHeight(g) - 1, 90 * k, small.GetHeight(g) + 2), StringAlignment.Far);
            }
        }
    }

    /// <summary>A session's points squeezed to at most one value per pixel column (average per bucket, NaN gaps kept).</summary>
    internal sealed class ChartSeries
    {
        public int Count, T0, Duration;
        public float[] Fps, Cpu, Gpu, Spike;
        public int[] T;                 // the bucket's middle time (seconds)
        public float MaxFps = float.NaN, MedianMs = float.NaN, PeakMs = float.NaN;

        public float X(int i, RectangleF plot)
        {
            if (Duration <= 0) return plot.Left + plot.Width / 2;
            return plot.Left + plot.Width * (T[i] - T0) / (float)Duration;
        }

        public static ChartSeries Build(SessionRecord r, int columns)
        {
            var s = new ChartSeries();
            var pts = r != null ? r.Points : null;
            int n = pts == null ? 0 : pts.Count;
            columns = Math.Max(1, columns);
            int buckets = Math.Min(n, columns);
            s.Count = buckets;
            s.Fps = new float[buckets]; s.Cpu = new float[buckets]; s.Gpu = new float[buckets]; s.Spike = new float[buckets]; s.T = new int[buckets];
            if (n == 0) { s.Duration = r != null ? Math.Max(1, r.DurationS) : 1; return s; }
            s.T0 = pts[0] != null ? pts[0].T : 0;
            int tEnd = pts[n - 1] != null ? pts[n - 1].T : s.T0;
            s.Duration = Math.Max(1, tEnd - s.T0);
            var frames = new List<float>(n);
            float maxFps = float.NaN, peak = float.NaN;
            for (int b = 0; b < buckets; b++)
            {
                int from = (int)((long)b * n / buckets), to = (int)((long)(b + 1) * n / buckets);
                double fs = 0, cs = 0, gs = 0; int fn = 0, cn = 0, gn = 0;
                float sp = float.NaN;
                long tSum = 0; int tn = 0;
                for (int i = from; i < to; i++)
                {
                    var p = pts[i];
                    if (p == null) continue;
                    tSum += p.T; tn++;
                    if (!float.IsNaN(p.Fps)) { fs += p.Fps; fn++; }
                    if (!float.IsNaN(p.CpuTemp)) { cs += p.CpuTemp; cn++; }
                    if (!float.IsNaN(p.GpuTemp)) { gs += p.GpuTemp; gn++; }
                    float m = !float.IsNaN(p.MaxFrameMs) ? p.MaxFrameMs : p.FrameMs;
                    if (!float.IsNaN(m) && (float.IsNaN(sp) || m > sp)) sp = m;
                    if (!float.IsNaN(p.FrameMs)) frames.Add(p.FrameMs);
                }
                s.T[b] = tn > 0 ? (int)(tSum / tn) : s.T0;
                s.Fps[b] = fn > 0 ? (float)(fs / fn) : float.NaN;
                s.Cpu[b] = cn > 0 ? (float)(cs / cn) : float.NaN;
                s.Gpu[b] = gn > 0 ? (float)(gs / gn) : float.NaN;
                s.Spike[b] = sp;
                if (!float.IsNaN(s.Fps[b]) && (float.IsNaN(maxFps) || s.Fps[b] > maxFps)) maxFps = s.Fps[b];
                if (!float.IsNaN(sp) && (float.IsNaN(peak) || sp > peak)) peak = sp;
            }
            s.MaxFps = maxFps;
            s.PeakMs = peak;
            if (frames.Count > 0)
            {
                frames.Sort();
                int mid = frames.Count / 2;
                s.MedianMs = frames.Count % 2 == 1 ? frames[mid] : (frames[mid - 1] + frames[mid]) / 2f;
            }
            return s;
        }
    }

    /// <summary>Slim auto-fading scrollbar state shared by the list and the detail pane.</summary>
    internal sealed class FadeBar : IDisposable
    {
        readonly Control owner;
        readonly Timer timer = new Timer { Interval = 30 };
        DateTime shownUtc = DateTime.MinValue;
        public int Alpha;

        public FadeBar(Control owner)
        {
            this.owner = owner;
            timer.Tick += (s, e) =>
            {
                double age = (DateTime.UtcNow - shownUtc).TotalMilliseconds;
                int a = age < 900 ? 255 : (int)Math.Max(0, 255 - (age - 900) * 0.8);
                if (a != Alpha) { Alpha = a; owner.Invalidate(); }
                if (a == 0) timer.Stop();
            };
        }

        public void Poke()
        {
            shownUtc = DateTime.UtcNow;
            Alpha = 255;
            if (!timer.Enabled) timer.Start();
        }

        public void Paint(Graphics g, Rectangle view, int contentH, int offset, float k)
        {
            if (Alpha <= 0 || contentH <= view.Height || view.Height <= 0) return;
            float w = Math.Max(3f, 4 * k);
            float h = Math.Max(20 * k, view.Height * (float)view.Height / contentH);
            float y = view.Top + (view.Height - h) * offset / (float)Math.Max(1, contentH - view.Height);
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Ui.Fill(g, new RectangleF(view.Right - w - 2 * k, y, w, h), Color.FromArgb(Alpha * 150 / 255, Theme.Thumb), w / 2);
            g.SmoothingMode = old;
        }

        public void Dispose() { timer.Dispose(); }
    }

    /// <summary>The recent sessions list (custom painted rows).</summary>
    internal sealed class SessionList : Control
    {
        readonly SessionsView view;
        readonly float k;
        readonly List<SessionRecord> items = new List<SessionRecord>();
        readonly FadeBar bar;
        int selected = -1, hover = -1, offset;

        public event Action SelectionChanged;
        public event Action DeleteRequested;

        int S(float v) { return (int)Math.Round(v * k); }
        int RowH { get { return S(50); } }
        int ContentH { get { return items.Count * RowH + S(8); } }

        public SessionList(SessionsView view, float k)
        {
            this.view = view;
            this.k = k;
            bar = new FadeBar(this);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Hand;
        }

        public SessionRecord Selected { get { return selected >= 0 && selected < items.Count ? items[selected] : null; } }

        public void SetItems(List<SessionRecord> recs, int sel)
        {
            items.Clear();
            items.AddRange(recs);
            selected = sel < items.Count ? sel : -1;
            hover = -1;
            Clamp();
            EnsureVisible(selected);
            Invalidate();
        }

        public void Replace(SessionRecord old, SessionRecord fresh)
        {
            int i = items.IndexOf(old);
            if (i >= 0) items[i] = fresh;
        }

        void Select(int i)
        {
            if (i < 0 || i >= items.Count || i == selected) return;
            selected = i;
            EnsureVisible(i);
            Invalidate();
            var h = SelectionChanged; if (h != null) h();
        }

        void EnsureVisible(int i)
        {
            if (i < 0) return;
            int top = S(4) + i * RowH;
            if (top < offset) offset = top - S(4);
            else if (top + RowH > offset + Height) offset = top + RowH - Height + S(4);
            Clamp();
        }

        void Clamp() { offset = Math.Max(0, Math.Min(offset, Math.Max(0, ContentH - Height))); }

        int RowAt(int y)
        {
            int i = (y + offset - S(4)) / RowH;
            return y + offset - S(4) >= 0 && i >= 0 && i < items.Count ? i : -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = RowAt(e.Y);
            if (h != hover) { hover = h; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            int i = RowAt(e.Y);
            if (i >= 0) Select(i);
            base.OnMouseDown(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            offset -= e.Delta * RowH / 120;
            Clamp();
            bar.Poke();
            hover = RowAt(e.Y);
            Invalidate();
            base.OnMouseWheel(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            return key == Keys.Up || key == Keys.Down || key == Keys.Delete || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Delete) { var h = DeleteRequested; if (h != null) h(); e.Handled = true; }
            else if (e.KeyCode == Keys.Up) { Select(Math.Max(0, selected - 1)); e.Handled = true; }
            else if (e.KeyCode == Keys.Down) { Select(Math.Min(items.Count - 1, selected + 1)); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Clamp(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var all = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            Theme.BehindControl(g, this);
            Ui.Fill(g, all, Theme.Card, S(10));
            Theme.Lit(g, all, S(10));
            if (items.Count == 0)
            {
                Draw.Text(g, "No sessions", view.FBody, Theme.Dim, new RectangleF(S(14), S(14), Width - S(28), S(20)));
                return;
            }
            var clip = g.Clip;
            using (var path = Ui.Round(new RectangleF(1, 1, Width - 2, Height - 2), S(10))) g.SetClip(path);
            int first = Math.Max(0, (offset - S(4)) / RowH), pad = S(6);
            for (int i = first; i < items.Count; i++)
            {
                int y = S(4) + i * RowH - offset;
                if (y > Height) break;
                var r = items[i];
                var row = new RectangleF(pad, y + 1, Width - pad * 2, RowH - 2);
                if (i == selected)
                {
                    Ui.Fill(g, row, Theme.Selected, S(8));
                    Ui.Fill(g, new RectangleF(row.X + S(3), row.Y + row.Height * 0.25f, S(3), row.Height * 0.5f), Theme.Accent, S(1.5f));
                }
                else if (i == hover) Ui.Fill(g, row, Theme.Hover, S(8));
                float tx = row.X + S(14), tw = row.Width - S(20);
                float tagW = r.Benchmark ? S(44) : 0;
                Draw.Text(g, string.IsNullOrEmpty(r.GameLabel) ? "Unknown game" : r.GameLabel, view.FSemi, Theme.Text, new RectangleF(tx, row.Y + S(6), tw - tagW, S(20)));
                if (r.Benchmark) Draw.Text(g, "Bench", view.FSmall, Theme.AccentText, new RectangleF(tx + tw - tagW, row.Y + S(8), tagW, S(18)), StringAlignment.Far);
                string sub = SessionsView.WhenText(r) + " · " + SessionsView.FormatDuration(r.DurationS);
                if (r.Summary != null && !float.IsNaN(r.Summary.AvgFps)) sub += " · " + SessionsView.Whole(r.Summary.AvgFps) + " FPS avg";
                Draw.Text(g, sub, view.FSmall, Theme.Sub, new RectangleF(tx, row.Y + S(26), tw, S(18)));
            }
            g.Clip = clip;
            clip.Dispose();
            bar.Paint(g, new Rectangle(0, S(6), Width, Height - S(12)), ContentH, offset, k);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) bar.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>Right side: cards, timeline chart, and the collapsible advanced section. Scrolls when expanded.</summary>
    internal sealed class SessionDetail : Control
    {
        readonly SessionsView view;
        readonly float k;
        readonly FadeBar bar;
        readonly DarkCombo compareBox = new DarkCombo();
        SessionRecord record, other;
        List<SessionRecord> sameGame = new List<SessionRecord>();
        bool expanded, advHover;
        int offset, contentH, hoverX = -1;

        // layout in content coordinates (y not shifted by the scroll offset)
        Rectangle cardsR, chartTitleR, chartR, advR, gridR, spikesTitleR, spikesR, notesR, compareTitleR, compareBoxR, tableR;
        List<string> notes = new List<string>();
        List<SessionDelta> deltas;

        // chart cache
        ChartSeries series, spikes;
        SessionRecord seriesFor;
        int seriesW = -1;

        sealed class RunItem
        {
            public SessionRecord R;
            public override string ToString() { return (R.Benchmark ? "Bench · " : "") + SessionsView.WhenText(R) + " · " + SessionsView.FormatDuration(R.DurationS); }
        }

        int S(float v) { return (int)Math.Round(v * k); }

        public SessionDetail(SessionsView view, float k)
        {
            this.view = view;
            this.k = k;
            bar = new FadeBar(this);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
            compareBox.Font = view.FBody;
            compareBox.Visible = false;
            compareBox.SelectedIndexChanged += (s, e) =>
            {
                var it = compareBox.SelectedItem as RunItem;
                other = it != null ? it.R : null;
                deltas = null;
                if (other != null && record != null)
                {
                    try { deltas = SessionStore.Compare(other, record); } // B minus A: this run minus the other one
                    catch (Exception ex) { Log.Error("SessionsView.Compare", ex); }
                }
                Relayout();
            };
            Controls.Add(compareBox);
        }

        public SessionRecord Record { get { return record; } }

        public void SetRecord(SessionRecord r, List<SessionRecord> all)
        {
            record = r;
            other = null;
            deltas = null;
            offset = 0;
            hoverX = -1;
            notes = new List<string>();
            sameGame = new List<SessionRecord>();
            if (r != null)
            {
                try { notes = SessionStore.PerformanceNotes(r) ?? new List<string>(); } catch (Exception ex) { Log.Error("SessionsView.Notes", ex); }
                try
                {
                    var same = SessionStore.SameGame(all ?? new List<SessionRecord>(), r.Game) ?? new List<SessionRecord>();
                    foreach (var x in same) if (x != null && x != r && x.Id != r.Id) sameGame.Add(x);
                }
                catch (Exception ex) { Log.Error("SessionsView.SameGame", ex); }
            }
            compareBox.SelectedIndex = -1;
            compareBox.Items.Clear();
            foreach (var x in sameGame) compareBox.Items.Add(new RunItem { R = x });
            compareBox.Invalidate();
            series = spikes = null;
            seriesFor = null;
            // a benchmark run starts out compared with the run before it
            if (r != null && r.Benchmark)
            {
                var before = SessionStore.PreviousBenchmark(sameGame, r);
                if (before != null) compareBox.SelectedIndex = sameGame.IndexOf(before);
            }
            Relayout();
        }

        /// <summary>Opens the advanced section and scrolls down to the compare table.</summary>
        public void ShowComparison()
        {
            if (record == null) return;
            expanded = true;
            Relayout();
            offset = Math.Max(0, contentH - Height);
            PlaceCombo();
            Invalidate();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Relayout(); }

        void Relayout()
        {
            int w = Width, y = 0;
            cardsR = new Rectangle(0, y, w, S(76));
            y += cardsR.Height + S(14);
            chartTitleR = new Rectangle(0, y, w, S(20));
            y += S(22);
            int chartH = Math.Max(S(150), Height - y - S(36) - S(12));
            if (chartH > S(300)) chartH = S(300);
            chartR = new Rectangle(0, y, w, chartH);
            y += chartH + S(12);
            advR = new Rectangle(0, y, w, S(34));
            y += advR.Height;
            if (expanded && record != null)
            {
                y += S(10);
                gridR = new Rectangle(0, y, w, S(3 * 44 + 2 * 8));
                y += gridR.Height + S(16);
                spikesTitleR = new Rectangle(0, y, w, S(20));
                y += S(22);
                spikesR = new Rectangle(0, y, w, S(110));
                y += spikesR.Height + S(16);
                notesR = new Rectangle(0, y, w, S(20) + Math.Max(1, notes.Count) * S(22));
                y += notesR.Height + S(12);
                if (sameGame.Count > 0)
                {
                    compareTitleR = new Rectangle(0, y, w, S(20));
                    y += S(24);
                    compareBoxR = new Rectangle(0, y, Math.Min(w, S(260)), S(30));
                    y += S(38);
                    int rows = deltas != null ? deltas.Count + 1 : 0;
                    tableR = new Rectangle(0, y, w, rows * S(24));
                    y += tableR.Height + S(12);
                }
            }
            contentH = y + S(4);
            offset = Math.Max(0, Math.Min(offset, Math.Max(0, contentH - Height)));
            PlaceCombo();
            Invalidate();
        }

        void PlaceCombo()
        {
            bool show = expanded && record != null && sameGame.Count > 0;
            if (show)
            {
                compareBox.SetBounds(compareBoxR.X, compareBoxR.Y - offset, compareBoxR.Width, compareBoxR.Height);
                show = compareBox.Bottom > 0 && compareBox.Top < Height;
            }
            if (compareBox.Visible != show) compareBox.Visible = show;
        }

        ChartSeries Series(int width)
        {
            if (series == null || seriesFor != record || seriesW != width)
            {
                series = ChartSeries.Build(record, width);
                seriesFor = record;
                seriesW = width;
                spikes = null;
            }
            return series;
        }

        ChartSeries Spikes(int width)
        {
            if (spikes == null) spikes = ChartSeries.Build(record, Math.Max(1, width / Math.Max(2, S(3))));
            return spikes;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (contentH > Height)
            {
                offset = Math.Max(0, Math.Min(contentH - Height, offset - e.Delta * S(60) / 120));
                bar.Poke();
                PlaceCombo();
                Invalidate();
            }
            base.OnMouseWheel(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int cy = e.Y + offset;
            bool onAdv = advR.Contains(e.X, cy);
            int hx = chartR.Contains(e.X, cy) ? e.X : -1;
            Cursor = onAdv ? Cursors.Hand : Cursors.Default;
            if (onAdv != advHover || hx != hoverX) { advHover = onAdv; hoverX = hx; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (advHover || hoverX >= 0) { advHover = false; hoverX = -1; Invalidate(); }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (record != null && advR.Contains(e.X, e.Y + offset))
            {
                expanded = !expanded;
                if (!expanded) offset = 0;
                Relayout();
                if (expanded) bar.Poke();
            }
            base.OnMouseDown(e);
        }

        Rectangle Sh(Rectangle r) { return new Rectangle(r.X, r.Y - offset, r.Width, r.Height); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            Theme.Back(g, this);
            if (record == null)
            {
                string hint = view.HasRecords ? "Pick a session on the left." : view.EmptyHint;
                Draw.Text(g, hint, view.FBody, Theme.Sub, new RectangleF(0, S(8), Width, S(44)));
                return;
            }

            Draw.Cards(g, Sh(cardsR), record, view.FSmall, view.FBig, S(8));

            var ct = Sh(chartTitleR);
            Draw.Text(g, "FPS & Temps", view.FSemi, Theme.Text, ct);
            Legend(g, ct);
            var cr = Sh(chartR);
            Surface.Card(g, cr, S(10), Theme.Card);
            Ui.Stroke(g, cr, Theme.Border, S(10));
            var inner = new RectangleF(cr.X + S(6), cr.Y + S(8), cr.Width - S(12), cr.Height - S(14));
            var s = Series(Math.Max(1, (int)inner.Width - S(68)));
            Draw.TimelineChart(g, inner, record, s, view.FSmall, k);
            if (hoverX >= 0) Scrub(g, inner, s);

            var ar = Sh(advR);
            if (advHover) Ui.Fill(g, new RectangleF(ar.X, ar.Y + S(2), ar.Width, ar.Height - S(4)), Theme.Hover, S(8));
            Chevron(g, ar.X + S(14), ar.Y + ar.Height / 2f, expanded);
            Draw.Text(g, "Advanced details", view.FSemi, Theme.Text, new RectangleF(ar.X + S(28), ar.Y + (ar.Height - S(20)) / 2f, ar.Width - S(30), S(20)));

            if (expanded)
            {
                PaintGrid(g, Sh(gridR));
                Draw.Text(g, "Frametime spikes", view.FSemi, Theme.Text, Sh(spikesTitleR));
                var sr = Sh(spikesR);
                Surface.Card(g, sr, S(10), Theme.Card);
                Ui.Stroke(g, sr, Theme.Border, S(10));
                Draw.SpikesChart(g, new RectangleF(sr.X + S(6), sr.Y + S(6), sr.Width - S(12), sr.Height - S(12)), Spikes(sr.Width - S(52)), view.FSmall, k);
                PaintNotes(g, Sh(notesR));
                if (sameGame.Count > 0)
                {
                    Draw.Text(g, "Compare with another run", view.FSemi, Theme.Text, Sh(compareTitleR));
                    if (other == null)
                        Draw.Text(g, "Pick a run to compare", view.FSmall, Theme.Dim,
                            new RectangleF(compareBoxR.Right + S(12), compareBoxR.Y - offset + S(7), Math.Max(10, Width - compareBoxR.Right - S(12)), S(18)));
                    if (deltas != null) PaintTable(g, Sh(tableR));
                }
            }
            bar.Paint(g, ClientRectangle, contentH, offset, k);
        }

        void Legend(Graphics g, Rectangle r)
        {
            string[] names = { "FPS", "CPU", "GPU" };
            Color[] cols = { Theme.Accent, Draw.TempCpu, Draw.TempGpu };
            float x = r.Right;
            for (int i = names.Length - 1; i >= 0; i--)
            {
                float tw = g.MeasureString(names[i], view.FSmall).Width;
                x -= tw;
                Draw.Text(g, names[i], view.FSmall, Theme.Sub, new RectangleF(x, r.Y + S(2), tw + 2, S(18)));
                x -= S(14);
                using (var b = new SolidBrush(cols[i])) g.FillEllipse(b, x, r.Y + S(7), S(8), S(8));
                x -= S(12);
            }
        }

        void Scrub(Graphics g, RectangleF inner, ChartSeries s)
        {
            var pts = record.Points;
            if (pts == null || pts.Count == 0) return;
            var plot = new RectangleF(inner.X + 34 * k, inner.Y + 6 * k, Math.Max(10, inner.Width - 68 * k), Math.Max(10, inner.Height - 24 * k));
            if (hoverX < plot.Left || hoverX > plot.Right) return;
            int t = s.T0 + (int)Math.Round((hoverX - plot.Left) / plot.Width * s.Duration);
            // nearest point by time (points are in time order)
            int lo = 0, hi = pts.Count - 1;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                int mt = pts[mid] != null ? pts[mid].T : 0;
                if (mt < t) lo = mid + 1; else hi = mid;
            }
            if (lo > 0 && pts[lo - 1] != null && pts[lo] != null && Math.Abs(pts[lo - 1].T - t) < Math.Abs(pts[lo].T - t)) lo--;
            var p = pts[lo];
            if (p == null) return;
            float x = plot.Left + plot.Width * (p.T - s.T0) / Math.Max(1, s.Duration);
            using (var line = new Pen(Color.FromArgb(150, Theme.Text), 1f)) g.DrawLine(line, x, plot.Top, x, plot.Bottom);

            string l1 = SessionsView.MmSs(p.T), l2 = SessionsView.Whole(p.Fps) + " FPS", l3 = "CPU " + SessionsView.Deg(p.CpuTemp) + " · GPU " + SessionsView.Deg(p.GpuTemp);
            float tw = Math.Max(g.MeasureString(l3, view.FSmall).Width, g.MeasureString(l2, view.FSemi).Width) + S(20);
            float th = S(62);
            float tx = x + S(10);
            if (tx + tw > inner.Right) tx = x - S(10) - tw;
            float ty = plot.Top + S(4);
            var card = new RectangleF(tx, ty, tw, th);
            Ui.Fill(g, card, Theme.IsLight ? Theme.Card : Theme.Mix(Theme.Card, Color.Black, 0.25f), S(8));
            Ui.Stroke(g, card, Theme.Border, S(8));
            Draw.Text(g, l1, view.FSmall, Theme.Sub, new RectangleF(tx + S(10), ty + S(6), tw - S(14), S(16)));
            Draw.Text(g, l2, view.FSemi, Theme.Text, new RectangleF(tx + S(10), ty + S(21), tw - S(14), S(20)));
            Draw.Text(g, l3, view.FSmall, Theme.Sub, new RectangleF(tx + S(10), ty + S(41), tw - S(14), S(16)));
        }

        void Chevron(Graphics g, float cx, float cy, bool down)
        {
            float s = S(4);
            using (var p = new Pen(Theme.Sub, Math.Max(1.5f, 1.6f * k)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                if (down) g.DrawLines(p, new[] { new PointF(cx - s, cy - s / 2), new PointF(cx, cy + s / 2), new PointF(cx + s, cy - s / 2) });
                else g.DrawLines(p, new[] { new PointF(cx - s / 2, cy - s), new PointF(cx + s / 2, cy), new PointF(cx - s / 2, cy + s) });
            }
        }

        void PaintGrid(Graphics g, Rectangle r)
        {
            var m = record.Summary ?? new SessionSummaryStats();
            string[] names = { "0.1% Low", "Avg frametime", "Peak frametime", "Stutters", "Peak VRAM", "Peak RAM", "CPU load avg / peak", "GPU load avg / peak", "Power avg / peak" };
            string vram = SessionsView.Gb(m.PeakVramMb);
            if (vram != "--" && !float.IsNaN(m.VramTotalMb) && m.VramTotalMb > 0) vram += " of " + SessionsView.Gb(m.VramTotalMb);
            string[] vals =
            {
                SessionsView.Whole(m.Low01) + (float.IsNaN(m.Low01) ? "" : " FPS"), SessionsView.Ms(m.AvgFrameMs), SessionsView.Ms(m.PeakFrameMs),
                m.Stutters.ToString(CultureInfo.InvariantCulture), vram, SessionsView.Gb(m.PeakRamMb),
                SessionsView.Pair(SessionsView.Pct(m.AvgCpuLoad), SessionsView.Pct(m.PeakCpuLoad)),
                SessionsView.Pair(SessionsView.Pct(m.AvgGpuLoad), SessionsView.Pct(m.PeakGpuLoad)),
                SessionsView.Pair(SessionsView.Watts(m.AvgPowerW), SessionsView.Watts(m.PeakPowerW)),
            };
            int gap = S(8);
            float cw = (r.Width - gap * 2) / 3f, ch = S(44);
            for (int i = 0; i < names.Length; i++)
            {
                int col = i % 3, row = i / 3;
                var c = new RectangleF(r.X + col * (cw + gap), r.Y + row * (ch + gap), cw, ch);
                Surface.Card(g, c, S(8), Theme.Card);
                Ui.Stroke(g, c, Theme.Border, S(8));
                Draw.Text(g, names[i], view.FSmall, Theme.Sub, new RectangleF(c.X + S(10), c.Y + S(5), c.Width - S(16), S(17)));
                Draw.Text(g, vals[i], view.FSemi, Theme.Text, new RectangleF(c.X + S(10), c.Y + S(21), c.Width - S(16), S(20)));
            }
        }

        void PaintNotes(Graphics g, Rectangle r)
        {
            Draw.Text(g, "Performance notes", view.FSemi, Theme.Text, new RectangleF(r.X, r.Y, r.Width, S(20)));
            var lines = notes.Count > 0 ? notes : new List<string> { "No obvious bottlenecks detected." };
            using (var dot = new SolidBrush(Theme.AccentText))
            {
                for (int i = 0; i < lines.Count; i++)
                {
                    float y = r.Y + S(24) + i * S(22);
                    g.FillEllipse(dot, r.X + S(4), y + S(6), S(6), S(6));
                    Draw.Text(g, lines[i], view.FBody, Theme.Sub, new RectangleF(r.X + S(18), y, r.Width - S(20), S(20)));
                }
            }
        }

        void PaintTable(Graphics g, Rectangle r)
        {
            float[] colX = { 0, 0.36f, 0.58f, 0.80f };
            string[] heads = { "", "This run", "Other run", "Change" };
            float rowH = S(24);
            using (var sep = new Pen(Theme.Border, 1f))
            {
                for (int c = 1; c < 4; c++)
                    Draw.Text(g, heads[c], view.FSmall, Theme.Dim, new RectangleF(r.X + r.Width * colX[c], r.Y + S(3), r.Width * 0.22f - S(4), S(18)));
                g.DrawLine(sep, r.X, r.Y + rowH - 1, r.Right, r.Y + rowH - 1);
                for (int i = 0; i < deltas.Count; i++)
                {
                    var d = deltas[i];
                    if (d == null) continue;
                    float y = r.Y + rowH * (i + 1);
                    Draw.Text(g, d.Name ?? "", view.FBody, Theme.Sub, new RectangleF(r.X, y + S(3), r.Width * colX[1] - S(4), S(18)));
                    Draw.Text(g, Num(d.B), view.FBody, Theme.Text, new RectangleF(r.X + r.Width * colX[1], y + S(3), r.Width * 0.22f - S(4), S(18)));
                    Draw.Text(g, Num(d.A), view.FBody, Theme.Text, new RectangleF(r.X + r.Width * colX[2], y + S(3), r.Width * 0.22f - S(4), S(18)));
                    float diff = d.Diff;
                    Color c = Theme.Sub;
                    string txt = "--";
                    if (!float.IsNaN(diff))
                    {
                        txt = (diff > 0 ? "+" : "") + Num(diff);
                        if (Math.Abs(diff) >= 0.05f) c = (diff > 0) == d.HigherIsBetter ? Draw.GoodColor : Theme.Red;
                    }
                    Draw.Text(g, txt, view.FSemi, c, new RectangleF(r.X + r.Width * colX[3], y + S(3), r.Width * 0.2f, S(18)));
                    if (i < deltas.Count - 1) g.DrawLine(sep, r.X, y + rowH - 1, r.Right, y + rowH - 1);
                }
            }
        }

        static string Num(float v)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return "--";
            return Math.Abs(v) >= 100 ? v.ToString("0", CultureInfo.InvariantCulture) : v.ToString("0.#", CultureInfo.InvariantCulture);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) bar.Dispose();
            base.Dispose(disposing);
        }
    }
}
