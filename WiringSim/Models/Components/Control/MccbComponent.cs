using System.Globalization;
using WiringSim.Models.Enums;

namespace WiringSim.Models.Components.Control;

/// <summary>
/// Aptomat khối công nghiệp 3 pha MCCB (Molded Case Circuit Breaker — kiểu Mitsubishi NF / LS ABS / Schneider NSX):
/// - Dải dòng định mức công nghiệp: 100A, 160A, 250A, 400A, 630A.
/// - 3 cực liên động: 1(L1)-2(T1), 3(L2)-4(T2), 5(L3)-6(T3) căn đúng lưới 20px (bước cực 40px thẳng hàng 3 pha).
/// - Hỗ trợ tự nhảy TRIP khi phát hiện ngắn mạch và nút nhấn cơ khí TEST trực tiếp trên mặt trước.
/// </summary>
public sealed class MccbComponent : ElectricalComponent, ICircuitBreaker
{
    public static readonly int[] SupportedRatings = [100, 160, 250, 400, 630];

    public const string TypeId = "MCCB_3P";
    public override string TypeKey => TypeId;
    public override ComponentCategory Category => ComponentCategory.SwitchingAndControl;

    public bool IsOn { get; set; }
    public bool IsTripped { get; set; }
    public int RatedAmps { get; set; } = 250;
    public McbCurveType CurveType { get; set; } = McbCurveType.C;

    public Terminal In1 { get; }
    public Terminal Out2 { get; }
    public Terminal In3 { get; }
    public Terminal Out4 { get; }
    public Terminal In5 { get; }
    public Terminal Out6 { get; }

    public MccbComponent() : base("MCCB 3P", 160, 160)
    {
        // Căn đúng bội số lưới 20px (40 / 80 / 120) — bước pha 40px thẳng hàng hoàn hảo với nguồn 3P & Contactor
        In1 = AddTerminal("1", "1(L1)", 40, 0, TerminalSide.Top, "Cầu đấu đồng đầu vào pha 1 (L1)");
        In3 = AddTerminal("3", "3(L2)", 80, 0, TerminalSide.Top, "Cầu đấu đồng đầu vào pha 2 (L2)");
        In5 = AddTerminal("5", "5(L3)", 120, 0, TerminalSide.Top, "Cầu đấu đồng đầu vào pha 3 (L3)");

        Out2 = AddTerminal("2", "2(T1)", 40, 160, TerminalSide.Bottom, "Cầu đấu đồng đầu ra pha 1 (T1)");
        Out4 = AddTerminal("4", "4(T2)", 80, 160, TerminalSide.Bottom, "Cầu đấu đồng đầu ra pha 2 (T2)");
        Out6 = AddTerminal("6", "6(T3)", 120, 160, TerminalSide.Bottom, "Cầu đấu đồng đầu ra pha 3 (T3)");
    }

    public void ToggleManual()
    {
        if (IsTripped)
        {
            // Giống MCCB thực tế: gạt reset từ TRIP về OFF trước, hoặc nhấp tiếp để đóng ON
            IsTripped = false;
            IsOn = true;
        }
        else
        {
            IsOn = !IsOn;
        }
    }

    public void TripShortCircuit()
    {
        IsOn = false;
        IsTripped = true;
    }

    /// <summary>
    /// Kích nút nhấn TEST trên mặt trước MCCB để nhảy bảo vệ TRIP ngay lập tức.
    /// </summary>
    public void TestTrip()
    {
        TripShortCircuit();
    }

    public override IEnumerable<InternalConductivePath> GetInternalConductivePaths()
    {
        if (IsOn && !IsTripped)
        {
            yield return new InternalConductivePath(In1, Out2, $"{DisplayName} (1-2)");
            yield return new InternalConductivePath(In3, Out4, $"{DisplayName} (3-4)");
            yield return new InternalConductivePath(In5, Out6, $"{DisplayName} (5-6)");
        }
    }

    public override void ResetSimulationState()
    {
        base.ResetSimulationState();
        IsTripped = false;
    }

    public override Dictionary<string, string> ExportProperties() => new()
    {
        ["IsOn"] = IsOn.ToString(),
        ["IsTripped"] = IsTripped.ToString(),
        ["RatedAmps"] = RatedAmps.ToString(CultureInfo.InvariantCulture),
        ["CurveType"] = CurveType.ToString()
    };

    public override void ImportProperties(IReadOnlyDictionary<string, string> props)
    {
        if (props.TryGetValue("IsOn", out var v) && bool.TryParse(v, out bool on)) IsOn = on;
        if (props.TryGetValue("IsTripped", out var tr) && bool.TryParse(tr, out bool tripped)) IsTripped = tripped;
        if (props.TryGetValue("RatedAmps", out var aStr) && int.TryParse(aStr, out int amps))
            RatedAmps = SupportedRatings.Contains(amps) ? amps : 250;
        if (props.TryGetValue("CurveType", out var cStr) && Enum.TryParse<McbCurveType>(cStr, true, out var curve))
            CurveType = curve;
    }
}
