using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using WiringSim.Core.Services;
using Xunit;

namespace WiringSim.Tests;

/// <summary>
/// Bộ kiểm thử hồi quy i18n cho FEAT-005 (English-First, Persistence hợp nhất, CultureInfo.InvariantCulture).
/// Batch I2: S61, S62, S65 (154/154); Batch I2b: +S66 (155/155); Batch I3: +S60, S64 (157/157); Batch I4: +S63 (158/158).
/// </summary>
public sealed class LocalizationTests
{
    private static string FindRepoRoot()
    {
        string? dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            if (File.Exists(Path.Combine(dir, "WiringSim.sln")))
                return dir;
            dir = Directory.GetParent(dir)?.FullName;
        }

        throw new DirectoryNotFoundException("Could not locate WiringSim.sln from test base directory.");
    }

    private static (Dictionary<string, string> Map, List<string> Duplicates, List<string> EmptyValues, bool HasBom)
        ReadLocalizationJsonStrict(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        bool hasBom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        ReadOnlySpan<byte> span = hasBom ? bytes.AsSpan(3) : bytes.AsSpan();

        var options = new JsonReaderOptions
        {
            CommentHandling = JsonCommentHandling.Disallow,
            AllowTrailingCommas = false
        };

        var reader = new Utf8JsonReader(span, options);
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        var duplicates = new List<string>();
        var emptyValues = new List<string>();

        int depth = 0;
        string? currentKey = null;
        while (reader.Read())
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.StartObject:
                    depth++;
                    break;
                case JsonTokenType.EndObject:
                    depth--;
                    break;
                case JsonTokenType.PropertyName when depth == 1:
                    currentKey = reader.GetString();
                    break;
                case JsonTokenType.String when depth == 1 && currentKey is not null:
                    string val = reader.GetString() ?? string.Empty;
                    if (!map.TryAdd(currentKey, val))
                        duplicates.Add(currentKey);
                    if (string.IsNullOrWhiteSpace(val))
                        emptyValues.Add(currentKey);
                    currentKey = null;
                    break;
            }
        }

        return (map, duplicates, emptyValues, hasBom);
    }

    [Fact]
    public void S60_I18n_KeyParity_EnVi_Placeholders_AndUtf8NoBom()
    {
        string root = FindRepoRoot();
        string enPath = Path.Combine(root, "WiringSim.Core", "Resources", "Strings.en.json");
        string viPath = Path.Combine(root, "WiringSim.Core", "Resources", "Strings.vi.json");

        var en = ReadLocalizationJsonStrict(enPath);
        var vi = ReadLocalizationJsonStrict(viPath);

        Assert.False(en.HasBom);
        Assert.False(vi.HasBom);
        Assert.Empty(en.Duplicates);
        Assert.Empty(vi.Duplicates);
        Assert.Empty(en.EmptyValues);
        Assert.Empty(vi.EmptyValues);

        var enOnly = en.Map.Keys.Except(vi.Map.Keys, StringComparer.Ordinal).OrderBy(k => k, StringComparer.Ordinal).ToList();
        var viOnly = vi.Map.Keys.Except(en.Map.Keys, StringComparer.Ordinal).OrderBy(k => k, StringComparer.Ordinal).ToList();
        Assert.Empty(enOnly);
        Assert.Empty(viOnly);

        var placeholderRx = new Regex(@"\{(\d+)(?:[:][^}]*)?\}", RegexOptions.Compiled);
        var placeholderMismatches = new List<string>();
        foreach (string key in en.Map.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            string[] enPh = placeholderRx.Matches(en.Map[key]).Select(m => m.Value).OrderBy(v => v, StringComparer.Ordinal).ToArray();
            string[] viPh = placeholderRx.Matches(vi.Map[key]).Select(m => m.Value).OrderBy(v => v, StringComparer.Ordinal).ToArray();
            if (!enPh.SequenceEqual(viPh, StringComparer.Ordinal))
            {
                placeholderMismatches.Add($"{key}: en=[{string.Join(",", enPh)}] vs vi=[{string.Join(",", viPh)}]");
            }
        }
        Assert.Empty(placeholderMismatches);

        // Bảo toàn đủ 44 khóa mồ côi ([VERIFY-27], Phụ lục B)
        string[] orphan44 =
        [
            "Str.Wire.Red", "Str.Wire.Yellow", "Str.Wire.Blue", "Str.Wire.Black", "Str.Wire.Green",
            "Str.Vis.ObjectDetected", "Str.Vis.NoObject", "Str.Vis.EStopLocked", "Str.Vis.FuseBlown",
            "Str.Update.DownloadBtn", "Str.Update.DirectDownloadBtn", "Str.Update.DownloadSuccess", "Str.Vfd.SavedMsg",
            "Str.Plc.AddNetwork", "Str.Plc.DelNode", "Str.Plc.OnlineMonitor", "Str.Plc.GrpBit", "Str.Plc.GrpTimer",
            "Str.Plc.GrpCounter", "Str.Plc.GrpCompare", "Str.Plc.GrpMath", "Str.Plc.PropBarHint", "Str.Plc.TagName",
            "Str.Plc.TagAddr", "Str.Plc.TagType", "Str.Plc.EmptyBoxBtn", "Str.Plc.InsertInputBtn", "Str.Plc.CompactBtn",
            "Str.Plc.ClickAssignDbTip", "Str.Plc.FavoritesLabel", "Str.Plc.SysClkBtn", "Str.Plc.UndefinedTagTip",
            "Str.Plc.CtxInlineEdit", "Str.Plc.CtxDefineTag", "Str.Plc.CtxChangeCallType", "Str.Plc.CtxInsertInputPin",
            "Str.Plc.CtxRemoveInputPin", "Str.Plc.CtxCut", "Str.Plc.CtxCopy", "Str.Plc.CtxPaste", "Str.Plc.CtxRenameNet",
            "Str.Plc.CtxRenameNetPrompt", "Str.Plc.CtxInsertOutPin", "Str.Plc.CtxRemoveOutPin"
        ];
        Assert.Equal(44, orphan44.Length);
        foreach (string key in orphan44)
        {
            Assert.True(en.Map.ContainsKey(key), $"Missing orphan key in Strings.en.json: {key}");
            Assert.True(vi.Map.ContainsKey(key), $"Missing orphan key in Strings.vi.json: {key}");
        }
    }

    [Fact]
    public void S64_I18n_Dev09Closure_ZeroInlineIsViStrings_Remain()
    {
        string root = FindRepoRoot();
        string[] avaloniaFiles =
        [
            Path.Combine(root, "WiringSim.Avalonia", "Views", "MainView.axaml.cs"),
            Path.Combine(root, "WiringSim.Avalonia", "Views", "PlcLadderView.axaml.cs"),
            Path.Combine(root, "WiringSim.Avalonia", "Views", "SchematicView.axaml.cs"),
            Path.Combine(root, "WiringSim.Avalonia", "Controls", "AvaloniaWiringCanvas.cs")
        ];

        // Khớp mọi ternary inline `isVi ?` hoặc `CurrentLanguage == "vi" ?` trừ logic đảo mã `"en" : "vi"`
        var dev09Rx = new Regex(
            @"(?:(?<![\w.])isVi\s*\?|(?:LocalizationManager\.)?CurrentLanguage\s*==\s*""vi""\s*\?(?!\s*""en""\s*:\s*""vi""))",
            RegexOptions.Compiled);

        var remaining = new List<string>();
        foreach (string file in avaloniaFiles)
        {
            string rel = Path.GetRelativePath(root, file).Replace('\\', '/');
            string content = File.ReadAllText(file, Encoding.UTF8);
            foreach (Match m in dev09Rx.Matches(content))
            {
                int lineNo = content[..m.Index].Count(c => c == '\n') + 1;
                remaining.Add($"{rel}:{lineNo}");
            }
        }
        Assert.Empty(remaining);

        // Kiểm tra đóng INFO-B2-2 & 2 Watermark trên PlcLadderView
        string plcAxaml = File.ReadAllText(Path.Combine(root, "WiringSim.Avalonia", "Views", "PlcLadderView.axaml"), Encoding.UTF8);
        Assert.Contains("x:Name=\"TxtNewTagName\" Width=\"135\" Watermark=\"Tag name (e.g. TIME 1)\"", plcAxaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"TxtNewTagComment\" Width=\"150\" Watermark=\"Comment...\"", plcAxaml, StringComparison.Ordinal);

        string plcCs = File.ReadAllText(Path.Combine(root, "WiringSim.Avalonia", "Views", "PlcLadderView.axaml.cs"), Encoding.UTF8);
        int refreshIdx = plcCs.IndexOf("private void RefreshLocalizedTexts()", StringComparison.Ordinal);
        Assert.True(refreshIdx >= 0);
        string refreshBlock = plcCs[refreshIdx..];
        Assert.Contains("TxtNewTagName.Watermark = LocalizationManager.Get(\"Str.Plc.AvTagNameWatermark\")", refreshBlock, StringComparison.Ordinal);
        Assert.Contains("TxtNewTagComment.Watermark = LocalizationManager.Get(\"Str.Plc.AvTagCommentWatermark\")", refreshBlock, StringComparison.Ordinal);
        Assert.Contains("_tagsTabDirty = true;", refreshBlock, StringComparison.Ordinal);
        Assert.Contains("RebuildTagsUi();", refreshBlock, StringComparison.Ordinal);

        // Kiểm tra SchematicView hủy đăng ký LanguageChanged / ThemeChanged / SafeAreaService khi detach
        string schCs = File.ReadAllText(Path.Combine(root, "WiringSim.Avalonia", "Views", "SchematicView.axaml.cs"), Encoding.UTF8);
        int detachIdx = schCs.IndexOf("OnDetachedFromVisualTree", StringComparison.Ordinal);
        Assert.True(detachIdx >= 0);
        string detachBlock = schCs.Substring(detachIdx, Math.Min(450, schCs.Length - detachIdx));
        Assert.Contains("LocalizationManager.LanguageChanged -= RefreshLocalizedTexts;", detachBlock, StringComparison.Ordinal);
        Assert.Contains("ThemeManager.ThemeChanged -= RefreshTheme;", detachBlock, StringComparison.Ordinal);
        Assert.Contains("SafeAreaService.InsetsChanged -= ApplySafeAreaInsets;", detachBlock, StringComparison.Ordinal);
    }

    [Fact]
    public void S61_I18n_OneTimeMigration_DefaultEn_ThenRespectsUserChoice()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"WiringSim_S61_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        string settingsPath = Path.Combine(tempDir, "wiringsim.settings.json");

        try
        {
            // 1. Cài mới (chưa có tệp settings): mặc định "en", SchemaVersion = 2, KHÔNG hiện banner
            var fresh = AppSettingsService.LoadAndMigrate(settingsPath);
            Assert.False(fresh.FileExisted);
            Assert.False(fresh.MigratedToEnglishDefault);
            Assert.Equal("en", fresh.Settings.Language);
            Assert.Equal(AppSettingsData.CurrentLanguageSchemaVersion, fresh.Settings.LanguageSchemaVersion);

            // 2. Nâng cấp từ tệp settings cũ (< 2, không có LanguageSchemaVersion) có Language = "vi"
            const string legacyJson = """
            {
              "Theme": 1,
              "Language": "vi",
              "UpdateFeedUrl": "https://example.invalid/custom/releases",
              "SkippedUpdateVersion": "v1.4.0",
              "CustomAvaloniaFlag": true
            }
            """;
            File.WriteAllText(settingsPath, legacyJson, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            var upgraded = AppSettingsService.LoadAndMigrate(settingsPath);
            Assert.True(upgraded.FileExisted);
            Assert.True(upgraded.MigratedToEnglishDefault);
            Assert.Equal("en", upgraded.Settings.Language);
            Assert.Equal(2, upgraded.Settings.LanguageSchemaVersion);
            Assert.NotNull(upgraded.Settings.ExtensionData);
            Assert.Equal(1, upgraded.Settings.ExtensionData!["Theme"].GetInt32());
            Assert.Equal("https://example.invalid/custom/releases", upgraded.Settings.ExtensionData["UpdateFeedUrl"].GetString());
            Assert.Equal("v1.4.0", upgraded.Settings.ExtensionData["SkippedUpdateVersion"].GetString());
            Assert.True(upgraded.Settings.ExtensionData["CustomAvaloniaFlag"].GetBoolean());

            // Tệp đã lưu phải là UTF-8 không BOM
            byte[] persistedBytes = File.ReadAllBytes(settingsPath);
            bool hasBom = persistedBytes.Length >= 3 &&
                          persistedBytes[0] == 0xEF &&
                          persistedBytes[1] == 0xBB &&
                          persistedBytes[2] == 0xBF;
            Assert.False(hasBom);

            // 3. Mở lại lần 2 sau di trú: giữ "en", KHÔNG hiện lại banner
            var secondLaunch = AppSettingsService.LoadAndMigrate(settingsPath);
            Assert.True(secondLaunch.FileExisted);
            Assert.False(secondLaunch.MigratedToEnglishDefault);
            Assert.Equal("en", secondLaunch.Settings.Language);
            Assert.Equal(2, secondLaunch.Settings.LanguageSchemaVersion);

            // 4. Người dùng chủ động chọn lại "vi" -> mở lại lần 3 phải tôn trọng "vi" và bảo toàn ExtensionData
            AppSettingsService.SaveLanguagePreference("vi", settingsPath);
            var thirdLaunch = AppSettingsService.LoadAndMigrate(settingsPath);
            Assert.True(thirdLaunch.FileExisted);
            Assert.False(thirdLaunch.MigratedToEnglishDefault);
            Assert.Equal("vi", thirdLaunch.Settings.Language);
            Assert.Equal(2, thirdLaunch.Settings.LanguageSchemaVersion);
            Assert.NotNull(thirdLaunch.Settings.ExtensionData);
            Assert.Equal(1, thirdLaunch.Settings.ExtensionData!["Theme"].GetInt32());
            Assert.Equal("https://example.invalid/custom/releases", thirdLaunch.Settings.ExtensionData["UpdateFeedUrl"].GetString());
            Assert.True(thirdLaunch.Settings.ExtensionData["CustomAvaloniaFlag"].GetBoolean());

            // 5. Tệp JSON hỏng cú pháp -> rơi về mặc định an toàn ("en", SchemaVersion = 2, không banner, không ném ngoại lệ)
            string corruptPath = Path.Combine(tempDir, "corrupt.settings.json");
            File.WriteAllText(corruptPath, "{ invalid json :::", new UTF8Encoding(false));
            var corruptResult = AppSettingsService.LoadAndMigrate(corruptPath);
            Assert.False(corruptResult.FileExisted);
            Assert.False(corruptResult.MigratedToEnglishDefault);
            Assert.Equal("en", corruptResult.Settings.Language);
            Assert.Equal(2, corruptResult.Settings.LanguageSchemaVersion);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void S62_I18n_NumericCultureInvariant_UnderLanguageSwitch()
    {
        CultureInfo originalCulture = Thread.CurrentThread.CurrentCulture;
        CultureInfo originalUiCulture = Thread.CurrentThread.CurrentUICulture;
        string originalLang = LocalizationManager.CurrentLanguage;

        try
        {
            var commaCulture = CultureInfo.GetCultureInfo("vi-VN");
            Thread.CurrentThread.CurrentCulture = commaCulture;

            LocalizationManager.SetLanguage("vi");
            Assert.Equal("vi-VN", Thread.CurrentThread.CurrentCulture.Name);
            string formattedVi = LocalizationManager.Format("Str.Status.StatsFormat", 0.25, 12.5);
            Assert.Contains("0.25", formattedVi, StringComparison.Ordinal);
            Assert.Contains("12.5", formattedVi, StringComparison.Ordinal);
            Assert.DoesNotContain("0,25", formattedVi, StringComparison.Ordinal);
            Assert.DoesNotContain("12,5", formattedVi, StringComparison.Ordinal);

            LocalizationManager.SetLanguage("en");
            Assert.Equal("vi-VN", Thread.CurrentThread.CurrentCulture.Name);
            string formattedEn = LocalizationManager.Format("Str.Status.StatsFormat", 0.25, 12.5);
            Assert.Contains("0.25", formattedEn, StringComparison.Ordinal);
            Assert.Contains("12.5", formattedEn, StringComparison.Ordinal);
            Assert.DoesNotContain("0,25", formattedEn, StringComparison.Ordinal);
            Assert.DoesNotContain("12,5", formattedEn, StringComparison.Ordinal);

            // Quét tĩnh toàn mã nguồn production *.cs: cấm gán CurrentCulture / DefaultThreadCurrentCulture / DefaultThreadCurrentUICulture
            string root = FindRepoRoot();
            var forbiddenAssignRx = new Regex(
                @"\b(?:CultureInfo\.)?(?:CurrentCulture|DefaultThreadCurrentCulture|DefaultThreadCurrentUICulture)\s*=[^=]",
                RegexOptions.Compiled);

            var violations = new List<string>();
            foreach (string csFile in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(root, csFile).Replace('\\', '/');
                if (rel.Contains("/bin/", StringComparison.OrdinalIgnoreCase) ||
                    rel.Contains("/obj/", StringComparison.OrdinalIgnoreCase) ||
                    rel.StartsWith("WiringSim.Tests/", StringComparison.OrdinalIgnoreCase) ||
                    rel.StartsWith("WiringSim.SnapshotRunner/", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string[] lines = File.ReadAllLines(csFile, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string trimmed = lines[i].TrimStart();
                    if (trimmed.StartsWith("//", StringComparison.Ordinal))
                        continue;

                    if (forbiddenAssignRx.IsMatch(lines[i]))
                        violations.Add($"{rel}:{i + 1}: {trimmed}");
                }
            }

            Assert.Empty(violations);
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = originalCulture;
            Thread.CurrentThread.CurrentUICulture = originalUiCulture;
            LocalizationManager.SetLanguage(originalLang);
        }
    }

    [Fact]
    public void S65_I18n_DefaultEnglish_Fallback_MissingKey_En_Then_KeyId()
    {
        string originalLang = LocalizationManager.CurrentLanguage;
        try
        {
            // Kiểm chứng mã nguồn mặc định & fallback cấp 2 của LocalizationManager.cs
            string root = FindRepoRoot();
            string locPath = Path.Combine(root, "WiringSim.Core", "Services", "LocalizationManager.cs");
            string src = File.ReadAllText(locPath, Encoding.UTF8);
            Assert.Contains("_activeDict = _dictionaries[\"en\"];", src, StringComparison.Ordinal);
            Assert.Contains("public static string CurrentLanguage { get; private set; } = \"en\";", src, StringComparison.Ordinal);
            Assert.Contains("if (_dictionaries[\"en\"].TryGetValue(key, out string? fallback))", src, StringComparison.Ordinal);
            Assert.Contains("string.Format(CultureInfo.InvariantCulture, pattern, args)", src, StringComparison.Ordinal);

            // Mọi mã ngôn ngữ lạ / rỗng / null đều chuẩn hóa về "en"
            LocalizationManager.SetLanguage("vi");
            Assert.Equal("vi", LocalizationManager.CurrentLanguage);

            LocalizationManager.SetLanguage("fr");
            Assert.Equal("en", LocalizationManager.CurrentLanguage);

            LocalizationManager.SetLanguage("");
            Assert.Equal("en", LocalizationManager.CurrentLanguage);

            LocalizationManager.SetLanguage(null!);
            Assert.Equal("en", LocalizationManager.CurrentLanguage);

            // GetDictionary với mã lạ rơi về "en"
            var fallbackDict = LocalizationManager.GetDictionary("unknown-locale");
            Assert.Equal("Open Branch »", fallbackDict["Str.Plc.OpenBranch"]);

            // Khóa banner mới tồn tại hợp lệ ở cả en và vi
            LocalizationManager.SetLanguage("en");
            string enBanner = LocalizationManager.Get("Str.I18n.MigratedBanner");
            string enBtn = LocalizationManager.Get("Str.I18n.SwitchToVietnameseBtn");
            Assert.False(string.IsNullOrWhiteSpace(enBanner));
            Assert.False(enBanner.StartsWith('['));
            Assert.Equal("Tiếng Việt", enBtn);

            LocalizationManager.SetLanguage("vi");
            string viBanner = LocalizationManager.Get("Str.I18n.MigratedBanner");
            Assert.False(string.IsNullOrWhiteSpace(viBanner));
            Assert.False(viBanner.StartsWith('['));

            // Fallback cấp 3 khi thiếu khóa ở cả 2 từ điển -> "[KeyId]"
            const string missingKey = "Str.NonExistent.Key.S65";
            LocalizationManager.SetLanguage("en");
            Assert.Equal($"[{missingKey}]", LocalizationManager.Get(missingKey));

            LocalizationManager.SetLanguage("vi");
            Assert.Equal($"[{missingKey}]", LocalizationManager.Get(missingKey));
        }
        finally
        {
            LocalizationManager.SetLanguage(originalLang);
        }
    }

    [Fact]
    public void S66_I18n_NumericParse_DualAccept_DotComma_OnUiInputs()
    {
        CultureInfo originalCulture = Thread.CurrentThread.CurrentCulture;
        try
        {
            // 1. Kiểm chức năng dưới OS culture dấu phẩy (vi-VN)
            Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("vi-VN");

            Assert.True(NumericParse.TryParseDouble("12.5", out double d1));
            Assert.Equal(12.5, d1, precision: 6);

            Assert.True(NumericParse.TryParseDouble("12,5", out double d2));
            Assert.Equal(12.5, d2, precision: 6);

            Assert.True(NumericParse.TryParseDouble("0.5", out double d3));
            Assert.Equal(0.5, d3, precision: 6);

            Assert.True(NumericParse.TryParseDouble("0,5", out double d4));
            Assert.Equal(0.5, d4, precision: 6);

            Assert.True(NumericParse.TryParseDouble(" 100 ", out double d5));
            Assert.Equal(100.0, d5, precision: 6);

            // Từ chối trộn '.' và ',', nhiều dấu ',', rỗng, không phải số, null
            Assert.False(NumericParse.TryParseDouble("12.5,6", out _));
            Assert.False(NumericParse.TryParseDouble("1,2,3", out _));
            Assert.False(NumericParse.TryParseDouble("", out _));
            Assert.False(NumericParse.TryParseDouble("   ", out _));
            Assert.False(NumericParse.TryParseDouble("abc", out _));
            Assert.False(NumericParse.TryParseDouble(null, out _));

            // TryParseInt
            Assert.True(NumericParse.TryParseInt("0", out int i1));
            Assert.Equal(0, i1);

            Assert.True(NumericParse.TryParseInt("500", out int i2));
            Assert.Equal(500, i2);

            Assert.False(NumericParse.TryParseInt("12.5", out _));
            Assert.False(NumericParse.TryParseInt("12,5", out _));
            Assert.False(NumericParse.TryParseInt("abc", out _));
            Assert.False(NumericParse.TryParseInt("", out _));
            Assert.False(NumericParse.TryParseInt(null, out _));

            // 2. Kiểm tĩnh 5 điểm nhập liệu UI trong PlcLadderEditorControl.Tables.cs
            string root = FindRepoRoot();
            string tablesPath = Path.Combine(root, "WiringSim", "UI", "Controls", "PlcLadderEditorControl.Tables.cs");
            string[] lines = File.ReadAllLines(tablesPath, Encoding.UTF8);

            int numericParseIntCount = 0;
            int numericParseDoubleCount = 0;
            var bareTryParseHits = new List<string>();
            var rawTryParseRx = new Regex(@"\b(?:int|double)\.TryParse\(", RegexOptions.Compiled);

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line.TrimStart().StartsWith("//", StringComparison.Ordinal))
                    continue;

                if (line.Contains("NumericParse.TryParseInt(", StringComparison.Ordinal))
                    numericParseIntCount++;
                if (line.Contains("NumericParse.TryParseDouble(", StringComparison.Ordinal))
                    numericParseDoubleCount++;

                if (rawTryParseRx.IsMatch(line) && !line.Contains("CultureInfo.InvariantCulture", StringComparison.Ordinal))
                    bareTryParseHits.Add($"L{i + 1}: {line.Trim()}");
            }

            Assert.Equal(3, numericParseIntCount);
            Assert.Equal(2, numericParseDoubleCount);
            Assert.Empty(bareTryParseHits);
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = originalCulture;
        }
    }

    [Fact]
    public void S63_I18n_InvariantKeysLocked_ByKeyValue_NotLineNumbers()
    {
        string root = FindRepoRoot();
        string enPath = Path.Combine(root, "WiringSim.Core", "Resources", "Strings.en.json");
        string viPath = Path.Combine(root, "WiringSim.Core", "Resources", "Strings.vi.json");
        string invariantsPath = Path.Combine(root, "specs", "00_PROJECT_INVARIANTS.md");

        // 1. Parse JSON theo tên khóa (độc lập vị trí dòng và tổng số dòng > 1007)
        Assert.True(File.ReadAllLines(enPath, Encoding.UTF8).Length > 1007);
        Assert.True(File.ReadAllLines(viPath, Encoding.UTF8).Length > 1007);

        using JsonDocument enDoc = JsonDocument.Parse(File.ReadAllBytes(enPath));
        using JsonDocument viDoc = JsonDocument.Parse(File.ReadAllBytes(viPath));

        (string Key, string ExpectedVi, string ExpectedEn)[] invariantKeys =
        [
            ("Str.Plc.OpenBranch", "Mở nhánh »", "Open Branch »"),
            ("Str.Plc.CloseBranch", "Đóng nhánh", "Close Branch"),
            ("Str.Plc.ErrOpenBranchNoOutput",
                "Network {0}: Nhánh hở — thiếu cuộn hút đầu ra hoặc khối hàm thực thi ở cuối nhánh!",
                "Network {0}: Open branch — missing output coil or execution block at branch end!"),
            ("Str.Plc.ErrEmptyParallel",
                "Network {0}: Nhánh rẽ song song đang bị để trống!",
                "Network {0}: Parallel branch contains an empty rung!")
        ];

        foreach (var (key, expectedVi, expectedEn) in invariantKeys)
        {
            Assert.True(viDoc.RootElement.TryGetProperty(key, out JsonElement viEl), $"Missing {key} in Strings.vi.json");
            Assert.True(enDoc.RootElement.TryGetProperty(key, out JsonElement enEl), $"Missing {key} in Strings.en.json");
            Assert.Equal(expectedVi, viEl.GetString());
            Assert.Equal(expectedEn, enEl.GetString());
        }

        // 2. Xác minh 00_PROJECT_INVARIANTS.md >= v1.6 và điều khoản hiệu lực không còn khóa cứng theo số dòng
        string invariantsText = File.ReadAllText(invariantsPath, Encoding.UTF8);
        Match verMatch = Regex.Match(invariantsText, @"Phiên bản \(Version\):\*\*\s*`v(\d+)\.(\d+)`");
        Assert.True(verMatch.Success, "Could not parse version header in specs/00_PROJECT_INVARIANTS.md.");
        int major = int.Parse(verMatch.Groups[1].Value, CultureInfo.InvariantCulture);
        int minor = int.Parse(verMatch.Groups[2].Value, CultureInfo.InvariantCulture);
        Assert.True(major > 1 || (major == 1 && minor >= 6), $"Expected 00_PROJECT_INVARIANTS.md >= v1.6, found v{major}.{minor}.");

        int changelogIdx = invariantsText.IndexOf("### Changelog", StringComparison.Ordinal);
        Assert.True(changelogIdx > 0, "Expected Changelog heading in specs/00_PROJECT_INVARIANTS.md.");
        string activeNormativeText = invariantsText[..changelogIdx];

        Assert.Contains("KEY/VALUE", activeNormativeText, StringComparison.Ordinal);
        foreach (string forbiddenLineLock in new[] { ":475", ":476", ":506", ":507", "1007" })
        {
            Assert.DoesNotContain(forbiddenLineLock, activeNormativeText, StringComparison.Ordinal);
        }
    }
}
