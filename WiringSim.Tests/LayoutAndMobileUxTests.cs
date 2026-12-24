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
