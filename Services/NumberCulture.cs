using System.Globalization;

namespace SMDWin.Services
{
    /// <summary>
    /// How numbers are written on the screen: a decimal comma in Romanian, German and French, a decimal point in English — the same
    /// on every page, whatever Windows itself is set to. Until b205 everything used a point except the Benchmark page.
    /// Files that other programs read (CSV, JSON) are written with the invariant culture, never with this one.
    /// </summary>
    public static class NumberCulture
    {
        public static CultureInfo For(string? language, CultureInfo from)
        {
            var c = (CultureInfo)from.Clone();
            bool comma = (language ?? "").ToLowerInvariant() is "ro" or "de" or "fr";
            // thousands: a space that does not break the line, so "1 339" cannot be taken for a decimal number
            string dec = comma ? "," : ".", group = comma ? "\u00A0" : ",";
            c.NumberFormat.NumberDecimalSeparator = c.NumberFormat.PercentDecimalSeparator = dec;
            c.NumberFormat.NumberGroupSeparator = c.NumberFormat.PercentGroupSeparator = group;
            return c;
        }

        /// <summary>To be called on the UI thread; the other threads take the default.</summary>
        public static void Apply(string? language)
        {
            var c = For(language, CultureInfo.CurrentCulture);
            CultureInfo.DefaultThreadCurrentCulture = c;
            System.Threading.Thread.CurrentThread.CurrentCulture = c;
        }
    }
}
