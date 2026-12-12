using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.ComponentModel;
using System.Windows.Forms;

namespace Fizz.Tests
{
    /// <summary>
    /// Offscreen pictures of the settings window (Linux harness: xvfb-run mono FizzTests.exe --render DIR).
    /// Every page in each theme, a few zoom levels, the tray menu. Settings and logs go to a throwaway folder.
    /// </summary>
    static class Render
    {
        static void Settle(int n = 6) { for (int i = 0; i < n; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(30); } }

        static void Shot(Form w, string path)
        {
            w.Activate(); w.Refresh(); Settle();
            if (Environment.GetEnvironmentVariable("FIZZ_DRAW_SHOT") == "1")
            {
                using (var b = new Bitmap(w.ClientSize.Width, w.ClientSize.Height)) { Compose(w, b); b.Save(path, ImageFormat.Png); }
                return;
            }
            var cp = w.PointToScreen(Point.Empty);
            using (var b = new Bitmap(w.ClientSize.Width, w.ClientSize.Height))
            {
                using (var g = Graphics.FromImage(b)) g.CopyFromScreen(cp, Point.Empty, b.Size);
                b.Save(path, ImageFormat.Png);
            }
        }

        // the window drawn by hand, control by control (each one's own background and paint), into one picture
        static void Compose(Control root, Bitmap b)
        {
            var onPaint = typeof(Control).GetMethod("OnPaint", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var onBack = typeof(Control).GetMethod("OnPaintBackground", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            using (var g = Graphics.FromImage(b))
            {
                Action<Control, Point, Rectangle> walk = null;
                walk = (c, at, clip) =>
                {
                    if (!c.Visible || c.Width <= 0 || c.Height <= 0) return;
                    var r = Rectangle.Intersect(clip, new Rectangle(at, c.Size));
                    if (r.Width <= 0 || r.Height <= 0) return;
                    using (var cb = new Bitmap(c.Width, c.Height))
                    {
                        using (var cg = Graphics.FromImage(cb))
                        {
                            var a = new PaintEventArgs(cg, new Rectangle(0, 0, c.Width, c.Height));
                            if (c is TextBoxBase || c is ListBox && !(c.GetType().Assembly == typeof(Theme).Assembly && ((ListBox)c).DrawMode != DrawMode.Normal))
                                c.DrawToBitmap(cb, new Rectangle(0, 0, c.Width, c.Height));
                            else
                                foreach (var m in new[] { onBack, onPaint }) try { m.Invoke(c, new object[] { a }); } catch { }
                            if (c is ListBox && ((ListBox)c).DrawMode != DrawMode.Normal)
                            {
                                var lb = (ListBox)c;
                                var onDraw = typeof(ListBox).GetMethod("OnDrawItem", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                                for (int i = lb.TopIndex; i < lb.Items.Count; i++)
                                {
                                    var ir = lb.GetItemRectangle(i);
                                    if (ir.Top > lb.Height) break;
                                    try { onDraw.Invoke(lb, new object[] { new DrawItemEventArgs(cg, lb.Font, ir, i, DrawItemState.None) }); } catch { }
                                }
                            }
                        }
                        var st = g.Save();
                        g.SetClip(r);
                        g.DrawImage(cb, at.X, at.Y, c.Width, c.Height);
                        g.Restore(st);
                    }
                    for (int i = c.Controls.Count - 1; i >= 0; i--) { var k = c.Controls[i]; walk(k, new Point(at.X + k.Left, at.Y + k.Top), r); }
                };
                walk(root, Point.Empty, new Rectangle(Point.Empty, b.Size));
            }
        }

        // paints every control by hand into a bitmap and prints any error (Mono hides paint errors)
        static void PaintCheck(Control root)
        {
            var onPaint = typeof(Control).GetMethod("OnPaint", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var onBack = typeof(Control).GetMethod("OnPaintBackground", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var seen = new System.Collections.Generic.HashSet<string>();
            Action<Control> walk = null;
            walk = c =>
            {
                if (c.Width > 0 && c.Height > 0)
                    using (var b = new Bitmap(c.Width, c.Height)) using (var g = Graphics.FromImage(b))
                    {
                        var a = new PaintEventArgs(g, new Rectangle(0, 0, c.Width, c.Height));
                        foreach (var m in new[] { onBack, onPaint })
                            try { m.Invoke(c, new object[] { a }); }
                            catch (Exception ex) { var e = ex.InnerException ?? ex; if (seen.Add(c.GetType().Name + e.GetType().Name)) Console.WriteLine("PAINT " + c.GetType().Name + "." + m.Name + ": " + e); }
                        if (seen.Add("save" + c.GetType().Name)) b.Save(Path.Combine(Path.GetTempPath(), "pc-" + c.GetType().Name + ".png"));
                    }
                foreach (Control k in c.Controls) walk(k);
            };
            walk(root);
            Console.WriteLine("paint check done");
        }

        public static int Run(string outDir, string only)
        {
            Directory.CreateDirectory(outDir);
            Log.DirOverride = Path.Combine(Path.GetTempPath(), "fizz-render-" + System.Diagnostics.Process.GetCurrentProcess().Id);
            Directory.CreateDirectory(Log.DirOverride);
            AppFonts.UseInstalled("Outfit", "Outfit SemiBold");
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            // paint errors would leave blank controls in the pictures: print each kind once
            var seen = new System.Collections.Generic.HashSet<string>();
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => { string k = e.Exception.GetType().Name + e.Exception.StackTrace; if (seen.Add(k)) Console.WriteLine("PAINT ERROR: " + e.Exception); };
            // the real FizzApp starts sensors, hotkeys and a hidden window (Windows only): a bare one with just settings
            var app = (FizzApp)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(FizzApp));
            app.Settings = FizzSettings.CreateDefault();
            Action<string, object> set = (n, v) => typeof(FizzApp).GetField(n, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic).SetValue(app, v);
            var frames = new FrameStats();
            set("Frames", frames);
            set("HotkeySlotProblems", new string[3]);
            var store = new SessionStore(Path.Combine(Log.DirOverride, "sessions"));
            set("SessionStore", store);
            set("recorder", new SessionRecorder(store));
            try { set("PresentMon", new PresentMonService(frames)); } catch { }
            foreach (var fi in typeof(FizzApp).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
            {
                if (fi.GetValue(app) != null || fi.FieldType.IsValueType || fi.FieldType == typeof(string) || fi.IsInitOnly && fi.FieldType.IsArray) continue;
                var ctor = fi.FieldType.GetConstructor(Type.EmptyTypes);
                if (ctor == null || typeof(Control).IsAssignableFrom(fi.FieldType) || typeof(Component).IsAssignableFrom(fi.FieldType) && fi.FieldType != typeof(System.Windows.Forms.Timer)) continue;
                try { fi.SetValue(app, ctor.Invoke(null)); } catch { }
            }
            app.Settings.SidebarCollapsed = false;
            var themes = new[] { ThemeMode.Dark, ThemeMode.Oled, ThemeMode.Light };
            foreach (var m in themes)
            {
                string tag = m == ThemeMode.Dark ? "" : "t-" + Theme.ModeName(m).ToLowerInvariant() + "-";
                if (only != null && only != "all" && only != Theme.ModeName(m).ToLowerInvariant()) continue;
                Theme.SetMode(m);
                var f = new SettingsForm(app, "Stats") { StartPosition = FormStartPosition.Manual, Location = new Point(0, 0), Size = new Size(960, 700) };
                f.Show(); Settle(10);
                if (Environment.GetEnvironmentVariable("FIZZ_PAINT_CHECK") == "1") PaintCheck(f);
                for (int i = 0; i < SettingsForm.PageNames.Length; i++)
                {
                    if (m != ThemeMode.Dark && i > 0 && SettingsForm.PageNames[i] != "Appearance" && SettingsForm.PageNames[i] != "Overlay") continue;
                    f.GoTo(SettingsForm.PageNames[i]); Settle(10);
                    Shot(f, Path.Combine(outDir, tag + (i + 1) + "-" + SettingsForm.PageNames[i].ToLowerInvariant() + ".png"));
                }
                // the other windows: colour picker, update, sensor picker, running app picker
                var dialogs = new System.Collections.Generic.List<KeyValuePair<string, Func<Form>>>
                {
                    new KeyValuePair<string, Func<Form>>("colour", () => new ColorPickerForm(Theme.Accent)),
                    new KeyValuePair<string, Func<Form>>("update", () => new UpdateDialog(new ReleaseInfo { Tag = "v2.1.0", Name = "Fizz 2.1.0", Body = "## What's new\n- A premium look: a gradient page with glass cards\n- Themes follow Minibar's Apply to all\n- Sharper icons at every scale", ZipSize = 3400000 }, new Version(2, 0, 4))),
                    new KeyValuePair<string, Func<Form>>("sensors", () => new SensorPickerForm(app)),
                    new KeyValuePair<string, Func<Form>>("apps", () => (Form)Activator.CreateInstance(typeof(RunningAppPicker), System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public, null, new object[] { 1f, new string[0], (Action<string>)(x => { }) }, null)),
                };
                foreach (var d in dialogs)
                {
                    try
                    {
                        var w = d.Value();
                        w.StartPosition = FormStartPosition.Manual; w.Location = new Point(1000, 0);
                        w.Show(); Settle(10);
                        Shot(w, Path.Combine(outDir, tag + "dialog-" + d.Key + ".png"));
                        w.Close(); w.Dispose(); Settle();
                    }
                    catch (Exception ex) { Console.WriteLine("dialog " + d.Key + ": " + (ex.InnerException ?? ex).Message); }
                }
                f.Close(); f.Dispose(); Settle();
            }
            if (only == null || only == "all" || only == "zoom")
            {
                Theme.SetMode(ThemeMode.Dark);
                foreach (int z in new[] { 80, 125, 150 })
                {
                    Theme.SetZoom(z);
                    var f = new SettingsForm(app, "Overlay") { StartPosition = FormStartPosition.Manual, Location = new Point(0, 0), Size = new Size(1100, 760) };
                    f.Show(); Settle(10);
                    Shot(f, Path.Combine(outDir, "z" + z + "-overlay.png"));
                    f.GoTo("Appearance"); Settle(10);
                    Shot(f, Path.Combine(outDir, "z" + z + "-appearance.png"));
                    f.Close(); f.Dispose(); Settle();
                }
                Theme.SetZoom(100);
            }
            Environment.Exit(0);
            return 0;
        }
    }
}
