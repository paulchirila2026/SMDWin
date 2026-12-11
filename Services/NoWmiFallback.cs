using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace SMDWin.Services
{
    /// <summary>
    /// The basic facts of the PC read without WMI, for PCs where WMI cannot be used. System.Management (.NET 8) needs
    /// wminet_utils.dll from .NET Framework 4: on a Windows where that is missing or damaged every WMI query fails
    /// ("Failed to load required native library"), and System Info showed empty cards and "Unlicensed".
    /// </summary>
    public static class NoWmiFallback
    {
        private static bool? _libraryMissing;

        /// <summary>true when the native library System.Management needs is not on this Windows (WMI cannot work at all).</summary>
        public static bool WmiLibraryMissing
        {
            get
            {
                if (_libraryMissing is bool b) return b;
                try
                {
                    string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                    string fw = Environment.Is64BitProcess ? "Framework64" : "Framework";
                    _libraryMissing = !File.Exists(Path.Combine(win, "Microsoft.NET", fw, "v4.0.30319", "wminet_utils.dll"));
                    if (_libraryMissing == true)
                        AppLogger.Warning("NoWmiFallback: wminet_utils.dll (.NET Framework 4) is missing — WMI cannot be used on this PC");
                }
                catch (Exception ex) { AppLogger.Warning(ex, "NoWmiFallback.WmiLibraryMissing"); _libraryMissing = false; }
                return _libraryMissing.Value;
            }
        }

        /// <summary>The processor name from the registry ("Intel(R) Core(TM) i5-4570 CPU @ 3.20GHz"), "" if not found.</summary>
        public static string CpuName()
        {
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
                return (key?.GetValue("ProcessorNameString") as string)?.Trim() ?? "";
            }
            catch (Exception ex) { AppLogger.Warning(ex, "NoWmiFallback.CpuName"); return ""; }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength, dwMemoryLoad;
            public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        /// <summary>The memory Windows can use (GB), 0 if not read.</summary>
        public static double TotalRamGB()
        {
            try
            {
                var m = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
                return GlobalMemoryStatusEx(ref m) ? m.ullTotalPhys / 1073741824.0 : 0;
            }
            catch (Exception ex) { AppLogger.Warning(ex, "NoWmiFallback.TotalRamGB"); return 0; }
        }

        /// <summary>The first real graphics adapter seen by DirectX (not the Microsoft Basic Render Driver), "" if none.</summary>
        public static string GpuName()
        {
            try
            {
                using var f = new SharpDX.DXGI.Factory1();
                for (int i = 0; i < f.GetAdapterCount1(); i++)
                {
                    using var a = f.GetAdapter1(i);
                    var d = a.Description1;
                    if ((d.Flags & SharpDX.DXGI.AdapterFlags.Software) != 0 || d.VendorId == 0x1414) continue;
                    return (d.Description ?? "").Trim();
                }
            }
            catch (Exception ex) { AppLogger.Warning(ex, "NoWmiFallback.GpuName"); }
            return "";
        }

        /// <summary>Fills what the WMI reads left empty in the summary.</summary>
        public static void Fill(SMDWin.Models.SystemSummary s)
        {
            if (string.IsNullOrWhiteSpace(s.Cpu)) s.Cpu = CpuName();
            if (s.CpuThreads <= 0) s.CpuThreads = Environment.ProcessorCount;
            if (s.RamTotalGB <= 0 && TotalRamGB() is double gb && gb > 0)
            {
                s.RamTotalGB = (float)gb;
                s.TotalRam = $"{UnitFormat.NominalRamGB((float)gb)} GB";
            }
            if (string.IsNullOrWhiteSpace(s.GpuName)) s.GpuName = GpuName();
            if (string.IsNullOrWhiteSpace(s.ComputerName)) s.ComputerName = Environment.MachineName;
        }
    }
}
