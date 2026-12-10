using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Fizz
{
    /// <summary>Something the shared animation clock moves along.</summary>
    internal interface IAnimated
    {
        Control Owner { get; }
        /// <summary>Advance by <paramref name="dt"/> seconds. Returns true while still moving.</summary>
        bool Step(double dt);
        /// <summary>Jump straight to the end.</summary>
        void Snap();
    }

    /// <summary>
    /// One shared ~120 fps clock for every UI animation. It only runs while something is moving, so it costs
    /// nothing at idle. Smooth UI off (or Windows animations off) snaps everything instantly.
    /// </summary>
    internal static class Motion
    {
        static bool enabled = true;
        static readonly List<IAnimated> active = new List<IAnimated>();
        static IAnimated[] work = new IAnimated[16];
        static Timer timer;
        static bool periodRaised;
        static readonly Stopwatch clock = new Stopwatch();
        static double lastS;

        /// <summary>Smooth UI on and Windows animations on. False snaps every running animation.</summary>
        public static bool Enabled
        {
            get { return enabled; }
            set { enabled = value; if (!value) SnapAll(); }
        }

        /// <summary>Test hook: never start the real timer; drive ticks with <see cref="Advance"/>.</summary>
        public static bool ManualClock;

        public static int ActiveCount { get { return active.Count; } }
        public static bool TimerRunning { get { return timer != null && timer.Enabled; } }

        [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action, uint param, ref int value, uint winIni);
        const uint SPI_GETCLIENTAREAANIMATION = 0x1042;

        /// <summary>Windows' "Animation effects" setting. True if it can't be read.</summary>
        public static bool SystemAnimationsOn()
        {
            try
            {
                if (Environment.OSVersion.Platform != PlatformID.Win32NT) return true;
                int on = 1;
                if (!SystemParametersInfo(SPI_GETCLIENTAREAANIMATION, 0, ref on, 0)) return true;
                return on != 0;
            }
            catch { return true; }
        }

        /// <summary>Start moving <paramref name="a"/> (no-op if it's already moving).</summary>
        public static void Kick(IAnimated a)
        {
            if (a == null) return;
            if (!enabled) { a.Snap(); return; }
            if (!active.Contains(a)) active.Add(a);
            if (!ManualClock) StartTimer();
        }

        public static void SnapAll()
        {
            int n = Fill();
            for (int i = 0; i < n; i++) { try { work[i].Snap(); } catch { } work[i] = null; }
            active.Clear();
            StopTimer();
        }

        /// <summary>Test hook: one tick of <paramref name="dt"/> seconds.</summary>
        public static void Advance(double dt) { Tick(dt, true); }

        static int Fill()
        {
            int n = active.Count;
            if (work.Length < n) work = new IAnimated[Math.Max(n, work.Length * 2)];
            active.CopyTo(work, 0);
            return n;
        }

        static void StartTimer()
        {
            if (timer == null)
            {
                timer = new Timer { Interval = 8 };
                timer.Tick += (s, e) => OnTimer();
            }
            if (timer.Enabled) return;
            if (!periodRaised)
            {
                try { Native.timeBeginPeriod(1); periodRaised = true; } catch { }
            }
            clock.Restart();
            lastS = 0;
            timer.Start();
        }

        static void StopTimer()
        {
            if (timer != null && timer.Enabled) timer.Stop();
            if (periodRaised)
            {
                try { Native.timeEndPeriod(1); } catch { }
                periodRaised = false;
            }
        }

        static void OnTimer()
        {
            double now = clock.Elapsed.TotalSeconds;
            double dt = now - lastS;
            lastS = now;
            if (dt < 0) dt = 0;
            if (dt > 0.05) dt = 0.05;
            Tick(dt, false);
        }

        static void Tick(double dt, bool manual)
        {
            int n = Fill();
            for (int i = 0; i < n; i++)
            {
                var a = work[i];
                work[i] = null;
                bool keep;
                try
                {
                    if (!Showing(a.Owner, manual)) { a.Snap(); keep = false; }
                    else keep = a.Step(dt);
                }
                catch { keep = false; }
                if (!keep) active.Remove(a);
            }
            if (active.Count == 0) StopTimer();
        }

        static bool Showing(Control c, bool manual)
        {
            if (c == null) return true; // no owner (tests, global): always steps
            if (c.IsDisposed || !c.Visible) return false;
            var f = c.FindForm();
            if (f == null || !f.Visible || f.WindowState == FormWindowState.Minimized) return false;
            return true;
        }
    }

    /// <summary>Critically damped spring: glides to its target with no overshoot, re-targetable mid-flight.</summary>
    internal sealed class SpringFloat : IAnimated
    {
        readonly Control owner;
        readonly float omega;
        float value, target, velocity;

        public event Action Changed;

        /// <param name="response">Roughly how long a move takes, in seconds.</param>
        public SpringFloat(Control owner, float value, float response = 0.18f)
        {
            this.owner = owner;
            this.value = target = value;
            if (response < 0.02f) response = 0.02f;
            omega = 11f / response; // critically damped: visually there by ~0.5x response, exactly settled within ~1.5x
        }

        public Control Owner { get { return owner; } }
        public float Value { get { return value; } }
        public float Target { get { return target; } }
        public float Velocity { get { return velocity; } }
        public bool Active { get; private set; }

        public void SetTarget(float t)
        {
            if (t == target && !Active && value == t) return;
            target = t;
            if (!Motion.Enabled) { Snap(); return; }
            if (value == target && velocity == 0) return;
            Active = true;
            Motion.Kick(this);
        }

        /// <summary>Move straight to <paramref name="v"/> with no animation.</summary>
        public void Jump(float v)
        {
            bool changed = value != v;
            value = target = v; velocity = 0; Active = false;
            if (changed) Raise();
        }

        public void Snap()
        {
            bool changed = value != target;
            value = target; velocity = 0; Active = false;
            if (changed) Raise();
        }

        public bool Step(double dt)
        {
            if (!Active) return false;
            float before = value;
            double left = dt;
            const double maxStep = 1.0 / 240.0;
            float w2 = omega * omega, damp = 2f * omega;
            while (left > 1e-9)
            {
                float h = (float)Math.Min(left, maxStep);
                float acc = w2 * (target - value) - damp * velocity;
                velocity += acc * h;
                value += velocity * h;
                left -= h;
            }
            if (Math.Abs(value - target) < 0.01f && Math.Abs(velocity) < 0.05f)
            {
                value = target; velocity = 0; Active = false;
            }
            if (value != before) Raise();
            return Active;
        }

        void Raise() { var c = Changed; if (c != null) c(); }
    }

    /// <summary>Fixed-length ease from the current value to a target (default quintic ease-out).</summary>
    internal sealed class TweenFloat : IAnimated
    {
        readonly Control owner;
        readonly Func<float, float> ease;
        double duration, elapsed;
        float from, value, target;

        public event Action Changed;

        public TweenFloat(Control owner, float value, double durationMs = 180, Func<float, float> ease = null)
        {
            this.owner = owner;
            this.value = target = from = value;
            duration = Math.Max(1, durationMs) / 1000.0;
            this.ease = ease ?? QuinticOut;
        }

        public Control Owner { get { return owner; } }
        public float Value { get { return value; } }
        public float Target { get { return target; } }
        public bool Active { get; private set; }

        public void Start(float to) { Start(to, duration * 1000.0); }

        public void Start(float to, double durationMs)
        {
            duration = Math.Max(1, durationMs) / 1000.0;
            from = value; target = to; elapsed = 0;
            if (!Motion.Enabled) { Snap(); return; }
            if (from == to) { Active = false; return; }
            Active = true;
            Motion.Kick(this);
        }

        public void Snap()
        {
            bool changed = value != target;
            value = target; Active = false; elapsed = duration;
            if (changed) Raise();
        }

        public bool Step(double dt)
        {
            if (!Active) return false;
            elapsed += dt;
            float before = value;
            if (elapsed >= duration) { value = target; Active = false; }
            else value = from + (target - from) * ease((float)(elapsed / duration));
            if (value != before) Raise();
            return Active;
        }

        public static float QuinticOut(float t)
        {
            t = Clamp01(t);
            float u = 1 - t;
            return 1 - u * u * u * u * u;
        }

        public static float CubicOut(float t)
        {
            t = Clamp01(t);
            float u = 1 - t;
            return 1 - u * u * u;
        }

        static float Clamp01(float t) { return t < 0 ? 0 : t > 1 ? 1 : t; }

        void Raise() { var c = Changed; if (c != null) c(); }
    }
}
