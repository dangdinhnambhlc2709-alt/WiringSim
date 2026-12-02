using Avalonia;
using Avalonia.Styling;

namespace WiringSim.Avalonia.Services;

/// <summary>
/// Bảng màu động dành cho bộ dựng đồ họa Vector trên Canvas (đồng bộ 100% với bản WPF v1.4.0).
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
/// Quản lý chủ đề Sáng / Tối cho Avalonia UI và Canvas vẽ thiết bị.
/// </summary>
public static class ThemeManager
{
    public static bool IsEffectiveDark { get; private set; } = true;

    public static CanvasThemeColors CanvasColors { get; private set; } = CreateDarkCanvasColors();

    public static event Action? ThemeChanged;

    public static void ApplyTheme(bool useDark)
    {
        IsEffectiveDark = useDark;
        CanvasColors = useDark ? CreateDarkCanvasColors() : CreateLightCanvasColors();

        if (Application.Current is not null)
        {
            Application.Current.RequestedThemeVariant = useDark ? ThemeVariant.Dark : ThemeVariant.Light;
        }

        ThemeChanged?.Invoke();
    }

    public static void ToggleTheme() => ApplyTheme(!IsEffectiveDark);

    private static CanvasThemeColors CreateDarkCanvasColors() => new(
        IsDark: true,
        CanvasBgHex: "#0B0F17",
        GridDotHex: "#243044",
        MajorGridDotHex: "#374966",
        BodyTopHex: "#252D3D",
        BodyBottomHex: "#181E29",
        InsetPanelHex: "#0F151F",
        BorderDefaultHex: "#3E4C63",
        NameTagBgHex: "#DD111827",
        NameTagTextHex: "#E2E8F0",
        SubTextHex: "#94A3B8",
        TooltipBgHex: "#F20F172A",
        TooltipTextHex: "#F1F5F9");

    private static CanvasThemeColors CreateLightCanvasColors() => new(
        IsDark: false,
        CanvasBgHex: "#EDF2F7",
        GridDotHex: "#CBD5E1",
        MajorGridDotHex: "#94A3B8",
        BodyTopHex: "#FFFFFF",
        BodyBottomHex: "#E2E8F0",
        InsetPanelHex: "#1E293B",
        BorderDefaultHex: "#64748B",
        NameTagBgHex: "#F2FFFFFF",
        NameTagTextHex: "#0F172A",
        SubTextHex: "#475569",
        TooltipBgHex: "#F70F172A",
        TooltipTextHex: "#F8FAFC");
}
