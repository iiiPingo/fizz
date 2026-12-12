using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Fizz
{
    internal enum ThemeMode { Dark, Oled, Light }

    /// <summary>
    /// The settings window and tray menu colours: OLED (default), Dark or Light, picked on the Appearance page
    /// (saved as "Theme" in settings.json). The premium look: a gradient page with glass surfaces (see Premium.cs).
    /// The overlay keeps its own minimal look.
    /// </summary>
    internal static partial class Theme
    {
        static Palette p = Palette.Oled;
        public static Palette P { get { return p; } }
        public static ThemeMode Mode { get { return p.Mode; } }
        public static bool IsLight { get { return p.Mode == ThemeMode.Light; } }

        public static Color Bg { get { return p.Bg; } }             // page canvas
        public static Color Panel { get { return p.Panel; } }       // menus
        public static Color Card { get { return p.Card; } }         // matte cards that group a page's settings
        public static Color CardHover { get { return p.CardHover; } }
        public static Color ControlBg { get { return p.ControlBg; } }       // buttons, inputs, dropdowns, lists (on a card)
        public static Color ControlHover { get { return p.ControlHover; } }
        public static Color Hover { get { return p.Hover; } }
        public static Color Selected { get { return p.Selected; } }
        public static Color Border { get { return p.Border; } }
        public static Color Text { get { return p.Text; } }
        public static Color Sub { get { return p.Sub; } }
        public static Color Dim { get { return p.Dim; } }
        public static Color Nav { get { return p.Nav; } }           // left side menu and footer
        public static Color NavSelected { get { return p.NavSelected; } }
        public static Color NavHover { get { return p.NavHover; } }
        public static Color Edge { get { return p.Edge; } }         // round button outline
        public static Color EdgeHover { get { return p.EdgeHover; } }
        public static Color HostEdge { get { return p.HostEdge; } } // card around lists and text boxes
        public static Color NumEdge { get { return p.NumEdge; } }   // number box outline (a bit clearer)
        public static Color NumDivider { get { return p.NumDivider; } }
        public static Color Thumb { get { return p.Thumb; } }       // list scroll thumb
        public static Color Warn { get { return p.Warn; } }
        public static Color Red { get { return p.Red; } }
        public static Color Hairline { get { return p.Hairline; } } // empty on Dark
        public static Color TopRim { get { return p.TopRim; } }
        public static Color Field { get { return p.Field; } }       // native text boxes and lists: a solid sunken well
        public static Color FieldHover { get { return p.FieldHover; } }     // Light: the bright 1px rim along the top of raised cards

        /// <summary>Fizz Pink, the default app accent.</summary>
        public static readonly Color DefaultAccent = Color.FromArgb(255, 92, 158);
        static Color accent = DefaultAccent;

        /// <summary>The app accent (settings window and tray menu). Pick one of <see cref="Swatches"/> or any custom colour.</summary>
        public static Color Accent { get { return accent; } }

        public static void SetAccent(Color c) { accent = c.IsEmpty ? DefaultAccent : Color.FromArgb(255, c.R, c.G, c.B); }
        public static Color AccentDark { get { return IsLight ? Mix(Accent, Color.White, 0.55f) : Color.FromArgb(120, 38, 78); } }
        // accent used as text or a thin glyph: darker on Light so it stays readable on white
        public static Color AccentText { get { return IsLight ? Mix(Accent, Color.Black, 0.3f) : Accent; } }

        public static void SetMode(ThemeMode m) { p = Palette.For(m); }

        public static ThemeMode ParseMode(string s)
        {
            switch ((s ?? "").Trim().ToLowerInvariant())
            {
                case "dark": return ThemeMode.Dark;
                case "light": return ThemeMode.Light;
                default: return ThemeMode.Oled; // 2.0: OLED is the default (fresh installs, missing or unknown value)
            }
        }

        public static string ModeName(ThemeMode m) { return m == ThemeMode.Oled ? "OLED" : m == ThemeMode.Light ? "Light" : "Dark"; }

        /// <summary>
        /// Blends two colours. Two solid colours give a solid one (as before). A surface stand-in (Card, ControlBg...) blends
        /// as its glass, and the page itself (Bg, Nav) as clear glass, so a hover that eases from rest to hover stays see-through.
        /// </summary>
        public static Color Mix(Color a, Color b, float t)
        {
            if (IsGlassy(a) || IsGlassy(b)) return MixA(MixGlass(a), MixGlass(b), t);
            if (a.A != 255 || b.A != 255) return MixA(a, b, t);
            return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        public static int ColorRef(Color c) { return c.R | (c.G << 8) | (c.B << 16); }

        // the family accent colours (the same swatches every Pingo app offers), Fizz pink first
        public static readonly Color[] Swatches =
        {
            Color.FromArgb(255, 92, 158),   // Fizz pink
            Color.FromArgb(217, 154, 98),   // Echoa cocoa
            Color.FromArgb(76, 168, 255),   // blue
            Color.FromArgb(61, 219, 176),   // mint
            Color.FromArgb(95, 208, 104),   // Juice green
            Color.FromArgb(242, 193, 78),   // honey
            Color.FromArgb(255, 138, 61),   // Pulp tangerine
            Color.FromArgb(208, 100, 74),   // Pour terracotta
            Color.FromArgb(242, 95, 92),    // cherry red
            Color.FromArgb(176, 124, 255),  // ube
            Color.FromArgb(200, 200, 200),  // silver
        };

        // fonts: Segoe UI Variable on Windows 11, Segoe UI on Windows 10 (same as the other Pingo apps)
        static bool FontExists(string name)
        {
            try { using (var f = new Font(name, 10)) return f.Name == name; } catch { return false; }
        }
        static readonly string UiFamily = FontExists("Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI";
        static readonly string UiSemiFamily = FontExists("Segoe UI Variable Text Semibold") ? "Segoe UI Variable Text Semibold"
            : FontExists("Segoe UI Semibold") ? "Segoe UI Semibold" : null;
        static readonly string UiDisplaySemi = FontExists("Segoe UI Variable Display Semibold") ? "Segoe UI Variable Display Semibold" : null;
        public static readonly string IconFont = FontExists("Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";
        // the app window and tray menu use Outfit (built into Fizz.exe); Segoe UI if it couldn't be loaded. The overlay keeps its own font.
        public static Font Ui(float size) { size *= Zoom; return AppFonts.Regular != null ? new Font(AppFonts.Regular, size) : new Font(UiFamily, size); }
        public static Font UiSemi(float size)
        {
            size *= Zoom;
            if (AppFonts.SemiBold != null) return new Font(AppFonts.SemiBold, size);
            return UiSemiFamily != null ? new Font(UiSemiFamily, size) : new Font(UiFamily, size, FontStyle.Bold);
        }
        public static Font UiTitle(float size)
        {
            if (AppFonts.SemiBold != null) return new Font(AppFonts.SemiBold, size * Zoom);
            return UiDisplaySemi != null ? new Font(UiDisplaySemi, size * Zoom) : UiSemi(size);
        }

        /// <summary>Black or white, whichever reads better on <paramref name="bg"/> (primary buttons on any accent).</summary>
        public static Color OnColor(Color bg)
        {
            double l = 0.2126 * Lin(bg.R) + 0.7152 * Lin(bg.G) + 0.0722 * Lin(bg.B);
            // white text until it would drop under ~2.7:1 (Fizz pink keeps white text; honey, mint, silver get dark text)
            return l > 0.34 ? Color.FromArgb(0x14, 0x12, 0x10) : Color.White;
        }

        static double Lin(int c) { double v = c / 255.0; return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4); }

        // Segoe Fluent Icons / MDL2 glyphs
        public const string GStats = "\uE9D9", GLook = "\uE790", GGames = "\uE7FC", GAdvanced = "\uE713", GUp = "\uE70E", GDown = "\uE70D", GCheck = "\uE73E";
        public const string GOverlay = "\uE7F4", GSessions = "\uE81C", GSensors = "\uE950", GKeyboard = "\uE765";

        // ---------- UI zoom (Settings window, dialogs and tray menu; the overlay has its own font size) ----------

        public const int ZoomMin = 80, ZoomMax = 150, ZoomStep = 10, ZoomDefault = 100;
        static int zoom = ZoomDefault;

        /// <summary>UI zoom in percent (80..150).</summary>
        public static int UiZoom { get { return zoom; } }
        /// <summary>UI zoom as a factor (1 = 100%).</summary>
        public static float Zoom { get { return zoom / 100f; } }
        public static void SetZoom(int percent) { zoom = ClampZoom(percent); }

        public static int ClampZoom(int percent) { return Math.Max(ZoomMin, Math.Min(ZoomMax, percent)); }

        /// <summary>One step in or out (+1 / -1), snapped to the 10% grid and clamped.</summary>
        public static int StepZoom(int percent, int direction)
        {
            int snapped = (int)Math.Round(ClampZoom(percent) / (double)ZoomStep) * ZoomStep;
            return ClampZoom(snapped + Math.Sign(direction) * ZoomStep);
        }

        /// <summary>Pixels per 96-dpi unit: the monitor's DPI scale times the UI zoom.</summary>
        public static float EffectiveScale(float dpiScale, int zoomPercent) { return dpiScale * (ClampZoom(zoomPercent) / 100f); }

        public static bool Win11 { get { return Environment.OSVersion.Version.Major >= 10 && Environment.OSVersion.Version.Build >= 22000; } }

        public static string Hex(Color c) { return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }

        // The Fizz mark everywhere (tray, windows, dialogs): the can in the app accent, no tile and no border.
        // The .ico files hold the same mark in the default pink, for the exe and as a fallback.
        public static Icon LoadTrayIcon(int size) { return LoadIcon(size); }

        public static Icon LoadIcon(int size)
        {
            try { return Surface.LogoIcon(size, Accent); }
            catch
            {
                try
                {
                    using (var s = typeof(Theme).Assembly.GetManifestResourceStream("Fizz.fizz.ico"))
                        return s == null ? SystemIcons.Application : new Icon(s, size, size);
                }
                catch { return SystemIcons.Application; }
            }
        }
    }

    /// <summary>
    /// One theme's colours. The premium look (same family look as Refill): the page is a deep gradient lit by the accent;
    /// cards, buttons and pills are panes of glass over it (the G* colours are see-through, drawn by Ui.Fill through
    /// Theme.Glass). Bg, Card, ControlBg and the rest stay as solid stand-ins, each a different value, so a control's
    /// BackColor says which surface it sits on and Theme.Backdrop paints that surface behind it. Lines (Border, Hairline,
    /// Edge...) are see-through too, so they sit right on any glass. Field is solid: native text boxes and lists can't be
    /// see-through, so they sit in a sunken solid well instead.
    /// </summary>
    internal sealed class Palette
    {
        public ThemeMode Mode;
        public Color Bg, Panel, Card, CardHover, ControlBg, ControlHover, Hover, Selected, Border, Text, Sub, Dim, Nav, NavSelected, NavHover,
            Edge, EdgeHover, HostEdge, NumEdge, NumDivider, Thumb, Warn, Red, Hairline, TopRim;
        // the gradient: top and bottom of the page, how strongly the accent glows top right (A) and its partner colour bottom
        // left (B), the grain that stops dark tones banding, the side menu's shade, the lit edge of raised glass, the sunken well
        public Color CanvasTop, CanvasBottom, NavShade, LitTop, LitBottom, Well, Field, FieldHover;
        public int GlowA, GlowB, Grain;
        // see-through fills for the surface stand-ins (same names as the solid ones)
        public Color GCard, GCardHover, GControl, GControlHover, GHover, GSelected, GNavSelected, GNavHover;

        static Color H(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255); }
        static Color G(int v) { return Color.FromArgb(255, v, v, v); }
        static Color W(int a) { return Color.FromArgb(a, 255, 255, 255); }
        static Color K(int a) { return Color.FromArgb(a, 0, 0, 0); }

        /// <summary>A see-through colour laid over a solid one.</summary>
        public static Color Over(Color under, Color over)
        {
            float a = over.A / 255f;
            return Color.FromArgb(255, (int)Math.Round(under.R + (over.R - under.R) * a), (int)Math.Round(under.G + (over.G - under.G) * a), (int)Math.Round(under.B + (over.B - under.B) * a));
        }

        // the solid stand-ins follow from the glass, each one a different value (worked out here without Theme, which may not be ready)
        Palette Done()
        {
            Bg = Color.FromArgb(255, (int)(CanvasTop.R + (CanvasBottom.R - CanvasTop.R) * 0.45f), (int)(CanvasTop.G + (CanvasBottom.G - CanvasTop.G) * 0.45f), (int)(CanvasTop.B + (CanvasBottom.B - CanvasTop.B) * 0.45f));
            var used = new System.Collections.Generic.HashSet<int> { Bg.ToArgb(), Field.ToArgb(), FieldHover.ToArgb(), Panel.ToArgb(), Text.ToArgb(), Sub.ToArgb(), Dim.ToArgb() };
            Func<Color, Color> key = glass =>
            {
                var c = Over(Bg, glass);
                while (!used.Add(c.ToArgb())) c = Color.FromArgb(255, c.R < 255 ? c.R + 1 : c.R - 1, c.G, c.B);
                return c;
            };
            Nav = key(NavShade);
            Card = key(GCard); CardHover = key(GCardHover); ControlBg = key(GControl); ControlHover = key(GControlHover);
            Hover = key(GHover); Selected = key(GSelected); NavSelected = key(GNavSelected); NavHover = key(GNavHover);
            return this;
        }

        // Dark: a deep violet-black gradient, glass cards
        public static readonly Palette Dark = new Palette
        {
            Mode = ThemeMode.Dark,
            CanvasTop = H(0x1E1C27), CanvasBottom = H(0x0E0D13), GlowA = 46, GlowB = 30, Grain = 5,
            NavShade = K(80), LitTop = W(34), LitBottom = W(7), Well = K(70),
            GCard = W(13), GCardHover = W(19), GControl = W(17), GControlHover = W(28), GHover = W(24), GSelected = W(34), GNavSelected = W(20), GNavHover = W(10),
            Field = H(0x121118), FieldHover = H(0x18171F), Panel = H(0x1F1E27),
            Border = W(30), Edge = W(30), EdgeHover = W(52), HostEdge = W(26), NumEdge = W(36), NumDivider = W(22), Hairline = W(17), Thumb = W(70),
            Text = H(0xF5F4F8), Sub = H(0xC6C4D0), Dim = H(0x9C9AA8),
            Warn = Color.FromArgb(255, 196, 64), Red = Color.FromArgb(255, 150, 146), TopRim = Color.Empty,
        }.Done();

        // OLED (default): still pure black, with a faint glow of the accent and near-black glass
        public static readonly Palette Oled = new Palette
        {
            Mode = ThemeMode.Oled,
            CanvasTop = H(0x000000), CanvasBottom = H(0x000000), GlowA = 28, GlowB = 16, Grain = 3,
            NavShade = K(0), LitTop = W(30), LitBottom = W(9), Well = W(6),
            GCard = W(10), GCardHover = W(15), GControl = W(14), GControlHover = W(26), GHover = W(22), GSelected = W(30), GNavSelected = W(16), GNavHover = W(8),
            Field = H(0x0B0B0E), FieldHover = H(0x111115), Panel = H(0x111114),
            Border = W(32), Edge = W(32), EdgeHover = W(56), HostEdge = W(28), NumEdge = W(38), NumDivider = W(24), Hairline = W(22), Thumb = W(76),
            Text = G(242), Sub = G(178), Dim = G(140),
            Warn = Color.FromArgb(255, 196, 64), Red = Color.FromArgb(255, 120, 116), TopRim = Color.Empty,
        }.Done();

        // Light (warm sand, as before): a soft sand gradient, frosted white glass
        public static readonly Palette Light = new Palette
        {
            Mode = ThemeMode.Light,
            CanvasTop = H(0xF6F2EA), CanvasBottom = H(0xE4DED2), GlowA = 56, GlowB = 36, Grain = 4,
            NavShade = W(110), LitTop = W(255), LitBottom = K(24), Well = K(12),
            GCard = W(190), GCardHover = W(225), GControl = W(150), GControlHover = K(14), GHover = K(12), GSelected = K(22), GNavSelected = W(220), GNavHover = K(9),
            Field = H(0xFFFDF9), FieldHover = H(0xFBF8F2), Panel = H(0xF7F4EE),
            Border = K(30), Edge = K(32), EdgeHover = K(56), HostEdge = K(30), NumEdge = K(40), NumDivider = K(24), Hairline = K(22), Thumb = K(80),
            Text = H(0x1E1B18), Sub = H(0x5A534A), Dim = H(0x736A5F),
            Warn = H(0x9D5D00), Red = H(0xB3261E), TopRim = Color.Empty,
        }.Done();

        public static Palette For(ThemeMode m) { return m == ThemeMode.Dark ? Dark : m == ThemeMode.Light ? Light : Oled; }
    }

    /// <summary>
    /// Outfit (SIL Open Font License, src/fonts) loaded from the exe's resources, without installing it.
    /// GDI+ needs it in a PrivateFontCollection (Font objects); GDI needs AddFontMemResourceEx (TextRenderer, menus).
    /// If either half fails on Windows, both families stay null and Fizz uses Segoe UI.
    /// </summary>
    internal static class AppFonts
    {
        public static FontFamily Regular, SemiBold;
        // one collection per file, so each weight is found by its file, not by a family name that differs between systems
        static readonly System.Drawing.Text.PrivateFontCollection[] pfc = { new System.Drawing.Text.PrivateFontCollection(), new System.Drawing.Text.PrivateFontCollection() };

        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern IntPtr AddFontMemResourceEx(IntPtr pb, uint cb, IntPtr pdv, ref uint pcFonts);

        static AppFonts()
        {
            try
            {
                bool windows = Environment.OSVersion.Platform == PlatformID.Win32NT;
                var names = new[] { "Fizz.Outfit-Regular.ttf", "Fizz.Outfit-SemiBold.ttf" };
                for (int i = 0; i < names.Length; i++)
                {
                    string name = names[i];
                    byte[] data;
                    using (var s = typeof(AppFonts).Assembly.GetManifestResourceStream(name))
                    {
                        if (s == null) return;
                        data = new byte[s.Length];
                        int read = 0;
                        while (read < data.Length) { int n = s.Read(data, read, data.Length - read); if (n <= 0) break; read += n; }
                    }
                    // the memory stays allocated for the life of the process (both GDI and GDI+ read from it)
                    IntPtr mem = System.Runtime.InteropServices.Marshal.AllocCoTaskMem(data.Length);
                    System.Runtime.InteropServices.Marshal.Copy(data, 0, mem, data.Length);
                    pfc[i].AddMemoryFont(mem, data.Length);
                    if (windows)
                    {
                        uint count = 0;
                        if (AddFontMemResourceEx(mem, (uint)data.Length, IntPtr.Zero, ref count) == IntPtr.Zero) { Log.Warn("Outfit font: AddFontMemResourceEx failed"); return; }
                    }
                }
                if (pfc[0].Families.Length == 0 || pfc[1].Families.Length == 0) { Log.Warn("Outfit font: not loaded"); return; }
                Regular = pfc[0].Families[0];
                SemiBold = pfc[1].Families[0];
            }
            catch (Exception ex) { Regular = SemiBold = null; Log.Error("Outfit font", ex); }
        }

        /// <summary>Render harness only (Mono can't draw memory fonts in controls): the installed Outfit instead.</summary>
        internal static void UseInstalled(string regular, string semiBold)
        {
            try { Regular = new FontFamily(regular); SemiBold = new FontFamily(semiBold); } catch { }
        }
    }

    /// <summary>
    /// Windows 11 style matte menus: rounded popup corners (DWM), one clean 1px border, 5px inner padding, a gliding hover
    /// pill inset from the edge, a plain accent tick instead of the old square check box, roomier rows.
    /// </summary>
    internal sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkColors()) { RoundedEdges = false; }

        /// <summary>
        /// Call before a menu (and its submenus) first shows: 5px padding all round and, on Windows 11, no classic
        /// rectangular drop shadow (DWM gives rounded popups their own soft shadow; the old one showed as a dark bar).
        /// </summary>
        public static void Prepare(ToolStripDropDown dd)
        {
            if (dd == null) return;
            // Top and bottom room for the rounded corners. Sideways the menu ignores right padding when it sizes itself
            // (arrows got clipped), so the rows keep their own inset instead: see PillInset and ArrowInset.
            var pad = new Padding(1, 6, 1, 6);
            if (dd.Padding != pad) dd.Padding = pad;
            AnimateOpen(dd);
            try { if (Theme.Win11 && dd.DropShadowEnabled) dd.DropShadowEnabled = false; } catch { }
            foreach (ToolStripItem it in dd.Items)
            {
                var mi = it as ToolStripMenuItem;
                if (mi != null && mi.HasDropDownItems)
                {
                    var sub = mi.DropDown;
                    if (sub.Renderer != dd.Renderer) sub.Renderer = dd.Renderer;
                    Prepare(sub);
                }
            }
        }

        /// <summary>The hover pill's gap from each side of a row (px).</summary>
        internal const float PillInset = 5f;
        /// <summary>Submenu arrows end this far from a row's right edge (px).</summary>
        internal const int ArrowInset = 10;

        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ToolStripDropDown, object> animated = new System.Runtime.CompilerServices.ConditionalWeakTable<ToolStripDropDown, object>();

        /// <summary>Open with a short fade and a small upward slide (Smooth UI). Instant when Smooth UI is off.</summary>
        static void AnimateOpen(ToolStripDropDown dd)
        {
            object seen;
            if (animated.TryGetValue(dd, out seen)) return;
            animated.Add(dd, dd);
            dd.Opened += (s, e) =>
            {
                if (!Motion.Enabled || Environment.OSVersion.Platform != PlatformID.Win32NT) return;
                try
                {
                    int top = dd.Top, lift = Math.Max(4, (int)Math.Round(6 * Theme.Zoom));
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    var t = new Timer { Interval = 10 };
                    dd.Opacity = 0.0;
                    dd.Top = top + lift;
                    t.Tick += (s2, e2) =>
                    {
                        float p = OpenProgress(clock.Elapsed.TotalMilliseconds);
                        bool done = p >= 1f || dd.IsDisposed || !dd.Visible;
                        try
                        {
                            if (!dd.IsDisposed)
                            {
                                dd.Opacity = done ? 1.0 : p;
                                dd.Top = top + (int)Math.Round(lift * (1f - p));
                            }
                        }
                        catch { }
                        if (done) { t.Stop(); t.Dispose(); }
                    };
                    dd.Closed += (s3, e3) => { if (t.Enabled) { t.Stop(); t.Dispose(); } try { dd.Opacity = 1.0; } catch { } };
                    t.Start();
                }
                catch { try { dd.Opacity = 1.0; } catch { } }
            };
        }

        /// <summary>Ease-out over 140 ms: 0 at the start, 1 when done.</summary>
        internal static float OpenProgress(double ms)
        {
            double x = Math.Max(0, Math.Min(1, ms / 140.0));
            return (float)(1 - Math.Pow(1 - x, 3));
        }

        [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        /// <summary>Rounded popup corners and a theme-coloured 1px border (Windows 11; ignored on 10).</summary>
        static void RoundPopup(ToolStrip ts)
        {
            if (!(ts is ToolStripDropDown) || !ts.IsHandleCreated || !Theme.Win11) return;
            try
            {
                int round = 2; DwmSetWindowAttribute(ts.Handle, 33, ref round, 4);   // DWMWA_WINDOW_CORNER_PREFERENCE = DWMWCP_ROUND
                int border = Theme.ColorRef(Palette.Over(Theme.Panel, Theme.Border)); DwmSetWindowAttribute(ts.Handle, 34, ref border, 4); // DWMWA_BORDER_COLOR
            }
            catch { }
        }

        /// <summary>Per-menu state for the hover pill that glides from row to row.</summary>
        sealed class Glide { public SpringFloat Y; public ToolStripItem Hot; }
        readonly System.Runtime.CompilerServices.ConditionalWeakTable<ToolStrip, Glide> glides = new System.Runtime.CompilerServices.ConditionalWeakTable<ToolStrip, Glide>();

        Glide GlideFor(ToolStrip strip)
        {
            Glide gl;
            if (glides.TryGetValue(strip, out gl)) return gl;
            gl = new Glide { Y = new SpringFloat(strip, 0, 0.16f) };
            gl.Y.Changed += () => { if (!strip.IsDisposed) strip.Invalidate(); };
            glides.Add(strip, gl);
            return gl;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            RoundPopup(e.ToolStrip);
            using (var b = new SolidBrush(Theme.Panel)) e.Graphics.FillRectangle(b, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            // Windows 11 draws the one thin border around the rounded popup (DWM attribute 34): never a second one
            if (Theme.Win11 && e.ToolStrip is ToolStripDropDown) return;
            if (!(e.ToolStrip is ToolStripDropDown)) return;
            using (var p = new Pen(Theme.Border)) e.Graphics.DrawRectangle(p, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { } // no grey strip down the left

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            var strip = e.ToolStrip;
            if (strip == null) return;
            ToolStripItem hot = null;
            foreach (ToolStripItem it in strip.Items)
                if (it.Selected && it.Enabled && !(it is ToolStripSeparator)) { hot = it; break; }
            var gl = GlideFor(strip);
            if (hot != gl.Hot)
            {
                // the first hover after opening lands at once; after that the pill glides to the new row
                if (hot != null && gl.Hot != null && strip.Visible) gl.Y.SetTarget(hot.Bounds.Y);
                else if (hot != null) gl.Y.Jump(hot.Bounds.Y);
                gl.Hot = hot;
            }
            if (hot == null) return;
            // drawn in this row's coordinates; each row paints its own slice of the pill while it moves.
            // Rows already sit inside the menu's 5px padding, so the pill never touches the outer border.
            var r = new RectangleF(PillInset, gl.Y.Value - e.Item.Bounds.Y + 1.5f, e.Item.Width - 2 * PillInset, hot.Height - 3f);
            if (r.Bottom <= 0 || r.Top >= e.Item.Height) return;
            Ui.Fill(e.Graphics, r, hot.Pressed ? Theme.Selected : Theme.ControlHover, 6);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using (var p = new Pen(Theme.Border)) e.Graphics.DrawLine(p, 8, y, e.Item.Width - 8, y);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            // the exe name shown on the right of the open-apps picker is dimmer than the title
            bool side = e.Item is ToolStripMenuItem && e.Text == ((ToolStripMenuItem)e.Item).ShortcutKeyDisplayString && e.Text != e.Item.Text;
            e.TextColor = !e.Item.Enabled ? Theme.Dim : side ? Theme.Sub : Theme.Text;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            // thin chevron instead of the solid triangle
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = e.ArrowRectangle;
            // keep the chevron inside the row (and the hover pill), clear of the menu's right edge
            int maxRight = e.Item != null ? e.Item.Width - ArrowInset : r.Right;
            if (r.Right > maxRight) r.X -= r.Right - maxRight;
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f, s = Math.Max(3f, r.Height * 0.18f);
            using (var p = new Pen(Theme.Sub, 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLines(p, new[] { new PointF(cx - s / 2, cy - s), new PointF(cx + s / 2, cy), new PointF(cx - s / 2, cy + s) });
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            // just a tick in the accent colour, no box
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = e.ImageRectangle;
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f, k = Math.Max(3.5f, r.Width * 0.26f);
            using (var p = new Pen(Theme.AccentText, Math.Max(1.8f, r.Width / 9f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(p, new[] { new PointF(cx - k, cy + 0.1f * k), new PointF(cx - 0.3f * k, cy + 0.75f * k), new PointF(cx + k, cy - 0.7f * k) });
        }

        sealed class DarkColors : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground { get { return Theme.Panel; } }
            public override Color ImageMarginGradientBegin { get { return Theme.Panel; } }
            public override Color ImageMarginGradientMiddle { get { return Theme.Panel; } }
            public override Color ImageMarginGradientEnd { get { return Theme.Panel; } }
            public override Color MenuBorder { get { return Theme.Border; } }
            public override Color MenuItemBorder { get { return Color.Transparent; } }
            public override Color MenuItemSelected { get { return Theme.ControlHover; } }
            public override Color MenuItemSelectedGradientBegin { get { return Theme.ControlHover; } }
            public override Color MenuItemSelectedGradientEnd { get { return Theme.ControlHover; } }
            public override Color MenuItemPressedGradientBegin { get { return Theme.Selected; } }
            public override Color MenuItemPressedGradientEnd { get { return Theme.Selected; } }
            public override Color SeparatorDark { get { return Theme.Border; } }
            public override Color SeparatorLight { get { return Theme.Border; } }
            public override Color CheckBackground { get { return Color.Transparent; } }
            public override Color CheckSelectedBackground { get { return Color.Transparent; } }
            public override Color CheckPressedBackground { get { return Color.Transparent; } }
        }
    }

    /// <summary>Global hotkeys + the "open settings" message from a second launch. A message-only window.</summary>
    internal sealed class HubWindow : NativeWindow, IDisposable
    {
        public event Action<int> Hotkey;
        public event Action OpenSettingsRequested;
        public event Action ExitRequested;
        readonly int openMsg = Native.RegisterWindowMessage(Program.OpenSettingsMessage);
        readonly int exitMsg = Native.RegisterWindowMessage(Program.ExitMessage);

        public HubWindow()
        {
            CreateHandle(new CreateParams { Caption = Program.HubTitle, Parent = Native.HWND_MESSAGE });
            // let the non-elevated launcher talk to us when we run elevated
            try { Native.ChangeWindowMessageFilterEx(Handle, openMsg, Native.MSGFLT_ALLOW, IntPtr.Zero); } catch { }
            try { Native.ChangeWindowMessageFilterEx(Handle, exitMsg, Native.MSGFLT_ALLOW, IntPtr.Zero); } catch { }
        }

        /// <summary>
        /// Registers "Ctrl+Alt+F" style hotkeys. "None" (Unassigned) just frees the slot. Returns null on success, else a reason.
        /// </summary>
        public string Register(int id, string spec)
        {
            Native.UnregisterHotKey(Handle, id);
            if (HotkeySpec.IsUnassigned(spec)) return null;
            uint mods, vk;
            if (!ParseHotkey(spec, out mods, out vk)) return "can't read \"" + spec + "\"";
            if (!Native.RegisterHotKey(Handle, id, mods | Native.MOD_NOREPEAT, vk)) return spec + " is already used by another app";
            return null;
        }

        /// <summary>
        /// 1.3.0 strings ("Ctrl+Alt+F", "ctrl + shift + f10", "Alt+1") plus 2.0's single F1 to F24. "None" is not a key (false).
        /// </summary>
        public static bool ParseHotkey(string spec, out uint mods, out uint vk)
        {
            mods = 0; vk = 0;
            if (string.IsNullOrWhiteSpace(spec) || HotkeySpec.IsUnassigned(spec)) return false;
            Keys combo;
            if (HotkeySpec.TryParse(spec, out combo) && combo != Keys.None) return HotkeySpec.ToNative(combo, out mods, out vk);
            foreach (var raw in spec.Split('+'))
            {
                string p = raw.Trim().ToLowerInvariant();
                if (p == "ctrl" || p == "control") mods |= Native.MOD_CONTROL;
                else if (p == "alt") mods |= Native.MOD_ALT;
                else if (p == "shift") mods |= Native.MOD_SHIFT;
                else if (p == "win") mods |= Native.MOD_WIN;
                else
                {
                    Keys k;
                    if (p.Length == 1 && char.IsDigit(p[0])) p = "D" + p;
                    if (!Enum.TryParse(p, true, out k)) return false;
                    vk = (uint)k;
                }
            }
            return vk != 0 && mods != 0;
        }

        protected override void WndProc(ref Message m)
        {
            try
            {
                if (m.Msg == Native.WM_HOTKEY) { var h = Hotkey; if (h != null) h(m.WParam.ToInt32()); return; }
                if (m.Msg == openMsg) { var o = OpenSettingsRequested; if (o != null) o(); return; }
                if (m.Msg == exitMsg) { var x = ExitRequested; if (x != null) x(); return; }
            }
            catch (Exception ex) { Log.Error("Hub.WndProc", ex); }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            for (int i = 1; i <= 3; i++) Native.UnregisterHotKey(Handle, i);
            DestroyHandle();
        }
    }
}
