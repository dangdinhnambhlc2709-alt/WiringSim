using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using WiringSim.Models;
using WiringSim.Models.Enums;
using WiringSim.Models.Presets;
using Xunit;

namespace WiringSim.Tests;

/// <summary>
/// Bộ kiểm thử tự động cho POST-FEAT-006 (Layout &amp; Mobile UX):
/// - S73 (L1): Kiểm 0 chồng đè thân thiết bị và 0 chồng đè nhãn tên trên cả 7/7 mạch mẫu.
/// - S74 (L2): Kiểm cấu trúc thanh đáy BottomHudGrid chống chồng đè, breakpoint responsive, helper SetStatusMessage khử lặp tên mạch &amp; tripwires.
/// - S75 (L3a): Kiểm Long-Press Core (timer tái dùng 480ms, slop 10dp, chốt hủy, Simulate hold guard) &amp; thao tác chung/dây dẫn.
/// - S76 (L3b): Kiểm parity 1:1 đủ 33 nhánh / 24 nhóm thiết bị với ContextMenuBuilder.cs, SanitizeDisplayLabel, Rename oldName, CustomDelay inline &amp; WCAG tokens.
/// </summary>
public class LayoutAndMobileUxTests
{
    [Fact]
    public void S73_PresetCircuitLayouts_HaveZeroBodyAndNameTagOverlapAcrossAllPresets()
    {
        var presets = PresetCircuitFactory.Presets;
        Assert.Equal(7, presets.Count);

        var violations = new List<string>();

        foreach (var preset in presets)
        {
            var (comps, wires) = preset.Builder();
            Assert.NotEmpty(comps);
            Assert.NotEmpty(wires);

            var bounds = comps.Select(c => c.GetVisualBounds()).ToArray();

            // 1. Kiểm 0 chồng đè thân thiết bị giữa mọi cặp (i, j)
            for (int i = 0; i < comps.Count; i++)
            {
                for (int j = i + 1; j < comps.Count; j++)
                {
                    if (RectsOverlap(bounds[i], bounds[j]))
                    {
                        violations.Add(
                            $"{preset.Key}: Body overlap between '{comps[i].DisplayName}' [{bounds[i].Left:0}..{bounds[i].Right:0}, {bounds[i].Top:0}..{bounds[i].Bottom:0}] " +
                            $"and '{comps[j].DisplayName}' [{bounds[j].Left:0}..{bounds[j].Right:0}, {bounds[j].Top:0}..{bounds[j].Bottom:0}]");
                    }
                }
            }

            // 2. Kiểm 0 chồng đè nhãn tên bên trái (topHasTerminals && !leftHasTerminals, khớp ComponentRenderer.DrawComponentNameTag)
            for (int i = 0; i < comps.Count; i++)
            {
                var comp = comps[i];
                bool topHasTerminals = false;
                bool leftHasTerminals = false;
                var terms = comp.Terminals;
                for (int t = 0; t < terms.Count; t++)
                {
                    var side = terms[t].EffectiveSide;
                    if (side == TerminalSide.Top) topHasTerminals = true;
                    else if (side == TerminalSide.Left) leftHasTerminals = true;
                }

                if (!topHasTerminals || leftHasTerminals)
                    continue;

                var b = bounds[i];
                double tagWidth = comp.DisplayName.Length * 7.5 + 16.0;
                const double tagHeight = 19.0;
                double tagLeft = b.X - tagWidth - 4.0;
                double tagTop = b.Y + (b.Height - tagHeight) / 2.0;
                var nameTagRect = new SimRect(tagLeft, tagTop, tagWidth, tagHeight);

                for (int j = 0; j < comps.Count; j++)
                {
                    if (i == j) continue;
                    if (RectsOverlap(nameTagRect, bounds[j]))
                    {
                        violations.Add(
                            $"{preset.Key}: Left NameTag of '{comp.DisplayName}' [{nameTagRect.Left:0.#}..{nameTagRect.Right:0.#}, {nameTagRect.Top:0.#}..{nameTagRect.Bottom:0.#}] " +
                            $"overlaps body of '{comps[j].DisplayName}' [{bounds[j].Left:0}..{bounds[j].Right:0}, {bounds[j].Top:0}..{bounds[j].Bottom:0}]");
                    }
                }
            }
        }

        Assert.True(violations.Count == 0, "Preset layout overlaps detected:\n" + string.Join("\n", violations));

        // 3. Khẳng định riêng Mạch mẫu #6 (PRESET_PLC_3MOTORS_SEQ): 16 linh kiện, 54 dây thực tế (33 động lực + 21 điều khiển), gap KM1->KM2 & KM2->KM3 >= 60 px
        var preset6 = presets.Single(p => p.Key == "PRESET_PLC_3MOTORS_SEQ");
        var (p6Comps, p6Wires) = preset6.Builder();
        Assert.Equal(16, p6Comps.Count);
        Assert.Equal(54, p6Wires.Count);

        var km1 = p6Comps.Single(c => c.DisplayName == "KM1").GetVisualBounds();
        var km2 = p6Comps.Single(c => c.DisplayName == "KM2").GetVisualBounds();
        var km3 = p6Comps.Single(c => c.DisplayName == "KM3").GetVisualBounds();

        Assert.True(km2.Left - km1.Right >= 60.0, $"Expected KM1->KM2 gap >= 60 px, actual = {km2.Left - km1.Right:0.#} px.");
        Assert.True(km3.Left - km2.Right >= 60.0, $"Expected KM2->KM3 gap >= 60 px, actual = {km3.Left - km2.Right:0.#} px.");
    }

    [Fact]
    public void S74_AvaloniaBottomStatusBar_NonOverlappingGrid_ResponsiveBreakpoints_AndNoDuplicateTitle()
    {
        string repoRoot = FindRepoRoot();
        string axamlPath = Path.Combine(repoRoot, "WiringSim.Avalonia", "Views", "MainView.axaml");
        string codePath = Path.Combine(repoRoot, "WiringSim.Avalonia", "Views", "MainView.axaml.cs");
        string schematicCodePath = Path.Combine(repoRoot, "WiringSim.Avalonia", "Views", "SchematicView.axaml.cs");

        string axaml = File.ReadAllText(axamlPath);
        string codeRaw = File.ReadAllText(codePath);
        string code = StripCSharpComments(codeRaw);
        string schematicCode = StripCSharpComments(File.ReadAllText(schematicCodePath));

        // 1. MainView.axaml: BottomHudGrid với RowDefinitions="Auto,Auto", ColumnDefinitions="Auto,*",
        //    BottomActionsPanel ở Column 0 (chứa BtnUndo/BtnRedo/BtnRotate/BtnDelete) và StatusPillBorder ở Column 1.
        Match bottomGridMatch = Regex.Match(axaml, @"<Grid\s+x:Name=""BottomHudGrid""[\s\S]*?>");
        Assert.True(bottomGridMatch.Success, "MainView.axaml must define <Grid x:Name=\"BottomHudGrid\" ...>.");
        Assert.Contains("RowDefinitions=\"Auto,Auto\"", bottomGridMatch.Value);
        Assert.Contains("ColumnDefinitions=\"Auto,*\"", bottomGridMatch.Value);

        Match actionsMatch = Regex.Match(axaml, @"<StackPanel\s+x:Name=""BottomActionsPanel""[\s\S]*?</StackPanel>\s*</Button>\s*</StackPanel>");
        Assert.True(actionsMatch.Success, "BottomHudGrid must contain <StackPanel x:Name=\"BottomActionsPanel\" ...>.");
        Assert.Contains("Grid.Column=\"0\"", actionsMatch.Value);
        Assert.Contains("x:Name=\"BtnUndo\"", actionsMatch.Value);
        Assert.Contains("x:Name=\"BtnRedo\"", actionsMatch.Value);
        Assert.Contains("x:Name=\"BtnRotate\"", actionsMatch.Value);
        Assert.Contains("x:Name=\"BtnDelete\"", actionsMatch.Value);

        Match pillMatch = Regex.Match(axaml, @"<Border\s+x:Name=""StatusPillBorder""[\s\S]*?>");
        Assert.True(pillMatch.Success, "MainView.axaml must contain <Border x:Name=\"StatusPillBorder\" ...>.");
        Assert.Contains("Grid.Column=\"1\"", pillMatch.Value);

        // 2. MainView.axaml.cs: ApplyResponsiveLayout tách riêng 3 ngưỡng (< 1050, < 640, < 420) và SetColumnSpan(..., 2).
        string applyResponsiveBody = ExtractMethodBody(code, "private void ApplyResponsiveLayout(");
        Assert.Matches(@"bool\s+isCompactStatus\s*=\s*width\s*<\s*1050(\.0)?\s*;", applyResponsiveBody);
        Assert.Matches(@"bool\s+isPortraitNarrow\s*=\s*width\s*<\s*640(\.0)?\s*;", applyResponsiveBody);
        Assert.Matches(@"width\s*<\s*420(\.0)?\b", applyResponsiveBody);
        Assert.DoesNotMatch(@"width\s*<\s*340(\.0)?\b", applyResponsiveBody);
        Assert.Matches(@"Grid\.SetColumnSpan\(\s*StatusPillBorder\s*,\s*2\s*\)", applyResponsiveBody);
        Assert.Matches(@"Grid\.SetColumnSpan\(\s*BottomActionsPanel\s*,\s*2\s*\)", applyResponsiveBody);

        // 3. Helper SetStatusMessage( duy nhất gán TxtStatusMessage.Text = và kiểm _statusRepeatsProjectTitle.
        Assert.Contains("_statusRepeatsProjectTitle", code);
        string setStatusBody = ExtractMethodBody(code, "private void SetStatusMessage(");
        Assert.Contains("_statusRepeatsProjectTitle", setStatusBody);
        Assert.Contains("TxtStatusMessage.Text =", setStatusBody);

        int directStatusAssignCount = Regex.Matches(code, @"\bTxtStatusMessage\.Text\s*=").Count;
        Assert.Equal(1, directStatusAssignCount);

        Assert.Matches(@"StatusMessageChanged\s*\+=\s*msg\s*=>\s*SetStatusMessage\(\s*msg\s*\)", code);
        string loadPresetBody = ExtractMethodBody(code, "private void LoadPreset(");
        Assert.Contains("SetStatusMessage(", loadPresetBody);
        string openProjectBody = ExtractMethodBody(code, "private async Task OpenProjectAsync(");
        Assert.Contains("SetStatusMessage(", openProjectBody);

        // 4. Tripwires bảo toàn (S40, S64, S69, S72).
        string safeAreaBody = ExtractMethodBody(code, "private void ApplySafeAreaInsets(");
        Assert.Contains("insets.Left", safeAreaBody);
        Assert.Contains("insets.Top", safeAreaBody);
        Assert.Contains("insets.Right", safeAreaBody);
        Assert.Contains("insets.Bottom", safeAreaBody);

        string toggleThemeBody = ExtractMethodBody(code, "private void OnToggleThemeClick(");
        Assert.Contains("AppSettingsService.SaveThemePreference(", toggleThemeBody);

        string applyChromeBody = ExtractMethodBody(code, "private void ApplyUiChromeTheme(");
        Assert.Contains("ThemeTokenCatalog", applyChromeBody);

        foreach (string bannedHex in new[] { "#2DD4BF", "#FDE047", "#FCA5A5" })
        {
            Assert.DoesNotContain(bannedHex, axaml, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(bannedHex, code, StringComparison.OrdinalIgnoreCase);
        }

        Assert.DoesNotMatch(@"\bisVi\s*\?", code);
        Assert.Contains("ThemeManager.ThemeChanged -= RefreshTheme;", schematicCode);
    }

    [Fact]
    public void S75_AvaloniaLongPressCore_TimerSlopCancelGuards_SimulateHoldGuard_AndCommonWireActions()
    {
        string repoRoot = FindRepoRoot();
        string canvasPath = Path.Combine(repoRoot, "WiringSim.Avalonia", "Controls", "AvaloniaWiringCanvas.cs");
        string builderPath = Path.Combine(repoRoot, "WiringSim.Avalonia", "Helpers", "AvaloniaPropertySheetBuilder.cs");
        string axamlPath = Path.Combine(repoRoot, "WiringSim.Avalonia", "Views", "MainView.axaml");
        string mainViewCsPath = Path.Combine(repoRoot, "WiringSim.Avalonia", "Views", "MainView.axaml.cs");
        string enJsonPath = Path.Combine(repoRoot, "WiringSim.Core", "Resources", "Strings.en.json");
        string viJsonPath = Path.Combine(repoRoot, "WiringSim.Core", "Resources", "Strings.vi.json");

        string canvasRaw = File.ReadAllText(canvasPath);
        string canvasCode = StripCSharpComments(canvasRaw);
        string builderRaw = File.ReadAllText(builderPath);
        string builderCode = StripCSharpComments(builderRaw);
        string axaml = File.ReadAllText(axamlPath);
        string mainViewCode = StripCSharpComments(File.ReadAllText(mainViewCsPath));

        // 1. AvaloniaWiringCanvas.cs: single reusable DispatcherTimer (450-500ms), 10dp squared slop (100.0), events & guards
        Assert.Contains("private readonly DispatcherTimer _longPressTimer;", canvasCode);
        Assert.Matches(@"TimeSpan\.FromMilliseconds\(\s*(4[5-9]\d|500)\s*\)", canvasCode);
        Assert.Contains("100.0", canvasCode);
        Assert.Contains("public event Action<ElectricalComponent>? ComponentLongPressed;", canvasCode);
        Assert.Contains("public event Action<WireModel, Point>? WireLongPressed;", canvasCode);
        Assert.Contains("_longPressTriggered", canvasCode);

        string onPointerPressed = ExtractMethodBody(canvasCode, "protected override void OnPointerPressed(");
        Assert.DoesNotContain("new DispatcherTimer", onPointerPressed);

        foreach (string methodSig in new[]
        {
            "private void BeginMultiTouchNavigation(",
            "protected override void OnPointerMoved(",
            "protected override void OnPointerReleased(",
            "protected override void OnPointerCaptureLost(",
            "protected override void OnDetachedFromVisualTree(",
            "public void ResetInteractionState("
        })
        {
            string body = ExtractMethodBody(canvasCode, methodSig);
            Assert.True(
                body.Contains("CancelLongPress(") || body.Contains("_longPressTimer.Stop()"),
                $"{methodSig} must cancel long-press timer.");
        }

        string onPointerMoved = ExtractMethodBody(canvasCode, "protected override void OnPointerMoved(");
        Assert.Contains("_wireStartTerminal", onPointerMoved);
        Assert.Contains("_pendingWireDragBranchSource", onPointerMoved);
        Assert.Contains("_heldComponent", onPointerMoved);
        Assert.Contains("_draggingAh3", onPointerMoved);
        Assert.DoesNotContain("AnalyzeWireTopology", onPointerMoved);

        Assert.Contains("PUSHBUTTON_HOLD", canvasCode);
        Assert.Contains("SENSOR_HOLD", canvasCode);
        Assert.Contains("AH3_DIAL", canvasCode);

        // Chốt S53 / S58 trong AvaloniaWiringCanvas.cs
        Assert.Contains("// _hitZones chỉ lưu thiết bị trong viewport +100px đệm (DEV-12, [VERIFY-20](a))", canvasRaw);
        Assert.Contains("GridBrushCache", canvasCode);
        Assert.Contains("TileMode.Tile", canvasCode);
        Assert.Contains("_animationRafCallback", canvasCode);

        // 2. AvaloniaPropertySheetBuilder.cs: Common & Wire actions + touch height >= 42 + 100% real i18n keys
        Assert.Contains("BuildComponentSheetContent(", builderCode);
        Assert.Contains("BuildWireSheetContent(", builderCode);
        Assert.Matches(@"TouchButtonMinHeight\s*=\s*4[2-9](\.0)?|MinHeight\s*=\s*4[2-9](\.0)?", builderCode);
        Assert.Contains("new TextBox", builderCode);

        foreach (string requiredKey in new[]
        {
            "Str.Menu.RenameTitle",
            "Str.Dialog.Apply",
            "Str.Dialog.Close",
            "Str.Menu.RepairBurnout",
            "Str.Menu.RepairSensor",
            "Str.Menu.Transform",
            "Str.Menu.RotateCW",
            "Str.Menu.RotateCCW",
            "Str.Menu.FlipH",
            "Str.Menu.FlipV",
            "Str.Menu.DeleteComp",
            "Str.Menu.WireHeader",
            "Str.Menu.WireBranchHere",
            "Str.Menu.WireChangeColor",
            "Str.Wire.FullRed",
            "Str.Wire.FullYellow",
            "Str.Wire.FullBlue",
            "Str.Wire.FullBlack",
            "Str.Wire.FullGreen",
            "Str.Menu.WireChangeGauge",
            "Str.Menu.WireGauge15",
            "Str.Menu.WireGauge20",
            "Str.Menu.WireGauge30",
            "Str.Menu.WireGauge40",
            "Str.Menu.WireAddWp",
            "Str.Menu.WireRemoveWp",
            "Str.Menu.WireResetAuto",
            "Str.Menu.WireDelete"
        })
        {
            Assert.Contains($"\"{requiredKey}\"", builderCode);
        }

        // Đối chiếu MỌI khóa "Str.*" trong AvaloniaPropertySheetBuilder.cs tồn tại 100% trong Strings.en.json & Strings.vi.json
        using var enDoc = JsonDocument.Parse(File.ReadAllText(enJsonPath));
        using var viDoc = JsonDocument.Parse(File.ReadAllText(viJsonPath));
        var usedKeys = Regex.Matches(builderCode, "\"(Str\\.[A-Za-z0-9_.]+)\"")
            .Select(m => m.Groups[1].Value)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        Assert.NotEmpty(usedKeys);
        foreach (string key in usedKeys)
        {
            Assert.True(enDoc.RootElement.TryGetProperty(key, out _), $"Missing i18n key in Strings.en.json: {key}");
            Assert.True(viDoc.RootElement.TryGetProperty(key, out _), $"Missing i18n key in Strings.vi.json: {key}");
        }

        // 3. MainView.axaml & MainView.axaml.cs: overlay wiring, SetAppMode close, WCAG & DEV-09 hygiene
        Assert.Contains("x:Name=\"DevicePropertySheetBackdrop\"", axaml);
        Assert.Contains("x:Name=\"DevicePropertySheetOverlay\"", axaml);
        Assert.Contains("x:Name=\"PropertySheetScrollViewer\"", axaml);
        Assert.Contains("WiringCanvas.ComponentLongPressed +=", mainViewCode);
        Assert.Contains("WiringCanvas.WireLongPressed +=", mainViewCode);

        string setAppModeBody = ExtractMethodBody(mainViewCode, "private void SetAppMode(");
        Assert.Contains("ClosePropertySheet();", setAppModeBody);

        foreach (string bannedHex in new[] { "#2DD4BF", "#FDE047", "#FCA5A5" })
        {
            Assert.DoesNotContain(bannedHex, axaml, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(bannedHex, mainViewCode, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(bannedHex, builderCode, StringComparison.OrdinalIgnoreCase);
        }

        Assert.DoesNotContain("#1C1917", builderCode, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotMatch(@"\bisVi\s*\?", builderCode);
        Assert.DoesNotMatch(@"\bisVi\s*\?", mainViewCode);
    }

    [Fact]
    public void S76_AvaloniaPropertySheet_All24DeviceGroupsParity_ZeroInlineIsVi_AndWcagTokens()
    {
        string repoRoot = FindRepoRoot();
        string wpfMenuPath = Path.Combine(repoRoot, "WiringSim", "UI", "Helpers", "ContextMenuBuilder.cs");
        string builderPath = Path.Combine(repoRoot, "WiringSim.Avalonia", "Helpers", "AvaloniaPropertySheetBuilder.cs");
        string enJsonPath = Path.Combine(repoRoot, "WiringSim.Core", "Resources", "Strings.en.json");
        string viJsonPath = Path.Combine(repoRoot, "WiringSim.Core", "Resources", "Strings.vi.json");

        string wpfMenuCode = StripCSharpComments(File.ReadAllText(wpfMenuPath));
        string builderRaw = File.ReadAllText(builderPath);
        string builderCode = StripCSharpComments(builderRaw);

        // 1. Đối chiếu parity 1:1 toàn bộ 33 nhánh case trong switch(comp) của ContextMenuBuilder.cs với AppendDeviceSpecificControls
        string wpfBuildBody = ExtractMethodBody(wpfMenuCode, "public static ContextMenu BuildComponentMenu(");
        string avSpecificBody = ExtractMethodBody(builderCode, "private static void AppendDeviceSpecificControls(");

        var wpfCases = Regex.Matches(wpfBuildBody, @"\bcase\s+([A-Za-z0-9_]+)\s+[a-zA-Z0-9_]+\s*:")
            .Select(m => m.Groups[1].Value)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        Assert.Equal(33, wpfCases.Count);

        var avCases = Regex.Matches(avSpecificBody, @"\bcase\s+([A-Za-z0-9_]+)\s+[a-zA-Z0-9_]+\s*:")
            .Select(m => m.Groups[1].Value)
            .Distinct(StringComparer.Ordinal)
            .ToHashSet(StringComparer.Ordinal);

        var missingCases = wpfCases.Where(c => !avCases.Contains(c)).ToList();
        Assert.True(missingCases.Count == 0, "Missing device cases in AvaloniaPropertySheetBuilder: " + string.Join(", ", missingCases));

        // 2. Parse Strings.en.json & Strings.vi.json bằng JsonDocument: 100% khóa "Str.*" trong builder đều tồn tại ở cả EN và VI
        using var enDoc = JsonDocument.Parse(File.ReadAllText(enJsonPath));
        using var viDoc = JsonDocument.Parse(File.ReadAllText(viJsonPath));
        var usedKeys = Regex.Matches(builderCode, "\"(Str\\.[A-Za-z0-9_.]+)\"")
            .Select(m => m.Groups[1].Value)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        Assert.True(usedKeys.Count >= 140, $"Expected rich parity i18n keys (>= 140), actual = {usedKeys.Count}");
        foreach (string key in usedKeys)
        {
            Assert.True(enDoc.RootElement.TryGetProperty(key, out _), $"Missing i18n key in Strings.en.json: {key}");
            Assert.True(viDoc.RootElement.TryGetProperty(key, out _), $"Missing i18n key in Strings.vi.json: {key}");
        }

        // 3. SanitizeDisplayLabel, Rename oldName (INFO-L3a-3), CustomDelay inline (InvariantCulture + Replace(',', '.')), và thứ tự layout (INFO-L3a-4)
        Assert.Contains("private static string SanitizeDisplayLabel(", builderCode);
        Assert.Contains("InvariantCulture", builderCode);
        Assert.Contains("Replace(',', '.')", builderCode);

        string buildCompBody = ExtractMethodBody(builderCode, "public static Control BuildComponentSheetContent(");
        int idxOldName = buildCompBody.IndexOf("string oldName = comp.DisplayName;", StringComparison.Ordinal);
        int idxAssignName = buildCompBody.IndexOf("comp.DisplayName = nextName;", StringComparison.Ordinal);
        Assert.True(idxOldName >= 0 && idxAssignName > idxOldName, "Rename handler must capture oldName before assigning comp.DisplayName = nextName.");

        int idxSpecific = buildCompBody.IndexOf("AppendDeviceSpecificControls(", StringComparison.Ordinal);
        int idxTransform = buildCompBody.IndexOf("\"Str.Menu.Transform\"", StringComparison.Ordinal);
        int idxRename = buildCompBody.IndexOf("\"Str.Menu.RenameTitle\"", StringComparison.Ordinal);
        Assert.True(idxSpecific >= 0 && idxTransform > idxSpecific && idxRename > idxTransform,
            "BuildComponentSheetContent must order AppendDeviceSpecificControls BEFORE Str.Menu.Transform and Str.Menu.RenameTitle.");

        // 4. Vệ sinh DEV-09, WCAG, MinHeight >= 42 và không chứa literal lặp CW/CCW
        Assert.DoesNotMatch(@"\bisVi\s*\?", builderCode);
        Assert.DoesNotContain("#1C1917", builderCode, StringComparison.OrdinalIgnoreCase);
        foreach (string bannedHex in new[] { "#2DD4BF", "#FDE047", "#FCA5A5" })
        {
            Assert.DoesNotContain(bannedHex, builderCode, StringComparison.OrdinalIgnoreCase);
        }
        Assert.Matches(@"TouchButtonMinHeight\s*=\s*4[2-9](\.0)?", builderCode);
        Assert.DoesNotContain("CW Rotate", builderCode, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("CCW Rotate", builderCode, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void S77_PlcLadderView_AndTextSanitizer_ZeroNoGlyphCodePoints_AndCentralizedArrowCleanup()
    {
        string repoRoot = FindRepoRoot();

        // 1. TextSanitizer.cs static/source-contract verification (CONSTRAINT C1)
        string sanitizerRaw = File.ReadAllText(Path.Combine(repoRoot, "WiringSim.Avalonia", "Services", "TextSanitizer.cs"), Encoding.UTF8);
        string sanitizerCode = StripCSharpCommentsPreservingStrings(sanitizerRaw);

        string cleanBody = ExtractMethodBody(sanitizerCode, "public static string Clean(");
        Assert.DoesNotContain("\\u2192", cleanBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\\u2190", cleanBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\\u2194", cleanBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("sb.Append(\"->\")", cleanBody, StringComparison.Ordinal);
        Assert.DoesNotContain("sb.Append(\"<-", cleanBody, StringComparison.Ordinal);

        string isUnsupportedBody = ExtractMethodBodyOrExpression(sanitizerCode, "private static bool IsUnsupportedSymbol(");
        Assert.Contains("\\u29C9", isUnsupportedBody, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\\u21C4", isUnsupportedBody, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\\u21C5", isUnsupportedBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\\u00BB", isUnsupportedBody, StringComparison.OrdinalIgnoreCase);

        string cleanLabelBody = ExtractMethodBody(sanitizerCode, "public static string CleanDisplayLabel(");
        Assert.Contains("if (!needsClean)", cleanLabelBody, StringComparison.Ordinal);
        Assert.Contains("return text;", cleanLabelBody, StringComparison.Ordinal);
        Assert.Contains("Clean(text)", cleanLabelBody, StringComparison.Ordinal);
        Assert.Contains("\\u2192", cleanLabelBody, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("sb.Append(\"->\")", cleanLabelBody, StringComparison.Ordinal);
        Assert.Contains("\\u2190", cleanLabelBody, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("sb.Append(\"<-\")", cleanLabelBody, StringComparison.Ordinal);
        Assert.Contains("\\u2194", cleanLabelBody, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("sb.Append(\"<->\")", cleanLabelBody, StringComparison.Ordinal);
        Assert.Contains("IsArrowOrUnsupportedMathSymbol", cleanLabelBody, StringComparison.Ordinal);
        Assert.Contains("StartsWith(\"CW \"", cleanLabelBody, StringComparison.Ordinal);
        Assert.Contains("StartsWith(\"CCW \"", cleanLabelBody, StringComparison.Ordinal);
        Assert.DoesNotContain("\\u00BB", cleanLabelBody, StringComparison.OrdinalIgnoreCase);

        Assert.Contains("\\u2190", sanitizerCode, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\\u21FF", sanitizerCode, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\\u2980", sanitizerCode, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\\u29FF", sanitizerCode, StringComparison.OrdinalIgnoreCase);

        // 2. AvaloniaPropertySheetBuilder delegates SanitizeDisplayLabel -> TextSanitizer.CleanDisplayLabel (preserves S76 signature)
        string builderCode = StripCSharpCommentsPreservingStrings(
            File.ReadAllText(Path.Combine(repoRoot, "WiringSim.Avalonia", "Helpers", "AvaloniaPropertySheetBuilder.cs"), Encoding.UTF8));
        Assert.Contains("private static string SanitizeDisplayLabel(", builderCode, StringComparison.Ordinal);
        Assert.Contains("TextSanitizer.CleanDisplayLabel(", builderCode, StringComparison.Ordinal);

        // 3. Zero NO-GLYPH code points across all 3 PlcLadderView.* files (comments stripped)
        (string PathRel, bool IsXml)[] plcFiles =
        [
            ("WiringSim.Avalonia/Views/PlcLadderView.axaml", true),
            ("WiringSim.Avalonia/Views/PlcLadderView.axaml.cs", false),
            ("WiringSim.Avalonia/Views/PlcLadderView.DataBlocks.cs", false)
        ];
        char[] bannedNoGlyphChars = ['\u2442', '\u25B8', '\u25BE', '\u270E', '\u270F', '\u29C9', '\u21C4', '\u21C5'];
        var noGlyphHits = new List<string>();
        foreach (var (rel, isXml) in plcFiles)
        {
            string raw = File.ReadAllText(Path.Combine(repoRoot, rel.Replace('/', Path.DirectorySeparatorChar)), Encoding.UTF8);
            string stripped = isXml ? StripXmlComments(raw) : StripCSharpCommentsPreservingStrings(raw);
            foreach (char ch in bannedNoGlyphChars)
            {
                if (stripped.IndexOf(ch) >= 0)
                    noGlyphHits.Add($"{rel}: U+{(int)ch:X4}");
            }
        }
        Assert.Empty(noGlyphHits);

        // 4. App.axaml styles TextBox with Inter (preserving avares:// URI); AppIcons.axaml defines all 5 required keys
        string appAxaml = StripXmlComments(
            File.ReadAllText(Path.Combine(repoRoot, "WiringSim.Avalonia", "App.axaml"), Encoding.UTF8));
        Assert.Matches(
            new Regex(@"<Style\s+Selector=""TextBox""[^>]*>\s*<Setter\s+Property=""FontFamily""\s+Value=""avares://WiringSim\.Avalonia/Assets/Fonts#Inter""\s*/>\s*</Style>", RegexOptions.Singleline),
            appAxaml);

        string appIconsAxaml = StripXmlComments(
            File.ReadAllText(Path.Combine(repoRoot, "WiringSim.Avalonia", "Assets", "AppIcons.axaml"), Encoding.UTF8));
        foreach (string iconKey in new[] { "Icon.ChevronRight", "Icon.ChevronDown", "Icon.Copy", "Icon.OpenBranch", "Icon.Design" })
        {
            Assert.Contains($"x:Key=\"{iconKey}\"", appIconsAxaml, StringComparison.Ordinal);
        }

        // 5. PlcLadderView.axaml.cs uses TextSanitizer.Clean on Str.Plc.AvOpenBranch, AppFonts.Inter on tbTitle, and AccentPrimaryFillBrush on editChip
        string plcCs = StripCSharpCommentsPreservingStrings(
            File.ReadAllText(Path.Combine(repoRoot, "WiringSim.Avalonia", "Views", "PlcLadderView.axaml.cs"), Encoding.UTF8));
        string refreshBody = ExtractMethodBody(plcCs, "private void RefreshLocalizedTexts()");
        Assert.Contains("TextSanitizer.Clean(LocalizationManager.Get(\"Str.Plc.AvOpenBranch\"))", refreshBody, StringComparison.Ordinal);

        string rebuildNetBody = ExtractMethodBody(plcCs, "private void RebuildNetworksUiCore()");
        Assert.Contains("FontFamily = AppFonts.Inter", rebuildNetBody, StringComparison.Ordinal);
        Assert.Contains("Text = net.Title,", rebuildNetBody, StringComparison.Ordinal);
        Assert.Contains("AppIcon.FromResource(", rebuildNetBody, StringComparison.Ordinal);
        Assert.Contains("\"Icon.ChevronRight\"", rebuildNetBody, StringComparison.Ordinal);
        Assert.Contains("\"Icon.ChevronDown\"", rebuildNetBody, StringComparison.Ordinal);
        Assert.Contains("\"Icon.Copy\"", rebuildNetBody, StringComparison.Ordinal);

        string renderInlineBody = ExtractMethodBody(plcCs, "private void RenderInlineNode(");
        int editChipIdx = renderInlineBody.IndexOf("var editChip = new Button", StringComparison.Ordinal);
        Assert.True(editChipIdx >= 0, "editChip declaration not found in RenderInlineNode.");
        int editChipEndIdx = renderInlineBody.IndexOf("Canvas.SetTop(editChip", editChipIdx, StringComparison.Ordinal);
        Assert.True(editChipEndIdx > editChipIdx, "Canvas.SetTop(editChip not found after editChip declaration.");
        string editChipSnippet = renderInlineBody[editChipIdx..editChipEndIdx];
        Assert.Contains("AppIcon.FromResource(\"Icon.Design\"", editChipSnippet, StringComparison.Ordinal);
        Assert.Contains("AccentPrimaryFillBrush", editChipSnippet, StringComparison.Ordinal);
        Assert.DoesNotContain("pal.SelectionBlue", editChipSnippet, StringComparison.Ordinal);
        Assert.Contains("Str.Plc.CtxInlineEdit", editChipSnippet, StringComparison.Ordinal);
    }

    [Fact]
    public void S78_PlcLadderView_ZeroHardcodedVietnameseLiterals_AndDev09Hygiene()
    {
        string repoRoot = FindRepoRoot();
        (string PathRel, bool IsXml)[] plcFiles =
        [
            ("WiringSim.Avalonia/Views/PlcLadderView.axaml", true),
            ("WiringSim.Avalonia/Views/PlcLadderView.axaml.cs", false),
            ("WiringSim.Avalonia/Views/PlcLadderView.DataBlocks.cs", false)
        ];

        // Case-sensitive regex (explicitly WITHOUT RegexOptions.IgnoreCase) to avoid U+017F/U+0130 ASCII case-folding false positives
        var vnDiacriticRx = new Regex(@"[\u00C0-\u024F\u1E00-\u1EFF]", RegexOptions.Compiled);
        var isViRx = new Regex(@"\bisVi\s*\?", RegexOptions.Compiled);
        string[] bannedViLiterals = ["Sửa", "Tiêu đề Network", "Chạm vào đây", "hoặc"];

        var violations = new List<string>();
        foreach (var (rel, isXml) in plcFiles)
        {
            string raw = File.ReadAllText(Path.Combine(repoRoot, rel.Replace('/', Path.DirectorySeparatorChar)), Encoding.UTF8);
            string stripped = isXml ? StripXmlComments(raw) : StripCSharpCommentsPreservingStrings(raw);

            foreach (string banned in bannedViLiterals)
            {
                if (stripped.Contains(banned, StringComparison.Ordinal))
                    violations.Add($"{rel}: contains banned literal '{banned}'");
            }
            if (isViRx.IsMatch(stripped))
                violations.Add($"{rel}: contains inline isVi ?");

            Match m = vnDiacriticRx.Match(stripped);
            if (m.Success)
                violations.Add($"{rel}: contains non-comment Latin-extended/Vietnamese char U+{(int)m.Value[0]:X4}");
        }
        Assert.Empty(violations);

        // Verify Option A-strict localization keys are wired and S64 tripwires remain intact
        string plcAxamlRaw = File.ReadAllText(Path.Combine(repoRoot, "WiringSim.Avalonia", "Views", "PlcLadderView.axaml"), Encoding.UTF8);
        Assert.Contains("x:Name=\"TxtNewTagName\" Width=\"135\" Watermark=\"Tag name (e.g. TIME 1)\"", plcAxamlRaw, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"TxtNewTagComment\" Width=\"150\" Watermark=\"Comment...\"", plcAxamlRaw, StringComparison.Ordinal);

        string plcCsCode = StripCSharpCommentsPreservingStrings(
            File.ReadAllText(Path.Combine(repoRoot, "WiringSim.Avalonia", "Views", "PlcLadderView.axaml.cs"), Encoding.UTF8));
        Assert.Contains("LocalizationManager.Get(\"Str.Plc.CtxRenameNet\")", plcCsCode, StringComparison.Ordinal);
        Assert.Contains("LocalizationManager.Get(\"Str.Plc.ToggleInstructions\")", plcCsCode, StringComparison.Ordinal);

        string refreshBody = ExtractMethodBody(plcCsCode, "private void RefreshLocalizedTexts()");
        Assert.Contains("TxtNewTagName.Watermark = LocalizationManager.Get(\"Str.Plc.AvTagNameWatermark\")", refreshBody, StringComparison.Ordinal);
        Assert.Contains("TxtNewTagComment.Watermark = LocalizationManager.Get(\"Str.Plc.AvTagCommentWatermark\")", refreshBody, StringComparison.Ordinal);
        Assert.Contains("_tagsTabDirty = true;", refreshBody, StringComparison.Ordinal);
        Assert.Contains("RebuildTagsUi();", refreshBody, StringComparison.Ordinal);
    }

    [Fact]
    public void S79_PlcLadderView_ResponsiveToolbars_NoDownloadClip_AndSafeAreaPreserved()
    {
        string repoRoot = FindRepoRoot();
        string plcAxamlRaw = File.ReadAllText(Path.Combine(repoRoot, "WiringSim.Avalonia", "Views", "PlcLadderView.axaml"), Encoding.UTF8);
        string plcAxaml = StripXmlComments(plcAxamlRaw);
        string plcCs = StripCSharpCommentsPreservingStrings(
            File.ReadAllText(Path.Combine(repoRoot, "WiringSim.Avalonia", "Views", "PlcLadderView.axaml.cs"), Encoding.UTF8));

        // 1. Top toolbar uses responsive 2-row PlcHeaderGrid with PlcHeaderNavPanel & PlcHeaderActionPanel (0 ScrollViewer wrapper)
        int headerStart = plcAxaml.IndexOf("<Border x:Name=\"PlcHeaderBorder\"", StringComparison.Ordinal);
        int tabLadderStart = plcAxaml.IndexOf("<Grid x:Name=\"TabLadderPanel\"", StringComparison.Ordinal);
        Assert.True(headerStart >= 0 && tabLadderStart > headerStart, "PlcHeaderBorder / TabLadderPanel section not found.");
        string headerSection = plcAxaml[headerStart..tabLadderStart];
        Assert.Contains("<Grid x:Name=\"PlcHeaderGrid\"", headerSection, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"PlcHeaderNavPanel\"", headerSection, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"PlcHeaderActionPanel\"", headerSection, StringComparison.Ordinal);
        Assert.DoesNotContain("<ScrollViewer", headerSection, StringComparison.Ordinal);
        Assert.Contains("<Button x:Name=\"BtnTabTags\"", headerSection, StringComparison.Ordinal);
        Assert.Contains("<Button x:Name=\"BtnDownload\"", headerSection, StringComparison.Ordinal);

        // 2. SizeChanged -> OnViewSizeChanged -> ApplyResponsiveLayout with 1150 and 640 breakpoints
        string ctorBody = ExtractMethodBody(plcCs, "public PlcLadderView()");
        Assert.Contains("SizeChanged += OnViewSizeChanged;", ctorBody, StringComparison.Ordinal);

        string sizeChangedBody = ExtractMethodBody(plcCs, "private void OnViewSizeChanged(");
        Assert.Contains("ApplyResponsiveLayout(", sizeChangedBody, StringComparison.Ordinal);

        string responsiveBody = ExtractMethodBody(plcCs, "private void ApplyResponsiveLayout(");
        Assert.Contains("1150", responsiveBody, StringComparison.Ordinal);
        Assert.Contains("640", responsiveBody, StringComparison.Ordinal);
        Assert.Contains("PlcHeaderGrid", responsiveBody, StringComparison.Ordinal);
        Assert.Contains("Grid.SetRow(PlcHeaderNavPanel", responsiveBody, StringComparison.Ordinal);
        Assert.Contains("Grid.SetColumn(PlcHeaderNavPanel", responsiveBody, StringComparison.Ordinal);
        Assert.Contains("Grid.SetColumnSpan(PlcHeaderNavPanel", responsiveBody, StringComparison.Ordinal);
        Assert.Contains("Grid.SetRow(PlcHeaderActionPanel", responsiveBody, StringComparison.Ordinal);
        Assert.Contains("Grid.SetColumn(PlcHeaderActionPanel", responsiveBody, StringComparison.Ordinal);
        Assert.Contains("Grid.SetColumnSpan(PlcHeaderActionPanel", responsiveBody, StringComparison.Ordinal);

        // 3. BottomToolbarBorder uses HorizontalScrollBarVisibility="Hidden" and uniform Height="36" (no Height="38")
        int bottomStart = plcAxaml.IndexOf("<Border x:Name=\"BottomToolbarBorder\"", StringComparison.Ordinal);
        int tabTagsStart = plcAxaml.IndexOf("<Grid x:Name=\"TabTagsPanel\"", StringComparison.Ordinal);
        Assert.True(bottomStart >= 0 && tabTagsStart > bottomStart, "BottomToolbarBorder / TabTagsPanel section not found.");
        string bottomSection = plcAxaml[bottomStart..tabTagsStart];
        Assert.Contains("HorizontalScrollBarVisibility=\"Hidden\"", bottomSection, StringComparison.Ordinal);
        Assert.DoesNotContain("HorizontalScrollBarVisibility=\"Auto\"", bottomSection, StringComparison.Ordinal);
        Assert.DoesNotContain("Height=\"38\"", bottomSection, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"BtnOpenBlockPicker\" Classes=\"PlcBtn PlcBtnActive\" Height=\"36\"", bottomSection, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"BtnDeleteSelection\" Classes=\"PlcBtn PlcDanger\" Height=\"36\"", bottomSection, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"BtnAddNetwork\" Classes=\"PlcBtn PlcBtnActive\" Height=\"36\"", bottomSection, StringComparison.Ordinal);

        // 4. Preserve all 11 CrossPlatformSyncTests x:Names, 28 instruction Tags, and S40 4-edge ApplySafeAreaInsets
        foreach (string requiredName in new[]
        {
            "BtnUndo", "BtnRedo", "BtnOpenBranch", "BtnCloseBranch",
            "BtnOpenBlockPicker", "BtnDeleteSelection", "BtnAddNetwork",
            "BtnThemeToggle", "QuickTagChipsHost", "DynamicPinEditorsHost", "ContactSwitchChipsHost"
        })
        {
            Assert.Contains($"x:Name=\"{requiredName}\"", plcAxaml, StringComparison.Ordinal);
        }

        string[] required28Tags =
        [
            "ContactNO", "ContactNC", "EdgePositive", "EdgeNegative",
            "CoilOut", "CoilNegate", "CoilSet", "CoilReset",
            "FlipFlopRS", "FlipFlopSR",
            "TimerTON", "TimerTOF", "TimerTP", "TimerTONR",
            "CounterCTU", "CounterCTD", "CounterCTUD",
            "MathAdd", "MathSub", "MathMul", "MathDiv", "Move",
            "CmpEqual", "CmpNotEqual", "CmpGreater", "CmpLess", "CmpGreaterOrEqual", "CmpLessOrEqual"
        ];
        foreach (string tag in required28Tags)
        {
            Assert.Contains($"Tag=\"{tag}\"", plcAxaml, StringComparison.Ordinal);
        }

        string safeAreaBody = ExtractMethodBody(plcCs, "private void ApplySafeAreaInsets(");
        foreach (string target in new[] { "TabDataBlocksPanel", "DbEditorOverlay", "DbFieldEditorOverlay", "NodeEditorOverlay", "BlockPickerOverlay" })
        {
            string? line = safeAreaBody.Split('\n').FirstOrDefault(l => l.Contains(target, StringComparison.Ordinal));
            Assert.NotNull(line);
            Assert.Contains("insets.Left", line, StringComparison.Ordinal);
            Assert.Contains("insets.Top", line, StringComparison.Ordinal);
            Assert.Contains("insets.Right", line, StringComparison.Ordinal);
            Assert.Contains("insets.Bottom", line, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void S80_PlcLadderView_NodeEditor_LigatureFreeContactGlyphs_AndWrappingTagChips()
    {
        string repoRoot = FindRepoRoot();
        string plcAxaml = StripXmlComments(
            File.ReadAllText(Path.Combine(repoRoot, "WiringSim.Avalonia", "Views", "PlcLadderView.axaml"), Encoding.UTF8));
        string plcCs = StripCSharpCommentsPreservingStrings(
            File.ReadAllText(Path.Combine(repoRoot, "WiringSim.Avalonia", "Views", "PlcLadderView.axaml.cs"), Encoding.UTF8));

        // 1. OpenGraphNodeEditor uses ligature-free canonical contact glyphs (-| |-, -|/|-, -|P|-, -|N|-) and clean TxtNodeEditTitle
        string openEditorBody = ExtractMethodBody(plcCs, "private void OpenGraphNodeEditor(");
        foreach (string ligatureGlyph in new[] { "\"--||--\"", "\"--|/|--\"", "\"--|P|--\"", "\"--|N|--\"" })
        {
            Assert.DoesNotContain(ligatureGlyph, openEditorBody, StringComparison.Ordinal);
        }
        foreach (string cleanGlyph in new[] { "\"-| |-\"", "\"-|/|-\"", "\"-|P|-\"", "\"-|N|-\"" })
        {
            Assert.Contains(cleanGlyph, openEditorBody, StringComparison.Ordinal);
        }

        Assert.Contains("meta?.IsInlineGlyph", openEditorBody, StringComparison.Ordinal);
        Assert.Contains("FormatInlineGlyph(node.Kind)", openEditorBody, StringComparison.Ordinal);
        Assert.Contains("TxtNodeEditTitle.FontFamily = AppFonts.JetBrainsMono;", openEditorBody, StringComparison.Ordinal);
        Assert.Contains("TxtNodeEditTitle.FontFamily = AppFonts.Inter;", openEditorBody, StringComparison.Ordinal);

        // 2. S52 short-circuit preserved: _editingGraphNode.Kind == cKind before SwitchContactKind(
        int switchIdx = openEditorBody.IndexOf("SwitchContactKind(", StringComparison.Ordinal);
        Assert.True(switchIdx > 0, "SwitchContactKind( not found in OpenGraphNodeEditor.");
        int chipClickIdx = openEditorBody.LastIndexOf("chip.Click", switchIdx, StringComparison.Ordinal);
        Assert.True(chipClickIdx >= 0, "chip.Click not found before SwitchContactKind(.");
        string chipClickSlice = openEditorBody[chipClickIdx..switchIdx];
        Assert.True(
            chipClickSlice.Contains("_editingGraphNode.Kind == cKind", StringComparison.Ordinal) ||
            chipClickSlice.Contains("cKind == _editingGraphNode.Kind", StringComparison.Ordinal),
            "S52 short-circuit missing before SwitchContactKind(.");

        // 3. QuickTagChipsHost & QuickConstChipsHost are WrapPanels inside bounded vertical ScrollViewers
        Assert.Contains("<WrapPanel x:Name=\"QuickTagChipsHost\" Orientation=\"Horizontal\" />", plcAxaml, StringComparison.Ordinal);
        Assert.Contains("<WrapPanel x:Name=\"QuickConstChipsHost\" Orientation=\"Horizontal\" />", plcAxaml, StringComparison.Ordinal);
        Assert.DoesNotContain("<StackPanel x:Name=\"QuickTagChipsHost\"", plcAxaml, StringComparison.Ordinal);
        Assert.DoesNotContain("<StackPanel x:Name=\"QuickConstChipsHost\"", plcAxaml, StringComparison.Ordinal);
        Assert.DoesNotContain("MaxHeight=\"40\"", plcAxaml, StringComparison.Ordinal);

        // 4. AddChipButton accepts Panel host, applies TextTrimming.CharacterEllipsis + MaxWidth
        string addChipBody = ExtractMethodBody(plcCs, "private static void AddChipButton(Panel host,");
        Assert.Contains("TextTrimming.CharacterEllipsis", addChipBody, StringComparison.Ordinal);
        Assert.Contains("MaxWidth =", addChipBody, StringComparison.Ordinal);

        // 5. Modal card Borders named & clamped in ApplyResponsiveLayout
        foreach (string cardName in new[] { "BlockPickerCard", "NodeEditorCard", "DbConfirmOverlayCard" })
        {
            Assert.Contains($"x:Name=\"{cardName}\"", plcAxaml, StringComparison.Ordinal);
        }
        string responsiveBody = ExtractMethodBody(plcCs, "private void ApplyResponsiveLayout(");
        Assert.Contains("BlockPickerCard.MaxHeight", responsiveBody, StringComparison.Ordinal);
        Assert.Contains("NodeEditorCard.MaxHeight", responsiveBody, StringComparison.Ordinal);
        Assert.Contains("DbConfirmOverlayCard.MaxHeight", responsiveBody, StringComparison.Ordinal);
    }

    [Fact]
    public void S81_AvaloniaPropertySheet_AddInlineDelayEditor_ShowsInlineHintOnInvalidInput_PreservesTouchHeight()
    {
        string repoRoot = FindRepoRoot();
        string builderRaw = File.ReadAllText(
            Path.Combine(repoRoot, "WiringSim.Avalonia", "Helpers", "AvaloniaPropertySheetBuilder.cs"),
            Encoding.UTF8);
        string builderCode = StripCSharpCommentsPreservingStrings(builderRaw);
        string methodBody = ExtractMethodBody(builderCode, "private static void AddInlineDelayEditor(");

        // 1. Declares hintText TextBlock added to root immediately after row, hidden initially with wrapping
        Assert.Contains("var hintText = new TextBlock", methodBody, StringComparison.Ordinal);
        Assert.Contains("IsVisible = false", methodBody, StringComparison.Ordinal);
        Assert.Contains("TextWrapping = TextWrapping.Wrap", methodBody, StringComparison.Ordinal);
        Assert.Contains("Foreground = palette.DangerRed", methodBody, StringComparison.Ordinal);
        int addRowIdx = methodBody.IndexOf("root.Children.Add(row);", StringComparison.Ordinal);
        int addHintIdx = methodBody.IndexOf("root.Children.Add(hintText);", StringComparison.Ordinal);
        Assert.True(addRowIdx >= 0 && addHintIdx > addRowIdx, "root.Children.Add(hintText) must appear after root.Children.Add(row).");

        // 2. Invalid-input branch sets hintText.Text = prompt, hintText.IsVisible = true, DangerRed border, and returns before onApply
        int invalidIdx = methodBody.IndexOf("hintText.Text = prompt;", StringComparison.Ordinal);
        int onApplyIdx = methodBody.IndexOf("onApply(clamped);", StringComparison.Ordinal);
        Assert.True(invalidIdx >= 0 && onApplyIdx > invalidIdx, "Invalid-input hint branch must appear before onApply(clamped).");
        string invalidSlice = methodBody[invalidIdx..onApplyIdx];
        Assert.Contains("hintText.IsVisible = true;", invalidSlice, StringComparison.Ordinal);
        Assert.Contains("delayBox.BorderBrush = palette.DangerRed;", invalidSlice, StringComparison.Ordinal);
        Assert.Contains("return;", invalidSlice, StringComparison.Ordinal);

        // 3. Both delayBox.TextChanged and valid-apply path hide hintText and restore palette.ButtonBorder
        int textChangedIdx = methodBody.IndexOf("delayBox.TextChanged +=", StringComparison.Ordinal);
        Assert.True(textChangedIdx >= 0, "delayBox.TextChanged handler not found in AddInlineDelayEditor.");
        int applyBtnIdx = methodBody.IndexOf("var applyBtn =", textChangedIdx, StringComparison.Ordinal);
        Assert.True(applyBtnIdx > textChangedIdx);
        string textChangedSlice = methodBody[textChangedIdx..applyBtnIdx];
        Assert.Contains("hintText.IsVisible = false;", textChangedSlice, StringComparison.Ordinal);
        Assert.Contains("delayBox.BorderBrush = palette.ButtonBorder;", textChangedSlice, StringComparison.Ordinal);

        int returnIdx = methodBody.IndexOf("return;", invalidIdx, StringComparison.Ordinal);
        Assert.True(returnIdx > invalidIdx && onApplyIdx > returnIdx);
        string validApplySlice = methodBody[returnIdx..onApplyIdx];
        Assert.Contains("hintText.IsVisible = false;", validApplySlice, StringComparison.Ordinal);
        Assert.Contains("delayBox.BorderBrush = palette.ButtonBorder;", validApplySlice, StringComparison.Ordinal);

        // 4. Preserves TouchButtonMinHeight (>= 42), InvariantCulture, Replace(',', '.'), double.IsFinite, Math.Clamp
        Assert.Matches(@"TouchButtonMinHeight\s*=\s*4[2-9](\.0)?", builderCode);
        Assert.Contains("MinHeight = TouchButtonMinHeight", methodBody, StringComparison.Ordinal);
        Assert.Contains("CultureInfo.InvariantCulture", methodBody, StringComparison.Ordinal);
        Assert.Contains("Replace(',', '.')", methodBody, StringComparison.Ordinal);
        Assert.Contains("double.IsFinite(val)", methodBody, StringComparison.Ordinal);
        Assert.Contains("Math.Clamp(val, minSeconds, maxSeconds)", methodBody, StringComparison.Ordinal);

        // 5. Zero banned WCAG hex, zero inline isVi ?, and zero new Str.* key literals (only existing Str.Dialog.Apply)
        foreach (string bannedHex in new[] { "#2DD4BF", "#FDE047", "#FCA5A5" })
        {
            Assert.DoesNotContain(bannedHex, methodBody, StringComparison.OrdinalIgnoreCase);
        }
        Assert.DoesNotMatch(@"\bisVi\s*\?", methodBody);

        var strKeysInMethod = Regex.Matches(methodBody, "\"(Str\\.[A-Za-z0-9_.]+)\"")
            .Select(m => m.Groups[1].Value)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        Assert.Equal(new[] { "Str.Dialog.Apply" }, strKeysInMethod);
    }

    [Fact]
    public void S86_PlcLadderView_NodeEditorValidation_PtChips_MovePicker_AndWpfEdgeParity()
    {
        string repoRoot = FindRepoRoot();
        string plcAxamlRaw = File.ReadAllText(Path.Combine(repoRoot, "WiringSim.Avalonia", "Views", "PlcLadderView.axaml"), Encoding.UTF8);
        string plcAxaml = StripXmlComments(plcAxamlRaw);
        string plcCsRaw = File.ReadAllText(Path.Combine(repoRoot, "WiringSim.Avalonia", "Views", "PlcLadderView.axaml.cs"), Encoding.UTF8);
        string plcCs = StripCSharpCommentsPreservingStrings(plcCsRaw);
        string wpfGraphRaw = File.ReadAllText(Path.Combine(repoRoot, "WiringSim", "UI", "Controls", "PlcLadderEditorControl.GraphCanvas.cs"), Encoding.UTF8);
        string wpfGraph = StripCSharpCommentsPreservingStrings(wpfGraphRaw);

        // 1. TxtNodeEditError inside NodeEditorCard Grid.Row="1" scrollable StackPanel using DangerRedBrush (0 banned hex)
        int nodeCardIdx = plcAxaml.IndexOf("x:Name=\"NodeEditorCard\"", StringComparison.Ordinal);
        Assert.True(nodeCardIdx >= 0, "NodeEditorCard not found in PlcLadderView.axaml.");
        string nodeCardSlice = plcAxaml[nodeCardIdx..];
        int dynPinsIdx = nodeCardSlice.IndexOf("x:Name=\"DynamicPinEditorsHost\"", StringComparison.Ordinal);
        int errTextIdx = nodeCardSlice.IndexOf("x:Name=\"TxtNodeEditError\"", StringComparison.Ordinal);
        int row2Idx = nodeCardSlice.IndexOf("Grid.Row=\"2\"", StringComparison.Ordinal);
        Assert.True(dynPinsIdx >= 0 && errTextIdx > dynPinsIdx && row2Idx > errTextIdx,
            "TxtNodeEditError must sit inside Grid.Row=\"1\" below DynamicPinEditorsHost and above Grid.Row=\"2\".");
        string errTagSlice = nodeCardSlice[errTextIdx..row2Idx];
        Assert.Contains("Foreground=\"{DynamicResource DangerRedBrush}\"", errTagSlice, StringComparison.Ordinal);
        foreach (string bannedHex in new[] { "#2DD4BF", "#FDE047", "#FCA5A5" })
            Assert.DoesNotContain(bannedHex, errTagSlice, StringComparison.OrdinalIgnoreCase);

        // 2. OnSaveNodeEditClick validates PT (TryNormalizeTimeShorthand + IsValidTimeOperand), 1-based netNum, ShowNodeEditError before PushUndoSnapshot
        string saveBody = ExtractMethodBody(plcCs, "private void OnSaveNodeEditClick(");
        Assert.Contains("TryNormalizeTimeShorthand(", saveBody, StringComparison.Ordinal);
        Assert.Contains("IsValidTimeOperand(", saveBody, StringComparison.Ordinal);
        Assert.Contains("Str.Plc.ErrInvalidPt", saveBody, StringComparison.Ordinal);
        Assert.Contains("Math.Clamp(_selectedNetworkIndex", saveBody, StringComparison.Ordinal);
        Assert.Contains("ShowNodeEditError(", saveBody, StringComparison.Ordinal);
        int lastShowErrIdx = saveBody.LastIndexOf("ShowNodeEditError(", StringComparison.Ordinal);
        int undoIdx = saveBody.IndexOf("PushUndoSnapshot();", StringComparison.Ordinal);
        Assert.True(lastShowErrIdx >= 0 && undoIdx > lastShowErrIdx,
            "All validation ShowNodeEditError branches must execute and return before PushUndoSnapshot().");

        string showErrBody = ExtractMethodBody(plcCs, "private void ShowNodeEditError(");
        Assert.Contains("TxtNodeEditError.IsVisible = true;", showErrBody, StringComparison.Ordinal);
        Assert.Contains("tokens[\"DangerRedBrush\"]", showErrBody, StringComparison.Ordinal);

        string openEditorBody = ExtractMethodBody(plcCs, "private void OpenGraphNodeEditor(");
        Assert.Contains("ClearNodeEditError();", openEditorBody, StringComparison.Ordinal);
        string addPinRowBody = ExtractMethodBody(plcCs, "private void AddDynamicPinRow(");
        Assert.Contains("tb.TextChanged +=", addPinRowBody, StringComparison.Ordinal);
        Assert.Contains("ClearNodeEditError();", addPinRowBody, StringComparison.Ordinal);

        // 3. OpenGraphNodeEditor calls SwitchContactKind with _plc.DraftProgram after S52 short-circuit
        int switchIdx = openEditorBody.IndexOf("SwitchContactKind(_editingGraphNode, cKind, _plc.DraftProgram);", StringComparison.Ordinal);
        int s52GuardIdx = openEditorBody.IndexOf("_editingGraphNode.Kind == cKind", StringComparison.Ordinal);
        Assert.True(s52GuardIdx >= 0 && switchIdx > s52GuardIdx,
            "OpenGraphNodeEditor must call SwitchContactKind(_editingGraphNode, cKind, _plc.DraftProgram) after S52 short-circuit.");

        // 4. BuildQuickTagAndConstChips filters Time chips on PT, refreshes on HighlightActivePinBox, keeps AddChipButton(Panel host,...), and includes Move In/Out1
        string chipsBody = ExtractMethodBody(plcCs, "private void BuildQuickTagAndConstChips(");
        Assert.Contains("PlcPinNames.Pt", chipsBody, StringComparison.Ordinal);
        Assert.Contains("\"T#500ms\"", chipsBody, StringComparison.Ordinal);
        Assert.Contains("PlcPinNames.In", chipsBody, StringComparison.Ordinal);
        Assert.Contains("PlcPinNames.Out1", chipsBody, StringComparison.Ordinal);

        string highlightBody = ExtractMethodBody(plcCs, "private void HighlightActivePinBox(");
        Assert.Contains("BuildQuickTagAndConstChips();", highlightBody, StringComparison.Ordinal);
        Assert.Contains("private static void AddChipButton(Panel host,", plcCs, StringComparison.Ordinal);

        // 5. All 4 WPF SwitchContactKind call sites pass a 3rd DraftProgram argument (0 two-arg calls left)
        var wpfSwitchCalls = Regex.Matches(wpfGraph, @"LadderGraphEditorService\.SwitchContactKind\(([^;]+)\);");
        Assert.Equal(4, wpfSwitchCalls.Count);
        foreach (Match m in wpfSwitchCalls)
        {
            string args = m.Groups[1].Value;
            Assert.Contains("DraftProgram", args, StringComparison.Ordinal);
            Assert.Equal(2, args.Count(ch => ch == ','));
        }
    }

    [Fact]
    public void S87_PlcLadderView_StatusBarGlyph_DownloadPendingCue_AndAutoIntHeader()
    {
        string repoRoot = FindRepoRoot();
        string plcAxamlRaw = File.ReadAllText(Path.Combine(repoRoot, "WiringSim.Avalonia", "Views", "PlcLadderView.axaml"), Encoding.UTF8);
        string plcAxaml = StripXmlComments(plcAxamlRaw);
        string plcCsRaw = File.ReadAllText(Path.Combine(repoRoot, "WiringSim.Avalonia", "Views", "PlcLadderView.axaml.cs"), Encoding.UTF8);
        string plcCs = StripCSharpCommentsPreservingStrings(plcCsRaw);

        // 1. UpdateSelectionStatusBar routes IsInlineGlyph through FormatInlineGlyph(
        string statusBody = ExtractMethodBody(plcCs, "private void UpdateSelectionStatusBar(");
        Assert.Contains("IsInlineGlyph", statusBody, StringComparison.Ordinal);
        Assert.Contains("FormatInlineGlyph(_selectedGraphNode.Kind)", statusBody, StringComparison.Ordinal);

        // 2. DownloadPendingDot inside BtnDownload using AccentWarningBrush (0 banned hex)
        int btnDlIdx = plcAxaml.IndexOf("x:Name=\"BtnDownload\"", StringComparison.Ordinal);
        Assert.True(btnDlIdx >= 0, "BtnDownload not found in PlcLadderView.axaml.");
        int btnDlEndIdx = plcAxaml.IndexOf("</Button>", btnDlIdx, StringComparison.Ordinal);
        Assert.True(btnDlEndIdx > btnDlIdx);
        string btnDlSlice = plcAxaml[btnDlIdx..btnDlEndIdx];
        Assert.Contains("x:Name=\"DownloadPendingDot\"", btnDlSlice, StringComparison.Ordinal);
        Assert.Contains("Background=\"{DynamicResource AccentWarningBrush}\"", btnDlSlice, StringComparison.Ordinal);
        foreach (string bannedHex in new[] { "#2DD4BF", "#FDE047", "#FCA5A5" })
            Assert.DoesNotContain(bannedHex, btnDlSlice, StringComparison.OrdinalIgnoreCase);

        // 3. UpdateDownloadPendingVisual defined and invoked in NotifyModified, OnDownloadClick, BindPlc, RefreshLocalizedTexts
        string pendingBody = ExtractMethodBody(plcCs, "private void UpdateDownloadPendingVisual(");
        Assert.Contains("HasPendingDownload", pendingBody, StringComparison.Ordinal);
        Assert.Contains("DownloadPendingDot.IsVisible", pendingBody, StringComparison.Ordinal);
        Assert.Contains("Str.Plc.OnlineOutOfSyncTip", pendingBody, StringComparison.Ordinal);
        Assert.Contains("Str.Plc.DownloadTip", pendingBody, StringComparison.Ordinal);

        Assert.Contains("UpdateDownloadPendingVisual();", ExtractMethodBody(plcCs, "private void NotifyModified("), StringComparison.Ordinal);
        Assert.Contains("UpdateDownloadPendingVisual();", ExtractMethodBody(plcCs, "private void OnDownloadClick("), StringComparison.Ordinal);
        Assert.Contains("UpdateDownloadPendingVisual();", ExtractMethodBody(plcCs, "public void BindPlc("), StringComparison.Ordinal);
        Assert.Contains("UpdateDownloadPendingVisual();", ExtractMethodBody(plcCs, "private void RefreshLocalizedTexts("), StringComparison.Ordinal);

        // Must NOT use Str.Plc.OnlineOutOfSync (which contains U+2260)
        Assert.DoesNotContain("\"Str.Plc.OnlineOutOfSync\"", plcCs, StringComparison.Ordinal);

        // 4. BtnOnline dims when !powered (Opacity 0.62 and PlcGreen gated on powered)
        string liveBody = ExtractMethodBody(plcCs, "public void RefreshLiveState(");
        Assert.Contains("BtnOnline.Opacity", liveBody, StringComparison.Ordinal);
        Assert.Contains("0.62", liveBody, StringComparison.Ordinal);
        Assert.Contains("BtnOnline.Classes.Set(\"PlcGreen\", _onlineMonitoring && powered);", liveBody, StringComparison.Ordinal);

        string toggleOnlineBody = ExtractMethodBody(plcCs, "private void OnToggleOnlineClick(");
        Assert.Contains("BtnOnline.Opacity", toggleOnlineBody, StringComparison.Ordinal);
        Assert.Contains("BtnOnline.Classes.Set(\"PlcGreen\", _onlineMonitoring && powered);", toggleOnlineBody, StringComparison.Ordinal);

        // 5. GetBoxSubHeaderTypeLabel returns "Auto (Int)" and 0 "Auto (DInt)" remains
        string subHdrBody = ExtractMethodBody(plcCs, "private string GetBoxSubHeaderTypeLabel(");
        Assert.Contains("\"Auto (Int)\"", subHdrBody, StringComparison.Ordinal);
        Assert.DoesNotContain("Auto (DInt)", plcCs, StringComparison.Ordinal);
    }

    private static string StripXmlComments(string source) =>
        Regex.Replace(source, @"<!--[\s\S]*?-->", string.Empty);

    private static string StripCSharpCommentsPreservingStrings(string source)
    {
        var sb = new StringBuilder(source.Length);
        int i = 0;
        while (i < source.Length)
        {
            char c = source[i];
            if (c == '"' || c == '\'')
            {
                char quote = c;
                bool isVerbatim = quote == '"' && i > 0 && source[i - 1] == '@';
                sb.Append(c);
                i++;
                while (i < source.Length)
                {
                    char sc = source[i];
                    sb.Append(sc);
                    if (isVerbatim)
                    {
                        if (sc == '"')
                        {
                            if (i + 1 < source.Length && source[i + 1] == '"')
                            {
                                sb.Append(source[i + 1]);
                                i += 2;
                                continue;
                            }
                            i++;
                            break;
                        }
                    }
                    else
                    {
                        if (sc == '\\' && i + 1 < source.Length)
                        {
                            sb.Append(source[i + 1]);
                            i += 2;
                            continue;
                        }
                        if (sc == quote)
                        {
                            i++;
                            break;
                        }
                    }
                    i++;
                }
                continue;
            }
            if (c == '/' && i + 1 < source.Length && source[i + 1] == '/')
            {
                i += 2;
                while (i < source.Length && source[i] != '\n')
                    i++;
                continue;
            }
            if (c == '/' && i + 1 < source.Length && source[i + 1] == '*')
            {
                i += 2;
                while (i + 1 < source.Length && !(source[i] == '*' && source[i + 1] == '/'))
                    i++;
                i = Math.Min(i + 2, source.Length);
                continue;
            }
            sb.Append(c);
            i++;
        }
        return sb.ToString();
    }

    private static string ExtractMethodBodyOrExpression(string source, string signaturePrefix)
    {
        int start = source.IndexOf(signaturePrefix, StringComparison.Ordinal);
        Assert.True(start >= 0, $"Method signature not found: {signaturePrefix}");
        int arrowIdx = source.IndexOf("=>", start, StringComparison.Ordinal);
        int braceIdx = source.IndexOf('{', start);
        if (arrowIdx >= 0 && (braceIdx < 0 || arrowIdx < braceIdx))
        {
            int semiIdx = source.IndexOf(';', arrowIdx);
            Assert.True(semiIdx > arrowIdx, $"Terminating semicolon not found for expression-bodied method: {signaturePrefix}");
            return source.Substring(arrowIdx, semiIdx - arrowIdx + 1);
        }
        return ExtractMethodBody(source, signaturePrefix);
    }

    private static bool RectsOverlap(SimRect a, SimRect b) =>
        a.Left < b.Right && a.Right > b.Left && a.Top < b.Bottom && a.Bottom > b.Top;

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "WiringSim.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new InvalidOperationException("Cannot locate WiringSim.sln from AppContext.BaseDirectory.");
    }

    private static string StripCSharpComments(string source) =>
        Regex.Replace(source, @"/\*[\s\S]*?\*/|//[^\r\n]*", string.Empty);

    private static string ExtractMethodBody(string source, string signaturePrefix)
    {
        int start = source.IndexOf(signaturePrefix, StringComparison.Ordinal);
        Assert.True(start >= 0, $"Method signature not found: {signaturePrefix}");
        int braceStart = source.IndexOf('{', start);
        Assert.True(braceStart >= 0, $"Opening brace not found for: {signaturePrefix}");

        int depth = 0;
        for (int i = braceStart; i < source.Length; i++)
        {
            if (source[i] == '{') depth++;
            else if (source[i] == '}')
            {
                depth--;
                if (depth == 0)
                    return source.Substring(braceStart, i - braceStart + 1);
            }
        }
        throw new InvalidOperationException($"Unbalanced braces for: {signaturePrefix}");
    }
}
