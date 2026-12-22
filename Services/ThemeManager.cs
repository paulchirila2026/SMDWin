using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;

namespace SMDWin.Services
{
    /// <summary>
    /// SMDWin Theme Manager v3 — 2 base themes (Dark / Light) x 4 accent colors
    /// (Blue / Red / Green / Orange). Sidebar gets an accent-tinted gradient.
    /// </summary>
    public static class ThemeManager
    {
        /// <summary>
        /// S174: a WEAK event for controls. A control (dial, chart, picture…) subscribes in Loaded and unsubscribes in Unloaded,
        /// but WPF does not always raise Unloaded (a page rebuilt while hidden, a tree detached with its window inactive): the
        /// static event then kept every old control alive forever — 43 listeners at start, 511 after a day, pages opening in
        /// 3 s. Now a handler whose target is a WPF element is held through a weak reference: a control nobody shows any more
        /// is freed and drops off the list by itself. Other handlers (lambdas of the main window, static methods) stay strong.
        /// </summary>
        public static event Action? ThemeChanged { add => _subs.Add(value); remove => _subs.Remove(value); }
        private static readonly WeakActions _subs = new();

        /// <summary>The live listeners, by type (the log and the self-test use it to see that the count does not grow).</summary>
        public static int ListenerCount => _subs.Count;
        public static string ListenerSummary(int top = 6) => _subs.Summary(top);

        /// <summary>S172: calls every listener on its own (one that throws no longer stops the rest) and times them.</summary>
        private static void RaiseThemeChanged(string why)
        {
            var list = _subs.Snapshot();
            if (list.Count == 0) return;
            var total = System.Diagnostics.Stopwatch.StartNew();
            var slow = new List<(string Who, long Ms)>();
            int called = 0;
            foreach (var d in list)
            {
                called++;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                try { d(); } catch (Exception ex) { AppLogger.Swallowed(ex); }
                long ms = sw.ElapsedMilliseconds;
                if (ms >= 40) slow.Add(($"{d.Method.DeclaringType?.Name}.{d.Method.Name}", ms));
            }
            long all = total.ElapsedMilliseconds;
            if (all >= 250 || called > _maxListeners + 40)
                AppLogger.Info("ThemeChanged ({0}): {1} listeners, {2} ms{3} · by type: {4}", why, called, all,
                    slow.Count == 0 ? "" : " · slowest: " + string.Join(", ", slow.OrderByDescending(x => x.Ms).Take(5).Select(x => $"{x.Who} {x.Ms} ms")),
                    ListenerSummary());
            if (called > _maxListeners) _maxListeners = called;
        }
        private static int _maxListeners;

        /// <summary>Old names of the same state — all get the same colour. New code: StatusGood / StatusCheck / StatusProblem.</summary>
        internal static readonly string[] StatusGoodNames    = { "StatusGood", "StatusOk", "StatusSuccess", "Ok" };
        internal static readonly string[] StatusCheckNames   = { "StatusCheck", "StatusWarn", "StatusWarning", "Warn" };
        internal static readonly string[] StatusProblemNames = { "StatusProblem", "StatusCrit", "StatusError", "Crit" };

        // ── Accent palette ────────────────────────────────────────────────────
        public static readonly Dictionary<string, string> AccentHex = new()
        {
            // Accent colors — balanced between Fluent subtle and visible at a glance.
            // Dark theme uses lighter variants (auto-adjusted by ThemeManager light-mode logic),
            // light theme uses these base values directly.
            ["Blue"]   = "#1D6FE8",   // vivid blue — more visible than old #0F6CBD
            ["Red"]    = "#DC2626",
                                      // higher than green (47) -> read as pink/cyclamen, not red. #DC2626 (green=blue=38) is a "clean" red with the same
                                      // lightness (R channel still 220).
            ["Green"]  = "#22A85F",   // emerald green — vivid but not neon
            ["Orange"] = "#E07C28",   // warm orange — consistent with brand
            ["Purple"] = "#7C5CE6",
            ["Teal"]   = "#0E95A3",
        };

        /// <summary>
        /// True for accents that can be confused with status colours (red, orange, yellow, green).
        /// With such an accent the data (charts, dials, bars) stays blue — "DataBrush" — so a red chart does not look like a
        /// problem at 40 °C. Buttons, toggles and tabs keep using the accent.
        /// </summary>
        public static bool IsStatusLikeAccent(Color c)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
            if (max <= 0 || d / max < 0.30) return false;           // grey / very pale: does not resemble a status
            double h = max == r ? 60 * (((g - b) / d) % 6) : max == g ? 60 * ((b - r) / d + 2) : 60 * ((r - g) / d + 4);
            if (h < 0) h += 360;
            return h < 70 || (h >= 85 && h <= 165) || h >= 335;      // red/orange/yellow · green · red-pink
        }

        // ── Base themes ───────────────────────────────────────────────────────
        public static readonly Dictionary<string, Dictionary<string, string>> Themes = new()
        {
            ["Dark"] = new()
            {
                // Windows 11 dark: neutral greys (Settings / Task Manager), no blue tint
                ["BgDark"]        = "#202020",
                ["BgCard"]        = "#2C2C2C",   // opaque: popups, menus, dialogs (cards use CardSurface)
                ["BgHover"]       = "#2D2D2D",
                ["TextPrimary"]   = "#FFFFFF",
                ["TextSecondary"] = "#C5C5C5",
                ["Border"]        = "#3A3A3A",
                ["SidebarBg"]     = "#202020",
                ["NavActive"]     = "#2D2D2D",
                ["NavActiveFg"]   = "#FFFFFF",
                ["ChartGreen"]    = "#6CCB5F",
                ["ChartGreenDim"] = "#4CA543",
            },
            ["Light"] = new()
            {
                // Windows 11 light: the Settings page grey, white cards, neutral text
                ["BgDark"]        = "#F3F3F3",
                ["BgCard"]        = "#FFFFFF",
                ["BgHover"]       = "#F0F0F0",
                ["TextPrimary"]   = "#1B1B1B",
                ["TextSecondary"] = "#5F5F5F",
                ["Border"]        = "#E0E0E0",
                ["SidebarBg"]     = "#F3F3F3",
                ["NavActive"]     = "#EAEAEA",
                ["NavActiveFg"]   = "#1B1B1B",
                ["ChartGreen"]    = "#0F7B0F",
                ["ChartGreenDim"] = "#0B5E0B",
            },
        };

        // Legacy aliases
        public static readonly Dictionary<string, string> LegacyAliases = new()
        {
            ["Dark Navy"]     = "Dark",
            ["Dark Slate"]    = "Dark",
            ["Dark Midnight"] = "Dark",
            ["Dark Red"]      = "Dark",
            ["Gray"]          = "Light",
            ["Light Clean"]   = "Light",
            ["Light Warm"]    = "Light",
            ["Light Refined"] = "Light",
        };

        public static bool IsDark(string? themeName) =>
            themeName is "Dark" or "Dark Navy" or "Dark Slate" or "Dark Midnight" or "Dark Red";
        public static bool IsLight(string? themeName) =>
            themeName is "Light" or "Light Clean" or "Light Warm" or "Light Refined" or "Gray";

        public static string Normalize(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "Dark";
            if (LegacyAliases.TryGetValue(name, out var mapped)) return mapped;
            return Themes.ContainsKey(name) ? name : "Dark";
        }

        public static string ResolveAuto() => ResolveAutoTheme(
            SettingsService.Current.AutoDarkTheme,
            SettingsService.Current.AutoLightTheme);

        public static bool WindowsIsDark()
        {
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                var val = key?.GetValue("AppsUseLightTheme");
                return val is int i && i == 0;
            }
            catch { return true; }
        }

        public static string GetWindowsAccentColorHex()
        {
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\DWM");
                var val = key?.GetValue("AccentColor");
                if (val is int argb)
                {
                    uint u = unchecked((uint)argb);
                    byte r = (byte)(u & 0xFF);
                    byte g = (byte)((u >> 8) & 0xFF);
                    byte b = (byte)((u >> 16) & 0xFF);
                    return $"#{r:X2}{g:X2}{b:X2}";
                }
            }
            catch (System.Exception __ignored) { SMDWin.Services.AppLogger.Swallowed(__ignored); }
            return "#0078D4"; // fallback — the default Windows blue, if the registry cannot be read
        }

        public static string ResolveAutoTheme(string? autoDark, string? autoLight)
        {
            bool isDark = WindowsIsDark();
            string dark  = Normalize(autoDark  ?? "Dark");
            string light = Normalize(autoLight ?? "Light");
            return isDark ? dark : light;
        }

        // ── Accent helpers ────────────────────────────────────────────────────
        public static string GetAccentHex(string? accentName)
        {
            // S127: the Windows accent by default, a preset, or any colour picked in Settings
            if (accentName == "MatchWindows") return GetWindowsAccentColorHex();
            if (accentName == "Custom")
                return IsValidHexColor(SettingsService.Current.UserAccentHex ?? "") ? SettingsService.Current.UserAccentHex! : AccentHex["Blue"];
            var custom = SettingsService.Current.CustomAccentHex;
            if (!string.IsNullOrWhiteSpace(custom) && IsValidHexColor(custom))
                return custom;
            if (accentName != null && AccentHex.TryGetValue(accentName, out var hex)) return hex;
            return AccentHex["Blue"];
        }

        /// <summary>The colour of a preset (Blue / Red / Green / Orange), without the custom accent.</summary>
        public static string GetPresetAccentHex(string name) =>
            AccentHex.TryGetValue(name, out var hex) ? hex : AccentHex["Blue"];

        private static bool IsValidHexColor(string hex) =>
            System.Text.RegularExpressions.Regex.IsMatch(hex, @"^#[0-9A-Fa-f]{6}$");

        // Metal brush gradient — returns 4 stops: top, midHi (sheen), mid, bot
        // Vertical stops: 0% top-dark | 35% midHi-bright (accent sheen) | 65% mid | 100% bot-dark
        // Sidebar gradient — subtle, almost flat, with a slight accent glint at 35%
        // Dark: brighter than the base (#0A0F1A), toned accent glow
        // Light: darker than the white cards (#FFF), contrasting with the content
        private static (string top, string midHi, string mid, string bot) GetSidebarGradientHex(string themeName, string accentHex)
        {
            bool isDark = IsDark(themeName);
            try
            {
                var ac = ParseHex(accentHex);
                if (isDark)
                {
                    // Dark sidebar: almost black (#070B12), minimal variation between stops
                    // The accent colour contributes only a subtle thread (0.03–0.05 factor)
                    byte rBase = (byte)Math.Min(255, 0x07 + (int)(ac.R * 0.03));
                    byte gBase = (byte)Math.Min(255, 0x0B + (int)(ac.G * 0.025));
                    byte bBase = (byte)Math.Min(255, 0x12 + (int)(ac.B * 0.04));

                    // Top: baza
                    byte rTop = rBase;
                    byte gTop = gBase;
                    byte bTop = bBase;

                    // MidHi (35%): minimal accent glint — +5 lightness max
                    byte rMH = (byte)Math.Min(255, rBase + 5 + (int)(ac.R * 0.04));
                    byte gMH = (byte)Math.Min(255, gBase + 4 + (int)(ac.G * 0.03));
                    byte bMH = (byte)Math.Min(255, bBase + 4 + (int)(ac.B * 0.05));

                    // Mid (65%): almost like the base
                    byte rMid = (byte)Math.Max(0, rBase - 1);
                    byte gMid = (byte)Math.Max(0, gBase - 1);
                    byte bMid = (byte)Math.Max(0, bBase - 1);

                    // Bot: -3 from the base
                    byte rBot = (byte)Math.Max(0, rBase - 3);
                    byte gBot = (byte)Math.Max(0, gBase - 3);
                    byte bBot = (byte)Math.Max(0, bBase - 2);

                    return (
                        string.Format("#{0:X2}{1:X2}{2:X2}", rTop, gTop, bTop),
                        string.Format("#{0:X2}{1:X2}{2:X2}", rMH,  gMH,  bMH),
                        string.Format("#{0:X2}{1:X2}{2:X2}", rMid, gMid, bMid),
                        string.Format("#{0:X2}{1:X2}{2:X2}", rBot, gBot, bBot));
                }
                else
                {
                    // Light: almost white, subtle accent tint — clean, not "dirty"
                    // Base: #F0F4FA — very pale bluish white, lighter than the page bg (#EEF2F7)
                    // but visually distinct from the white cards (#FFF) through the shadow
                    byte rBase = (byte)Math.Min(255, 0xF0 + (int)(ac.R * 0.02));
                    byte gBase = (byte)Math.Min(255, 0xF4 + (int)(ac.G * 0.015));
                    byte bBase = (byte)Math.Min(255, 0xFA + (int)(ac.B * 0.025));

                    // Top: baza
                    byte rTop = rBase;
                    byte gTop = gBase;
                    byte bTop = bBase;

                    // MidHi (35%): subtle accent glint — +6 lightness, minimal accent
                    byte rMH = (byte)Math.Min(255, rBase + 6 + (int)(ac.R * 0.04));
                    byte gMH = (byte)Math.Min(255, gBase + 5 + (int)(ac.G * 0.03));
                    byte bMH = (byte)Math.Min(255, bBase + 4 + (int)(ac.B * 0.05));

                    // Mid (65%): -3 from the base
                    byte rMid = (byte)Math.Max(0, rBase - 3);
                    byte gMid = (byte)Math.Max(0, gBase - 3);
                    byte bMid = (byte)Math.Max(0, bBase - 2);

                    // Bot: -6 from the base — visual weight at the bottom, but still light
                    byte rBot = (byte)Math.Max(0, rBase - 6);
                    byte gBot = (byte)Math.Max(0, gBase - 6);
                    byte bBot = (byte)Math.Max(0, bBase - 5);

                    return (
                        string.Format("#{0:X2}{1:X2}{2:X2}", rTop, gTop, bTop),
                        string.Format("#{0:X2}{1:X2}{2:X2}", rMH,  gMH,  bMH),
                        string.Format("#{0:X2}{1:X2}{2:X2}", rMid, gMid, bMid),
                        string.Format("#{0:X2}{1:X2}{2:X2}", rBot, gBot, bBot));
                }
            }
            catch
            {
                return isDark
                    ? ("#070B12", "#0C1018", "#060A10", "#04070E")
                    : ("#F0F4FA", "#F6F8FE", "#EDF1F7", "#EAEEf5");
            }
        }

        /// <summary>WPF-UI keys of the ordinary buttons → our resource ("" = transparent). Also used by Ui.UseAppScrollBars,
        /// for elements that receive the WPF-UI dictionaries directly (those take precedence over the app resources).</summary>
        internal static readonly (string Key, string Source)[] ButtonResourceMap =
        {
            ("ButtonBackground", "BtnNeutralBrush"),
            ("ButtonBackgroundPointerOver", "BtnNeutralHoverBrush"),
            ("ButtonBackgroundPressed", "BtnNeutralPressedBrush"),
            ("ButtonBorderBrush", "BtnNeutralBorderBrush"),
            ("ButtonBorderBrushPointerOver", "BtnNeutralBorderBrush"),
            ("ButtonBorderBrushPressed", "BtnNeutralBorderBrush"),
        };

        public static void Apply(string rawThemeName, ResourceDictionary resources)
        {
            if (rawThemeName == "Auto") return;

            string themeName = Normalize(rawThemeName);
            if (!Themes.TryGetValue(themeName, out var t)) return;

            bool isLight = IsLight(themeName);
            bool isDark  = IsDark(themeName);
            string accentHex = GetAccentHex(SettingsService.Current.AccentName);
            string style = StyleName;
            t = Styled(t, style, isLight);
            accentHex = StyleAccentHex(style, isLight, accentHex);
            CurrentAccentHex = accentHex;

            bool isAppDict = ReferenceEquals(resources, System.Windows.Application.Current?.Resources);
            string signature = $"{themeName}|{accentHex}|{_customAccentHex ?? ""}|{style}";
            if (isAppDict && signature == _lastAppliedSignature) return;

            var brushesBefore = isAppDict ? SnapshotBrushes(resources) : null;

            resources.BeginInit();

            // IconBrush — kept as a fallback for any old reference, but the sidebar icons NO longer depend on it (see the swap below).
            resources["IconBrush"] = new SolidColorBrush(
                isLight ? Color.FromRgb(0x1C, 0x19, 0x17)   // dark text on light
                        : Color.FromRgb(0xFA, 0xFA, 0xF9));  // cream on dark

            if (isAppDict)
            {
                try
                {
                    var app = System.Windows.Application.Current;
                    if (app != null)
                    {
                        string wantedFile = isLight ? "IconsLight.xaml" : "IconsDark.xaml";
                        bool alreadyLoaded = app.Resources.MergedDictionaries.Any(d =>
                            d.Source != null && d.Source.OriginalString.EndsWith(wantedFile, StringComparison.OrdinalIgnoreCase));
                        if (!alreadyLoaded)
                        {
                            for (int i = app.Resources.MergedDictionaries.Count - 1; i >= 0; i--)
                            {
                                var src = app.Resources.MergedDictionaries[i].Source?.OriginalString ?? "";
                                if (src.EndsWith("IconsDark.xaml", StringComparison.OrdinalIgnoreCase) ||
                                    src.EndsWith("IconsLight.xaml", StringComparison.OrdinalIgnoreCase))
                                    app.Resources.MergedDictionaries.RemoveAt(i);
                            }
                            app.Resources.MergedDictionaries.Add(new ResourceDictionary
                            {
                                Source = new Uri($"Views/{wantedFile}", UriKind.Relative)
                            });
                        }
                    }
                }
                catch (Exception ex) { AppLogger.Debug($"ThemeManager icon-dict swap: {ex.Message}"); }
            }

            // ── Lift tokens — swapped per theme ─────────────────────────────────
            void SetLift(string key, string hex)
            {
                try
                {
                    resources[key] = new SolidColorBrush(
                        (Color)ColorConverter.ConvertFromString(hex)!);
                }
                catch (System.Exception __ignored) { SMDWin.Services.AppLogger.Swallowed(__ignored); }
            }

            if (isLight)
            {
                SetLift("Lift.Canvas",           "#F3F3F3");
                SetLift("Lift.Surface",          "#B3FFFFFF");   // the same see-through card as CardSurface (takes the Mica tint)
                SetLift("Lift.Surface2",         "#D9FFFFFF");
                SetLift("Lift.Border",           "#E0E0E0");
                SetLift("Lift.Border2",          "#D1D1D1");
                SetLift("Lift.Text",             "#1B1B1B");
                SetLift("Lift.TextMuted",        "#3B3B3B");
                SetLift("Lift.TextSoft",         "#5F5F5F");
                SetLift("Lift.TextDim",          "#6E6E6E");
                SetLift("Lift.AccentBrush",      accentHex);
                // Hover: slightly lighter variant
                var acL = ParseHex(accentHex);
                resources["Lift.AccentHover"] = new SolidColorBrush(
                    Color.FromRgb(
                        (byte)Math.Min(255, acL.R + 20),
                        (byte)Math.Min(255, acL.G + 20),
                        (byte)Math.Min(255, acL.B + 20)));
                resources["Lift.AccentPress"] = new SolidColorBrush(
                    Color.FromRgb(
                        (byte)Math.Max(0, acL.R - 20),
                        (byte)Math.Max(0, acL.G - 20),
                        (byte)Math.Max(0, acL.B - 20)));
                SetLift("Lift.PrimaryBg",        "#1B1B1B");
                SetLift("Lift.PrimaryBgHover",   "#2B2B2B");
                SetLift("Lift.PrimaryBgPress",   "#000000");
                SetLift("Lift.PrimaryFg",        "#FFFFFF");
                SetLift("Lift.DangerText",       "#B91C1C");
                SetLift("Lift.DangerBorder",     "#FECACA");
                SetLift("Lift.DangerHoverBg",    "#FEF2F2");
                SetLift("Lift.DangerHoverBorder","#F87171");
                SetLift("Lift.DangerPressBg",    "#FEE2E2");
                // Shadows light
                resources["Lift.Shadow1"] = new System.Windows.Media.Effects.DropShadowEffect
                {
                    BlurRadius=3, ShadowDepth=1, Direction=270,
                    Opacity=0.0, Color=Color.FromRgb(0x1C,0x19,0x17),
                    RenderingBias=System.Windows.Media.Effects.RenderingBias.Performance
                };
                resources["Lift.Shadow2"] = new System.Windows.Media.Effects.DropShadowEffect
                {
                    BlurRadius=6, ShadowDepth=2, Direction=270,
                    Opacity=0.0, Color=Color.FromRgb(0x1C,0x19,0x17),
                    RenderingBias=System.Windows.Media.Effects.RenderingBias.Performance
                };
                resources["Lift.ShadowPrimary"] = new System.Windows.Media.Effects.DropShadowEffect
                {
                    BlurRadius=4, ShadowDepth=1, Direction=270,
                    Opacity=0.0, Color=Color.FromRgb(0x1C,0x19,0x17),
                    RenderingBias=System.Windows.Media.Effects.RenderingBias.Performance
                };
            }
            else
            {
                SetLift("Lift.Canvas",           "#202020");
                SetLift("Lift.Surface",          "#0DFFFFFF");   // the same see-through card as CardSurface (takes the Mica tint)
                SetLift("Lift.Surface2",         "#15FFFFFF");  // hover: brighter
                SetLift("Lift.Border",           "#3A3A3A");  // a visible border on dark
                SetLift("Lift.Border2",          "#454545");
                SetLift("Lift.Text",             "#FFFFFF");
                SetLift("Lift.TextMuted",        "#D6D6D6");
                SetLift("Lift.TextSoft",         "#ABABAB");
                SetLift("Lift.TextDim",          "#9A9A9A");
                SetLift("Lift.AccentBrush",      accentHex);
                var acD = ParseHex(accentHex);
                resources["Lift.AccentHover"] = new SolidColorBrush(
                    Color.FromRgb(
                        (byte)Math.Min(255, acD.R + 30),
                        (byte)Math.Min(255, acD.G + 30),
                        (byte)Math.Min(255, acD.B + 30)));
                resources["Lift.AccentPress"] = new SolidColorBrush(
                    Color.FromRgb(
                        (byte)Math.Min(255, acD.R + 50),
                        (byte)Math.Min(255, acD.G + 50),
                        (byte)Math.Min(255, acD.B + 50)));
                SetLift("Lift.PrimaryBg",        "#FFFFFF");
                SetLift("Lift.PrimaryBgHover",   "#E6E6E6");
                SetLift("Lift.PrimaryBgPress",   "#D1D1D1");
                SetLift("Lift.PrimaryFg",        "#1B1B1B");
                SetLift("Lift.DangerText",       "#FCA5A5");
                SetLift("Lift.DangerBorder",     "#7F1D1D");
                SetLift("Lift.DangerHoverBg",    "#450A0A");
                SetLift("Lift.DangerHoverBorder","#B91C1C");
                SetLift("Lift.DangerPressBg",    "#7F1D1D");
                // Shadows dark
                resources["Lift.Shadow1"] = new System.Windows.Media.Effects.DropShadowEffect
                {
                    BlurRadius=6, ShadowDepth=1, Direction=270,
                    Opacity=0.0, Color=Colors.Black,
                    RenderingBias=System.Windows.Media.Effects.RenderingBias.Performance
                };
                resources["Lift.Shadow2"] = new System.Windows.Media.Effects.DropShadowEffect
                {
                    BlurRadius=12, ShadowDepth=2, Direction=270,
                    Opacity=0.0, Color=Colors.Black,
                    RenderingBias=System.Windows.Media.Effects.RenderingBias.Performance
                };
                resources["Lift.ShadowPrimary"] = new System.Windows.Media.Effects.DropShadowEffect
                {
                    BlurRadius=6, ShadowDepth=1, Direction=270,
                    Opacity=0.0, Color=Colors.Black,
                    RenderingBias=System.Windows.Media.Effects.RenderingBias.Performance
                };
            }
            // ────────────────────────────────────────────────────────────────

            void Set(string key, string hex)
            {
                try
                {
                    var color = (Color)ColorConverter.ConvertFromString(hex)!;
                    resources[key + "Color"] = color;
                    resources[key + "Brush"] = new SolidColorBrush(color);
                }
                catch (Exception ex) { AppLogger.Warning(ex, "ThemeManager.unknown"); }
            }

            void SetColor(string key, string hex)
            {
                try
                {
                    var c = (Color)ColorConverter.ConvertFromString(hex)!;
                    resources[key + "Color"] = c;
                    resources[key + "Brush"] = new SolidColorBrush(c);
                }
                catch (Exception ex) { AppLogger.Warning(ex, "ThemeManager.unknown"); }
            }

            // Base palette
            Set("BgDark",        t["BgDark"]);
            Set("BgCard",        t["BgCard"]);
            Set("BgHover",       t["BgHover"]);
            // Input background: white on Light (not hover blue), neutral on Dark
            SetColor("BgInput",  isLight ? "#FFFFFF" : t["BgHover"]);
            // Selection controls (dropdown/ComboBox): on Dark, BgInput (#1E2635) is almost identical to BgCard (#1C2431) and the
            // card outline has ~27% opacity -> the box looks flat and blends into the card. Slightly raised background + visible outline.
            SetColor("ControlFill",   isLight ? "#B3FFFFFF" : "#0FFFFFFF");   // Windows ControlFillColorDefault: see-through, so it takes the Mica tint like the cards
            SetColor("ControlStroke", isLight ? t["Border"] : "#3D3D3D");
            // choice controls (boxes, toggles, grouped buttons): visible outline and background in both themes
            SetColor("InputBorder", isLight ? "#8A8A8A" : "#6E6E6E");
            // outline-free buttons: a grey track + the chosen option as a lighter, raised pill;
            // ordinary buttons have a neutral background, slightly different from the card. Blue stays only on the main action.
            // ordinary buttons are "raised white" (as in Windows 11): white / grey-blue background, a fine darker outline at the bottom
            SetColor("SegTrack",    isLight ? "#EBEBEB" : "#1C1C1C");
            SetColor("SegOn",       isLight ? "#FFFFFF" : "#3A3A3A");
            SetColor("SelBorder",   isLight ? "#1F000000" : "#33FFFFFF");
            SetColor("BtnNeutral",        isLight ? "#FBFBFB" : "#2D2D2D");
            SetColor("BtnNeutralHover",   isLight ? "#F6F6F6" : "#323232");
            SetColor("BtnNeutralPressed", isLight ? "#F0F0F0" : "#272727");
            {
                var edge = new System.Windows.Media.LinearGradientBrush(
                    (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(isLight ? "#E5E5E5" : "#3B3B3B"),
                    (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(isLight ? "#CCCCCC" : "#303030"),
                    90);
                edge.Freeze();
                resources["BtnNeutralBorderBrush"] = edge;
            }
            // WPF-UI buttons (Secondary): the same colours, without the darker bottom outline
            foreach (var (k, src) in ButtonResourceMap)
                resources[k] = src == "" ? System.Windows.Media.Brushes.Transparent : resources[src];
            Set("Accent",        accentHex);
            Set("TextPrimary",   t["TextPrimary"]);
            Set("TextSecondary", t["TextSecondary"]);
            Set("Border",        t["Border"]);
            Set("Sidebar",       t["SidebarBg"]);
            Set("SidebarBg",     t["SidebarBg"]); // alias used by the badge BorderBrush in XAML

            // ── Card surfaces ────────────────────────────────────────────────
            // Dark: glass cards — translucent white over the aurora background. Light: plain white cards on an even page.
            // BgCard stays opaque, for popups, menus and dialogs that sit over other content.
            // Windows 11 card: CardBackgroundFillColorDefault / CardStrokeColorDefault (a faint fill and a fine edge, no shadow)
            SetColor("CardSurface",  isLight ? "#B3FFFFFF" : "#0DFFFFFF");
            // 21.12: Dark — a fine light edge (a black one vanished on the dark page); hover a little stronger
            SetColor("CardEdge",     isLight ? "#14000000" : "#14FFFFFF");
            SetColor("CardEdgeHover", isLight ? "#26000000" : "#2AFFFFFF");
            SetColor("CardFoot",     isLight ? "#06000000" : "#06FFFFFF");
            SetColor("CardFootLine", isLight ? "#0F000000" : "#0FFFFFFF");
            SetColor("CardHover",    isLight ? "#D9FFFFFF" : "#14FFFFFF");
            resources["CardHoverBg"] = resources["CardHoverBrush"];

            // ── One colour per component: the icon colour; no tile behind it (Windows look — icons sit on the card) ──
            SetColor("CompCpu",      isLight ? "#2563EB" : "#8FBBFF");
            SetColor("CompCpuTile", "#00FFFFFF");
            SetColor("CompGpu",      isLight ? "#7C3AED" : "#C4B5FD");
            SetColor("CompGpuTile", "#00FFFFFF");
            SetColor("CompRam",      isLight ? "#0F766E" : "#5EEAD4");
            SetColor("CompRamTile", "#00FFFFFF");
            SetColor("CompDisk",     isLight ? "#C2410C" : "#FDBA74");
            SetColor("CompDiskTile", "#00FFFFFF");
            SetColor("CompNet",      isLight ? "#0369A1" : "#7DD3FC");
            SetColor("CompNetTile", "#00FFFFFF");
            SetColor("CompOs",       isLight ? "#2563EB" : "#8FBBFF");
            SetColor("CompOsTile", "#00FFFFFF");

            // ── The page colour under everything, opaque on both themes: the desktop wallpaper must not tint the window through
            //    Mica, so the app looks the same on every monitor ─────────
            {
                _lastBgHex = t["BgDark"];
                ApplyMicaTint(resources);
            }
            // the unlit segments of the dials: a neutral grey that stays visible on the translucent Dark cards
            SetColor("GaugeTrack", isLight ? "#D6D6D6" : "#2EFFFFFF");

            // NavActive/NavActiveFg tinted by accent
            try
            {
                var ac = ParseHex(accentHex);
                if (isDark)
                {
                    // Dark: more visible — alpha 60 instead of 45
                    var navBg = Color.FromArgb(60, ac.R, ac.G, ac.B);
                    var navFg = Color.FromRgb(255, 255, 255);
                    resources["NavActiveColor"]   = navBg;
                    resources["NavActiveBrush"]   = new SolidColorBrush(navBg);
                    resources["NavActiveFgColor"] = navFg;
                    resources["NavActiveFgBrush"] = new SolidColorBrush(navFg);

                    var rim   = Color.FromArgb(90, ac.R, ac.G, ac.B);
                    var inner = Color.FromArgb(40, ac.R, ac.G, ac.B);
                    resources["NavActiveRimColor"]   = rim;
                    resources["NavActiveInnerColor"] = inner;
                    resources["NavActiveRimBrush"]   = new SolidColorBrush(rim);
                    resources["NavActiveInnerBrush"] = new SolidColorBrush(inner);
                }
                else
                {
                    // Light: pale accent with dark accent text — NEVER white on blue
                    var navBg = Color.FromArgb(18, ac.R, ac.G, ac.B);  // very subtle tint
                    var navFg = Color.FromRgb(
                        (byte)Math.Max(0, ac.R - 40),
                        (byte)Math.Max(0, ac.G - 40),
                        (byte)Math.Max(0, ac.B - 40));                  // darker accent

                    resources["NavActiveColor"]   = navBg;
                    resources["NavActiveBrush"]   = new SolidColorBrush(navBg);
                    resources["NavActiveFgColor"] = navFg;
                    resources["NavActiveFgBrush"] = new SolidColorBrush(navFg);

                    // Rim: accent left border — the visible indicator
                    var rim   = Color.FromArgb(255, ac.R, ac.G, ac.B);
                    var inner = Color.FromArgb(12, ac.R, ac.G, ac.B);
                    resources["NavActiveRimColor"]   = rim;
                    resources["NavActiveInnerColor"] = inner;
                    resources["NavActiveRimBrush"]   = new SolidColorBrush(rim);
                    resources["NavActiveInnerBrush"] = new SolidColorBrush(inner);
                }
            }
            catch
            {
                Set("NavActive",   t["NavActive"]);
                Set("NavActiveFg", t["NavActiveFg"]);
            }

            // Card border
            if (isDark)
            {
                try
                {
                    var bc = ParseHex(t["Border"]);
                    // opaque outline, visible on Dark (at 27 % opacity the cards were lost on the background)
                    var cardBorder = ParseHex("#1D1D1D");   // Windows card edge on dark: a little darker than the page
                    resources["CardBorderColor"] = cardBorder;
                    resources["CardBorderBrush"] = new SolidColorBrush(cardBorder);
                    var border2 = Color.FromArgb(220, bc.R, bc.G, bc.B);
                    resources["BorderColor"]  = border2;
                    resources["BorderBrush2"] = new SolidColorBrush(border2);
                }
                catch { Set("CardBorder", t["Border"]); }
            }
            else
            {
                Set("CardBorder", t["Border"]);
                // Light theme: also set BorderBrush2 to match the light border
                try
                {
                    var bc = ParseHex(t["Border"]);
                    resources["BorderColor"]  = bc;
                    resources["BorderBrush2"] = new SolidColorBrush(bc);
                }
                catch (Exception ex) { AppLogger.Warning(ex, "ThemeManager.unknown"); }

                // Light theme: replace card shadow — black shadows are invisible on light bg.
                // Blue Frost: an accent-tinted shadow, more visible, gives the cards real depth.
                try
                {
                    var ac = ParseHex(accentHex);
                    // Moderate bluish shadow — visible on the #EEF2F7 bg, not aggressive
                    resources["CardShadowEffect"] = new System.Windows.Media.Effects.DropShadowEffect
                    {
                        BlurRadius     = 16,
                        ShadowDepth    = 2,
                        Direction      = 270,
                        Color          = Color.FromRgb(
                            (byte)Math.Max(0, ac.R - 80),
                            (byte)Math.Max(0, ac.G - 60),
                            (byte)Math.Max(0, ac.B - 20)),
                        Opacity        = 0.0,   // Windows look: cards have no shadow
                        RenderingBias  = System.Windows.Media.Effects.RenderingBias.Performance,
                    };
                }
                catch (Exception ex) { AppLogger.Warning(ex, "ThemeManager.LightCardShadow"); }
            }

            Set("NavAccentBar", accentHex);

            // RowSelect
            try
            {
                var ac = ParseHex(accentHex);
                byte alpha = isLight ? (byte)55 : (byte)42;
                var rowSel = new SolidColorBrush(Color.FromArgb(alpha, ac.R, ac.G, ac.B));
                rowSel.Freeze();
                resources["RowSelectBrush"] = rowSel;
            }
            catch (Exception ex) { AppLogger.Warning(ex, "ThemeManager.unknown"); }

            // AccentHover
            try
            {
                var ac = ParseHex(accentHex);
                byte rh = (byte)Math.Min(255, ac.R + (isDark ? 30 : -20));
                byte gh = (byte)Math.Min(255, ac.G + (isDark ? 30 : -20));
                byte bh = (byte)Math.Min(255, ac.B + (isDark ? 30 : -20));
                var hover = new SolidColorBrush(Color.FromRgb(rh, gh, bh));
                hover.Freeze();
                resources["AccentHoverBrush"] = hover;
                resources["AccentHoverColor"] = Color.FromRgb(rh, gh, bh);
            }
            catch { resources["AccentHoverBrush"] = resources.Contains("AccentBrush") ? resources["AccentBrush"] : new SolidColorBrush(ParseHex(accentHex)); }

            Set("ActionGreen", isLight ? "#16A34A" : "#22C55E");
            Set("ActionRed",   isLight ? "#DC2626" : "#EF4444");

            resources["PrimaryButtonFgColor"] = System.Windows.Media.Colors.White;
            resources["PrimaryButtonFgBrush"] = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Colors.White);

            // PrimaryButton gradient — on Light the primary button gets an accent gradient; on Dark it stays solid (a gradient is
            // too intense on dark)
            if (isLight)
            {
                try
                {
                    var ac = ParseHex(accentHex);
                    // Gradient: accent -> darker accent (15% darker)
                    byte r2 = (byte)Math.Max(0, ac.R - 38);
                    byte g2 = (byte)Math.Max(0, ac.G - 38);
                    byte b2 = (byte)Math.Max(0, ac.B - 38);
                    var grad = new System.Windows.Media.LinearGradientBrush(
                        new System.Windows.Media.GradientStopCollection
                        {
                            new System.Windows.Media.GradientStop(Color.FromRgb(ac.R, ac.G, ac.B), 0.0),
                            new System.Windows.Media.GradientStop(Color.FromRgb(r2, g2, b2), 1.0),
                        },
                        new System.Windows.Point(0, 0),
                        new System.Windows.Point(1, 1));
                    resources["AccentBrush"] = grad;
                    resources["AccentTextBrush"] = grad;
                }
                catch (System.Exception __ignored) { SMDWin.Services.AppLogger.Swallowed(__ignored); /* falls back to the solid colour already set */ }
            }
            else
            {
                // Dark theme: lighten accent by ~20% for better visibility on dark backgrounds
                try
                {
                    var ac = ParseHex(accentHex);
                    byte rl = (byte)Math.Min(255, ac.R + 40);
                    byte gl = (byte)Math.Min(255, ac.G + 40);
                    byte bl = (byte)Math.Min(255, ac.B + 40);
                    var lightBrush = new System.Windows.Media.SolidColorBrush(Color.FromRgb(rl, gl, bl));
                    lightBrush.Freeze();
                    resources["AccentBrush"] = lightBrush;
                    resources["AccentColor"] = Color.FromRgb(rl, gl, bl);

                    byte rt = (byte)(ac.R + (255 - ac.R) * 0.45);
                    byte gt = (byte)(ac.G + (255 - ac.G) * 0.45);
                    byte bt = (byte)(ac.B + (255 - ac.B) * 0.45);
                    var textBrush = new System.Windows.Media.SolidColorBrush(Color.FromRgb(rt, gt, bt));
                    textBrush.Freeze();
                    resources["AccentTextBrush"] = textBrush;
                }
                catch (System.Exception __ignored) { SMDWin.Services.AppLogger.Swallowed(__ignored); /* falls back to the solid colour already set */ }
            }

            // ── Status colours: a single palette (the "SMD Win" design system) ─────
            // Good · Check · Problem · Info. On Light, small text is readable on the card (≥ 4.5 : 1).
            // All old names (StatusOk / StatusSuccess / Ok …) get the same colour, so a state never has different shades on
            // different pages.
            string good    = isLight ? "#15803D" : "#46C07A";
            string check   = isLight ? "#B45309" : "#F2A33A";
            string problem = isLight ? "#DC2626" : "#F26464";
            string info    = isLight ? "#2563EB" : "#5B9BFF";
            foreach (var n in StatusGoodNames)    Set(n, good);
            foreach (var n in StatusCheckNames)   Set(n, check);
            foreach (var n in StatusProblemNames) Set(n, problem);
            Set("StatusInfo", info);
            Set("StatusNa", isLight ? "#6B7280" : "#8B939E");
            try { SMDWin.Views.NeutralUnlessAlertConverter.SyncTheme(resources); } catch (System.Exception ex) { AppLogger.Debug($"NeutralUnlessAlert sync: {ex.Message}"); }

            // Semi-transparent overlay (replaces Background="#15FFFFFF" inline usages)
            var overlayAlpha = isLight ? (byte)20 : (byte)21;
            var overlayClr   = Color.FromArgb(overlayAlpha, 255, 255, 255);
            resources["BgOverlayColor"] = overlayClr;
            resources["BgOverlayBrush"] = new SolidColorBrush(overlayClr);

            // ── Design handoff tokens (from Theme.Dark.xaml / Theme.Light.xaml) ──
            resources["Ok50Brush"]       = new SolidColorBrush(Color.FromArgb(isLight ? (byte)20 : (byte)25, isLight ? (byte)22  : (byte)34,  isLight ? (byte)163 : (byte)211, isLight ? (byte)74  : (byte)153));
            resources["Warn50Brush"]     = new SolidColorBrush(Color.FromArgb(isLight ? (byte)20 : (byte)25, isLight ? (byte)217 : (byte)251, isLight ? (byte)119 : (byte)191, isLight ? (byte)6   : (byte)36));
            resources["Crit50Brush"]     = new SolidColorBrush(Color.FromArgb(isLight ? (byte)20 : (byte)25, isLight ? (byte)220 : (byte)248, isLight ? (byte)38  : (byte)113, isLight ? (byte)38  : (byte)113));
            resources["InkBrush"]        = resources.Contains("TextPrimaryBrush")   ? resources["TextPrimaryBrush"]   : new SolidColorBrush(ParseHex(isLight ? "#161821" : "#F1F2F6"));
            resources["Ink2Brush"]       = resources.Contains("TextSecondaryBrush") ? resources["TextSecondaryBrush"] : new SolidColorBrush(ParseHex(isLight ? "#3A3D49" : "#C7CAD4"));
            resources["Ink3Brush"]       = new SolidColorBrush(ParseHex(isLight ? "#6B7280" : "#8E94A3"));
            resources["Ink4Brush"]       = new SolidColorBrush(ParseHex(isLight ? "#9CA3AF" : "#5E6473"));
            // Sidebar active item background — uses actual accent color
            var accentForSb = ParseHex(accentHex);
            // the active sidebar item (chosen, mockup "stilul 1 – pastilă tonală"): a flat tonal pill — a faint tint of the
            // accent, no glass, no shadow, no outline, 10 px corners; the icon in the accent, the text dark (Light) / light (Dark) and
            // SemiBold. Dark uses the middle step (26 %) — the lower one did not stand out on the dark menu.
            {
                // Windows navigation: a faint neutral highlight (the accent is the short bar on the left, in the button template)
                var pill = new SolidColorBrush(ParseHex(isLight ? "#0F000000" : "#14FFFFFF"));
                pill.Freeze();
                resources["SbItemActiveBase"] = pill;
                resources["SbItemActiveBg"]   = pill;
                resources["SbItemActiveEdge"] = new SolidColorBrush(Colors.Transparent);
                resources["SbItemActiveShadowColor"] = Colors.Transparent;
                resources["SbItemActiveShadowOpacity"] = 0.0;
                resources["SbItemActiveIconBrush"] = new SolidColorBrush(ParseHex(accentHex));
            }
            resources["SbItemActivePillFg"] = new SolidColorBrush(ParseHex(isLight ? "#15181D" : "#ECEEF1"));
            resources["SbItemActiveFg"]  = resources.Contains("AccentBrush") ? resources["AccentBrush"] : new SolidColorBrush(accentForSb);
            var railLight = Color.FromArgb(255,
                (byte)Math.Min(255, accentForSb.R + (255 - accentForSb.R) * 0.25),
                (byte)Math.Min(255, accentForSb.G + (255 - accentForSb.G) * 0.25),
                (byte)Math.Min(255, accentForSb.B + (255 - accentForSb.B) * 0.25));
            resources["SbRailBrush"] = new LinearGradientBrush
            {
                StartPoint = new System.Windows.Point(0, 0),
                EndPoint   = new System.Windows.Point(0, 1),
                GradientStops = new GradientStopCollection
                {
                    new GradientStop(accentForSb, 0.0),
                    new GradientStop(railLight,   1.0),
                }
            };
            var railLighter = Color.FromArgb(255,
                (byte)Math.Min(255, accentForSb.R + (255 - accentForSb.R) * 0.42),
                (byte)Math.Min(255, accentForSb.G + (255 - accentForSb.G) * 0.42),
                (byte)Math.Min(255, accentForSb.B + (255 - accentForSb.B) * 0.42));
            resources["AccentSwitchGradientBrush"] = new LinearGradientBrush
            {
                StartPoint = new System.Windows.Point(0, 0),
                EndPoint   = new System.Windows.Point(0.25, 1),
                GradientStops = new GradientStopCollection
                {
                    new GradientStop(railLighter, 0.0),
                    new GradientStop(accentForSb, 1.0),
                }
            };
            Set("ChartOrange", isLight ? "#EA580C" : "#F97316");
            // ─────────────────────────────────────────────────────────────────────

            var accentBase = ParseHex(accentHex);
            resources["AccentGradientBrush"] = new System.Windows.Media.SolidColorBrush(accentBase);
            resources["AccentColor"] = accentBase;
            resources["AccentBrush"] = new System.Windows.Media.SolidColorBrush(accentBase);
            // Data colour (charts, dials, bars): the accent, except accents that resemble a status.
            {
                var dataColor = style switch
                {
                    "Graphite" => ParseHex(isLight ? "#9A4F22" : "#DC9A6C"),   // Metal (S169): copper on titanium
                    "Duotone"  => ParseHex(isLight ? "#564FD0" : "#9A94FF"),
                    "Sections" => accentBase,
                    _ => IsStatusLikeAccent(accentBase) ? ParseHex(isLight ? "#2563EB" : "#5B9BFF") : accentBase,
                };
                var dataBrush = new SolidColorBrush(dataColor); dataBrush.Freeze();
                var dataSoft  = new SolidColorBrush(Color.FromArgb(isLight ? (byte)0x18 : (byte)0x22, dataColor.R, dataColor.G, dataColor.B)); dataSoft.Freeze();
                resources["DataColor"]     = dataColor;
                resources["DataBrush"]     = dataBrush;
                resources["DataSoftBrush"] = dataSoft;
                // the far end of the data gradient (dials go from DataColor to this colour along the arc; charts fade into it)
                resources["DataEndColor"]  = style switch
                {
                    "Graphite" => ParseHex(isLight ? "#C9B19C" : "#7A6455"),   // the copper fades into the metal
                    "Duotone"  => ParseHex(isLight ? "#4F46E5" : "#818CF8"),
                    "Sections" => Lighten(dataColor, isLight ? 0.35 : 0.25),
                    _ => ParseHex(isLight ? "#8B5CF6" : "#A78BFA"),
                };
                SetDataTip(resources, dataColor, style switch
                {
                    "Graphite" => ParseHex(isLight ? "#CF9440" : "#FFDCA6"),   // copper → brass
                    "Duotone"  => ParseHex(isLight ? "#B03FC4" : "#E08CF0"),   // indigo → orchid
                    _ => TipOf(dataColor, isLight),
                });
            }
            resources["GreenGradientBrush"]   = new System.Windows.Media.SolidColorBrush(ParseHex("#107C10"));
            resources["RedGradientBrush"]     = new System.Windows.Media.SolidColorBrush(ParseHex("#C42B1C"));
            resources["PurpleGradientBrush"]  = new System.Windows.Media.SolidColorBrush(accentBase);
            resources["OutlineGradientBrush"] = new System.Windows.Media.SolidColorBrush(Colors.Transparent);

            // Throttle banner
            if (isLight)
            {
                SetColor("ThrottleBannerBg",    "#FEF9C3");
                SetColor("ThrottleBannerBorder", "#CA8A04");
                SetColor("ThrottleBannerFg",     "#713F12");
            }
            else
            {
                SetColor("ThrottleBannerBg",    "#7F1D1D");
                SetColor("ThrottleBannerBorder", "#EF4444");
                SetColor("ThrottleBannerFg",     "#FCA5A5");
            }

            if (isLight)
            {
                SetColor("StatusOkBg",    "#DCFCE7");  // light green (green-100)
                SetColor("StatusWarnBg",  "#FEF3C7");  // light yellow (amber-100)
                SetColor("StatusCritBg",  "#FEE2E2");  // light red (red-100)
                SetColor("StatusErrorBg", "#FEE2E2");
            }
            else
            {
                SetColor("StatusOkBg",    "#14532D");
                SetColor("StatusWarnBg",  "#451A03");
                SetColor("StatusCritBg",  "#450A0A");
                SetColor("StatusErrorBg", "#7F1D1D");
            }

            // DataGrid row colors
            SetColor("RowSeparator", isLight ? "#EAEAEA" : "#2E2E2E");
            SetColor("RowAlt",       isLight ? "#05000000" : "#06FFFFFF");  // more visible alternating rows
            SetColor("RowHover",     isLight ? "#0A000000" : "#0FFFFFFF");
            SetColor("TableHeaderBg",isLight ? "#F7F7F7"   : "#06FFFFFF");  // stronger header bg

            // Sidebar (and title bar) hover — a quiet neutral tint, not blue: the colour stays for the selected page only
            {
                var sideHov = isLight
                    ? Color.FromArgb(0x0D, 0x0F, 0x17, 0x2A)    // ~5 % slate on the light menu (#0D0F172A)
                    : Color.FromArgb(0x0F, 0xFF, 0xFF, 0xFF);   // ~6 % white on the dark menu (#0FFFFFFF)
                resources["SidebarHoverColor"] = sideHov;
                resources["SidebarHoverBrush"] = new SolidColorBrush(sideHov);
            }

            // Sidebar gradient (metal brush accent-tinted, 4 stopuri)
            // Windows look: a flat menu in the page colour (no accent glint)
            var (sTop, sMidHi, sMid, sBot) = (t["SidebarBg"], t["SidebarBg"], t["SidebarBg"], t["SidebarBg"]);
            resources["_SidebarTopHex"]   = sTop;
            resources["_SidebarMidHiHex"] = sMidHi;
            resources["_SidebarMidHex"]   = sMid;
            resources["_SidebarBotHex"]   = sBot;
            resources["_SidebarIsColorful"] = false;

            // Sidebar border accent-tinted
            try
            {
                var ac = ParseHex(accentHex);
                // Glass Border: right accent line — more visible alpha
                var sideBorder = Colors.Transparent;   // Windows look: no line between the menu and the page
                resources["SidebarBorderColor"] = sideBorder;
                resources["SidebarBorderBrush"] = new SolidColorBrush(sideBorder);
            }
            catch (Exception ex) { AppLogger.Warning(ex, "ThemeManager.unknown"); }

            SetColor("NavCatFg", isLight ? "#616161" : "#A0A0A0");   // the menu group titles: muted, but about 4.5:1 on the sidebar (the labels are drawn at 75% opacity)

            // Relief colours for the active nav item
            // Light: rim = pure white (bright highlight), inner = very pale blue
            // Dark:  rim = subtle accent, inner = darker than outer
            try
            {
                var ac = ParseHex(accentHex);
                Color rim, inner;
                if (isLight)
                {
                    rim   = Color.FromArgb(255, 255, 255, 255);
                    inner = Color.FromArgb(255, 0xEA, 0xEA, 0xEA);
                }
                else
                {
                    rim   = Color.FromArgb(55, ac.R, ac.G, ac.B);
                    inner = Color.FromArgb(255, 0x2D, 0x2D, 0x2D);
                }
                resources["NavActiveRimColor"]   = rim;
                resources["NavActiveInnerColor"] = inner;
                resources["NavActiveRimBrush"]   = new SolidColorBrush(rim);
                resources["NavActiveInnerBrush"] = new SolidColorBrush(inner);
            }
            catch
            {
                SetColor("NavActiveRimColor",   isLight ? "#FFFFFF" : "#1E3A5F");
                SetColor("NavActiveInnerColor", isLight ? "#EBF4FF" : "#0E1E38");
            }
            try
            {
                var c = ParseHex(t["ChartGreen"]);
                resources["ChartGreenColor"] = c;
                resources["ChartGreenBrush"] = new SolidColorBrush(c);
            }
            catch (Exception ex) { AppLogger.Warning(ex, "ThemeManager.unknown"); }

            // Sidebar text — high contrast on a white/frost sidebar
            try
            {
                // the pages not selected: text and icon in the secondary grey (sidebar decision) — about 7:1 on the Light menu,
                // 7.5:1 on the Dark one; the selected page stands out by its tinted pill, not by a brighter grey everywhere else
                var c = ParseHex(isLight ? "#1B1B1B" : "#FFFFFF");   // Windows menu: the items in the primary text colour
                resources["SidebarTextColor"] = c;
                resources["SidebarTextBrush"] = new SolidColorBrush(c);
            }
            catch (Exception ex) { AppLogger.Warning(ex, "ThemeManager.unknown"); }
            try
            {
                // On Light: slate-900 (#0F172A) — almost black, maximum contrast
                // On Dark:  bluish white (#F4F8FF) — very visible on dark
                var c = ParseHex(isLight ? "#1B1B1B" : "#FFFFFF");
                resources["SidebarTextPrimaryColor"] = c;
                resources["SidebarTextPrimaryBrush"] = new SolidColorBrush(c);
            }
            catch (Exception ex) { AppLogger.Warning(ex, "ThemeManager.unknown"); }

            // Toast
            try
            {
                var bg = ParseHex(t["BgDark"]);
                var toastBg = Color.FromArgb(210, bg.R, bg.G, bg.B);
                resources["ToastBgColor"]  = toastBg;
                resources["ToastBgBrush"]  = new SolidColorBrush(toastBg);
                var toastBorder = isLight
                    ? Color.FromArgb(80,  0,   0,   0)
                    : Color.FromArgb(68, 255, 255, 255);
                resources["ToastBorderBrush"] = new SolidColorBrush(toastBorder);
            }
            catch (Exception ex) { AppLogger.Warning(ex, "ThemeManager.unknown"); }

            // Warning banner
            try
            {
                var warnBg = isLight ? ParseHex("#D97706") : ParseHex("#EF7C00");
                resources["WarningBannerBgColor"]  = warnBg;
                resources["WarningBannerBgBrush"]  = new SolidColorBrush(warnBg);
            }
            catch (Exception ex) { AppLogger.Warning(ex, "ThemeManager.unknown"); }

            // the page title: the text colour (Spectrum: the page colour, ApplyStyleExtras / ApplySectionAccent)
            resources["PageTitleBrush"] = resources.Contains("TextPrimaryBrush") ? resources["TextPrimaryBrush"] : new SolidColorBrush(ParseHex(isLight ? "#15181D" : "#F1F2F6"));
            ApplyStyleExtras(style, isLight, accentHex, resources);

            try { resources.EndInit(); }
            catch (Exception ex) { AppLogger.Debug($"ThemeManager EndInit: {ex.Message}"); }

            if (brushesBefore != null) NoteReplacedBrushes(brushesBefore, resources);

            if (isAppDict)
            {
                RaiseThemeChanged("theme");
            }

            if (isAppDict) _lastAppliedSignature = signature;
        }

        private static string? _lastAppliedSignature;

        // ── Brushes left over from the previous theme ──────────────────────────────────────────
        // On every theme change the brushes in the resources are new objects. Elements bound through DynamicResource /
        // SetResourceReference get them automatically; those to which code assigned a brush taken from the resources once
        // (x.Foreground = FindResource("TextPrimaryBrush")) keep the old object — text or icons in the previous theme's colour.
        // This remembers which old object belongs to which key, so the window can bind them to the resource again
        // (MainWindow.RefreshThemedIcons).
        private static readonly Dictionary<System.Windows.Media.Brush, string> _staleBrushes = new(new SameObject());

        /// <summary>Compares brushes as objects (same instance), not by colour: two different brushes can have the same colour.</summary>
        private sealed class SameObject : IEqualityComparer<System.Windows.Media.Brush>
        {
            public bool Equals(System.Windows.Media.Brush? a, System.Windows.Media.Brush? b) => ReferenceEquals(a, b);
            public int GetHashCode(System.Windows.Media.Brush b) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(b);
        }

        /// <summary>If the brush is an object left over from an earlier theme, returns the key of the resource it came from.</summary>
        public static bool TryGetStaleBrushKey(System.Windows.Media.Brush brush, out string key) => _staleBrushes.TryGetValue(brush, out key!);

        /// <summary>true if at least one theme brush has been replaced since start.</summary>
        public static bool HasStaleBrushes => _staleBrushes.Count > 0;

        // The shared system brushes (Brushes.Transparent, Brushes.White …) are the same objects that XAML uses for
        // Background="Transparent" everywhere. If a theme resource was one of them, it must not be remembered as "stale":
        // every transparent panel would then be bound to that resource after the next theme change (and painted with it).
        private static readonly HashSet<System.Windows.Media.Brush> _sharedBrushes = BuildSharedBrushes();

        private static HashSet<System.Windows.Media.Brush> BuildSharedBrushes()
        {
            var set = new HashSet<System.Windows.Media.Brush>(new SameObject());
            try
            {
                foreach (var p in typeof(System.Windows.Media.Brushes).GetProperties(
                             System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static))
                    if (p.GetValue(null) is System.Windows.Media.Brush b) set.Add(b);
            }
            catch (System.Exception ex) { AppLogger.Debug($"ThemeManager.BuildSharedBrushes: {ex.Message}"); }
            return set;
        }

        private static bool IsSharedBrush(System.Windows.Media.Brush b) =>
            _sharedBrushes.Contains(b) || (b is SolidColorBrush sc && sc.Color.A == 0);

        private static Dictionary<string, System.Windows.Media.Brush> SnapshotBrushes(ResourceDictionary resources)
        {
            var map = new Dictionary<string, System.Windows.Media.Brush>();
            try
            {
                foreach (var k in resources.Keys)
                    if (k is string name && resources[k] is System.Windows.Media.Brush b) map[name] = b;
            }
            catch (System.Exception ex) { AppLogger.Debug($"ThemeManager.SnapshotBrushes: {ex.Message}"); }
            return map;
        }

        private static void NoteReplacedBrushes(Dictionary<string, System.Windows.Media.Brush> before, ResourceDictionary resources)
        {
            try
            {
                if (_staleBrushes.Count > 4000) _staleBrushes.Clear();   // many theme changes in a row: it must not grow forever
                foreach (var (name, old) in before)
                    if (resources.Contains(name) && resources[name] is System.Windows.Media.Brush now && !ReferenceEquals(now, old)
                        && !IsSharedBrush(old))
                        _staleBrushes[old] = name;
            }
            catch (System.Exception ex) { AppLogger.Debug($"ThemeManager.NoteReplacedBrushes: {ex.Message}"); }
        }


        // ── DWM ───────────────────────────────────────────────────────────────
        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct MARGINS { public int Left, Right, Top, Bottom; }

        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS margins);

        private const int DWMWA_CAPTION_COLOR           = 35;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE  = 20;
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWCP_ROUND                   = 2;
        private const int DWMWCP_ROUNDSMALL              = 3;
        private const int DWMWA_SYSTEMBACKDROP_TYPE      = 38;
        private const int DWMWA_MICA_EFFECT              = 1029;
        private const int DWM_SYSTEMBACKDROP_MICA        = 2;
        private const int DWM_SYSTEMBACKDROP_NONE        = 1;

        public static void ApplyRoundedCorners(IntPtr hwnd, bool small = false)
        {
            try
            {
                int pref = small ? DWMWCP_ROUNDSMALL : DWMWCP_ROUND;
                DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int));
            }
            catch (Exception ex) { AppLogger.Warning(ex, "ThemeManager.unknown"); }
        }

        public static void SetCaptionColor(IntPtr hwnd, string hex)
        {
            try
            {
                var color = (Color)ColorConverter.ConvertFromString(hex)!;
                int colorref = (color.B << 16) | (color.G << 8) | color.R;
                DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref colorref, sizeof(int));
            }
            catch (Exception ex) { AppLogger.Warning(ex, "ThemeManager.unknown"); }
        }

        public static void ApplyTitleBarColor(IntPtr hwnd, string rawThemeName)
        {
            try
            {
                string themeName = Normalize(rawThemeName);
                bool dark = IsDark(themeName);
                int darkMode = dark ? 1 : 0;
                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkMode, sizeof(int));

                bool useMica = SettingsService.Current.UseMica && IsWindows11() && StyleName != "Graphite";
                if (useMica)
                {
                    int colorNone = unchecked((int)0xFFFFFFFE);
                    DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref colorNone, sizeof(int));
                }
                else
                {
                    if (!Themes.TryGetValue(themeName, out var t)) return;
                    string hex = IsLight(themeName) ? t["BgDark"] : t["SidebarBg"];
                    var color  = (Color)ColorConverter.ConvertFromString(hex)!;
                    int colorref = (color.B << 16) | (color.G << 8) | color.R;
                    DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref colorref, sizeof(int));
                }
            }
            catch (Exception ex) { AppLogger.Warning(ex, "ThemeManager.unknown"); }
        }


        private static string _lastBgHex = "#202020";

        /// <summary>
        /// The page colour under everything. On Windows 11 Mica (the backdrop) shows through; Settings › "Window transparency"
        /// lays the theme colour over it, 0–70 % (Windows itself has no strength setting for Mica). Elsewhere: opaque.
        /// </summary>
        public static void ApplyMicaTint(ResourceDictionary resources)
        {
            var bg = ParseHex(_lastBgHex);
            int pct = Math.Clamp(SettingsService.Current.MicaTintPercent, 0, 70);
            resources["AuroraBaseBrush"] = IsWindows11()
                ? new SolidColorBrush(Color.FromArgb((byte)Math.Round(pct * 2.55), bg.R, bg.G, bg.B))
                : new SolidColorBrush(Color.FromRgb(bg.R, bg.G, bg.B));
        }

        public static bool IsWindows11()
        {
            try
            {
                var v = Environment.OSVersion.Version;
                if (v.Major == 10 && v.Build >= 22000) return true;
                using var key = Microsoft.Win32.Registry.LocalMachine
                    .OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
                if (key?.GetValue("CurrentBuildNumber") is string buildStr &&
                    int.TryParse(buildStr, out int build) && build >= 22000) return true;
                return false;
            }
            catch { return false; }
        }

        public static double MicaLayerOpacity { get; set; } = 1.0;

        public static void ApplyMica(IntPtr hwnd, bool enable, bool isDark)
        {
            if (!IsWindows11()) return;
            try
            {
                int darkMode = isDark ? 1 : 0;
                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkMode, sizeof(int));

                var v = Environment.OSVersion.Version;
                if (v.Build >= 22621)
                {
                    int backdrop = enable ? DWM_SYSTEMBACKDROP_MICA : DWM_SYSTEMBACKDROP_NONE;
                    DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, sizeof(int));
                }
                else
                {
                    int mica = enable ? 1 : 0;
                    DwmSetWindowAttribute(hwnd, DWMWA_MICA_EFFECT, ref mica, sizeof(int));
                }

                if (enable)
                {
                    var margins = new MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
                    DwmExtendFrameIntoClientArea(hwnd, ref margins);
                }
                else
                {
                    var margins = new MARGINS { Left = 0, Right = 0, Top = 0, Bottom = 0 };
                    DwmExtendFrameIntoClientArea(hwnd, ref margins);
                }
            }
            catch (Exception ex) { AppLogger.Warning(ex, "ThemeManager.unknown"); }
        }

        // ── Custom Accent (compat API) ────────────────────────────────────────
        private static string? _customAccentHex = null;

        // ── Helpers ───────────────────────────────────────────────────────────
        public static Color ParseHex(string hex)
            => (Color)ColorConverter.ConvertFromString(hex)!;


        // ── Per-page nav accent colors ────────────────────────────────────────
        public static readonly Dictionary<string, string> NavPageAccents = new()
        {
            ["Dashboard"]   = "#3B82F6",
            ["Hardware"]    = "#8B5CF6",
            ["SysInfo"]     = "#8B5CF6",
            ["Diagnose"]    = "#10B981",
            ["Crash"]       = "#EF4444",
            ["Events"]      = "#F59E0B",
            ["Drivers"]     = "#06B6D4",
            ["Storage"]     = "#F97316",
            ["RAM"]         = "#A855F7",
            ["Network"]     = "#14B8A6",
            ["Services"]    = "#6366F1",
            ["Apps"]        = "#EC4899",
            ["Tools"]       = "#84CC16",
            ["Settings"]    = "#94A3B8",
            ["About"]       = "#64748B",
        };

        public static void SetNavPageAccent(string pageTag, ResourceDictionary resources)
        {
            if (StyleName == "Sections" && SectionColors.ContainsKey(pageTag)) ApplySectionAccent(pageTag, resources);
            if (!NavPageAccents.ContainsKey(pageTag)) return;
            try
            {
                // Windows look: every page uses the one accent colour (no colour per page)
                var c = resources["AccentColor"] is Color ac ? ac : ParseHex(GetAccentHex(SettingsService.Current.AccentName));
                resources["NavPageAccentColor"] = c;
                resources["NavPageAccentBrush"] = new SolidColorBrush(c);
                resources["NavPageActiveBgBrush"] = new SolidColorBrush(Color.FromArgb(30, c.R, c.G, c.B));
            }
            catch (Exception ex) { AppLogger.Warning(ex, "ThemeManager.unknown"); }
        }

        // ── Theme styles (S160): Blue · Graphite · Duotone · Sections, each on Light and Dark ─────────────────────────────

        /// <summary>The chosen style; anything unknown is the classic Blue.</summary>
        public static string StyleName => SettingsService.Current.ThemeStyle is "Graphite" or "Duotone" or "Sections" ? SettingsService.Current.ThemeStyle : "Blue";

        /// <summary>The accent in use after the style (Sections: the colour of the open page).</summary>
        public static string CurrentAccentHex { get; private set; } = "#1D6FE8";

        /// <summary>Graphite on Dark has a light grey accent: the text on it is dark.</summary>
        public static bool OnAccentIsDark => false;   // Graphite on Dark now uses a mid grey (#71717A) that takes white text

        private static string _sectionPage = "Dashboard";

        /// <summary>True while ThemeChanged is raised for a page colour (Spectrum), not for a new theme.</summary>
        public static bool AccentOnlyChange { get; private set; }

        /// <summary>Sections: one colour per page (Light, Dark). No green, amber or red — those are for states only.</summary>
        public static readonly Dictionary<string, (string Light, string Dark)> SectionColors = new()
        {
            ["Dashboard"] = ("#4F46E5", "#818CF8"),
            ["SysInfo"]   = ("#2563EB", "#60A5FA"),
            ["Stress"]    = ("#7C3AED", "#A78BFA"),
            ["Benchmark"] = ("#DB2777", "#F472B6"),
            ["Disk"]      = ("#0891B2", "#22D3EE"),
            ["Storage"]   = ("#0891B2", "#22D3EE"),
            ["Ram"]       = ("#9333EA", "#C084FC"),
            ["RAM"]       = ("#9333EA", "#C084FC"),
            ["Battery"]   = ("#C026D3", "#E879F9"),
            ["Network"]   = ("#0284C7", "#38BDF8"),
            ["Apps"]      = ("#4338CA", "#818CF8"),
            ["Services"]  = ("#6D28D9", "#A78BFA"),
            ["Processes"] = ("#1D4ED8", "#60A5FA"),
            ["Startup"]   = ("#BE185D", "#F472B6"),
            ["Tools"]     = ("#0E7490", "#22D3EE"),
            ["Events"]    = ("#6366F1", "#818CF8"),
            ["Crash"]     = ("#A21CAF", "#E879F9"),
            ["Drivers"]   = ("#0369A1", "#38BDF8"),
            ["Settings"]  = ("#4F46E5", "#818CF8"),
        };

        /// <summary>
        /// The colour the far end of dials, bars and chart lines leans towards: a neighbour of the data colour (its hue turned by
        /// 22° towards the lighter side of the wheel) and a little brighter, so any accent gets a tip that belongs to it.
        /// </summary>
        internal static Color TipOf(Color c, bool isLight)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
            if (d < 0.02) return Lighten(c, isLight ? 0.25 : 0.4);   // grey has no hue
            double h = max == r ? 60 * (((g - b) / d) % 6) : max == g ? 60 * ((b - r) / d + 2) : 60 * ((r - g) / d + 4);
            if (h < 0) h += 360;
            // towards yellow (60°) or cyan (180°), whichever is nearer: the hues the eye sees as brighter
            double Turn(double target) { double x = (target - h + 540) % 360 - 180; return x; }
            double t1 = Turn(60), t2 = Turn(180), t = Math.Abs(t1) < Math.Abs(t2) ? t1 : t2;
            h = (h + Math.Clamp(t, -22, 22) + 360) % 360;
            double v = Math.Min(1, max * (isLight ? 1.06 : 1.0)), sat = max <= 0 ? 0 : d / max * (isLight ? 0.92 : 0.72);
            double C = v * sat, X = C * (1 - Math.Abs(h / 60 % 2 - 1)), m = v - C;
            var (R, G, B) = h < 60 ? (C, X, 0.0) : h < 120 ? (X, C, 0.0) : h < 180 ? (0.0, C, X) : h < 240 ? (0.0, X, C) : h < 300 ? (X, 0.0, C) : (C, 0.0, X);
            byte Q(double x) => (byte)Math.Round(Math.Clamp(x + m, 0, 1) * 255);
            return Color.FromRgb(Q(R), Q(G), Q(B));
        }

        /// <summary>Writes the tip colour and the brush of the level bars (the data colour with the tinted tip).</summary>
        private static void SetDataTip(System.Windows.ResourceDictionary r, Color data, Color tip)
        {
            r["DataTipColor"] = tip;
            var bar = new System.Windows.Media.LinearGradientBrush(SMDWin.Views.DataInk.Stops(data, tip), new System.Windows.Point(0, 0), new System.Windows.Point(1, 0));
            bar.Freeze();
            r["DataBarBrush"] = bar;
        }

        public static string SectionHex(string page, bool isLight) =>
            SectionColors.TryGetValue(page, out var c) ? (isLight ? c.Light : c.Dark) : (isLight ? "#4F46E5" : "#818CF8");

        private static Color Lighten(Color c, double t) =>
            Color.FromRgb((byte)(c.R + (255 - c.R) * t), (byte)(c.G + (255 - c.G) * t), (byte)(c.B + (255 - c.B) * t));

        private static Dictionary<string, string> Styled(Dictionary<string, string> t, string style, bool isLight)
        {
            if (style == "Blue") return t;
            var d = new Dictionary<string, string>(t);
            void O(string light, string dark, params string[] keys) { foreach (var k in keys) d[k] = isLight ? light : dark; }
            switch (style)
            {
                case "Graphite":   // shown as "Metal" (S169): titanium greys, clean aluminium menu, copper accents
                    O("#ECEEF1", "#17181B", "BgDark");
                    O("#FFFFFF", "#24272C", "BgCard");
                    O("#E6E9ED", "#2C3036", "BgHover");
                    O("#15181D", "#F3F4F6", "TextPrimary");
                    O("#565D67", "#A7ADB5", "TextSecondary");
                    O("#D6DBE0", "#353940", "Border");
                    O("#E6E9ED", "#1F2125", "SidebarBg");
                    O("#E1E5EA", "#33363C", "NavActive");
                    break;
                case "Duotone":
                    O("#F3F6FB", "#0B1020", "BgDark");
                    O("#FFFFFF", "#151A2E", "BgCard");     // S170: a muted indigo — the saturated one looked like a bug next to the cards
                    O("#EAF0F8", "#1B2139", "BgHover");
                    O("#141A2E", "#E6ECFF", "TextPrimary");
                    O("#4B5578", "#A3AFCF", "TextSecondary");
                    O("#DDE3EF", "#262E4D", "Border");
                    O("#3B3790", "#2F2B6E", "SidebarBg");
                    break;
                case "Sections":
                    O("#F6F6FB", "#121320", "BgDark");
                    O("#FFFFFF", "#1E1F33", "BgCard");
                    O("#EFEFF7", "#25263D", "BgHover");
                    O("#5F6180", "#A3A5C2", "TextSecondary");
                    O("#E3E3EE", "#2E3050", "Border");
                    break;
            }
            return d;
        }

        private static string StyleAccentHex(string style, bool isLight, string blueAccent) => style switch
        {
            "Graphite" => isLight ? "#B0683A" : "#D08A5A",
            "Duotone"  => isLight ? "#4F46E5" : "#818CF8",
            "Sections" => SectionHex(_sectionPage, isLight),
            _ => blueAccent,
        };

        /// <summary>What the style changes beyond the palette: the Duotone menu, the text on a light accent.</summary>
        /// <summary>Keys only Metal / Duotone set (the base Apply does not): removed again for the other styles.</summary>
        private static readonly string[] StyleOnlyKeys =
        {
            "AccentButtonBackground", "AccentButtonBackgroundPointerOver", "AccentButtonBackgroundPressed", "AccentButtonForeground",
            "AccentControlElevationBorderBrush", "StyleSidebarBrush", "DuotoneSidebarBrush",
        };

        private static LinearGradientBrush Grad(double angle, params (string Hex, double At)[] stops)
        {
            var rad = angle * Math.PI / 180;
            var g = new LinearGradientBrush();
            // angles as in CSS: 180 = top → bottom, 90 = left → right
            g.StartPoint = new System.Windows.Point(0.5 - Math.Sin(rad) * 0.5, 0.5 + Math.Cos(rad) * 0.5);
            g.EndPoint   = new System.Windows.Point(0.5 + Math.Sin(rad) * 0.5, 0.5 - Math.Cos(rad) * 0.5);
            foreach (var (hex, at) in stops) g.GradientStops.Add(new GradientStop(ParseHex(hex), at));
            g.Freeze();
            return g;
        }

        private static void ApplyStyleExtras(string style, bool isLight, string accentHex, ResourceDictionary r)
        {
            SolidColorBrush B(string hex) { var b = new SolidColorBrush(ParseHex(hex)); b.Freeze(); return b; }
            foreach (var k in StyleOnlyKeys) if (r.Contains(k)) r.Remove(k);
            r["SbItemActiveMargin"] = new Thickness(6, 3, 6, 3);
            r["SbItemActiveRadius"] = new CornerRadius(5);
            r["SbItemActiveMarkOpacity"] = 1.0;
            if (style == "Graphite") ApplyMetal(isLight, r);
            if (style == "Duotone")
            {
                // U1 (S169): the whole menu is an indigo → violet → teal gradient with a soft light in the corner, white text;
                // the buttons, switches and dials run indigo → cyan
                // S170: the same colours, about half as saturated (Paul: strident on both themes)
                var side = isLight
                    ? Grad(175, ("#3B3790", 0), ("#4A3487", 0.55), ("#1F4E66", 1.2))
                    : Grad(175, ("#2F2B6E", 0), ("#3A2A6B", 0.55), ("#173A52", 1.2));
                // one surface for cards and tables: the opaque card colour (tables were indigo, cards navy)
                if (!isLight) { r["CardSurfaceBrush"] = B("#151A2E"); r["CardEdgeBrush"] = B("#232B48"); }
                r["DuotoneSidebarBrush"] = side;
                r["StyleSidebarBrush"] = side;
                r["AccentButtonBackground"] = isLight ? Grad(100, ("#4F46E5", 0), ("#0891B2", 1)) : Grad(100, ("#6366F1", 0), ("#0E9FBF", 1));
                r["AccentButtonBackgroundPointerOver"] = isLight ? Grad(100, ("#5B53EE", 0), ("#0EA5C8", 1)) : Grad(100, ("#7378F5", 0), ("#22B5D3", 1));
                r["AccentButtonBackgroundPressed"] = isLight ? Grad(100, ("#4338CA", 0), ("#0E7490", 1)) : Grad(100, ("#4F46E5", 0), ("#0891B2", 1));
                r["AccentButtonForeground"] = B("#FFFFFF");
                r["AccentSwitchGradientBrush"] = isLight ? Grad(100, ("#4F46E5", 0), ("#0891B2", 1)) : Grad(100, ("#818CF8", 0), ("#22D3EE", 1));
                r["DataEndColor"] = ParseHex(isLight ? "#7C3AED" : "#A78BFA");   // dials: indigo → violet → cyan along the arc
                r["SidebarTextColor"] = ParseHex("#E0E7FF");
                r["SidebarTextBrush"] = B("#E0E7FF");
                r["SidebarTextPrimaryColor"] = ParseHex("#FFFFFF");
                r["SidebarTextPrimaryBrush"] = B("#FFFFFF");
                r["SidebarHoverColor"] = Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF);
                r["SidebarHoverBrush"] = B("#1FFFFFFF");
                r["SbItemActiveBase"] = B("#29FFFFFF");
                r["SbItemActiveBg"] = B("#29FFFFFF");
                r["SbItemActivePillFg"] = B("#FFFFFF");
                r["SbItemActiveIconBrush"] = B("#67E8F9");
                r["SbRailBrush"] = B("#22D3EE");
                r["NavAccentBarColor"] = ParseHex("#22D3EE");
                r["NavAccentBarBrush"] = B("#22D3EE");
                r["NavCatFgColor"] = ParseHex("#C7D2FE");
                r["NavCatFgBrush"] = B("#C7D2FE");
            }
            if (style == "Sections")
            {
                TintActivePill(ParseHex(accentHex), isLight, r);
                var c = ParseHex(accentHex);
                var t = new SolidColorBrush(isLight ? c : Lighten(c, 0.15)); t.Freeze();
                r["PageTitleBrush"] = t;
            }
        }

        /// <summary>
        /// Metal (S169, mockup G3): a clean aluminium menu (a smooth light gradient, no brushed lines), the selected item as a
        /// silver pill with a copper bar, cards with a soft top-light, copper buttons with a metallic sheen, copper switches.
        /// </summary>
        private static void ApplyMetal(bool isLight, ResourceDictionary r)
        {
            SolidColorBrush B(string hex) { var b = new SolidColorBrush(ParseHex(hex)); b.Freeze(); return b; }
            // S171, variant M2 (Paul: the closest to the standard style): a soft rounded background, a thin graphite bar on the
            // left, the text in its normal colour, semibold — no coloured or square bar
            r["SbItemActiveMargin"] = new Thickness(6, 2, 6, 2);
            r["SbItemActiveRadius"] = new CornerRadius(6);
            r["SbItemActiveMarkOpacity"] = 1.0;
            r["SbItemActivePillFg"] = B(isLight ? "#15191E" : "#F3F4F6");
            if (isLight)
            {
                r["StyleSidebarBrush"] = Grad(180, ("#F4F5F7", 0), ("#E9EBEE", 0.5), ("#E0E3E7", 1));
                var pill = B("#1A3C4652");   // rgba(60,70,82,.10)
                r["SbItemActiveBase"] = pill; r["SbItemActiveBg"] = pill;
                r["SbItemActiveEdge"] = System.Windows.Media.Brushes.Transparent;
                r["CardSurfaceBrush"] = Grad(180, ("#FFFFFF", 0), ("#F5F6F8", 1));
                r["CardEdgeBrush"] = B("#D6DBE0");
                r["AccentButtonBackground"] = Grad(180, ("#C78457", 0), ("#94512A", 1));
                r["AccentButtonBackgroundPointerOver"] = Grad(180, ("#D18F62", 0), ("#A05A31", 1));
                r["AccentButtonBackgroundPressed"] = Grad(180, ("#94512A", 0), ("#B06A3D", 1));
                r["AccentControlElevationBorderBrush"] = B("#87491F");
                r["AccentSwitchGradientBrush"] = Grad(180, ("#D08C5E", 0), ("#9C5A31", 1));
            }
            else
            {
                r["StyleSidebarBrush"] = Grad(180, ("#2E3137", 0), ("#1D1F23", 1));
                var pill = B("#14FFFFFF");   // rgba(255,255,255,.08)
                r["SbItemActiveBase"] = pill; r["SbItemActiveBg"] = pill;
                r["SbItemActiveEdge"] = System.Windows.Media.Brushes.Transparent;
                r["CardSurfaceBrush"] = Grad(180, ("#26292E", 0), ("#1F2125", 1));
                r["CardEdgeBrush"] = B("#33373D");
                r["AccentButtonBackground"] = Grad(180, ("#C98552", 0), ("#9A5A2E", 1));
                r["AccentButtonBackgroundPointerOver"] = Grad(180, ("#D69463", 0), ("#A86537", 1));
                r["AccentButtonBackgroundPressed"] = Grad(180, ("#9A5A2E", 0), ("#B8713F", 1));
                r["AccentControlElevationBorderBrush"] = B("#7A4421");
                r["AccentSwitchGradientBrush"] = Grad(180, ("#E3A173", 0), ("#B9703F", 1));
            }
            r["AccentButtonForeground"] = B("#FFFFFF");
            var copper = ParseHex(isLight ? "#B0683A" : "#E3A173");
            r["SbItemActiveIconBrush"] = B(isLight ? "#15191E" : "#F3F4F6");
            // the thin bar on the left: graphite (M2), not copper
            r["SbRailBrush"] = B(isLight ? "#4B5563" : "#CFD5DC");
            r["NavAccentBarColor"] = ParseHex(isLight ? "#4B5563" : "#CFD5DC");
            r["NavAccentBarBrush"] = B(isLight ? "#4B5563" : "#CFD5DC");
        }

        private static void TintActivePill(Color c, bool isLight, ResourceDictionary r)
        {
            var pill = new SolidColorBrush(Color.FromArgb(isLight ? (byte)0x1F : (byte)0x33, c.R, c.G, c.B)); pill.Freeze();
            r["SbItemActiveBase"] = pill;
            r["SbItemActiveBg"] = pill;
            var icon = new SolidColorBrush(c); icon.Freeze();
            r["SbItemActiveIconBrush"] = icon;
            r["SbRailBrush"] = icon;
            r["NavAccentBarColor"] = c;
            r["NavAccentBarBrush"] = icon;
        }

        /// <summary>
        /// Sections: a new page brings its colour — the accent, the data colour, the selected menu item and the WPF-UI buttons
        /// change together. Only these keys are replaced (a full Apply would be too slow on every click).
        /// </summary>
        private static void ApplySectionAccent(string page, ResourceDictionary r)
        {
            try
            {
                _sectionPage = page;
                string theme = Normalize(SettingsService.Current.ThemeName == "Auto" ? ResolveAuto() : SettingsService.Current.ThemeName);
                bool isLight = IsLight(theme);
                string hex = SectionHex(page, isLight);
                if (hex == CurrentAccentHex)
                {
                    // the same accent (first page, or two pages with one colour): the title still takes the page colour (item 121)
                    var pc = ParseHex(hex);
                    var tb = new SolidColorBrush(isLight ? pc : Lighten(pc, 0.15)); tb.Freeze();
                    r["PageTitleBrush"] = tb;
                    return;
                }
                CurrentAccentHex = hex;
                var c = ParseHex(hex);
                SolidColorBrush Br(Color col) { var b = new SolidColorBrush(col); b.Freeze(); return b; }
                r["AccentColor"] = c;
                r["AccentBrush"] = Br(c);
                r["AccentGradientBrush"] = Br(c);
                r["PurpleGradientBrush"] = Br(c);
                r["AccentTextBrush"] = Br(isLight ? c : Lighten(c, 0.2));
                var hover = isLight ? Color.FromRgb((byte)Math.Max(0, c.R - 20), (byte)Math.Max(0, c.G - 20), (byte)Math.Max(0, c.B - 20)) : Lighten(c, 0.12);
                r["AccentHoverColor"] = hover;
                r["AccentHoverBrush"] = Br(hover);
                r["RowSelectBrush"] = Br(Color.FromArgb(isLight ? (byte)55 : (byte)42, c.R, c.G, c.B));
                r["DataColor"] = c;
                r["DataBrush"] = Br(c);
                r["DataSoftBrush"] = Br(Color.FromArgb(isLight ? (byte)0x18 : (byte)0x22, c.R, c.G, c.B));
                r["DataEndColor"] = Lighten(c, isLight ? 0.35 : 0.25);
                SetDataTip(r, c, TipOf(c, isLight));
                r["AccentSwitchGradientBrush"] = Br(c);
                r["PageTitleBrush"] = Br(isLight ? c : Lighten(c, 0.15));   // Spectrum: the page colour shows in its title (item 48)
                TintActivePill(c, isLight, r);
                var tertiary = Color.FromRgb((byte)Math.Max(0, c.R - 28), (byte)Math.Max(0, c.G - 28), (byte)Math.Max(0, c.B - 28));
                Wpf.Ui.Appearance.ApplicationAccentColorManager.Apply(c, c, c, tertiary);
                _lastAppliedSignature = null;   // the next full Apply must repaint with the page colour
                // only the accent changed: the listeners redraw their colours, but the heavy work of a real theme change
                // (walking the whole window to re-tie status colours, the themed icons, the background) is skipped — it made
                // every page change take ~0.5 s with Spectrum (log of 12.12)
                AccentOnlyChange = true;
                try { RaiseThemeChanged("accent"); }
                finally { AccentOnlyChange = false; }
            }
            catch (Exception ex) { AppLogger.Warning(ex, "ThemeManager.ApplySectionAccent"); }
        }
    }
}
