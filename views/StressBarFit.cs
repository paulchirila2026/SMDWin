namespace SMDWin.Views
{
    /// <summary>
    /// What the test bar in Temp &amp; Stress gives up, in order, when it does not fit on one row. It depends only on widths that stay the same
    /// while a test runs (the Start / Stop button has a reserved width), so the bar cannot change from one second to the next.
    /// </summary>
    internal static class StressBarFit
    {
        public const int Everything = 0, ExtrasInMenu = 1, RangeInMenu = 2, NoLabels = 3;
        private const double Spare = 20;

        /// <param name="plan">the choices and the button, without the labels</param>
        /// <param name="labels">"Test:", "Intensity:", "Stop after:"</param>
        /// <param name="range">the chart interval button</param>
        /// <param name="extras">Reset and PDF</param>
        /// <param name="more">the "⋯" button</param>
        public static int Level(double width, double plan, double labels, double range, double extras, double more)
        {
            if (width >= plan + labels + range + extras + Spare) return Everything;
            if (width >= plan + labels + range + more + Spare) return ExtrasInMenu;
            if (width >= plan + labels + more + Spare) return RangeInMenu;
            return NoLabels;   // still too narrow: the bar goes on a second row, and stays there
        }
    }
}
