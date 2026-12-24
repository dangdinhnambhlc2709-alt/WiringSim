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
