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
        /// <summary>Draw the sub text as a small rounded tag (the Stats page's readout labels).</summary>
        public bool SubAsTag;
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
            BackColor = Theme.Field;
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
            TextRenderer.DrawText(g, text, Font, new Rectangle(tr.X, tr.Y, tr.Width - subW - (subW > 0 ? (SubAsTag ? 20 : 8) : 0), tr.Height), Theme.Text, row | TextFormatFlags.Left);
            if (subW > 0 && SubAsTag)
            {
                // a small matte tag (the readout label the overlay shows, e.g. "GPU")
                int th = Math.Min(tr.Height - 10, Font.Height + 6);
                var tag = new RectangleF(tr.Right - subW - 8.5f, tr.Y + (tr.Height - th) / 2f + 0.5f, subW + 8, th);
                Ui.Fill(g, tag, sel ? Theme.ControlBg : Theme.ControlHover, th / 2f);
                TextRenderer.DrawText(g, sub, Font, Rectangle.Round(tag), Theme.Sub, row | TextFormatFlags.HorizontalCenter);
            }
            else if (subW > 0)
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
            BackColor = Theme.Field; Fill = Theme.Field; Edge = Theme.HostEdge; Sunken = true;
            list.BackColor = Theme.Field;
            list.Rail = new ScrollRail(list) { BackColor = Theme.Field };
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

    internal sealed class SettingsForm : GlassForm
    {
        readonly FizzApp app;
        FizzSettings S { get { return app.Settings; } }
        float dpi, k; // dpi: the monitor's scale; k: dpi x UI zoom (every size in this window)
        Panel body, footer;
        NavRail rail;
        readonly Dictionary<string, ScrollPage> pages = new Dictionary<string, ScrollPage>();
        /// <summary>Side menu pages, top to bottom.</summary>
        public static readonly string[] PageNames = { "Stats", "Overlay", "Games", "Sensors", "Sessions", "Shortcuts", "Appearance", "Advanced" };
        WheelRouter wheel;
        Timer zoomTimer;
        int pendingZoom = Theme.UiZoom;
        Label zoomValue;
        Label status;
        Button closeBtn;
        Panel topLine;
        Icon windowIcon;
        bool loading;
        SensorPickerForm picker;

        // stats page
        DarkCombo presetBox;
        DarkList statList;
        Label thrHint;
        CheckBox showLabel, showUnit, colorsOn;
        DarkNum amber, red;
        Panel thrPanel;
        // look page
        DarkCombo layoutBox;
        Slider fontBar, opacityBar;
        Label fontVal, opacityVal;
        CheckBox bgCheck, frostedCheck, graphCheck, tempWarnCheck, captureCheck;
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
        HotkeyBox hkToggle, hkLayout, hkPreset, hkBench;
        readonly Label[] hkWarn = new Label[4];
        CheckBox startWin, summaryCheck, csvCheck, gameSummary;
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
            Point? savedAt = S.WindowW > 0 && S.WindowH > 0 ? new Point(S.WindowX, S.WindowY) : (Point?)null;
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
            if (IsHandleCreated) Ui.DarkTitleBar(this); // the DPI check above may have created the window already

            BuildContent();

            var tick = new Timer { Interval = 1000 };
            tick.Tick += (s, e) => UpdateStatus();
            tick.Start();
            FormClosed += (s, e) => { tick.Dispose(); if (picker != null && !picker.IsDisposed) picker.Close(); };

            // UI zoom: Ctrl+= / Ctrl+- / Ctrl+0 (ProcessCmdKey) and Ctrl+wheel; applied in place once the keys settle
            zoomTimer = new Timer { Interval = 260 };
            zoomTimer.Tick += (s, e) => { zoomTimer.Stop(); if (pendingZoom != Theme.UiZoom) { string page = currentPage; BeginInvoke(new Action(() => app.UiZoomChanged(pendingZoom, page))); } };
            FormClosed += (s, e) => zoomTimer.Dispose();
            wheel = new WheelRouter(this, d => QueueZoom(ZoomKeys.Apply(pendingZoom, d)));
            Activated += (s, e) => { Application.RemoveMessageFilter(wheel); Application.AddMessageFilter(wheel); };
            Deactivate += (s, e) => Application.RemoveMessageFilter(wheel);
            FormClosed += (s, e) => Application.RemoveMessageFilter(wheel);
            FormClosing += (s, e) => SavePlacement();
            Resize += (s, e) => { if (rail != null) LayoutShell(rail.CurrentWidth); };
            FormClosed += (s, e) => { if (healthTimer != null) healthTimer.Dispose(); };

            RefreshFromApp();
            ShowPage(pages.ContainsKey(startPage ?? "") ? startPage : "Stats", false);
            TextInputs.AttachAll(this); // Ctrl+Backspace / Ctrl+Delete / Ctrl+A / multi-step undo in every text box
        }

        /// <summary>The side menu, every page and the footer, built at the current scale <see cref="k"/>.</summary>
        void BuildContent()
        {
            body = new SPanel(); footer = new SPanel(); status = new Label { BackColor = Color.Transparent };
            rail = new NavRail(k, S.SidebarCollapsed) { Version = Updater.Current.ToString(3), Font = Font };
            body.BackColor = Theme.Bg;
            footer.BackColor = Theme.Bg; // on the page's gradient: one faint hairline on top, muted status left, Close right
            footer.Paint += (s, e) => { using (var pen = new Pen(Theme.Hairline)) e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0); };
            Controls.AddRange(new Control[] { rail, body, footer });
            LayoutShell(rail.CurrentWidth);

            BuildStatsPage(); BuildLookPage(); BuildGamesPage(); BuildSensorsPage(); BuildSessionsPage(); BuildAppearancePage(); BuildAdvancedPage();
            BuildShortcutsPage();
            var glyphs = new[] { Theme.GStats, Theme.GOverlay, Theme.GGames, Theme.GSensors, Theme.GSessions, Theme.GKeyboard, Theme.GLook, Theme.GAdvanced };
            for (int i = 0; i < PageNames.Length; i++) rail.Add(PageNames[i], glyphs[i]);
            rail.Picked += n => ShowPage(n, true);
            rail.CollapsedChanged += c => { S.SidebarCollapsed = c; Changed(); };
            var myRail = rail;
            rail.WidthChanged += w => { if (myRail == rail) LayoutShell(w); }; // an old rail (before a rebuild) never lays the window out

            status.ForeColor = Theme.Sub;
            status.TextAlign = ContentAlignment.MiddleLeft;
            status.UseMnemonic = false;
            footer.Controls.Add(status);
            closeBtn = FitBtn(footer, "Close", 0, S96(11), S96(88));
            closeBtn.Click += (s, e) => Close();
            LayoutShell(rail.CurrentWidth);
            Glassify(this);
        }

        /// <summary>
        /// Plain labels and link labels take their parent's colour, which is a solid stand-in for the page or a card: make
        /// them see-through so the gradient and the glass show behind their text (their parent paints it).
        /// </summary>
        internal static void Glassify(Control root)
        {
            foreach (Control c in root.Controls)
            {
                if ((c.GetType() == typeof(Label) || c.GetType() == typeof(LinkLabel)) && Theme.IsSurface(c.BackColor)) c.BackColor = Color.Transparent;
                if (c.HasChildren) Glassify(c);
            }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

        /// <summary>
        /// New zoom, theme, accent or monitor DPI: rebuild the contents inside this same window (it never closes, so no
        /// taskbar blink and no fade). Drawing is paused while the old controls go and the new ones are made.
        /// </summary>
        public void Rebuild(string page)
        {
            if (IsDisposed) return;
            page = page ?? currentPage;
            bool redrawOff = IsHandleCreated;
            if (redrawOff) SendMessage(Handle, 0x000B, IntPtr.Zero, IntPtr.Zero); // WM_SETREDRAW off
            var oldFonts = new[] { titleFont, cardTitleFont, semiFont, Font };
            try
            {
                SuspendLayout();
                if (healthTimer != null) { healthTimer.Dispose(); healthTimer = null; }
                if (zoomTimer != null) zoomTimer.Stop();
                var old = new Control[Controls.Count];
                Controls.CopyTo(old, 0);
                Controls.Clear();
                foreach (var c in old) c.Dispose();
                pages.Clear();
                pageTitles.Clear();
                for (int i = 0; i < hkWarn.Length; i++) hkWarn[i] = null;
                titleFont = cardTitleFont = semiFont = null;
                topLine = null; zoomValue = null;

                k = Theme.EffectiveScale(dpi, Theme.UiZoom);
                pendingZoom = Theme.UiZoom;
                // WinForms ignores a new Font that Equals the current one (same family, size and style, so a theme or
                // accent change): the window keeps the old object. Never free the font the window still uses.
                var fresh = Theme.Ui(10f);
                Font = fresh;
                if (!ReferenceEquals(Font, fresh)) fresh.Dispose();
                oldFonts = FontsToFree(oldFonts, Font);
                BackColor = Theme.Bg;
                ForeColor = Theme.Text;
                var oldIcon = windowIcon;
                windowIcon = Surface.LogoIcon(32, Theme.Accent);
                Icon = windowIcon;
                if (oldIcon != null) oldIcon.Dispose();
                if (IsHandleCreated) Ui.DarkTitleBar(this);

                BuildContent();
                RefreshFromApp();
                currentPage = "";
                ShowPage(pages.ContainsKey(page) ? page : "Stats", false);
                TextInputs.AttachAll(this);
                ResumeLayout(true);
            }
            catch (Exception ex) { Log.Error("Settings.Rebuild", ex); ResumeLayout(true); }
            finally
            {
                if (redrawOff && !IsDisposed)
                {
                    SendMessage(Handle, 0x000B, (IntPtr)1, IntPtr.Zero); // WM_SETREDRAW on
                    Refresh();
                }
                BeginInvokeDispose(oldFonts);
            }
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
                if (!IsHandleCreated || IsDisposed || placementReset) return;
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
            if (closeBtn != null) closeBtn.Left = footer.Width - closeBtn.Width - PagePad;
            status.SetBounds(PagePad, S96(8), Math.Max(10, footer.Width - PagePad - S96(24) - (closeBtn != null ? closeBtn.Width : S96(88)) - S96(16)), S96(36));
            status.AutoEllipsis = true;
            ResumeLayout(false);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            if (windowIcon != null) { Icon = null; windowIcon.Dispose(); windowIcon = null; }
            Theme.ClearCanvases(); // the page pictures go with the window: nothing held while Fizz sits in the tray
            // after the controls are gone: the fonts they borrowed
            BeginInvokeDispose(new[] { titleFont, cardTitleFont, semiFont, Font });
        }

        /// <summary>The old fonts that are safe to free: never null, never one still in use (<paramref name="keep"/>).</summary>
        internal static Font[] FontsToFree(Font[] old, params Font[] keep)
        {
            // by reference only: Font.Equals is true for any two fonts with the same face and size
            var list = new List<Font>();
            if (old == null) return list.ToArray();
            foreach (var f in old)
                if (f != null && !list.Any(x => ReferenceEquals(x, f)) && (keep == null || !keep.Any(x => ReferenceEquals(x, f)))) list.Add(f);
            return list.ToArray();
        }

        internal static void BeginInvokeDispose(Font[] fonts)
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
                    float newDpi = (m.WParam.ToInt64() & 0xFFFF) / 96f;
                    bool rescale = Visible && Math.Abs(newDpi - dpi) > 0.01f;
                    if (rescale)
                    {
                        // the old controls must not be stretched to the new size and drawn (the choppy, stretched frame
                        // when crossing to a monitor with another scale): pause drawing and layout until the rebuild
                        SendMessage(Handle, 0x000B, IntPtr.Zero, IntPtr.Zero); // WM_SETREDRAW off (Rebuild turns it back on)
                        SuspendLayout();
                    }
                    Native.SetWindowPos(Handle, IntPtr.Zero, r.Left, r.Top, r.Width, r.Height, Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
                    if (rescale)
                    {
                        dpi = newDpi;
                        var work = Screen.FromHandle(Handle).WorkingArea;
                        MinimumSize = new Size(Math.Min((int)Math.Round(WindowPlacement.MinW * dpi), work.Width), Math.Min((int)Math.Round(WindowPlacement.MinH * dpi), work.Height));
                        string page = currentPage;
                        BeginInvoke(new Action(() => { ResumeLayout(false); Rebuild(page); }));
                    }
                }
                catch (Exception ex) { Log.Error("Settings.DpiChanged", ex); }
                return;
            }
            base.WndProc(ref m);
        }

        /// <summary>
        /// Keeps a row of colour circles inside its card at every zoom and window width: the gaps shrink first, then the
        /// circles (never below 20 px at 100%), staying centred on the row. Refits when the card is resized.
        /// </summary>
        void FitSwatches(SwatchRow row, MatteCard card, int size, int gap)
        {
            int mid = row.Top + row.Height / 2;
            Action fit = () =>
            {
                int avail = card.Width - card.Pad - row.Left;
                int h = size, gp = gap, n = Math.Max(1, row.Count);
                if (n * h + (n - 1) * gp > avail) gp = Math.Max(S96(4), (avail - n * h) / Math.Max(1, n - 1));
                if (n * h + (n - 1) * gp > avail) h = Math.Max(S96(20), (avail - (n - 1) * gp) / n);
                row.Gap = gp;
                row.Height = h;
                row.Top = mid - h / 2;
                row.Width = row.PreferredWidth;
                row.Invalidate();
            };
            fit();
            card.Resize += (s, e) => fit();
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
            var host = new RoundHost { Bounds = new Rectangle(x, y - S96(2), w, S96(30)), BackColor = Theme.Field, Fill = Theme.Field, Edge = Theme.HostEdge, Sunken = true };
            var t = new TextBox { BackColor = Theme.Field, ForeColor = Theme.Text, BorderStyle = BorderStyle.None, Font = Font };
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
            pageTitles[p] = Lbl(p, name, S96(24), S96(14), Theme.Text, TitleFont);
            return p;
        }

        /// <summary>Switch to a page from outside (a tray balloon, for example).</summary>
        public void GoTo(string page) { if (pages.ContainsKey(page ?? "")) ShowPage(page, Visible); }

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

        // ---------- card layout: 24px page padding, 16px gaps and card padding, 44px rows ----------

        const int MinCardDip = 520;
        /// <summary>The cards sit in one centred column at most this wide (a wide window doesn't stretch them).</summary>
        const int MaxColumnDip = 860;
        readonly Dictionary<ScrollPage, Label> pageTitles = new Dictionary<ScrollPage, Label>();

        /// <summary>The column's width and left edge (unscrolled) for a page <paramref name="w"/> wide.</summary>
        void Column(int w, out int avail, out int left)
        {
            int room = w - 2 * PagePad;
            avail = Math.Max(S96(MinCardDip), Math.Min(S96(MaxColumnDip), room));
            left = PagePad + Math.Max(0, (room - avail) / 2);
        }
        int PagePad { get { return S96(24); } }
        int Gap { get { return S96(16); } }
        int RowH { get { return S96(44); } }
        int PageTop { get { return S96(60); } }

        /// <summary>Card width at build time (never below the minimum: a narrower window scrolls sideways instead).</summary>
        int CardW(ScrollPage p) { int a, l; Column(p.ClientSize.Width, out a, out l); return a; }

        /// <summary>Width that wrapped text gets inside a card: fits the narrowest card, so it never clips.</summary>
        int MinTextW(MatteCard c) { return S96(MinCardDip) - 2 * c.Pad; }

        /// <summary>Top of a 30px control centred in the row that starts at <paramref name="rowY"/>.</summary>
        int CtlTop(int rowY) { return rowY + (RowH - S96(30)) / 2; }

        /// <summary>The y to give Combo / Num / Txt / Chk (they sit 2px above the y they get).</summary>
        int CtlY(int rowY) { return CtlTop(rowY) + S96(2); }

        Label RowLabel(Control parent, string text, int x, int rowY)
        {
            return Lbl(parent, text, x, rowY + (RowH - Font.Height) / 2, Theme.Text);
        }

        /// <summary>Where controls start in a card whose rows carry these labels (the widest one fits, with room to spare).</summary>
        int LabelColumn(MatteCard c, params string[] labels)
        {
            int w = 0;
            foreach (var t in labels) w = Math.Max(w, TextRenderer.MeasureText(t, Font).Width);
            return c.Pad + Math.Max(S96(96), w + S96(24));
        }

        /// <summary>A wrapped label exactly as tall as its text needs at width <paramref name="w"/>.</summary>
        Label Wrap(Control parent, string text, int x, int y, int w, Color color)
        {
            var l = Lbl(parent, text, x, y, color);
            l.AutoSize = false;
            l.Size = new Size(w, WrapHeight(text, w));
            return l;
        }

        int WrapHeight(string text, int w)
        {
            return TextRenderer.MeasureText(text ?? "", Font, new Size(Math.Max(10, w), 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + S96(2);
        }

        /// <summary>A button as wide as its text needs (at least <paramref name="minW"/>).</summary>
        RoundButton FitBtn(Control parent, string text, int x, int y, int minW)
        {
            var b = (RoundButton)Btn(text, x, y, minW);
            b.Width = b.FitWidth(minW);
            parent.Controls.Add(b);
            return b;
        }

        /// <summary>A switch with a short description under it; <paramref name="bottom"/> is where the next row starts.</summary>
        CheckBox ToggleRow(MatteCard c, int y, string text, string desc, EventHandler onChange, out int bottom)
        {
            var t = Chk(c, text, c.Pad, y + S96(12), onChange);
            if (string.IsNullOrEmpty(desc)) { bottom = y + RowH; return t; }
            var d = Wrap(c, desc, c.Pad, y + S96(40), MinTextW(c), Theme.Sub);
            bottom = d.Bottom + S96(6);
            return t;
        }

        /// <summary>The card ends <paramref name="bottom"/> plus its bottom padding.</summary>
        void Finish(MatteCard c, int bottom)
        {
            c.Height = c.NaturalHeight = bottom + S96(10);
        }

        /// <summary>Grey hint text inside a text box (Windows cue banner), shown while it is empty.</summary>
        static void Cue(TextBox t, string text)
        {
            Action set = () => { try { Native.SendMessage(t.Handle, 0x1501, (IntPtr)1, text); } catch { } }; // EM_SETCUEBANNER
            if (t.IsHandleCreated) set(); else t.HandleCreated += (s, e) => set();
        }

        /// <summary>
        /// Lays a page's cards out now and on every resize: each group full width and stacked, or side by side once every
        /// card in it gets the full minimum width. Side-by-side cards share the tallest height.
        /// </summary>
        Action<int> Flow(ScrollPage p, int top, params Control[][] rows)
        {
            Action<int> lay = w =>
            {
                int avail, left;
                Column(w, out avail, out left);
                int x = left + p.AutoScrollPosition.X, y = top + p.AutoScrollPosition.Y;
                Label title;
                if (pageTitles.TryGetValue(p, out title)) title.Left = x;
                foreach (var row in rows)
                {
                    int n = row.Length;
                    if (n == 0) continue;
                    bool side = n > 1 && avail >= n * S96(MinCardDip) + (n - 1) * Gap;
                    if (side)
                    {
                        int cw = (avail - (n - 1) * Gap) / n, h = 0;
                        foreach (var c in row) h = Math.Max(h, NaturalHeight(c));
                        int used = 0;
                        for (int i = 0; i < n; i++)
                        {
                            int wi = i == n - 1 ? avail - i * (cw + Gap) : cw;
                            row[i].SetBounds(x + i * (cw + Gap), y, wi, row[i] is MatteCard ? h : row[i].Height);
                            used = Math.Max(used, row[i].Height);
                        }
                        y += used + Gap;
                    }
                    else
                        foreach (var c in row)
                        {
                            c.SetBounds(x, y, avail, NaturalHeight(c));
                            y += c.Height + Gap;
                        }
                }
            };
            p.Relayout = lay;
            lay(p.ClientSize.Width);
            return lay;
        }

        static int NaturalHeight(Control c) { var m = c as MatteCard; return m != null && m.NaturalHeight > 0 ? m.NaturalHeight : c.Height; }

        // ================= Stats =================

        MatteCard statCard, styleCard;

        void BuildStatsPage()
        {
            var p = Page("Stats");
            int cw = CardW(p);

            // 1. preset bar
            string cycles = HotkeySpec.IsUnassigned(S.HotkeyPreset) ? "" : " " + S.HotkeyPreset + " cycles them.";
            var bar = Card(p, PagePad, 0, cw, 1, "Preset", "Each preset keeps its own stats and look." + cycles);
            int y = bar.ContentTop - S96(6);
            presetBox = Combo(bar, bar.Pad, CtlY(y), S96(200), (s, e) =>
            {
                S.ActivePreset = presetBox.SelectedItem as string ?? S.ActivePreset;
                Changed();
                LoadPresetIntoUi();
            });
            int bx = presetBox.Right + S96(12);
            var nw = FitBtn(bar, "New", bx, CtlTop(y), S96(64)); nw.Click += (s, e) => NewPreset();
            var rn = FitBtn(bar, "Rename", nw.Right + S96(8), CtlTop(y), S96(64)); rn.Click += (s, e) => RenamePreset();
            var dl = FitBtn(bar, "Delete", rn.Right + S96(8), CtlTop(y), S96(64)); dl.Click += (s, e) => DeletePreset();
            Finish(bar, y + RowH);

            // 2. metric rows: switch + name + readout tag, reorder with drag or the arrows
            var metrics = Card(p, PagePad, 0, cw, 1, "Metrics", "Switch on what to show. Drag a row or use the arrows to reorder.");
            y = metrics.ContentTop - S96(4);
            int listH = S96(34) * 8 + S96(8);
            statList = MakeList(metrics, new Rectangle(metrics.Pad, y, cw - 2 * metrics.Pad, listH));
            statList.Parent.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            statList.Checkable = true; statList.Reorderable = true; statList.SubAsTag = true;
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
            y += listH + S96(4);
            var up = (RoundButton)Btn("", metrics.Pad, CtlTop(y), S96(40)); up.Glyph = Theme.GUp; metrics.Controls.Add(up);
            up.Click += (s, e) => statList.MoveItem(statList.SelectedIndex, statList.SelectedIndex - 1);
            var dn = (RoundButton)Btn("", up.Right + S96(8), CtlTop(y), S96(40)); dn.Glyph = Theme.GDown; metrics.Controls.Add(dn);
            dn.Click += (s, e) => statList.MoveItem(statList.SelectedIndex, statList.SelectedIndex + 1);
            var reset = FitBtn(metrics, "Reset order", dn.Right + S96(8), CtlTop(y), S96(100));
            reset.Click += (s, e) =>
            {
                MetricOrder.ResetOrder(EditingPreset.Items);
                LoadPresetIntoUi();
                Changed();
            };
            Finish(metrics, y + RowH);

            // 3. the selected metric: label, unit, colours
            statCard = Card(p, PagePad, 0, cw, 1, "Selected metric", "How it reads on the overlay. Colors apply to every preset.");
            y = statCard.ContentTop - S96(10);
            showLabel = Chk(statCard, "Show label (e.g. \"GPU\")", statCard.Pad, y + S96(12), (s, e) => { var it = SelectedItem(); if (it != null) { it.Label = showLabel.Checked; Changed(); } });
            y += S96(38);
            showUnit = Chk(statCard, "Show unit (64°C vs 64°)", statCard.Pad, y + S96(12), (s, e) => { var it = SelectedItem(); if (it != null) { it.Unit = showUnit.Checked; Changed(); } });
            y += RowH;
            statCard.Dividers.Add(y + S96(2));
            y += S96(10);
            thrPanel = new SPanel { Bounds = new Rectangle(statCard.Pad, y, cw - 2 * statCard.Pad, S96(150)), BackColor = Theme.Card, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            statCard.Controls.Add(thrPanel);
            colorsOn = Chk(thrPanel, "Color by value", 0, S96(8), (s, e) => SaveThreshold());
            int ny = S96(44), nl = ny + (S96(30) - Font.Height) / 2;
            var amberL = Lbl(thrPanel, "Amber", 0, nl, Theme.Warn);
            amber = Num(thrPanel, amberL.Left + Math.Max(S96(56), amberL.PreferredWidth + S96(10)), ny + S96(2), -1000, 100000, 1, 1, (s, e) => SaveThreshold());
            var redL = Lbl(thrPanel, "Red", amber.Right + S96(24), nl, Theme.Red);
            red = Num(thrPanel, redL.Left + Math.Max(S96(40), redL.PreferredWidth + S96(10)), ny + S96(2), -1000, 100000, 1, 1, (s, e) => SaveThreshold());
            thrHint = Lbl(thrPanel, "", 0, S96(84), Theme.Sub);
            thrHint.AutoSize = false;
            thrHint.SetBounds(0, S96(84), thrPanel.Width, Font.Height * 3 + S96(6));
            thrHint.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            thrPanel.Height = thrHint.Bottom + S96(2);
            Finish(statCard, thrPanel.Bottom);

            Flow(p, PageTop, new Control[] { bar }, new Control[] { metrics, statCard });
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
                styleCard.Subtitle = "Look of preset \"" + pr.Name + "\". Each preset keeps its own.";
                styleCard.Invalidate();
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
                if (it == null) { statCard.Title = "Selected metric"; statCard.Invalidate(); thrPanel.Visible = false; return; }
                var id = ItemStat(it);
                var d = Stats.Get(id);
                statCard.Title = d.Name;
                statCard.Invalidate();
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
                    thrHint.Top = numeric ? S96(84) : S96(44);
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

        const int DialogDip = 380;

        Form DialogForm(string title)
        {
            var f = new GlassForm
            {
                Text = title, BackColor = Theme.Bg, ForeColor = Theme.Text, FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false,
                ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(S96(DialogDip), S96(140)), Font = Font, AutoScaleMode = AutoScaleMode.None
            };
            f.HandleCreated += (s, e) => Ui.DarkTitleBar(f);
            return f;
        }

        /// <summary>Right-aligned button row (main action is accent-filled); sizes the dialog to end under it.</summary>
        void DialogButtons(Form f, int y, string yes, string no)
        {
            int pad = S96(20), right = S96(DialogDip) - pad;
            RoundButton cancel = null;
            if (no != null)
            {
                cancel = FitBtn(f, no, 0, y, S96(84));
                cancel.Left = right - cancel.Width;
                cancel.DialogResult = DialogResult.Cancel;
                right = cancel.Left - S96(8);
            }
            var ok = FitBtn(f, yes, 0, y, S96(84));
            ok.Primary = true;
            ok.Left = right - ok.Width;
            ok.DialogResult = DialogResult.OK;
            f.AcceptButton = ok;
            f.CancelButton = (IButtonControl)cancel ?? ok;
            f.ClientSize = new Size(S96(DialogDip), y + S96(30) + pad);
        }

        string Prompt(string title, string text, string value)
        {
            using (var f = DialogForm(title))
            {
                int pad = S96(20), w = S96(DialogDip) - 2 * pad;
                var l = Wrap(f, text, pad, S96(18), w, Theme.Text);
                var t = Txt(f, pad, l.Bottom + S96(12), w); t.Text = value;
                TextInputs.Attach(t);
                DialogButtons(f, t.Parent.Bottom + S96(20), "OK", "Cancel");
                return f.ShowDialog(this) == DialogResult.OK ? t.Text : null;
            }
        }

        /// <summary>Dark yes/no question (replaces the white Windows message box).</summary>
        bool Confirm(string text, string yes)
        {
            using (var f = DialogForm("Fizz"))
            {
                int pad = S96(20);
                var l = Wrap(f, text, pad, S96(20), S96(DialogDip) - 2 * pad, Theme.Text);
                DialogButtons(f, l.Bottom + S96(20), yes, "Cancel");
                return f.ShowDialog(this) == DialogResult.OK;
            }
        }

        void Notice(string text)
        {
            using (var f = DialogForm("Fizz"))
            {
                int pad = S96(20);
                var l = Wrap(f, text, pad, S96(20), S96(DialogDip) - 2 * pad, Theme.Text);
                DialogButtons(f, l.Bottom + S96(20), "OK", null);
                f.ShowDialog(this);
            }
        }

        // ================= Look =================

        void BuildLookPage()
        {
            var p = Page("Overlay");
            int cw = CardW(p);

            // 1. live preview & placement
            var place = Card(p, PagePad, 0, cw, 1, "Live preview & placement", "Your active look, where it sits on the screen.");
            int y = place.ContentTop - S96(4);
            preview = new OverlayPreviewCard(scale => app.RenderPreview(EditingPreset, scale), k)
            {
                Bounds = new Rectangle(place.Pad, y, cw - 2 * place.Pad, S96(196)), BackColor = Theme.Card,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            place.Controls.Add(preview);
            y = preview.Bottom + S96(8);
            var move = new RoundButton { Text = "Move overlay", Primary = true, Font = Font, Bounds = new Rectangle(place.Pad, CtlTop(y), S96(130), S96(30)) };
            move.Width = move.FitWidth(S96(130));
            move.Click += (s, e) => app.StartMoveOverlay();
            place.Controls.Add(move);
            int hintH = Font.Height * 2 + S96(4);
            offsetHint = Lbl(place, "", move.Right + S96(14), CtlTop(y) + (S96(30) - hintH) / 2, Theme.Sub);
            offsetHint.AutoSize = false;
            offsetHint.TextAlign = ContentAlignment.MiddleLeft; // one line sits level with the button, two lines center on it
            offsetHint.Size = new Size(cw - place.Pad - offsetHint.Left, hintH);
            offsetHint.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            y += RowH;
            resetOffset = new LinkLabel { Text = "Snap back to the corner", AutoSize = true, Location = new Point(place.Pad, y), LinkColor = Theme.AccentText, ActiveLinkColor = Theme.Text, LinkBehavior = LinkBehavior.HoverUnderline, BackColor = Color.Transparent };
            resetOffset.Click += (s, e) => { S.OffsetX = S.OffsetY = 0; Changed(); RefreshPlacement(); };
            place.Controls.Add(resetOffset);
            Finish(place, y + Font.Height + S96(4));

            // 2. style & backdrop (per preset)
            styleCard = Card(p, PagePad, 0, cw, 1, "Style & backdrop", "Look of the preset you're editing.");
            int lx = LabelColumn(styleCard, "Layout", "Font size", "Opacity", "Accent");
            y = styleCard.ContentTop - S96(6);
            RowLabel(styleCard, "Layout", styleCard.Pad, y);
            layoutBox = Combo(styleCard, lx, CtlY(y), S96(170), (s, e) => { EditingPreset.Layout = layoutBox.SelectedIndex == 1 ? "Vertical" : "Horizontal"; Changed(); });
            layoutBox.Items.AddRange(new object[] { "Horizontal", "Vertical" });
            string switches = HotkeySpec.IsUnassigned(S.HotkeyLayout) ? "" : " " + S.HotkeyLayout + " switches.";
            Lbl(styleCard, "One row, or stacked." + switches, lx, y + RowH - S96(4), Theme.Dim);
            y += RowH + Font.Height + S96(4);
            int sw = S96(220);
            RowLabel(styleCard, "Font size", styleCard.Pad, y);
            fontBar = new Slider { Minimum = 14, Maximum = 44, Bounds = new Rectangle(lx, CtlTop(y), sw, S96(30)), BackColor = Theme.Card };
            fontBar.ValueChanged += (s, e) => { fontVal.Text = (fontBar.Value / 2f).ToString("0.#") + " pt"; if (!loading) { EditingPreset.FontSize = fontBar.Value / 2f; Changed(); } };
            styleCard.Controls.Add(fontBar);
            fontVal = Lbl(styleCard, "", lx + sw + S96(12), y + (RowH - Font.Height) / 2, Theme.Text);
            y += RowH;
            RowLabel(styleCard, "Opacity", styleCard.Pad, y);
            opacityBar = new Slider { Minimum = 20, Maximum = 100, Bounds = new Rectangle(lx, CtlTop(y), sw, S96(30)), BackColor = Theme.Card };
            opacityBar.ValueChanged += (s, e) => { opacityVal.Text = opacityBar.Value + "%"; if (!loading) { EditingPreset.Opacity = opacityBar.Value; Changed(); } };
            styleCard.Controls.Add(opacityBar);
            opacityVal = Lbl(styleCard, "", lx + sw + S96(12), y + (RowH - Font.Height) / 2, Theme.Text);
            y += RowH;
            bgCheck = Chk(styleCard, "Dark background behind the stats", lx, y + S96(12), (s, e) => { EditingPreset.Background = bgCheck.Checked; Changed(); });
            y += S96(38);
            frostedCheck = Chk(styleCard, "Frosted pill backdrop", lx, y + S96(12), (s, e) => { S.Frosted = frostedCheck.Checked; Changed(); });
            y += RowH;
            RowLabel(styleCard, "Accent", styleCard.Pad, y);
            accentRow = new SwatchRow { Gap = S96(8), Location = new Point(lx - S96(2), y + (RowH - S96(28)) / 2), Height = S96(28), BackColor = Theme.Card };
            FitSwatches(accentRow, styleCard, S96(28), S96(8));
            accentRow.Picked += (s, e) => { EditingPreset.Accent = Theme.Hex(accentRow.Value); Changed(); };
            styleCard.Controls.Add(accentRow);
            Finish(styleCard, y + RowH);

            // 3. display & extras (every preset)
            var disp = Card(p, PagePad, 0, cw, 1, "Display & extras", "These apply to every preset.");
            lx = LabelColumn(disp, "Show overlay", "Position", "Update rate", "Screen", "Windowed games");
            int wide = Math.Min(S96(280), cw - disp.Pad - lx);
            y = disp.ContentTop - S96(6);
            RowLabel(disp, "Show overlay", disp.Pad, y);
            modeBox = Combo(disp, lx, CtlY(y), wide, (s, e) => { S.Mode = modeBox.SelectedIndex == 1 ? "Always" : "Auto"; Changed(); });
            modeBox.Items.AddRange(new object[] { "Only when a game is in front", "Always" });
            y += RowH;
            RowLabel(disp, "Position", disp.Pad, y);
            cornerBox = Combo(disp, lx, CtlY(y), S96(140), (s, e) => { S.Corner = new[] { "TopLeft", "TopRight", "BottomLeft", "BottomRight" }[cornerBox.SelectedIndex]; S.OffsetX = S.OffsetY = 0; Changed(); RefreshPlacement(); });
            cornerBox.Items.AddRange(new object[] { "Top left", "Top right", "Bottom left", "Bottom right" });
            var marginL = Lbl(disp, "Margin", cornerBox.Right + S96(16), y + (RowH - Font.Height) / 2, Theme.Text);
            marginBox = Num(disp, marginL.Left + marginL.PreferredWidth + S96(10), CtlY(y), 0, 200, 2, 0, (s, e) => { S.Margin = (int)marginBox.Value; Changed(); });
            y += RowH;
            RowLabel(disp, "Update rate", disp.Pad, y);
            rateBox = Combo(disp, lx, CtlY(y), S96(170), (s, e) => { S.SampleMs = new[] { 250, 333, 500, 1000 }[rateBox.SelectedIndex]; Changed(); });
            rateBox.Items.AddRange(new object[] { "4x per second", "3x per second", "2x per second", "1x per second" });
            y += RowH;
            RowLabel(disp, "Screen", disp.Pad, y);
            screenBox = Combo(disp, lx, CtlY(y), wide, (s, e) => { S.Screen = screenBox.SelectedIndex == 1 ? "Main" : "Active"; Changed(); });
            screenBox.Items.AddRange(new object[] { "Follow the window in front", "Main screen (when not in a game)" });
            y += RowH;
            RowLabel(disp, "Windowed games", disp.Pad, y);
            windowedBox = Combo(disp, lx, CtlY(y), wide, (s, e) => { S.PinInWindow = windowedBox.SelectedIndex == 0; Changed(); });
            windowedBox.Items.AddRange(new object[] { "Inside the game window", "Corner of the screen" });
            y += RowH;
            disp.Dividers.Add(y + S96(4));
            y += S96(6);
            int b;
            graphCheck = ToggleRow(disp, y, "Frametime graph", "A small frametime line under the stats. Spikes mean stutter.", (s, e) => { S.FrametimeGraph = graphCheck.Checked; Changed(); }, out b);
            tempWarnCheck = ToggleRow(disp, b, "Temperature warnings", "CPU turns amber at 85°C, red at 95°C. GPU at 80°C and 90°C.", (s, e) => { S.TempWarnings = tempWarnCheck.Checked; Changed(); }, out b);
            captureCheck = ToggleRow(disp, b, "Show in screen shares", "Share your full screen to show it. Off: only you see the overlay.", (s, e) => { S.ShowInCapture = captureCheck.Checked; Changed(); }, out b);
            Finish(disp, b);

            Flow(p, PageTop, new Control[] { place }, new Control[] { styleCard, disp });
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
            int cw = CardW(p);

            // 1. per-game rules: the list, and the selected game's details beside it
            var rules = Card(p, PagePad, 0, cw, 1, "Per-game rules", "Hide the overlay, pick a preset, or get a summary per game.");
            int top = rules.ContentTop - S96(4), listH = S96(34) * 6 + S96(8);
            gameList = MakeList(rules, new Rectangle(rules.Pad, top, S96(240), listH));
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

            var details = new SPanel { BackColor = Theme.Card };
            rules.Controls.Add(details);
            gameHide = Chk(details, "Hide overlay in this game", 0, S96(6), (s, e) => { var g = gameList.SelectedItem as GameRule; if (g != null) { g.Hide = gameHide.Checked; Changed(); gameList.Invalidate(); } });
            gameSummary = Chk(details, "Summary when it closes", 0, S96(40), (s, e) => { var g = gameList.SelectedItem as GameRule; if (g != null) { g.Summary = gameSummary.Checked; Changed(); gameList.Invalidate(); } });
            Lbl(details, "Preset", 0, S96(80), Theme.Sub);
            gamePresetBox = Combo(details, 0, S96(104), S96(200), (s, e) =>
            {
                var g = gameList.SelectedItem as GameRule;
                if (g == null) return;
                g.Preset = gamePresetBox.SelectedIndex <= 0 ? "" : (string)gamePresetBox.SelectedItem;
                Changed(); gameList.Invalidate();
            });
            Lbl(details, "Layout", 0, S96(146), Theme.Sub);
            gameLayoutBox = Combo(details, 0, S96(170), S96(200), (s, e) =>
            {
                var g = gameList.SelectedItem as GameRule;
                if (g == null) return;
                g.Layout = new[] { GameLayouts.Preset, GameLayouts.Compact, GameLayouts.Full }[Math.Max(0, gameLayoutBox.SelectedIndex)];
                Changed(); gameList.Invalidate();
            });
            gameLayoutBox.Items.AddRange(new object[] { "Like preset", "Compact", "Full" });

            // add a game: pick it from the open apps, or type its exe
            int ay = top + listH + S96(8);
            var pickGame = FitBtn(rules, "Add running app…", rules.Pad, CtlTop(ay), S96(140));
            pickGame.Click += (s, e) => RunningAppPicker.ShowFor(pickGame, S.Games.Select(g => g.Exe).ToList(), AddGame);
            gameInput = Txt(rules, pickGame.Right + S96(8), CtlY(ay), S96(150));
            Cue(gameInput, "or type an exe");
            gameInput.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { AddGame(gameInput.Text); e.SuppressKeyPress = true; } };
            var add = FitBtn(rules, "Add", gameInput.Parent.Right + S96(8), CtlTop(ay), S96(64));
            add.Click += (s, e) => AddGame(gameInput.Text);
            removeGameBtn = FitBtn(rules, "Remove", 0, CtlTop(ay), S96(90));
            removeGameBtn.Click += (s, e) => RemoveGame();
            Finish(rules, ay + RowH);

            Action layRules = () =>
            {
                int inner = rules.Width - 2 * rules.Pad, lw = Math.Max(S96(200), (inner - S96(16)) / 2);
                gameList.Parent.SetBounds(rules.Pad, top, lw, listH);
                int dx = rules.Pad + lw + S96(16), dw = Math.Max(S96(120), inner - lw - S96(16));
                details.SetBounds(dx, top, dw, listH);
                gamePresetBox.Width = dw; gameLayoutBox.Width = dw; // full width: "(use active preset)" never truncates
                removeGameBtn.Left = rules.Width - rules.Pad - removeGameBtn.Width;
            };
            rules.Resize += (s, e) => layRules();
            layRules();

            // 2. the two app lists share one editor
            var lists = Card(p, PagePad, 0, cw, 1, "Not games & Ignore lists", "Apps that are never games, or that the overlay never shows over.");
            int y = lists.ContentTop - S96(6);
            appListPick = new Segmented("Not games", "Ignore") { Bounds = new Rectangle(lists.Pad, CtlTop(y), S96(240), S96(30)), Font = Font };
            appListPick.Picked += i => { editIgnore = i == 1; LoadGames(); };
            lists.Controls.Add(appListPick);
            y += RowH;
            int tw = MinTextW(lists);
            appListHint = Lbl(lists, "", lists.Pad, y, Theme.Sub);
            appListHint.AutoSize = false;
            appListHint.Size = new Size(tw, Math.Max(WrapHeight(IgnoreHint, tw), WrapHeight(NotGamesHint, tw)));
            y = appListHint.Bottom + S96(8);
            int nh = S96(34) * 6 + S96(8);
            notGameList = MakeList(lists, new Rectangle(lists.Pad, y, cw - 2 * lists.Pad, nh));
            notGameList.Parent.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            notGameList.KeyDown += (s, e) => { if (e.KeyCode == Keys.Delete) RemoveNotGame(); };
            y += nh + S96(8);
            var pickNot = FitBtn(lists, "Add running app…", lists.Pad, CtlTop(y), S96(140));
            pickNot.Click += (s, e) => RunningAppPicker.ShowFor(pickNot, AppList, AddNotGame);
            notGameInput = Txt(lists, pickNot.Right + S96(8), CtlY(y), S96(150));
            Cue(notGameInput, "or type an exe");
            notGameInput.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { AddNotGame(notGameInput.Text); e.SuppressKeyPress = true; } };
            var addNot = FitBtn(lists, "Add", notGameInput.Parent.Right + S96(8), CtlTop(y), S96(64));
            addNot.Click += (s, e) => AddNotGame(notGameInput.Text);
            var removeNot = FitBtn(lists, "Remove", 0, CtlTop(y), S96(90));
            removeNot.Left = cw - lists.Pad - removeNot.Width;
            removeNot.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            removeNot.Click += (s, e) => RemoveNotGame();
            Finish(lists, y + RowH);

            Flow(p, PageTop, new Control[] { rules }, new Control[] { lists });
        }

        const string IgnoreHint = "Never show the overlay while these are in front, even over a game behind them.";
        const string NotGamesHint = "Never treat these as games (browsers, launchers and chat apps are here already).";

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
                appListHint.Text = editIgnore ? IgnoreHint : NotGamesHint;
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

        /// <summary>Selects one saved run on the Sessions page and opens its comparison.</summary>
        public void ShowRun(string id) { if (sessions != null) sessions.ShowRun(id); }

        void BuildSessionsPage()
        {
            var p = Page("Sessions");
            int cw = CardW(p);
            var track = Card(p, PagePad, 0, cw, 1, null, null);
            int b;
            trackingCheck = ToggleRow(track, track.ContentTop - S96(12), "Track game sessions", "Starts after a game has been in front for a minute. Keeps the last 25, plus 25 benchmark runs.", (s, e) =>
            {
                S.SessionTracking = trackingCheck.Checked;
                if (sessions != null) sessions.TrackingEnabled = S.SessionTracking;
                Changed();
                RefreshMonitor();
            }, out b);

            // which game is monitored right now, and a one-click fix when Fizz picked the wrong one or none
            track.Dividers.Add(b + S96(2));
            int my = b + S96(12);
            monDot = Lbl(track, "\u25CF", track.Pad, my + S96(1), Theme.Dim);
            monTitle = Lbl(track, "", track.Pad + S96(20), my, Theme.Text, SemiFont);
            monTitle.AutoSize = false; monTitle.AutoEllipsis = true;
            monTitle.SetBounds(track.Pad + S96(20), my, MinTextW(track) - S96(20), SemiFont.Height + S96(2));
            monSub = Lbl(track, "", track.Pad + S96(20), monTitle.Bottom + S96(2), Theme.Sub);
            monSub.AutoSize = false; monSub.AutoEllipsis = true;
            monSub.SetBounds(track.Pad + S96(20), monTitle.Bottom + S96(2), MinTextW(track) - S96(20), Font.Height + S96(2));
            int by = monSub.Bottom + S96(10);
            monAction = FitBtn(track, "Not a game", track.Pad, by, S96(110));
            monAction.Primary = true;
            monAction.Click += (s, e) => MonitorAction();
            monPick = FitBtn(track, "Pick a running app…", monAction.Right + S96(8), by, S96(150));
            monPick.Click += (s, e) => RunningAppPicker.ShowFor(monPick, S.Games.Select(g => g.Exe).ToList(), exe => { app.TrackApp(exe); ShowNote(CleanExe(exe) + " now counts as a game."); RefreshMonitor(); });
            Finish(track, by + S96(30));

            // KPI cards, the chart, collapsed Advanced details, Copy image and Export (SessionsView keeps 16px inside)
            sessions = new SessionsView(app.SessionStore, k) { Bounds = new Rectangle(PagePad - S96(16), 0, cw + S96(32), S96(460)) };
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

            var flow = Flow(p, PageTop, new Control[] { track });
            p.Relayout = w =>
            {
                flow(w);
                int avail, left;
                Column(w, out avail, out left);
                int top = track.Bottom - p.AutoScrollPosition.Y + S96(4); // unscrolled
                int h = Math.Max(S96(440), p.ClientSize.Height - top - S96(8));
                sessions.SetBounds(left - S96(16) + p.AutoScrollPosition.X, top + p.AutoScrollPosition.Y, avail + S96(32), h);
            };
            p.Relayout(p.ClientSize.Width);
        }

        DateTime noteUntil;

        /// <summary>A short note in the status bar (export done, image copied...).</summary>
        void ShowNote(string text)
        {
            if (IsDisposed || status == null) return;
            status.ForeColor = Theme.Sub;
            status.Text = text ?? "";
            noteUntil = DateTime.UtcNow.AddSeconds(5);
        }

        // ================= Sensors =================

        SensorHealthCard health;
        Timer healthTimer;
        string antiCheat;

        void BuildSensorsPage()
        {
            var p = Page("Sensors");
            int cw = CardW(p);
            health = new SensorHealthCard { Scale = k, Font = Font, BackColor = Theme.Bg, Bounds = new Rectangle(PagePad, 0, cw, S96(170)) };
            health.PawnIoAction += () => { app.RepairPawnIo(); RefreshHealth(true); };
            health.PresentMonAction += () => { app.RepairPresentMon(); RefreshHealth(true); };
            p.Controls.Add(health);

            var diagCard = Card(p, PagePad, 0, cw, 1, "Diagnostics", "A status file and a sensor dump, handy for bug reports.");
            int y = diagCard.ContentTop - S96(6);
            var diag = FitBtn(diagCard, "Write diagnostics", diagCard.Pad, CtlTop(y), S96(140));
            diag.Click += (s, e) => { app.WriteStatus(); app.WriteSensorDump(); Process.Start("explorer.exe", "/select,\"" + System.IO.Path.Combine(Log.Dir, "status.txt") + "\""); };
            var folder = FitBtn(diagCard, "Open data folder", diag.Right + S96(8), CtlTop(y), S96(140));
            folder.Click += (s, e) => Process.Start("explorer.exe", "\"" + Log.Dir + "\"");
            // the "hidden" sensor picker: a quiet link, not a big button
            var pick = new LinkLabel { Text = "sensor picker…", AutoSize = true, LinkColor = Theme.Dim, ActiveLinkColor = Theme.AccentText, LinkBehavior = LinkBehavior.HoverUnderline, BackColor = Color.Transparent };
            pick.Location = new Point(folder.Right + S96(16), y + (RowH - Font.Height) / 2);
            pick.Click += (s, e) =>
            {
                if (picker == null || picker.IsDisposed) picker = new SensorPickerForm(app);
                picker.Show(this);
                picker.Activate();
            };
            diagCard.Controls.Add(pick);
            Finish(diagCard, y + RowH);

            var tipCard = Card(p, PagePad, 0, cw, 1, "Lowest latency in borderless games", null);
            var tip = Wrap(tipCard, "Windows Settings, then System > Display > Graphics > Advanced graphics settings (or \"Change default graphics settings\"): turn on " +
                                    "\"Optimizations for windowed games\" and \"Hardware-accelerated GPU scheduling\". Add competitive games to the Games page as hidden.",
                           tipCard.Pad, tipCard.ContentTop - S96(4), MinTextW(tipCard), Theme.Sub);
            Finish(tipCard, tip.Bottom + S96(4));

            Flow(p, PageTop, new Control[] { health }, new Control[] { diagCard }, new Control[] { tipCard });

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
            int cw = CardW(p);

            // 1. theme: three live mini previews
            var themeCard = Card(p, PagePad, 0, cw, 1, "Theme", "The settings window and tray menu. The overlay keeps its own look.");
            int y = themeCard.ContentTop - S96(4), th = S96(116);
            int cardsTop = y; // its own copy: y moves on below, and the resize lambda must not follow it
            var cards = new List<ThemeCard>();
            foreach (var m in new[] { ThemeMode.Oled, ThemeMode.Dark, ThemeMode.Light })
            {
                var mode = m;
                var tc = new ThemeCard(Palette.For(m), m == ThemeMode.Oled ? "OLED" : m == ThemeMode.Dark ? "Dark" : "Light", k) { Font = Font, Selected = Theme.Mode == m };
                tc.Picked += () => BeginInvoke(new Action(() => app.ThemeChanged(mode, currentPage, Location)));
                themeCard.Controls.Add(tc);
                cards.Add(tc);
            }
            Action layThemes = () =>
            {
                int inner = themeCard.Width - 2 * themeCard.Pad, g = S96(12), each = (inner - 2 * g) / 3;
                for (int i = 0; i < 3; i++) cards[i].SetBounds(themeCard.Pad + i * (each + g), cardsTop, i == 2 ? inner - 2 * (each + g) : each, th);
            };
            themeCard.Resize += (s, e) => layThemes();
            layThemes();
            Finish(themeCard, y + th + S96(6));

            // 2. accent, UI zoom, Smooth UI
            var feel = Card(p, PagePad, 0, cw, 1, "Look and feel", null);
            int lx = LabelColumn(feel, "Accent", "UI zoom"), tw = MinTextW(feel) + feel.Pad - lx;
            y = feel.ContentTop - S96(6);
            RowLabel(feel, "Accent", feel.Pad, y);
            appAccentRow = new SwatchRow { Gap = S96(8), Location = new Point(lx - S96(2), y + (RowH - S96(30)) / 2), Height = S96(30), BackColor = Theme.Card };
            FitSwatches(appAccentRow, feel, S96(30), S96(8));
            appAccentRow.Value = Theme.Accent;
            appAccentRow.Picked += (s, e) => { var c = appAccentRow.Value; BeginInvoke(new Action(() => app.AppAccentChanged(c, currentPage, Location))); };
            feel.Controls.Add(appAccentRow);
            y += RowH;
            var accentHint = Wrap(feel, "The + circle opens a custom colour picker.", lx, y - S96(2), tw, Theme.Dim);
            y = accentHint.Bottom + S96(12);
            feel.Dividers.Add(y);
            y += S96(6);

            RowLabel(feel, "UI zoom", feel.Pad, y);
            var zOut = new RoundButton { Sign = '-', ForeColor = Theme.Text, Bounds = new Rectangle(lx, CtlTop(y), S96(34), S96(30)) };
            zoomValue = new Label { Text = Theme.UiZoom + "%", AutoSize = false, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Theme.Text, BackColor = Color.Transparent, UseMnemonic = false, Bounds = new Rectangle(zOut.Right + S96(4), CtlTop(y), S96(64), S96(30)) };
            var zIn = new RoundButton { Sign = '+', ForeColor = Theme.Text, Bounds = new Rectangle(zoomValue.Right + S96(4), CtlTop(y), S96(34), S96(30)) };
            feel.Controls.AddRange(new Control[] { zOut, zoomValue, zIn });
            var zReset = FitBtn(feel, "Reset", zIn.Right + S96(12), CtlTop(y), S96(72));
            zOut.Click += (s, e) => QueueZoom(ZoomKeys.Apply(pendingZoom, -1));
            zIn.Click += (s, e) => QueueZoom(ZoomKeys.Apply(pendingZoom, 1));
            zReset.Click += (s, e) => QueueZoom(Theme.ZoomDefault);
            y += RowH;
            var zoomHint = Wrap(feel, "80% to 150%. Ctrl+= and Ctrl+- zoom, Ctrl+0 resets.", lx, y - S96(2), tw, Theme.Dim);
            y = zoomHint.Bottom + S96(12);
            feel.Dividers.Add(y);
            y += S96(2);

            int b;
            smoothUi = ToggleRow(feel, y, "Smooth UI", "Animations in this window. Off by itself when Windows' \"Animation effects\" is off.", (s, e) => app.SmoothUiChanged(smoothUi.Checked), out b);
            Finish(feel, b);

            Flow(p, PageTop, new Control[] { themeCard }, new Control[] { feel });
        }

        // ================= Advanced =================

        void BuildAdvancedPage()
        {
            var p = Page("Advanced");
            int cw = CardW(p), b;

            var startCard = Card(p, PagePad, 0, cw, 1, "Startup", null);
            startWin = ToggleRow(startCard, startCard.ContentTop - S96(12), "Start with Windows", "Runs as admin through a scheduled task, so there is no UAC prompt.", (s, e) => app.StartWithWindowsChanged(startWin.Checked), out b);
            Finish(startCard, b);

            var dataCard = Card(p, PagePad, 0, cw, 1, "Summaries & logs", null);
            summaryCheck = ToggleRow(dataCard, dataCard.ContentTop - S96(12), "Session summaries", "Only for games you turn it on for, on the Games page.", (s, e) => { S.SessionSummary = summaryCheck.Checked; Changed(); }, out b);
            dataCard.Dividers.Add(b + S96(2));
            int csvY = b + S96(4);
            csvCheck = ToggleRow(dataCard, csvY, "Log stats to a CSV file", "One file per game session.", (s, e) => { S.CsvLog = csvCheck.Checked; Changed(); }, out b);
            var openLogs = new LinkLabel { Text = "Open logs", AutoSize = true, LinkColor = Theme.AccentText, ActiveLinkColor = Theme.Text, LinkBehavior = LinkBehavior.HoverUnderline, BackColor = Color.Transparent };
            openLogs.Location = new Point(cw - dataCard.Pad - openLogs.PreferredWidth, csvY + S96(13));
            openLogs.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            openLogs.Click += (s, e) => { string d = System.IO.Path.Combine(Log.Dir, "logs"); System.IO.Directory.CreateDirectory(d); Process.Start("explorer.exe", "\"" + d + "\""); };
            dataCard.Controls.Add(openLogs);
            Finish(dataCard, b);

            var upd = Card(p, PagePad, 0, cw, 1, "Updates", "You have Fizz " + Updater.Current.ToString(3) + ".");
            int y = upd.ContentTop - S96(6);
            var check = FitBtn(upd, "Check for updates", upd.Pad, CtlTop(y), S96(150));
            var updateNote = Lbl(upd, "", check.Right + S96(12), y + (RowH - Font.Height) / 2, Theme.Sub);
            updateNote.AutoSize = false; updateNote.AutoEllipsis = true;
            updateNote.Size = new Size(cw - upd.Pad - updateNote.Left, Font.Height + S96(2));
            updateNote.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            check.Click += (s, e) => app.CheckForUpdates(true, t => { if (!updateNote.IsDisposed) updateNote.Text = t; });
            y += RowH;
            upd.Dividers.Add(y + S96(2));
            autoUpdate = ToggleRow(upd, y + S96(4), "Check automatically", "Once a day.", (s, e) => { app.AutoUpdateCheckChanged(autoUpdate.Checked); Changed(); }, out b);
            Finish(upd, b);

            var resetCard = Card(p, PagePad, 0, cw, 1, "Reset", null);
            y = resetCard.ContentTop - S96(6);
            var resetWin = FitBtn(resetCard, "Reset window size and zoom", resetCard.Pad, CtlTop(y), S96(180));
            resetWin.Click += (s, e) => ResetWindow();
            y += RowH;
            var resetHint = Wrap(resetCard, "Back to 940 x 680 at 100% zoom, centred on your main screen. Shortcuts reset on the Shortcuts page.", resetCard.Pad, y - S96(4), MinTextW(resetCard), Theme.Sub);
            Finish(resetCard, resetHint.Bottom);

            // About: the accent-coloured logo, name and version (sizes itself, so its text never clips)
            var about = new LogoCard(k) { Bounds = new Rectangle(PagePad, 0, cw, S96(96)), BackColor = Theme.Bg, Font = Font };
            p.Controls.Add(about);

            Flow(p, PageTop, new Control[] { startCard }, new Control[] { dataCard }, new Control[] { upd }, new Control[] { resetCard }, new Control[] { about });
        }

        bool placementReset;

        /// <summary>Forget the saved size, place and zoom: the window comes back at 940 x 680, 100%, centred.</summary>
        void ResetWindow()
        {
            placementReset = true;
            S.WindowX = S.WindowY = S.WindowW = S.WindowH = 0;
            S.WindowMaximized = false;
            Changed();
            string page = currentPage;
            BeginInvoke(new Action(() =>
            {
                WindowState = FormWindowState.Normal;
                PlaceWindow(null);
                placementReset = false;
                if (Theme.UiZoom != Theme.ZoomDefault) app.UiZoomChanged(Theme.ZoomDefault, page);
                else Rebuild(page);
            }));
        }

        static readonly string[] HotkeyActions = { "Show / hide", "Switch layout", "Next preset", "Benchmark" };
        static readonly string[] HotkeyDescriptions =
        {
            "Hides or shows the overlay right away.",
            "Flips the overlay between one row and stacked.",
            "Moves to your next stats preset.",
            "Starts and stops recording a benchmark run."
        };
        internal static readonly string[] HotkeyDefaults = { "Ctrl+Alt+F", "Ctrl+Alt+L", "Ctrl+Alt+P", "Ctrl+Alt+B" };

        // ================= Shortcuts =================


        void BuildShortcutsPage()
        {
            var p = Page("Shortcuts");
            int x = PagePad, y = 0;
            int rowH = S96(76), cw = CardW(p);
            var card = Card(p, x, y, cw, 0, "Global shortcuts", "They work anywhere, even in a game. Click a box, then press the keys.");
            int top = card.ContentTop - S96(4);
            var boxes = new HotkeyBox[4];
            for (int i = 0; i < 4; i++)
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
            hkToggle = boxes[0]; hkLayout = boxes[1]; hkPreset = boxes[2]; hkBench = boxes[3];
            y = top + 4 * rowH;
            card.Dividers.Add(y);
            y += S96(6);
            var reset = FitBtn(card, "Reset all shortcuts", card.Pad, CtlTop(y), S96(150));
            reset.Click += (s, e) => ResetShortcuts();
            var resetHint = Lbl(card, "Back to " + string.Join(", ", HotkeyDefaults) + ".", reset.Right + S96(12), y + (RowH - Font.Height) / 2, Theme.Dim);
            resetHint.AutoSize = false; resetHint.AutoEllipsis = true;
            resetHint.Size = new Size(Math.Max(S96(40), cw - card.Pad - resetHint.Left), Font.Height + S96(2));
            resetHint.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Finish(card, y + RowH);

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
            Finish(inWin, iy + 3 * S96(40) - S96(4));

            Flow(p, PageTop, new Control[] { card }, new Control[] { inWin });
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
            S.HotkeyToggle = HotkeyDefaults[0]; S.HotkeyLayout = HotkeyDefaults[1]; S.HotkeyPreset = HotkeyDefaults[2]; S.HotkeyBenchmark = HotkeyDefaults[3];
            app.HotkeysChanged();
            Changed();
            loading = true;
            try { hkToggle.Value = HotkeyValue(S.HotkeyToggle); hkLayout.Value = HotkeyValue(S.HotkeyLayout); hkPreset.Value = HotkeyValue(S.HotkeyPreset); hkBench.Value = HotkeyValue(S.HotkeyBenchmark); }
            finally { loading = false; }
            RefreshHotkeyWarnings();
            ShowNote(app.HotkeyProblem ?? "Shortcuts are back to " + string.Join(", ", HotkeyDefaults) + ".");
        }

        /// <summary>Each row's warning: Windows (or another app) owns that shortcut, or the row has none.</summary>
        void RefreshHotkeyWarnings()
        {
            var boxes = new[] { hkToggle, hkLayout, hkPreset, hkBench };
            for (int i = 0; i < 4; i++)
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

        /// <summary>Click-to-record shortcut box for hotkey slot <paramref name="slot"/> (0 toggle, 1 layout, 2 preset, 3 benchmark).</summary>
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
            var boxes = new[] { hkToggle, hkLayout, hkPreset, hkBench };
            var specs = new[] { S.HotkeyToggle, S.HotkeyLayout, S.HotkeyPreset, S.HotkeyBenchmark };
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
            if (slot == 0) S.HotkeyToggle = spec; else if (slot == 1) S.HotkeyLayout = spec; else if (slot == 2) S.HotkeyPreset = spec; else S.HotkeyBenchmark = spec;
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
                hkToggle.Value = HotkeyValue(S.HotkeyToggle); hkLayout.Value = HotkeyValue(S.HotkeyLayout); hkPreset.Value = HotkeyValue(S.HotkeyPreset); hkBench.Value = HotkeyValue(S.HotkeyBenchmark);
                startWin.Checked = S.StartWithWindows;
                summaryCheck.Checked = S.SessionSummary;
                csvCheck.Checked = S.CsvLog;
                smoothUi.Checked = S.SmoothUi;
                frostedCheck.Checked = S.Frosted;
                graphCheck.Checked = S.FrametimeGraph;
                tempWarnCheck.Checked = S.TempWarnings;
                captureCheck.Checked = S.ShowInCapture;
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

        // ---------- game monitoring (Sessions page) ----------

        Label monDot, monTitle, monSub;
        RoundButton monAction, monPick;
        string monActionExe;
        bool monActionTracks;

        static string Pretty(string exe) { return string.IsNullOrEmpty(exe) ? "" : System.IO.Path.GetFileNameWithoutExtension(exe); }

        /// <summary>Shows which game is monitored (and recorded), or that none is, with the one fix that fits.</summary>
        void RefreshMonitor()
        {
            if (monTitle == null || monTitle.IsDisposed) return;
            string game = app.MonitoredGame, rec = app.RecordingGame, last = app.LastAppInFront;
            string title, sub, action = null;
            Color dot;
            monActionExe = null;
            if (game != null)
            {
                bool recording = rec != null && string.Equals(rec, game, StringComparison.OrdinalIgnoreCase);
                int mins = (int)Math.Max(0, (DateTime.UtcNow - app.MonitoredSinceUtc).TotalMinutes);
                title = "Monitoring " + Pretty(game);
                sub = game + (!S.SessionTracking ? ". Session tracking is off." : recording ? ". Recording this session (" + mins + " min)." : ". Recording starts after a minute in front.");
                dot = recording ? Color.FromArgb(0x5F, 0xD0, 0x68) : Theme.Warn;
                action = "Not a game"; monActionExe = game; monActionTracks = false;
            }
            else
            {
                title = "No game detected";
                dot = Theme.Dim;
                if (!string.IsNullOrEmpty(last) && S.FindGame(last) == null)
                {
                    sub = "Last app in front: " + last + ". Is that your game? Track it.";
                    action = "Track " + Pretty(last); monActionExe = last; monActionTracks = true;
                }
                else sub = "Start a game, or pick it from the running apps.";
            }
            if (monTitle.Text != title) monTitle.Text = title;
            if (monSub.Text != sub) monSub.Text = sub;
            monDot.ForeColor = dot;
            monAction.Visible = action != null;
            if (action != null && monAction.Text != action)
            {
                monAction.Text = action;
                monAction.Width = monAction.FitWidth(S96(110));
            }
            monPick.Left = action != null ? monAction.Right + S96(8) : monAction.Left;
        }

        void MonitorAction()
        {
            string exe = monActionExe;
            if (string.IsNullOrEmpty(exe)) return;
            if (monActionTracks) { app.TrackApp(exe); ShowNote(exe + " now counts as a game. It is picked up the moment it is in front."); }
            else { app.MarkNotGame(exe); ShowNote(exe + " is on the Not games list now. Undo it on the Games page."); }
            RefreshMonitor();
        }

        void UpdateStatus()
        {
            RefreshMonitor();
            if (DateTime.UtcNow < noteUntil) return; // a fresh note (export done, zoom, tracked) stays readable for a few seconds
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

    /// <summary>The About card: accent-coloured Fizz logo, name, version and tagline. Sizes its height to its text.</summary>
    internal sealed class LogoCard : Control
    {
        internal const string Name_ = "Fizz 2.2.0";
        internal const string Tagline = "A minimal in-game overlay. No hooks, nothing injected.";
        readonly float k;
        Bitmap logo;
        Color logoColor;
        Font big, small;
        public LogoCard(float scale)
        {
            k = scale <= 0 ? 1f : scale;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }
        int S(float v) { return (int)Math.Round(v * k); }

        void Fonts() { if (big == null) { big = Theme.UiTitle(15f); small = Theme.Ui(9.5f); } }

        int LogoSize { get { return S(56); } }
        int TextX { get { return S(16) + LogoSize + S(16); } }
        int TextW { get { return Math.Max(S(60), Width - TextX - S(16)); } }

        /// <summary>Height that fits the logo and the (wrapped) text at the current width.</summary>
        public int NeededHeight
        {
            get
            {
                Fonts();
                int textH = big.Height + S(4) + TextRenderer.MeasureText(Tagline, small, new Size(TextW, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding).Height;
                return Math.Max(LogoSize, textH) + 2 * S(18);
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            int h = NeededHeight;
            if (Height != h) Height = h;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            // a drawing error must never turn the card into a red X for good: log it and try again next paint
            try { PaintCard(e); }
            catch (Exception ex) { Log.Throttled("paint-LogoCard", "LogoCard paint: " + ex.Message, 300); }
        }

        void PaintCard(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            var st = Ui.Smooth(g);
            Surface.Card(g, Ui.StrokeRect(Width, Height), S(10), Theme.Card, Theme.Hairline.IsEmpty ? Theme.Border : Theme.Hairline);
            g.Restore(st);
            int size = LogoSize;
            if (logo == null || logoColor != Theme.Accent || logo.Width != size)
            {
                if (logo != null) logo.Dispose();
                logo = Surface.Logo(size, Theme.Accent);
                logoColor = Theme.Accent;
            }
            g.DrawImageUnscaled(logo, S(16), (Height - size) / 2);
            Fonts();
            int smallH = TextRenderer.MeasureText(Tagline, small, new Size(TextW, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding).Height;
            int ty = (Height - (big.Height + S(4) + smallH)) / 2;
            TextRenderer.DrawText(g, Name_, big, new Rectangle(TextX, ty, TextW, big.Height), Theme.Text, TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, Tagline, small, new Rectangle(TextX, ty + big.Height + S(4), TextW, smallH + 2), Theme.Sub, TextFormatFlags.NoPadding | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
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
    internal sealed class SensorPickerForm : GlassForm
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
            using (var g = CreateGraphics()) k = g.DpiX / 96f * Theme.Zoom;
            Text = "Fizz sensor picker";
            Icon = Theme.LoadIcon(32);
            BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Ui(10f);
            FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            int pad = S96(20), w = S96(640) - 2 * pad;
            const string intro = "Temperature sensors (live). Pick one if a default reads wrong. Picking a GPU sensor also makes that GPU the source for GPU load, clock, power and VRAM.";
            var introL = new Label { Text = intro, AutoSize = false, ForeColor = Theme.Sub, BackColor = Color.Transparent, UseMnemonic = false };
            introL.Bounds = new Rectangle(pad, S96(16), w, TextRenderer.MeasureText(intro, Font, new Size(w, 0), TextFormatFlags.WordBreak).Height + S96(2));
            Controls.Add(introL);
            var host = new ListHost(new DarkList(S96(32)) { Font = Font }, k) { Bounds = new Rectangle(pad, introL.Bottom + S96(12), w, S96(32) * 8 + S96(8)) };
            list = host.List;
            list.TextOf = o => { var x = (SensorInfo)o; return x.Hardware + "  ·  " + x.Name; };
            list.SubTextOf = o =>
            {
                var x = (SensorInfo)o;
                string tag = x.Identifier == app.Settings.CpuTempSensor.Identifier ? "CPU pick   " : x.Identifier == app.Settings.GpuTempSensor.Identifier ? "GPU pick   " : "";
                return tag + (float.IsNaN(x.Value) ? "--" : x.Value.ToString("0.0") + " °C");
            };
            Controls.Add(host);

            current = new Label { AutoSize = false, Bounds = new Rectangle(pad, host.Bottom + S96(12), w, Font.Height * 2 + S96(6)), ForeColor = Theme.Text, UseMnemonic = false };
            Controls.Add(current);

            int by = current.Bottom + S96(12), bx = pad;
            bx = AddBtn("Use for CPU temp", bx, by, () => Pick(true));
            bx = AddBtn("Use for GPU temp", bx, by, () => Pick(false));
            bx = AddBtn("CPU: automatic", bx, by, () => { app.Settings.CpuTempSensor = new SensorPick(); app.SettingsChanged(); });
            bx = AddBtn("GPU: automatic", bx, by, () => { app.Settings.GpuTempSensor = new SensorPick(); app.SettingsChanged(); });
            ClientSize = new Size(Math.Max(S96(640), bx - S96(8) + pad), by + S96(30) + pad);
            var ownFont = Font;
            FormClosed += (s, e) => SettingsForm.BeginInvokeDispose(new[] { ownFont });

            if (IsHandleCreated) Ui.DarkTitleBar(this); // the DPI check above already created the window
            app.CatalogWanted = true;
            timer.Tick += (s, e) => Reload();
            timer.Start();
            FormClosed += (s, e) => { app.CatalogWanted = false; timer.Dispose(); };
            Reload();
        }

        /// <returns>Where the next button starts.</returns>
        int AddBtn(string text, int x, int y, Action a)
        {
            var b = new RoundButton { Text = text, ForeColor = Theme.Text, BackColor = Theme.ControlBg, Font = Font, Bounds = new Rectangle(x, y, S96(120), S96(30)) };
            b.Width = b.FitWidth(S96(120));
            b.Click += (s, e) => { try { a(); Reload(); } catch (Exception ex) { Log.Error("Picker", ex); } };
            Controls.Add(b);
            return b.Right + S96(8);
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
