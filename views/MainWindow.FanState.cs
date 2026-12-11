using System;
using System.Collections.Generic;

namespace SMDWin.Views
{
    public partial class MainWindow
    {
        private readonly Dictionary<string, System.Windows.Controls.TextBlock> _fanNoteRefs = new();

        /// <summary>
        /// What a fan is doing, in words, next to its name:
        /// • spinning: how hard it is driven ("45 %"), when the chip reports it;
        /// • 0 RPM while driven at 60 % or more: "Not spinning" in red — the fan is blocked or dead (a real fault);
        /// • a graphics card at 0 RPM while cool: its normal zero-RPM mode;
        /// • otherwise 0 RPM only means no speed signal (empty header, fans on a hub where one reports, a fan without the
        ///   speed wire) — not an error.
        /// </summary>
        private static (string Text, string Tip, string BrushKey) FanState(string name, float rpm, float? duty, float? gpuTemp)
        {
            bool gpu = name.Contains("GPU", StringComparison.OrdinalIgnoreCase) || name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase)
                       || name.Contains("Radeon", StringComparison.OrdinalIgnoreCase);
            if (rpm > 0)
                return duty is float d ? ($"{d:F0} %", PT("Driven at {0} % of its speed", d.ToString("F0")), "TextSecondaryBrush") : ("", "", "TextSecondaryBrush");
            if (duty is float dd && dd >= 60)
                return (PT("Not spinning"), PT("Driven at {0} % but turning at 0 RPM — the fan is blocked or broken", dd.ToString("F0")), "StatusProblemBrush");
            if (gpu && (gpuTemp is null || gpuTemp < 60))
                return (PT("Stopped (zero-RPM mode)"), PT("The graphics card stops its fans while it is cool — normal"), "TextSecondaryBrush");
            return (PT("Stopped"), PT("No speed signal: an empty fan header, fans on a hub (only one reports) or a fan without the speed wire — not an error"), "TextSecondaryBrush");
        }
    }
}
