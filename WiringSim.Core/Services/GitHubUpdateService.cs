using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace WiringSim.Core.Services;

public enum AppUpdateStatus
{
    UpToDate,
    UpdateAvailable,
    Error
}

public sealed record AppUpdateCheckResult(
    AppUpdateStatus Status,
    string CurrentVersionLabel,
    string? LatestTagName = null,
    string? ReleaseNotes = null,
    string? ReleasePageUrl = null,
    string? ApkDownloadUrl = null,
    string? ApkFileName = null,
    string? ErrorMessage = null)
{
    /// <summary>
    /// URL mở khi người dùng nhấn "Tải bản cập nhật": ưu tiên link trực tiếp tệp .apk,
    /// nếu Release chưa đính kèm .apk thì mở trang Release trên GitHub.
    /// </summary>
    public string BestDownloadUrl =>
        !string.IsNullOrWhiteSpace(ApkDownloadUrl)
            ? ApkDownloadUrl!
            : (!string.IsNullOrWhiteSpace(ReleasePageUrl)
                ? ReleasePageUrl!
                : GitHubUpdateService.DefaultReleasesPageUrl);

    public bool HasDirectApkAsset => !string.IsNullOrWhiteSpace(ApkDownloadUrl);
}

/// <summary>
/// Dịch vụ kiểm tra cập nhật đa nền tảng (0 NuGet bên thứ ba) kết nối trực tiếp GitHub Releases API
/// chung kho phát hành với bản Windows PC (dangdinhnambhlc2709-alt/WiringSim).
/// </summary>
public static class GitHubUpdateService
{
    public const string RepoOwner = "dangdinhnambhlc2709-alt";
    public const string RepoName = "WiringSim";
    public const string DefaultApiUrl = $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases?per_page=15";
    public const string DefaultReleasesPageUrl = $"https://github.com/{RepoOwner}/{RepoName}/releases";

    private static readonly HttpClient ApiClient = CreateHttpClient();

    /// <summary>
    /// Cho phép tầng khởi động nền tảng (ví dụ MainActivity trên Android) truyền vào phiên bản thực tế
    /// từ PackageInfo.VersionName (mặc định đọc từ Assembly / 1.4.0).
    /// </summary>
    public static string? OverrideCurrentVersion { get; set; }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(6)
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("WiringSim-Android");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public static string GetCurrentVersionLabel()
    {
        if (!string.IsNullOrWhiteSpace(OverrideCurrentVersion))
        {
            string raw = OverrideCurrentVersion.Trim();
            return raw.StartsWith('v') || raw.StartsWith('V') ? raw : $"v{raw}";
        }

        var asm = Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();
        var infoAttr = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>();
        if (!string.IsNullOrWhiteSpace(infoAttr?.InformationalVersion))
        {
            string raw = infoAttr.InformationalVersion.Split('+')[0].Trim();
            if (!string.IsNullOrWhiteSpace(raw) && raw != "1.0.0")
                return raw.StartsWith('v') || raw.StartsWith('V') ? raw : $"v{raw}";
        }

        var v = asm.GetName().Version;
        if (v is not null && (v.Major > 1 || v.Minor > 0 || v.Build > 0))
            return $"v{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";

        return "v1.4.0";
    }

    /// <summary>
    /// Chuẩn hóa tag phiên bản (ví dụ "android-v1.4.1", "v1.4.0_Release", "v1.5.0-android", "1.4.1") về System.Version(major, minor, build).
    /// </summary>
    public static Version NormalizeVersion(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return new Version(1, 0, 0);

        string s = raw.Trim();
        if (s.StartsWith("android-", StringComparison.OrdinalIgnoreCase))
            s = s["android-".Length..];
        s = s.TrimStart('v', 'V');

        var match = Regex.Match(s, @"^(\d+)(?:\.(\d+))?(?:\.(\d+))?(?:\.(\d+))?");
        if (!match.Success)
            return new Version(1, 0, 0);

        int major = int.Parse(match.Groups[1].Value);
        int minor = match.Groups[2].Success ? int.Parse(match.Groups[2].Value) : 0;
        int build = match.Groups[3].Success ? int.Parse(match.Groups[3].Value) : 0;
        return new Version(major, minor, build);
    }

    public static async Task<AppUpdateCheckResult> CheckForUpdateAsync(
        string? currentVersionOverride = null,
        CancellationToken ct = default)
    {
        string currentLabel = !string.IsNullOrWhiteSpace(currentVersionOverride)
            ? (currentVersionOverride.Trim().StartsWith('v') || currentVersionOverride.Trim().StartsWith('V')
                ? currentVersionOverride.Trim()
                : $"v{currentVersionOverride.Trim()}")
            : GetCurrentVersionLabel();

        try
        {
            using var resp = await ApiClient.GetAsync(DefaultApiUrl, ct).ConfigureAwait(false);

            if (resp.StatusCode == HttpStatusCode.NotFound)
            {
                return new AppUpdateCheckResult(
                    AppUpdateStatus.UpToDate,
                    currentLabel,
                    ReleasePageUrl: DefaultReleasesPageUrl);
            }

            resp.EnsureSuccessStatusCode();

            string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return EvaluateAndroidReleasesJson(json, currentLabel);
        }
        catch (TaskCanceledException)
        {
            return new AppUpdateCheckResult(
                AppUpdateStatus.Error,
                currentLabel,
                ReleasePageUrl: DefaultReleasesPageUrl,
                ErrorMessage: "Request timed out (6s).");
        }
        catch (Exception ex)
        {
            return new AppUpdateCheckResult(
                AppUpdateStatus.Error,
                currentLabel,
                ReleasePageUrl: DefaultReleasesPageUrl,
                ErrorMessage: ex.Message);
        }
    }

    /// <summary>
    /// Lọc danh sách GitHub Releases cho nền tảng Android:
    /// - Bỏ qua draft và prerelease.
    /// - Chỉ nhận Release có tag bắt đầu bằng "android-v" hoặc có đính kèm tệp .apk, bỏ qua hoàn toàn các tag Windows.
    /// </summary>
    public static AppUpdateCheckResult EvaluateAndroidReleasesJson(string json, string currentLabel)
    {
        Version currentVer = NormalizeVersion(currentLabel);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var candidates = new System.Collections.Generic.List<JsonElement>();
        if (root.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in root.EnumerateArray())
                candidates.Add(item);
        }
        else if (root.ValueKind == JsonValueKind.Object)
        {
            candidates.Add(root);
        }

        Version? bestVer = null;
        string? bestTag = null;
        string? bestBody = null;
        string bestHtmlUrl = DefaultReleasesPageUrl;
        string? bestApkUrl = null;
        string? bestApkName = null;

        foreach (var rel in candidates)
        {
            if (rel.TryGetProperty("draft", out var dEl) && dEl.ValueKind == JsonValueKind.True)
                continue;
            if (rel.TryGetProperty("prerelease", out var pEl) && pEl.ValueKind == JsonValueKind.True)
                continue;

            string tag = rel.TryGetProperty("tag_name", out var tEl) ? (tEl.GetString() ?? string.Empty).Trim() : string.Empty;
            string body = rel.TryGetProperty("body", out var bEl) ? (bEl.GetString() ?? string.Empty) : string.Empty;
            string htmlUrl = rel.TryGetProperty("html_url", out var uEl) ? (uEl.GetString() ?? DefaultReleasesPageUrl) : DefaultReleasesPageUrl;

            string? apkUrl = null;
            string? apkName = null;

            if (rel.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assetsEl.EnumerateArray())
                {
                    string name = asset.TryGetProperty("name", out var nEl) ? (nEl.GetString() ?? string.Empty) : string.Empty;
                    string dl = asset.TryGetProperty("browser_download_url", out var dlEl) ? (dlEl.GetString() ?? string.Empty) : string.Empty;
                    if (string.IsNullOrWhiteSpace(dl)) continue;

                    if (name.EndsWith(".apk", StringComparison.OrdinalIgnoreCase))
                    {
                        // Ưu tiên bản signed/universal nếu có nhiều asset .apk
                        if (apkUrl is null || name.Contains("signed", StringComparison.OrdinalIgnoreCase))
                        {
                            apkUrl = dl;
                            apkName = name;
                        }
                    }
                }
            }

            bool isAndroidRelease =
                tag.StartsWith("android-v", StringComparison.OrdinalIgnoreCase)
                || !string.IsNullOrWhiteSpace(apkUrl);
            if (!isAndroidRelease)
                continue;

            Version remoteVer = NormalizeVersion(tag);
            string normalizedTag = string.IsNullOrWhiteSpace(tag) ? $"android-v{remoteVer}" : tag;

            if (bestVer is null || remoteVer > bestVer)
            {
                bestVer = remoteVer;
                bestTag = normalizedTag;
                bestBody = body;
                bestHtmlUrl = htmlUrl;
                bestApkUrl = apkUrl;
                bestApkName = apkName;
            }
        }

        if (bestVer is null || string.IsNullOrWhiteSpace(bestTag))
        {
            return new AppUpdateCheckResult(
                AppUpdateStatus.UpToDate,
                currentLabel,
                ReleasePageUrl: DefaultReleasesPageUrl);
        }

        if (bestVer > currentVer)
        {
            return new AppUpdateCheckResult(
                AppUpdateStatus.UpdateAvailable,
                currentLabel,
                LatestTagName: bestTag,
                ReleaseNotes: SummarizeReleaseNotes(bestBody),
                ReleasePageUrl: bestHtmlUrl,
                ApkDownloadUrl: bestApkUrl,
                ApkFileName: bestApkName);
        }

        return new AppUpdateCheckResult(
            AppUpdateStatus.UpToDate,
            currentLabel,
            LatestTagName: bestTag,
            ReleasePageUrl: bestHtmlUrl);
    }

    public static bool IsVersionDismissed(string? latestTag)
    {
        if (string.IsNullOrWhiteSpace(latestTag)) return false;
        try
        {
            string path = GetPrefsFilePath();
            if (!File.Exists(path)) return false;
            string json = File.ReadAllText(path);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("dismissedTag", out var el)) return false;
            string? saved = el.GetString();
            if (string.IsNullOrWhiteSpace(saved)) return false;
            return string.Equals(saved.Trim(), latestTag.Trim(), StringComparison.OrdinalIgnoreCase)
                || NormalizeVersion(saved) == NormalizeVersion(latestTag);
        }
        catch
        {
            return false;
        }
    }

    public static void MarkVersionDismissed(string? latestTag)
    {
        if (string.IsNullOrWhiteSpace(latestTag)) return;
        try
        {
            string path = GetPrefsFilePath();
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(dir))
                Directory.CreateDirectory(dir);
            string json = JsonSerializer.Serialize(new { dismissedTag = latestTag.Trim() });
            File.WriteAllText(path, json);
        }
        catch
        {
        }
    }

    private static string GetPrefsFilePath()
    {
        string baseDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(baseDir))
            baseDir = Path.GetTempPath();
        return Path.Combine(baseDir, "WiringSim", "update_prefs.json");
    }

    private static string SummarizeReleaseNotes(string? rawBody)
    {
        if (string.IsNullOrWhiteSpace(rawBody))
            return string.Empty;

        string cleaned = rawBody.Replace("\r\n", "\n").Trim();
        if (cleaned.Length > 750)
            cleaned = cleaned[..750].TrimEnd() + "\n...";
        return cleaned;
    }
}
