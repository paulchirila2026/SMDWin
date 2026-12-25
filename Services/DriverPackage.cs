using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace SMDWin.Services
{
    /// <summary>The driver package of a device, as Windows keeps it in its store (oem15.inf).</summary>
    internal static class DriverPackage
    {
        /// <summary>The .inf of the driver a device uses now, from the registry (at once; the WMI list takes seconds). Empty when it has none.</summary>
        public static string InfOf(string deviceId)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(deviceId)) return "";
                using var dev = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + deviceId);
                if (dev?.GetValue("Driver") is not string driver) return "";
                using var cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\" + driver);
                return IsInfName(cls?.GetValue("InfPath") as string) ? ((string)cls!.GetValue("InfPath")!).Trim() : "";
            }
            catch (Exception ex) { AppLogger.Debug($"DriverPackage.InfOf {deviceId}: {ex.Message}"); return ""; }
        }

        internal static bool IsInfName(string? inf) => inf != null && Regex.IsMatch(inf.Trim(), @"^[\w.\-]+\.inf$", RegexOptions.IgnoreCase);

        /// <summary>Drivers added to Windows are renamed oem0.inf, oem1.inf…; the others came with it and cannot be exported.</summary>
        internal static bool IsThirdParty(string inf) => Regex.IsMatch(inf, @"^oem\d+\.inf$", RegexOptions.IgnoreCase);

        internal static string FolderName(string device)
        {
            var bad = Path.GetInvalidFileNameChars();
            string n = new string(device.Select(c => bad.Contains(c) || c == ' ' ? '_' : c).ToArray()).Trim('_', '.');
            return n.Length == 0 ? "driver" : n.Length > 80 ? n[..80] : n;
        }
    }
}
