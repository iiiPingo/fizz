using System;
using System.Windows.Forms;

namespace Fizz
{
    /// <summary>
    /// Hears Windows ending the session (shut down, restart, sign out). Those messages only reach top-level windows and
    /// the hub is message-only, so this is a hidden top-level window: it agrees at once, then tells Fizz to leave.
    /// Windows sends these to an elevated Fizz too.
    /// </summary>
    internal sealed class SessionEndWindow : NativeWindow, IDisposable
    {
        const int WM_QUERYENDSESSION = 0x0011, WM_ENDSESSION = 0x0016;
        public event Action Ending;

        public SessionEndWindow()
        {
            // WS_POPUP, never shown; a tool window so it never reaches the taskbar or Alt+Tab
            CreateHandle(new CreateParams { Caption = "Fizz", Style = unchecked((int)0x80000000), ExStyle = 0x80 });
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_QUERYENDSESSION) { m.Result = (IntPtr)1; return; }
            if (m.Msg == WM_ENDSESSION)
            {
                // wParam 0: the shutdown was called off, stay
                if (m.WParam != IntPtr.Zero)
                    try { var h = Ending; if (h != null) h(); } catch (Exception ex) { Log.Error("SessionEnd", ex); }
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
        }

        public void Dispose() { if (Handle != IntPtr.Zero) DestroyHandle(); }
    }
}
