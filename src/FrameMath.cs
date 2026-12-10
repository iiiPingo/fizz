using System;

namespace Fizz
{
    /// <summary>Frame statistics helpers. Callers pass scratch arrays, so nothing here allocates.</summary>
    internal static class FrameMath
    {
        /// <summary>Average FPS of the slowest <paramref name="fraction"/> of frames (0.01 = 1% low, 0.001 = 0.1% low).</summary>
        public static float LowFps(float[] ms, int n, double fraction, float[] scratch)
        {
            if (ms == null || n <= 0 || scratch == null) return float.NaN;
            n = Math.Min(n, Math.Min(ms.Length, scratch.Length));
            Array.Copy(ms, scratch, n);
            Array.Sort(scratch, 0, n);
            int worst = Math.Max(1, (int)(n * fraction));
            if (worst > n) worst = n;
            double sum = 0;
            for (int i = n - worst; i < n; i++) sum += scratch[i];
            return sum > 0 ? (float)(1000.0 * worst / sum) : float.NaN;
        }

        public static float Median(float[] ms, int n, float[] scratch)
        {
            if (ms == null || n <= 0 || scratch == null) return float.NaN;
            n = Math.Min(n, Math.Min(ms.Length, scratch.Length));
            Array.Copy(ms, scratch, n);
            Array.Sort(scratch, 0, n);
            if ((n & 1) == 1) return scratch[n / 2];
            return (scratch[n / 2 - 1] + scratch[n / 2]) / 2f;
        }

        /// <summary>Smoothness = % of frames within 2x the median frametime. Stutters = frames over 2x the median.</summary>
        public static void Smoothness(float[] ms, int n, float[] scratch, out float smoothPct, out int stutters)
        {
            smoothPct = float.NaN; stutters = 0;
            if (ms == null || n <= 0 || scratch == null) return;
            n = Math.Min(n, Math.Min(ms.Length, scratch.Length));
            float m = Median(ms, n, scratch);
            if (float.IsNaN(m)) return;
            float limit = 2f * m;
            for (int i = 0; i < n; i++) if (ms[i] > limit) stutters++;
            smoothPct = 100f * (n - stutters) / n;
        }
    }

    /// <summary>Fixed-size ring of recent frametimes (sparkline, live stats). No allocation after construction.</summary>
    internal sealed class FrametimeRing
    {
        readonly float[] buf;
        int head, count;

        public FrametimeRing(int capacity) { buf = new float[Math.Max(1, capacity)]; }

        public int Count { get { return count; } }
        public int Capacity { get { return buf.Length; } }
        public float Latest { get { return count == 0 ? float.NaN : buf[(head - 1 + buf.Length) % buf.Length]; } }

        public void Add(float ms)
        {
            buf[head] = ms;
            head = (head + 1) % buf.Length;
            if (count < buf.Length) count++;
        }

        /// <summary>Copies oldest first. Returns how many were copied.</summary>
        public int CopyTo(float[] dst)
        {
            if (dst == null) return 0;
            int n = Math.Min(count, dst.Length);
            int start = (head - n + buf.Length) % buf.Length;
            for (int i = 0; i < n; i++) dst[i] = buf[(start + i) % buf.Length];
            return n;
        }

        public float Max()
        {
            if (count == 0) return float.NaN;
            float m = float.MinValue;
            int start = (head - count + buf.Length) % buf.Length;
            for (int i = 0; i < count; i++) { float v = buf[(start + i) % buf.Length]; if (v > m) m = v; }
            return m;
        }

        public void Clear() { head = count = 0; }
    }

    /// <summary>Whole-session frametime histogram: 0.05 ms bins up to 400 ms. Bounded memory however long you play.</summary>
    internal sealed class Histogram
    {
        public const float BinMs = 0.05f;
        public const int Bins = 8000;
        readonly int[] hist = new int[Bins];
        long count;
        double total;
        float max = float.NaN;

        public long Count { get { return count; } }
        public double TotalMs { get { return total; } }
        public float MaxMs { get { return max; } }
        public float AvgFps { get { return count > 0 && total > 0 ? (float)(1000.0 * count / total) : float.NaN; } }

        public void Add(float ms)
        {
            if (float.IsNaN(ms) || float.IsInfinity(ms) || ms < 0) return;
            count++; total += ms;
            if (float.IsNaN(max) || ms > max) max = ms;
            int b = (int)(ms / BinMs);
            if (b >= Bins) b = Bins - 1;
            if (b < 0) b = 0;
            hist[b]++;
        }

        public float LowFps(double fraction)
        {
            if (count == 0) return float.NaN;
            long want = Math.Max(1, (long)(count * fraction)), got = 0;
            double sum = 0;
            for (int i = Bins - 1; i >= 0 && got < want; i--)
            {
                if (hist[i] == 0) continue;
                long take = Math.Min(hist[i], want - got);
                sum += take * (i + 0.5) * BinMs;
                got += take;
            }
            float r = sum > 0 ? (float)(1000.0 * got / sum) : float.NaN;
            float avg = AvgFps;
            if (!float.IsNaN(r) && !float.IsNaN(avg) && r > avg) r = avg;
            return r;
        }

        public float Median()
        {
            if (count == 0) return float.NaN;
            long half = (count + 1) / 2, seen = 0;
            for (int i = 0; i < Bins; i++)
            {
                seen += hist[i];
                if (seen >= half) return (i + 0.5f) * BinMs;
            }
            return (Bins - 0.5f) * BinMs;
        }

        public int CountAbove(float ms)
        {
            if (count == 0) return 0;
            int b = (int)(ms / BinMs);
            if (b < 0) b = 0;
            long n = 0;
            for (int i = b + 1; i < Bins; i++) n += hist[i];
            return (int)Math.Min(int.MaxValue, n);
        }

        public void Clear()
        {
            Array.Clear(hist, 0, Bins);
            count = 0; total = 0; max = float.NaN;
        }
    }
}
