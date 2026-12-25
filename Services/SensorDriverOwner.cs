using System;
using System.Linq;
using SMDWin.Models;

namespace SMDWin.Services
{
    /// <summary>
    /// Whether the sensor driver on THIS computer was put there by SMD Win. "Remove on closing" takes away only that one. With the program on a stick,
    /// one mark for all computers would have removed the driver that another program (fan control, lights) installed on the next computer.
    /// </summary>
    internal static class SensorDriverOwner
    {
        public static bool IsOurs(AppSettings s, string pc) => s.SensorDriverPcs.Split(';').Contains(pc);
        public static bool IsOursHere => IsOurs(SettingsService.Current, MachineIdentity.Code);

        public static void Mark(AppSettings s, string pc)
        {
            s.SensorDriverIsOurs = true;
            if (IsOurs(s, pc)) return;
            var list = s.SensorDriverPcs.Split(';', StringSplitOptions.RemoveEmptyEntries).Append(pc).ToList();
            s.SensorDriverPcs = string.Join(";", list.Skip(Math.Max(0, list.Count - 300)));
        }
        public static void MarkHere() => Mark(SettingsService.Current, MachineIdentity.Code);

        /// <summary>The mark of an older version: valid for this computer only when the program is installed on it.</summary>
        public static void Adopt(AppSettings s, string pc, bool installedHere)
        {
            if (s.SensorDriverIsOurs && s.SensorDriverPcs.Length == 0 && installedHere) Mark(s, pc);
        }
    }
}
