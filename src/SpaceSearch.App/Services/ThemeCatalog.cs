using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;

namespace SpaceSearch.App.Services;

/// <summary>Describes one built-in visual theme preset.</summary>
public sealed record ThemePreset
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required bool IsDark { get; init; }

    public required Color PanelBgTop { get; init; }
    public required Color PanelBgBottom { get; init; }
    public required Color SettingsBg { get; init; }
    public required Color SearchWellBg { get; init; }
    public required Color SearchWellHoverBg { get; init; }
    public required Color SearchWellFocusedBg { get; init; }

    public required Color TextPrimary { get; init; }
    public required Color TextSecondary { get; init; }
    public required Color TextMuted { get; init; }
    public required Color Placeholder { get; init; }
    public required Color SearchIcon { get; init; }

    public required Color Accent { get; init; }
    public required Color AccentHover { get; init; }
    public required Color AccentPressed { get; init; }
    public required Color HighlightText { get; init; }
    public required Color SelectedBar { get; init; }
}

/// <summary>Built-in curated color themes for SpaceSearch (defaulting to Warm Orange).</summary>
public static class ThemeCatalog
{
    public const string DefaultThemeId = "orange-dark";

    public static IReadOnlyList<ThemePreset> Presets { get; } =
    [
        new ThemePreset
        {
            Id = "orange-dark",
            Name = "熔岩暖橙",
            IsDark = true,
            PanelBgTop = Color.Parse("#FA1D1916"),
            PanelBgBottom = Color.Parse("#FA151210"),
            SettingsBg = Color.Parse("#FF151210"),
            SearchWellBg = Color.Parse("#FF26211D"),
            SearchWellHoverBg = Color.Parse("#FF2D2722"),
            SearchWellFocusedBg = Color.Parse("#FF2A231D"),
            TextPrimary = Color.Parse("#FAF6F2"),
            TextSecondary = Color.Parse("#B0A499"),
            TextMuted = Color.Parse("#7F746A"),
            Placeholder = Color.Parse("#8F8378"),
            SearchIcon = Color.Parse("#A6998D"),
            Accent = Color.Parse("#F97316"),
            AccentHover = Color.Parse("#FB8C36"),
            AccentPressed = Color.Parse("#EA580C"),
            HighlightText = Color.Parse("#FFA95E"),
            SelectedBar = Color.Parse("#FB923C"),
        },
        new ThemePreset
        {
            Id = "orange-light",
            Name = "晨曦暖橙",
            IsDark = false,
            PanelBgTop = Color.Parse("#FCFFFDFB"),
            PanelBgBottom = Color.Parse("#FCFBF5EF"),
            SettingsBg = Color.Parse("#FFF9F4EE"),
            SearchWellBg = Color.Parse("#FFF4ECE4"),
            SearchWellHoverBg = Color.Parse("#FFEEE4D9"),
            SearchWellFocusedBg = Color.Parse("#FFFFFFFF"),
            TextPrimary = Color.Parse("#1C1612"),
            TextSecondary = Color.Parse("#6F6155"),
            TextMuted = Color.Parse("#9C8E82"),
            Placeholder = Color.Parse("#8E7F72"),
            SearchIcon = Color.Parse("#78695C"),
            Accent = Color.Parse("#EA580C"),
            AccentHover = Color.Parse("#DC4E07"),
            AccentPressed = Color.Parse("#C2410C"),
            HighlightText = Color.Parse("#EA580C"),
            SelectedBar = Color.Parse("#EA580C"),
        },
        new ThemePreset
        {
            Id = "ocean-dark",
            Name = "深海湛蓝",
            IsDark = true,
            PanelBgTop = Color.Parse("#FA1D2028"),
            PanelBgBottom = Color.Parse("#FA15171E"),
            SettingsBg = Color.Parse("#FF15171E"),
            SearchWellBg = Color.Parse("#FF212532"),
            SearchWellHoverBg = Color.Parse("#FF262B3A"),
            SearchWellFocusedBg = Color.Parse("#FF23293A"),
            TextPrimary = Color.Parse("#F8FAFC"),
            TextSecondary = Color.Parse("#9CA3B5"),
            TextMuted = Color.Parse("#6F7688"),
            Placeholder = Color.Parse("#838DA3"),
            SearchIcon = Color.Parse("#94A0B8"),
            Accent = Color.Parse("#4D8EFF"),
            AccentHover = Color.Parse("#639CFF"),
            AccentPressed = Color.Parse("#3B7AE8"),
            HighlightText = Color.Parse("#7CB6FF"),
            SelectedBar = Color.Parse("#66A3FF"),
        },
        new ThemePreset
        {
            Id = "ocean-light",
            Name = "晴空浅蓝",
            IsDark = false,
            PanelBgTop = Color.Parse("#FCFFFFFF"),
            PanelBgBottom = Color.Parse("#FCF7F9FC"),
            SettingsBg = Color.Parse("#FFF5F7FB"),
            SearchWellBg = Color.Parse("#FFF1F5FB"),
            SearchWellHoverBg = Color.Parse("#FFEBF1FA"),
            SearchWellFocusedBg = Color.Parse("#FFFFFFFF"),
            TextPrimary = Color.Parse("#0F172A"),
            TextSecondary = Color.Parse("#64748B"),
            TextMuted = Color.Parse("#94A3B8"),
            Placeholder = Color.Parse("#7C8BA1"),
            SearchIcon = Color.Parse("#64748B"),
            Accent = Color.Parse("#2563EB"),
            AccentHover = Color.Parse("#1D4ED8"),
            AccentPressed = Color.Parse("#1E40AF"),
            HighlightText = Color.Parse("#2563EB"),
            SelectedBar = Color.Parse("#2563EB"),
        },
        new ThemePreset
        {
            Id = "emerald-dark",
            Name = "翠影森绿",
            IsDark = true,
            PanelBgTop = Color.Parse("#FA141C19"),
            PanelBgBottom = Color.Parse("#FA0F1613"),
            SettingsBg = Color.Parse("#FF0F1613"),
            SearchWellBg = Color.Parse("#FF1C2723"),
            SearchWellHoverBg = Color.Parse("#FF22302B"),
            SearchWellFocusedBg = Color.Parse("#FF1D2C27"),
            TextPrimary = Color.Parse("#F2FAF7"),
            TextSecondary = Color.Parse("#96AEA5"),
            TextMuted = Color.Parse("#688078"),
            Placeholder = Color.Parse("#7C968D"),
            SearchIcon = Color.Parse("#8EA89F"),
            Accent = Color.Parse("#10B981"),
            AccentHover = Color.Parse("#26CC93"),
            AccentPressed = Color.Parse("#059669"),
            HighlightText = Color.Parse("#5EEAD4"),
            SelectedBar = Color.Parse("#34D399"),
        },
        new ThemePreset
        {
            Id = "violet-dark",
            Name = "星云幻紫",
            IsDark = true,
            PanelBgTop = Color.Parse("#FA1B1826"),
            PanelBgBottom = Color.Parse("#FA14121D"),
            SettingsBg = Color.Parse("#FF14121D"),
            SearchWellBg = Color.Parse("#FF252035"),
            SearchWellHoverBg = Color.Parse("#FF2C2740"),
            SearchWellFocusedBg = Color.Parse("#FF28223C"),
            TextPrimary = Color.Parse("#F7F5FC"),
            TextSecondary = Color.Parse("#A89FBD"),
            TextMuted = Color.Parse("#766D8B"),
            Placeholder = Color.Parse("#8B81A3"),
            SearchIcon = Color.Parse("#9E94B6"),
            Accent = Color.Parse("#8B5CF6"),
            AccentHover = Color.Parse("#9E77F8"),
            AccentPressed = Color.Parse("#7C3AED"),
            HighlightText = Color.Parse("#C4B5FD"),
            SelectedBar = Color.Parse("#A78BFA"),
        },
    ];

    public static ThemePreset Resolve(string? id)
    {
        if (!string.IsNullOrWhiteSpace(id))
        {
            foreach (var preset in Presets)
            {
                if (preset.Id.Equals(id.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    return preset;
                }
            }
        }

        return Presets[0];
    }

    /// <summary>Applies the chosen theme preset live to the Avalonia application resources.</summary>
    public static ThemePreset Apply(Application app, string? themeId)
    {
        var preset = Resolve(themeId);
        var dark = preset.IsDark;
        var res = app.Resources;

        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;

        res["PanelBackgroundBrush"] = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            [
                new GradientStop(preset.PanelBgTop, 0),
                new GradientStop(preset.PanelBgBottom, 1),
            ],
        };

        res["SettingsBackgroundBrush"] = new SolidColorBrush(preset.SettingsBg);

        res["SearchWellBackgroundBrush"] = new SolidColorBrush(preset.SearchWellBg);
        res["SearchWellHoverBackgroundBrush"] = new SolidColorBrush(preset.SearchWellHoverBg);
        res["SearchWellFocusedBackgroundBrush"] = new SolidColorBrush(preset.SearchWellFocusedBg);

        res["TextPrimaryBrush"] = new SolidColorBrush(preset.TextPrimary);
        res["TextSecondaryBrush"] = new SolidColorBrush(preset.TextSecondary);
        res["TextMutedBrush"] = new SolidColorBrush(preset.TextMuted);
        res["PlaceholderBrush"] = new SolidColorBrush(preset.Placeholder);
        res["SearchIconBrush"] = new SolidColorBrush(preset.SearchIcon);

        res["AccentBrush"] = new SolidColorBrush(preset.Accent);
        res["AccentHoverBrush"] = new SolidColorBrush(preset.AccentHover);
        res["AccentPressedBrush"] = new SolidColorBrush(preset.AccentPressed);
        res["AccentSoftBrush"] = new SolidColorBrush(WithAlpha(preset.Accent, dark ? (byte)0x26 : (byte)0x1C));
        res["HighlightTextBrush"] = new SolidColorBrush(preset.HighlightText);

        res["SearchWellFocusedBorderBrush"] = new SolidColorBrush(WithAlpha(preset.Accent, dark ? (byte)0xAA : (byte)0x9E));
        res["TextSelectionBrush"] = new SolidColorBrush(WithAlpha(preset.Accent, dark ? (byte)0x55 : (byte)0x33));
        res["TextSelectionForegroundBrush"] = new SolidColorBrush(dark ? Colors.White : preset.TextPrimary);

        res["RowSelectedBackgroundBrush"] = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
            GradientStops =
            [
                new GradientStop(WithAlpha(preset.Accent, dark ? (byte)0x30 : (byte)0x22), 0),
                new GradientStop(WithAlpha(preset.Accent, dark ? (byte)0x18 : (byte)0x10), 1),
            ],
        };
        res["RowSelectedBorderBrush"] = new SolidColorBrush(WithAlpha(preset.SelectedBar, dark ? (byte)0x5C : (byte)0x48));
        res["RowSelectedAccentBarBrush"] = new SolidColorBrush(preset.SelectedBar);

        // FluentTheme ToggleSwitch & system accent harmony
        res["SystemAccentColor"] = preset.Accent;
        res["ToggleSwitchFillOn"] = new SolidColorBrush(preset.Accent);
        res["ToggleSwitchFillOnPointerOver"] = new SolidColorBrush(preset.AccentHover);
        res["ToggleSwitchFillOnPressed"] = new SolidColorBrush(preset.AccentPressed);

        if (dark)
        {
            res["PanelBorderBrush"] = Brush("#29FFFFFF");
            res["PanelTopHighlightBrush"] = Brush("#24FFFFFF");
            res["FooterBackgroundBrush"] = Brush("#0CFFFFFF");

            res["SurfaceCardBrush"] = Brush("#0DFFFFFF");
            res["SurfaceCardBorderBrush"] = Brush("#1AFFFFFF");
            res["InputSurfaceBrush"] = new SolidColorBrush(preset.SearchWellBg);
            res["InputBorderBrush"] = Brush("#2CFFFFFF");
            res["SearchWellBorderBrush"] = Brush("#26FFFFFF");
            res["SearchWellHoverBorderBrush"] = Brush("#3DFFFFFF");
            res["DragGripBrush"] = Brush("#30FFFFFF");
            res["DragGripHoverBrush"] = Brush("#66FFFFFF");
            res["DividerBrush"] = Brush("#16FFFFFF");

            res["RowHoverBrush"] = Brush("#0FFFFFFF");
            res["IconSlotBackgroundBrush"] = Brush("#12FFFFFF");
            res["IconSlotBorderBrush"] = Brush("#16FFFFFF");
            res["IconFallbackBrush"] = new SolidColorBrush(preset.TextSecondary);

            res["BadgeBackgroundBrush"] = Brush("#14FFFFFF");
            res["BadgeBorderBrush"] = Brush("#1AFFFFFF");
            res["BadgeForegroundBrush"] = new SolidColorBrush(preset.TextSecondary);

            res["KeycapBackgroundBrush"] = Brush("#17FFFFFF");
            res["KeycapBorderBrush"] = Brush("#28FFFFFF");
            res["KeycapForegroundBrush"] = Brush("#C2B8AE");

            res["IconButtonHoverBrush"] = Brush("#18FFFFFF");
            res["IconButtonPressedBrush"] = Brush("#26FFFFFF");

            res["SecondaryButtonBackgroundBrush"] = Brush("#14FFFFFF");
            res["SecondaryButtonHoverBrush"] = Brush("#20FFFFFF");
            res["SecondaryButtonPressedBrush"] = Brush("#2BFFFFFF");
            res["SecondaryButtonBorderBrush"] = Brush("#24FFFFFF");

            res["NoticeBackgroundBrush"] = Brush("#26F59E0B");
            res["NoticeBorderBrush"] = Brush("#4DF59E0B");
            res["NoticeIconBrush"] = Brush("#FBBF24");
            res["NoticeTextBrush"] = Brush("#FEF3C7");

            res["ErrorBackgroundBrush"] = Brush("#24EF4444");
            res["ErrorBorderBrush"] = Brush("#4DEF4444");
            res["ErrorTextBrush"] = Brush("#FCA5A5");

            res["StatusOkBrush"] = Brush("#34D399");
            res["StatusOkSoftBrush"] = Brush("#1E34D399");
            res["StatusWarnBrush"] = Brush("#FBBF24");
            res["StatusWarnSoftBrush"] = Brush("#1EFBBF24");
            res["StatusErrorBrush"] = Brush("#F87171");
            res["StatusErrorSoftBrush"] = Brush("#1EF87171");

            res["ScrollThumbBrush"] = Brush("#2EFFFFFF");
            res["ScrollThumbHoverBrush"] = Brush("#4DFFFFFF");
        }
        else
        {
            res["PanelBorderBrush"] = Brush("#241C1612");
            res["PanelTopHighlightBrush"] = Brush("#E6FFFFFF");
            res["FooterBackgroundBrush"] = Brush("#081C1612");

            res["SurfaceCardBrush"] = Brush("#FFFFFFFF");
            res["SurfaceCardBorderBrush"] = Brush("#181C1612");
            res["InputSurfaceBrush"] = Brush("#FFFFFFFF");
            res["InputBorderBrush"] = Brush("#261C1612");
            res["SearchWellBorderBrush"] = Brush("#221C1612");
            res["SearchWellHoverBorderBrush"] = Brush("#361C1612");
            res["DragGripBrush"] = Brush("#261C1612");
            res["DragGripHoverBrush"] = Brush("#521C1612");
            res["DividerBrush"] = Brush("#141C1612");

            res["RowHoverBrush"] = Brush("#0A1C1612");
            res["IconSlotBackgroundBrush"] = Brush("#091C1612");
            res["IconSlotBorderBrush"] = Brush("#121C1612");
            res["IconFallbackBrush"] = new SolidColorBrush(preset.TextSecondary);

            res["BadgeBackgroundBrush"] = Brush("#0B1C1612");
            res["BadgeBorderBrush"] = Brush("#141C1612");
            res["BadgeForegroundBrush"] = new SolidColorBrush(preset.TextSecondary);

            res["KeycapBackgroundBrush"] = Brush("#FFFFFFFF");
            res["KeycapBorderBrush"] = Brush("#221C1612");
            res["KeycapForegroundBrush"] = new SolidColorBrush(preset.TextSecondary);

            res["IconButtonHoverBrush"] = Brush("#121C1612");
            res["IconButtonPressedBrush"] = Brush("#1E1C1612");

            res["SecondaryButtonBackgroundBrush"] = Brush("#FFFFFFFF");
            res["SecondaryButtonHoverBrush"] = Brush("#FFF5EFEA");
            res["SecondaryButtonPressedBrush"] = Brush("#FFEBE2D9");
            res["SecondaryButtonBorderBrush"] = Brush("#221C1612");

            res["NoticeBackgroundBrush"] = Brush("#1CF59E0B");
            res["NoticeBorderBrush"] = Brush("#4DD97706");
            res["NoticeIconBrush"] = Brush("#D97706");
            res["NoticeTextBrush"] = Brush("#92400E");

            res["ErrorBackgroundBrush"] = Brush("#1AEF4444");
            res["ErrorBorderBrush"] = Brush("#45DC2626");
            res["ErrorTextBrush"] = Brush("#B91C1C");

            res["StatusOkBrush"] = Brush("#10B981");
            res["StatusOkSoftBrush"] = Brush("#1A10B981");
            res["StatusWarnBrush"] = Brush("#D97706");
            res["StatusWarnSoftBrush"] = Brush("#1AD97706");
            res["StatusErrorBrush"] = Brush("#DC2626");
            res["StatusErrorSoftBrush"] = Brush("#1ADC2626");

            res["ScrollThumbBrush"] = Brush("#2A1C1612");
            res["ScrollThumbHoverBrush"] = Brush("#471C1612");
        }

        return preset;
    }

    private static SolidColorBrush Brush(string hex) => new(Color.Parse(hex));

    private static Color WithAlpha(Color color, byte alpha) => Color.FromArgb(alpha, color.R, color.G, color.B);
}
