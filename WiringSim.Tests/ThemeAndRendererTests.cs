using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using WiringSim.Core.Services;
using Xunit;

namespace WiringSim.Tests;

/// <summary>
/// Bộ kiểm thử hệ thống Theme Token, WCAG 2.1 AA, Persistence Theme &amp; Dọn nợ Renderer 2D (FEAT-006).
/// Batch R1: S67, S68 (160/160).
/// </summary>
public sealed class ThemeAndRendererTests
{
    private static readonly Regex HexColorRegex = new(@"^#(?:[0-9A-Fa-f]{6}|[0-9A-Fa-f]{8})$", RegexOptions.Compiled);

    private static double ComputeRelativeLuminance(string hex)
    {
        string raw = hex.Trim().TrimStart('#');
        if (raw.Length == 8)
            raw = raw[2..]; // Ignore alpha channel (AARRGGBB -> RRGGBB)

        double r = int.Parse(raw[0..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
        double g = int.Parse(raw[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
        double b = int.Parse(raw[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;

        static double Linearize(double c) =>
            c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);

        return 0.2126 * Linearize(r) + 0.7152 * Linearize(g) + 0.0722 * Linearize(b);
    }

    private static double ComputeContrastRatio(string hex1, string hex2)
    {
        double l1 = ComputeRelativeLuminance(hex1);
        double l2 = ComputeRelativeLuminance(hex2);
        if (l1 < l2) (l1, l2) = (l2, l1);
        return (l1 + 0.05) / (l2 + 0.05);
    }

    private static void AssertWcagContrast(string themeName, string label, string fgHex, string bgHex, double minRatio)
    {
        double ratio = ComputeContrastRatio(fgHex, bgHex);
        Assert.True(
            ratio >= minRatio,
            $"[{themeName}] WCAG AA FAIL for '{label}': {fgHex} on {bgHex} => {ratio:F2}:1 (required >= {minRatio:F1}:1)");
    }

    [Fact]
    public void S67_ThemeTokens_CoreCatalog_WcagAaContrast_BothThemes()
    {
        var light = ThemeTokenCatalog.LightChromeTokens;
        var dark = ThemeTokenCatalog.DarkChromeTokens;

        // 1. Đúng 36 khóa SolidColorBrush đối xứng 1:1 giữa Light & Warm Dark, mọi hex hợp lệ
        Assert.Equal(36, light.Count);
        Assert.Equal(36, dark.Count);
        Assert.Empty(light.Keys.Except(dark.Keys, StringComparer.Ordinal));
        Assert.Empty(dark.Keys.Except(light.Keys, StringComparer.Ordinal));

        foreach (var kv in light)
            Assert.Matches(HexColorRegex, kv.Value);
        foreach (var kv in dark)
            Assert.Matches(HexColorRegex, kv.Value);

        // 2. Khóa nguyên văn 10/10 hex neo Warm Dark của Chủ dự án + Ladder BoxBorderOffline #7A7167
        (string Key, string ExpectedHex)[] ownerAnchors =
        [
            ("AppBgBrush", "#171513"),
            ("TitleBarBgBrush", "#12100E"),
            ("ToolbarBgBrush", "#1B1815"),
            ("SurfaceBgBrush", "#1D1A17"),
            ("SubtleSurfaceBrush", "#181613"),
            ("CardBgBrush", "#25211D"),
            ("TextPrimaryBrush", "#EDE8DF"),
            ("TextMutedBrush", "#9F968B"),
            ("ButtonBgBrush", "#28231F"),
            ("ButtonBorderBrush", "#7A7167")
        ];
        foreach (var (key, expectedHex) in ownerAnchors)
        {
            Assert.Equal(expectedHex, dark[key], ignoreCase: true);
        }
        Assert.Equal("#7A7167", ThemeTokenCatalog.DarkLadder.BoxBorderOffline, ignoreCase: true);

        // 3. Kiểm toán WCAG 2.1 AA trên cả 2 theme (bỏ qua trạng thái hover thoáng qua như #342E28)
        var themes = new (string Name, IReadOnlyDictionary<string, string> Chrome, CanvasColorPalette Canvas, LadderThemePalette Ladder)[]
        {
            ("WarmDraftingLight", light, ThemeTokenCatalog.LightCanvas, ThemeTokenCatalog.LightLadder),
            ("WarmDark", dark, ThemeTokenCatalog.DarkCanvas, ThemeTokenCatalog.DarkLadder)
        };

        string[] textKeys = ["TextPrimaryBrush", "TextSecondaryBrush", "TextMutedBrush"];
        string[] primarySurfaces = ["SurfaceBgBrush", "CardBgBrush", "AppBgBrush"];
        string[] accentFgKeys = ["AccentBlueBrush", "AccentCyanBrush", "AccentGreenBrush", "DangerRedBrush", "AccentWarningBrush", "AccentPlcTealBrush"];
        string[] fillKeys = ["AccentPrimaryFillBrush", "AccentSuccessFillBrush", "AccentDangerFillBrush", "AccentWarningFillBrush", "AccentPlcFillBrush"];

        foreach (var (name, chrome, canvas, ladder) in themes)
        {
            // Chữ chính / phụ / mờ trên các nền chính >= 4.5:1
            foreach (string fg in textKeys)
            {
                foreach (string bg in primarySurfaces)
                    AssertWcagContrast(name, $"{fg} on {bg}", chrome[fg], chrome[bg], 4.5);
            }
            AssertWcagContrast(name, "TextPrimary on ToolbarBg", chrome["TextPrimaryBrush"], chrome["ToolbarBgBrush"], 4.5);
            AssertWcagContrast(name, "TextPrimary on ButtonBg", chrome["TextPrimaryBrush"], chrome["ButtonBgBrush"], 4.5);
            AssertWcagContrast(name, "TextPrimary on MenuBg", chrome["TextPrimaryBrush"], chrome["MenuBgBrush"], 4.5);
            AssertWcagContrast(name, "TextPrimary on InputBg", chrome["TextPrimaryBrush"], chrome["InputBgBrush"], 4.5);

            // Chữ nhấn & ngữ nghĩa trên Surface & Card >= 4.5:1
            foreach (string fg in accentFgKeys)
            {
                AssertWcagContrast(name, $"{fg} on SurfaceBg", chrome[fg], chrome["SurfaceBgBrush"], 4.5);
                AssertWcagContrast(name, $"{fg} on CardBg", chrome[fg], chrome["CardBgBrush"], 4.5);
            }

            // Chữ trắng #FFFFFF trên *FillBrush >= 4.5:1
            foreach (string fill in fillKeys)
                AssertWcagContrast(name, $"#FFFFFF on {fill}", "#FFFFFF", chrome[fill], 4.5);

            // Banner Info & Danger >= 4.5:1
            AssertWcagContrast(name, "BannerInfoFg on BannerInfoBg", chrome["BannerInfoFgBrush"], chrome["BannerInfoBgBrush"], 4.5);
            AssertWcagContrast(name, "BannerDangerFg on BannerDangerBg", chrome["BannerDangerFgBrush"], chrome["BannerDangerBgBrush"], 4.5);

            // Viền nghỉ (resting UI controls) >= 3.0:1 — không áp dụng cho trạng thái hover thoáng qua (#342E28)
            AssertWcagContrast(name, "ButtonBorder on SurfaceBg", chrome["ButtonBorderBrush"], chrome["SurfaceBgBrush"], 3.0);
            AssertWcagContrast(name, "ButtonBorder on CardBg", chrome["ButtonBorderBrush"], chrome["CardBgBrush"], 3.0);
            AssertWcagContrast(name, "ButtonBorder on ButtonBg", chrome["ButtonBorderBrush"], chrome["ButtonBgBrush"], 3.0);
            AssertWcagContrast(name, "ButtonBorder on CanvasBg", chrome["ButtonBorderBrush"], canvas.CanvasBgHex, 3.0);
            AssertWcagContrast(name, "MenuBorder on SurfaceBg", chrome["MenuBorderBrush"], chrome["SurfaceBgBrush"], 3.0);

            // Canvas & Ladder readability >= 4.5:1 và BoxBorderOffline >= 3.0:1
            AssertWcagContrast(name, "Canvas NameTagText on NameTagBg", canvas.NameTagTextHex, canvas.NameTagBgHex, 4.5);
            AssertWcagContrast(name, "Canvas SubText on BodyBottom", canvas.SubTextHex, canvas.BodyBottomHex, 4.5);
            AssertWcagContrast(name, "Canvas TooltipText on TooltipBg", canvas.TooltipTextHex, canvas.TooltipBgHex, 4.5);

            AssertWcagContrast(name, "Ladder WireOffline on CanvasBg", ladder.WireOffline, ladder.CanvasBg, 4.5);
            AssertWcagContrast(name, "Ladder WireOnlineTrue on CanvasBg", ladder.WireOnlineTrue, ladder.CanvasBg, 4.5);
            AssertWcagContrast(name, "Ladder WireOnlineFalse on CanvasBg", ladder.WireOnlineFalse, ladder.CanvasBg, 4.5);
            AssertWcagContrast(name, "Ladder BoxText on BoxFill", ladder.BoxText, ladder.BoxFill, 4.5);
            AssertWcagContrast(name, "Ladder CardHeaderFg on CardHeaderBg", ladder.CardHeaderFg, ladder.CardHeaderBg, 4.5);
            AssertWcagContrast(name, "Ladder AddrTeal on CanvasBg", ladder.AddrTeal, ladder.CanvasBg, 4.5);
            AssertWcagContrast(name, "Ladder ParamStub on CanvasBg", ladder.ParamStub, ladder.CanvasBg, 4.5);
            AssertWcagContrast(name, "Ladder LiteralBlue on CanvasBg", ladder.LiteralBlue, ladder.CanvasBg, 4.5);
            AssertWcagContrast(name, "Ladder LiveBadgeFg on LiveBadgeBg", ladder.LiveBadgeFg, ladder.LiveBadgeBg, 4.5);
            AssertWcagContrast(name, "Ladder BoxBorderOffline on CanvasBg", ladder.BoxBorderOffline, ladder.CanvasBg, 3.0);
            AssertWcagContrast(name, "Ladder BoxBorderOffline on BoxFill", ladder.BoxBorderOffline, ladder.BoxFill, 3.0);
        }

        // 4. API truy xuất theo isDark khớp trực tiếp
        Assert.Same(light, ThemeTokenCatalog.GetChromeTokens(isDark: false));
        Assert.Same(dark, ThemeTokenCatalog.GetChromeTokens(isDark: true));
        Assert.Equal(ThemeTokenCatalog.LightCanvas, ThemeTokenCatalog.GetCanvasPalette(isDark: false));
        Assert.Equal(ThemeTokenCatalog.DarkCanvas, ThemeTokenCatalog.GetCanvasPalette(isDark: true));
        Assert.Equal(ThemeTokenCatalog.LightLadder, ThemeTokenCatalog.GetLadderPalette(isDark: false));
        Assert.Equal(ThemeTokenCatalog.DarkLadder, ThemeTokenCatalog.GetLadderPalette(isDark: true));
    }

    [Fact]
    public void S68_ThemePersistence_AppSettingsService_ThemeRoundTrip_PreservesS61()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"WiringSim_S68_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        string settingsPath = Path.Combine(tempDir, "wiringsim.settings.json");

        try
        {
            // (1) Cài mới (chưa có tệp): GetThemePreference trả mặc định 1 (Warm Drafting Light)
            var fresh = AppSettingsService.LoadAndMigrate(settingsPath);
            Assert.False(fresh.FileExisted);
            Assert.Equal(AppSettingsService.ThemeLight, AppSettingsService.GetThemePreference(fresh.Settings));

            // (2) Tệp cũ có sẵn "Theme": 0 (Dark): tôn trọng tuyệt đối 0, KHÔNG ép di trú sang 1
            const string existingDarkJson = """
            {
              "Language": "en",
              "LanguageSchemaVersion": 2,
              "Theme": 0
            }
            """;
            File.WriteAllText(settingsPath, existingDarkJson, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            var loadedDark = AppSettingsService.LoadAndMigrate(settingsPath);
            Assert.True(loadedDark.FileExisted);
            Assert.Equal(AppSettingsService.ThemeDark, AppSettingsService.GetThemePreference(loadedDark.Settings));
            Assert.NotNull(loadedDark.Settings.ExtensionData);
            Assert.Equal(0, loadedDark.Settings.ExtensionData!["Theme"].GetInt32());

            // (3) SaveThemePreference(1) / (0) / (2): round-trip chính xác & ExtensionData["Theme"] luôn tồn tại (bảo toàn S61)
            foreach (int code in new[] { AppSettingsService.ThemeLight, AppSettingsService.ThemeDark, AppSettingsService.ThemeSystem })
            {
                AppSettingsService.SaveThemePreference(code, settingsPath);
                var reloaded = AppSettingsService.LoadAndMigrate(settingsPath);
                Assert.Equal(code, AppSettingsService.GetThemePreference(reloaded.Settings));
                Assert.NotNull(reloaded.Settings.ExtensionData);
                Assert.True(reloaded.Settings.ExtensionData!.ContainsKey("Theme"));
                Assert.Equal(code, reloaded.Settings.ExtensionData["Theme"].GetInt32());
            }

            // (4) Giá trị ngoài miền ("Theme": 99): rơi an toàn về mặc định 1 (Warm Drafting Light)
            const string outOfRangeJson = """
            {
              "Language": "en",
              "LanguageSchemaVersion": 2,
              "Theme": 99
            }
            """;
            File.WriteAllText(settingsPath, outOfRangeJson, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            var outOfRange = AppSettingsService.LoadAndMigrate(settingsPath);
            Assert.Equal(AppSettingsService.ThemeLight, AppSettingsService.GetThemePreference(outOfRange.Settings));
            Assert.Equal(AppSettingsService.ThemeLight, AppSettingsService.NormalizeThemePreference(99));

            // (5) Tệp có Language="vi" + UpdateFeedUrl: SaveThemePreference bảo toàn nguyên vẹn mọi khóa & UTF-8 không BOM
            const string viWithFeedJson = """
            {
              "Language": "vi",
              "LanguageSchemaVersion": 2,
              "UpdateFeedUrl": "https://example.invalid/custom/releases",
              "Theme": 1
            }
            """;
            File.WriteAllText(settingsPath, viWithFeedJson, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            AppSettingsService.SaveThemePreference(AppSettingsService.ThemeDark, settingsPath);

            byte[] rawBytes = File.ReadAllBytes(settingsPath);
            bool hasBom = rawBytes.Length >= 3 && rawBytes[0] == 0xEF && rawBytes[1] == 0xBB && rawBytes[2] == 0xBF;
            Assert.False(hasBom);

            var preserved = AppSettingsService.LoadAndMigrate(settingsPath);
            Assert.Equal("vi", preserved.Settings.Language);
            Assert.Equal(AppSettingsData.CurrentLanguageSchemaVersion, preserved.Settings.LanguageSchemaVersion);
            Assert.Equal(AppSettingsService.ThemeDark, AppSettingsService.GetThemePreference(preserved.Settings));
            Assert.NotNull(preserved.Settings.ExtensionData);
            Assert.Equal(0, preserved.Settings.ExtensionData!["Theme"].GetInt32());
            Assert.Equal("https://example.invalid/custom/releases", preserved.Settings.ExtensionData["UpdateFeedUrl"].GetString());
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }
}
