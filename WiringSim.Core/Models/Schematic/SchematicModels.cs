using WiringSim.Models.Enums;

namespace WiringSim.Models.Schematic;

/// <summary>
/// Một chân kết nối trên ký hiệu IEC 60617.
/// Ánh xạ trực tiếp tới <see cref="LinkedTerminalId"/> của thiết bị thực tế gốc.
/// </summary>
public sealed class SchematicPin
{
    public string Id { get; }
    public SchematicSymbol Owner { get; }
    public string DefaultLabel { get; }
    public double RelX { get; }
    public double RelY { get; }
    public TerminalSide Side { get; }

    /// <summary>
    /// Id chân vật lý tương ứng trên ElectricalComponent được liên kết (vd: "13", "14", "A1", "A2", "95", "96").
    /// </summary>
    public string? LinkedTerminalId { get; set; }

    public string DisplayLabel => !string.IsNullOrWhiteSpace(LinkedTerminalId) ? LinkedTerminalId! : DefaultLabel;

    public double CanvasX => Owner.TransformLocalPoint(new SimPoint(RelX, RelY)).X;
    public double CanvasY => Owner.TransformLocalPoint(new SimPoint(RelX, RelY)).Y;

    public TerminalSide EffectiveSide
    {
        get
        {
            int steps = ((Owner.RotationAngle % 360) + 360) % 360 / 90;
            TerminalSide s = Side;
            for (int i = 0; i < steps; i++)
            {
                s = s switch
                {
                    TerminalSide.Top => TerminalSide.Right,
                    TerminalSide.Right => TerminalSide.Bottom,
                    TerminalSide.Bottom => TerminalSide.Left,
                    TerminalSide.Left => TerminalSide.Top,
                    _ => s
                };
            }
            return s;
        }
    }

    public SchematicPin(
        SchematicSymbol owner,
        string id,
        string defaultLabel,
        double relX,
        double relY,
        TerminalSide side,
        string? linkedTerminalId = null)
    {
        Owner = owner;
        Id = id;
        DefaultLabel = defaultLabel;
        RelX = relX;
        RelY = relY;
        Side = side;
        LinkedTerminalId = linkedTerminalId;
    }
}

/// <summary>
/// Ký hiệu rời chuẩn IEC 60617 trên Mạch nguyên lý.
/// Liên kết mềm theo <see cref="LinkedComponentId"/> tới thiết bị thực tế trên Mạch đi dây.
/// </summary>
public sealed class SchematicSymbol
{
    private readonly List<SchematicPin> _pins = new();

    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public SchematicSymbolType SymbolType { get; }
    public string CustomTag { get; set; }
    public string? LinkedComponentId { get; set; }

    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; }
    public double Height { get; }

    private int _rotationAngle;
    public int RotationAngle
    {
        get => _rotationAngle;
        set
        {
            int norm = ((value % 360) + 360) % 360;
            _rotationAngle = (norm / 90) * 90;
        }
    }

    public IReadOnlyList<SchematicPin> Pins => _pins;
    public bool IsJunction => SymbolType == SchematicSymbolType.JunctionDot;

    public bool IsPowerRail => SymbolType is
        SchematicSymbolType.PowerRailL1 or
        SchematicSymbolType.PowerRailL2 or
        SchematicSymbolType.PowerRailL3 or
        SchematicSymbolType.PowerRailN or
        SchematicSymbolType.PowerRailPE or
        SchematicSymbolType.PowerRailDcPlus or
        SchematicSymbolType.PowerRailDcMinus;

    public SchematicSymbol(SchematicSymbolType symbolType, string customTag, double width, double height)
    {
        SymbolType = symbolType;
        CustomTag = customTag;
        Width = width;
        Height = height;
    }

    public SchematicPin AddPin(string id, string defaultLabel, double relX, double relY, TerminalSide side, string? linkedTerminalId = null)
    {
        var pin = new SchematicPin(this, id, defaultLabel, relX, relY, side, linkedTerminalId);
        _pins.Add(pin);
        return pin;
    }

    public SchematicPin? GetPin(string id) =>
        _pins.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));

    public void RotateCW() => RotationAngle = (RotationAngle + 90) % 360;
    public void RotateCCW() => RotationAngle = (RotationAngle + 270) % 360;

    public SimPoint TransformLocalPoint(SimPoint localPt)
    {
        double cx = Width / 2.0;
        double cy = Height / 2.0;
        double dx = localPt.X - cx;
        double dy = localPt.Y - cy;

        (double rx, double ry) = RotationAngle switch
        {
            90 => (-dy, dx),
            180 => (-dx, -dy),
            270 => (dy, -dx),
            _ => (dx, dy)
        };

        return new SimPoint(X + cx + rx, Y + cy + ry);
    }

    public SimRect GetVisualBounds()
    {
        SimPoint[] corners =
        [
            TransformLocalPoint(new SimPoint(0, 0)),
            TransformLocalPoint(new SimPoint(Width, 0)),
            TransformLocalPoint(new SimPoint(Width, Height)),
            TransformLocalPoint(new SimPoint(0, Height))
        ];

        double minX = corners.Min(p => p.X);
        double minY = corners.Min(p => p.Y);
        double maxX = corners.Max(p => p.X);
        double maxY = corners.Max(p => p.Y);
        return new SimRect(minX, minY, maxX - minX, maxY - minY);
    }

    /// <summary>
    /// Tên hiển thị tự động đồng bộ từ DisplayName của thiết bị liên kết (trừ thanh nguồn giữ nhãn pha L1/L2/L3/N/PE/+24V/0V).
    /// </summary>
    public string GetDisplayTag(ElectricalComponent? linkedComponent)
    {
        if (IsJunction) return string.Empty;
        if (IsPowerRail) return CustomTag;
        if (linkedComponent is not null && !string.IsNullOrWhiteSpace(linkedComponent.DisplayName))
            return linkedComponent.DisplayName;
        return CustomTag;
    }
}

/// <summary>
/// Dây nối nguyên lý giữa 2 chân SchematicPin, hỗ trợ điểm uốn vuông góc (waypoints) và cầu nhảy giao cắt.
/// </summary>
public sealed class SchematicWire
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public SchematicPin PinA { get; }
    public SchematicPin PinB { get; }
    public WireColorPreset ColorPreset { get; set; }
    public double StrokeWidth { get; set; } = 2.0;

    public List<SimPoint> Waypoints { get; } = new();
    public List<SimPoint> RoutedPoints { get; set; } = new();
    public bool HasManualWaypoints => Waypoints.Count > 0;

    public SchematicWire(
        SchematicPin pinA,
        SchematicPin pinB,
        WireColorPreset colorPreset = WireColorPreset.Red_L1_DCPlus,
        IEnumerable<SimPoint>? waypoints = null,
        double strokeWidth = 2.0)
    {
        PinA = pinA;
        PinB = pinB;
        ColorPreset = colorPreset;
        StrokeWidth = Math.Clamp(strokeWidth, 1.2, 5.0);
        if (waypoints is not null)
            Waypoints.AddRange(waypoints);
        SyncRoutedPointsFromWaypoints();
    }

    public void SyncRoutedPointsFromWaypoints()
    {
        var pts = new List<SimPoint>(Waypoints.Count + 2)
        {
            new(PinA.CanvasX, PinA.CanvasY)
        };
        pts.AddRange(Waypoints);
        pts.Add(new SimPoint(PinB.CanvasX, PinB.CanvasY));
        RoutedPoints = pts;
    }
}

/// <summary>
/// Tài liệu Mạch nguyên lý song hành với Mạch đi dây thực tế trong cùng một dự án.
/// </summary>
public sealed class SchematicDocument
{
    public List<SchematicSymbol> Symbols { get; } = new();
    public List<SchematicWire> Wires { get; } = new();

    public void Clear()
    {
        Symbols.Clear();
        Wires.Clear();
    }

    public void ReplaceAll(IEnumerable<SchematicSymbol> symbols, IEnumerable<SchematicWire> wires)
    {
        Symbols.Clear();
        Wires.Clear();
        Symbols.AddRange(symbols);
        Wires.AddRange(wires);
    }
}

/// <summary>
/// Bộ tạo chuẩn kích thước (bám lưới 20px) và chân đấu nối cho từng ký hiệu IEC 60617.
/// </summary>
public static class SchematicSymbolFactory
{
    public static SchematicSymbol Create(SchematicSymbolType type, double x = 0, double y = 0)
    {
        SchematicSymbol sym = type switch
        {
            // 1. Nguồn & Bảo vệ
            SchematicSymbolType.PowerRailL1 => BuildPowerRail(type, "L1", "L1"),
            SchematicSymbolType.PowerRailL2 => BuildPowerRail(type, "L2", "L2"),
            SchematicSymbolType.PowerRailL3 => BuildPowerRail(type, "L3", "L3"),
            SchematicSymbolType.PowerRailN => BuildPowerRail(type, "N", "N"),
            SchematicSymbolType.PowerRailPE => BuildPowerRail(type, "PE", "PE"),
            SchematicSymbolType.PowerRailDcPlus => BuildPowerRail(type, "+24V", "+"),
            SchematicSymbolType.PowerRailDcMinus => BuildPowerRail(type, "0V", "-"),

            SchematicSymbolType.Fuse => BuildTwoPinVertical(type, "FU", "1", "2"),
            SchematicSymbolType.Mcb1P => BuildTwoPinVertical(type, "QF", "1", "2"),
            SchematicSymbolType.Mcb2P => BuildFourPinTwoPole(type, "QF", "1", "2", "3", "4"),
            SchematicSymbolType.Mcb3P => BuildSixPinThreePole(type, "QF", "1", "2", "3", "4", "5", "6"),
            SchematicSymbolType.ThermalElement3P => BuildSixPinThreePole(type, "RN", "L1", "T1", "L2", "T2", "L3", "T3"),

            // 2. Tiếp điểm điều khiển
            SchematicSymbolType.PushButtonNO => BuildTwoPinVertical(type, "SB", "23", "24"),
            SchematicSymbolType.PushButtonNC => BuildTwoPinVertical(type, "SB", "11", "12"),
            SchematicSymbolType.EmergencyStopNC => BuildTwoPinVertical(type, "ES", "11", "12"),
            SchematicSymbolType.Switch1Way => BuildTwoPinVertical(type, "S", "1", "2"),
            SchematicSymbolType.Switch2Way => BuildSwitch2Way(),
            SchematicSymbolType.LimitSwitchNO => BuildTwoPinVertical(type, "SQ", "3", "4"),
            SchematicSymbolType.LimitSwitchNC => BuildTwoPinVertical(type, "SQ", "1", "2"),
            SchematicSymbolType.PowerContact3P => BuildSixPinThreePole(type, "KM", "L1", "T1", "L2", "T2", "L3", "T3"),
            SchematicSymbolType.AuxContactNO => BuildTwoPinVertical(type, "KM", "13", "14"),
            SchematicSymbolType.AuxContactNC => BuildTwoPinVertical(type, "KM", "21", "22"),
            SchematicSymbolType.TimerContactOnDelayNO => BuildTwoPinVertical(type, "KT", "15", "18"),
            SchematicSymbolType.TimerContactOnDelayNC => BuildTwoPinVertical(type, "KT", "15", "16"),
            SchematicSymbolType.TimerContactOffDelayNO => BuildTwoPinVertical(type, "KT", "15", "18"),
            SchematicSymbolType.TimerContactOffDelayNC => BuildTwoPinVertical(type, "KT", "15", "16"),
            SchematicSymbolType.ThermalContactNC => BuildTwoPinVertical(type, "RN", "95", "96"),
            SchematicSymbolType.ThermalContactNO => BuildTwoPinVertical(type, "RN", "97", "98"),
            SchematicSymbolType.SensorContactNO => BuildTwoPinVertical(type, "B", "BN", "BU"),
            SchematicSymbolType.SensorContactNC => BuildTwoPinVertical(type, "B", "BN", "BU"),

            // 3. Cuộn hút & Tải
            SchematicSymbolType.ContactorCoil => BuildTwoPinVertical(type, "KM", "A1", "A2"),
            SchematicSymbolType.TimerCoilOnDelay => BuildTwoPinVertical(type, "KT", "A1", "A2"),
            SchematicSymbolType.TimerCoilOffDelay => BuildTwoPinVertical(type, "KT", "A1", "A2"),
            SchematicSymbolType.PilotLight => BuildTwoPinVertical(type, "H", "X1", "X2"),
            SchematicSymbolType.Lamp => BuildTwoPinVertical(type, "EL", "L", "N"),
            SchematicSymbolType.Voltmeter => BuildTwoPinVertical(type, "PV", "V1", "V2"),
            SchematicSymbolType.Motor1P => BuildMotor1P(),
            SchematicSymbolType.Motor3P3Pin => BuildMotor3P3Pin(),
            SchematicSymbolType.Motor3P6Pin => BuildMotor3P6Pin(),

            // 4. Nút rẽ nhánh chữ T
            SchematicSymbolType.JunctionDot => BuildJunctionDot(),
            _ => BuildTwoPinVertical(type, "X", "1", "2")
        };

        sym.X = x;
        sym.Y = y;
        return sym;
    }

    private static SchematicSymbol BuildPowerRail(SchematicSymbolType type, string label, string pinName)
    {
        var s = new SchematicSymbol(type, label, 40, 20);
        TerminalSide side = type is SchematicSymbolType.PowerRailN or SchematicSymbolType.PowerRailDcMinus
            ? TerminalSide.Top
            : TerminalSide.Bottom;
        double py = side == TerminalSide.Top ? 0 : 20;
        s.AddPin("P", pinName, 20, py, side);
        return s;
    }

    private static SchematicSymbol BuildTwoPinVertical(SchematicSymbolType type, string tag, string topLbl, string botLbl)
    {
        var s = new SchematicSymbol(type, tag, 40, 60);
        s.AddPin("1", topLbl, 20, 0, TerminalSide.Top);
        s.AddPin("2", botLbl, 20, 60, TerminalSide.Bottom);
        return s;
    }

    private static SchematicSymbol BuildFourPinTwoPole(SchematicSymbolType type, string tag, string t1, string b1, string t2, string b2)
    {
        var s = new SchematicSymbol(type, tag, 80, 60);
        s.AddPin("1", t1, 20, 0, TerminalSide.Top);
        s.AddPin("2", b1, 20, 60, TerminalSide.Bottom);
        s.AddPin("3", t2, 60, 0, TerminalSide.Top);
        s.AddPin("4", b2, 60, 60, TerminalSide.Bottom);
        return s;
    }

    private static SchematicSymbol BuildSixPinThreePole(
        SchematicSymbolType type, string tag,
        string t1, string b1, string t2, string b2, string t3, string b3)
    {
        var s = new SchematicSymbol(type, tag, 120, 60);
        s.AddPin("1", t1, 20, 0, TerminalSide.Top);
        s.AddPin("2", b1, 20, 60, TerminalSide.Bottom);
        s.AddPin("3", t2, 60, 0, TerminalSide.Top);
        s.AddPin("4", b2, 60, 60, TerminalSide.Bottom);
        s.AddPin("5", t3, 100, 0, TerminalSide.Top);
        s.AddPin("6", b3, 100, 60, TerminalSide.Bottom);
        return s;
    }

    private static SchematicSymbol BuildSwitch2Way()
    {
        var s = new SchematicSymbol(SchematicSymbolType.Switch2Way, "S", 60, 60);
        s.AddPin("COM", "COM", 20, 0, TerminalSide.Top);
        s.AddPin("1", "L1", 20, 60, TerminalSide.Bottom);
        s.AddPin("2", "L2", 40, 60, TerminalSide.Bottom);
        return s;
    }

    private static SchematicSymbol BuildMotor1P()
    {
        var s = new SchematicSymbol(SchematicSymbolType.Motor1P, "M", 80, 60);
        s.AddPin("L", "L", 20, 0, TerminalSide.Top);
        s.AddPin("N", "N", 60, 0, TerminalSide.Top);
        return s;
    }

    private static SchematicSymbol BuildMotor3P3Pin()
    {
        var s = new SchematicSymbol(SchematicSymbolType.Motor3P3Pin, "M", 120, 80);
        s.AddPin("U1", "U1", 20, 0, TerminalSide.Top);
        s.AddPin("V1", "V1", 60, 0, TerminalSide.Top);
        s.AddPin("W1", "W1", 100, 0, TerminalSide.Top);
        s.AddPin("PE", "PE", 120, 40, TerminalSide.Right);
        return s;
    }

    private static SchematicSymbol BuildMotor3P6Pin()
    {
        var s = new SchematicSymbol(SchematicSymbolType.Motor3P6Pin, "M", 120, 80);
        s.AddPin("U1", "U1", 20, 0, TerminalSide.Top);
        s.AddPin("V1", "V1", 60, 0, TerminalSide.Top);
        s.AddPin("W1", "W1", 100, 0, TerminalSide.Top);
        s.AddPin("U2", "U2", 20, 80, TerminalSide.Bottom);
        s.AddPin("V2", "V2", 60, 80, TerminalSide.Bottom);
        s.AddPin("W2", "W2", 100, 80, TerminalSide.Bottom);
        s.AddPin("PE", "PE", 120, 40, TerminalSide.Right);
        return s;
    }

    private static SchematicSymbol BuildJunctionDot()
    {
        var s = new SchematicSymbol(SchematicSymbolType.JunctionDot, "", 20, 20);
        s.AddPin("J", "", 10, 10, TerminalSide.Top);
        return s;
    }
}
