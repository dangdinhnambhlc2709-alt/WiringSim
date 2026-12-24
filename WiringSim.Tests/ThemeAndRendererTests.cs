using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using WiringSim.Core.Services;
using Xunit;

namespace WiringSim.Tests;

/// <summary>
/// Bộ kiểm thử hệ thống Theme Token, WCAG 2.1 AA, Persistence Theme &amp; Dọn nợ Renderer 2D (FEAT-006).
/// Batch R1: S67, S68 (160/160); Batch R3: +S69, +S72 (162/162).
/// </summary>
public sealed class ThemeAndRendererTests
{
    private static readonly Regex HexColorRegex = new(@"^#(?:[0-9A-Fa-f]{6}|[0-9A-Fa-f]{8})$", RegexOptions.Compiled);
    private static readonly XNamespace XamlXNamespace = "http://schemas.microsoft.com/winfx/2006/xaml";
    private static readonly Regex LegacyWcagHexRegex = new(@"#(?:2DD4BF|FDE047|FCA5A5)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex XmlCommentRegex = new(@"<!--[\s\S]*?-->", RegexOptions.Compiled);
    private static readonly Regex CSharpBlockCommentRegex = new(@"/\*[\s\S]*?\*/", RegexOptions.Compiled);
    private static readonly Regex CSharpLineCommentRegex = new(@"//[^\r\n]*", RegexOptions.Compiled);

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "WiringSim.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new InvalidOperationException($"Cannot locate WiringSim.sln above {AppContext.BaseDirectory}");
    }

    private static string StripComments(string source, bool isXml)
    {
        if (isXml)
            return XmlCommentRegex.Replace(source, string.Empty);

        string noBlock = CSharpBlockCommentRegex.Replace(source, string.Empty);
        return CSharpLineCommentRegex.Replace(noBlock, string.Empty);
    }

    private static Dictionary<string, string> ReadSolidColorBrushes(XElement container)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var el in container.Elements().Where(e => e.Name.LocalName == "SolidColorBrush"))
        {
            string? key = el.Attribute(XamlXNamespace + "Key")?.Value;
            string? color = el.Attribute("Color")?.Value;
            Assert.False(string.IsNullOrWhiteSpace(key), "SolidColorBrush missing x:Key");
            Assert.False(string.IsNullOrWhiteSpace(color), $"SolidColorBrush '{key}' missing Color");
            map[key!] = color!;
        }
        return map;
    }

    private static string ExtractCSharpMethodBody(string cleanSource, string signaturePattern)
    {
        var match = Regex.Match(cleanSource, signaturePattern, RegexOptions.Singleline);
        Assert.True(match.Success, $"Method signature not found: {signaturePattern}");

        int idx = match.Index + match.Length;
        while (idx < cleanSource.Length && char.IsWhiteSpace(cleanSource[idx]))
            idx++;

        if (idx + 1 < cleanSource.Length && cleanSource[idx] == '=' && cleanSource[idx + 1] == '>')
        {
            int semi = cleanSource.IndexOf(';', idx + 2);
            return semi > idx ? cleanSource[idx..(semi + 1)] : cleanSource[idx..];
        }

        int openBrace = cleanSource.IndexOf('{', idx);
        Assert.True(openBrace >= 0, $"Opening brace not found for signature: {signaturePattern}");

        int depth = 0;
        for (int i = openBrace; i < cleanSource.Length; i++)
        {
            if (cleanSource[i] == '{') depth++;
            else if (cleanSource[i] == '}')
            {
                depth--;
                if (depth == 0)
                    return cleanSource[openBrace..(i + 1)];
            }
        }
        return cleanSource[openBrace..];
    }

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

    [Fact]
    public void S69_ThemeParity_WpfAndAvalonia_ResourceKeys_AndZeroHardcodedChromeHex()
    {
        string repoRoot = FindRepoRoot();

        // 1. Parse WPF ThemeLight.xaml & ThemeDark.xaml and Avalonia App.axaml ThemeDictionaries
        var wpfLightDoc = XDocument.Load(Path.Combine(repoRoot, "WiringSim", "Themes", "ThemeLight.xaml"));
        var wpfDarkDoc = XDocument.Load(Path.Combine(repoRoot, "WiringSim", "Themes", "ThemeDark.xaml"));
        var avaloniaAppDoc = XDocument.Load(Path.Combine(repoRoot, "WiringSim.Avalonia", "App.axaml"));

        var wpfLight = ReadSolidColorBrushes(wpfLightDoc.Root!);
        var wpfDark = ReadSolidColorBrushes(wpfDarkDoc.Root!);

        var themeDicts = avaloniaAppDoc.Descendants()
            .First(e => e.Name.LocalName == "ResourceDictionary.ThemeDictionaries")
            .Elements()
            .Where(e => e.Name.LocalName == "ResourceDictionary")
            .ToDictionary(e => e.Attribute(XamlXNamespace + "Key")!.Value, e => e, StringComparer.Ordinal);

        Assert.True(themeDicts.ContainsKey("Light"), "App.axaml missing Light ThemeDictionary");
        Assert.True(themeDicts.ContainsKey("Dark"), "App.axaml missing Dark ThemeDictionary");

        var avaloniaLight = ReadSolidColorBrushes(themeDicts["Light"]);
        var avaloniaDark = ReadSolidColorBrushes(themeDicts["Dark"]);

        static void AssertCatalogParity(
            string label,
            IReadOnlyDictionary<string, string> actual,
            IReadOnlyDictionary<string, string> expected)
        {
            Assert.Equal(expected.Count, actual.Count);
            Assert.Empty(expected.Keys.Except(actual.Keys, StringComparer.Ordinal));
            Assert.Empty(actual.Keys.Except(expected.Keys, StringComparer.Ordinal));
            foreach (var (key, hex) in expected)
            {
                Assert.True(
                    string.Equals(hex, actual[key], StringComparison.OrdinalIgnoreCase),
                    $"[{label}] Token mismatch for '{key}': expected {hex}, actual {actual[key]}");
            }
        }

        AssertCatalogParity("WPF Light", wpfLight, ThemeTokenCatalog.LightChromeTokens);
        AssertCatalogParity("WPF Dark", wpfDark, ThemeTokenCatalog.DarkChromeTokens);
        AssertCatalogParity("Avalonia Light", avaloniaLight, ThemeTokenCatalog.LightChromeTokens);
        AssertCatalogParity("Avalonia Dark", avaloniaDark, ThemeTokenCatalog.DarkChromeTokens);

        // 2. Xác nhận CanvasThemeColors & LadderThemePalette cả 2 nền trên WPF & Avalonia đọc từ Core ThemeTokenCatalog
        string wpfThemeMgr = StripComments(File.ReadAllText(Path.Combine(repoRoot, "WiringSim", "UI", "Services", "ThemeAndLocalizationManagers.cs")), isXml: false);
        string avaThemeMgr = StripComments(File.ReadAllText(Path.Combine(repoRoot, "WiringSim.Avalonia", "Services", "AvaloniaThemeManager.cs")), isXml: false);
        string wpfGraphCanvas = StripComments(File.ReadAllText(Path.Combine(repoRoot, "WiringSim", "UI", "Controls", "PlcLadderEditorControl.GraphCanvas.cs")), isXml: false);
        string avaPlcView = StripComments(File.ReadAllText(Path.Combine(repoRoot, "WiringSim.Avalonia", "Views", "PlcLadderView.axaml.cs")), isXml: false);

        Assert.Contains("ThemeTokenCatalog.GetCanvasPalette(", wpfThemeMgr, StringComparison.Ordinal);
        Assert.Contains("ThemeTokenCatalog.GetCanvasPalette(", avaThemeMgr, StringComparison.Ordinal);

        string wpfGetTiaBody = ExtractCSharpMethodBody(
            wpfGraphCanvas,
            @"(?:private|public|internal|protected)\s+static\s+TiaPalette\s+GetTiaPalette\s*\(\s*\)");
        Assert.Contains("ThemeTokenCatalog.GetLadderPalette(", wpfGetTiaBody, StringComparison.Ordinal);

        string avaGetPalBody = ExtractCSharpMethodBody(
            avaPlcView,
            @"(?:private|public|internal|protected)\s+static\s+(?:MobileTiaPalette|LadderThemePalette)\s+GetPalette\s*\(\s*\)");
        Assert.Contains("ThemeTokenCatalog.GetLadderPalette(", avaGetPalBody, StringComparison.Ordinal);

        // 3. Quét 0 hit hex foreground lỗi WCAG cũ (#2DD4BF, #FDE047, #FCA5A5) sau khi lọc comment trên tệp R2 WPF & 3 AXAML R3
        (string RelativePath, bool IsXml)[] restyledFiles =
        [
            ("WiringSim/UI/Controls/PlcLadderEditorControl.xaml", true),
            ("WiringSim/UI/Controls/PlcLadderEditorControl.Tables.cs", false),
            ("WiringSim/UI/Controls/PlcLadderEditorControl.DataBlocks.cs", false),
            ("WiringSim/UI/Controls/PlcLadderEditorControl.Advanced.cs", false),
            ("WiringSim/UI/Helpers/ContextMenuBuilder.cs", false),
            ("WiringSim/UI/Dialogs/SchematicWindow.xaml", true),
            ("WiringSim/UI/Dialogs/PlcLadderWindow.xaml", true),
            ("WiringSim/UI/Dialogs/PlcDataBlockDialog.xaml", true),
            ("WiringSim/UI/Dialogs/PlcCallOptionsDialog.xaml", true),
            ("WiringSim/UI/Dialogs/PlcCalculateDialog.xaml", true),
            ("WiringSim/UI/Dialogs/PlcDefineTagDialog.xaml", true),
            ("WiringSim.Avalonia/Views/MainView.axaml", true),
            ("WiringSim.Avalonia/Views/PlcLadderView.axaml", true),
            ("WiringSim.Avalonia/Views/SchematicView.axaml", true)
        ];

        var legacyHits = new List<string>();
        foreach (var (rel, isXml) in restyledFiles)
        {
            string fullPath = Path.Combine(repoRoot, rel.Replace('/', Path.DirectorySeparatorChar));
            string clean = StripComments(File.ReadAllText(fullPath, Encoding.UTF8), isXml);
            foreach (Match m in LegacyWcagHexRegex.Matches(clean))
            {
                legacyHits.Add($"{rel}: {m.Value}");
            }
        }
        Assert.True(legacyHits.Count == 0, $"Legacy WCAG-failing hex found: {string.Join(", ", legacyHits)}");

        // 4. PlcLadderEditorControl.GraphCanvas.cs gọi LocalizationManager.Get với cả Str.Plc.AvThemeLight & Str.Plc.AvThemeDark (chịu được ? :)
        Assert.Matches(
            new Regex(@"LocalizationManager\.Get\s*\([^;]*?""Str\.Plc\.AvThemeLight""", RegexOptions.Singleline),
            wpfGraphCanvas);
        Assert.Matches(
            new Regex(@"LocalizationManager\.Get\s*\([^;]*?""Str\.Plc\.AvThemeDark""", RegexOptions.Singleline),
            wpfGraphCanvas);
    }

    [Fact]
    public void S72_AvaloniaStartupAndViews_ThemeLoadedFromSettings_AndRefreshedOnSwitch()
    {
        string repoRoot = FindRepoRoot();

        // 1. App.axaml.cs: không còn ApplyTheme(useDark: true) và đọc AppSettingsService.GetThemePreference
        string appAxamlCs = StripComments(
            File.ReadAllText(Path.Combine(repoRoot, "WiringSim.Avalonia", "App.axaml.cs"), Encoding.UTF8),
            isXml: false);
        Assert.DoesNotContain("ApplyTheme(useDark: true)", appAxamlCs, StringComparison.Ordinal);
        Assert.Contains("AppSettingsService.GetThemePreference", appAxamlCs, StringComparison.Ordinal);

        // 2. MainView.axaml.cs & PlcLadderView.axaml.cs: OnToggleThemeClick gọi AppSettingsService.SaveThemePreference
        string mainViewCs = StripComments(
            File.ReadAllText(Path.Combine(repoRoot, "WiringSim.Avalonia", "Views", "MainView.axaml.cs"), Encoding.UTF8),
            isXml: false);
        string mainToggleBody = ExtractCSharpMethodBody(
            mainViewCs,
            @"(?:private|public|internal|protected)\s+void\s+OnToggleThemeClick\s*\([^)]*\)");
        Assert.Contains("AppSettingsService.SaveThemePreference(", mainToggleBody, StringComparison.Ordinal);

        string plcViewCs = StripComments(
            File.ReadAllText(Path.Combine(repoRoot, "WiringSim.Avalonia", "Views", "PlcLadderView.axaml.cs"), Encoding.UTF8),
            isXml: false);
        string plcToggleBody = ExtractCSharpMethodBody(
            plcViewCs,
            @"(?:private|public|internal|protected)\s+void\s+OnToggleThemeClick\s*\([^)]*\)");
        Assert.Contains("AppSettingsService.SaveThemePreference(", plcToggleBody, StringComparison.Ordinal);

        // 3. SchematicView.axaml.cs: RefreshTheme() gọi BuildIecPalette(), OnDetachedFromVisualTree giữ ThemeManager.ThemeChanged -= RefreshTheme;
        string schematicViewCs = StripComments(
            File.ReadAllText(Path.Combine(repoRoot, "WiringSim.Avalonia", "Views", "SchematicView.axaml.cs"), Encoding.UTF8),
            isXml: false);
        string refreshBody = ExtractCSharpMethodBody(
            schematicViewCs,
            @"(?:private|public|internal|protected)\s+void\s+RefreshTheme\s*\(\s*\)");
        Assert.Contains("BuildIecPalette(", refreshBody, StringComparison.Ordinal);

        string detachBody = ExtractCSharpMethodBody(
            schematicViewCs,
            @"protected\s+override\s+void\s+OnDetachedFromVisualTree\s*\([^)]*\)");
        Assert.Matches(new Regex(@"ThemeManager\.ThemeChanged\s*-=\s*RefreshTheme\s*;"), detachBody);

        // 4. MainActivity.cs: OnConfigurationChanged, AppearanceLightStatusBars, ThemeManager.ThemeChanged -= ở OnDestroy, KHÔNG gọi SetStatusBarColor/SetNavigationBarColor
        string mainActivityCs = StripComments(
            File.ReadAllText(Path.Combine(repoRoot, "WiringSim.Android", "MainActivity.cs"), Encoding.UTF8),
            isXml: false);
        Assert.Contains("OnConfigurationChanged", mainActivityCs, StringComparison.Ordinal);
        Assert.Contains("AppearanceLightStatusBars", mainActivityCs, StringComparison.Ordinal);
        Assert.DoesNotContain("SetStatusBarColor", mainActivityCs, StringComparison.Ordinal);
        Assert.DoesNotContain("SetNavigationBarColor", mainActivityCs, StringComparison.Ordinal);

        string onDestroyBody = ExtractCSharpMethodBody(
            mainActivityCs,
            @"protected\s+override\s+void\s+OnDestroy\s*\(\s*\)");
        Assert.Contains("ThemeManager.ThemeChanged -=", onDestroyBody, StringComparison.Ordinal);

        // 5. 4 tệp styles.xml Android: Light chứa #EFECE6, Night chứa #171513
        string[] lightStyles =
        [
            Path.Combine(repoRoot, "WiringSim.Android", "Resources", "values", "styles.xml"),
            Path.Combine(repoRoot, "WiringSim.Android", "Resources", "values-v28", "styles.xml")
        ];
        foreach (string path in lightStyles)
        {
            Assert.True(File.Exists(path), $"Missing Android light styles.xml: {path}");
            Assert.Contains("#EFECE6", File.ReadAllText(path, Encoding.UTF8), StringComparison.OrdinalIgnoreCase);
        }

        string[] darkStyles =
        [
            Path.Combine(repoRoot, "WiringSim.Android", "Resources", "values-night", "styles.xml"),
            Path.Combine(repoRoot, "WiringSim.Android", "Resources", "values-night-v28", "styles.xml")
        ];
        foreach (string path in darkStyles)
        {
            Assert.True(File.Exists(path), $"Missing Android dark styles.xml: {path}");
            Assert.Contains("#171513", File.ReadAllText(path, Encoding.UTF8), StringComparison.OrdinalIgnoreCase);
        }
    }
}
