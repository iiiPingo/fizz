using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Fizz
{
    /// <summary>
    /// Fizz's own dark color picker (replaces the white Windows color dialog): a saturation/brightness square,
    /// a hue bar, the family swatches, a hex box, and OK / Cancel.
    /// </summary>
    internal sealed class ColorPickerForm : GlassForm
    {
        readonly Color initial;
        float hue, sat, val;
        float k = 1f;
        Bitmap svCache;
        float svCacheHue = -1;
        Size svCacheSize;
        Bitmap hueCache;
        Size hueCacheSize;
        Rectangle svRect, hueRect, prevRect, swRect, hexHost;
        readonly TextBox hex = new TextBox();
        readonly RoundButton ok = new RoundButton(), cancel = new RoundButton();
        int drag; // 0 none, 1 square, 2 hue
        bool settingHex;

        public Color Value { get { return FromHsv(hue, sat, val); } }

        public ColorPickerForm(Color initial)
        {
            this.initial = Color.FromArgb(255, initial.R, initial.G, initial.B);
            ToHsv(this.initial, out hue, out sat, out val);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Text = "Pick a color";
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            KeyPreview = true;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.Ui(10f);
            using (var g = CreateGraphics()) k = g.DpiX / 96f * Theme.Zoom; // monitor DPI x UI zoom

            hex.BorderStyle = BorderStyle.None;
            hex.BackColor = Theme.Field;
            hex.ForeColor = Theme.Text;
            hex.Font = Font;
            hex.MaxLength = 7;
            hex.TextChanged += (s, e) => OnHexTyped();
            Controls.Add(hex);

            ok.Text = "OK"; ok.ForeColor = Theme.Text; ok.BackColor = Theme.ControlBg;
            ok.Click += (s, e) => { DialogResult = DialogResult.OK; Close(); };
            cancel.Text = "Cancel"; cancel.ForeColor = Theme.Text; cancel.BackColor = Theme.ControlBg;
            cancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(ok); Controls.Add(cancel);
            AcceptButton = ok;
            CancelButton = cancel;

            Layout2();
            ShowHex();
        }

        int S(float v) { return (int)Math.Round(v * k); }

        void Layout2()
        {
            ClientSize = new Size(S(360), S(392));
            int pad = S(16);
            svRect = new Rectangle(pad, pad, S(250), S(200));
            hueRect = new Rectangle(svRect.Right + S(16), pad, S(30), svRect.Height);
            prevRect = new Rectangle(pad, svRect.Bottom + S(14), S(80), S(32));
            hexHost = new Rectangle(prevRect.Right + S(12), prevRect.Y, S(120), S(32));
            int h = hex.PreferredHeight;
            hex.SetBounds(hexHost.X + S(10), hexHost.Y + (hexHost.Height - h) / 2 + 1, hexHost.Width - S(20), h);
            swRect = new Rectangle(pad, prevRect.Bottom + S(14), ClientSize.Width - pad * 2, S(26));
            ok.SetBounds(ClientSize.Width - pad - S(88) * 2 - S(8), ClientSize.Height - pad - S(32), S(88), S(32));
            cancel.SetBounds(ClientSize.Width - pad - S(88), ok.Top, S(88), S(32));
            Invalidate();
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Ui.DarkTitleBar(this); }

        const int WM_DPICHANGED = 0x02E0;

        [StructLayout(LayoutKind.Sequential)]
        struct RECT { public int Left, Top, Right, Bottom; }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_DPICHANGED)
            {
                int dpi = m.WParam.ToInt32() & 0xFFFF;
                if (dpi > 0) k = dpi / 96f * Theme.Zoom;
                try
                {
                    var r = (RECT)Marshal.PtrToStructure(m.LParam, typeof(RECT));
                    Bounds = new Rectangle(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
                }
                catch { }
                var f = Font;
                Font = Theme.Ui(10f);
                hex.Font = Font;
                if (f != null) f.Dispose();
                Layout2();
                return;
            }
            base.WndProc(ref m);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return true; }
            if (keyData == Keys.Enter) { DialogResult = DialogResult.OK; Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // ---------- input ----------

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            if (svRect.Contains(e.Location)) { drag = 1; PickSv(e.Location); Capture = true; }
            else if (hueRect.Contains(e.Location)) { drag = 2; PickHue(e.Y); Capture = true; }
            else if (prevRect.Contains(e.Location) && e.X < prevRect.X + prevRect.Width / 2) { ToHsv(initial, out hue, out sat, out val); Changed(); }
            else
            {
                int i = SwatchAt(e.Location);
                if (i >= 0) { ToHsv(Theme.Swatches[i], out hue, out sat, out val); Changed(); }
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (drag == 1) PickSv(e.Location);
            else if (drag == 2) PickHue(e.Y);
            else Cursor = svRect.Contains(e.Location) || hueRect.Contains(e.Location) || SwatchAt(e.Location) >= 0 ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); drag = 0; Capture = false; }

        void PickSv(Point p)
        {
            sat = Clamp01((p.X - svRect.X) / (float)Math.Max(1, svRect.Width - 1));
            val = 1f - Clamp01((p.Y - svRect.Y) / (float)Math.Max(1, svRect.Height - 1));
            Changed();
        }

        void PickHue(int y)
        {
            hue = Clamp01((y - hueRect.Y) / (float)Math.Max(1, hueRect.Height - 1)) * 359.999f;
            Changed();
        }

        int SwatchAt(Point p)
        {
            int n = Theme.Swatches.Length;
            if (!swRect.Contains(p) || n == 0) return -1;
            float cell = swRect.Width / (float)n;
            int i = (int)((p.X - swRect.X) / cell);
            return i >= 0 && i < n ? i : -1;
        }

        void Changed() { ShowHex(); Invalidate(); }

        void ShowHex()
        {
            settingHex = true;
            try { hex.Text = Theme.Hex(Value); hex.SelectionStart = hex.Text.Length; }
            finally { settingHex = false; }
        }

        void OnHexTyped()
        {
            if (settingHex) return;
            Color c;
            if (!TryParseHex(hex.Text, out c)) return;
            ToHsv(c, out hue, out sat, out val);
            Invalidate();
        }

        // ---------- paint ----------

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Back(g, this);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // saturation / brightness square
            EnsureSv();
            using (var clip = Ui.Round(svRect, S(8)))
            {
                var st = g.Save();
                g.SetClip(clip);
                g.DrawImageUnscaled(svCache, svRect.Location);
                g.Restore(st);
            }
            Ui.Stroke(g, svRect, Theme.Border, S(8));
            float cx = svRect.X + sat * (svRect.Width - 1), cy = svRect.Y + (1 - val) * (svRect.Height - 1), rr = S(7);
            using (var p1 = new Pen(Color.FromArgb(160, 0, 0, 0), S(3))) g.DrawEllipse(p1, cx - rr, cy - rr, rr * 2, rr * 2);
            using (var p2 = new Pen(Color.White, Math.Max(1.5f, S(1.6f)))) g.DrawEllipse(p2, cx - rr, cy - rr, rr * 2, rr * 2);

            // hue bar
            EnsureHue();
            using (var clip = Ui.Round(hueRect, S(6)))
            {
                var st = g.Save();
                g.SetClip(clip);
                g.DrawImageUnscaled(hueCache, hueRect.Location);
                g.Restore(st);
            }
            Ui.Stroke(g, hueRect, Theme.Border, S(6));
            float hy = hueRect.Y + hue / 360f * (hueRect.Height - 1);
            var knob = new RectangleF(hueRect.X - S(3), hy - S(3), hueRect.Width + S(6), S(6));
            Ui.Fill(g, knob, Color.White, S(3));
            Ui.Stroke(g, knob, Color.FromArgb(140, 0, 0, 0), S(3));

            // old | new preview
            var left = new RectangleF(prevRect.X, prevRect.Y, prevRect.Width / 2f, prevRect.Height);
            var right = new RectangleF(prevRect.X + prevRect.Width / 2f, prevRect.Y, prevRect.Width / 2f, prevRect.Height);
            using (var clip = Ui.Round(prevRect, S(8)))
            {
                var st = g.Save();
                g.SetClip(clip);
                using (var b = new SolidBrush(initial)) g.FillRectangle(b, left);
                using (var b = new SolidBrush(Value)) g.FillRectangle(b, right);
                g.Restore(st);
            }
            Ui.Stroke(g, prevRect, Theme.Border, S(8));

            // hex box host
            Surface.Card(g, hexHost, S(8), Theme.Field, Palette.Over(Theme.Field, Theme.Edge));

            // swatches
            int n = Theme.Swatches.Length;
            float cell = swRect.Width / (float)n, d = Math.Min(cell - S(4), swRect.Height);
            Color now = Value;
            for (int i = 0; i < n; i++)
            {
                var c = Theme.Swatches[i];
                float x = swRect.X + i * cell + (cell - d) / 2f, y = swRect.Y + (swRect.Height - d) / 2f;
                using (var b = new SolidBrush(c)) g.FillEllipse(b, x, y, d, d);
                if (c.ToArgb() == now.ToArgb())
                    using (var p = new Pen(Theme.Text, Math.Max(1.5f, S(1.6f)))) g.DrawEllipse(p, x - S(2), y - S(2), d + S(4), d + S(4));
            }
        }

        void EnsureSv()
        {
            if (svCache != null && svCacheHue == hue && svCacheSize == svRect.Size) return;
            if (svCache != null) svCache.Dispose();
            int w = Math.Max(1, svRect.Width), h = Math.Max(1, svRect.Height);
            svCache = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            var data = svCache.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                var row = new int[w];
                for (int y = 0; y < h; y++)
                {
                    float v = 1f - y / (float)Math.Max(1, h - 1);
                    for (int x = 0; x < w; x++) row[x] = FromHsv(hue, x / (float)Math.Max(1, w - 1), v).ToArgb();
                    Marshal.Copy(row, 0, data.Scan0 + y * data.Stride, w);
                }
            }
            finally { svCache.UnlockBits(data); }
            svCacheHue = hue;
            svCacheSize = svRect.Size;
        }

        void EnsureHue()
        {
            if (hueCache != null && hueCacheSize == hueRect.Size) return;
            if (hueCache != null) hueCache.Dispose();
            int w = Math.Max(1, hueRect.Width), h = Math.Max(1, hueRect.Height);
            hueCache = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(hueCache))
                for (int y = 0; y < h; y++)
                    using (var p = new Pen(FromHsv(y / (float)Math.Max(1, h - 1) * 359.999f, 1, 1))) g.DrawLine(p, 0, y, w, y);
            hueCacheSize = hueRect.Size;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (svCache != null) { svCache.Dispose(); svCache = null; }
                if (hueCache != null) { hueCache.Dispose(); hueCache = null; }
            }
            base.Dispose(disposing);
        }

        // ---------- pure helpers ----------

        static float Clamp01(float v) { return v < 0 ? 0 : v > 1 ? 1 : v; }

        /// <summary>h in [0, 360), s and v in [0, 1].</summary>
        public static void ToHsv(Color c, out float h, out float s, out float v)
        {
            float r = c.R / 255f, g = c.G / 255f, b = c.B / 255f;
            float max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
            v = max;
            s = max <= 0 ? 0 : d / max;
            if (d <= 0) { h = 0; return; }
            if (max == r) h = 60f * (((g - b) / d) % 6f);
            else if (max == g) h = 60f * ((b - r) / d + 2f);
            else h = 60f * ((r - g) / d + 4f);
            if (h < 0) h += 360f;
            if (h >= 360f) h -= 360f;
        }

        public static Color FromHsv(float h, float s, float v)
        {
            h = ((h % 360f) + 360f) % 360f;
            s = Clamp01(s); v = Clamp01(v);
            float c = v * s, x = c * (1 - Math.Abs((h / 60f) % 2f - 1)), m = v - c;
            float r, g, b;
            if (h < 60) { r = c; g = x; b = 0; }
            else if (h < 120) { r = x; g = c; b = 0; }
            else if (h < 180) { r = 0; g = c; b = x; }
            else if (h < 240) { r = 0; g = x; b = c; }
            else if (h < 300) { r = x; g = 0; b = c; }
            else { r = c; g = 0; b = x; }
            return Color.FromArgb(255, B((r + m) * 255f), B((g + m) * 255f), B((b + m) * 255f));
        }

        static int B(float v) { int i = (int)Math.Round(v); return i < 0 ? 0 : i > 255 ? 255 : i; }

        /// <summary>"#RRGGBB" or "RRGGBB" (spaces ignored).</summary>
        public static bool TryParseHex(string text, out Color c)
        {
            c = Color.Empty;
            if (text == null) return false;
            string t = text.Trim();
            if (t.StartsWith("#")) t = t.Substring(1);
            int v;
            if (t.Length != 6 || !int.TryParse(t, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v)) return false;
            c = Color.FromArgb(255, (v >> 16) & 255, (v >> 8) & 255, v & 255);
            return true;
        }
    }
}
