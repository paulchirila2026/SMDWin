using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SMDWin.Models;

namespace SMDWin.Services
{
    /// <summary>
    /// The one health verdict of a disk, used by every screen and report (Storage, SMART, Dashboard, System Info, Surface Scan,
    /// Health check, notifications, exports), so the same disk never shows 93 % in one place and 100 % in another.
    ///
    /// The figure: the lower of the SMART score (HardwareService.ComputeSmartHealthScores) and the life left that an SSD reports.
    /// It is labelled "life left" when the wear decides it, "health" otherwise.
    ///
    /// The state follows the rules of smartctl and CrystalDiskInfo, so a good disk is never called failing:
    /// • Failing: the drive itself predicts a failure, a pre-failure attribute is at the drive's own threshold, an NVMe critical
    ///   warning other than temperature, NVMe spare blocks at the drive's limit, or many bad / unreadable sectors.
    /// • Needs attention: a few bad, pending, unreadable or uncorrectable sectors, an old-age attribute at its threshold,
    ///   10 % life or less left, or what Windows logged for the drive.
    /// • A SMART score under 90 % is a warning, never "critical" on its own. Wear alone (an SSD at 75 %), the temperature and
    ///   the time once spent hot do not set the state.
    /// </summary>
    public sealed class DriveVerdict
    {
        public enum State { Unknown, Good, Watch, Failing }

        public bool HasData { get; init; }
        /// <summary>The figure shown everywhere (0 when there is no data).</summary>
        public int Percent { get; init; }
        /// <summary>true when the figure is the life left an SSD reports (the dial says "life left"), false for the SMART score.</summary>
        public bool IsLifeLeft { get; init; }
        public int? LifeLeft { get; init; }
        public int Score { get; init; }
        /// <summary>An SSD read only through Windows (e.g. behind an Intel RAID driver): no errors in what can be read, but neither its wear nor the full
        /// report — so no percentage (Acer Nitro of 24.12: “100 %” from nine values).</summary>
        public bool Partial { get; init; }
        /// <summary>A disk without a fault of its own (SMART clean), marked only for what Windows wrote in its log. The figure was held at
        /// 80 % then: a ceiling of ours that looked like a measurement (WD Blue of 30.12). It has no figure now — the state and the reason.</summary>
        public bool FromLogOnly { get; init; }
        /// <summary>No percentage is shown: partial data, or a warning that comes only from the Windows log.</summary>
        public bool NoFigure => Partial || FromLogOnly;
        public State Level { get; init; }
        /// <summary>The values that set the state (red first).</summary>
        public IReadOnlyList<string> Problems { get; init; } = Array.Empty<string>();
        /// <summary>Values out of the green that do not change the state (temperature history, light thermal throttling).</summary>
        public IReadOnlyList<string> Notes { get; init; } = Array.Empty<string>();

        /// <summary>The state in English (the key of the language files): Healthy / Warning / Critical / No health data.</summary>
        public string Word => Level switch
        {
            State.Good => "Healthy", State.Watch => "Warning", State.Failing => "Critical", _ => "No health data",
        };
        /// <summary>The theme brush of the state.</summary>
        public string BrushKey => Level switch
        {
            State.Good => "StatusOkBrush", State.Watch => "StatusWarnBrush", State.Failing => "StatusCritBrush", _ => "TextSecondaryBrush",
        };
        /// <summary>The drawing's state (LED / label colour).</summary>
        public DriveHealthState DrawingState => Level switch
        {
            State.Good => DriveHealthState.Good, State.Watch => DriveHealthState.Watch, State.Failing => DriveHealthState.Failing, _ => DriveHealthState.Unknown,
        };
        /// <summary>"93 %" or "—".</summary>
        // 21.12: a real 0 % (worn out, or failing) is shown as 0 %, not as "—" (that means "no data")
        public string PercentText => HasData && !NoFigure && (Percent > 0 || IsLifeLeft || Level == State.Failing) ? Percent.ToString(CultureInfo.InvariantCulture) + "%" : "—";

        private const string Green = "#22C55E", Red = "#EF4444";

        // NVMe rows that describe the heat (now or in the past), not the health of the flash
        private static readonly string[] HeatRows = { "Composite Temperature", "Warning Composite Temperature Time", "Critical Composite Temperature Time", "Thermal Throttling" };
        // NVMe rows whose red means the drive itself is failing
        // (media errors are a warning: smartctl and CrystalDiskInfo do not fail a drive for them)
        private static readonly string[] CriticalNvmeRows = { "Critical Warning", "Available Spare" };

        public static DriveVerdict Of(DiskHealthEntry? d)
        {
            if (d == null) return new DriveVerdict();
            bool hasData = d.SmartAttributes.Count > 0 || d.NvmeHealthRows.Count > 0;
            // USB sticks and memory cards ("Removable Media") have no real SMART: what a cheap bridge returns is filler, so
            // a stick never shows "Health 100 %" (self-tests 18.12 — "VendorCo ProductCode" 59 GB). External USB disks report
            // "External hard disk media" and keep their SMART.
            if (d.MediaType.Contains("Removable", StringComparison.OrdinalIgnoreCase) && d.NvmeHealthRows.Count == 0) hasData = false;
            // 20.12 (storage audit P1.11): the drive's own failure prediction is checked before "no data" — a drive that
            // says "failing" (smartctl exit bit 3, or Windows' predict-failure flag) with no table of values is still failing
            bool predictsFailure = (d.Status ?? "").StartsWith("\u26a0", StringComparison.Ordinal)
                                   || (d.SmartctlExitStatus > 0 && (d.SmartctlExitStatus & 8) != 0);
            if (!hasData && predictsFailure)
                return new DriveVerdict { HasData = true, Percent = 0, Score = 0, Level = State.Failing, Problems = new List<string> { "SMART failure prediction" } };
            if (!hasData) return new DriveVerdict { HasData = false, Level = State.Unknown };

            var red = new List<string>();
            var amber = new List<string>();
            var notes = new List<string>();
            foreach (var a in d.SmartAttributes)
            {
                if (a.Id is 0xC2 or 0xBE) { if (a.TrafficLightColor != Green) notes.Add(a.Name); continue; }   // the temperature now
                if (a.Id is 0xC7) { if (a.RawValue > 0) notes.Add(a.Name); continue; }   // cable / port errors, not the drive
                bool atThreshold = a.ThresholdValue > 0 && a.CurrentValue <= a.ThresholdValue;
                if (atThreshold && a.Prefail != false) { red.Add(a.Name); continue; }
                if (atThreshold) { amber.Add(a.Name); continue; }
                if (a.RawImplausible) { notes.Add(a.Name); continue; }   // 0x64646464: not a count
                if (a.Id is 0x05 or 0xC5 or 0xC6 or 0xBB || a.IsRuntimeBadBlock)
                {
                    if (a.RawValue >= SmartAttributeEntry.ManyBadThreshold(a.Id)) red.Add(a.Name);
                    else if (a.RawValue > 0) amber.Add(a.Name);
                    continue;
                }
                if (a.Id is 0xA9 or 0xE7 or 0xE9 or 0xD1 or 0xAA or 0xAD or 0xB1 or 0xCA) continue;   // wear: judged from the life left
                if (a.TrafficLightColor != Green) amber.Add(a.Name);
            }
            foreach (var r in d.NvmeHealthRows)
            {
                string c = r.TrafficLightColor;
                if (c == Green) continue;
                string name = r.Name ?? "";
                if (HeatRows.Any(h => name.Equals(h, StringComparison.OrdinalIgnoreCase))) { notes.Add(name); continue; }
                if (name.Equals("Percentage Used", StringComparison.OrdinalIgnoreCase)) continue;   // wear: judged from the life left below
                if (name.Equals("Critical Warning", StringComparison.OrdinalIgnoreCase) && OnlyTemperatureBit(r.RawDisplay)) { notes.Add(name); continue; }
                (c == Red && CriticalNvmeRows.Any(h => name.Equals(h, StringComparison.OrdinalIgnoreCase)) ? red : amber).Add(name);
            }

            // the disk's own statistics next to its attributes. A disagreement is worth knowing, not a fault: 8 logical sectors are one 4 KB sector,
            // and some firmware counts it only here (Toshiba MQ01ABF050 of 23.12: attribute 05 = 0, statistics = 8)
            if (d.StatReallocatedSectors is long moved && moved > 0 && !d.SmartAttributes.Any(a => a.Id == 0x05 && a.RawValue > 0))
                notes.Add(SMDWin.Views.MainWindow.PT("{0} moved sectors in the disk's own statistics, although attribute 05 says 0 (8 are one 4 KB sector)", moved));
            if (d.StatStartFailures is long starts && starts > 0) notes.Add(SMDWin.Views.MainWindow.PT("Failed motor starts: {0}", starts));

            // the drive itself predicts a failure (SMART "predict failure" flag read by HardwareService, or smartctl exit bit 3)
            if ((d.Status ?? "").StartsWith("\u26a0", StringComparison.Ordinal) || (d.SmartctlExitStatus > 0 && (d.SmartctlExitStatus & 8) != 0))
                red.Insert(0, "SMART failure prediction");
            // the drive's own test found a fault, or the surface scan found areas it could not read
            if (d.SelfTestFailed) amber.Add("Self-test failed");
            if (d.LastSurfaceBadAreas > 0) amber.Add("Unreadable areas (surface scan)");

            // what Windows logged for this drive (read / write failures, file system damage): a warning, since on external drives
            // it is often the cable, adapter or port and not the drive
            int ownProblems = red.Count + amber.Count;
            var (logErrors, fsErrors) = StorageChecks.KnownErrors(d);
            if (logErrors >= 5) amber.Add("Windows log errors");
            if (fsErrors > 0) amber.Add("File system errors");

            // 0 % with no problem found means "not worked out", not "dead"
            int score = d.HealthPercent > 0 ? Math.Clamp(d.HealthPercent, 0, 100) : red.Count > 0 ? 0 : 100;
            int? life = LifeLeftOf(d);
            int percent = life.HasValue ? Math.Min(score, life.Value) : score;
            bool isLife = life.HasValue && life.Value <= score;
            bool fromLogOnly = !isLife && ownProblems == 0 && amber.Count > 0 && score >= 90;
            if (life is <= 10) amber.Add("Little life left");

            // the score now holds only real findings (no wear), so a low score is a warning; "critical" needs a reason above
            State level = red.Count > 0 ? State.Failing : amber.Count > 0 || score < 90 ? State.Watch : State.Good;

            // the figure never says more than the word: at most 80 % with a warning, 40 % when critical — but only for the
            // health score. 20.12 (storage audit P1.10): when the figure is the drive's own life left (wear), it stays the
            // value the drive reports (98 % stays 98 %); the warning is shown by the state and its reasons, not by a lower %
            if (!isLife && !fromLogOnly)
            {
                if (level == State.Watch) percent = Math.Min(percent, 80);
                else if (level == State.Failing) percent = Math.Min(percent, 40);
            }

            return new DriveVerdict
            {
                HasData = true, Percent = percent, Partial = level == State.Good && life == null && OnlyFromWindows(d), FromLogOnly = fromLogOnly, IsLifeLeft = isLife, LifeLeft = life, Score = score, Level = level,
                Problems = red.Concat(amber).Distinct().ToList(), Notes = notes.Distinct().ToList(),
            };
        }

        private static bool OnlyFromWindows(DiskHealthEntry d) => d.NvmeHealthRows.Count == 0 && d.RotationRpm <= 0
            && (d.Kind ?? "").Contains("SSD", StringComparison.OrdinalIgnoreCase) && !d.SmartAttributes.Any(a => (a.SmartctlName ?? "").Length > 0);

        /// <summary>
        /// The life left an SSD reports, from the most reliable source the disk has (HDD: none):
        /// 1. NVMe: 100 − "Percentage Used" (over 100 = 0: rated endurance used up, not a failure);
        /// 2. smartctl's own estimate for an ATA SSD (its drive database knows which attribute means wear on this model);
        /// 3. an attribute that smartctl names "life left / remaining" on this model, its normalized value;
        /// 4. a few attributes whose meaning is fixed per maker: 0xE7 (Phison / SandForce / Kingston / SK hynix, normalized),
        ///    0xB1 on Samsung, 0xE9 on Intel, 0xE9 raw on SK hynix SC311 / SC401 (normalized 3 there means nothing).
        /// Anything else is unknown: 0xE9 is "data written" on Phison drives and 0xAD an erase count on most.
        /// </summary>
        public static int? LifeLeftOf(DiskHealthEntry d)
        {
            bool hdd = d.RotationRpm > 0 || (d.Kind ?? "").Contains("HDD", StringComparison.OrdinalIgnoreCase);
            if (hdd) return null;

            var used = d.NvmeHealthRows.FirstOrDefault(r => string.Equals(r.Name, "Percentage Used", StringComparison.OrdinalIgnoreCase));
            if (used != null && FirstInt(used.RawDisplay) is int u && u >= 0) return Math.Max(0, 100 - u);

            if (d.SmartctlEnduranceUsed is int eu && eu >= 0) return Math.Max(0, 100 - eu);

            var named = d.SmartAttributes.FirstOrDefault(x => x.NameSaysLife && (x.SmartctlName ?? "").Length > 0 && x.CurrentValue is > 0 and <= 100);
            if (named != null) return Plausible(named, d);

            string model = d.Model ?? "";
            SmartAttributeEntry? A(byte id) => d.SmartAttributes.FirstOrDefault(x => x.Id == id);
            bool skHynix = model.Contains("hynix", StringComparison.OrdinalIgnoreCase) || model.StartsWith("HFS", StringComparison.OrdinalIgnoreCase);
            if (skHynix && A(0xE9) is { } h && (h.RawValue & 0xFF) is > 0 and <= 100) return (int)(h.RawValue & 0xFF);
            if (A(0xE7) is { } e7 && e7.CurrentValue is > 0 and <= 100) return Plausible(e7, d);
            if (model.Contains("Samsung", StringComparison.OrdinalIgnoreCase) && A(0xB1) is { } b1 && b1.CurrentValue is > 0 and <= 100) return b1.CurrentValue;
            if ((model.Contains("INTEL", StringComparison.OrdinalIgnoreCase) || model.Contains("Solidigm", StringComparison.OrdinalIgnoreCase))
                && A(0xE9) is { } e9 && e9.CurrentValue is > 0 and <= 100) return e9.CurrentValue;
            return null;
        }

        /// <summary>The life an attribute reports, checked against how much the disk was really used. Kingston A400 (Phison S11)
        /// keeps the WEAR in the normalized value of 0xE7 and the life left in the raw one (Dell of 14.12: normalized 3, raw 97,
        /// 2.1 TB written on 224 GB = 9 full writes). When the two add up to 100 and the disk was written fewer than 150 times
        /// its size, a life of 20 % or less cannot be real: the other value is the life left.</summary>
        internal static int Plausible(SmartAttributeEntry a, DiskHealthEntry d)
        {
            int norm = a.CurrentValue;
            long raw = a.RawValue & 0xFF;
            if (norm > 20 || raw is < 1 or > 100 || Math.Abs(norm + raw - 100) > 1) return norm;
            double writes = -1;
            var w = d.SmartAttributes.FirstOrDefault(x => x.Id == 0xF1);
            if (w != null && d.SizeBytes > 0)
            {
                double b = SsdLifeDetector.AttributeToBytes(w);
                if (b > 0) writes = b / d.SizeBytes;
            }
            // the average erase count says the same where the written data is not known (rated: a few hundred to 3,000)
            var erase = d.SmartAttributes.FirstOrDefault(x => x.Id is 0xAD or 0xA7 || (x.SmartctlName ?? "").Contains("Avg", StringComparison.OrdinalIgnoreCase) && (x.SmartctlName ?? "").Contains("Erase", StringComparison.OrdinalIgnoreCase));
            long avgErase = erase != null ? erase.RawValue & 0xFFFF : -1;
            bool lightlyUsed = (writes >= 0 && writes < 150) || (writes < 0 && avgErase is >= 0 and < 150);
            return lightlyUsed ? (int)raw : norm;
        }

        /// <summary>The NVMe critical warning is only the temperature bit (0x02): heat, not a failing drive.</summary>
        private static bool OnlyTemperatureBit(string? raw)
        {
            string t = (raw ?? "").Trim();
            if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(t.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int v)) return v == 0x02;
            return false;
        }

        private static int? FirstInt(string? s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            var digits = new string(s.SkipWhile(ch => !char.IsDigit(ch)).TakeWhile(char.IsDigit).ToArray());
            return int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out int v) ? v : null;
        }
    }
}
