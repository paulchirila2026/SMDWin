using System;

namespace SMDWin.Services
{
    /// <summary>Colour zone of the charge level: below 20 % critical, below 50 % attention, otherwise fine.</summary>
    public enum BatteryZone { Ok, Warn, Crit }

    /// <summary>The numbers behind the drawn battery: its zone, how much is filled and the part that breathes while it charges.</summary>
    public static class BatteryLevel
    {
        /// <summary>The settings key of the default drawing (a solid level inside the battery outline).</summary>
        public const string Style = "Level";

        /// <summary>true for the default drawing, for nothing saved and for the block drawings of older versions.</summary>
        public static bool IsLevelStyle(string? style) => string.IsNullOrEmpty(style) || style == Style || style.StartsWith("Block", StringComparison.Ordinal);

        public static BatteryZone ZoneOf(double percent)
            => percent < 20 ? BatteryZone.Crit : percent < 50 ? BatteryZone.Warn : BatteryZone.Ok;

        /// <summary>The filled part (0–1) and where the breathing part ends while the battery charges (equal to the fill when it does not).</summary>
        public static (double Fill, double ChargeTo) Parts(double percent, bool charging)
        {
            double f = Math.Clamp(double.IsNaN(percent) ? 0 : percent, 0, 100) / 100.0;
            return (f, charging && f < 1 ? Math.Min(1, f + 0.12) : f);
        }

        /// <summary>Duration of one breath of the charging part.</summary>
        public const double PulseSeconds = 1.4;

        /// <summary>Opacity of the charging part at the given phase (0–1): rises and falls smoothly, with no jump at the end.</summary>
        public static double PulseOpacity(double phase)
        {
            phase -= Math.Floor(phase);
            return 0.15 + 0.5 * (0.5 - 0.5 * Math.Cos(2 * Math.PI * phase));
        }
    }
}
