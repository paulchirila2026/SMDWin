using System;

namespace SMDWin.Services
{
    /// <summary>
    /// The timing of the "test running" lamp in the sidebar. Each frame depends only on the phase (0–1), taken from the clock:
    /// a late tick never leaves the lamp stuck.
    /// </summary>
    public static class TaskBadgeAnim
    {
        /// <summary>The panel lamp: a thin ring with a core that breathes. The default indicator.</summary>
        public const string Lamp = "Lamp";

        public const double PeriodSeconds = 1.6;

        public static double PhaseAt(long elapsedMs)
        {
            double periodMs = PeriodSeconds * 1000.0, p = elapsedMs % periodMs / periodMs;
            return p < 0 ? p + 1 : p;
        }

        /// <summary>The light of the core (0.3–1): rises and falls smoothly, with no jump when the cycle restarts.</summary>
        public static double Glow(double phase)
        {
            phase -= Math.Floor(phase);
            return 0.3 + 0.7 * (0.5 + 0.5 * Math.Cos(2 * Math.PI * phase));
        }
    }
}
