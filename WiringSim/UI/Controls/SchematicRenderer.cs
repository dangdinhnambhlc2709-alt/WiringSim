using System.Globalization;
using System.Windows;
using System.Windows.Media;
using WiringSim.Models;
using WiringSim.Models.Components.Control;
using WiringSim.Models.Components.Loads;
using WiringSim.Models.Enums;
using WiringSim.Models.Schematic;
using WiringSim.UI.Helpers;
using WiringSim.UI.Services;
using ThemeTokenCatalog = WiringSim.Core.Services.ThemeTokenCatalog;

namespace WiringSim.UI.Controls;

/// <summary>
/// Trình vẽ thuần WPF DrawingContext cho bộ ký hiệu chuẩn IEC 60617 &amp; dây dẫn Mạch nguyên lý.
/// Toàn bộ Brush/Pen đều được cache và Freeze() để đạt hiệu năng 60 FPS ổn định trên cả Dark Mode &amp; Light Mode.
/// </summary>
public static class SchematicRenderer
{
    private static readonly Dictionary<string, SolidColorBrush> SolidCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, Pen> PenCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, RadialGradientBrush> RadialCache = new(StringComparer.OrdinalIgnoreCase);

    private static readonly Typeface TagTypeface = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    private static readonly Typeface PinTypeface = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Typeface MonoTypeface = new(new FontFamily("Consolas"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

    public static SolidColorBrush Solid(string hex)
    {
        if (!SolidCache.TryGetValue(hex, out var b))
        {
            b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            SolidCache[hex] = b;
        }
        return b;
    }

    public static Pen Pen(string hex, double thickness, bool dashed = false)
    {
        string key = $"{hex}|{thickness:0.##}|{(dashed ? 'D' : 'S')}";
        if (!PenCache.TryGetValue(key, out var p))
        {
            p = new Pen(Solid(hex), thickness)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            if (dashed)
                p.DashStyle = new DashStyle([3.2, 2.6], 0);
            p.Freeze();
            PenCache[key] = p;
        }
        return p;
    }

    public static RadialGradientBrush Glow(string centerHex, string edgeHex)
    {
        string key = $"{centerHex}|{edgeHex}";
        if (!RadialCache.TryGetValue(key, out var b))
        {
            b = new RadialGradientBrush(
                (Color)ColorConverter.ConvertFromString(centerHex),
                (Color)ColorConverter.ConvertFromString(edgeHex));
            b.Freeze();
            RadialCache[key] = b;
        }
        return b;
    }

    public static FormattedText Text(string text, double size, Typeface tf, Brush brush, double dpiScale) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, tf, size, brush, dpiScale);

    // =========================================================================
    // TÍNH TRẠNG THÁI MANG ĐIỆN CỦA TỪNG DÂY NGUYÊN LÝ TỪ MẠCH VẬT LÝ (SINGLE SOURCE OF TRUTH)
    // =========================================================================

    public static Dictionary<SchematicWire, (bool IsEnergized, bool HasCurrent, PhaseType Phase)> EvaluateWireStates(
        IReadOnlyList<SchematicWire> schematicWires,
        IReadOnlyList<ElectricalComponent> wiringComponents,
        bool isSimulating)
    {
        var result = new Dictionary<SchematicWire, (bool, bool, PhaseType)>(schematicWires.Count);
        if (!isSimulating || schematicWires.Count == 0)
        {
            foreach (var w in schematicWires)
                result[w] = (false, false, PhaseType.None);
            return result;
        }

        // Union-Find các SchematicPin nối thông với nhau bởi SchematicWire (kể cả qua JunctionDot)
        var parent = new Dictionary<SchematicPin, SchematicPin>();
        SchematicPin Find(SchematicPin p)
        {
            if (!parent.TryGetValue(p, out var r) || r == p) { parent[p] = p; return p; }
            return parent[p] = Find(r);
        }
        void Union(SchematicPin a, SchematicPin b)
        {
            var ra = Find(a); var rb = Find(b);
            if (ra != rb) parent[ra] = rb;
        }

        foreach (var w in schematicWires) Union(w.PinA, w.PinB);

        var netInfo = new Dictionary<SchematicPin, (bool Energized, bool HasCurrent, PhaseType Phase)>();
        foreach (var pin in parent.Keys)
        {
            var term = SchematicComponentLinkHelper.ResolveTerminal(pin, wiringComponents);
            if (term is null) continue;

            var root = Find(pin);
            netInfo.TryGetValue(root, out var cur);
            bool energ = cur.Energized || term.IsEnergized;
            bool flow = cur.HasCurrent || (term.IsEnergized && term.Phase != PhaseType.PE);
            PhaseType phase = cur.Phase != PhaseType.None ? cur.Phase : term.Phase;
            netInfo[root] = (energ, flow, phase);
        }

        foreach (var w in schematicWires)
        {
            var root = Find(w.PinA);
            netInfo.TryGetValue(root, out var info);
            result[w] = info;
        }

        return result;
    }

    // =========================================================================
    // VẼ DÂY NGUYÊN LÝ (ĐỊNH TUYẾN VUÔNG GÓC + CẦU NHẢY GIAO CẮT + MÀU TRẠNG THÁI)
    // =========================================================================

    public static void DrawSchematicWires(
        DrawingContext dc,
        IReadOnlyList<SchematicWire> wires,
        IReadOnlyList<SchematicSymbol> symbols,
        IReadOnlyList<ElectricalComponent> wiringComponents,
        WireRouter.SchematicWireTopologyAnalysis topology,
        SchematicWire? selectedWire,
        SchematicWire? hoveredWire,
        bool isSimulating,
        CanvasThemeColors theme)
    {
        var states = EvaluateWireStates(wires, wiringComponents, isSimulating);

        var tokens = ThemeTokenCatalog.GetChromeTokens(theme.IsDark);
        string selBlueHex = tokens["AccentBlueBrush"];
        string hovNeutralHex = AddAlpha(theme.SubTextHex, "55");

        foreach (var wire in wires)
        {
            topology.JumpsByWire.TryGetValue(wire, out var jumps);
            var geom = WireRouter.BuildSchematicWireGeometry(wire, jumps);

            var (energized, _, phase) = states[wire];
            bool isSel = ReferenceEquals(wire, selectedWire);
            bool isHov = ReferenceEquals(wire, hoveredWire);

            string wireHex = ResolveSchematicWireColor(wire.ColorPreset, energized, phase, isSimulating, theme);
            double width = wire.StrokeWidth;

            if (isSel)
                dc.DrawGeometry(null, Pen(selBlueHex, width + 4.2), geom);
            else if (isHov)
                dc.DrawGeometry(null, Pen(hovNeutralHex, width + 3.2), geom);

            if (isSimulating && energized)
                dc.DrawGeometry(null, Pen(AddAlpha(wireHex, "44"), width + 3.8), geom);

            dc.DrawGeometry(null, Pen(wireHex, width), geom);
        }

        // Vẽ chấm tròn nối điện chữ T (implicit junction dots)
        foreach (var (pos, refWire) in topology.ImplicitJunctionDots)
        {
            var (energized, _, phase) = states[refWire];
            string dotHex = ResolveSchematicWireColor(refWire.ColorPreset, energized, phase, isSimulating, theme);
            dc.DrawEllipse(Solid(dotHex), null, pos, 3.6, 3.6);
        }
    }

    private static string ResolveSchematicWireColor(
        WireColorPreset preset,
        bool energized,
        PhaseType phase,
        bool isSimulating,
        CanvasThemeColors theme)
    {
        var tokens = ThemeTokenCatalog.GetChromeTokens(theme.IsDark);
        if (isSimulating && energized)
        {
            if (phase == PhaseType.L1 || preset == WireColorPreset.Red_L1_DCPlus) return "#EF4444";
            if (phase == PhaseType.L2 || preset == WireColorPreset.Yellow_L2) return theme.IsDark ? "#FACC15" : "#B45309";
            if (phase == PhaseType.L3 || preset == WireColorPreset.Blue_L3) return "#3B82F6";
            if (phase == PhaseType.PE || preset == WireColorPreset.Green_PE) return "#22C55E";
            if (phase == PhaseType.DC_Plus) return "#EF4444";
            if (phase is PhaseType.N or PhaseType.DC_Minus) return tokens["AccentBlueBrush"];
            return tokens["AccentGreenBrush"];
        }

        return preset switch
        {
            WireColorPreset.Red_L1_DCPlus => theme.IsDark ? "#F87171" : "#B91C1C",
            WireColorPreset.Yellow_L2 => theme.IsDark ? "#FACC15" : "#A16207",
            WireColorPreset.Blue_L3 => theme.IsDark ? "#60A5FA" : "#1D4ED8",
            WireColorPreset.Green_PE => theme.IsDark ? "#4ADE80" : "#15803D",
            _ => theme.SubTextHex
        };
    }

    private static string AddAlpha(string hex, string alphaHex)
    {
        string clean = hex.TrimStart('#');
        if (clean.Length == 6) return $"#{alphaHex}{clean}";
        if (clean.Length == 8) return $"#{alphaHex}{clean[2..]}";
        return hex;
    }

    // =========================================================================
    // VẼ KÝ HIỆU CHUẨN IEC 60617
    // =========================================================================

    public static void DrawSymbol(
        DrawingContext dc,
        SchematicSymbol sym,
        ElectricalComponent? linked,
        CanvasThemeColors theme,
        bool isSelected,
        bool isHovered,
        bool isCrossProbed,
        bool isNetlistHighlighted,
        bool isSimulating,
        SchematicPin? hoveredPin,
        SchematicPin? activeWireStartPin,
        double dpiScale)
    {
        var tokens = ThemeTokenCatalog.GetChromeTokens(theme.IsDark);
        string accentBlueHex = tokens["AccentBlueBrush"];
        string dangerHex = tokens["DangerRedBrush"];
        string warningHex = tokens["AccentWarningBrush"];

        if (sym.IsJunction)
        {
            Point pt = new(sym.Pins[0].CanvasX, sym.Pins[0].CanvasY);
            string jHex = isSelected || isHovered ? accentBlueHex : theme.NameTagTextHex;
            if (isSelected || isHovered)
                dc.DrawEllipse(Glow(AddAlpha(accentBlueHex, "66"), AddAlpha(accentBlueHex, "00")), null, pt, 10, 10);
            dc.DrawEllipse(Solid(jHex), null, pt, 3.8, 3.8);
            return;
        }

        Rect visualBounds = sym.GetVisualBounds().ToWpf();

        // Nền & viền nổi bật khi đang chọn / soi chéo / báo lỗi Netlist
        if (isNetlistHighlighted)
        {
            Rect hl = new(visualBounds.X - 5, visualBounds.Y - 5, visualBounds.Width + 10, visualBounds.Height + 10);
            dc.DrawRoundedRectangle(Solid(AddAlpha(dangerHex, "28")), Pen(dangerHex, 1.8, dashed: true), hl, 6, 6);
        }
        else if (isCrossProbed)
        {
            Rect cp = new(visualBounds.X - 5, visualBounds.Y - 5, visualBounds.Width + 10, visualBounds.Height + 10);
            dc.DrawRoundedRectangle(Solid(AddAlpha(accentBlueHex, "22")), Pen(accentBlueHex, 1.8), cp, 6, 6);
        }
        else if (isSelected)
        {
            Rect sel = new(visualBounds.X - 4, visualBounds.Y - 4, visualBounds.Width + 8, visualBounds.Height + 8);
            dc.DrawRoundedRectangle(Solid(AddAlpha(accentBlueHex, "1A")), Pen(accentBlueHex, 1.4, dashed: true), sel, 5, 5);
        }
        else if (isHovered)
        {
            Rect hov = new(visualBounds.X - 3, visualBounds.Y - 3, visualBounds.Width + 6, visualBounds.Height + 6);
            dc.DrawRoundedRectangle(Solid(AddAlpha(theme.NameTagTextHex, "12")), Pen(theme.BorderDefaultHex, 1.0), hov, 5, 5);
        }

        bool closed = SchematicComponentLinkHelper.IsContactClosed(sym, linked);
        bool active = isSimulating && SchematicComponentLinkHelper.IsCoilOrLoadActive(sym, linked);
        bool unlinked = !sym.IsJunction && linked is null;

        string inkHex = theme.NameTagTextHex;
        string mutedHex = theme.SubTextHex;
        string activeHex = tokens["AccentGreenBrush"];
        string tagHex = unlinked ? warningHex : accentBlueHex;

        bool hasRotation = sym.RotationAngle != 0;
        if (hasRotation)
        {
            double rcx = sym.X + sym.Width / 2.0;
            double rcy = sym.Y + sym.Height / 2.0;
            var rt = new RotateTransform(sym.RotationAngle, rcx, rcy);
            rt.Freeze();
            dc.PushTransform(rt);
        }

        double x = sym.X;
        double y = sym.Y;
        double w = sym.Width;
        double h = sym.Height;

        switch (sym.SymbolType)
        {
            case SchematicSymbolType.PowerRailL1:
            case SchematicSymbolType.PowerRailL2:
            case SchematicSymbolType.PowerRailL3:
            case SchematicSymbolType.PowerRailN:
            case SchematicSymbolType.PowerRailPE:
            case SchematicSymbolType.PowerRailDcPlus:
            case SchematicSymbolType.PowerRailDcMinus:
                DrawPowerRailSymbol(dc, sym, linked, theme, isSimulating, dpiScale);
                break;

            case SchematicSymbolType.Fuse:
                DrawFuseIec(dc, x, y, w, h, linked as FuseComponent, inkHex, isSimulating);
                break;

            case SchematicSymbolType.Mcb1P:
                DrawBreakerPole(dc, x + 20, y, h, closed, isSimulating && closed ? activeHex : inkHex, linked is ICircuitBreaker { IsTripped: true });
                break;

            case SchematicSymbolType.Mcb2P:
                DrawMultiPoleBreaker(dc, x, y, h, [20, 60], closed, isSimulating && closed ? activeHex : inkHex, mutedHex, linked is ICircuitBreaker { IsTripped: true });
                break;

            case SchematicSymbolType.Mcb3P:
                DrawMultiPoleBreaker(dc, x, y, h, [20, 60, 100], closed, isSimulating && closed ? activeHex : inkHex, mutedHex, linked is ICircuitBreaker { IsTripped: true });
                break;

            case SchematicSymbolType.ThermalElement3P:
                DrawThermalElement3P(dc, x, y, h, inkHex, mutedHex, linked is ThermalOverloadRelayComponent { IsTripped: true });
                break;

            case SchematicSymbolType.PowerContact3P:
                DrawPowerContact3P(dc, x, y, h, closed, isSimulating && closed ? activeHex : inkHex, mutedHex);
                break;

            case SchematicSymbolType.PushButtonNO:
                DrawSingleContact(dc, x + 20, y, h, isNormallyClosed: false, closed, isSimulating && closed ? activeHex : inkHex, mutedHex, ContactActuator.PushButton);
                break;

            case SchematicSymbolType.PushButtonNC:
                DrawSingleContact(dc, x + 20, y, h, isNormallyClosed: true, closed, isSimulating && closed ? activeHex : inkHex, mutedHex, ContactActuator.PushButton);
                break;

            case SchematicSymbolType.EmergencyStopNC:
                DrawSingleContact(dc, x + 20, y, h, isNormallyClosed: true, closed, isSimulating && closed ? activeHex : inkHex, mutedHex, ContactActuator.EmergencyStop);
                break;

            case SchematicSymbolType.Switch1Way:
                DrawSingleContact(dc, x + 20, y, h, isNormallyClosed: false, closed, isSimulating && closed ? activeHex : inkHex, mutedHex, ContactActuator.ManualSwitch);
                break;

            case SchematicSymbolType.Switch2Way:
                DrawSwitch2WayIec(dc, x, y, h, linked as SwitchComponent, inkHex, activeHex, isSimulating);
                break;

            case SchematicSymbolType.LimitSwitchNO:
                DrawSingleContact(dc, x + 20, y, h, isNormallyClosed: false, closed, isSimulating && closed ? activeHex : inkHex, mutedHex, ContactActuator.LimitRoller);
                break;

            case SchematicSymbolType.LimitSwitchNC:
                DrawSingleContact(dc, x + 20, y, h, isNormallyClosed: true, closed, isSimulating && closed ? activeHex : inkHex, mutedHex, ContactActuator.LimitRoller);
                break;

            case SchematicSymbolType.AuxContactNO:
                DrawSingleContact(dc, x + 20, y, h, isNormallyClosed: false, closed, isSimulating && closed ? activeHex : inkHex, mutedHex, ContactActuator.None);
                break;

            case SchematicSymbolType.AuxContactNC:
                DrawSingleContact(dc, x + 20, y, h, isNormallyClosed: true, closed, isSimulating && closed ? activeHex : inkHex, mutedHex, ContactActuator.None);
                break;

            case SchematicSymbolType.TimerContactOnDelayNO:
                DrawSingleContact(dc, x + 20, y, h, isNormallyClosed: false, closed, isSimulating && closed ? activeHex : inkHex, mutedHex, ContactActuator.TimerOnDelay);
                break;

            case SchematicSymbolType.TimerContactOnDelayNC:
                DrawSingleContact(dc, x + 20, y, h, isNormallyClosed: true, closed, isSimulating && closed ? activeHex : inkHex, mutedHex, ContactActuator.TimerOnDelay);
                break;

            case SchematicSymbolType.TimerContactOffDelayNO:
                DrawSingleContact(dc, x + 20, y, h, isNormallyClosed: false, closed, isSimulating && closed ? activeHex : inkHex, mutedHex, ContactActuator.TimerOffDelay);
                break;

            case SchematicSymbolType.TimerContactOffDelayNC:
                DrawSingleContact(dc, x + 20, y, h, isNormallyClosed: true, closed, isSimulating && closed ? activeHex : inkHex, mutedHex, ContactActuator.TimerOffDelay);
                break;

            case SchematicSymbolType.ThermalContactNC:
                DrawSingleContact(dc, x + 20, y, h, isNormallyClosed: true, closed, isSimulating && closed ? activeHex : inkHex, mutedHex, ContactActuator.ThermalBimetal);
                break;

            case SchematicSymbolType.ThermalContactNO:
                DrawSingleContact(dc, x + 20, y, h, isNormallyClosed: false, closed, isSimulating && closed ? activeHex : inkHex, mutedHex, ContactActuator.ThermalBimetal);
                break;

            case SchematicSymbolType.SensorContactNO:
                DrawSingleContact(dc, x + 20, y, h, isNormallyClosed: false, closed, isSimulating && closed ? activeHex : inkHex, mutedHex, ContactActuator.SensorDiamond);
                break;

            case SchematicSymbolType.SensorContactNC:
                DrawSingleContact(dc, x + 20, y, h, isNormallyClosed: true, closed, isSimulating && closed ? activeHex : inkHex, mutedHex, ContactActuator.SensorDiamond);
                break;

            case SchematicSymbolType.ContactorCoil:
                DrawCoilIec(dc, x, y, w, h, CoilKind.Standard, active, inkHex, theme);
                break;

            case SchematicSymbolType.TimerCoilOnDelay:
                DrawCoilIec(dc, x, y, w, h, CoilKind.TimerOnDelay, active, inkHex, theme);
                break;

            case SchematicSymbolType.TimerCoilOffDelay:
                DrawCoilIec(dc, x, y, w, h, CoilKind.TimerOffDelay, active, inkHex, theme);
                break;

            case SchematicSymbolType.PilotLight:
            case SchematicSymbolType.Lamp:
                DrawLampIec(dc, x, y, w, h, sym, linked, active, inkHex, theme);
                break;

            case SchematicSymbolType.Voltmeter:
                DrawVoltmeterIec(dc, x, y, w, h, linked as VoltmeterComponent, active, inkHex, theme, dpiScale);
                break;

            case SchematicSymbolType.Motor1P:
                DrawMotor1PIec(dc, x, y, w, h, active, inkHex, theme, dpiScale);
                break;

            case SchematicSymbolType.Motor3P3Pin:
                DrawMotor3PIec(dc, x, y, w, h, sixPin: false, linked as Motor3PhaseBaseComponent, active, inkHex, theme, dpiScale);
                break;

            case SchematicSymbolType.Motor3P6Pin:
                DrawMotor3PIec(dc, x, y, w, h, sixPin: true, linked as Motor3PhaseBaseComponent, active, inkHex, theme, dpiScale);
                break;
        }

        if (hasRotation)
            dc.Pop();

        // Vẽ tên ký hiệu (luôn đứng thẳng, không bị xoay ngược) + nhãn số chân đấu nối
        if (!sym.IsPowerRail)
        {
            string displayTag = sym.GetDisplayTag(linked);
            if (!string.IsNullOrWhiteSpace(displayTag))
            {
                var tagFt = Text(displayTag, 9.2, TagTypeface, Solid(tagHex), dpiScale);
                double tx = visualBounds.Right + 4.0;
                double ty = sym.SymbolType is SchematicSymbolType.Motor3P3Pin or SchematicSymbolType.Motor3P6Pin
                    ? visualBounds.Top + 10.0
                    : visualBounds.Y + (visualBounds.Height - tagFt.Height) / 2.0;
                dc.DrawText(tagFt, new Point(tx, ty));
            }

            // Hiển thị đếm ngược nhỏ cạnh cuộn hút Timer đang đếm
            if (isSimulating && linked is TimerOnDelayComponent tm && tm.IsCoilEnergized)
            {
                string tStr = tm.IsTimedOut ? "DONE" : $"{Math.Max(0, tm.RemainingSeconds):0.0}s";
                var tFt = Text(tStr, 7.6, MonoTypeface, Solid(warningHex), dpiScale);
                dc.DrawText(tFt, new Point(visualBounds.Right + 4.0, visualBounds.Y + visualBounds.Height / 2.0 + 7.5));
            }
            else if (isSimulating && linked is VoltmeterComponent vm && vm.MeasuredVoltage > 1.0)
            {
                var vFt = Text($"{vm.MeasuredVoltage:0.#}V", 7.6, MonoTypeface, Solid(accentBlueHex), dpiScale);
                dc.DrawText(vFt, new Point(visualBounds.Right + 4.0, visualBounds.Y + visualBounds.Height / 2.0 + 7.5));
            }

            // Dấu chấm nhỏ báo ký hiệu chưa liên kết khi ở chế độ Thiết kế
            if (!isSimulating && unlinked)
            {
                Point badgePt = new(visualBounds.Left + 3, visualBounds.Top + 3);
                dc.DrawEllipse(Solid(tokens["AccentWarningFillBrush"]), Pen(theme.CanvasBgHex, 0.8), badgePt, 4.2, 4.2);
                var qFt = Text("?", 6.8, TagTypeface, Brushes.White, dpiScale);
                dc.DrawText(qFt, new Point(badgePt.X - qFt.Width / 2.0, badgePt.Y - qFt.Height / 2.0 - 0.3));
            }
        }

        // Vẽ các chân đấu nối & số chân chuẩn IEC
        foreach (var pin in sym.Pins)
        {
            Point pt = new(pin.CanvasX, pin.CanvasY);
            bool pinHov = ReferenceEquals(pin, hoveredPin);
            bool pinStart = ReferenceEquals(pin, activeWireStartPin);

            if (!sym.IsPowerRail && !string.IsNullOrWhiteSpace(pin.DisplayLabel))
            {
                var pFt = Text(pin.DisplayLabel, 7.4, PinTypeface, Solid(mutedHex), dpiScale);
                Point lblPos = pin.EffectiveSide switch
                {
                    TerminalSide.Top => new Point(pt.X + 4.5, pt.Y + 1.0),
                    TerminalSide.Bottom => new Point(pt.X + 4.5, pt.Y - pFt.Height - 1.0),
                    TerminalSide.Left => new Point(pt.X + 4.0, pt.Y - pFt.Height - 1.5),
                    TerminalSide.Right => new Point(pt.X - pFt.Width - 4.0, pt.Y - pFt.Height - 1.5),
                    _ => new Point(pt.X + 4.0, pt.Y - 6.0)
                };
                dc.DrawText(pFt, lblPos);
            }

            if (pinStart || pinHov)
            {
                dc.DrawEllipse(Glow(AddAlpha(accentBlueHex, "88"), AddAlpha(accentBlueHex, "00")), null, pt, 9.0, 9.0);
                dc.DrawEllipse(Solid(pinStart ? activeHex : accentBlueHex), Pen(theme.CanvasBgHex, 1.1), pt, 3.8, 3.8);
            }
            else if (!isSimulating)
            {
                dc.DrawEllipse(Solid(theme.CanvasBgHex), Pen(mutedHex, 1.0), pt, 2.5, 2.5);
            }
        }
    }

    // =========================================================================
    // CÁC HÀM VẼ CHI TIẾT TỪNG KÝ HIỆU IEC 60617
    // =========================================================================

    private static void DrawPowerRailSymbol(
        DrawingContext dc,
        SchematicSymbol sym,
        ElectricalComponent? linked,
        CanvasThemeColors theme,
        bool isSimulating,
        double dpiScale)
    {
        double cx = sym.X + sym.Width / 2.0;
        double py = sym.Pins[0].RelY + sym.Y;
        double bodyY = sym.Pins[0].Side == TerminalSide.Top ? sym.Y + 13.0 : sym.Y + 7.0;

        string accent = sym.SymbolType switch
        {
            SchematicSymbolType.PowerRailL1 or SchematicSymbolType.PowerRailDcPlus => "#EF4444",
            SchematicSymbolType.PowerRailL2 => theme.IsDark ? "#FACC15" : "#CA8A04",
            SchematicSymbolType.PowerRailL3 => "#3B82F6",
            SchematicSymbolType.PowerRailPE => "#22C55E",
            _ => theme.IsDark ? "#94A3B8" : "#334155"
        };

        // Đường nối từ thanh nguồn tới chân P
        dc.DrawLine(Pen(accent, 2.2), new Point(cx, bodyY), new Point(cx, py));

        if (sym.SymbolType == SchematicSymbolType.PowerRailPE)
        {
            // Ký hiệu tiếp địa chuẩn IEC 60617 (3 vạch ngang thu nhỏ dần)
            dc.DrawLine(Pen(accent, 2.0), new Point(cx - 10, bodyY), new Point(cx + 10, bodyY));
            dc.DrawLine(Pen(accent, 1.8), new Point(cx - 6.5, bodyY - 4.0), new Point(cx + 6.5, bodyY - 4.0));
            dc.DrawLine(Pen(accent, 1.6), new Point(cx - 3.2, bodyY - 8.0), new Point(cx + 3.2, bodyY - 8.0));
            var peFt = Text("PE", 7.8, TagTypeface, Solid(accent), dpiScale);
            dc.DrawText(peFt, new Point(cx + 12, bodyY - peFt.Height / 2.0));
            return;
        }

        // Thanh ngang ngắn + nhãn pha rõ ràng
        dc.DrawLine(Pen(accent, 2.6), new Point(cx - 12, bodyY), new Point(cx + 12, bodyY));
        var ft = Text(sym.CustomTag, 9.0, TagTypeface, Solid(accent), dpiScale);
        double ty = sym.Pins[0].Side == TerminalSide.Top ? bodyY + 2.0 : bodyY - ft.Height - 2.0;
        dc.DrawText(ft, new Point(cx - ft.Width / 2.0, ty));
    }

    private static void DrawFuseIec(DrawingContext dc, double x, double y, double w, double h, FuseComponent? fuse, string inkHex, bool isSimulating)
    {
        double cx = x + w / 2.0;
        bool blown = isSimulating && fuse is { IsBlown: true };
        Pen p = Pen(blown ? "#EF4444" : inkHex, 1.8);

        // IEC 60617 Fuse: đường dây đi xuyên suốt giữa hình chữ nhật
        dc.DrawLine(p, new Point(cx, y), new Point(cx, y + h));
        Rect box = new(cx - 6.5, y + 16, 13.0, 28.0);
        dc.DrawRectangle(blown ? Solid("#33EF4444") : null, p, box);
        if (blown)
        {
            dc.DrawLine(Pen("#EF4444", 2.0), new Point(cx - 5, y + 25), new Point(cx + 5, y + 35));
            dc.DrawLine(Pen("#EF4444", 2.0), new Point(cx + 5, y + 25), new Point(cx - 5, y + 35));
        }
    }

    private static void DrawBreakerPole(DrawingContext dc, double px, double y, double h, bool closed, string strokeHex, bool isTripped)
    {
        Pen p = Pen(isTripped ? "#F59E0B" : strokeHex, 1.9);
        double topContactY = y + 18.0;
        double botHingeY = y + 42.0;

        dc.DrawLine(p, new Point(px, y), new Point(px, topContactY));
        dc.DrawLine(p, new Point(px, botHingeY), new Point(px, y + h));

        // Dấu X nhỏ chuẩn IEC 60617 tại điểm tiếp xúc trên của Aptomat (Circuit Breaker)
        dc.DrawLine(p, new Point(px - 3.6, topContactY - 3.6), new Point(px + 3.6, topContactY + 3.6));
        dc.DrawLine(p, new Point(px + 3.6, topContactY - 3.6), new Point(px - 3.6, topContactY + 3.6));

        // Lưỡi dao đóng/cắt từ bản lề dưới
        Point tip = closed ? new Point(px, topContactY) : new Point(px - 11.5, topContactY + 2.5);
        dc.DrawLine(p, new Point(px, botHingeY), tip);
        dc.DrawEllipse(Solid(isTripped ? "#F59E0B" : strokeHex), null, new Point(px, botHingeY), 2.1, 2.1);
    }

    private static void DrawMultiPoleBreaker(DrawingContext dc, double x, double y, double h, double[] relXs, bool closed, string strokeHex, string mutedHex, bool isTripped)
    {
        for (int i = 0; i < relXs.Length; i++)
            DrawBreakerPole(dc, x + relXs[i], y, h, closed, strokeHex, isTripped);

        // Đường nét đứt liên động cơ khí nối liền các cực
        double midY = y + h / 2.0;
        double xStart = x + relXs[0] - (closed ? 0 : 6.0);
        double xEnd = x + relXs[^1] - (closed ? 0 : 6.0);
        dc.DrawLine(Pen(mutedHex, 1.1, dashed: true), new Point(xStart, midY), new Point(xEnd, midY));
    }

    private static void DrawThermalElement3P(DrawingContext dc, double x, double y, double h, string inkHex, string mutedHex, bool isTripped)
    {
        Pen p = Pen(isTripped ? "#F59E0B" : inkHex, 1.85);
        double[] relXs = [20, 60, 100];

        foreach (double rx in relXs)
        {
            double px = x + rx;
            var geom = new StreamGeometry();
            using (var ctx = geom.Open())
            {
                ctx.BeginFigure(new Point(px, y), false, false);
                ctx.LineTo(new Point(px, y + 21), true, false);
                ctx.LineTo(new Point(px + 8.5, y + 21), true, false);
                ctx.LineTo(new Point(px + 8.5, y + 39), true, false);
                ctx.LineTo(new Point(px, y + 39), true, false);
                ctx.LineTo(new Point(px, y + h), true, false);
            }
            geom.Freeze();
            dc.DrawGeometry(null, p, geom);
        }

        // Đường liên động nét đứt giữa 3 phần tử nhiệt
        dc.DrawLine(Pen(mutedHex, 1.1, dashed: true), new Point(x + 20, y + 30), new Point(x + 100, y + 30));
    }

    private static void DrawPowerContact3P(DrawingContext dc, double x, double y, double h, bool closed, string strokeHex, string mutedHex)
    {
        Pen p = Pen(strokeHex, 1.9);
        double[] relXs = [20, 60, 100];
        double topY = y + 18.0;
        double botY = y + 42.0;

        foreach (double rx in relXs)
        {
            double px = x + rx;
            dc.DrawLine(p, new Point(px, y), new Point(px, topY));
            dc.DrawLine(p, new Point(px, botY), new Point(px, y + h));

            // Vòng bán nguyệt nhỏ đặc trưng cho tiếp điểm Contactor theo IEC 60617
            var arcGeom = new StreamGeometry();
            using (var ctx = arcGeom.Open())
            {
                ctx.BeginFigure(new Point(px - 3.0, topY - 2.5), false, false);
                ctx.ArcTo(new Point(px - 3.0, topY + 2.5), new Size(3.0, 3.0), 0, false, SweepDirection.Counterclockwise, true, false);
            }
            arcGeom.Freeze();
            dc.DrawGeometry(null, Pen(strokeHex, 1.3), arcGeom);

            Point tip = closed ? new Point(px, topY) : new Point(px - 11.0, topY + 2.0);
            dc.DrawLine(p, new Point(px, botY), tip);
            dc.DrawEllipse(Solid(strokeHex), null, new Point(px, botY), 2.0, 2.0);
        }

        double linkOffset = closed ? 0 : -5.5;
        dc.DrawLine(Pen(mutedHex, 1.1, dashed: true), new Point(x + 20 + linkOffset, y + 30), new Point(x + 100 + linkOffset, y + 30));
    }

    private enum ContactActuator
    {
        None,
        PushButton,
        EmergencyStop,
        ManualSwitch,
        LimitRoller,
        TimerOnDelay,
        TimerOffDelay,
        ThermalBimetal,
        SensorDiamond
    }

    private static void DrawSingleContact(
        DrawingContext dc,
        double px, double y, double h,
        bool isNormallyClosed,
        bool isClosedNow,
        string strokeHex,
        string mutedHex,
        ContactActuator actuator)
    {
        Pen p = Pen(strokeHex, 1.9);
        double topY = y + 17.0;
        double botY = y + 43.0;
        double midY = y + h / 2.0;

        dc.DrawLine(p, new Point(px, y), new Point(px, topY));
        dc.DrawLine(p, new Point(px, botY), new Point(px, y + h));

        if (isNormallyClosed)
        {
            // Tiếp điểm thường đóng NC chuẩn IEC: mỏ tiếp điểm ngang vươn sang phải tại topY
            dc.DrawLine(p, new Point(px, topY), new Point(px + 7.0, topY));
            Point tip = isClosedNow
                ? new Point(px + 5.2, topY - 1.5)   // Đóng: chạm sát vào mỏ ngang
                : new Point(px - 9.5, topY + 3.0);  // Mở: tách rời sang trái
            dc.DrawLine(p, new Point(px, botY), tip);
        }
        else
        {
            // Tiếp điểm thường mở NO chuẩn IEC: lưỡi dao ngả trái khi hở, đóng thẳng đứng khi kín
            Point tip = isClosedNow
                ? new Point(px, topY)
                : new Point(px - 11.0, topY + 2.5);
            dc.DrawLine(p, new Point(px, botY), tip);
        }

        dc.DrawEllipse(Solid(strokeHex), null, new Point(px, botY), 2.0, 2.0);

        // Vẽ cơ cấu tác động chuẩn IEC 60617 bên trái lưỡi dao
        double bladeMidX = isClosedNow ? (isNormallyClosed ? px + 2.5 : px) : px - 5.5;
        Pen linkPen = Pen(mutedHex, 1.15, dashed: true);
        Pen actPen = Pen(strokeHex, 1.55);

        switch (actuator)
        {
            case ContactActuator.PushButton:
                dc.DrawLine(linkPen, new Point(px - 16.0, midY), new Point(bladeMidX, midY));
                dc.DrawLine(actPen, new Point(px - 16.0, midY - 6.5), new Point(px - 16.0, midY + 6.5));
                dc.DrawLine(actPen, new Point(px - 16.0, midY - 6.5), new Point(px - 13.0, midY - 6.5));
                dc.DrawLine(actPen, new Point(px - 16.0, midY + 6.5), new Point(px - 13.0, midY + 6.5));
                break;

            case ContactActuator.EmergencyStop:
                dc.DrawLine(linkPen, new Point(px - 14.0, midY), new Point(bladeMidX, midY));
                // Đầu nấm đỏ bán nguyệt chuẩn IEC E-Stop
                var esGeom = new StreamGeometry();
                using (var ctx = esGeom.Open())
                {
                    ctx.BeginFigure(new Point(px - 14.0, midY - 7.0), true, true);
                    ctx.ArcTo(new Point(px - 14.0, midY + 7.0), new Size(7.0, 7.0), 0, false, SweepDirection.Counterclockwise, true, false);
                }
                esGeom.Freeze();
                dc.DrawGeometry(Solid("#33EF4444"), Pen("#EF4444", 1.6), esGeom);
                break;

            case ContactActuator.ManualSwitch:
                dc.DrawLine(linkPen, new Point(px - 15.0, midY), new Point(bladeMidX, midY));
                dc.DrawLine(actPen, new Point(px - 18.0, midY - 5.0), new Point(px - 13.0, midY + 5.0));
                break;

            case ContactActuator.LimitRoller:
                dc.DrawLine(linkPen, new Point(px - 13.5, midY), new Point(bladeMidX, midY));
                dc.DrawEllipse(null, actPen, new Point(px - 16.5, midY), 3.3, 3.3);
                break;

            case ContactActuator.TimerOnDelay:
                // Dù/vòm định thời ON-Delay chuẩn IEC 60617: vòm cong hướng sang phải (về phía đóng)
                dc.DrawLine(Pen(strokeHex, 1.3), new Point(px - 12.5, midY), new Point(bladeMidX, midY));
                var onArc = new StreamGeometry();
                using (var ctx = onArc.Open())
                {
                    ctx.BeginFigure(new Point(px - 15.5, midY - 6.5), false, false);
                    ctx.ArcTo(new Point(px - 15.5, midY + 6.5), new Size(7.5, 7.5), 0, false, SweepDirection.Clockwise, true, false);
                }
                onArc.Freeze();
                dc.DrawGeometry(null, actPen, onArc);
                break;

            case ContactActuator.TimerOffDelay:
                // Dù/vòm định thời OFF-Delay chuẩn IEC 60617: vòm cong ngược sang trái
                dc.DrawLine(Pen(strokeHex, 1.3), new Point(px - 16.0, midY), new Point(bladeMidX, midY));
                var offArc = new StreamGeometry();
                using (var ctx = offArc.Open())
                {
                    ctx.BeginFigure(new Point(px - 12.5, midY - 6.5), false, false);
                    ctx.ArcTo(new Point(px - 12.5, midY + 6.5), new Size(7.5, 7.5), 0, false, SweepDirection.Counterclockwise, true, false);
                }
                offArc.Freeze();
                dc.DrawGeometry(null, actPen, offArc);
                break;

            case ContactActuator.ThermalBimetal:
                dc.DrawLine(linkPen, new Point(px - 14.0, midY), new Point(bladeMidX, midY));
                var thGeom = new StreamGeometry();
                using (var ctx = thGeom.Open())
                {
                    ctx.BeginFigure(new Point(px - 18.0, midY - 6.5), false, false);
                    ctx.LineTo(new Point(px - 18.0, midY - 2.5), true, false);
                    ctx.LineTo(new Point(px - 14.0, midY - 2.5), true, false);
                    ctx.LineTo(new Point(px - 14.0, midY + 2.5), true, false);
                    ctx.LineTo(new Point(px - 18.0, midY + 2.5), true, false);
                    ctx.LineTo(new Point(px - 18.0, midY + 6.5), true, false);
                }
                thGeom.Freeze();
                dc.DrawGeometry(null, actPen, thGeom);
                break;

            case ContactActuator.SensorDiamond:
                dc.DrawLine(linkPen, new Point(px - 12.0, midY), new Point(bladeMidX, midY));
                var diam = new StreamGeometry();
                using (var ctx = diam.Open())
                {
                    ctx.BeginFigure(new Point(px - 16.0, midY - 5.5), false, true);
                    ctx.LineTo(new Point(px - 11.5, midY), true, false);
                    ctx.LineTo(new Point(px - 16.0, midY + 5.5), true, false);
                    ctx.LineTo(new Point(px - 20.5, midY), true, false);
                }
                diam.Freeze();
                dc.DrawGeometry(null, actPen, diam);
                break;
        }
    }

    private static void DrawSwitch2WayIec(DrawingContext dc, double x, double y, double h, SwitchComponent? sw, string inkHex, string activeHex, bool isSimulating)
    {
        bool to2 = sw is { Position: 2 };
        Pen p = Pen(isSimulating ? activeHex : inkHex, 1.9);
        Pen idleP = Pen(inkHex, 1.8);

        Point pCom = new(x + 20, y + 18);
        Point p1 = new(x + 20, y + 42);
        Point p2 = new(x + 40, y + 42);

        dc.DrawLine(idleP, new Point(x + 20, y), pCom);
        dc.DrawLine(idleP, p1, new Point(x + 20, y + h));
        dc.DrawLine(idleP, p2, new Point(x + 40, y + h));

        dc.DrawLine(p, pCom, to2 ? p2 : p1);
        dc.DrawEllipse(Solid(inkHex), null, pCom, 2.3, 2.3);
        dc.DrawEllipse(Solid(to2 ? inkHex : activeHex), null, p1, 2.1, 2.1);
        dc.DrawEllipse(Solid(to2 ? activeHex : inkHex), null, p2, 2.1, 2.1);
    }

    private enum CoilKind { Standard, TimerOnDelay, TimerOffDelay }

    private static void DrawCoilIec(DrawingContext dc, double x, double y, double w, double h, CoilKind kind, bool energized, string inkHex, CanvasThemeColors theme)
    {
        double cx = x + w / 2.0;
        double topY = y + 19.0;
        double botY = y + 41.0;

        string borderHex = energized ? ThemeTokenCatalog.GetChromeTokens(theme.IsDark)["AccentGreenBrush"] : inkHex;
        Pen p = Pen(borderHex, energized ? 2.1 : 1.8);

        dc.DrawLine(p, new Point(cx, y), new Point(cx, topY));
        dc.DrawLine(p, new Point(cx, botY), new Point(cx, y + h));

        Rect box = new(cx - 15.0, topY, 30.0, botY - topY);
        if (energized)
            dc.DrawRectangle(Solid(AddAlpha(borderHex, theme.IsDark ? "33" : "2E")), p, box);
        else
            dc.DrawRectangle(null, p, box);

        if (kind == CoilKind.TimerOnDelay)
        {
            // Khối vuông dấu X bên trái chuẩn IEC 60617 cho cuộn hút ON-Delay
            Rect sub = new(box.Left, box.Top, 9.0, box.Height);
            dc.DrawRectangle(null, p, sub);
            dc.DrawLine(Pen(borderHex, 1.3), new Point(sub.Left, sub.Top), new Point(sub.Right, sub.Bottom));
            dc.DrawLine(Pen(borderHex, 1.3), new Point(sub.Right, sub.Top), new Point(sub.Left, sub.Bottom));
        }
        else if (kind == CoilKind.TimerOffDelay)
        {
            // Khối vuông tô đặc bên trái chuẩn IEC 60617 cho cuộn hút OFF-Delay
            Rect sub = new(box.Left, box.Top, 9.0, box.Height);
            dc.DrawRectangle(Solid(borderHex), p, sub);
        }
    }

    private static void DrawLampIec(DrawingContext dc, double x, double y, double w, double h, SchematicSymbol sym, ElectricalComponent? linked, bool lit, string inkHex, CanvasThemeColors theme)
    {
        double cx = x + w / 2.0;
        double cy = y + h / 2.0;
        const double r = 13.0;

        string glowColor = "#FACC15";
        if (linked is PilotLightComponent pl)
        {
            glowColor = pl.LightColor switch
            {
                PilotLightColor.Green => "#22C55E",
                PilotLightColor.Red => "#EF4444",
                PilotLightColor.Yellow => "#FACC15",
                PilotLightColor.Blue => "#3B82F6",
                _ => "#F8FAFC"
            };
        }

        Pen p = Pen(lit ? glowColor : inkHex, 1.85);
        dc.DrawLine(p, new Point(cx, y), new Point(cx, cy - r));
        dc.DrawLine(p, new Point(cx, cy + r), new Point(cx, y + h));

        if (lit)
        {
            dc.DrawEllipse(Glow(AddAlpha(glowColor, "AA"), AddAlpha(glowColor, "00")), null, new Point(cx, cy), r + 11, r + 11);
            dc.DrawEllipse(Solid(AddAlpha(glowColor, theme.IsDark ? "66" : "88")), p, new Point(cx, cy), r, r);
        }
        else
        {
            dc.DrawEllipse(null, p, new Point(cx, cy), r, r);
        }

        double d = r * 0.707;
        dc.DrawLine(p, new Point(cx - d, cy - d), new Point(cx + d, cy + d));
        dc.DrawLine(p, new Point(cx + d, cy - d), new Point(cx - d, cy + d));
    }

    private static void DrawVoltmeterIec(DrawingContext dc, double x, double y, double w, double h, VoltmeterComponent? vm, bool active, string inkHex, CanvasThemeColors theme, double dpiScale)
    {
        double cx = x + w / 2.0;
        double cy = y + h / 2.0;
        const double r = 13.5;

        string col = active ? ThemeTokenCatalog.GetChromeTokens(theme.IsDark)["AccentBlueBrush"] : inkHex;
        Pen p = Pen(col, 1.85);
        dc.DrawLine(p, new Point(cx, y), new Point(cx, cy - r));
        dc.DrawLine(p, new Point(cx, cy + r), new Point(cx, y + h));
        dc.DrawEllipse(active ? Solid(AddAlpha(col, theme.IsDark ? "22" : "24")) : null, p, new Point(cx, cy), r, r);

        var ft = Text("V", 12.0, TagTypeface, Solid(col), dpiScale);
        dc.DrawText(ft, new Point(cx - ft.Width / 2.0, cy - ft.Height / 2.0));
    }

    private static void DrawMotor1PIec(DrawingContext dc, double x, double y, double w, double h, bool running, string inkHex, CanvasThemeColors theme, double dpiScale)
    {
        double cx = x + w / 2.0;
        double cy = y + 36.0;
        const double r = 21.0;

        string col = running ? ThemeTokenCatalog.GetChromeTokens(theme.IsDark)["AccentGreenBrush"] : inkHex;
        Pen p = Pen(col, 1.9);

        dc.DrawLine(p, new Point(x + 20, y), new Point(x + 20, cy - 12));
        dc.DrawLine(p, new Point(x + 60, y), new Point(x + 60, cy - 12));

        if (running)
            dc.DrawEllipse(Solid(AddAlpha(col, theme.IsDark ? "28" : "24")), p, new Point(cx, cy), r, r);
        else
            dc.DrawEllipse(null, p, new Point(cx, cy), r, r);

        var mFt = Text("M", 12.5, TagTypeface, Solid(col), dpiScale);
        var subFt = Text("1~", 8.5, PinTypeface, Solid(col), dpiScale);
        dc.DrawText(mFt, new Point(cx - mFt.Width / 2.0, cy - mFt.Height / 2.0 - 4.5));
        dc.DrawText(subFt, new Point(cx - subFt.Width / 2.0, cy + 3.0));
    }

    private static void DrawMotor3PIec(DrawingContext dc, double x, double y, double w, double h, bool sixPin, Motor3PhaseBaseComponent? motor, bool running, string inkHex, CanvasThemeColors theme, double dpiScale)
    {
        double cx = x + w / 2.0;
        double cy = y + h / 2.0;
        const double r = 24.0;

        string col = running ? ThemeTokenCatalog.GetChromeTokens(theme.IsDark)["AccentGreenBrush"] : inkHex;
        Pen p = Pen(col, 1.9);

        // 3 đầu dây trên U1, V1, W1
        dc.DrawLine(p, new Point(x + 20, y), new Point(x + 20, cy - 14));
        dc.DrawLine(p, new Point(x + 20, cy - 14), new Point(cx - 14, cy - 14));
        dc.DrawLine(p, new Point(x + 60, y), new Point(x + 60, cy - r));
        dc.DrawLine(p, new Point(x + 100, y), new Point(x + 100, cy - 14));
        dc.DrawLine(p, new Point(x + 100, cy - 14), new Point(cx + 14, cy - 14));

        // 3 đầu dây dưới U2, V2, W2 (cho động cơ 6 đầu dây Sao-Tam giác)
        if (sixPin)
        {
            dc.DrawLine(p, new Point(x + 20, y + h), new Point(x + 20, cy + 14));
            dc.DrawLine(p, new Point(x + 20, cy + 14), new Point(cx - 14, cy + 14));
            dc.DrawLine(p, new Point(x + 60, y + h), new Point(x + 60, cy + r));
            dc.DrawLine(p, new Point(x + 100, y + h), new Point(x + 100, cy + 14));
            dc.DrawLine(p, new Point(x + 100, cy + 14), new Point(cx + 14, cy + 14));
        }

        // Chân tiếp địa PE bên phải
        dc.DrawLine(Pen("#22C55E", 1.7), new Point(cx + r, cy), new Point(x + w, cy));

        if (running)
        {
            dc.DrawEllipse(Glow(AddAlpha(col, "55"), AddAlpha(col, "00")), null, new Point(cx, cy), r + 10, r + 10);
            dc.DrawEllipse(Solid(AddAlpha(col, theme.IsDark ? "28" : "24")), p, new Point(cx, cy), r, r);
        }
        else
        {
            dc.DrawEllipse(null, p, new Point(cx, cy), r, r);
        }

        var mFt = Text("M", 13.5, TagTypeface, Solid(col), dpiScale);
        string sub = running && motor is not null
            ? (motor.RotationDirection > 0 ? "3~ ↻" : "3~ ↺")
            : "3~";
        var subFt = Text(sub, 9.0, TagTypeface, Solid(col), dpiScale);
        dc.DrawText(mFt, new Point(cx - mFt.Width / 2.0, cy - mFt.Height / 2.0 - 5.0));
        dc.DrawText(subFt, new Point(cx - subFt.Width / 2.0, cy + 3.5));
    }
}
