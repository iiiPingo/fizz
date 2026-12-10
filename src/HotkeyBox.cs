using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Fizz
{
    /// <summary>Reading, checking and writing hotkey strings like "Ctrl+Alt+F". Pure, so it's easy to test.</summary>
    internal static class HotkeySpec
    {
        public const string NoneText = "None";

        public static bool IsUnassigned(string spec)
        {
            if (string.IsNullOrWhiteSpace(spec)) return true;
            string s = spec.Trim();
            return string.Equals(s, NoneText, StringComparison.OrdinalIgnoreCase) || string.Equals(s, "Unassigned", StringComparison.OrdinalIgnoreCase);
        }

        public static bool TryParse(string spec, out Keys keys)
        {
            keys = Keys.None;
            if (IsUnassigned(spec)) return true;
            Keys mods = Keys.None, key = Keys.None;
            foreach (var raw in spec.Split('+'))
            {
                string p = raw.Trim().ToLowerInvariant();
                if (p.Length == 0) return false;
                if (p == "ctrl" || p == "control") mods |= Keys.Control;
                else if (p == "alt") mods |= Keys.Alt;
                else if (p == "shift") mods |= Keys.Shift;
                else if (p == "win" || p == "windows") return false; // Keys has no Win modifier
                else
                {
                    if (key != Keys.None) return false; // two main keys
                    if (p.Length == 1 && char.IsDigit(p[0])) p = "d" + p;
                    if (p.StartsWith("num ")) p = "numpad" + p.Substring(4).Trim();
                    if (p.IndexOf(',') >= 0 || char.IsDigit(p[0]) || p[0] == '-') return false; // no flag lists or raw numbers
                    Keys k;
                    if (!Enum.TryParse(p, true, out k)) return false;
                    if ((k & Keys.Modifiers) != 0 || k == Keys.None) return false;
                    key = k;
                }
            }
            if (key == Keys.None) return false;
            keys = key | mods;
            return IsValid(keys);
        }

        static bool IsModifierKey(Keys code)
        {
            switch (code)
            {
                case Keys.ShiftKey: case Keys.LShiftKey: case Keys.RShiftKey:
                case Keys.ControlKey: case Keys.LControlKey: case Keys.RControlKey:
                case Keys.Menu: case Keys.LMenu: case Keys.RMenu:
                case Keys.LWin: case Keys.RWin:
                    return true;
            }
            return false;
        }

        static bool IsFunctionKey(Keys code) { return code >= Keys.F1 && code <= Keys.F24; }

        public static bool IsValid(Keys keys)
        {
            if (keys == Keys.None) return true;
            Keys code = keys & Keys.KeyCode, mods = keys & Keys.Modifiers;
            if (code == Keys.None || IsModifierKey(code)) return false;
            if (IsFunctionKey(code)) return true;
            return (mods & (Keys.Control | Keys.Alt)) != 0;
        }

        public static string Format(Keys keys)
        {
            if (keys == Keys.None) return NoneText;
            Keys code = keys & Keys.KeyCode;
            string s = "";
            if ((keys & Keys.Control) != 0) s += "Ctrl+";
            if ((keys & Keys.Alt) != 0) s += "Alt+";
            if ((keys & Keys.Shift) != 0) s += "Shift+";
            if (code >= Keys.D0 && code <= Keys.D9) s += (char)('0' + (code - Keys.D0));
            else s += code.ToString();
            return s;
        }

        public static string Display(Keys keys) { return keys == Keys.None ? "Unassigned" : Format(keys); }

        public static bool ToNative(Keys keys, out uint mods, out uint vk)
        {
            mods = 0; vk = 0;
            if (keys == Keys.None || !IsValid(keys)) return false;
            if ((keys & Keys.Control) != 0) mods |= Native.MOD_CONTROL;
            if ((keys & Keys.Alt) != 0) mods |= Native.MOD_ALT;
            if ((keys & Keys.Shift) != 0) mods |= Native.MOD_SHIFT;
            vk = (uint)(keys & Keys.KeyCode);
            return true;
        }

        public static int FindConflict(IList<Keys> all, int index)
        {
            if (all == null || index < 0 || index >= all.Count || all[index] == Keys.None) return -1;
            for (int i = 0; i < all.Count; i++)
                if (i != index && all[i] == all[index]) return i;
            return -1;
        }
    }

    /// <summary>
    /// Click to record a shortcut: a themed pill, no native white text box. Esc cancels, Backspace / Delete clears,
    /// a valid combo is saved right away, clicking elsewhere cancels.
    /// </summary>
    internal sealed class HotkeyBox : Control
    {
        Keys value = Keys.None;
        bool recording, hover, hoverClear;
        string hint;
        readonly Timer hintTimer = new Timer { Interval = 1400 };
        ClickOutsideFilter filter;

        /// <summary>True while any HotkeyBox is capturing keys (the app should ignore its own global hotkeys then).</summary>
        public static bool AnyRecording { get; private set; }
        static int recordingCount;

        public event EventHandler ValueChanged;
        public event EventHandler RecordingChanged;

        public HotkeyBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
            TabStop = true;
            hintTimer.Tick += (s, e) => { hintTimer.Stop(); hint = null; Invalidate(); };
        }

        /// <summary>The shortcut; Keys.None means unassigned. Setting it does not raise ValueChanged.</summary>
        public Keys Value
        {
            get { return value; }
            set { this.value = value; Invalidate(); }
        }

        public bool Recording { get { return recording; } }

        RectangleF ClearRect
        {
            get
            {
                float s = Height * 0.5f;
                return new RectangleF(Width - s - Height * 0.25f, (Height - s) / 2f, s, s);
            }
        }

        void StartRecording()
        {
            if (recording) return;
            recording = true;
            recordingCount++;
            AnyRecording = true;
            hint = null;
            if (!Focused) Focus();
            if (filter == null) { filter = new ClickOutsideFilter(this); Application.AddMessageFilter(filter); }
            Invalidate();
            var h = RecordingChanged; if (h != null) h(this, EventArgs.Empty);
        }

        void StopRecording()
        {
            if (!recording) return;
            recording = false;
            recordingCount = Math.Max(0, recordingCount - 1);
            AnyRecording = recordingCount > 0;
            hint = null;
            hintTimer.Stop();
            if (filter != null) { Application.RemoveMessageFilter(filter); filter = null; }
            Invalidate();
            var h = RecordingChanged; if (h != null) h(this, EventArgs.Empty);
        }

        /// <summary>Leave recording mode without changing the value.</summary>
        public void Cancel() { StopRecording(); }

        void Commit(Keys k)
        {
            bool changed = k != value;
            value = k;
            StopRecording();
            if (changed) { var h = ValueChanged; if (h != null) h(this, EventArgs.Empty); }
        }

        protected override bool IsInputKey(Keys keyData) { return recording || base.IsInputKey(keyData); }

        protected override bool ProcessDialogKey(Keys keyData)
        {
            if (recording) { HandleKey(keyData); return true; }
            return base.ProcessDialogKey(keyData);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            const int WM_KEYDOWN = 0x100, WM_SYSKEYDOWN = 0x104;
            if (recording && (msg.Msg == WM_KEYDOWN || msg.Msg == WM_SYSKEYDOWN)) { HandleKey(keyData); return true; }
            if (!recording && (keyData == Keys.Enter || keyData == Keys.Space)) { StartRecording(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void WndProc(ref Message m)
        {
            const int WM_KEYDOWN = 0x100, WM_KEYUP = 0x101, WM_CHAR = 0x102, WM_SYSKEYDOWN = 0x104, WM_SYSKEYUP = 0x105, WM_SYSCHAR = 0x106;
            if (recording)
            {
                if (m.Msg == WM_CHAR || m.Msg == WM_SYSCHAR) return; // no beep, no menu
                if (m.Msg == WM_KEYDOWN || m.Msg == WM_SYSKEYDOWN)
                {
                    HandleKey((Keys)(m.WParam.ToInt64() & 0xFFFF) | ModifierKeys);
                    return;
                }
                if (m.Msg == WM_KEYUP || m.Msg == WM_SYSKEYUP) { Invalidate(); return; } // preview follows released modifiers
            }
            base.WndProc(ref m);
        }

        void HandleKey(Keys keyData)
        {
            Keys code = keyData & Keys.KeyCode, mods = keyData & Keys.Modifiers;
            if (code == Keys.Escape && mods == Keys.None) { StopRecording(); return; }
            if ((code == Keys.Back || code == Keys.Delete) && mods == Keys.None) { Commit(Keys.None); return; }
            if (code == Keys.ShiftKey || code == Keys.ControlKey || code == Keys.Menu || code == Keys.LWin || code == Keys.RWin ||
                code == Keys.LShiftKey || code == Keys.RShiftKey || code == Keys.LControlKey || code == Keys.RControlKey ||
                code == Keys.LMenu || code == Keys.RMenu || code == Keys.None)
            {
                Invalidate(); // live "Ctrl+Alt+..." preview
                return;
            }
            Keys combo = code | mods;
            if (HotkeySpec.IsValid(combo)) { Commit(combo); return; }
            hint = "Add Ctrl or Alt";
            hintTimer.Stop(); hintTimer.Start();
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e) { StopRecording(); base.OnLostFocus(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            if (!recording && value != Keys.None && ClearRect.Contains(e.Location)) { Commit(Keys.None); return; }
            if (!recording) StartRecording();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool hc = !recording && value != Keys.None && ClearRect.Contains(e.Location);
            if (!hover || hc != hoverClear) { hover = true; hoverClear = hc; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { hover = hoverClear = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnEnabledChanged(EventArgs e) { if (!Enabled) StopRecording(); Invalidate(); base.OnEnabledChanged(e); }

        static string ModPreview(Keys mods)
        {
            string s = "";
            if ((mods & Keys.Control) != 0) s += "Ctrl+";
            if ((mods & Keys.Alt) != 0) s += "Alt+";
            if ((mods & Keys.Shift) != 0) s += "Shift+";
            return s.Length == 0 ? null : s + "...";
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var bg = new SolidBrush(Parent != null ? Parent.BackColor : Theme.Bg)) g.FillRectangle(bg, ClientRectangle);
            var r = new RectangleF(1f, 1f, Width - 2f, Height - 2f);
            float rad = r.Height / 2f;
            Ui.Fill(g, r, hover && !recording && Enabled ? Theme.Hover : Theme.Card, rad);
            if (recording) Ui.Stroke(g, r, Theme.Accent, rad, 1.5f);
            else Ui.Stroke(g, r, Theme.Border, rad);

            string text;
            Color color;
            if (recording)
            {
                string pre = ModPreview(ModifierKeys);
                text = hint ?? pre ?? "Press shortcut...";
                color = hint != null ? Theme.Warn : pre != null ? Theme.Text : Theme.Sub;
            }
            else
            {
                text = HotkeySpec.Display(value);
                color = !Enabled || value == Keys.None ? Theme.Dim : Theme.Text;
            }
            int padL = (int)(Height * 0.45f);
            int padR = !recording && value != Keys.None ? (int)(Height * 0.9f) : padL;
            var tr = new Rectangle(padL, 0, Math.Max(1, Width - padL - padR), Height);
            TextRenderer.DrawText(g, text, Font, tr, color,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            if (!recording && value != Keys.None && Enabled)
            {
                var c = ClearRect;
                if (hoverClear) Ui.Fill(g, c, Theme.Selected, c.Height / 2f);
                float k = c.Width * 0.2f, cx = c.X + c.Width / 2f, cy = c.Y + c.Height / 2f;
                using (var p = new Pen(hoverClear ? Theme.Text : Theme.Sub, Math.Max(1.2f, Height / 22f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawLine(p, cx - k, cy - k, cx + k, cy + k);
                    g.DrawLine(p, cx - k, cy + k, cx + k, cy - k);
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                StopRecording();
                hintTimer.Dispose();
            }
            base.Dispose(disposing);
        }

        /// <summary>Cancels recording when the mouse goes down anywhere else in the app.</summary>
        sealed class ClickOutsideFilter : IMessageFilter
        {
            readonly HotkeyBox owner;
            public ClickOutsideFilter(HotkeyBox owner) { this.owner = owner; }

            public bool PreFilterMessage(ref Message m)
            {
                const int WM_LBUTTONDOWN = 0x201, WM_RBUTTONDOWN = 0x204, WM_MBUTTONDOWN = 0x207, WM_NCLBUTTONDOWN = 0xA1;
                if ((m.Msg == WM_LBUTTONDOWN || m.Msg == WM_RBUTTONDOWN || m.Msg == WM_MBUTTONDOWN || m.Msg == WM_NCLBUTTONDOWN) &&
                    owner.IsHandleCreated && m.HWnd != owner.Handle)
                {
                    var o = owner;
                    try { o.BeginInvoke(new Action(o.Cancel)); } catch { }
                }
                return false;
            }
        }
    }
}
