using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Fizz
{
    internal enum HealthState { Ready, NotInstalled, Blocked }

    /// <summary>Plain-English status for the two sensor helpers Fizz relies on.</summary>
    internal static class SensorHealth
    {
        public static HealthState PawnIo(bool installed, bool elevated, bool cpuTempReading, string antiCheat)
        {
            if (!installed) return HealthState.NotInstalled;
            if (!elevated || antiCheat != null || !cpuTempReading) return HealthState.Blocked;
            return HealthState.Ready;
        }

        public static HealthState PresentMon(bool exePresent, bool elevated, bool running, string problem)
        {
            if (!exePresent) return HealthState.NotInstalled;
            if (!elevated || (problem != null && !running)) return HealthState.Blocked;
            return HealthState.Ready;
        }

        public static string PawnIoText(HealthState s, bool elevated, string antiCheat)
        {
            switch (s)
            {
                case HealthState.Ready: return "Ready. CPU temps are working.";
                case HealthState.NotInstalled: return "Not installed. Click Install to add the PawnIO driver.";
            }
            if (!elevated) return "Fizz isn't running as admin, so CPU temps are off.";
            if (antiCheat != null) return "Blocked by " + antiCheat + " anti-cheat. CPU temps come back after you close it.";
            return "Installed, but no CPU temp yet. Click Repair to reload the sensors.";
        }

        public static string PresentMonText(HealthState s, bool elevated)
        {
            switch (s)
            {
                case HealthState.Ready: return "Ready. FPS and frametimes are working.";
                case HealthState.NotInstalled: return "PresentMon is missing from the tools folder. Reinstall Fizz to get it back.";
            }
            if (!elevated) return "Fizz isn't running as admin, so FPS is off.";
            return "PresentMon stopped. Click Repair to restart it.";
        }

        static readonly string[][] AntiCheats =
        {
            new[] { "FACEIT", "faceit", "faceitservice", "faceitclient" },
            new[] { "Riot Vanguard", "vgc", "vgtray" },
            new[] { "EA Javelin", "eaanticheat.gameservice" },
        };

        public static string DetectAntiCheat(IEnumerable<string> processNames)
        {
            if (processNames == null) return null;
            foreach (var raw in processNames)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                string n = raw.Trim().ToLowerInvariant();
                if (n.EndsWith(".exe")) n = n.Substring(0, n.Length - 4);
                foreach (var ac in AntiCheats)
                    for (int i = 1; i < ac.Length; i++)
                        if (n == ac[i]) return ac[0];
                if (n.StartsWith("esea")) return "ESEA";
            }
            return null;
        }

        public static string DetectAntiCheatNow()
        {
            try
            {
                var names = new List<string>();
                foreach (var p in Process.GetProcesses())
                {
                    try { names.Add(p.ProcessName); } catch { }
                    finally { p.Dispose(); }
                }
                return DetectAntiCheat(names);
            }
            catch { return null; }
        }
    }

    /// <summary>A card with a status dot, a short note and a one-click fix for PawnIO and PresentMon.</summary>
    internal sealed class SensorHealthCard : Control
    {
        public event Action PawnIoAction;
        public event Action PresentMonAction;

        HealthState pawn = HealthState.Ready, pm = HealthState.Ready;
        string pawnText = "", pmText = "";
        readonly RoundButton pawnBtn, pmBtn;
        float scale = 1f;
        Font titleFont, nameFont;
        bool hasState;

        public new float Scale
        {
            get { return scale; }
            set { scale = value > 0 ? value : 1f; Relayout(); }
        }

        public SensorHealthCard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            pawnBtn = new RoundButton { ForeColor = Theme.Text, BackColor = Theme.ControlBg, Visible = false };
            pmBtn = new RoundButton { ForeColor = Theme.Text, BackColor = Theme.ControlBg, Visible = false };
            pawnBtn.Click += (s, e) => { var a = PawnIoAction; if (a != null) a(); };
            pmBtn.Click += (s, e) => { var a = PresentMonAction; if (a != null) a(); };
            Controls.Add(pawnBtn);
            Controls.Add(pmBtn);
            Height = 160;
        }

        int S(float v) { return (int)Math.Round(v * scale); }

        public void SetState(HealthState pawn, string pawnText, HealthState pm, string pmText)
        {
            bool changed = !hasState || pawn != this.pawn || pm != this.pm || pawnText != this.pawnText || pmText != this.pmText;
            hasState = true;
            if (!changed) return;
            this.pawn = pawn; this.pawnText = pawnText ?? "";
            this.pm = pm; this.pmText = pmText ?? "";
            Relayout();
            Invalidate();
        }

        static string ButtonText(HealthState s) { return s == HealthState.NotInstalled ? "Install" : s == HealthState.Blocked ? "Repair" : ""; }

        int RowTop(int row) { return S(44) + row * S(58); }

        void Relayout()
        {
            Height = S(44) + 2 * S(58) + S(8);
            int bw = S(84), bh = S(30);
            foreach (var pair in new[] { Tuple.Create(pawnBtn, pawn, 0), Tuple.Create(pmBtn, pm, 1) })
            {
                var b = pair.Item1;
                b.Font = Font;
                b.Text = ButtonText(pair.Item2);
                b.Visible = pair.Item2 != HealthState.Ready;
                b.SetBounds(Width - S(16) - bw, RowTop(pair.Item3) + (S(50) - bh) / 2, bw, bh);
            }
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); if (pawnBtn != null) Relayout(); }
        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); FreeFonts(); if (pawnBtn != null) Relayout(); }

        void FreeFonts()
        {
            if (titleFont != null) { titleFont.Dispose(); titleFont = null; }
            if (nameFont != null) { nameFont.Dispose(); nameFont = null; }
        }

        static Color Dot(HealthState s)
        {
            return s == HealthState.Ready ? Color.FromArgb(0x5F, 0xD0, 0x68) : s == HealthState.Blocked ? Theme.Warn : Theme.Red;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var bg = new SolidBrush(Parent != null ? Parent.BackColor : Theme.Bg)) g.FillRectangle(bg, ClientRectangle);
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            Surface.Card(g, r, S(10), Theme.Card);
            Ui.Stroke(g, r, Theme.Border, S(10));
            if (titleFont == null) titleFont = Theme.UiSemi(Font.SizeInPoints * 1.05f);
            if (nameFont == null) nameFont = Theme.UiSemi(Font.SizeInPoints);
            TextRenderer.DrawText(g, "Sensor health", titleFont, new Rectangle(S(16), S(12), Width - S(32), S(24)), Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            DrawRow(g, 0, "CPU temps (PawnIO)", pawn, pawnText, pawnBtn.Visible);
            DrawRow(g, 1, "FPS and frametimes (PresentMon)", pm, pmText, pmBtn.Visible);
        }

        void DrawRow(Graphics g, int row, string name, HealthState s, string text, bool hasButton)
        {
            int y = RowTop(row);
            float d = S(10);
            using (var b = new SolidBrush(Dot(s))) g.FillEllipse(b, S(16), y + S(6), d, d);
            int tx = S(36), tw = Width - tx - S(16) - (hasButton ? S(84) + S(12) : 0);
            TextRenderer.DrawText(g, name, nameFont, new Rectangle(tx, y, tw, S(22)), Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, text, Font, new Rectangle(tx, y + S(22), tw, S(34)), Theme.Sub,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) FreeFonts();
            base.Dispose(disposing);
        }
    }
}
