using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Fizz
{
    /// <summary>Which running apps the picker offers.</summary>
    internal static class RunningApps
    {
        static readonly HashSet<string> Clutter = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "explorer.exe", "ApplicationFrameHost.exe", "SearchHost.exe", "StartMenuExperienceHost.exe", "ShellExperienceHost.exe",
            "TextInputHost.exe", "LockApp.exe", "SystemSettings.exe", "Fizz.exe", "dwm.exe", "sihost.exe", "ctfmon.exe", "RuntimeBroker.exe"
        };

        public static List<OpenApp> Filter(IEnumerable<OpenApp> apps, string query, ICollection<string> alreadyListed)
        {
            var listed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (alreadyListed != null) foreach (var a in alreadyListed) if (!string.IsNullOrEmpty(a)) listed.Add(a);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string q = (query ?? "").Trim();
            var list = new List<OpenApp>();
            if (apps == null) return list;
            foreach (var a in apps)
            {
                if (a == null || string.IsNullOrWhiteSpace(a.Exe)) continue;
                string exe = a.Exe.Trim();
                if (Clutter.Contains(exe) || listed.Contains(exe) || !seen.Add(exe)) continue;
                string title = string.IsNullOrWhiteSpace(a.Title) ? exe : a.Title.Trim();
                if (q.Length > 0 && exe.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 && title.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                list.Add(new OpenApp { Exe = exe, Title = title });
            }
            list.Sort((x, y) =>
            {
                int c = StringComparer.OrdinalIgnoreCase.Compare(x.Title, y.Title);
                return c != 0 ? c : StringComparer.OrdinalIgnoreCase.Compare(x.Exe, y.Exe);
            });
            return list;
        }
    }

    /// <summary>Dark popup listing the apps open right now, with a search box that also takes a typed exe name.</summary>
    internal sealed class RunningAppPicker : Form
    {
        readonly float k;
        readonly TextBox search;
        readonly List<OpenApp> all;
        readonly ICollection<string> listed;
        readonly Action<string> picked;
        List<OpenApp> rows = new List<OpenApp>();
        int hover = -1, highlight = -1, scroll;
        bool done;
        readonly Font exeFont, ownFont;
        Rectangle searchHost, listArea;

        public TextBox SearchBox { get { return search; } }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        RunningAppPicker(float scale, ICollection<string> alreadyListed, Action<string> picked)
        {
            k = scale > 0 ? scale : 1f;
            listed = alreadyListed;
            this.picked = picked;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            KeyPreview = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.IsLight ? Theme.Card : Theme.Bg;
            Font = ownFont = Theme.Ui(10f);
            exeFont = Theme.Ui(8.5f);
            ClientSize = new Size(S(360), S(380));
            Text = "Pick an app";

            searchHost = new Rectangle(S(10), S(10), ClientSize.Width - S(20), S(34));
            search = new TextBox { BorderStyle = BorderStyle.None, BackColor = Theme.ControlBg, ForeColor = Theme.Text, Font = Font };
            search.SetBounds(searchHost.X + S(10), searchHost.Y + (searchHost.Height - search.PreferredHeight) / 2 + 1, searchHost.Width - S(20), search.PreferredHeight);
            search.TextChanged += (s, e) => Reload();
            Controls.Add(search);
            listArea = new Rectangle(S(6), searchHost.Bottom + S(8), ClientSize.Width - S(12), ClientSize.Height - searchHost.Bottom - S(14));

            try { all = OpenApps.List(); } catch (Exception ex) { Log.Error("RunningAppPicker", ex); all = new List<OpenApp>(); }
            Reload();
        }

        int S(float v) { return (int)Math.Round(v * k); }
        int RowH { get { return S(42); } }

        public static void ShowFor(Control anchor, ICollection<string> alreadyListed, Action<string> picked)
        {
            float scale = 1f;
            try { using (var g = anchor.CreateGraphics()) scale = g.DpiX / 96f; } catch { }
            scale *= Theme.Zoom; // same size as the settings window
            var p = new RunningAppPicker(scale, alreadyListed, picked);
            TextInputs.Attach(p.SearchBox); // Ctrl+Backspace, Ctrl+A, multi-step undo in the search / manual box
            Point at = anchor.PointToScreen(new Point(0, anchor.Height + 2));
            var wa = Screen.FromControl(anchor).WorkingArea;
            int x = Math.Max(wa.Left, Math.Min(wa.Right - p.Width, at.X));
            int y = at.Y;
            if (y + p.Height > wa.Bottom) y = Math.Max(wa.Top, anchor.PointToScreen(Point.Empty).Y - p.Height - 2);
            p.Location = new Point(x, y);
            var owner = anchor.FindForm();
            if (owner != null) p.Show(owner); else p.Show();
            p.Activate();
            p.search.Focus();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (Theme.Win11) { try { int round = 2; DwmSetWindowAttribute(Handle, 33, ref round, 4); } catch { } }
        }

        void Reload()
        {
            rows = RunningApps.Filter(all, search.Text, listed);
            scroll = 0;
            hover = -1;
            highlight = rows.Count > 0 ? 0 : -1;
            Invalidate();
        }

        int MaxScroll { get { return Math.Max(0, rows.Count * RowH - listArea.Height); } }

        int RowAt(Point p)
        {
            if (!listArea.Contains(p)) return -1;
            int i = (p.Y - listArea.Y + scroll) / RowH;
            return i >= 0 && i < rows.Count ? i : -1;
        }

        void EnsureVisible(int i)
        {
            if (i < 0) return;
            int top = i * RowH, bottom = top + RowH;
            if (top < scroll) scroll = top;
            else if (bottom > scroll + listArea.Height) scroll = bottom - listArea.Height;
            scroll = Math.Max(0, Math.Min(MaxScroll, scroll));
        }

        void Pick(string exe)
        {
            if (done || string.IsNullOrEmpty(exe)) return;
            done = true;
            Close();
            try { if (picked != null) picked(exe); } catch (Exception ex) { Log.Error("RunningAppPicker.Pick", ex); }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Escape: Close(); return true;
                case Keys.Down:
                    if (rows.Count > 0) { highlight = Math.Min(rows.Count - 1, highlight + 1); EnsureVisible(highlight); Invalidate(); }
                    return true;
                case Keys.Up:
                    if (rows.Count > 0) { highlight = Math.Max(0, highlight - 1); EnsureVisible(highlight); Invalidate(); }
                    return true;
                case Keys.Enter:
                    if (highlight >= 0 && highlight < rows.Count) Pick(rows[highlight].Exe);
                    else
                    {
                        string exe = SettingsForm.CleanExe(search.Text);
                        if (exe.Length > 0) Pick(exe);
                    }
                    return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (!done) BeginInvoke(new Action(() => { if (!IsDisposed) Close(); }));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int i = RowAt(e.Location);
            if (i != hover) { hover = i; Cursor = i >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hover != -1) { hover = -1; Invalidate(); }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            int i = RowAt(e.Location);
            if (i >= 0) Pick(rows[i].Exe);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            int ns = Math.Max(0, Math.Min(MaxScroll, scroll - e.Delta * RowH / 120));
            if (ns != scroll) { scroll = ns; hover = RowAt(e.Location); Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            Ui.Fill(g, searchHost, Theme.ControlBg, S(8));
            Ui.Stroke(g, searchHost, search.Focused ? Theme.Accent : Theme.Border, S(8));
            if (search.TextLength == 0)
            {
                // placeholder drawn under the empty text box area is hidden by the box itself, so show it beside the caret line
                var ph = new Rectangle(search.Left + S(2), searchHost.Y, searchHost.Width - S(20), searchHost.Height);
                if (!search.Focused) TextRenderer.DrawText(g, "Search, or type an exe name", Font, ph, Theme.Dim, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }

            var oldClip = g.Clip;
            g.SetClip(listArea);
            if (rows.Count == 0)
            {
                string msg = search.TextLength > 0 ? "No match. Press Enter to add \"" + SettingsForm.CleanExe(search.Text) + "\"." : "No open apps found.";
                TextRenderer.DrawText(g, msg, Font, new Rectangle(listArea.X + S(10), listArea.Y + S(10), listArea.Width - S(20), S(40)), Theme.Sub,
                    TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            }
            int first = scroll / RowH;
            for (int i = first; i < rows.Count; i++)
            {
                int y = listArea.Y + i * RowH - scroll;
                if (y > listArea.Bottom) break;
                var r = new Rectangle(listArea.X, y, listArea.Width - S(6), RowH);
                if (i == hover || i == highlight)
                    Ui.Fill(g, new RectangleF(r.X + 2, r.Y + 2, r.Width - 4, r.Height - 4), i == hover ? Theme.ControlHover : Theme.Selected, S(6));
                var a = rows[i];
                TextRenderer.DrawText(g, a.Title, Font, new Rectangle(r.X + S(12), r.Y + S(4), r.Width - S(20), S(20)), Theme.Text,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, a.Exe, exeFont, new Rectangle(r.X + S(12), r.Y + S(22), r.Width - S(20), S(16)), Theme.Dim,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
            g.Clip = oldClip;
            oldClip.Dispose();

            // slim scroll thumb
            if (MaxScroll > 0)
            {
                float total = rows.Count * RowH;
                float th = Math.Max(S(24), listArea.Height * listArea.Height / total);
                float ty = listArea.Y + (listArea.Height - th) * scroll / MaxScroll;
                Ui.Fill(g, new RectangleF(listArea.Right - S(4), ty, S(3), th), Theme.Dim, S(1.5f));
            }

            using (var pen = new Pen(Theme.Border)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) { exeFont.Dispose(); ownFont.Dispose(); }
        }
    }
}
