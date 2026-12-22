using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WiringSim.Core.Services;

public sealed class AppSettingsData
{
    public const int CurrentLanguageSchemaVersion = 2;

    public string Language { get; set; } = "en";
    public int LanguageSchemaVersion { get; set; } = CurrentLanguageSchemaVersion;

    /// <summary>
    /// Bảo toàn 100% các trường đặc thù nền tảng (vd. Theme, UpdateFeedUrl, SkippedUpdateVersion của WPF)
    /// khi đọc/ghi qua lại giữa WPF và Avalonia.
    /// </summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

public sealed record AppSettingsLoadResult(
    AppSettingsData Settings,
    bool FileExisted,
    bool MigratedToEnglishDefault);

/// <summary>
/// Dịch vụ persistence cài đặt duy nhất trong WiringSim.Core dùng chung cho WPF &amp; Avalonia
/// (Desktop + Android sandbox, 0 tệp WiringSim.Android/).
/// </summary>
public static class AppSettingsService
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    private sealed class RawAppSettingsDto
    {
        public string? Language { get; set; }
        public int? LanguageSchemaVersion { get; set; }

        [JsonExtensionData]
        public Dictionary<string, JsonElement>? ExtensionData { get; set; }
    }

    public static string DefaultAppDataDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WiringSim");

    public static string DefaultSettingsPath =>
        Path.Combine(DefaultAppDataDirectory, "wiringsim.settings.json");

    public static string NormalizeLanguage(string? langCode) =>
        string.Equals(langCode, "vi", StringComparison.OrdinalIgnoreCase) ? "vi" : "en";

    /// <summary>
    /// Đọc settings từ settingsPath (mặc định LocalApplicationData/WiringSim/wiringsim.settings.json),
    /// thực hiện di trú một lần vi -&gt; en nếu tệp tồn tại với LanguageSchemaVersion &lt; 2,
    /// và tự lưu lại khi có di trú. Không ném ngoại lệ ra UI khi tệp hỏng.
    /// </summary>
    public static AppSettingsLoadResult LoadAndMigrate(
        string? settingsPath = null,
        string? legacyFallbackPath = null)
    {
        string targetPath = string.IsNullOrWhiteSpace(settingsPath) ? DefaultSettingsPath : settingsPath;

        try
        {
            string? sourcePath = File.Exists(targetPath) ? targetPath : null;
            bool migratedFromLegacy = false;

            if (sourcePath is null &&
                !string.IsNullOrWhiteSpace(legacyFallbackPath) &&
                File.Exists(legacyFallbackPath))
            {
                sourcePath = legacyFallbackPath;
                migratedFromLegacy = true;
            }

            if (sourcePath is null)
            {
                return new AppSettingsLoadResult(
                    new AppSettingsData
                    {
                        Language = "en",
                        LanguageSchemaVersion = AppSettingsData.CurrentLanguageSchemaVersion
                    },
                    FileExisted: false,
                    MigratedToEnglishDefault: false);
            }

            string json = File.ReadAllText(sourcePath, Encoding.UTF8);
            var raw = JsonSerializer.Deserialize<RawAppSettingsDto>(json);
            if (raw is null)
            {
                return CreateSafeDefault();
            }

            int rawSchemaVersion = raw.LanguageSchemaVersion ?? 0;
            bool needsSchemaMigration = rawSchemaVersion < AppSettingsData.CurrentLanguageSchemaVersion;
            bool wasVietnamese = string.Equals(raw.Language, "vi", StringComparison.OrdinalIgnoreCase);

            var data = new AppSettingsData
            {
                Language = needsSchemaMigration ? "en" : NormalizeLanguage(raw.Language),
                LanguageSchemaVersion = needsSchemaMigration
                    ? AppSettingsData.CurrentLanguageSchemaVersion
                    : rawSchemaVersion,
                ExtensionData = SanitizeExtensionData(raw.ExtensionData)
            };

            bool migratedToEnglishDefault = needsSchemaMigration && wasVietnamese;
            if (needsSchemaMigration || migratedFromLegacy)
            {
                Save(data, targetPath);
            }

            return new AppSettingsLoadResult(
                data,
                FileExisted: true,
                MigratedToEnglishDefault: migratedToEnglishDefault);
        }
        catch
        {
            return CreateSafeDefault();
        }
    }

    /// <summary>
    /// Ghi hợp nhất vào settingsPath (tạo thư mục nếu chưa có, UTF-8 không BOM, WriteIndented = true),
    /// bảo toàn nguyên vẹn ExtensionData.
    /// </summary>
    public static void Save(AppSettingsData settings, string? settingsPath = null)
    {
        ArgumentNullException.ThrowIfNull(settings);

        string targetPath = string.IsNullOrWhiteSpace(settingsPath) ? DefaultSettingsPath : settingsPath;
        try
        {
            var payload = new AppSettingsData
            {
                Language = NormalizeLanguage(settings.Language),
                LanguageSchemaVersion = Math.Max(settings.LanguageSchemaVersion, AppSettingsData.CurrentLanguageSchemaVersion),
                ExtensionData = SanitizeExtensionData(settings.ExtensionData)
            };

            string? dir = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string json = JsonSerializer.Serialize(payload, WriteOptions);
            File.WriteAllText(targetPath, json, Utf8NoBom);
        }
        catch
        {
        }
    }

    /// <summary>
    /// Tiện ích lưu nhanh thay đổi ngôn ngữ cho UI (đặt LanguageSchemaVersion = 2, giữ nguyên mọi khóa khác trong tệp).
    /// </summary>
    public static void SaveLanguagePreference(string langCode, string? settingsPath = null)
    {
        string targetPath = string.IsNullOrWhiteSpace(settingsPath) ? DefaultSettingsPath : settingsPath;
        AppSettingsData data;

        try
        {
            if (File.Exists(targetPath))
            {
                string json = File.ReadAllText(targetPath, Encoding.UTF8);
                var raw = JsonSerializer.Deserialize<RawAppSettingsDto>(json);
                data = new AppSettingsData
                {
                    Language = NormalizeLanguage(langCode),
                    LanguageSchemaVersion = AppSettingsData.CurrentLanguageSchemaVersion,
                    ExtensionData = SanitizeExtensionData(raw?.ExtensionData)
                };
            }
            else
            {
                data = new AppSettingsData
                {
                    Language = NormalizeLanguage(langCode),
                    LanguageSchemaVersion = AppSettingsData.CurrentLanguageSchemaVersion
                };
            }
        }
        catch
        {
            data = new AppSettingsData
            {
                Language = NormalizeLanguage(langCode),
                LanguageSchemaVersion = AppSettingsData.CurrentLanguageSchemaVersion
            };
        }

        Save(data, targetPath);
    }

    private static AppSettingsLoadResult CreateSafeDefault() =>
        new(
            new AppSettingsData
            {
                Language = "en",
                LanguageSchemaVersion = AppSettingsData.CurrentLanguageSchemaVersion
            },
            FileExisted: false,
            MigratedToEnglishDefault: false);

    private static Dictionary<string, JsonElement>? SanitizeExtensionData(Dictionary<string, JsonElement>? source)
    {
        if (source is null || source.Count == 0)
            return null;

        var copy = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var kvp in source)
        {
            if (string.Equals(kvp.Key, nameof(AppSettingsData.Language), StringComparison.OrdinalIgnoreCase) ||
                string.Equals(kvp.Key, nameof(AppSettingsData.LanguageSchemaVersion), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            copy[kvp.Key] = kvp.Value.Clone();
        }

        return copy.Count > 0 ? copy : null;
    }
}
