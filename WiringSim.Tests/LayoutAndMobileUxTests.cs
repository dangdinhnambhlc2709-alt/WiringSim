using WiringSim.Models;
using WiringSim.Models.Enums;
using WiringSim.Models.Presets;
using Xunit;

namespace WiringSim.Tests;

/// <summary>
/// Bộ kiểm thử tự động cho POST-FEAT-006 (Layout &amp; Mobile UX):
/// - S73 (L1): Kiểm 0 chồng đè thân thiết bị và 0 chồng đè nhãn tên trên cả 7/7 mạch mẫu.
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

    private static bool RectsOverlap(SimRect a, SimRect b) =>
        a.Left < b.Right && a.Right > b.Left && a.Top < b.Bottom && a.Bottom > b.Top;
}
