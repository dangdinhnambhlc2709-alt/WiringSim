using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace WiringSim.UI.Services;

public enum AppThemePreference
{
    Dark = 0,
    Light = 1,
    System = 2
}

public sealed class UserSettingsModel
{
    public AppThemePreference Theme { get; set; } = AppThemePreference.Light;
    public string Language { get; set; } = "en";
    public int LanguageSchemaVersion { get; set; } = WiringSim.Core.Services.AppSettingsData.CurrentLanguageSchemaVersion;
    public string UpdateFeedUrl { get; set; } = UpdateService.DefaultApiUrl;
    public string? SkippedUpdateVersion { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

/// <summary>
/// Bảng màu động dành cho bộ dựng đồ họa Vector trên Canvas (đổi ngay lập tức theo Sáng / Tối).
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
/// Quản lý giao diện động (Tối / Sáng / Theo thiết bị Windows) và đồng bộ DWM Immersive Dark Mode cho cửa sổ.
/// </summary>
public static class ThemeManager
{
    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;

    public const int DWMWCP_DEFAULT = 0;
    public const int DWMWCP_DONOTROUND = 1;
    public const int DWMWCP_ROUND = 2;

    private static ResourceDictionary? _activeThemeDict;
    private static ImageSource? _cachedAppIcon;
    private static bool _systemHooked;

    public static AppThemePreference CurrentPreference { get; private set; } = AppThemePreference.Light;
    public static bool IsEffectiveDark { get; private set; } = false;

    public static CanvasThemeColors CanvasColors { get; private set; } = CreateLightCanvasColors();

    public static event Action? ThemeChanged;

    public static void Initialize(AppThemePreference preference)
    {
        if (!_systemHooked)
        {
            _systemHooked = true;
            SystemEvents.UserPreferenceChanged += (_, e) =>
            {
                if (e.Category == UserPreferenceCategory.General && CurrentPreference == AppThemePreference.System)
                {
                    Application.Current?.Dispatcher.Invoke(() => ApplyTheme(AppThemePreference.System));
                }
            };
        }

        ApplyTheme(preference);
    }

    public static void ApplyTheme(AppThemePreference preference)
    {
        CurrentPreference = preference;
        bool useDark = preference switch
        {
            AppThemePreference.Light => false,
            AppThemePreference.System => !IsWindowsUsingLightTheme(),
            _ => true
        };

        IsEffectiveDark = useDark;
        CanvasColors = useDark ? CreateDarkCanvasColors() : CreateLightCanvasColors();

        if (Application.Current is not null)
        {
            string uriStr = useDark
                ? "pack://application:,,,/WiringSim;component/Themes/ThemeDark.xaml"
                : "pack://application:,,,/WiringSim;component/Themes/ThemeLight.xaml";
            var newDict = new ResourceDictionary { Source = new Uri(uriStr, UriKind.Absolute) };

            var merged = Application.Current.Resources.MergedDictionaries;
            int existingIdx = -1;
            for (int i = 0; i < merged.Count; i++)
            {
                string src = merged[i].Source?.OriginalString ?? string.Empty;
                if (merged[i] == _activeThemeDict || src.Contains("Themes/Theme", StringComparison.OrdinalIgnoreCase))
                {
                    existingIdx = i;
                    break;
                }
            }

            if (existingIdx >= 0) merged[existingIdx] = newDict;
            else merged.Insert(0, newDict);
            _activeThemeDict = newDict;

            foreach (Window win in Application.Current.Windows)
            {
                ApplyWindowDwmDarkMode(win, useDark);
            }
        }

        ThemeChanged?.Invoke();
    }

    public static void ApplyWindowDwmDarkMode(Window window, bool isDark)
    {
        try
        {
            IntPtr hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return;

            int val = isDark ? 1 : 0;
            if (DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref val, sizeof(int)) != 0)
            {
                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1, ref val, sizeof(int));
            }
        }
        catch
        {
            // Bỏ qua an toàn trên các phiên bản HĐH cũ
        }
    }

    public static void ApplyWindowCornerPreference(Window window, int cornerPreference)
    {
        try
        {
            IntPtr hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return;

            int pref = cornerPreference;
            DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int));
        }
        catch
        {
            // Bỏ qua an toàn trên Windows 10 hoặc HĐH không hỗ trợ DWMWA_WINDOW_CORNER_PREFERENCE
        }
    }

    public static ImageSource? GetAppIcon()
    {
        if (_cachedAppIcon is not null)
            return _cachedAppIcon;

        try
        {
            var frame = BitmapFrame.Create(new Uri("pack://application:,,,/Assets/app.ico", UriKind.Absolute));
            frame.Freeze();
            _cachedAppIcon = frame;
            return _cachedAppIcon;
        }
        catch
        {
            return null;
        }
    }

    private static bool IsWindowsUsingLightTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int v)
            {
                return v != 0;
            }
        }
        catch
        {
        }
        return false;
    }

    private static CanvasThemeColors FromCoreCanvasPalette(WiringSim.Core.Services.CanvasColorPalette p) => new(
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
        FromCoreCanvasPalette(WiringSim.Core.Services.ThemeTokenCatalog.GetCanvasPalette(isDark: true));

    private static CanvasThemeColors CreateLightCanvasColors() =>
        FromCoreCanvasPalette(WiringSim.Core.Services.ThemeTokenCatalog.GetCanvasPalette(isDark: false));
}

/// <summary>
/// Adapter đa ngôn ngữ phía WPF bọc <see cref="WiringSim.Core.Services.LocalizationManager"/>:
/// - Nguồn từ điển duy nhất nằm trong tài nguyên JSON nhúng của WiringSim.Core.
/// - Tự động đồng bộ vào <c>Application.Current.Resources.MergedDictionaries</c> để mọi <c>{DynamicResource Str.*}</c> trên XAML hoạt động bình thường.
/// </summary>
public static class LocalizationManager
{
    private static ResourceDictionary? _activeLangDict;

    static LocalizationManager()
    {
        WiringSim.Core.Services.LocalizationManager.LanguageApplying += SyncWpfResources;
        SyncWpfResources(WiringSim.Core.Services.LocalizationManager.CurrentLanguage);
    }

    public static string CurrentLanguage => WiringSim.Core.Services.LocalizationManager.CurrentLanguage;

    public static event Action? LanguageChanged
    {
        add => WiringSim.Core.Services.LocalizationManager.LanguageChanged += value;
        remove => WiringSim.Core.Services.LocalizationManager.LanguageChanged -= value;
    }

    /// <summary>Đảm bảo tài nguyên chuỗi ngôn ngữ đã được nạp vào Application.Current.Resources ngay khi khởi động WPF.</summary>
    public static void Initialize()
    {
        SyncWpfResources(WiringSim.Core.Services.LocalizationManager.CurrentLanguage);
    }

    public static void SetLanguage(string langCode) =>
        WiringSim.Core.Services.LocalizationManager.SetLanguage(langCode);

    public static string Get(string key) =>
        WiringSim.Core.Services.LocalizationManager.Get(key);

    public static string Format(string key, params object[] args) =>
        WiringSim.Core.Services.LocalizationManager.Format(key, args);

    public static ResourceDictionary CreateResourceDictionary(string langCode)
    {
        var dict = new ResourceDictionary();
        foreach (var kvp in WiringSim.Core.Services.LocalizationManager.GetDictionary(langCode))
        {
            dict[kvp.Key] = kvp.Value;
        }
        return dict;
    }

    private static void SyncWpfResources(string langCode)
    {
        if (Application.Current is null)
            return;

        void Apply()
        {
            var newDict = CreateResourceDictionary(langCode);
            var merged = Application.Current.Resources.MergedDictionaries;
            int existingIdx = _activeLangDict is not null ? merged.IndexOf(_activeLangDict) : -1;

            if (existingIdx >= 0) merged[existingIdx] = newDict;
            else merged.Add(newDict);

            _activeLangDict = newDict;
        }

        if (Application.Current.Dispatcher.CheckAccess())
            Apply();
        else
            Application.Current.Dispatcher.Invoke(Apply);
    }
}

/// <summary>
/// Đọc / lưu cấu hình người dùng (Theme, Language, UpdateFeedUrl) gọn nhẹ vào %LocalAppData%\WiringSim.
/// Tuyệt đối không ghi vào thư mục cài đặt ứng dụng để tuân thủ chuẩn Microsoft Store (MSIX).
/// </summary>
public static class AppSettingsStore
{
    public static string AppDataDirectory => WiringSim.Core.Services.AppSettingsService.DefaultAppDataDirectory;

    public static string SettingsPath => WiringSim.Core.Services.AppSettingsService.DefaultSettingsPath;

    public static string LogsDirectory => Path.Combine(AppDataDirectory, "Logs");

    public static UserSettingsModel Load() => LoadWithMigration(out _);

    public static UserSettingsModel LoadWithMigration(out bool migratedToEnglishDefault)
    {
        migratedToEnglishDefault = false;
        try
        {
            string? legacyPath = UpdateService.IsRunningAsUwpOrMsix()
                ? null
                : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "wiringsim.settings.json");

            var coreResult = WiringSim.Core.Services.AppSettingsService.LoadAndMigrate(SettingsPath, legacyPath);
            migratedToEnglishDefault = coreResult.MigratedToEnglishDefault;

            string rawJson = JsonSerializer.Serialize(coreResult.Settings);
            var loaded = JsonSerializer.Deserialize<UserSettingsModel>(rawJson) ?? new UserSettingsModel();
            loaded.Theme = (AppThemePreference)WiringSim.Core.Services.AppSettingsService.GetThemePreference(coreResult.Settings);
            loaded.Language = coreResult.Settings.Language;
            loaded.LanguageSchemaVersion = coreResult.Settings.LanguageSchemaVersion;

            // Tự động cập nhật URL mẫu cũ sang Repository chính thức dangdinhnambhlc2709-alt/WiringSim
            if (string.IsNullOrWhiteSpace(loaded.UpdateFeedUrl) ||
                loaded.UpdateFeedUrl.Contains("wiringsim/wiringsim", StringComparison.OrdinalIgnoreCase))
            {
                loaded.UpdateFeedUrl = UpdateService.DefaultApiUrl;
            }

            return loaded;
        }
        catch
        {
            return new UserSettingsModel();
        }
    }

    public static void Save(UserSettingsModel settings)
    {
        try
        {
            settings.Language = WiringSim.Core.Services.AppSettingsService.NormalizeLanguage(settings.Language);
            settings.LanguageSchemaVersion = Math.Max(
                settings.LanguageSchemaVersion,
                WiringSim.Core.Services.AppSettingsData.CurrentLanguageSchemaVersion);

            string rawJson = JsonSerializer.Serialize(settings);
            var coreData = JsonSerializer.Deserialize<WiringSim.Core.Services.AppSettingsData>(rawJson)
                ?? new WiringSim.Core.Services.AppSettingsData
                {
                    Language = settings.Language,
                    LanguageSchemaVersion = settings.LanguageSchemaVersion
                };

            WiringSim.Core.Services.AppSettingsService.Save(coreData, SettingsPath);
        }
        catch
        {
        }
    }
}
