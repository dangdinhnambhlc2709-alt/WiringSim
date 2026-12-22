using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace WiringSim.Core.Services;

/// <summary>
/// Quản lý Đa ngôn ngữ chuẩn hóa (Tiếng Việt / English) chạy độc lập hoàn toàn trong WiringSim.Core
/// dựa trên tài nguyên JSON nhúng (Strings.vi.json / Strings.en.json), không phụ thuộc WPF/UI.
/// </summary>
public static class LocalizationManager
{
    private static readonly Dictionary<string, IReadOnlyDictionary<string, string>> _dictionaries =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["vi"] = LoadEmbeddedDictionary("vi"),
            ["en"] = LoadEmbeddedDictionary("en")
        };

    private static IReadOnlyDictionary<string, string> _activeDict = _dictionaries["en"];

    public static string CurrentLanguage { get; private set; } = "en";

    /// <summary>
    /// Sự kiện nội bộ cho phép lớp UI (WPF / Avalonia) đồng bộ ResourceDictionary trước khi LanguageChanged kích hoạt.
    /// </summary>
    public static event Action<string>? LanguageApplying;

    public static event Action? LanguageChanged;

    public static void SetLanguage(string langCode)
    {
        string normalized = string.Equals(langCode, "vi", StringComparison.OrdinalIgnoreCase) ? "vi" : "en";
        CurrentLanguage = normalized;
        _activeDict = _dictionaries[normalized];

        LanguageApplying?.Invoke(normalized);
        LanguageChanged?.Invoke();
    }

    public static string Get(string key)
    {
        if (_activeDict.TryGetValue(key, out string? value))
            return value;

        if (_dictionaries["en"].TryGetValue(key, out string? fallback))
            return fallback;

        return $"[{key}]";
    }

    public static string Format(string key, params object[] args)
    {
        string pattern = Get(key);
        return string.Format(CultureInfo.InvariantCulture, pattern, args);
    }

    public static IReadOnlyDictionary<string, string> GetDictionary(string langCode)
    {
        string normalized = string.Equals(langCode, "vi", StringComparison.OrdinalIgnoreCase) ? "vi" : "en";
        return _dictionaries[normalized];
    }

    private static IReadOnlyDictionary<string, string> LoadEmbeddedDictionary(string langCode)
    {
        Assembly asm = typeof(LocalizationManager).Assembly;
        string suffix = $"Resources.Strings.{langCode}.json";
        string? resName = asm.GetManifestResourceNames()
            .FirstOrDefault(n => n.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));

        if (resName is null)
            throw new InvalidOperationException($"Embedded localization resource '{suffix}' was not found in WiringSim.Core.");

        using Stream? stream = asm.GetManifestResourceStream(resName)
            ?? throw new InvalidOperationException($"Failed to open embedded localization resource '{resName}'.");

        var dict = JsonSerializer.Deserialize<Dictionary<string, string>>(stream)
            ?? throw new InvalidOperationException($"Failed to parse localization resource '{resName}'.");

        return dict;
    }
}
