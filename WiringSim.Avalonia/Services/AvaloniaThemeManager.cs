using Avalonia;
using Avalonia.Platform;
using Avalonia.Styling;
using WiringSim.Core.Services;

namespace WiringSim.Avalonia.Services;

/// <summary>
/// Bảng màu động dành cho bộ dựng đồ họa Vector trên Canvas (dẫn xuất 1:1 từ Core ThemeTokenCatalog).
/// </summary>
public sealed record CanvasThemeColors(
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
/// Quản lý chủ đề Warm Drafting Light / Warm Dark / System cho Avalonia UI và Canvas vẽ thiết bị.
/// </summary>
public static class ThemeManager
{
    public static int CurrentPreference { get; private set; } = AppSettingsService.DefaultThemePreference;

    public static bool IsEffectiveDark { get; private set; } = false;

    public static CanvasThemeColors CanvasColors { get; private set; } = CreateLightCanvasColors();

    /// <summary>
    /// Hook tùy chọn cho nền tảng chủ (vd. Android MainActivity) cung cấp trạng thái OS Night Mode chính xác.
    /// </summary>
    public static Func<bool>? SystemDarkThemeResolver { get; set; }

    public static event Action? ThemeChanged;

    public static void ApplyTheme(bool useDark) =>
        ApplyTheme(useDark ? AppSettingsService.ThemeDark : AppSettingsService.ThemeLight, persist: false);

    public static void ApplyTheme(int preferenceCode, bool persist = false)
    {
        int normalized = AppSettingsService.NormalizeThemePreference(preferenceCode);
        CurrentPreference = normalized;

        bool useDark = normalized switch
        {
            AppSettingsService.ThemeDark => true,
            AppSettingsService.ThemeLight => false,
            _ => ResolveSystemIsDark()
        };

        IsEffectiveDark = useDark;
        CanvasColors = useDark ? CreateDarkCanvasColors() : CreateLightCanvasColors();

        if (Application.Current is not null)
        {
            Application.Current.RequestedThemeVariant = useDark ? ThemeVariant.Dark : ThemeVariant.Light;
        }

        if (persist)
        {
            AppSettingsService.SaveThemePreference(normalized);
        }

        ThemeChanged?.Invoke();
    }

    public static void ToggleTheme() =>
        ApplyTheme(IsEffectiveDark ? AppSettingsService.ThemeLight : AppSettingsService.ThemeDark, persist: true);

    private static bool ResolveSystemIsDark()
    {
        if (SystemDarkThemeResolver is not null)
        {
            try
            {
                return SystemDarkThemeResolver();
            }
            catch
            {
            }
        }

        try
        {
            var variant = Application.Current?.PlatformSettings?.GetColorValues()?.ThemeVariant;
            if (variant == PlatformThemeVariant.Dark)
                return true;
            if (variant == PlatformThemeVariant.Light)
                return false;
        }
        catch
        {
        }

        return false;
    }

    private static CanvasThemeColors FromCoreCanvasPalette(CanvasColorPalette p) => new(
        IsDark: p.IsDark,
        CanvasBgHex: p.CanvasBgHex,
        GridDotHex: p.GridDotHex,
        MajorGridDotHex: p.MajorGridDotHex,
        BodyTopHex: p.BodyTopHex,
        BodyBottomHex: p.BodyBottomHex,
        InsetPanelHex: p.InsetPanelHex,
        BorderDefaultHex: p.BorderDefaultHex,
        NameTagBgHex: p.NameTagBgHex,
        NameTagTextHex: p.NameTagTextHex,
        SubTextHex: p.SubTextHex,
        TooltipBgHex: p.TooltipBgHex,
        TooltipTextHex: p.TooltipTextHex);

    private static CanvasThemeColors CreateDarkCanvasColors() =>
        FromCoreCanvasPalette(ThemeTokenCatalog.GetCanvasPalette(isDark: true));

    private static CanvasThemeColors CreateLightCanvasColors() =>
        FromCoreCanvasPalette(ThemeTokenCatalog.GetCanvasPalette(isDark: false));
}
