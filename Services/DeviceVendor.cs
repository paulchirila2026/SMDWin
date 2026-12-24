using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace SMDWin.Services
{
    /// <summary>
    /// The maker of a device from its hardware ID. Without a driver Windows gives two different graphics cards the same name
    /// ("Microsoft Basic Display Adapter"); the vendor number in the ID still tells them apart.
    /// </summary>
    public static class DeviceVendor
    {
        private static readonly Dictionary<string, string> Pci = new(StringComparer.OrdinalIgnoreCase)
        {
            ["8086"] = "Intel", ["10DE"] = "NVIDIA", ["1002"] = "AMD", ["1022"] = "AMD", ["10EC"] = "Realtek", ["14E4"] = "Broadcom",
            ["168C"] = "Qualcomm Atheros", ["1969"] = "Qualcomm Atheros", ["17CB"] = "Qualcomm", ["14C3"] = "MediaTek", ["1814"] = "Ralink",
            ["1106"] = "VIA", ["1180"] = "Ricoh", ["197B"] = "JMicron", ["1B21"] = "ASMedia", ["1912"] = "Renesas", ["1217"] = "O2Micro",
            ["144D"] = "Samsung", ["15B7"] = "SanDisk", ["1179"] = "Toshiba", ["1E0F"] = "KIOXIA", ["1C5C"] = "SK hynix", ["1344"] = "Micron",
            ["11AB"] = "Marvell", ["1B4B"] = "Marvell", ["1987"] = "Phison", ["1000"] = "Broadcom / LSI",
        };
        private static readonly Dictionary<string, string> Usb = new(StringComparer.OrdinalIgnoreCase)
        {
            ["8087"] = "Intel", ["0BDA"] = "Realtek", ["0A5C"] = "Broadcom", ["0CF3"] = "Qualcomm Atheros", ["0E8D"] = "MediaTek",
            ["046D"] = "Logitech", ["045E"] = "Microsoft", ["04F3"] = "Elan", ["06CB"] = "Synaptics", ["138A"] = "Validity", ["27C6"] = "Goodix",
            ["04E8"] = "Samsung", ["05AC"] = "Apple", ["18D1"] = "Google", ["0403"] = "FTDI", ["1A86"] = "WCH", ["10C4"] = "Silicon Labs", ["067B"] = "Prolific",
        };

        /// <summary>The maker named by the ID, or "" when the number is not one of the known ones.</summary>
        public static string FromId(string? hardwareId)
        {
            if (string.IsNullOrEmpty(hardwareId)) return "";
            var m = Regex.Match(hardwareId, @"VEN_([0-9A-F]{4})(?![0-9A-Z])", RegexOptions.IgnoreCase);
            if (m.Success) return Pci.TryGetValue(m.Groups[1].Value, out var v) ? v : "";
            m = Regex.Match(hardwareId, @"VID_([0-9A-F]{4})", RegexOptions.IgnoreCase);
            return m.Success && Usb.TryGetValue(m.Groups[1].Value, out var u) ? u : "";
        }

        /// <summary>The short ID, without the bus and the board variant: "VEN_10DE&amp;DEV_1F91".</summary>
        public static string ShortId(string? hardwareId)
        {
            if (string.IsNullOrWhiteSpace(hardwareId)) return "";
            var m = Regex.Match(hardwareId, @"(VEN_[^&\\]+&DEV_[^&\\]+|VID_[^&\\]+&PID_[^&\\]+)", RegexOptions.IgnoreCase);
            return m.Success ? m.Value : hardwareId;
        }
    }
}
