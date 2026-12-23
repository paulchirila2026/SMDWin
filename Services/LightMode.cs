using System;
using SMDWin.Models;

namespace SMDWin.Services
{
    /// <summary>
    /// The light mode for weak computers (no transparency, no animations, readings every 3 s), decided for each computer. The program often runs
    /// from a stick, and its settings travel with it: the ASUS with 4 GB of 23.12 ran in full mode because the stick had been used on another PC first.
    /// </summary>
    internal static class LightMode
    {
        public static bool IsWeak(int threads, double ramGb) => threads <= 4 || ramGb <= 4.5;

        /// <returns>true when the light mode was switched on now</returns>
        public static bool Apply(AppSettings s, string machine, bool weak, bool onStick)
        {
            // settings from before this was remembered per computer: on an installed copy the choice was already made here
            if (s.LightModeMachine.Length == 0 && s.WeakPcDefaultsApplied && !onStick) { s.LightModeMachine = machine; return false; }
            bool lightElsewhere = s.LightModeMachine.Length > 0 && s.LightModeMachine != machine && s.LightModeBefore.Length > 0;
            s.WeakPcDefaultsApplied = true;
            if (!weak)
            {
                if (lightElsewhere) Restore(s);   // a strong PC after a weak one: back to what was chosen before
                if (s.LightModeMachine.Length == 0) s.LightModeMachine = machine;
                return false;
            }
            if (s.LightModeMachine == machine) return false;   // done here already; what was changed in Settings since then stays
            if (!lightElsewhere) s.LightModeBefore = $"{s.UseMica}|{s.MicaExplicitlyDisabled}|{s.EnableAnimations}|{s.UpdateSpeed}";
            s.LightModeMachine = machine;
            s.UseMica = false; s.MicaExplicitlyDisabled = true; s.EnableAnimations = false;
            if (s.UpdateSpeed is "Normal" or "Fast") s.UpdateSpeed = "Saver";
            return true;
        }

        private static void Restore(AppSettings s)
        {
            string[] p = s.LightModeBefore.Split('|'); s.LightModeBefore = ""; s.LightModeMachine = "";
            if (p.Length != 4) return;
            s.UseMica = p[0] == "True"; s.MicaExplicitlyDisabled = p[1] == "True"; s.EnableAnimations = p[2] == "True"; s.UpdateSpeed = p[3];
        }
    }
}
