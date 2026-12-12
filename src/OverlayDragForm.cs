using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Fizz
{
    /// <summary>
    /// Pure math for where the overlay sits: the corner spot from OverlayWindow.PlacedRect, shifted by an offset
    /// (96-dpi px, may be negative), then kept fully inside the area.
    /// </summary>
    internal static class OverlayPlacement
    {
        public static Native.RECT Place(string corner, int margin, int offsetX, int offsetY, Native.RECT area, Size size, float scale)
        {
            var r = OverlayWindow.PlacedRect(corner, margin, area, size, scale);
            var p = new Point(r.Left + (int)Math.Round(offsetX * scale), r.Top + (int)Math.Round(offsetY * scale));
            p = Clamp(p, size, area);
            return new Native.RECT { Left = p.X, Top = p.Y, Right = p.X + size.Width, Bottom = p.Y + size.Height };
        }

        public static Point Clamp(Point topLeft, Size size, Native.RECT area)
        {
            int x = Math.Max(area.Left, Math.Min(area.Right - size.Width, topLeft.X));
            int y = Math.Max(area.Top, Math.Min(area.Bottom - size.Height, topLeft.Y));
            // a box bigger than the area sticks to the top left
            if (size.Width > area.Width) x = area.Left;
            if (size.Height > area.Height) y = area.Top;
            return new Point(x, y);
        }

        /// <summary>Gentle magnetic snap to the margin lines and the centre lines of the area.</summary>
        public static Point Snap(Point topLeft, Size size, Native.RECT area, int margin, float scale, int snapPx)
        {
            int m = (int)Math.Round(margin * scale);
            int x = topLeft.X, y = topLeft.Y;
            int left = area.Left + m, right = area.Right - m, top = area.Top + m, bottom = area.Bottom - m;
            int cx = area.Left + area.Width / 2, cy = area.Top + area.Height / 2;

            if (Math.Abs(x - left) <= snapPx) x = left;
            else if (Math.Abs(x + size.Width - right) <= snapPx) x = right - size.Width;
            else if (Math.Abs(x + size.Width / 2 - cx) <= snapPx) x = cx - size.Width / 2;

            if (Math.Abs(y - top) <= snapPx) y = top;
            else if (Math.Abs(y + size.Height - bottom) <= snapPx) y = bottom - size.Height;
            else if (Math.Abs(y + size.Height / 2 - cy) <= snapPx) y = cy - size.Height / 2;

            return Clamp(new Point(x, y), size, area);
        }

        /// <summary>Turns a spot on screen into the nearest corner plus an offset from that corner's normal spot.</summary>
        public static void FromTopLeft(Point topLeft, Size size, Native.RECT area, int margin, float scale, out string corner, out int offsetX, out int offsetY)
        {
            var p = Clamp(topLeft, size, area);
            double bx = p.X + size.Width / 2.0, by = p.Y + size.Height / 2.0;
            bool right = bx > area.Left + area.Width / 2.0;
            bool bottom = by > area.Top + area.Height / 2.0;
            corner = bottom ? (right ? "BottomRight" : "BottomLeft") : (right ? "TopRight" : "TopLeft");
            var b = OverlayWindow.PlacedRect(corner, margin, area, size, scale);
            float s = scale > 0 ? scale : 1f;
            offsetX = (int)Math.Round((p.X - b.Left) / s);
            offsetY = (int)Math.Round((p.Y - b.Top) / s);
        }

        public static string Hint(string corner, int offsetX, int offsetY)
        {
            string name;
            switch (corner)
            {
                case "TopRight": name = "Top right"; break;
                case "BottomLeft": name = "Bottom left"; break;
                case "BottomRight": name = "Bottom right"; break;
                default: name = "Top left"; break;
            }
            if (offsetX == 0 && offsetY == 0) return name + " corner";
            string s = name;
            if (offsetX != 0) s += ", " + Math.Abs(offsetX) + " px " + (offsetX > 0 ? "right" : "left");
            if (offsetY != 0) s += ", " + Math.Abs(offsetY) + " px " + (offsetY > 0 ? "down" : "up");
            return s;
        }
    }

    /// <summary>
    /// A temporary, interactive stand-in for the overlay: drag the preview where you want it, then Done (or Enter) saves
    /// the corner and offset. The real overlay window is never touched, so it stays click-through the whole time.
    /// </summary>
    internal sealed class OverlayDragForm : Form
    {
        public event Action<string, int, int> Saved;

        readonly Bitmap preview;
        readonly Native.RECT area;
        readonly int margin;
        readonly float scale;
        readonly Size size;
        Point pos;                 // preview top left, screen px
        bool dragging;
        Point grab;
        bool saved;
        readonly RoundButton done, cancel;
        readonly Font hintFont, titleFont;
        Rectangle card;

        public OverlayDragForm(Bitmap preview, Native.RECT area, string corner, int margin, int offsetX, int offsetY, float scale)
        {
            this.preview = preview != null ? (Bitmap)preview.Clone() : new Bitmap(120, 30);
            this.area = area;
            this.margin = margin;
            this.scale = scale > 0 ? scale : 1f;
            size = this.preview.Size;
            pos = Pt(OverlayPlacement.Place(corner, margin, offsetX, offsetY, area, size, this.scale));

            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            KeyPreview = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.FromArgb(12, 12, 16);
            Opacity = 0.96;
            Text = "Move overlay";
            SetBounds(area.Left, area.Top, area.Width, area.Height);

            hintFont = Theme.Ui(10f);
            titleFont = Theme.UiSemi(11f);
            int cw = S(380), ch = S(118);
            card = new Rectangle((area.Width - cw) / 2, (area.Height - ch) / 2, cw, ch);
            done = new RoundButton { Text = "Done", ForeColor = Color.White, BackColor = Theme.Accent, Primary = true, Font = hintFont };
            cancel = new RoundButton { Text = "Cancel", ForeColor = Theme.Text, BackColor = Theme.ControlBg, Font = hintFont };
            done.SetBounds(card.Right - S(16) - S(88), card.Bottom - S(14) - S(32), S(88), S(32));
            cancel.SetBounds(done.Left - S(8) - S(88), done.Top, S(88), S(32));
            done.Click += (s, e) => Save();
            cancel.Click += (s, e) => Close();
            Controls.Add(done);
            Controls.Add(cancel);
        }

        int S(float v) { return (int)Math.Round(v * scale); }
        static Point Pt(Native.RECT r) { return new Point(r.Left, r.Top); }

        Rectangle PreviewClient { get { return new Rectangle(pos.X - area.Left, pos.Y - area.Top, size.Width, size.Height); } }

        string CurrentHint()
        {
            string c; int ox, oy;
            OverlayPlacement.FromTopLeft(pos, size, area, margin, scale, out c, out ox, out oy);
            return OverlayPlacement.Hint(c, ox, oy);
        }

        void Save()
        {
            if (saved) return;
            saved = true;
            string c; int ox, oy;
            OverlayPlacement.FromTopLeft(pos, size, area, margin, scale, out c, out ox, out oy);
            var h = Saved;
            if (h != null) { try { h(c, ox, oy); } catch (Exception ex) { Log.Error("OverlayDrag.Saved", ex); } }
            Close();
        }

        void MoveTo(Point p, bool snap)
        {
            var old = PreviewClient;
            pos = snap ? OverlayPlacement.Snap(p, size, area, margin, scale, S(14)) : OverlayPlacement.Clamp(p, size, area);
            Invalidate();
            if (old != PreviewClient) Update();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Keys k = keyData & Keys.KeyCode;
            int step = (keyData & Keys.Shift) != 0 ? 10 : 1;
            switch (k)
            {
                case Keys.Escape: Close(); return true;
                case Keys.Enter: Save(); return true;
                case Keys.Left: MoveTo(new Point(pos.X - step, pos.Y), false); return true;
                case Keys.Right: MoveTo(new Point(pos.X + step, pos.Y), false); return true;
                case Keys.Up: MoveTo(new Point(pos.X, pos.Y - step), false); return true;
                case Keys.Down: MoveTo(new Point(pos.X, pos.Y + step), false); return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !PreviewClient.Contains(e.Location)) return;
            dragging = true;
            Capture = true;
            grab = new Point(e.X - PreviewClient.X, e.Y - PreviewClient.Y);
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging) MoveTo(new Point(area.Left + e.X - grab.X, area.Top + e.Y - grab.Y), true);
            else Cursor = PreviewClient.Contains(e.Location) ? Cursors.SizeAll : Cursors.Default;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!dragging) return;
            dragging = false;
            Capture = false;
            Invalidate();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate();
            Focus();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);

            // margin guides while dragging
            if (dragging)
            {
                int m = (int)Math.Round(margin * scale);
                using (var guide = new Pen(Color.FromArgb(90, Theme.Accent), 1f) { DashStyle = DashStyle.Dash })
                {
                    g.DrawLine(guide, m, 0, m, Height);
                    g.DrawLine(guide, Width - m - 1, 0, Width - m - 1, Height);
                    g.DrawLine(guide, 0, m, Width, m);
                    g.DrawLine(guide, 0, Height - m - 1, Width, Height - m - 1);
                }
                using (var center = new Pen(Color.FromArgb(50, 255, 255, 255), 1f) { DashStyle = DashStyle.Dot })
                {
                    g.DrawLine(center, Width / 2, 0, Width / 2, Height);
                    g.DrawLine(center, 0, Height / 2, Width, Height / 2);
                }
            }

            // hint card
            Surface.Card(g, card, S(12), Theme.Card);
            Ui.Stroke(g, card, Theme.Border, S(12));
            var textR = new Rectangle(card.X + S(16), card.Y + S(12), card.Width - S(32), S(24));
            TextRenderer.DrawText(g, CurrentHint(), titleFont, textR, Theme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            textR.Y += S(26);
            TextRenderer.DrawText(g, "Drag to move. Enter or Done to save, Esc to cancel.", hintFont, textR, Theme.Sub,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            // the preview with an accent dashed outline
            var r = PreviewClient;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.DrawImage(preview, r.X, r.Y, r.Width, r.Height);
            using (var pen = new Pen(Theme.Accent, Math.Max(1.5f, 1.5f * scale)) { DashStyle = dragging ? DashStyle.Solid : DashStyle.Dash })
                g.DrawRectangle(pen, r.X - S(3), r.Y - S(3), r.Width + S(6) - 1, r.Height + S(6) - 1);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                preview.Dispose();
                hintFont.Dispose();
                titleFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
