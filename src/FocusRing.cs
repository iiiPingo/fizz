using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Fizz
{
    /// <summary>
    /// Focus rings only while someone is using the keyboard (shared fix for all the drink apps). Windows and WinForms give
    /// focus on their own (a window shown or activated, a page hidden), so a ring drawn from Focused alone showed up "at
    /// random". Rings turn on after Tab or an arrow key (not with Alt or Win held) and off at any mouse click.
    /// </summary>
    internal static class FocusRing
    {
        public static bool Keyboard { get; private set; }
        public static bool Show(Control c) { return Keyboard && c != null && c.Focused; }
        public static void SetForTest(bool keyboard) { Keyboard = keyboard; }
        static bool installed;

        public static void Install() { if (installed) return; installed = true; Application.AddMessageFilter(new Filter()); }

        public static void Saw(int msg, Keys key, bool altOrWin = false)
        {
            const int WM_KEYDOWN = 0x0100;
            if (msg == WM_KEYDOWN)
            {
                if (altOrWin) return;
                if (key == Keys.Tab || key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down) Set(true);
            }
            else if (msg == 0x0201 || msg == 0x0204 || msg == 0x0207 || msg == 0x020B
                  || msg == 0x00A1 || msg == 0x00A4 || msg == 0x00A7 || msg == 0x00AB) Set(false);
        }

        static void Set(bool keyboard)
        {
            if (Keyboard == keyboard) return;
            Keyboard = keyboard;
            try { var c = Control.FromHandle(GetFocus()); if (c != null) c.Invalidate(); } catch { }
        }

        [DllImport("user32.dll")] static extern IntPtr GetFocus();
        [DllImport("user32.dll")] static extern short GetKeyState(int key);
        static bool AltOrWin() { try { return GetKeyState(0x12) < 0 || GetKeyState(0x5B) < 0 || GetKeyState(0x5C) < 0; } catch { return false; } }

        sealed class Filter : IMessageFilter
        {
            public bool PreFilterMessage(ref Message m)
            {
                try { if (m.Msg == 0x0100) Saw(m.Msg, (Keys)((long)m.WParam & 0xFFFF), AltOrWin()); else Saw(m.Msg, Keys.None); } catch { }
                return false;
            }
        }
    }
}
