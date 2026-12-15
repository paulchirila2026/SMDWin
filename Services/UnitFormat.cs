using System;
using System.Linq;

namespace SMDWin.Services
{
    public static class UnitFormat
    {
        private static readonly int[] StdRamSizesGB = { 2, 4, 6, 8, 10, 12, 16, 24, 32, 48, 64, 128 };

        /// <summary>Nominal capacity (the size on the module label), not the "usable" RAM reported by Windows. Use it for any
        /// "X GB" text that describes the system's total CAPACITY — not for "used"/"free", which stay live, exact values.</summary>
        /// <summary>S171 — "AMD Radeon(TM) 610M", "AMD Radeon™ 610M", "AMD RadeonT 610M" (the ™ read through the wrong code
        /// page) → "AMD Radeon 610M". Trademark marks are dropped, double spaces closed.</summary>
        public static string CleanDeviceName(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return name ?? "";
            string s = name.Replace("(TM)", "", StringComparison.OrdinalIgnoreCase).Replace("(R)", "", StringComparison.OrdinalIgnoreCase)
                           .Replace("™", "").Replace("®", "").Replace("\uFFFD", "");
            s = System.Text.RegularExpressions.Regex.Replace(s, @"\b(Radeon|GeForce|Intel|Iris|Arc)T(?=\s|$)", "$1");
            return System.Text.RegularExpressions.Regex.Replace(s, @"\s{2,}", " ").Trim();
        }

        public static int NominalRamGB(double exactUsableGB)
        {
            if (exactUsableGB <= 0) return 0;
            // S171: the smallest standard size at or above what Windows can use. The usable memory is always below the installed
            // memory (the integrated graphics and the firmware keep a part): 13.7 GB usable of 2 × 8 GB was rounded to the
            // nearest size — 12 and 16 were equally near, and 12 won.
            int first = StdRamSizesGB.FirstOrDefault(x => x >= exactUsableGB - 0.25);
            return first > 0 ? first : StdRamSizesGB[^1];
        }

        /// <summary>"8 GB" — ready to display, straight from usable MB (what the Windows APIs usually return:
        /// GlobalMemoryStatusEx, ComputerInfo, WMI).</summary>
        public static string RamTotalLabelFromMB(double totalUsableMB)
        {
            int nominal = NominalRamGB(totalUsableMB / 1024.0);
            return nominal > 0 ? $"{nominal} GB" : "—";
        }
    }
}
