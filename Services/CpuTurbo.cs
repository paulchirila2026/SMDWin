using System.Text.RegularExpressions;

namespace SMDWin.Services
{
    /// <summary>
    /// Processors without Turbo Boost, known by name (14.12: Lenovo V110 i3-6006U was offered "Turbo on · Full processor speed").
    /// Intel Core i3 up to the 7th generation, Celeron, Pentium (not Silver, which bursts) and Atom run at one fixed top clock.
    /// </summary>
    public static class CpuTurbo
    {
        private static readonly Regex NoTurbo = new(
            @"\b(Core\(TM\)\s*i3-[2-7]\d{3}|Core\s+i3-[2-7]\d{3}|Celeron|Atom|Pentium(?!.*Silver))",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>false when the processor is known to have no Turbo; true otherwise (also when unknown).</summary>
        public static bool Has(string? cpuName) => string.IsNullOrWhiteSpace(cpuName) || !NoTurbo.IsMatch(cpuName);

        private static bool? _thisPc;
        /// <summary>The same for this computer's processor (its name from the registry).</summary>
        public static bool ThisPcHas()
        {
            if (_thisPc.HasValue) return _thisPc.Value;
            string name = "";
            try
            {
                using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
                name = k?.GetValue("ProcessorNameString")?.ToString() ?? "";
            }
            catch (System.Exception ex) { AppLogger.Debug("CpuTurbo: " + ex.Message); }
            _thisPc = Has(name);
            return _thisPc.Value;
        }
    }
}
