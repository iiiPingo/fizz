using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace Fizz
{
    /// <summary>Dark owner-drawn list with optional checkboxes and drag-to-reorder.</summary>
    internal sealed class DarkList : ListBox
    {
        public bool Checkable, Reorderable;
        public Func<object, bool> IsChecked;
        public Action<object> ToggleChecked;
        public Func<object, string> TextOf;
        public Func<object, string> SubTextOf;
        public event Action Reordered;
        int dragFrom = -1;
        Point dragStart;

        public ScrollRail Rail;

        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.Style &= ~0x00200000; return cp; } // no WS_VSCROLL: Fizz draws its own thin scrollbar
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            // wheel / keys / programmatic scrolling all end up here
            if (Rail != null && (m.Msg == 0x020A || m.Msg == 0x0100 || m.Msg == 0x0115 || m.Msg == 0x0197 || m.Msg == 0x0180 || m.Msg == 0x0184 || m.Msg == 0x0182)) Rail.Ping();
        }

        SpringFloat scroll; // smooth momentum scrolling: the wheel sets a target row, the list glides there

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            int lines = Math.Max(1, SystemInformation.MouseWheelScrollLines);
            int maxTop = Math.Max(0, Items.Count - Math.Max(1, ClientSize.Height / Math.Max(1, ItemHeight)));
            if (scroll == null)
            {
                scroll = new SpringFloat(this, TopIndex, 0.22f);
                scroll.Changed += () => { int t = (int)Math.Round(scroll.Value); if (t != TopIndex && t >= 0) TopIndex = Math.Min(t, maxTopNow()); if (Rail != null) Rail.Ping(); };
            }
            if (!scroll.Active) scroll.Jump(TopIndex);
            float target = Math.Max(0, Math.Min(maxTop, scroll.Target - Math.Sign(e.Delta) * lines));
            scroll.SetTarget(target);
            if (Rail != null) Rail.Ping();
        }

        int maxTopNow() { return Math.Max(0, Items.Count - Math.Max(1, ClientSize.Height / Math.Max(1, ItemHeight))); }

        public DarkList(int itemHeight)
        {
            DrawMode = DrawMode.OwnerDrawFixed;
            ItemHeight = itemHeight;
            BorderStyle = BorderStyle.None;
            BackColor = Theme.ControlBg;
            ForeColor = Theme.Text;
            IntegralHeight = false;
            AllowDrop = true;
        }

        /// <summary>The on/off switch at the start of a checkable row.</summary>
        Rectangle CheckRect(Rectangle b)
        {
            int h = (int)(b.Height * 0.46), w = (int)(h * 1.8);
            return new Rectangle(b.X + 8, b.Y + (b.Height - h) / 2, w, h);
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return;
            var g = e.Graphics;
            g.SetClip(e.Bounds, CombineMode.Intersect);
            bool sel = (e.State & DrawItemState.Selected) != 0;
            using (var bg = new SolidBrush(BackColor)) g.FillRectangle(bg, e.Bounds);
            Ui.Smooth(g);
            if (sel) Ui.Fill(g, new RectangleF(e.Bounds.X + 1.5f, e.Bounds.Y + 1.5f, e.Bounds.Width - 3, e.Bounds.Height - 3), Theme.Selected, 6);
            object item = Items[e.Index];
            int x = e.Bounds.X + 8;
            if (Checkable)
            {
                // a small toggle switch per row (same look as the other switches)
                var cr = CheckRect(e.Bounds);
                bool on = IsChecked != null && IsChecked(item);
                float rad = cr.Height / 2f;
                Ui.Fill(g, cr, on ? Theme.Accent : Theme.ControlHover, rad);
                if (!on) Ui.Stroke(g, new RectangleF(cr.X + 0.5f, cr.Y + 0.5f, cr.Width - 1, cr.Height - 1), Theme.Mix(Theme.Border, Theme.Dim, 0.5f), rad);
                float knob = cr.Height - 4;
                using (var b = new SolidBrush(on ? Theme.OnColor(Theme.Accent) : Theme.Sub))
                    g.FillEllipse(b, on ? cr.Right - knob - 2 : cr.X + 2, cr.Y + 2, knob, knob);
                x = cr.Right + 10;
            }
            string text = TextOf != null ? TextOf(item) : item.ToString();
            string sub = SubTextOf != null ? SubTextOf(item) : null;
            var tr = new Rectangle(x, e.Bounds.Y, e.Bounds.Right - x - 6, e.Bounds.Height);
            // PreserveGraphicsClipping: text never paints past the row (no sliced rows over the list's rounded border)
            const TextFormatFlags row = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsClipping;
            int subW = string.IsNullOrEmpty(sub) ? 0 : Math.Min(tr.Width / 2, TextRenderer.MeasureText(sub, Font).Width + 4);
            TextRenderer.DrawText(g, text, Font, new Rectangle(tr.X, tr.Y, tr.Width - subW - (subW > 0 ? 8 : 0), tr.Height), Theme.Text, row | TextFormatFlags.Left);
            if (subW > 0)
                TextRenderer.DrawText(g, sub, Font, new Rectangle(tr.Right - subW, tr.Y, subW, tr.Height), Theme.Sub, row | TextFormatFlags.Right);

        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            int i = IndexFromPoint(e.Location);
            if (i < 0) return;
            if (Checkable && e.Button == MouseButtons.Left && CheckRect(GetItemRectangle(i)).Contains(e.Location) && ToggleChecked != null)
            {
                ToggleChecked(Items[i]);
                Invalidate(GetItemRectangle(i));
                return;
            }
            if (Reorderable) { dragFrom = i; dragStart = e.Location; }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragFrom >= 0 && e.Button == MouseButtons.Left && Math.Abs(e.Y - dragStart.Y) > 4)
            {
                int from = dragFrom;
                dragFrom = -1;
                DoDragDrop(from, DragDropEffects.Move);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); dragFrom = -1; }

        protected override void OnDragOver(DragEventArgs e)
        {
            base.OnDragOver(e);
            e.Effect = e.Data.GetDataPresent(typeof(int)) ? DragDropEffects.Move : DragDropEffects.None;
        }

        protected override void OnDragDrop(DragEventArgs e)
        {
            base.OnDragDrop(e);
            if (!e.Data.GetDataPresent(typeof(int))) return;
            int from = (int)e.Data.GetData(typeof(int));
            int to = IndexFromPoint(PointToClient(new Point(e.X, e.Y)));
            if (to < 0) to = Items.Count - 1;
            MoveItem(from, to);
        }

        public void MoveItem(int from, int to)
        {
            if (from < 0 || from >= Items.Count || to < 0 || to >= Items.Count || from == to) return;
            object it = Items[from];
            Items.RemoveAt(from);
            Items.Insert(to, it);
            SelectedIndex = to;
            var r = Reordered; if (r != null) r();
        }
    }

    /// <summary>
    /// The rounded container around a <see cref="DarkList"/>: even padding on every side (bottom included) and a list height
    /// snapped to whole rows, so a row is never sliced by the container's edge. Re-lays itself out on every resize.
    /// </summary>
    internal sealed class ListHost : RoundHost
    {
        public readonly DarkList List;
        readonly float k;

        public ListHost(DarkList list, float scale)
        {
            List = list;
            k = scale;
            Radius = (int)Math.Round(10 * k);
            BackColor = Theme.ControlBg;
            list.BackColor = Theme.ControlBg;
            list.Rail = new ScrollRail(list) { BackColor = Theme.ControlBg };
            Controls.Add(list);
            Controls.Add(list.Rail);
        }

        /// <summary>The list's height for <paramref name="avail"/> pixels: whole rows only (at least one).</summary>
        public static int SnapRows(int avail, int itemHeight)
        {
            if (itemHeight <= 0) return Math.Max(0, avail);
            return Math.Max(1, avail / itemHeight) * itemHeight;
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int pad = (int)Math.Round(6 * k), rail = (int)Math.Round(6 * k);
            int h = SnapRows(Height - pad * 2, List.ItemHeight);
            int top = (Height - h) / 2;
            List.SetBounds(pad, top, Math.Max(1, Width - pad * 2 - rail - (int)Math.Round(4 * k)), h);
            List.Rail.SetBounds(Width - pad - rail, top, rail, h);
        }
    }

    internal sealed class SettingsForm : Form
    {
        readonly FizzApp app;
        FizzSettings S { get { return app.Settings; } }
        readonly float dpi, k; // dpi: the monitor's scale; k: dpi x UI zoom (every size in this window)
        readonly Panel body = new Panel(), footer = new Panel();
        readonly NavRail rail;
        readonly Dictionary<string, ScrollPage> pages = new Dictionary<string, ScrollPage>();
        /// <summary>Side menu pages, top to bottom.</summary>
        public static readonly string[] PageNames = { "Stats", "Overlay", "Games", "Sensors", "Sessions", "Shortcuts", "Appearance", "Advanced" };
        WheelRouter wheel;
        Timer zoomTimer;
        int pendingZoom = Theme.UiZoom;
        Label zoomValue;
        readonly Label status = new Label();
        Button closeBtn;
        Panel topLine;
        Icon windowIcon;
        bool loading;
        SensorPickerForm picker;

        // stats page
        DarkCombo presetBox;
        DarkList statList;
        Label statTitle, thrHint;
        CheckBox showLabel, showUnit, colorsOn;
        DarkNum amber, red;
        Panel thrPanel;
        // look page
        DarkCombo layoutBox;
        Slider fontBar, opacityBar;
        Label fontVal, opacityVal, lookFor;
        CheckBox bgCheck, frostedCheck, graphCheck, tempWarnCheck;
        SwatchRow accentRow;
        OverlayPreviewCard preview;
        Label offsetHint;
        LinkLabel resetOffset;
        DarkCombo cornerBox, modeBox, rateBox, screenBox, windowedBox;
        DarkNum marginBox;
        // games page
        DarkList gameList;
        TextBox gameInput, notGameInput;
        DarkList notGameList;
        DarkCombo gamePresetBox, gameLayoutBox;
        Segmented appListPick;
        Label appListHint;
        bool editIgnore; // bottom list on the Games page: false = Not games, true = Ignore list
        CheckBox gameHide;
        Button removeGameBtn;
        // advanced
        HotkeyBox hkToggle, hkLayout, hkPreset;
        readonly Label[] hkWarn = new Label[3];
        CheckBox startWin, summaryCheck, csvCheck, gameSummary;
        Segmented themePick;
        SwatchRow appAccentRow;
        CheckBox smoothUi, trackingCheck, autoUpdate;
        SessionsView sessions;
        string currentPage = "Stats";

        int S96(float v) { return (int)Math.Round(v * k); }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Ui.DarkTitleBar(this); }

        public SettingsForm(FizzApp app) : this(app, "Stats", null) { }

        public SettingsForm(FizzApp app, string startPage) : this(app, startPage, null) { }

        /// <param name="at">Where the window will sit (rebuilt after a theme, accent or monitor DPI change); null = centred.</param>
        public SettingsForm(FizzApp app, string startPage, Point? at)
        {
            this.app = app;
            // size and place: the saved window (size in 96 dpi units, so it looks the same on any monitor), else 940 x 680 centred
            Point? savedAt = S.WindowW > 0 && S.WindowH > 0 ? new Point(S.WindowX, S.WindowY) : at;
            dpi = DpiScaleAt(savedAt);
            k = Theme.EffectiveScale(dpi, Theme.UiZoom);
            Text = "Fizz settings";
            windowIcon = Surface.LogoIcon(32, Theme.Accent); // our own clone: clearing the logo cache can never break it
            Icon = windowIcon;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.Ui(10f);
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimizeBox = true;
            AutoScaleMode = AutoScaleMode.None;
            KeyPreview = true;
            StartPosition = FormStartPosition.Manual;
            PlaceWindow(savedAt);

            rail = new NavRail(k, S.SidebarCollapsed) { Version = "2.0.0", Font = Font };
            body.BackColor = Theme.Bg;
            footer.BackColor = Theme.Nav;
            footer.Paint += (s, e) => { if (!Theme.Hairline.IsEmpty) using (var pen = new Pen(Theme.Hairline)) e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0); };
            Controls.AddRange(new Control[] { rail, body, footer });
            if (!Theme.Hairline.IsEmpty)
            {
                // OLED and Light: a 1px hairline right under the title bar (y = 0), so the window's parts stay apart
                topLine = new Panel { Bounds = new Rectangle(0, 0, ClientSize.Width, 1), BackColor = Theme.Hairline };
                Controls.Add(topLine);
                topLine.BringToFront();
            }
            if (IsHandleCreated) Ui.DarkTitleBar(this); // the DPI check above may have created the window already
            LayoutShell(rail.CurrentWidth);

            BuildStatsPage(); BuildLookPage(); BuildGamesPage(); BuildSensorsPage(); BuildSessionsPage(); BuildAppearancePage(); BuildAdvancedPage();
            BuildShortcutsPage();
            var glyphs = new[] { Theme.GStats, Theme.GOverlay, Theme.GGames, Theme.GSensors, Theme.GSessions, Theme.GKeyboard, Theme.GLook, Theme.GAdvanced };
            for (int i = 0; i < PageNames.Length; i++) rail.Add(PageNames[i], glyphs[i]);
            rail.Picked += n => ShowPage(n, true);
            rail.CollapsedChanged += c => { S.SidebarCollapsed = c; Changed(); };
            rail.WidthChanged += LayoutShell;

            status.ForeColor = Theme.Sub;
            status.TextAlign = ContentAlignment.MiddleLeft;
            status.UseMnemonic = false;
            footer.Controls.Add(status);
            closeBtn = Btn("Close", 0, S96(11), S96(88));
            closeBtn.Click += (s, e) => Close();
            footer.Controls.Add(closeBtn);
            LayoutShell(rail.CurrentWidth);

            var tick = new Timer { Interval = 1000 };
            tick.Tick += (s, e) => UpdateStatus();
            tick.Start();
            FormClosed += (s, e) => { tick.Dispose(); if (picker != null && !picker.IsDisposed) picker.Close(); };

            // UI zoom: Ctrl+= / Ctrl+- / Ctrl+0 (ProcessCmdKey) and Ctrl+wheel; rebuilt once the keys settle
            zoomTimer = new Timer { Interval = 260 };
            zoomTimer.Tick += (s, e) => { zoomTimer.Stop(); if (pendingZoom != Theme.UiZoom) { string page = currentPage; BeginInvoke(new Action(() => app.UiZoomChanged(pendingZoom, page))); } };
            FormClosed += (s, e) => zoomTimer.Dispose();
            wheel = new WheelRouter(this, d => QueueZoom(ZoomKeys.Apply(pendingZoom, d)));
            Activated += (s, e) => { Application.RemoveMessageFilter(wheel); Application.AddMessageFilter(wheel); };
            Deactivate += (s, e) => Application.RemoveMessageFilter(wheel);
            FormClosed += (s, e) => Application.RemoveMessageFilter(wheel);
            FormClosing += (s, e) => SavePlacement();
            Resize += (s, e) => LayoutShell(rail.CurrentWidth);

            RefreshFromApp();
            ShowPage(pages.ContainsKey(startPage ?? "") ? startPage : "Stats", false);
            TextInputs.AttachAll(this); // Ctrl+Backspace / Ctrl+Delete / Ctrl+A / multi-step undo in every text box
        }

        /// <summary>DPI scale (1 = 96 dpi) of the monitor the window will open on.</summary>
        float DpiScaleAt(Point? at)
        {
            if (at.HasValue)
            {
                try
                {
                    uint dx, dy;
                    IntPtr mon = Native.MonitorFromPoint(new Native.POINT(at.Value.X + 40, at.Value.Y + 40), Native.MONITOR_DEFAULTTONEAREST);
                    if (Native.GetDpiForMonitor(mon, 0, out dx, out dy) == 0 && dx >= 48) return dx / 96f;
                }
                catch { }
            }
            using (var g = CreateGraphics()) return g.DpiX / 96f;
        }

        /// <summary>Restores the saved size, place and maximized state, clamped so the window is fully on a screen.</summary>
        void PlaceWindow(Point? at)
        {
            var screens = Screen.AllScreens.OrderBy(sc => sc.Primary ? 0 : 1).Select(sc => sc.WorkingArea).ToArray();
            Rectangle saved = Rectangle.Empty;
            if (S.WindowW > 0 && S.WindowH > 0)
                saved = new Rectangle(S.WindowX, S.WindowY, (int)Math.Round(S.WindowW * dpi), (int)Math.Round(S.WindowH * dpi));
            else if (at.HasValue)
                saved = new Rectangle(at.Value.X, at.Value.Y, (int)Math.Round(WindowPlacement.DefaultW * dpi), (int)Math.Round(WindowPlacement.DefaultH * dpi));
            var min = new Size((int)Math.Round(WindowPlacement.MinW * dpi), (int)Math.Round(WindowPlacement.MinH * dpi));
            var r = WindowPlacement.Restore(saved, screens, new Size((int)Math.Round(WindowPlacement.DefaultW * dpi), (int)Math.Round(WindowPlacement.DefaultH * dpi)), min);
            var work = Screen.FromRectangle(r).WorkingArea;
            MinimumSize = new Size(Math.Min(min.Width, work.Width), Math.Min(min.Height, work.Height));
            Bounds = r;
            if (S.WindowMaximized) WindowState = FormWindowState.Maximized;
        }

        /// <summary>Remembers size (in 96 dpi units), place and maximized state for next time (closing, or a rebuild).</summary>
        public void SavePlacement()
        {
            try
            {
                if (!IsHandleCreated || IsDisposed) return;
                var r = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                if (r.Width <= 0 || r.Height <= 0) return;
                float d = dpi;
                uint dx, dy;
                IntPtr mon = Native.MonitorFromWindow(Handle, Native.MONITOR_DEFAULTTONEAREST);
                if (Native.GetDpiForMonitor(mon, 0, out dx, out dy) == 0 && dx >= 48) d = dx / 96f;
                S.WindowX = r.X; S.WindowY = r.Y;
                S.WindowW = (int)Math.Round(r.Width / d); S.WindowH = (int)Math.Round(r.Height / d);
                S.WindowMaximized = WindowState == FormWindowState.Maximized;
            }
            catch (Exception ex) { Log.Error("Settings.SavePlacement", ex); }
        }

        /// <summary>Shows the new zoom right away; the window is rebuilt at that size once the keys or wheel settle.</summary>
        void QueueZoom(int percent)
        {
            pendingZoom = Theme.ClampZoom(percent);
            ShowNote("UI zoom " + pendingZoom + "%" + (pendingZoom == Theme.ZoomDefault ? " (default)" : ""));
            if (zoomValue != null) zoomValue.Text = pendingZoom + "%";
            zoomTimer.Stop();
            zoomTimer.Start();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            var cmd = HotkeyBox.AnyRecording ? null : ZoomKeys.Command(keyData);
            if (cmd.HasValue) { QueueZoom(ZoomKeys.Apply(pendingZoom, cmd.Value)); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        /// <summary>Side menu is <paramref name="navW"/> wide: the pages and footer take the rest (runs every animation step).</summary>
        void LayoutShell(int navW)
        {
            int w = ClientSize.Width, h = ClientSize.Height, fh = S96(52);
            SuspendLayout();
            rail.SetBounds(0, 0, navW, h);
            body.SetBounds(navW, 0, Math.Max(1, w - navW), h - fh);
            footer.SetBounds(navW, h - fh, Math.Max(1, w - navW), fh);
            foreach (var p in pages.Values) p.Size = body.Size;
            if (closeBtn != null) closeBtn.Left = footer.Width - closeBtn.Width - S96(16);
            status.SetBounds(S96(18), S96(8), Math.Max(10, footer.Width - S96(140)), S96(36));
            if (topLine != null) { topLine.Width = w; topLine.BringToFront(); }
            ResumeLayout(false);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            if (windowIcon != null) { Icon = null; windowIcon.Dispose(); windowIcon = null; }
            // after the controls are gone: the fonts they borrowed
            BeginInvokeDispose(new[] { titleFont, cardTitleFont, semiFont, Font });
        }

        static void BeginInvokeDispose(Font[] fonts)
        {
            var t = new Timer { Interval = 50 };
            t.Tick += (s, e) => { t.Stop(); t.Dispose(); foreach (var f in fonts) if (f != null) try { f.Dispose(); } catch { } };
            t.Start();
        }

        /// <summary>
        /// Moved to a monitor with a different scale (WM_DPICHANGED): take Windows' suggested size, then rebuild the window at
        /// the new DPI in the same place on the same page, so text and controls stay crisp.
        /// </summary>
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_DPICHANGED)
            {
                try
                {
                    var r = (Native.RECT)System.Runtime.InteropServices.Marshal.PtrToStructure(m.LParam, typeof(Native.RECT));
                    Native.SetWindowPos(Handle, IntPtr.Zero, r.Left, r.Top, r.Width, r.Height, Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
                    float newDpi = (m.WParam.ToInt64() & 0xFFFF) / 96f;
                    if (Visible && Math.Abs(newDpi - dpi) > 0.01f)
                    {
                        var at = new Point(r.Left, r.Top);
                        string page = currentPage;
                        BeginInvoke(new Action(() => app.RebuildSettings(page, at)));
                    }
                }
                catch (Exception ex) { Log.Error("Settings.DpiChanged", ex); }
                return;
            }
            base.WndProc(ref m);
        }

        // ---------- small control factories ----------

        Button Btn(string text, int x, int y, int w)
        {
            return new RoundButton { Text = text, ForeColor = Theme.Text, BackColor = Theme.ControlBg, Font = Font, Bounds = new Rectangle(x, y, w, S96(30)) };
        }

        static Label Lbl(Control parent, string text, int x, int y, Color? color = null, Font font = null)
        {
            var l = new Label { Text = text, AutoSize = true, Location = new Point(x, y), ForeColor = color ?? Theme.Sub, BackColor = Color.Transparent, UseMnemonic = false };
            if (font != null) l.Font = font;
            parent.Controls.Add(l);
            return l;
        }

        CheckBox Chk(Control parent, string text, int x, int y, EventHandler onChange)
        {
            var c = new Toggle { Text = text, Location = new Point(x, y - S96(2)), ForeColor = Theme.Text, Font = Font };
            c.FitWidth(S96(24));
            c.CheckedChanged += (s, e) => { if (!loading) onChange(s, e); };
            parent.Controls.Add(c);
            return c;
        }

        DarkCombo Combo(Control parent, int x, int y, int w, EventHandler onChange)
        {
            var c = new DarkCombo { Bounds = new Rectangle(x, y - S96(2), w, S96(30)), Font = Font };
            c.SelectedIndexChanged += (s, e) => { if (!loading) onChange(s, e); };
            parent.Controls.Add(c);
            return c;
        }

        DarkNum Num(Control parent, int x, int y, decimal min, decimal max, decimal step, int decimals, EventHandler onChange)
        {
            var n = new DarkNum { Minimum = min, Maximum = max, Increment = step, DecimalPlaces = decimals, Font = Font, Bounds = new Rectangle(x, y - S96(2), S96(96), S96(30)) };
            n.ValueChanged += (s, e) => { if (!loading) onChange(s, e); };
            parent.Controls.Add(n);
            return n;
        }

        TextBox Txt(Control parent, int x, int y, int w)
        {
            var host = new RoundHost { Bounds = new Rectangle(x, y - S96(2), w, S96(30)), BackColor = Theme.ControlBg };
            var t = new TextBox { BackColor = Theme.ControlBg, ForeColor = Theme.Text, BorderStyle = BorderStyle.None, Font = Font };
            t.SetBounds(S96(8), (host.Height - t.PreferredHeight) / 2 + 1, w - S96(16), t.PreferredHeight);
            host.Controls.Add(t);
            host.Click += (s, e) => t.Focus();
            parent.Controls.Add(host);
            return t;
        }

        /// <summary>Rounded matte container holding a dark list plus its thin scrollbar (rows never show cut in half).</summary>
        DarkList MakeList(Control parent, Rectangle bounds)
        {
            var host = new ListHost(new DarkList(S96(34)) { Font = Font }, k) { Bounds = bounds };
            parent.Controls.Add(host);
            return host.List;
        }

        ScrollPage Page(string name)
        {
            var p = new ScrollPage { Bounds = new Rectangle(0, 0, body.Width, body.Height), BackColor = Theme.Bg, Visible = false, UiScale = k, AutoScrollMargin = new Size(0, S96(24)) };
            body.Controls.Add(p);
            pages[name] = p;
            Lbl(p, name, S96(24), S96(14), Theme.Text, TitleFont);
            return p;
        }

        void ShowPage(string name, bool animate)
        {
            ScrollPage next, old;
            if (!pages.TryGetValue(name, out next)) return;
            pages.TryGetValue(currentPage, out old);
            currentPage = name;
            rail.Select(name, animate);
            bool fade = animate && Motion.Enabled && old != null && old != next && old.Visible && Visible && IsHandleCreated && body.Width > 1 && body.Height > 1;
            Bitmap from = null, to = null;
            if (fade)
            {
                try
                {
                    from = new Bitmap(body.Width, body.Height);
                    old.DrawToBitmap(from, new Rectangle(0, 0, body.Width, body.Height));
                }
                catch { if (from != null) from.Dispose(); from = null; }
            }
            foreach (var kv in pages) kv.Value.Visible = kv.Key == name;
            if (from == null) return;
            try
            {
                to = new Bitmap(body.Width, body.Height);
                next.DrawToBitmap(to, new Rectangle(0, 0, body.Width, body.Height));
                var cover = new FadeCover(from, to) { Bounds = new Rectangle(0, 0, body.Width, body.Height) };
                body.Controls.Add(cover);
                cover.BringToFront();
                cover.Run();
            }
            catch (Exception ex)
            {
                Log.Error("Settings.Fade", ex);
                from.Dispose();
                if (to != null) to.Dispose();
            }
        }

        void Changed()
        {
            if (loading) return;
            app.SettingsChanged(true);
            if (preview != null) preview.Changed();
        }

        Preset EditingPreset { get { return S.FindPreset(presetBox != null ? presetBox.SelectedItem as string : null) ?? S.Active; } }

        // ================= Stats =================

        void BuildStatsPage()
        {
            var p = Page("Stats");
            Lbl(p, "Preset", S96(24), S96(58));
            presetBox = Combo(p, S96(80), S96(54), S96(170), (s, e) =>
            {
                S.ActivePreset = presetBox.SelectedItem as string ?? S.ActivePreset;
                Changed();
                LoadPresetIntoUi();
            });
            var nw = Btn("New", S96(260), S96(53), S96(60)); nw.Click += (s, e) => NewPreset(); p.Controls.Add(nw);
            var rn = Btn("Rename", S96(326), S96(53), S96(70)); rn.Click += (s, e) => RenamePreset(); p.Controls.Add(rn);
            var dl = Btn("Delete", S96(402), S96(53), S96(64)); dl.Click += (s, e) => DeletePreset(); p.Controls.Add(dl);
            Lbl(p, "Ctrl+Alt+P cycles", S96(476), S96(58), Theme.Dim);

            Lbl(p, "Switch on what to show. Drag a row or use the arrows to reorder.", S96(24), S96(94), Theme.Dim);
            statList = MakeList(p, new Rectangle(S96(24), S96(116), S96(290), S96(340)));
            statList.Checkable = true; statList.Reorderable = true;
            statList.TextOf = o => Stats.Get(ItemStat((StatItem)o)).Name;
            statList.SubTextOf = o => { var d = Stats.Get(ItemStat((StatItem)o)); return d.Label; };
            statList.IsChecked = o => ((StatItem)o).On;
            statList.ToggleChecked = o => { ((StatItem)o).On = !((StatItem)o).On; Changed(); };
            statList.Reordered += () =>
            {
                var pr = EditingPreset;
                pr.Items.Clear();
                foreach (StatItem it in statList.Items) pr.Items.Add(it);
                Changed();
            };
            statList.SelectedIndexChanged += (s, e) => LoadStatDetails();
            var up = Btn("", S96(24), S96(462), S96(40)); ((RoundButton)up).Glyph = Theme.GUp; up.Click += (s, e) => statList.MoveItem(statList.SelectedIndex, statList.SelectedIndex - 1); p.Controls.Add(up);
            var dn = Btn("", S96(70), S96(462), S96(40)); ((RoundButton)dn).Glyph = Theme.GDown; dn.Click += (s, e) => statList.MoveItem(statList.SelectedIndex, statList.SelectedIndex + 1); p.Controls.Add(dn);
            var reset = Btn("Reset order", S96(116), S96(462), S96(110));
            reset.Click += (s, e) =>
            {
                var pr = EditingPreset;
                MetricOrder.ResetOrder(pr.Items);
                LoadPresetIntoUi();
                Changed();
            };
            p.Controls.Add(reset);

            int x = S96(336);
            statTitle = Lbl(p, "", x, S96(116), Theme.Text, CardTitleFont);
            showLabel = Chk(p, "Show label (e.g. \"GPU\")", x, S96(150), (s, e) => { var it = SelectedItem(); if (it != null) { it.Label = showLabel.Checked; Changed(); } });
            showUnit = Chk(p, "Show unit (64°C vs 64°)", x, S96(178), (s, e) => { var it = SelectedItem(); if (it != null) { it.Unit = showUnit.Checked; Changed(); } });

            thrPanel = new Panel { Bounds = new Rectangle(x, S96(218), S96(284), S96(170)), BackColor = Theme.Bg };
            p.Controls.Add(thrPanel);
            colorsOn = Chk(thrPanel, "Color by value", 0, 0, (s, e) => SaveThreshold());
            Lbl(thrPanel, "Amber", 0, S96(38), Theme.Warn);
            amber = Num(thrPanel, S96(50), S96(34), -1000, 100000, 1, 1, (s, e) => SaveThreshold());
            amber.Width = S96(88);
            Lbl(thrPanel, "Red", S96(154), S96(38), Theme.Red);
            red = Num(thrPanel, S96(186), S96(34), -1000, 100000, 1, 1, (s, e) => SaveThreshold());
            red.Width = S96(88);
            thrHint = Lbl(thrPanel, "", 0, S96(76), Theme.Dim);
            thrHint.AutoSize = false; thrHint.Size = new Size(S96(284), S96(90));
            Lbl(p, "Colors apply to every preset.", x, S96(392), Theme.Dim);
        }

        static Stat ItemStat(StatItem it) { Stat s; Stats.TryParse(it.Id, out s); return s; }
        StatItem SelectedItem() { return statList.SelectedItem as StatItem; }

        void LoadPresetIntoUi()
        {
            loading = true;
            try
            {
                var pr = EditingPreset;
                int sel = Math.Max(0, statList.SelectedIndex);
                statList.Items.Clear();
                foreach (var it in pr.Items) statList.Items.Add(it);
                if (statList.Items.Count > 0) statList.SelectedIndex = Math.Min(sel, statList.Items.Count - 1);
                layoutBox.SelectedIndex = pr.Vertical ? 1 : 0;
                fontBar.Value = Math.Max(fontBar.Minimum, Math.Min(fontBar.Maximum, (int)Math.Round(pr.FontSize * 2)));
                fontVal.Text = pr.FontSize.ToString("0.#") + " pt";
                opacityBar.Value = Math.Max(opacityBar.Minimum, Math.Min(opacityBar.Maximum, pr.Opacity));
                opacityVal.Text = pr.Opacity + "%";
                bgCheck.Checked = pr.Background;
                Color c; FizzSettings.TryColor(pr.Accent, out c);
                accentRow.Value = c.IsEmpty ? Theme.DefaultAccent : c;
                lookFor.Text = "Look of preset \"" + pr.Name + "\"";
            }
            finally { loading = false; }
            LoadStatDetails();
        }

        void LoadStatDetails()
        {
            var it = SelectedItem();
            bool was = loading;
            loading = true;
            try
            {
                if (it == null) { statTitle.Text = ""; thrPanel.Visible = false; return; }
                var id = ItemStat(it);
                var d = Stats.Get(id);
                statTitle.Text = d.Name;
                showLabel.Checked = it.Label;
                showLabel.Enabled = d.Label.Length > 0;
                showUnit.Checked = it.Unit;
                var t = S.Threshold(id);
                thrPanel.Visible = d.HasThreshold || id == Stat.PresentMode;
                if (t != null)
                {
                    colorsOn.Checked = t.Enabled;
                    bool numeric = d.HasThreshold;
                    amber.Visible = red.Visible = numeric;
                    foreach (Control c in thrPanel.Controls) if (c is Label && c != thrHint) c.Visible = numeric;
                    if (numeric)
                    {
                        amber.Value = Clamp((decimal)t.Amber, amber);
                        red.Value = Clamp((decimal)t.Red, red);
                        thrHint.Text = (d.LowerIsWorse ? "Turns amber, then red, when it drops below these." : "Turns amber, then red, once it reaches these.") +
                                       (d.IsTemp ? "\nBelow amber it shows green." : "");
                    }
                    else thrHint.Text = "Green: iFlip / MPO iFlip (lowest latency)\nAmber: Composed (DWM adds a frame)\nRed: Copy (slowest path)";
                    thrHint.Top = numeric ? S96(76) : S96(32);
                }
            }
            finally { loading = was; }
        }

        static decimal Clamp(decimal v, DarkNum n) { return Math.Max(n.Minimum, Math.Min(n.Maximum, v)); }

        void SaveThreshold()
        {
            var it = SelectedItem();
            if (it == null || loading) return;
            var t = S.Threshold(ItemStat(it));
            if (t == null) return;
            t.Enabled = colorsOn.Checked;
            t.Amber = (float)amber.Value;
            t.Red = (float)red.Value;
            Changed();
        }

        void NewPreset()
        {
            string name = Prompt("New preset", "Name for the new preset (copies the current one):", "My preset");
            if (string.IsNullOrWhiteSpace(name)) return;
            name = name.Trim();
            if (S.FindPreset(name) != null) { Notice("A preset with that name already exists."); return; }
            S.Presets.Add(EditingPreset.Clone(name));
            S.ActivePreset = name;
            Changed();
            RefreshFromApp();
        }

        void RenamePreset()
        {
            var pr = EditingPreset;
            string name = Prompt("Rename preset", "New name:", pr.Name);
            if (string.IsNullOrWhiteSpace(name) || name.Trim() == pr.Name) return;
            name = name.Trim();
            if (S.FindPreset(name) != null) { Notice("A preset with that name already exists."); return; }
            foreach (var g in S.Games) if (string.Equals(g.Preset, pr.Name, StringComparison.OrdinalIgnoreCase)) g.Preset = name;
            pr.Name = name;
            S.ActivePreset = name;
            Changed();
            RefreshFromApp();
        }

        void DeletePreset()
        {
            if (S.Presets.Count <= 1) { Notice("You need at least one preset."); return; }
            var pr = EditingPreset;
            if (!Confirm("Delete preset \"" + pr.Name + "\"?", "Delete")) return;
            S.Presets.Remove(pr);
            foreach (var g in S.Games) if (string.Equals(g.Preset, pr.Name, StringComparison.OrdinalIgnoreCase)) g.Preset = "";
            S.ActivePreset = S.Presets[0].Name;
            Changed();
            RefreshFromApp();
        }

        Form DialogForm(string title, int h)
        {
            var f = new Form
            {
                Text = title, BackColor = Theme.Bg, ForeColor = Theme.Text, FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false,
                ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(S96(360), h), Font = Font, AutoScaleMode = AutoScaleMode.None
            };
            f.HandleCreated += (s, e) => Ui.DarkTitleBar(f);
            return f;
        }

        string Prompt(string title, string text, string value)
        {
            using (var f = DialogForm(title, S96(128)))
            {
                Lbl(f, text, S96(16), S96(16), Theme.Text);
                var t = Txt(f, S96(16), S96(44), S96(328)); t.Text = value;
                var ok = Btn("OK", S96(178), S96(86), S96(80)); ok.DialogResult = DialogResult.OK; f.Controls.Add(ok);
                var cancel = Btn("Cancel", S96(264), S96(86), S96(80)); cancel.DialogResult = DialogResult.Cancel; f.Controls.Add(cancel);
                f.AcceptButton = ok; f.CancelButton = cancel;
                return f.ShowDialog(this) == DialogResult.OK ? t.Text : null;
            }
        }

        /// <summary>Dark yes/no question (replaces the white Windows message box).</summary>
        bool Confirm(string text, string yes)
        {
            using (var f = DialogForm("Fizz", S96(118)))
            {
                var l = Lbl(f, text, S96(16), S96(18), Theme.Text);
                l.AutoSize = false; l.Size = new Size(S96(328), S96(44));
                var ok = Btn(yes, S96(178), S96(76), S96(80)); ok.DialogResult = DialogResult.OK; f.Controls.Add(ok);
                var cancel = Btn("Cancel", S96(264), S96(76), S96(80)); cancel.DialogResult = DialogResult.Cancel; f.Controls.Add(cancel);
                f.AcceptButton = ok; f.CancelButton = cancel;
                return f.ShowDialog(this) == DialogResult.OK;
            }
        }

        void Notice(string text)
        {
            using (var f = DialogForm("Fizz", S96(118)))
            {
                var l = Lbl(f, text, S96(16), S96(18), Theme.Text);
                l.AutoSize = false; l.Size = new Size(S96(328), S96(44));
                var ok = Btn("OK", S96(264), S96(76), S96(80)); ok.DialogResult = DialogResult.OK; f.Controls.Add(ok);
                f.AcceptButton = ok; f.CancelButton = ok;
                f.ShowDialog(this);
            }
        }

        // ================= Look =================

        void BuildLookPage()
        {
            var p = Page("Overlay");
            lookFor = Lbl(p, "", S96(24), S96(52), Theme.Dim);
            int x = S96(24), x2 = S96(140), y = S96(84), sw = S96(190);
            int xr = S96(432), wr = S96(212);
            Lbl(p, "Layout", x, y + 4);
            layoutBox = Combo(p, x2, y, S96(150), (s, e) => { EditingPreset.Layout = layoutBox.SelectedIndex == 1 ? "Vertical" : "Horizontal"; Changed(); });
            layoutBox.Items.AddRange(new object[] { "Horizontal", "Vertical" });
            Lbl(p, HotkeySpec.IsUnassigned(S.HotkeyLayout) ? "" : S.HotkeyLayout + " switches", x2 + S96(160), y + 4, Theme.Dim);

            y += S96(40);
            Lbl(p, "Font size", x, y + 6);
            fontBar = new Slider { Minimum = 14, Maximum = 44, Bounds = new Rectangle(x2, y, sw, S96(30)), BackColor = Theme.Bg };
            fontBar.ValueChanged += (s, e) => { fontVal.Text = (fontBar.Value / 2f).ToString("0.#") + " pt"; if (!loading) { EditingPreset.FontSize = fontBar.Value / 2f; Changed(); } };
            p.Controls.Add(fontBar);
            fontVal = Lbl(p, "", x2 + sw + S96(8), y + 6, Theme.Text);

            y += S96(40);
            Lbl(p, "Opacity", x, y + 6);
            opacityBar = new Slider { Minimum = 20, Maximum = 100, Bounds = new Rectangle(x2, y, sw, S96(30)), BackColor = Theme.Bg };
            opacityBar.ValueChanged += (s, e) => { opacityVal.Text = opacityBar.Value + "%"; if (!loading) { EditingPreset.Opacity = opacityBar.Value; Changed(); } };
            p.Controls.Add(opacityBar);
            opacityVal = Lbl(p, "", x2 + sw + S96(8), y + 6, Theme.Text);

            y += S96(40);
            bgCheck = Chk(p, "Dark background behind the stats", x2, y, (s, e) => { EditingPreset.Background = bgCheck.Checked; Changed(); });
            y += S96(28);
            frostedCheck = Chk(p, "Frosted pill backdrop", x2, y, (s, e) => { S.Frosted = frostedCheck.Checked; Changed(); });

            y += S96(36);
            Lbl(p, "Accent", x, y + 5);
            accentRow = new SwatchRow { Location = new Point(x2 - S96(4), y - S96(2)), Height = S96(24), BackColor = Theme.Bg };
            accentRow.Width = accentRow.PreferredWidth;
            accentRow.Picked += (s, e) => { EditingPreset.Accent = Theme.Hex(accentRow.Value); Changed(); };
            p.Controls.Add(accentRow);

            // right: live preview + Move overlay
            preview = new OverlayPreviewCard(scale => app.RenderPreview(EditingPreset, scale), k) { Bounds = new Rectangle(xr, S96(52), wr, S96(232)), BackColor = Theme.Bg };
            p.Controls.Add(preview);
            var move = new RoundButton { Text = "Move overlay", Primary = true, Font = Font, Bounds = new Rectangle(xr, S96(292), wr, S96(34)) };
            move.Click += (s, e) => app.StartMoveOverlay();
            p.Controls.Add(move);
            offsetHint = Lbl(p, "", xr, S96(334), Theme.Dim);
            offsetHint.AutoSize = false; offsetHint.Size = new Size(wr, S96(36));
            resetOffset = new LinkLabel { Text = "Snap back to the corner", AutoSize = true, Location = new Point(xr, S96(372)), LinkColor = Theme.AccentText, ActiveLinkColor = Theme.Text, LinkBehavior = LinkBehavior.HoverUnderline, BackColor = Color.Transparent };
            resetOffset.Click += (s, e) => { S.OffsetX = S.OffsetY = 0; Changed(); RefreshPlacement(); };
            p.Controls.Add(resetOffset);
            graphCheck = Chk(p, "Frametime graph", xr, S96(404), (s, e) => { S.FrametimeGraph = graphCheck.Checked; Changed(); });
            tempWarnCheck = Chk(p, "Temperature warnings", xr, S96(432), (s, e) => { S.TempWarnings = tempWarnCheck.Checked; Changed(); });
            var tempHint = Lbl(p, "CPU turns amber at 85°C, red at 95°C. GPU at 80°C and 90°C.", xr, S96(460), Theme.Dim);
            tempHint.AutoSize = false; tempHint.Size = new Size(wr, S96(36));

            y += S96(44);
            Lbl(p, "These apply to all presets:", x, y, Theme.Dim);
            y += S96(26);
            Lbl(p, "Show overlay", x, y + 4);
            modeBox = Combo(p, x2, y, S96(220), (s, e) => { S.Mode = modeBox.SelectedIndex == 1 ? "Always" : "Auto"; Changed(); });
            modeBox.Items.AddRange(new object[] { "Only when a game is in front", "Always" });
            y += S96(36);
            Lbl(p, "Position", x, y + 4);
            cornerBox = Combo(p, x2, y, S96(130), (s, e) => { S.Corner = new[] { "TopLeft", "TopRight", "BottomLeft", "BottomRight" }[cornerBox.SelectedIndex]; S.OffsetX = S.OffsetY = 0; Changed(); RefreshPlacement(); });
            cornerBox.Items.AddRange(new object[] { "Top left", "Top right", "Bottom left", "Bottom right" });
            Lbl(p, "Margin", x2 + S96(140), y + 4);
            marginBox = Num(p, x2 + S96(192), y, 0, 200, 2, 0, (s, e) => { S.Margin = (int)marginBox.Value; Changed(); });
            marginBox.Width = S96(84);
            y += S96(36);
            Lbl(p, "Update rate", x, y + 4);
            rateBox = Combo(p, x2, y, S96(150), (s, e) => { S.SampleMs = new[] { 250, 333, 500, 1000 }[rateBox.SelectedIndex]; Changed(); });
            rateBox.Items.AddRange(new object[] { "4x per second", "3x per second", "2x per second", "1x per second" });
            y += S96(36);
            Lbl(p, "Screen", x, y + 4);
            screenBox = Combo(p, x2, y, S96(260), (s, e) => { S.Screen = screenBox.SelectedIndex == 1 ? "Main" : "Active"; Changed(); });
            screenBox.Items.AddRange(new object[] { "Follow the window in front", "Main screen (when not in a game)" });
            y += S96(36);
            Lbl(p, "Windowed games", x, y + 4);
            windowedBox = Combo(p, x2, y, S96(260), (s, e) => { S.PinInWindow = windowedBox.SelectedIndex == 0; Changed(); });
            windowedBox.Items.AddRange(new object[] { "Inside the game window", "Corner of the screen" });
        }

        /// <summary>Preview placement + the "moved from the corner" hint.</summary>
        void RefreshPlacement()
        {
            if (preview == null) return;
            preview.Corner = S.Corner; preview.MarginPx = S.Margin; preview.OffsetX = S.OffsetX; preview.OffsetY = S.OffsetY;
            preview.Changed();
            bool moved = S.OffsetX != 0 || S.OffsetY != 0;
            offsetHint.Text = moved ? OverlayPlacement.Hint(S.Corner, S.OffsetX, S.OffsetY) : "Drag it anywhere on the screen. It stays click-through in games.";
            resetOffset.Visible = moved;
        }

        // ================= Games =================

        void BuildGamesPage()
        {
            var p = Page("Games");
            Lbl(p, "Hide the overlay in a game, give it its own preset, or get a summary when it closes.", S96(24), S96(52), Theme.Dim);
            gameList = MakeList(p, new Rectangle(S96(24), S96(78), S96(330), S96(196)));
            gameList.TextOf = o => ((GameRule)o).Exe;
            gameList.SubTextOf = o =>
            {
                var g = (GameRule)o;
                var tags = new List<string>();
                if (g.Hide) tags.Add("hidden");
                if (g.Summary) tags.Add("summary");
                if (!string.IsNullOrEmpty(g.Preset)) tags.Add(g.Preset);
                if (!string.IsNullOrEmpty(g.Layout)) tags.Add(g.Layout.ToLowerInvariant());
                return string.Join(" · ", tags);
            };
            gameList.SelectedIndexChanged += (s, e) => LoadGameDetails();
            gameList.KeyDown += (s, e) => { if (e.KeyCode == Keys.Delete) RemoveGame(); };

            int x = S96(372);
            gameHide = Chk(p, "Hide overlay in this game", x, S96(80), (s, e) => { var g = gameList.SelectedItem as GameRule; if (g != null) { g.Hide = gameHide.Checked; Changed(); gameList.Invalidate(); } });
            gameSummary = Chk(p, "Performance summary when it closes", x, S96(112), (s, e) => { var g = gameList.SelectedItem as GameRule; if (g != null) { g.Summary = gameSummary.Checked; Changed(); gameList.Invalidate(); } });
            Lbl(p, "Preset", x, S96(150));
            Lbl(p, "Layout", x + S96(140), S96(150));
            gameLayoutBox = Combo(p, x + S96(140), S96(172), S96(120), (s, e) =>
            {
                var g = gameList.SelectedItem as GameRule;
                if (g == null) return;
                g.Layout = new[] { GameLayouts.Preset, GameLayouts.Compact, GameLayouts.Full }[Math.Max(0, gameLayoutBox.SelectedIndex)];
                Changed(); gameList.Invalidate();
            });
            gameLayoutBox.Items.AddRange(new object[] { "Like preset", "Compact", "Full" });
            gamePresetBox = Combo(p, x, S96(172), S96(130), (s, e) =>
            {
                var g = gameList.SelectedItem as GameRule;
                if (g == null) return;
                g.Preset = gamePresetBox.SelectedIndex <= 0 ? "" : (string)gamePresetBox.SelectedItem;
                Changed(); gameList.Invalidate();
            });
            removeGameBtn = Btn("Remove", x, S96(214), S96(96));
            removeGameBtn.Click += (s, e) => RemoveGame();
            p.Controls.Add(removeGameBtn);

            // add a game: pick it from the open apps, or type its exe
            var pickGame = Btn("Add running app…", S96(24), S96(283), S96(150));
            pickGame.Click += (s, e) => RunningAppPicker.ShowFor(pickGame, S.Games.Select(g => g.Exe).ToList(), AddGame);
            p.Controls.Add(pickGame);
            Lbl(p, "or exe", S96(184), S96(289), Theme.Dim);
            gameInput = Txt(p, S96(232), S96(285), S96(122));
            gameInput.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { AddGame(gameInput.Text); e.SuppressKeyPress = true; } };
            var add = Btn("Add", S96(362), S96(283), S96(64));
            add.Click += (s, e) => AddGame(gameInput.Text);
            p.Controls.Add(add);

            // bottom: two app lists share one editor
            appListPick = new Segmented("Not games", "Ignore") { Bounds = new Rectangle(S96(24), S96(324), S96(220), S96(30)), Font = Font };
            appListPick.Picked += i => { editIgnore = i == 1; LoadGames(); };
            p.Controls.Add(appListPick);
            appListHint = Lbl(p, "", S96(24), S96(360), Theme.Dim);
            notGameList = MakeList(p, new Rectangle(S96(24), S96(384), S96(330), S96(118)));
            notGameList.KeyDown += (s, e) => { if (e.KeyCode == Keys.Delete) RemoveNotGame(); };
            var pickNot = Btn("Add running app…", x, S96(384), S96(150));
            pickNot.Click += (s, e) => RunningAppPicker.ShowFor(pickNot, AppList, AddNotGame);
            p.Controls.Add(pickNot);
            notGameInput = Txt(p, x, S96(428), S96(150));
            notGameInput.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { AddNotGame(notGameInput.Text); e.SuppressKeyPress = true; } };
            var addNot = Btn("Add", x + S96(158), S96(426), S96(64));
            addNot.Click += (s, e) => AddNotGame(notGameInput.Text);
            p.Controls.Add(addNot);
            var removeNot = Btn("Remove", x, S96(470), S96(96));
            removeNot.Click += (s, e) => RemoveNotGame();
            p.Controls.Add(removeNot);
        }

        /// <summary>"eldenring" / "C:\Games\eldenring.exe" / "\"eldenring.exe\"" → "eldenring.exe".</summary>
        public static string CleanExe(string exe)
        {
            exe = (exe ?? "").Trim().Trim('"').Trim();
            if (exe.Length == 0) return "";
            int slash = exe.LastIndexOfAny(new[] { '\\', '/' });
            if (slash >= 0) exe = exe.Substring(slash + 1).Trim();
            if (exe.Length == 0) return "";
            if (!exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) exe += ".exe";
            return exe;
        }

        void AddGame(string exe)
        {
            exe = CleanExe(exe);
            if (exe.Length == 0) return;
            var g = S.GetOrAddGame(exe);
            Changed();
            LoadGames();
            gameList.SelectedItem = g;
            gameInput.Text = "";
        }

        void RemoveGame()
        {
            var g = gameList.SelectedItem as GameRule;
            if (g == null) return;
            int i = gameList.SelectedIndex;
            S.Games.Remove(g);
            Changed();
            LoadGames();
            if (gameList.Items.Count > 0) gameList.SelectedIndex = Math.Min(i, gameList.Items.Count - 1);
        }

        /// <summary>The list the bottom editor works on: Not games, or the Ignore list.</summary>
        List<string> AppList { get { return editIgnore ? S.IgnoreApps : S.NotGames; } }

        void AddNotGame(string exe)
        {
            exe = CleanExe(exe);
            if (exe.Length == 0) return;
            if (editIgnore) { if (!S.IsIgnored(exe)) { S.IgnoreApps.Add(exe); Changed(); } }
            else if (!S.IsNotGame(exe)) app.MarkNotGame(exe); // also ends its session if Fizz thought it was a game
            LoadGames();
            notGameList.SelectedItem = AppList.FirstOrDefault(n => string.Equals(n, exe, StringComparison.OrdinalIgnoreCase));
            notGameInput.Text = "";
        }

        void RemoveNotGame()
        {
            var exe = notGameList.SelectedItem as string;
            if (exe == null) return;
            int i = notGameList.SelectedIndex;
            AppList.RemoveAll(n => string.Equals(n, exe, StringComparison.OrdinalIgnoreCase));
            Changed();
            LoadGames();
            if (notGameList.Items.Count > 0) notGameList.SelectedIndex = Math.Min(i, notGameList.Items.Count - 1);
        }

        void LoadGames()
        {
            loading = true;
            try
            {
                // fill the preset dropdown first: selecting a row reads it
                gamePresetBox.Items.Clear();
                gamePresetBox.Items.Add("(use active preset)");
                foreach (var pr in S.Presets) gamePresetBox.Items.Add(pr.Name);
                var sel = gameList.SelectedItem;
                gameList.Items.Clear();
                foreach (var g in S.Games) gameList.Items.Add(g);
                if (sel != null && gameList.Items.Contains(sel)) gameList.SelectedItem = sel;
                else if (gameList.Items.Count > 0) gameList.SelectedIndex = 0;

                var nsel = notGameList.SelectedItem;
                notGameList.Items.Clear();
                foreach (var n in AppList.OrderBy(n => n, StringComparer.OrdinalIgnoreCase)) notGameList.Items.Add(n);
                appListHint.Text = editIgnore
                    ? "Never show the overlay while these are in front, even over a game behind them."
                    : "Never treat these as games (browsers, launchers and chat apps are here already).";
                if (nsel != null && notGameList.Items.Contains(nsel)) notGameList.SelectedItem = nsel;
            }
            finally { loading = false; }
            LoadGameDetails();
        }

        void LoadGameDetails()
        {
            var g = gameList.SelectedItem as GameRule;
            bool was = loading;
            loading = true;
            try
            {
                gameHide.Enabled = gamePresetBox.Enabled = gameLayoutBox.Enabled = gameSummary.Enabled = removeGameBtn.Enabled = g != null;
                if (g == null || gamePresetBox.Items.Count == 0) return;
                gameHide.Checked = g.Hide;
                gameSummary.Checked = g.Summary;
                int idx = string.IsNullOrEmpty(g.Preset) ? 0 : gamePresetBox.Items.IndexOf(g.Preset);
                gamePresetBox.SelectedIndex = idx < 0 ? 0 : idx;
                string lay = GameLayouts.Normalize(g.Layout);
                gameLayoutBox.SelectedIndex = lay == GameLayouts.Compact ? 1 : lay == GameLayouts.Full ? 2 : 0;
            }
            finally { loading = was; }
        }

        // ================= Sessions =================

        void BuildSessionsPage()
        {
            var p = Page("Sessions");
            trackingCheck = Chk(p, "Track game sessions", S96(24), S96(56), (s, e) =>
            {
                S.SessionTracking = trackingCheck.Checked;
                if (sessions != null) sessions.TrackingEnabled = S.SessionTracking;
                Changed();
            });
            var hint = Lbl(p, "Starts after a game has been in front for a minute. Keeps the last 25.", S96(24) + trackingCheck.Width + S96(12), S96(58), Theme.Dim);
            hint.AutoSize = true;
            int top = S96(92);
            sessions = new SessionsView(app.SessionStore, k)
            {
                Bounds = new Rectangle(S96(12), top, p.Width - S96(24), p.Height - top - S96(8)),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom
            };
            sessions.TrackingEnabled = S.SessionTracking;
            sessions.StatusMessage += ShowNote;
            sessions.ExportRequested += r =>
            {
                try
                {
                    string path = app.ExportDiagnostic(r);
                    ShowNote("Saved " + System.IO.Path.GetFileName(path) + " to your Desktop.");
                }
                catch (Exception ex)
                {
                    Log.Error("ExportDiagnostic", ex);
                    ShowNote("Couldn't save the diagnostic file. " + ex.Message);
                }
            };
            p.Controls.Add(sessions);
        }

        /// <summary>A short note in the status bar (export done, image copied...).</summary>
        void ShowNote(string text)
        {
            if (IsDisposed) return;
            status.ForeColor = Theme.Sub;
            status.Text = text ?? "";
        }

        // ================= Sensors =================

        SensorHealthCard health;
        Timer healthTimer;
        string antiCheat;

        void BuildSensorsPage()
        {
            var p = Page("Sensors");
            int x = S96(24), y = S96(56);
            health = new SensorHealthCard { Scale = k, Font = Font, BackColor = Theme.Bg, Location = new Point(x, y), Width = S96(600) };
            health.PawnIoAction += () => { app.RepairPawnIo(); RefreshHealth(true); };
            health.PresentMonAction += () => { app.RepairPresentMon(); RefreshHealth(true); };
            p.Controls.Add(health);

            y = health.Bottom + S96(18);
            var diag = Btn("Write diagnostics", x, y, S96(140));
            diag.Click += (s, e) => { app.WriteStatus(); app.WriteSensorDump(); Process.Start("explorer.exe", "/select,\"" + System.IO.Path.Combine(Log.Dir, "status.txt") + "\""); };
            p.Controls.Add(diag);
            var folder = Btn("Open data folder", x + S96(150), y, S96(140));
            folder.Click += (s, e) => Process.Start("explorer.exe", "\"" + Log.Dir + "\"");
            p.Controls.Add(folder);
            // the "hidden" sensor picker: a quiet link, not a big button
            var pick = new LinkLabel { Text = "sensor picker…", AutoSize = true, Location = new Point(x + S96(310), y + 6), LinkColor = Theme.Dim, ActiveLinkColor = Theme.AccentText, LinkBehavior = LinkBehavior.HoverUnderline };
            pick.Click += (s, e) =>
            {
                if (picker == null || picker.IsDisposed) picker = new SensorPickerForm(app);
                picker.Show(this);
                picker.Activate();
            };
            p.Controls.Add(pick);

            y += S96(54);
            Lbl(p, "Lowest latency in borderless games", x, y, Theme.Text);
            y += S96(22);
            var tip = Lbl(p, "Windows Settings, then System > Display > Graphics > Advanced graphics settings (or \"Change default graphics settings\"): turn on " +
                             "\"Optimizations for windowed games\" and \"Hardware-accelerated GPU scheduling\". Add competitive games to the Games page as hidden.", x, y, Theme.Sub);
            tip.AutoSize = false; tip.Size = new Size(S96(600), S96(66));

            // health is only checked while this page is on screen (nothing runs in the background)
            p.VisibleChanged += (s, e) =>
            {
                if (p.Visible)
                {
                    RefreshHealth(true);
                    if (healthTimer == null) { healthTimer = new Timer { Interval = 3000 }; healthTimer.Tick += (o, a) => RefreshHealth(false); }
                    healthTimer.Start();
                }
                else if (healthTimer != null) healthTimer.Stop();
            };
            FormClosed += (s, e) => { if (healthTimer != null) healthTimer.Dispose(); };
        }

        int healthTicks;

        void RefreshHealth(bool rescanAntiCheat)
        {
            if (health == null || health.IsDisposed) return;
            if (rescanAntiCheat || ++healthTicks % 4 == 0) antiCheat = SensorHealth.DetectAntiCheatNow(); // a process scan every ~12 s at most
            HealthState pawn, pm;
            string pawnText, pmText;
            app.SensorHealthNow(antiCheat, out pawn, out pawnText, out pm, out pmText);
            health.SetState(pawn, pawnText, pm, pmText);
        }

        // ================= Appearance =================

        /// <summary>How the settings window and tray menu look (the overlay keeps its own look, on the Overlay page).</summary>
        void BuildAppearancePage()
        {
            var p = Page("Appearance");
            int x = S96(24), x2 = S96(150), y = S96(60);
            Lbl(p, "The settings window and tray menu. The overlay has its own colours on the Overlay page.", x, y, Theme.Dim);

            y += S96(40);
            Lbl(p, "Theme", x, y + 7, Theme.Text);
            themePick = new Segmented("Dark", "OLED", "Light") { Bounds = new Rectangle(x2, y, S96(276), S96(34)), Font = Font };
            themePick.Index = (int)Theme.Mode;
            themePick.Picked += i => BeginInvoke(new Action(() => app.ThemeChanged((ThemeMode)i, currentPage, Location)));
            p.Controls.Add(themePick);

            y += S96(56);
            Lbl(p, "Accent", x, y + 8, Theme.Text);
            appAccentRow = new SwatchRow { Location = new Point(x2 - S96(6), y - S96(2)), Height = S96(36), BackColor = Theme.Bg };
            appAccentRow.Width = appAccentRow.PreferredWidth;
            appAccentRow.Value = Theme.Accent;
            appAccentRow.Picked += (s, e) => { var c = appAccentRow.Value; BeginInvoke(new Action(() => app.AppAccentChanged(c, currentPage, Location))); };
            p.Controls.Add(appAccentRow);
            Lbl(p, "The last circle opens a custom colour picker.", x2, y + S96(40), Theme.Dim);

            y += S96(84);
            Lbl(p, "UI zoom", x, y + 7, Theme.Text);
            var zOut = new RoundButton { Sign = '-', ForeColor = Theme.Text, Bounds = new Rectangle(x2, y, S96(34), S96(32)) };
            zoomValue = new Label { Text = Theme.UiZoom + "%", AutoSize = false, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Theme.Text, BackColor = Color.Transparent, Bounds = new Rectangle(x2 + S96(38), y, S96(64), S96(32)) };
            var zIn = new RoundButton { Sign = '+', ForeColor = Theme.Text, Bounds = new Rectangle(x2 + S96(106), y, S96(34), S96(32)) };
            var zReset = Btn("Reset", x2 + S96(150), y + S96(1), 0);
            ((RoundButton)zReset).FitWidth(S96(72));
            zOut.Click += (s, e) => QueueZoom(ZoomKeys.Apply(pendingZoom, -1));
            zIn.Click += (s, e) => QueueZoom(ZoomKeys.Apply(pendingZoom, 1));
            zReset.Click += (s, e) => QueueZoom(Theme.ZoomDefault);
            p.Controls.AddRange(new Control[] { zOut, zoomValue, zIn, zReset });
            Lbl(p, "80% to 150%. Ctrl+= and Ctrl+- work anywhere in this window, Ctrl+0 resets.", x2, y + S96(40), Theme.Dim);

            y += S96(84);
            smoothUi = Chk(p, "Smooth UI (animations in this window)", x, y, (s, e) => app.SmoothUiChanged(smoothUi.Checked));
            Lbl(p, "Turned off automatically when Windows' \"Animation effects\" is off.", x + S96(44), y + S96(28), Theme.Dim);

            // the in-app logo follows the accent (drawn at 4x and scaled down, so it stays crisp at any size)
            y += S96(78);
            var card = new LogoCard(k) { Bounds = new Rectangle(x, y, S96(400), S96(92)), BackColor = Theme.Bg, Font = Font };
            p.Controls.Add(card);
        }

        // ================= Advanced =================

        void BuildAdvancedPage()
        {
            var p = Page("Advanced");
            int x = S96(24), x2 = S96(170), y = S96(60);
            startWin = Chk(p, "Start with Windows (runs as admin via a scheduled task, no UAC prompt)", x, y, (s, e) => app.StartWithWindowsChanged(startWin.Checked));
            y += S96(28);
            summaryCheck = Chk(p, "Session summaries (only for games you turn it on for, on the Games page)", x, y, (s, e) => { S.SessionSummary = summaryCheck.Checked; Changed(); });
            y += S96(28);
            csvCheck = Chk(p, "Log stats to a CSV file per game session", x, y, (s, e) => { S.CsvLog = csvCheck.Checked; Changed(); });
            var openLogs = new LinkLabel { Text = "open logs", AutoSize = true, Location = new Point(csvCheck.Right + S96(8), y + 1), LinkColor = Theme.AccentText, ActiveLinkColor = Theme.Text, LinkBehavior = LinkBehavior.HoverUnderline };
            openLogs.Click += (s, e) => { string d = System.IO.Path.Combine(Log.Dir, "logs"); System.IO.Directory.CreateDirectory(d); Process.Start("explorer.exe", "\"" + d + "\""); };
            p.Controls.Add(openLogs);

            y += S96(44);
            Lbl(p, "Updates", x, y, Theme.Text);
            Lbl(p, "You have Fizz " + Updater.Current.ToString(3) + ".", x2 - S96(40), y, Theme.Dim);
            y += S96(28);
            var check = new RoundButton { Text = "Check for updates", Font = Font, Bounds = new Rectangle(x, y, S96(170), S96(32)) };
            var updateNote = Lbl(p, "", x + S96(182), y + S96(7), Theme.Sub);
            check.Click += (s, e) => app.CheckForUpdates(true, t => { if (!updateNote.IsDisposed) updateNote.Text = t; });
            p.Controls.Add(check);
            y += S96(44);
            autoUpdate = Chk(p, "Check for updates automatically (once a day)", x, y, (s, e) => { app.AutoUpdateCheckChanged(autoUpdate.Checked); Changed(); });

        }

        static readonly string[] HotkeyActions = { "Show / hide", "Switch layout", "Next preset" };
        static readonly string[] HotkeyDescriptions =
        {
            "Hides or shows the overlay right away.",
            "Flips the overlay between one row and stacked.",
            "Moves to your next stats preset."
        };
        internal static readonly string[] HotkeyDefaults = { "Ctrl+Alt+F", "Ctrl+Alt+L", "Ctrl+Alt+P" };

        // ================= Shortcuts =================

        MatteCard shortcutCard;

        void BuildShortcutsPage()
        {
            var p = Page("Shortcuts");
            int x = S96(24), y = S96(56);
            Lbl(p, "Click a shortcut, then press the keys. Esc cancels, Backspace clears.", x, y, Theme.Sub);
            y += S96(32);
            int rowH = S96(76), cw = Math.Max(S96(480), p.ClientSize.Width - 2 * x);
            var card = shortcutCard = Card(p, x, y, cw, 0, "Global shortcuts", "They work anywhere, even while a game is in front.");
            int top = card.ContentTop - S96(4);
            var boxes = new HotkeyBox[3];
            for (int i = 0; i < 3; i++)
            {
                int ry = top + i * rowH, slot = i;
                if (i > 0) card.Dividers.Add(ry);
                Lbl(card, HotkeyActions[i], card.Pad, ry + S96(12), Theme.Text, SemiFont);
                var desc = Lbl(card, HotkeyDescriptions[i], card.Pad, ry + S96(34), Theme.Sub);
                desc.AutoSize = false; desc.AutoEllipsis = true;
                int clearW = S96(30), boxW = S96(190);
                var clear = new RoundButton { Sign = 'x', Flat = true, ForeColor = Theme.Sub, Bounds = new Rectangle(cw - card.Pad - clearW, ry + S96(16), clearW, S96(30)), Anchor = AnchorStyles.Top | AnchorStyles.Right };
                var box = boxes[i] = Hk(card, cw - card.Pad - clearW - S96(8) - boxW, ry + S96(18), slot);
                box.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                clear.Click += (s, e) => { if (box.Value != Keys.None) { box.Value = Keys.None; HotkeyPicked(slot, box); } };
                card.Controls.Add(clear);
                desc.SetBounds(card.Pad, ry + S96(34), Math.Max(S96(60), box.Left - card.Pad - S96(12)), Font.Height + S96(2));
                desc.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
                var warn = hkWarn[i] = Lbl(card, "", card.Pad, ry + S96(54), Theme.Warn);
                warn.AutoSize = false; warn.AutoEllipsis = true;
                warn.SetBounds(card.Pad, ry + S96(54), cw - 2 * card.Pad, Font.Height + S96(2));
                warn.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            }
            hkToggle = boxes[0]; hkLayout = boxes[1]; hkPreset = boxes[2];
            card.Height = top + 3 * rowH + S96(4);

            y = card.Bottom + S96(16);
            var reset = Btn("Reset all shortcuts", x, y, 0);
            ((RoundButton)reset).FitWidth(S96(150));
            reset.Click += (s, e) => ResetShortcuts();
            p.Controls.Add(reset);
            Lbl(p, "Back to " + string.Join(", ", HotkeyDefaults) + ".", reset.Right + S96(12), y + S96(7), Theme.Dim);

            y = reset.Bottom + S96(28);
            var inWin = Card(p, x, y, cw, 0, "In this window", "Zoom the settings window (also on the Appearance page).");
            int iy = inWin.ContentTop - S96(4);
            string[,] local = { { "Zoom in", "Ctrl+=  or  Ctrl+wheel up" }, { "Zoom out", "Ctrl+-  or  Ctrl+wheel down" }, { "Reset zoom", "Ctrl+0" } };
            for (int i = 0; i < 3; i++)
            {
                int ry = iy + i * S96(40);
                if (i > 0) inWin.Dividers.Add(ry);
                Lbl(inWin, local[i, 0], inWin.Pad, ry + S96(11), Theme.Text);
                var keys = Lbl(inWin, local[i, 1], 0, ry + S96(11), Theme.Sub);
                keys.Left = cw - inWin.Pad - keys.PreferredWidth;
                keys.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            }
            inWin.Height = iy + 3 * S96(40) + S96(6);

            p.Relayout = w =>
            {
                int cardW = Math.Max(S96(480), w - 2 * x);
                shortcutCard.Width = cardW;
                inWin.Width = cardW;
            };
        }

        /// <summary>A flat matte card on <paramref name="parent"/> with a title and a one-line subtitle.</summary>
        MatteCard Card(Control parent, int x, int y, int w, int h, string title, string subtitle)
        {
            var c = new MatteCard(k) { Bounds = new Rectangle(x, y, w, Math.Max(1, h)), Title = title, Subtitle = subtitle, Font = Font };
            c.TitleFont = CardTitleFont;
            c.SubFont = Font;
            parent.Controls.Add(c);
            return c;
        }

        // shared fonts, made once per window and freed with it (a zoom or theme rebuild leaks no GDI fonts)
        Font titleFont, cardTitleFont, semiFont;
        Font TitleFont { get { return titleFont ?? (titleFont = Theme.UiTitle(15f)); } }
        Font CardTitleFont { get { return cardTitleFont ?? (cardTitleFont = Theme.UiSemi(10.5f)); } }
        Font SemiFont { get { return semiFont ?? (semiFont = Theme.UiSemi(10f)); } }

        void ResetShortcuts()
        {
            S.HotkeyToggle = HotkeyDefaults[0]; S.HotkeyLayout = HotkeyDefaults[1]; S.HotkeyPreset = HotkeyDefaults[2];
            app.HotkeysChanged();
            Changed();
            loading = true;
            try { hkToggle.Value = HotkeyValue(S.HotkeyToggle); hkLayout.Value = HotkeyValue(S.HotkeyLayout); hkPreset.Value = HotkeyValue(S.HotkeyPreset); }
            finally { loading = false; }
            RefreshHotkeyWarnings();
            ShowNote(app.HotkeyProblem ?? "Shortcuts are back to " + string.Join(", ", HotkeyDefaults) + ".");
        }

        /// <summary>Each row's warning: Windows (or another app) owns that shortcut, or the row has none.</summary>
        void RefreshHotkeyWarnings()
        {
            var boxes = new[] { hkToggle, hkLayout, hkPreset };
            for (int i = 0; i < 3; i++)
            {
                if (hkWarn[i] == null) continue;
                string problem = app.HotkeySlotProblems[i];
                hkWarn[i].ForeColor = problem != null ? Theme.Warn : Theme.Dim;
                hkWarn[i].Text = problem != null ? "Windows or another app already uses this. " + problem
                    : boxes[i] != null && boxes[i].Value == Keys.None ? "No shortcut. Click the box to set one." : "";
            }
        }

        static Keys HotkeyValue(string spec)
        {
            Keys k;
            return HotkeySpec.TryParse(spec, out k) ? k : Keys.None;
        }

        /// <summary>Click-to-record shortcut box for hotkey slot <paramref name="slot"/> (0 toggle, 1 layout, 2 preset).</summary>
        HotkeyBox Hk(Control parent, int x, int y, int slot)
        {
            var h = new HotkeyBox { Bounds = new Rectangle(x, y - S96(2), S96(190), S96(30)), Font = Font };
            h.ValueChanged += (s, e) => { if (!loading) HotkeyPicked(slot, h); };
            parent.Controls.Add(h);
            return h;
        }

        /// <summary>A new shortcut was recorded: refuse duplicates (naming the other action), else save and re-register live.</summary>
        void HotkeyPicked(int slot, HotkeyBox box)
        {
            var boxes = new[] { hkToggle, hkLayout, hkPreset };
            var specs = new[] { S.HotkeyToggle, S.HotkeyLayout, S.HotkeyPreset };
            var values = new List<Keys>();
            foreach (var b in boxes) values.Add(b.Value);
            int other = HotkeySpec.FindConflict(values, slot);
            if (other >= 0)
            {
                RefreshHotkeyWarnings();
                hkWarn[slot].ForeColor = Theme.Warn;
                hkWarn[slot].Text = HotkeySpec.Format(box.Value) + " is already used by \"" + HotkeyActions[other] + "\". Pick another one.";
                loading = true;
                try { box.Value = HotkeyValue(specs[slot]); } finally { loading = false; }
                return;
            }
            string spec = HotkeySpec.Format(box.Value);
            if (slot == 0) S.HotkeyToggle = spec; else if (slot == 1) S.HotkeyLayout = spec; else S.HotkeyPreset = spec;
            app.HotkeysChanged();
            Changed();
            RefreshHotkeyWarnings();
            ShowNote(app.HotkeySlotProblems[slot] != null ? HotkeyActions[slot] + ": " + app.HotkeySlotProblems[slot]
                : box.Value == Keys.None ? HotkeyActions[slot] + " has no shortcut now." : "Saved. " + spec + " works right away.");
        }

        // ================= refresh / status =================

        public void RefreshFromApp()
        {
            if (IsDisposed) return;
            loading = true;
            try
            {
                presetBox.Items.Clear();
                foreach (var pr in S.Presets) presetBox.Items.Add(pr.Name);
                presetBox.SelectedItem = S.Active.Name;
                modeBox.SelectedIndex = S.AlwaysShow ? 1 : 0;
                cornerBox.SelectedIndex = Math.Max(0, Array.IndexOf(new[] { "TopLeft", "TopRight", "BottomLeft", "BottomRight" }, S.Corner));
                marginBox.Value = Clamp(S.Margin, marginBox);
                rateBox.SelectedIndex = S.SampleMs <= 250 ? 0 : S.SampleMs <= 333 ? 1 : S.SampleMs <= 500 ? 2 : 3;
                screenBox.SelectedIndex = S.MainScreenOnly ? 1 : 0;
                windowedBox.SelectedIndex = S.PinInWindow ? 0 : 1;
                hkToggle.Value = HotkeyValue(S.HotkeyToggle); hkLayout.Value = HotkeyValue(S.HotkeyLayout); hkPreset.Value = HotkeyValue(S.HotkeyPreset);
                startWin.Checked = S.StartWithWindows;
                summaryCheck.Checked = S.SessionSummary;
                csvCheck.Checked = S.CsvLog;
                smoothUi.Checked = S.SmoothUi;
                frostedCheck.Checked = S.Frosted;
                graphCheck.Checked = S.FrametimeGraph;
                tempWarnCheck.Checked = S.TempWarnings;
                trackingCheck.Checked = S.SessionTracking;
                autoUpdate.Checked = S.AutoUpdateCheck;
            }
            finally { loading = false; }
            RefreshHotkeyWarnings();
            LoadPresetIntoUi();
            LoadGames();
            RefreshPlacement();
            UpdateStatus();
        }

        void UpdateStatus()
        {
            var miss = app.MissingFeatures();
            if (miss.Count == 0)
            {
                status.ForeColor = Theme.Sub;
                status.Text = "Everything's working. The overlay is previewing while this window is open.";
            }
            else
            {
                status.ForeColor = Theme.Warn;
                status.Text = "Missing: " + string.Join("; ", miss) + ".";
            }
        }
    }

    /// <summary>A small card with the accent-coloured Fizz logo and the version.</summary>
    internal sealed class LogoCard : Control
    {
        readonly float k;
        Bitmap logo;
        Color logoColor;
        Font big, small;
        public LogoCard(float scale)
        {
            k = scale;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }
        int S(float v) { return (int)Math.Round(v * k); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            Surface.Card(g, new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), S(10), Theme.Card);
            int size = Height - S(28);
            if (logo == null || logoColor != Theme.Accent || logo.Width != size)
            {
                if (logo != null) logo.Dispose();
                logo = Surface.Logo(size, Theme.Accent);
                logoColor = Theme.Accent;
            }
            g.DrawImageUnscaled(logo, S(14), S(14));
            if (big == null) { big = Theme.UiTitle(15f); small = Theme.Ui(9.5f); }
            int tx = S(14) + size + S(14);
            TextRenderer.DrawText(g, "Fizz 2.0.0", big, new Point(tx, S(18)), Theme.Text, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, "A minimal in-game overlay. No hooks, nothing injected.", small, new Point(tx, S(52)), Theme.Sub, TextFormatFlags.NoPadding);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (logo != null) logo.Dispose();
                if (big != null) big.Dispose();
                if (small != null) small.Dispose();
                logo = null; big = small = null;
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>Lists every temperature sensor with live values so a wrong default can be overridden.</summary>
    internal sealed class SensorPickerForm : Form
    {
        readonly FizzApp app;
        readonly DarkList list;
        readonly Label current;
        readonly Timer timer = new Timer { Interval = 1000 };
        readonly float k;
        int S96(float v) { return (int)Math.Round(v * k); }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Ui.DarkTitleBar(this); }

        public SensorPickerForm(FizzApp app)
        {
            this.app = app;
            using (var g = CreateGraphics()) k = g.DpiX / 96f;
            Text = "Fizz sensor picker";
            Icon = Theme.LoadIcon(32);
            BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Ui(10f);
            FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(S96(620), S96(470));

            Controls.Add(new Label { Text = "Temperature sensors (live). Pick one if a default reads wrong. Picking a GPU sensor also makes that GPU the source for GPU load, clock, power and VRAM.", AutoSize = false, Bounds = new Rectangle(S96(14), S96(10), S96(590), S96(36)), ForeColor = Theme.Sub });
            list = new DarkList(S96(26)) { Bounds = new Rectangle(S96(14), S96(52), S96(592), S96(300)) };
            list.TextOf = o => { var x = (SensorInfo)o; return x.Hardware + "  ·  " + x.Name; };
            list.SubTextOf = o =>
            {
                var x = (SensorInfo)o;
                string tag = x.Identifier == app.Settings.CpuTempSensor.Identifier ? "CPU pick   " : x.Identifier == app.Settings.GpuTempSensor.Identifier ? "GPU pick   " : "";
                return tag + (float.IsNaN(x.Value) ? "--" : x.Value.ToString("0.0") + " °C");
            };
            Controls.Add(list);

            current = new Label { AutoSize = false, Bounds = new Rectangle(S96(14), S96(360), S96(592), S96(40)), ForeColor = Theme.Text };
            Controls.Add(current);

            AddBtn("Use for CPU temp", S96(14), () => Pick(true));
            AddBtn("Use for GPU temp", S96(150), () => Pick(false));
            AddBtn("CPU: automatic", S96(286), () => { app.Settings.CpuTempSensor = new SensorPick(); app.SettingsChanged(); });
            AddBtn("GPU: automatic", S96(422), () => { app.Settings.GpuTempSensor = new SensorPick(); app.SettingsChanged(); });

            if (IsHandleCreated) Ui.DarkTitleBar(this); // the DPI check above already created the window
            app.CatalogWanted = true;
            timer.Tick += (s, e) => Reload();
            timer.Start();
            FormClosed += (s, e) => { app.CatalogWanted = false; timer.Dispose(); };
            Reload();
        }

        void AddBtn(string text, int x, Action a)
        {
            var b = new RoundButton { Text = text, ForeColor = Theme.Text, BackColor = Theme.ControlBg, Bounds = new Rectangle(x, S96(420), S96(128), S96(30)) };
            b.Click += (s, e) => { try { a(); Reload(); } catch (Exception ex) { Log.Error("Picker", ex); } };
            Controls.Add(b);
        }

        void Pick(bool cpu)
        {
            var x = list.SelectedItem as SensorInfo;
            if (x == null) return;
            var p = new SensorPick { Identifier = x.Identifier, Hardware = x.Hardware, Name = x.Name };
            if (cpu) app.Settings.CpuTempSensor = p; else app.Settings.GpuTempSensor = p;
            app.SettingsChanged();
        }

        void Reload()
        {
            var cat = app.Sensors.LastCatalog;
            string selId = list.SelectedItem is SensorInfo ? ((SensorInfo)list.SelectedItem).Identifier : null;
            list.BeginUpdate();
            list.Items.Clear();
            if (cat != null) foreach (var x in cat) list.Items.Add(x);
            if (selId != null) for (int i = 0; i < list.Items.Count; i++) if (((SensorInfo)list.Items[i]).Identifier == selId) list.SelectedIndex = i;
            list.EndUpdate();
            if (cat == null) current.Text = "Reading sensors…";
            else
                current.Text = "CPU temp: " + (app.Settings.CpuTempSensor.IsAuto ? "automatic (" + app.Sensors.CpuTempSource + ")" : app.Settings.CpuTempSensor.Hardware + " · " + app.Settings.CpuTempSensor.Name) +
                               "\nGPU temp: " + (app.Settings.GpuTempSensor.IsAuto ? "automatic (" + app.Sensors.GpuTempSource + ")" : app.Settings.GpuTempSensor.Hardware + " · " + app.Settings.GpuTempSensor.Name);
        }
    }
}
