using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace Fizz
{
    /// <summary>Dark "What's new" dialog with a Download & update button. The app launches the new exe and exits.</summary>
    internal sealed class UpdateDialog : Form
    {
        readonly ReleaseInfo release;
        readonly NotesView notes;
        readonly Label versions, progress, heading;
        readonly RoundButton update, later;
        volatile bool busy;
        float k = 1f;

        public event Action<string> Updated;

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Ui.DarkTitleBar(this); }

        public UpdateDialog(ReleaseInfo r, Version current)
        {
            release = r ?? new ReleaseInfo { Tag = "", Body = "" };
            using (var g = CreateGraphics()) k = g.DpiX / 96f * Theme.Zoom; // monitor DPI x UI zoom
            Text = "Fizz update";
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false; MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.Bg; ForeColor = Theme.Text;
            Font = Theme.Ui(10f);
            try { Icon = Theme.LoadIcon(32); } catch { }

            heading = new Label { Text = "What's new in " + release.Tag, Font = Theme.UiSemi(14f), ForeColor = Theme.Text, AutoSize = false, BackColor = Color.Transparent, UseMnemonic = false };
            versions = new Label
            {
                Text = "You have " + (current != null ? current.ToString(3) : "?") + ". The new version is " + VersionText(release.Tag) + ".",
                ForeColor = Theme.Sub, AutoSize = false, BackColor = Color.Transparent, UseMnemonic = false
            };
            notes = new NotesView { Text = CleanNotes(release.Body), Font = Font };
            progress = new Label { Text = "", ForeColor = Theme.Sub, AutoSize = false, BackColor = Color.Transparent, UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft };
            update = new RoundButton { Text = "Download & update", ForeColor = Color.White, BackColor = Theme.Accent, HoverColor = Theme.Mix(Theme.Accent, Color.White, 0.15f) };
            later = new RoundButton { Text = "Not now", ForeColor = Theme.Text, BackColor = Theme.ControlBg };
            update.Click += (s, e) => StartUpdate();
            later.Click += (s, e) => Close();
            if (string.IsNullOrEmpty(release.ZipUrl)) { update.Enabled = false; progress.Text = "This release has no download yet."; }
            Controls.AddRange(new Control[] { heading, versions, notes, progress, update, later });
            LayoutAll();
            CancelButton = later;
        }

        static string VersionText(string tag)
        {
            Version v;
            return Updater.TryParseVersion(tag, out v) ? v.ToString(3) : (tag ?? "?");
        }

        int S(float v) { return (int)Math.Round(v * k); }

        void LayoutAll()
        {
            ClientSize = new Size(S(520), S(440));
            heading.SetBounds(S(22), S(16), S(476), S(32));
            versions.SetBounds(S(22), S(50), S(476), S(22));
            notes.SetBounds(S(22), S(80), S(476), S(270));
            progress.SetBounds(S(22), S(356), S(476), S(24));
            update.SetBounds(S(22), S(390), S(170), S(32));
            later.SetBounds(S(202), S(390), S(100), S(32));
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x02E0) // WM_DPICHANGED: take Windows' suggested rect, rescale
            {
                int dpi = (int)((long)m.WParam & 0xFFFF);
                if (dpi > 0) k = dpi / 96f * Theme.Zoom;
                var rc = (Native.RECT)System.Runtime.InteropServices.Marshal.PtrToStructure(m.LParam, typeof(Native.RECT));
                Bounds = new Rectangle(rc.Left, rc.Top, rc.Width, rc.Height);
                LayoutAll();
                return;
            }
            base.WndProc(ref m);
        }

        /// <summary>Release notes as plain text: no markdown marks, "- " bullets become "• ".</summary>
        public static string CleanNotes(string body)
        {
            if (string.IsNullOrWhiteSpace(body)) return "No release notes.";
            var sb = new StringBuilder();
            foreach (var raw in body.Replace("\r\n", "\n").Split('\n'))
            {
                string line = raw.TrimEnd();
                string t = line.TrimStart();
                int indent = line.Length - t.Length;
                t = Regex.Replace(t, @"^#+\s*", "");
                bool bullet = false;
                if (t.StartsWith("- ") || t.StartsWith("* ") || t.StartsWith("+ ")) { t = t.Substring(2); bullet = true; }
                t = Regex.Replace(t, @"\[([^\]]+)\]\([^)]+\)", "$1"); // links: keep the text
                t = t.Replace("**", "").Replace("__", "").Replace("`", "").Replace("*", "");
                t = t.Replace("\u2014", ", ").Replace("\u2013", "-");
                sb.Append(new string(' ', Math.Min(indent, 6))).Append(bullet ? "• " : "").Append(t).Append('\n');
            }
            return sb.ToString().Trim('\n');
        }

        void SetProgress(string text, bool error)
        {
            if (IsDisposed) return;
            try
            {
                BeginInvoke(new Action(() =>
                {
                    if (IsDisposed) return;
                    progress.ForeColor = error ? Theme.Warn : Theme.Sub;
                    progress.Text = text;
                }));
            }
            catch { }
        }

        void StartUpdate()
        {
            if (busy) return;
            busy = true;
            update.Enabled = false;
            progress.ForeColor = Theme.Sub;
            progress.Text = "Downloading...";
            var r = release;
            new Thread(() =>
            {
                string err, exe = null;
                bool ok = false;
                try
                {
                    string temp = Path.Combine(Path.GetTempPath(), "FizzUpdate");
                    string zip = Updater.Download(r, temp, pct => SetProgress("Downloading... " + pct + "%", false), out err);
                    if (zip != null)
                    {
                        SetProgress("Checking the download...", false);
                        if (Updater.ValidateZip(zip, out err))
                        {
                            SetProgress("Installing...", false);
                            ok = Updater.Apply(zip, AppDomain.CurrentDomain.BaseDirectory, out exe, out err);
                        }
                        try { File.Delete(zip); } catch { }
                    }
                }
                catch (Exception ex) { err = "Update failed: " + ex.Message; Log.Error("UpdateDialog", ex); }
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        busy = false;
                        if (IsDisposed) return;
                        if (ok)
                        {
                            progress.Text = "Updated. Restarting Fizz...";
                            var u = Updated;
                            if (u != null) { try { u(exe); } catch (Exception ex) { Log.Error("UpdateDialog.Updated", ex); } }
                            Close();
                        }
                        else
                        {
                            progress.ForeColor = Theme.Warn;
                            progress.Text = err ?? "Update failed.";
                            update.Enabled = true;
                        }
                    }));
                }
                catch { busy = false; }
            }) { IsBackground = true, Name = "Fizz.Update" }.Start();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // don't leave a half-applied update behind: wait for the worker (Apply rolls back on its own errors)
            if (busy && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; return; }
            base.OnFormClosing(e);
        }

        /// <summary>Read-only, custom-painted, wheel-scrolling text area (no native white box).</summary>
        sealed class NotesView : Control
        {
            int offset, contentH;

            public NotesView()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
                BackColor = Theme.Card;
            }

            protected override void OnTextChanged(EventArgs e) { offset = 0; Invalidate(); base.OnTextChanged(e); }

            protected override void OnMouseEnter(EventArgs e) { Focus(); base.OnMouseEnter(e); }

            protected override void OnMouseWheel(MouseEventArgs e)
            {
                int step = Font.Height * 3;
                Scroll(e.Delta > 0 ? -step : step);
                base.OnMouseWheel(e);
            }

            protected override bool IsInputKey(Keys keyData)
            {
                return keyData == Keys.Up || keyData == Keys.Down || keyData == Keys.PageUp || keyData == Keys.PageDown || base.IsInputKey(keyData);
            }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Down) Scroll(Font.Height);
                else if (e.KeyCode == Keys.Up) Scroll(-Font.Height);
                else if (e.KeyCode == Keys.PageDown) Scroll(Height - Font.Height);
                else if (e.KeyCode == Keys.PageUp) Scroll(-(Height - Font.Height));
                base.OnKeyDown(e);
            }

            void Scroll(int dy)
            {
                int max = Math.Max(0, contentH - (Height - Pad * 2));
                int o = Math.Max(0, Math.Min(max, offset + dy));
                if (o != offset) { offset = o; Invalidate(); }
            }

            int Pad { get { return Math.Max(8, Font.Height / 2 + 2); } }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (var bg = new SolidBrush(Parent != null ? Parent.BackColor : Theme.Bg)) g.FillRectangle(bg, ClientRectangle);
                var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
                Surface.Card(g, r, 10, Theme.Card);
                Ui.Stroke(g, r, Theme.Border, 10);
                int pad = Pad, w = Width - pad * 2 - 6;
                var flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl;
                contentH = TextRenderer.MeasureText(g, Text ?? "", Font, new Size(w, int.MaxValue), flags).Height;
                var clip = new Rectangle(pad, pad, w, Height - pad * 2);
                g.SetClip(clip);
                TextRenderer.DrawText(g, Text ?? "", Font, new Rectangle(pad, pad - offset, w, contentH + Font.Height), Theme.Text, flags);
                g.ResetClip();
                int view = Height - pad * 2;
                if (contentH > view && view > 0)
                {
                    float th = Math.Max(20, view * (float)view / contentH);
                    float ty = pad + (view - th) * offset / Math.Max(1f, contentH - view);
                    Ui.Fill(g, new RectangleF(Width - pad / 2f - 4, ty, 4, th), Theme.Dim, 2);
                }
            }
        }
    }
}
