using System;
using System.Collections.Generic;

namespace SMDWin.Services
{
    /// <summary>The numbers behind the dials and bars, without any drawing (so they can be tested).</summary>
    public static class DialMath
    {
        /// <summary>How strongly the far end is tinted (Paul chose 25 % of three previews: visible, not loud).</summary>
        public const double TipStrength = 0.7;

        /// <summary>
        /// How much of the tip colour is mixed in at a position of the filled part (0 = its start, 1 = its end). The first third
        /// keeps the plain data colour; the tint grows towards the end.
        /// </summary>
        public static double TipAmount(double position)
        {
            double t = double.IsFinite(position) ? Math.Clamp(position, 0, 1) : 0;
            return t <= 0.35 ? 0 : TipStrength * Math.Pow((t - 0.35) / 0.65, 1.6);
        }

        /// <summary>
        /// How many divisions the outer scale has at a radius: every 2 % on a large dial, every 5 % on a medium one, every 10 % on a
        /// small one and none where they would turn into a grey edge. MajorEvery: which of them are the long ones.
        /// </summary>
        public static (int Count, int MajorEvery) Divisions(double radius)
            => radius >= 48 ? (50, 5) : radius >= 36 ? (20, 2) : radius >= 24 ? (10, 1) : (0, 1);
    }

    /// <summary>The highest value of the last <see cref="WindowMs"/> milliseconds — the small mark on the scale of a dial.</summary>
    public sealed class RecentPeak
    {
        private readonly List<(long T, double V)> _items = new();   // decreasing values: only the ones that can still be the maximum
        public long WindowMs { get; }
        public RecentPeak(long windowMs = 60_000) => WindowMs = windowMs;

        public void Add(double value, long nowMs)
        {
            if (!double.IsFinite(value)) return;
            while (_items.Count > 0 && _items[^1].V <= value) _items.RemoveAt(_items.Count - 1);
            _items.Add((nowMs, value));
            Trim(nowMs);
        }

        /// <summary>NaN when there is no reading in the window.</summary>
        public double Max(long nowMs) { Trim(nowMs); return _items.Count == 0 ? double.NaN : _items[0].V; }

        public void Clear() => _items.Clear();

        private void Trim(long nowMs)
        {
            int k = 0;
            while (k < _items.Count && nowMs - _items[k].T > WindowMs) k++;
            if (k > 0) _items.RemoveRange(0, k);
        }
    }
}
