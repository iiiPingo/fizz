using System;
using System.Drawing;
using System.Windows.Forms;

namespace Fizz
{
    /// <summary>
    /// Minibar's "Apply theme to all apps": Minibar writes "Theme" and "AppAccent" into settings.json, then broadcasts
    /// the "Minibar.Theme.v1" message. Broadcasts reach only top-level windows (the hub is message-only), so this is a
    /// hidden top-level window that never shows. On the message Fizz re-reads just those two values and rethemes live.
    /// </summary>
    internal sealed class ThemeListener : NativeWindow, IDisposable
    {
        public const string MessageName = "Minibar.Theme.v1";
        public event Action ThemeBroadcast;
        readonly int msg;

        public ThemeListener()
        {
            msg = Native.RegisterWindowMessage(MessageName);
            if (msg == 0) return; // couldn't register: nothing to listen for
            // WS_POPUP, never shown; a tool window so it never reaches the taskbar or Alt+Tab
            CreateHandle(new CreateParams { Caption = "Fizz.ThemeListener", Style = unchecked((int)0x80000000), ExStyle = 0x80 });
            // Fizz may run as admin (frame timing needs it) while Minibar doesn't: let its message through
            try { Native.ChangeWindowMessageFilterEx(Handle, msg, Native.MSGFLT_ALLOW, IntPtr.Zero); } catch { }
        }

        protected override void WndProc(ref Message m)
        {
            if (msg != 0 && m.Msg == msg)
            {
                try { var h = ThemeBroadcast; if (h != null) h(); } catch (Exception ex) { Log.Error("ThemeListener", ex); }
                return;
            }
            base.WndProc(ref m);
        }

        public void Dispose() { if (Handle != IntPtr.Zero) DestroyHandle(); }

        /// <summary>
        /// The theme and accent another app wrote into <paramref name="file"/>, compared with what Fizz holds now.
        /// Only these two values are taken: everything else in memory may be newer than the file. An empty or unreadable
        /// accent means Fizz's own default. True when either differs.
        /// </summary>
        public static bool Outside(FizzSettings now, FizzSettings file, out ThemeMode mode, out Color accent)
        {
            mode = Theme.ParseMode(file.UiTheme);
            if (!FizzSettings.TryColor(file.AppAccent, out accent)) accent = Theme.DefaultAccent;
            Color mine;
            if (!FizzSettings.TryColor(now.AppAccent, out mine)) mine = Theme.DefaultAccent;
            return mode != Theme.ParseMode(now.UiTheme) || accent.ToArgb() != mine.ToArgb();
        }
    }
}
