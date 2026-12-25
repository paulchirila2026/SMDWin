using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using SMDWin.Models;

namespace SMDWin.Services
{
    public class ReportService
    {
        private static string AppVersionString
        {
            get
            {
                var v = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
                return AppVersionInfo.Short;
            }
        }

        // ════════════════════════════════════════════════════════════════════
        // PERFORMANCE REFERENCE SCALES  (based on real-world benchmarks)
        // Left = weakest real system, Right = top-tier current system
        // Scale chosen so mid-range hardware lands in 40-65% zone
        // ════════════════════════════════════════════════════════════════════

        // CPU: SHA-256 hash/s (SMD Win single-threaded benchmark)
        // Celeron N4020 ~12K | Pentium ~30K | i5-8th ~120K | i7-8th ~160K
        // i5-12th ~220K | i9-13th ~350K | i9-14th ~420K
        private const double CpuScaleMin = 10_000;
        private const double CpuScaleMax = 420_000;

        // RAM Read bandwidth (GB/s, managed Buffer.BlockCopy)
        // DDR3-1333 single ~6 | DDR3-1600 ~9 | DDR4-2666 ~18 | DDR4-3200 ~25
        // DDR5-4800 ~38 | DDR5-6000 ~50
        private const double RamReadScaleMin = 5.0;
        private const double RamReadScaleMax = 52.0;

        // RAM Write bandwidth
        private const double RamWriteScaleMin = 4.0;
        private const double RamWriteScaleMax = 48.0;

        // Disk Sequential Read (MB/s) — realistic consumer range
        // HDD 5400rpm ~80 | HDD 7200rpm ~150 | SATA SSD ~550
        // NVMe Gen3 ~3500 | NVMe Gen4 ~7000 | NVMe Gen5 ~12000
        // Scale: left=HDD, right=NVMe Gen4 (Gen5 is niche, would push SATA too far left)
        private const double DiskReadScaleMin = 70.0;
        private const double DiskReadScaleMax = 7_000.0;

        // Disk Sequential Write (MB/s)
        private const double DiskWriteScaleMin = 60.0;
        private const double DiskWriteScaleMax = 6_500.0;


        // ── Helpers ──────────────────────────────────────────────────────────

        private static string RowH(string label, string value) =>
            $"<div class='row'><span class='lbl'>{label}</span><span class='val'>{System.Web.HttpUtility.HtmlEncode(value)}</span></div>";

        public async Task SaveReportAsync(string htmlContent, string path) =>
            await Task.Run(() => File.WriteAllText(path, htmlContent,
                new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true)));
    }
}
