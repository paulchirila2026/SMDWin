using System;

namespace SMDWin.Services
{
    /// <summary>"HP" + "HP ProBook 470 G5" = "HP ProBook 470 G5": many makers put their name in the model too.</summary>
    public static class PcModelName
    {
        public static string Of(string? manufacturer, string? model)
        {
            string maker = (manufacturer ?? "").Trim(), name = (model ?? "").Trim();
            if (maker.Length == 0) return name;
            if (name.Length == 0) return maker;
            return name.Equals(maker, StringComparison.OrdinalIgnoreCase) || name.StartsWith(maker + " ", StringComparison.OrdinalIgnoreCase)
                ? name : maker + " " + name;
        }
    }
}
