namespace WiringSim.Core.Services;

/// <summary>
/// Pure-string 2D canvas color palette shared 1:1 between WPF and Avalonia renderers.
/// </summary>
public sealed record CanvasColorPalette(
    bool IsDark,
    string CanvasBgHex,
    string GridDotHex,
    string MajorGridDotHex,
    string BodyTopHex,
    string BodyBottomHex,
    string InsetPanelHex,
    string BorderDefaultHex,
    string NameTagBgHex,
    string NameTagTextHex,
    string SubTextHex,
    string TooltipBgHex,
    string TooltipTextHex);

/// <summary>
/// Unified PLC Ladder Editor palette shared 1:1 between WPF TiaPalette and Avalonia MobileTiaPalette.
/// </summary>
public sealed record LadderThemePalette(
    bool IsLight,
    string OuterBg,
    string ToolbarHeaderBg,
    string ToolbarBorder,
    string FooterBg,
    string CardHeaderBg,
    string CardHeaderFg,
    string CommentBg,
    string CommentBorder,
    string CanvasBg,
    string CanvasBorder,
    string WireOffline,
    string WireOnlineTrue,
    string WireOnlineFalse,
    string BoxFill,
    string BoxHeaderFill,
    string BoxBorderOffline,
    string BoxText,
    string PinLabelText,
    string ParamStub,
    string AddrTeal,
    string LiteralBlue,
    string LiveBadgeBg)
{
    public string SymbolFg => BoxText;
    public string LiveBadgeFg => BoxText;
    public string SelectionBlue => LiteralBlue;
}

/// <summary>
/// Single source of truth (Core, pure-string, 0 UI dependencies) for WiringSim FEAT-006 palettes:
/// Warm Drafting Light (default fresh install) and Warm Dark (anchored to 10 Warm Charcoal/Stone-Dark hexes).
/// </summary>
public static class ThemeTokenCatalog
{
    public static IReadOnlyDictionary<string, string> LightChromeTokens { get; } =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["AppBgBrush"] = "#EFECE6",
            ["TitleBarBgBrush"] = "#E5E0D7",
            ["ToolbarBgBrush"] = "#F5F2EB",
            ["SurfaceBgBrush"] = "#FAF8F4",
            ["SubtleSurfaceBrush"] = "#F2EFE9",
            ["CardBgBrush"] = "#FCFBF8",
            ["CardHoverBrush"] = "#E7EEF5",
            ["BorderSubtleBrush"] = "#D4CEC3",
            ["DividerBrush"] = "#DCD6CB",
            ["TextPrimaryBrush"] = "#1C1917",
            ["TextSecondaryBrush"] = "#4E4942",
            ["TextMutedBrush"] = "#635D55",
            ["MenuBgBrush"] = "#FAF8F4",
            ["MenuHoverBrush"] = "#E4EDF7",
            ["MenuBorderBrush"] = "#1D5FA8",
            ["InputBgBrush"] = "#FFFFFF",
            ["ButtonBgBrush"] = "#FCFBF8",
            ["ButtonHoverBrush"] = "#ECE7DE",
            ["ButtonPressedBrush"] = "#DFD9CE",
            ["ButtonBorderBrush"] = "#8A8378",
            ["AccentBlueBrush"] = "#1D5FA8",
            ["AccentCyanBrush"] = "#0E6B74",
            ["AccentGreenBrush"] = "#157A4B",
            ["DangerRedBrush"] = "#C02626",
            ["ScrollThumbBrush"] = "#A39C90",
            ["AccentWarningBrush"] = "#9A4E05",
            ["AccentPlcTealBrush"] = "#0B6E6E",
            ["AccentPrimaryFillBrush"] = "#1D5FA8",
            ["AccentSuccessFillBrush"] = "#157A4B",
            ["AccentDangerFillBrush"] = "#C02626",
            ["AccentWarningFillBrush"] = "#9A4E05",
            ["AccentPlcFillBrush"] = "#0B6E6E",
            ["BannerInfoBgBrush"] = "#E6EFF8",
            ["BannerInfoFgBrush"] = "#153E6B",
            ["BannerDangerBgBrush"] = "#FBEAE9",
            ["BannerDangerFgBrush"] = "#8C1D1D"
        };

    public static IReadOnlyDictionary<string, string> DarkChromeTokens { get; } =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["AppBgBrush"] = "#171513",
            ["TitleBarBgBrush"] = "#12100E",
            ["ToolbarBgBrush"] = "#1B1815",
            ["SurfaceBgBrush"] = "#1D1A17",
            ["SubtleSurfaceBrush"] = "#181613",
            ["CardBgBrush"] = "#25211D",
            ["CardHoverBrush"] = "#2F2A25",
            ["BorderSubtleBrush"] = "#36302A",
            ["DividerBrush"] = "#302B26",
            ["TextPrimaryBrush"] = "#EDE8DF",
            ["TextSecondaryBrush"] = "#C2B9AD",
            ["TextMutedBrush"] = "#9F968B",
            ["MenuBgBrush"] = "#211D19",
            ["MenuHoverBrush"] = "#322C26",
            ["MenuBorderBrush"] = "#6DAEE8",
            ["InputBgBrush"] = "#151310",
            ["ButtonBgBrush"] = "#28231F",
            ["ButtonHoverBrush"] = "#342E28",
            ["ButtonPressedBrush"] = "#1A1714",
            ["ButtonBorderBrush"] = "#7A7167",
            ["AccentBlueBrush"] = "#6DAEE8",
            ["AccentCyanBrush"] = "#58C2C8",
            ["AccentGreenBrush"] = "#58C88E",
            ["DangerRedBrush"] = "#EE7B7B",
            ["ScrollThumbBrush"] = "#5A524A",
            ["AccentWarningBrush"] = "#E6AC4E",
            ["AccentPlcTealBrush"] = "#52C4BA",
            ["AccentPrimaryFillBrush"] = "#245D99",
            ["AccentSuccessFillBrush"] = "#1B754B",
            ["AccentDangerFillBrush"] = "#B83232",
            ["AccentWarningFillBrush"] = "#94560E",
            ["AccentPlcFillBrush"] = "#0E6B6B",
            ["BannerInfoBgBrush"] = "#1F2933",
            ["BannerInfoFgBrush"] = "#DCE9F7",
            ["BannerDangerBgBrush"] = "#3A1F1D",
            ["BannerDangerFgBrush"] = "#FBDAD8"
        };

    public static CanvasColorPalette LightCanvas { get; } = new(
        IsDark: false,
        CanvasBgHex: "#F4F1EA",
        GridDotHex: "#D5CFC4",
        MajorGridDotHex: "#B0A89B",
        BodyTopHex: "#FCFBF8",
        BodyBottomHex: "#E6E0D5",
        InsetPanelHex: "#24201C",
        BorderDefaultHex: "#7D766B",
        NameTagBgHex: "#F2FAF8F4",
        NameTagTextHex: "#1C1917",
        SubTextHex: "#4E4942",
        TooltipBgHex: "#F51C1917",
        TooltipTextHex: "#FAF8F4");

    public static CanvasColorPalette DarkCanvas { get; } = new(
        IsDark: true,
        CanvasBgHex: "#161411",
        GridDotHex: "#2B2621",
        MajorGridDotHex: "#423B34",
        BodyTopHex: "#2A2520",
        BodyBottomHex: "#1F1B17",
        InsetPanelHex: "#12100E",
        BorderDefaultHex: "#5A524A",
        NameTagBgHex: "#E61B1815",
        NameTagTextHex: "#EDE8DF",
        SubTextHex: "#C2B9AD",
        TooltipBgHex: "#F512100E",
        TooltipTextHex: "#EDE8DF");

    public static LadderThemePalette LightLadder { get; } = new(
        IsLight: true,
        OuterBg: "#EFECE6",
        ToolbarHeaderBg: "#F5F2EB",
        ToolbarBorder: "#D4CEC3",
        FooterBg: "#E5E0D7",
        CardHeaderBg: "#E4DFD5",
        CardHeaderFg: "#1C1917",
        CommentBg: "#FCFBF8",
        CommentBorder: "#D4CEC3",
        CanvasBg: "#FCFBF8",
        CanvasBorder: "#C9C2B6",
        WireOffline: "#1C1917",
        WireOnlineTrue: "#157A4B",
        WireOnlineFalse: "#1D5FA8",
        BoxFill: "#EAE4DA",
        BoxHeaderFill: "#DDD6C9",
        BoxBorderOffline: "#7D766B",
        BoxText: "#1C1917",
        PinLabelText: "#4E4942",
        ParamStub: "#9A4E05",
        AddrTeal: "#0B6E6E",
        LiteralBlue: "#1D5FA8",
        LiveBadgeBg: "#DDD6C9");

    public static LadderThemePalette DarkLadder { get; } = new(
        IsLight: false,
        OuterBg: "#171513",
        ToolbarHeaderBg: "#1B1815",
        ToolbarBorder: "#36302A",
        FooterBg: "#12100E",
        CardHeaderBg: "#24201C",
        CardHeaderFg: "#EDE8DF",
        CommentBg: "#1D1A17",
        CommentBorder: "#3B352F",
        CanvasBg: "#191613",
        CanvasBorder: "#3B352F",
        WireOffline: "#D6CFC5",
        WireOnlineTrue: "#58C88E",
        WireOnlineFalse: "#6DAEE8",
        BoxFill: "#26221E",
        BoxHeaderFill: "#302B26",
        BoxBorderOffline: "#7A7167",
        BoxText: "#EDE8DF",
        PinLabelText: "#C2B9AD",
        ParamStub: "#E6AC4E",
        AddrTeal: "#52C4BA",
        LiteralBlue: "#6DAEE8",
        LiveBadgeBg: "#332D27");

    public static IReadOnlyDictionary<string, string> GetChromeTokens(bool isDark) =>
        isDark ? DarkChromeTokens : LightChromeTokens;

    public static CanvasColorPalette GetCanvasPalette(bool isDark) =>
        isDark ? DarkCanvas : LightCanvas;

    public static LadderThemePalette GetLadderPalette(bool isDark) =>
        isDark ? DarkLadder : LightLadder;
}
