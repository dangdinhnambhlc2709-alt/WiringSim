using System.Text.Json.Serialization;
using WiringSim.Models.Enums;

namespace WiringSim.Models;

/// <summary>
/// Mô hình dây dẫn kết nối giữa 2 chân đấu nối (TerminalA &lt;-&gt; TerminalB).
/// Hỗ trợ cả đi dây tự động (Auto-Routing) và đi dây bẻ góc thủ công (Manual Polyline Waypoints).
/// </summary>
public sealed class WireModel
{
    public const double DefaultControlStrokeWidth = 2.0;
    public const double DefaultPowerStrokeWidth = 4.0;

    public string Id { get; init; } = Guid.NewGuid().ToString("N")[..10];
    public Terminal TerminalA { get; }
    public Terminal TerminalB { get; }
    public WireColorPreset ColorPreset { get; set; }

    private double _strokeWidth = DefaultControlStrokeWidth;
    /// <summary>Độ dày nét dây (px): Dây điều khiển (1.5–2px) / Dây động lực (3–4px).</summary>
    public double StrokeWidth
    {
        get => _strokeWidth;
        set => _strokeWidth = Math.Clamp(value, 1.2, 6.0);
    }

    /// <summary>
    /// Danh sách các điểm uốn / bẻ góc trung gian do người dùng tự đặt hoặc chỉnh sửa (tọa độ Canvas).
    /// Khi danh sách này có phần tử (hoặc IsManualRoute = true), WireRouter sẽ giữ nguyên đường gấp khúc này.
    /// </summary>
    public List<SimPoint> Waypoints { get; } = new();

    /// <summary>Đánh dấu dây đang sử dụng các điểm uốn thủ công của người dùng.</summary>
    public bool HasManualWaypoints => Waypoints.Count > 0;

    private List<SimPoint> _routedPoints = new();

    /// <summary>Phiên bản định tuyến của dây (tăng mỗi khi RoutedPoints hoặc Waypoints thay đổi).</summary>
    [JsonIgnore]
    public int RouteVersion { get; private set; }

    public void IncrementRouteVersion() => RouteVersion++;

    /// <summary>Tập điểm đầy đủ [TerminalA, ...Waypoints/AutoPoints..., TerminalB] để vẽ và bắt va chạm.</summary>
    public List<SimPoint> RoutedPoints
    {
        get => _routedPoints;
        set
        {
            _routedPoints = value ?? new List<SimPoint>();
            RouteVersion++;
        }
    }

    // --- Trạng thái mô phỏng Live Wire ---
    public bool IsEnergized { get; set; }
    public bool HasCurrentFlow { get; set; }
    public bool IsShortCircuitPath { get; set; }
    public PhaseType CarriedPhase { get; set; } = PhaseType.None;
    public double CarriedVoltage { get; set; }

    public WireModel(
        Terminal terminalA,
        Terminal terminalB,
        WireColorPreset colorPreset,
        IEnumerable<SimPoint>? waypoints = null,
        double strokeWidth = DefaultControlStrokeWidth)
    {
        TerminalA = terminalA;
        TerminalB = terminalB;
        ColorPreset = colorPreset;
        StrokeWidth = strokeWidth;
        if (waypoints is not null)
        {
            Waypoints.AddRange(waypoints);
        }
    }

    /// <summary>
    /// Chuyển các điểm trung gian đang có của đường đi dây tự động sang Waypoints thủ công để người dùng kéo nắn.
    /// </summary>
    public void EnsureEditableWaypoints()
    {
        if (Waypoints.Count == 0 && RoutedPoints.Count > 2)
        {
            for (int i = 1; i < RoutedPoints.Count - 1; i++)
            {
                Waypoints.Add(RoutedPoints[i]);
            }
        }
    }

    public void ClearManualWaypoints()
    {
        Waypoints.Clear();
        RouteVersion++;
    }

    public void SyncRoutedPointsFromWaypoints()
    {
        RoutedPoints = new List<SimPoint>(Waypoints.Count + 2)
        {
            new(TerminalA.CanvasX, TerminalA.CanvasY)
        };
        RoutedPoints.AddRange(Waypoints);
        RoutedPoints.Add(new SimPoint(TerminalB.CanvasX, TerminalB.CanvasY));
    }

    public void ResetSimulationState()
    {
        IsEnergized = false;
        HasCurrentFlow = false;
        IsShortCircuitPath = false;
        CarriedPhase = PhaseType.None;
        CarriedVoltage = 0;
    }

    public bool Connects(Terminal a, Terminal b) =>
        (TerminalA == a && TerminalB == b) || (TerminalA == b && TerminalB == a);
}
