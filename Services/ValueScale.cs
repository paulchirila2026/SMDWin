using System;

namespace SMDWin.Services
{
    /// <summary>What a colour stands for with the Spectrum style.</summary>
    public enum ScaleKind
    {
        /// <summary>How busy or how full (0–100 %): sky → blue → violet. No red: 100 % is not a fault.</summary>
        Load,
        /// <summary>Temperature in °C: cold blue → green → amber → red at 100.</summary>
        Heat,
        /// <summary>Response time in ms: green → amber at 60 → red at 150.</summary>
        Latency,
    }

    /// <summary>The three colour scales of the Spectrum style: the colour of a value is the same on every chart and dial.</summary>
    public static class ValueScale
    {
        private static readonly (double At, uint Rgb)[] LoadDark = { (0, 0x45C1F0), (50, 0x5F8DFF), (100, 0xC07BFF) };
        private static readonly (double At, uint Rgb)[] LoadLight = { (0, 0x1F86C9), (50, 0x3F63D8), (100, 0x8A3FD0) };
        private static readonly (double At, uint Rgb)[] HeatDark = { (0, 0x4AA8FF), (45, 0x2FC6C2), (62, 0x79CF5A), (78, 0xF2C03D), (90, 0xFF8A3C), (100, 0xFF4D5E) };
        private static readonly (double At, uint Rgb)[] HeatLight = { (0, 0x2F7FD6), (45, 0x0F8F94), (62, 0x3B8A2E), (78, 0xB57A00), (90, 0xD4541A), (100, 0xCF2338) };
        private static readonly (double At, uint Rgb)[] LatDark = { (0, 0x3FD0A4), (60, 0xF2C03D), (150, 0xFF4D5E) };
        private static readonly (double At, uint Rgb)[] LatLight = { (0, 0x0F8A6A), (60, 0xB57A00), (150, 0xCF2338) };

        /// <summary>The points of a scale: value → colour (0xRRGGBB), in increasing order.</summary>
        public static (double At, uint Rgb)[] Stops(ScaleKind kind, bool light) => kind switch
        {
            ScaleKind.Heat => light ? HeatLight : HeatDark,
            ScaleKind.Latency => light ? LatLight : LatDark,
            _ => light ? LoadLight : LoadDark,
        };

        /// <summary>The colour of a value (0xRRGGBB); values outside the scale take the colour of its end.</summary>
        public static uint ColorAt(ScaleKind kind, double value, bool light)
        {
            var s = Stops(kind, light);
            if (!(value > s[0].At)) return s[0].Rgb;   // also NaN
            for (int i = 1; i < s.Length; i++)
            {
                if (value > s[i].At) continue;
                double t = (value - s[i - 1].At) / (s[i].At - s[i - 1].At);
                uint a = s[i - 1].Rgb, b = s[i].Rgb, c = 0;
                for (int k = 16; k >= 0; k -= 8)
                {
                    double x = (a >> k) & 0xFF, y = (b >> k) & 0xFF;
                    c |= (uint)Math.Round(x + (y - x) * t) << k;
                }
                return c;
            }
            return s[^1].Rgb;
        }
    }

    /// <summary>The time division of a chart, as on an oscilloscope: how many seconds one column of the grid stands for.</summary>
    public static class ChartTime
    {
        private static readonly int[] Steps = { 1, 2, 5, 10, 15, 30, 60, 120, 180, 300, 600, 900, 1800 };

        /// <summary>The number of columns and the seconds of one column for a chart of this length and width; (0, 0) when no round
        /// step divides the time evenly.</summary>
        public static (int Columns, int Seconds) Division(int seconds, double width)
        {
            if (seconds < 5) return (0, 0);
            int most = Math.Clamp((int)(width / 38), 3, 12);
            foreach (int s in Steps)
                if (seconds % s == 0 && seconds / s <= most && seconds / s >= 2) return (seconds / s, s);
            return (0, 0);
        }

        /// <summary>"10 s/div", "5 min/div" — the notation of measuring instruments, the same in every language.</summary>
        public static string Label(int seconds) => seconds >= 60 && seconds % 60 == 0 ? $"{seconds / 60} min/div" : $"{seconds} s/div";
    }
}
