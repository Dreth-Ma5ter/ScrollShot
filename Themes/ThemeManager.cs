using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace ScrollShot.Themes
{
    public sealed class ThemeDefinition
    {
        public string Name { get; private set; }
        public string Tagline { get; private set; }
        public string Bg { get; private set; }
        public string Surface { get; private set; }
        public string SurfaceHover { get; private set; }
        public string TitleBar { get; private set; }
        public string Border { get; private set; }
        public string TextPrimary { get; private set; }
        public string TextSecondary { get; private set; }
        public string Accent { get; private set; }
        public string AccentSecondary { get; private set; }
        public string AccentText { get; private set; }
        public string PillBg { get; private set; }
        public string DisplayFont { get; private set; }
        public string UiFont { get; private set; }

        public ThemeDefinition(
            string name,
            string tagline,
            string bg,
            string surface,
            string surfaceHover,
            string titleBar,
            string border,
            string textPrimary,
            string textSecondary,
            string accent,
            string accentSecondary,
            string accentText,
            string pillBg,
            string displayFont,
            string uiFont)
        {
            Name = name;
            Tagline = tagline;
            Bg = bg;
            Surface = surface;
            SurfaceHover = surfaceHover;
            TitleBar = titleBar;
            Border = border;
            TextPrimary = textPrimary;
            TextSecondary = textSecondary;
            Accent = accent;
            AccentSecondary = accentSecondary;
            AccentText = accentText;
            PillBg = pillBg;
            DisplayFont = displayFont;
            UiFont = uiFont;
        }
    }

    public static class ThemeManager
    {
        public static readonly IReadOnlyList<ThemeDefinition> Themes = new List<ThemeDefinition>
        {
            new ThemeDefinition(
                "GTA 6", "VICE NEON",
                "#10091B", "#1A102B", "#25173D", "#0B0614", "#362259",
                "#FAF5FF", "#BCA9DC", "#FF3D8B", "#00E5FF", "#FFFFFF", "#23153B",
                "Segoe UI Variable Display, Segoe UI", "Segoe UI Variable Text, Segoe UI"),

            new ThemeDefinition(
                "GTA V", "LOS SANTOS",
                "#0F1310", "#181E19", "#222B23", "#0A0D0B", "#2D3B2F",
                "#F2F6F2", "#9BAE9D", "#57A64A", "#E6AC3A", "#FFFFFF", "#202A21",
                "Segoe UI Variable Display, Segoe UI", "Segoe UI Variable Text, Segoe UI"),

            new ThemeDefinition(
                "Fallout", "PIP-OS",
                "#061008", "#0B1C0E", "#132E18", "#040B05", "#21542B",
                "#45FF6B", "#2EB84A", "#38FF5E", "#E0B43C", "#041206", "#102815",
                "Consolas, Lucida Console", "Consolas, Segoe UI"),

            new ThemeDefinition(
                "RDR2", "FRONTIER",
                "#130D0B", "#1E1512", "#2C1F1B", "#0D0807", "#422D26",
                "#F5ECE2", "#C2AC97", "#C82829", "#D8A348", "#FFF8F0", "#291C18",
                "Georgia, Cambria, Times New Roman", "Segoe UI Variable Text, Segoe UI"),

            new ThemeDefinition(
                "Dark", "OBSIDIAN",
                "#0E1117", "#161B22", "#202731", "#0A0D12", "#2B333F",
                "#F0F6FC", "#8B949E", "#3B82F6", "#60A5FA", "#FFFFFF", "#1D242E",
                "Segoe UI Variable Display, Segoe UI", "Segoe UI Variable Text, Segoe UI"),

            new ThemeDefinition(
                "Light", "DAYLIGHT",
                "#F4F6FA", "#FFFFFF", "#EDF1F7", "#E9EEF5", "#D9E1EC",
                "#0F172A", "#64748B", "#2563EB", "#0EA5E9", "#FFFFFF", "#E6ECF5",
                "Segoe UI Variable Display, Segoe UI", "Segoe UI Variable Text, Segoe UI")
        };

        private static ThemeDefinition _current = Themes[0];
        public static ThemeDefinition Current { get { return _current; } }

        public static void Apply(string themeName)
        {
            ThemeDefinition theme = Themes.FirstOrDefault(t => string.Equals(t.Name, themeName, StringComparison.OrdinalIgnoreCase))
                                    ?? Themes[0];
            _current = theme;

            ResourceDictionary res = Application.Current.Resources;
            res["BgBrush"] = Brush(theme.Bg);
            res["SurfaceBrush"] = Brush(theme.Surface);
            res["SurfaceHoverBrush"] = Brush(theme.SurfaceHover);
            res["TitleBarBrush"] = Brush(theme.TitleBar);
            res["BorderBrush"] = Brush(theme.Border);
            res["TextPrimaryBrush"] = Brush(theme.TextPrimary);
            res["TextSecondaryBrush"] = Brush(theme.TextSecondary);
            res["AccentBrush"] = Brush(theme.Accent);
            res["AccentSecondaryBrush"] = Brush(theme.AccentSecondary);
            res["AccentTextBrush"] = Brush(theme.AccentText);
            res["PillBgBrush"] = Brush(theme.PillBg);
            res["DisplayFont"] = new FontFamily(theme.DisplayFont);
            res["UiFont"] = new FontFamily(theme.UiFont);

            Color accentCol = ParseColor(theme.Accent);
            Color secCol = ParseColor(theme.AccentSecondary);

            LinearGradientBrush heroGrad = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 0)
            };
            heroGrad.GradientStops.Add(new GradientStop(accentCol, 0.0));
            heroGrad.GradientStops.Add(new GradientStop(secCol, 1.0));
            heroGrad.Freeze();
            res["HeroGradientBrush"] = heroGrad;

            SolidColorBrush softAccent = new SolidColorBrush(Color.FromArgb(34, accentCol.R, accentCol.G, accentCol.B));
            softAccent.Freeze();
            res["AccentSoftBrush"] = softAccent;
        }

        private static Color ParseColor(string hex)
        {
            return (Color)ColorConverter.ConvertFromString(hex);
        }

        private static SolidColorBrush Brush(string hex)
        {
            SolidColorBrush b = new SolidColorBrush(ParseColor(hex));
            b.Freeze();
            return b;
        }
    }
}
