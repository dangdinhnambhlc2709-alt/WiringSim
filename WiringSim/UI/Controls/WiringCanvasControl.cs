using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using WiringSim.Models;
using WiringSim.Models.Components.Control;
using WiringSim.Models.Components.Loads;
using WiringSim.Models.Components.Sources;
using WiringSim.Models.Enums;
using WiringSim.Simulation;
using WiringSim.UI.Helpers;
using WiringSim.UI.Services;
using ThemeTokenCatalog = WiringSim.Core.Services.ThemeTokenCatalog;

namespace WiringSim.UI.Controls;

/// <summary>
/// LỚP 1: UI / CANVAS LAYER (v3.0)
/// - Bóng mờ xem trước bán trong suốt (Visual Drag Ghost) bắt dính theo lưới khi kéo thiết bị từ Thư viện.
/// - Chế độ Dây: Đường cong (Catmull-Rom Spline) giữ nguyên hình dạng cong mượt cho MỌI dây (kể cả khi bấm chọn chỉnh sửa!),
///   hiển thị chấm tròn tại Waypoints và chấm [+] tại đúng trung điểm t=0.5 trên từng nhịp cong.
/// - Đồng bộ 100% Theme Sáng/Tối (ThemeManager) &amp; Đa ngôn ngữ (LocalizationManager).
/// - Hỗ trợ tương tác Công tắc hành trình, 4 Cảm biến công nghiệp, kim đồng hồ Analog 60 FPS và Undo/Redo snapshot.
/// </summary>
public sealed class WiringCanvasControl : FrameworkElement
{
    public const double GridStep = 20.0;
    private const double MinZoom = 0.35;
    private const double MaxZoom = 2.80;
    private const double TerminalHitRadius = 11.5;
    private const double HandleHitRadius = 9.5;

    private sealed record CachedWireGeometry(
        int RouteVersion,
        int JumpsVersion,
        WireRoutingStyle Style,
        int BundleSlot,
        bool IsDark,
        StreamGeometry Geometry,
        Rect Bounds);

    private sealed record CachedCurveSpans(
        string WireId,
        int RouteVersion,
        int BundleSlot,
        TerminalSide StartSide,
        TerminalSide EndSide,
        Point StartPos,
        Point EndPos,
        IReadOnlyList<CubicBezierSpan> Spans);

    private readonly List<ElectricalComponent> _components = new();
    private readonly List<WireModel> _wires = new();
    private readonly List<ComponentHitZone> _hitZones = new();
    private readonly Dictionary<WireModel, CachedWireGeometry> _wireGeometryCache = new();
    private readonly Dictionary<string, CachedCurveSpans> _curvedSpanCache = new(StringComparer.Ordinal);
    private readonly List<WireModel> _wireCachePruneScratch = new();
    private readonly List<string> _curvedSpanPruneScratch = new();
    private readonly List<ComponentHitZone> _ghostHitZonesScratch = new(8);
    private WireTopologyAnalysis _topology = new();
    private int _topologyVersion = 1;
    private bool _topologyDirty;
    private bool _dragComponentMoved;
    private bool _isActivelyAnimating;
    private bool _visualDirty = true;
    private int _lastDiscreteSimVisualHash;

    private readonly Stopwatch _animWatch = Stopwatch.StartNew();
    private double _lastAnimSeconds;
    private double _dashPhase;
    private double _faultPulsePhase;

    public double ZoomScale { get; private set; } = 1.0;
    public Vector PanOffset { get; private set; } = new(40, 20);

    public AppMode CurrentMode { get; private set; } = AppMode.Design;
    public WireColorPreset ActiveWireColor { get; set; } = WireColorPreset.Red_L1_DCPlus;
    public double ActiveWireStrokeWidth { get; set; } = WireModel.DefaultControlStrokeWidth;
    public WireRoutingStyle RoutingStyle { get; private set; } = WireRoutingStyle.Orthogonal;
    public bool SnapToGridEnabled { get; set; } = true;

    private ElectricalComponent? _selectedComponent;
    private ElectricalComponent? _hoveredComponent;
    private ElectricalComponent? _draggingComponent;
    private Vector _dragComponentOffset;

    // Bóng mờ xem trước bán trong suốt (Drag Ghost Preview) khi kéo từ Palette
    private ElectricalComponent? _dragGhostComponent;
    private string? _dragGhostTypeKey;

    private Terminal? _hoveredTerminal;
    private Terminal? _wireStartTerminal;
    private readonly List<Point> _draftWaypoints = new();
    private bool? _draftHorizontalFirst;

    private WireModel? _selectedWire;
    private WireModel? _hoveredWire;
    private int _draggingWaypointIndex = -1;
    private int _draggingParallelSegmentIndex = -1;
    private bool _draggingSegmentHorizontal;

    private Point _currentCanvasMousePos;
    private bool _isPanning;
    private Point _panStartScreenPoint;
    private Vector _panStartOffset;

    private PushButtonComponent? _heldPushButton;
    private IlluminatedPushButtonComponent? _heldIllumPushButton;
    private LimitSwitchComponent? _heldLimitSwitch;
    private MicroSwitchComponent? _heldMicroSwitch;
    private IndustrialSensorComponent? _heldSensor;
    private CylinderReedSwitchComponent? _heldReedSwitch;
    private RotaryTimerAh3Component? _draggingAh3Dial;
    private ShortCircuitFaultInfo? _activeFault;

    // Trạng thái bắt dính & tách dây tạo điểm rẽ nhánh T-Junction
    private WireModel? _hoveredBranchWire;
    private Point? _hoveredBranchSnapPoint;
    private int _hoveredBranchSplitIndex;
    private WireJunctionComponent? _pendingCreatedJunction;
    private WireModel? _pendingWireDragBranchSource;
    private Point _pendingWireDragStartCanvasPt;

    public event Action<string>? StatusMessageChanged;
    public event Action<double>? ZoomChanged;
    public event Action? UserInteractedInSimulation;
    public event Action? CircuitModified;
    public event Action? SelectionChanged;
    public event Action<VfdComponent>? OpenVfdKeypadRequested;
    public event Action<PlcControllerComponent, bool>? OpenPlcLadderRequested;

    public IReadOnlyList<ElectricalComponent> Components => _components;
    public IReadOnlyList<WireModel> Wires => _wires;
    public ElectricalComponent? SelectedComponent => _selectedComponent;
    public bool HasSelection => _selectedComponent is not null || _selectedWire is not null;

    // Trạng thái Soi chéo (Cross-Probing) và Highlight lỗi Netlist Check từ cửa sổ Mạch nguyên lý
    private string? _crossProbedComponentId;
    private NetlistIssueItem? _highlightedNetlistIssue;

    public void SetCrossProbeHighlight(string? componentId)
    {
        if (string.Equals(_crossProbedComponentId, componentId, StringComparison.OrdinalIgnoreCase))
            return;
        _crossProbedComponentId = componentId;
        _visualDirty = true;
        InvalidateVisual();
    }

    public void SetNetlistIssueHighlight(NetlistIssueItem? issue)
    {
        _highlightedNetlistIssue = issue;
        _visualDirty = true;
        InvalidateVisual();
    }

    private static readonly Typeface TooltipTypeface = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Medium, FontStretches.Normal);
    private static readonly Typeface PlusTypeface = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    private static readonly Typeface ShortCircuitBoltTypeface = new("Segoe UI Symbol");
    private static readonly Typeface ShortCircuitTagTypeface = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    private static readonly DashStyle DraftWireDashStyle = CreateFrozenDraftDashStyle();
    private static readonly Pen WireHitTestPen = CreateFrozenHitPen();
    private static readonly Pen GhostOutlinePen = CreateFrozenDashPen("#38BDF8", 1.8, DashStyles.Dash);
    private static readonly Pen MissingConnDashPen = CreateFrozenDashPen("#EF4444", 2.4, DashStyles.Dash);

    private static readonly Dictionary<(string Hex, int ThicknessTenths), Pen> DraftDashPenCache = new();
    private static readonly Dictionary<(int ThicknessTenths, int PhaseStep), Pen> FlowDashPenCache = new();
    private static readonly Dictionary<(int ThicknessTenths, int PhaseStep), Pen> FaultDashPenCache = new();
    private static readonly Dictionary<(int ThicknessTenths, byte AlphaBucket), Pen> FaultGlowPenCache = new();
    private static readonly Dictionary<(bool IsDark, bool ShowMinor), DrawingBrush> GridBrushCache = new();

    private static DashStyle CreateFrozenDraftDashStyle()
    {
        var ds = new DashStyle([4.0, 3.0], 0.0);
        ds.Freeze();
        return ds;
    }

    private static Pen GetCachedDraftDashPen(string brightHex, double thickness)
    {
        int thickTenths = (int)Math.Round(thickness * 10.0);
        var key = (brightHex, thickTenths);
        if (DraftDashPenCache.TryGetValue(key, out var cached))
            return cached;

        var p = new Pen(ComponentRenderer.CreateSolid(brightHex), thickTenths / 10.0)
        {
            DashStyle = DraftWireDashStyle,
            DashCap = PenLineCap.Round
        };
        p.Freeze();
        DraftDashPenCache[key] = p;
        return p;
    }

    private static Pen CreateFrozenHitPen()
    {
        var p = new Pen(Brushes.Black, 13.0)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        p.Freeze();
        return p;
    }

    private static Pen CreateFrozenDashPen(string hex, double thickness, DashStyle dash)
    {
        var p = new Pen(ComponentRenderer.CreateSolid(hex), thickness)
        {
            DashStyle = dash,
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        p.Freeze();
        return p;
    }

    private static Pen GetCachedFlowDashPen(double thickness, double dashPhase)
    {
        const double period = 9.0; // [4.0, 5.0]
        double wrapped = ((dashPhase % period) + period) % period;
        int phaseStep = (int)Math.Floor(wrapped * 4.0) % 36;
        int thickTenths = (int)Math.Round(thickness * 10.0);
        var key = (thickTenths, phaseStep);
        if (FlowDashPenCache.TryGetValue(key, out var cached))
            return cached;

        var p = new Pen(ComponentRenderer.CreateSolid("#FFFFFF"), thickTenths / 10.0)
        {
            DashStyle = new DashStyle([4.0, 5.0], phaseStep * 0.25),
            DashCap = PenLineCap.Round
        };
        p.Freeze();
        FlowDashPenCache[key] = p;
        return p;
    }

    private static Pen GetCachedFaultDashPen(double thickness, double dashPhase)
    {
        const double period = 6.0; // [3.0, 3.0]
        double wrapped = ((dashPhase % period) + period) % period;
        int phaseStep = (int)Math.Floor(wrapped * 4.0) % 24;
        int thickTenths = (int)Math.Round(thickness * 10.0);
        var key = (thickTenths, phaseStep);
        if (FaultDashPenCache.TryGetValue(key, out var cached))
            return cached;

        var p = new Pen(ComponentRenderer.CreateSolid("#FEF2F2"), thickTenths / 10.0)
        {
            DashStyle = new DashStyle([3.0, 3.0], phaseStep * 0.25)
        };
        p.Freeze();
        FaultDashPenCache[key] = p;
        return p;
    }

    private static Pen GetCachedFaultGlowPen(double thickness, double pulsePhase)
    {
        double pulse = 0.55 + 0.45 * Math.Sin(pulsePhase * 2.0);
        byte alpha = (byte)(((int)(160 * pulse + 60) / 4) * 4);
        int thickTenths = (int)Math.Round(thickness * 10.0);
        var key = (thickTenths, alpha);
        if (FaultGlowPenCache.TryGetValue(key, out var cached))
            return cached;

        var brush = new SolidColorBrush(Color.FromArgb(alpha, 239, 68, 68));
        brush.Freeze();
        var p = new Pen(brush, thickTenths / 10.0)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        p.Freeze();
        FaultGlowPenCache[key] = p;
        return p;
    }

    private static DrawingBrush GetCachedGridBrush(CanvasThemeColors theme, bool showMinor)
    {
        var key = (theme.IsDark, showMinor);
        if (GridBrushCache.TryGetValue(key, out var cached))
            return cached;

        double tile = GridStep * 5.0; // 100 canvas units
        Brush minorBrush = ComponentRenderer.CreateSolid(theme.GridDotHex);
        Brush majorBrush = ComponentRenderer.CreateSolid(theme.MajorGridDotHex);

        var group = new DrawingGroup();
        using (var gdc = group.Open())
        {
            // Dịch tâm tile để chấm major tại (0,0) nằm trọn trong [-10, 90) x [-10, 90), không bị cắt mép
            gdc.DrawEllipse(majorBrush, null, new Point(0, 0), 1.7, 1.7);
            if (showMinor)
            {
                for (int ix = 0; ix < 5; ix++)
                {
                    for (int iy = 0; iy < 5; iy++)
                    {
                        if (ix == 0 && iy == 0) continue;
                        gdc.DrawEllipse(minorBrush, null, new Point(ix * GridStep, iy * GridStep), 1.05, 1.05);
                    }
                }
            }
        }
        group.Freeze();

        var brush = new DrawingBrush(group)
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(-10.0, -10.0, tile, tile),
            ViewportUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect(-10.0, -10.0, tile, tile),
            ViewboxUnits = BrushMappingMode.Absolute,
            Stretch = Stretch.None
        };
        brush.Freeze();
        GridBrushCache[key] = brush;
        return brush;
    }

    public WiringCanvasControl()
    {
        Focusable = true;
        ClipToBounds = true;
        AllowDrop = true;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;

        Loaded += (_, _) =>
        {
            _lastAnimSeconds = _animWatch.Elapsed.TotalSeconds;
            CompositionTarget.Rendering += OnCompositionRendering;
            ThemeManager.ThemeChanged += OnCanvasThemeChanged;
        };
        Unloaded += (_, _) =>
        {
            _isActivelyAnimating = false;
            CompositionTarget.Rendering -= OnCompositionRendering;
            ThemeManager.ThemeChanged -= OnCanvasThemeChanged;
        };
    }

    private void OnCanvasThemeChanged()
    {
        _wireGeometryCache.Clear();
        _curvedSpanCache.Clear();
        _visualDirty = true;
        InvalidateVisual();
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        ComponentRenderer.ClearFormattedTextCache();
        _visualDirty = true;
        InvalidateVisual();
    }

    private void OnCompositionRendering(object? sender, EventArgs e)
    {
        double now = _animWatch.Elapsed.TotalSeconds;
        double dt = Math.Clamp(now - _lastAnimSeconds, 0.0, 0.08);
        _lastAnimSeconds = now;

        if (CurrentMode != AppMode.Simulation)
        {
            _isActivelyAnimating = false;
            return;
        }

        bool needsRedraw = _activeFault is not null;

        if (!needsRedraw)
        {
            for (int i = 0; i < _wires.Count; i++)
            {
                var w = _wires[i];
                if (w.HasCurrentFlow || w.IsShortCircuitPath)
                {
                    needsRedraw = true;
                    break;
                }
            }
        }

        for (int i = 0; i < _components.Count; i++)
        {
            var comp = _components[i];
            switch (comp)
            {
                case Motor1PhaseComponent m1:
                {
                    double prevAngle = m1.RotorAngle;
                    m1.UpdateVisualAnimation(dt, isSimulating: true);
                    if (m1.IsRunning || m1.CurrentRpmRatio > 0.005 || Math.Abs(m1.RotorAngle - prevAngle) > 0.001)
                        needsRedraw = true;
                    break;
                }
                case Motor3PhaseBaseComponent m3:
                {
                    double prevAngle = m3.RotorAngle;
                    m3.UpdateVisualAnimation(dt, isSimulating: true);
                    if ((m3.RotationDirection != 0 && !m3.IsPhaseLost) || Math.Abs(m3.CurrentAngularVelocity) > 0.5 || Math.Abs(m3.RotorAngle - prevAngle) > 0.001)
                        needsRedraw = true;
                    break;
                }
                case VoltmeterComponent vm:
                {
                    double prevNeedle = vm.NeedleRatio;
                    vm.UpdateVisualAnimation(dt, isSimulating: true);
                    if (Math.Abs(vm.NeedleRatio - prevNeedle) > 0.0005)
                        needsRedraw = true;
                    break;
                }
                case AmmeterComponent am:
                {
                    double prevNeedle = am.NeedleRatio;
                    am.UpdateVisualAnimation(dt, isSimulating: true);
                    if (Math.Abs(am.NeedleRatio - prevNeedle) > 0.0005)
                        needsRedraw = true;
                    break;
                }
                case PlcControllerComponent plc:
                {
                    bool blinking = plc.IsDownloading || plc.HasOutputShortFault || plc.HasCompileError || plc.CpuState == PlcCpuState.Error;
                    int prevHalfCycle = (int)Math.Floor(plc.LedBlinkPhase);
                    plc.UpdateVisualAnimation(dt, isSimulating: true);
                    if (blinking && (int)Math.Floor(plc.LedBlinkPhase) != prevHalfCycle)
                        needsRedraw = true;
                    break;
                }
                case TimerOnDelayComponent tm:
                    tm.UpdateVisualAnimation(dt, isSimulating: true);
                    if (tm.IsCountingActive)
                        needsRedraw = true;
                    break;
                case RotaryTimerAh3Component ah3:
                    ah3.UpdateVisualAnimation(dt, isSimulating: true);
                    if (ah3.IsCoilEnergized && !ah3.IsTimeUp)
                        needsRedraw = true;
                    break;
                case VfdComponent vfd:
                    vfd.UpdateVisualAnimation(dt, isSimulating: true);
                    if (vfd.IsRunning)
                        needsRedraw = true;
                    break;
                default:
                    comp.UpdateVisualAnimation(dt, isSimulating: true);
                    break;
            }
        }

        bool wasActivelyAnimating = _isActivelyAnimating;
        _isActivelyAnimating = needsRedraw;
        if (needsRedraw)
        {
            _dashPhase = (_dashPhase - dt * 28.0) % 1000.0;
            _faultPulsePhase = (_faultPulsePhase + dt * 5.5) % (Math.PI * 2.0);
            InvalidateVisual();
        }
        else if (wasActivelyAnimating)
        {
            // Vẽ lại khung hình cuối cùng khi chuyển từ trạng thái đang chạy/dẫn dòng về trạng thái nghỉ
            _visualDirty = true;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Được MainWindow gọi sau mỗi nhịp mô phỏng (parity AvaloniaWiringCanvas.NotifySimulationTickCompleted):
    /// bỏ qua InvalidateVisual vô điều kiện 20 Hz khi mạch đứng yên hoặc khi nhịp animation 60-120 FPS đang tự vẽ;
    /// chỉ vẽ lại 1 khung khi có trạng thái rời rạc hoặc cờ bẩn hiển thị vừa thay đổi.
    /// </summary>
    public void NotifySimulationTickCompleted()
    {
        if (CurrentMode != AppMode.Simulation) return;

        int nextHash = ComputeDiscreteSimVisualHash();
        bool stateChanged = _visualDirty || nextHash != _lastDiscreteSimVisualHash;
        _lastDiscreteSimVisualHash = nextHash;
        _visualDirty = false;

        if (_isActivelyAnimating)
            return;

        if (stateChanged)
            InvalidateVisual();
    }

    private int ComputeDiscreteSimVisualHash()
    {
        unchecked
        {
            int h = _activeFault is not null ? 17 : 1;
            h = (h * 31) + ((int)CurrentMode << 1) + (_isActivelyAnimating ? 1 : 0);

            for (int i = 0; i < _wires.Count; i++)
            {
                var w = _wires[i];
                int bits = (w.IsEnergized ? 1 : 0) | (w.HasCurrentFlow ? 2 : 0) | (w.IsShortCircuitPath ? 4 : 0);
                h = (h * 31) + bits;
            }

            for (int i = 0; i < _components.Count; i++)
            {
                var c = _components[i];
                h = (h * 31) + (c.IsBurnedOut ? 1 : 0);
                switch (c)
                {
                    case PlcControllerComponent plc:
                        h = (h * 31) + (plc.IsPowered ? 1 : 0) + ((int)plc.CpuState << 2)
                            + (plc.HasOutputShortFault ? 32 : 0) + (plc.HasCompileError ? 64 : 0) + (plc.IsDownloading ? 128 : 0);
                        for (int k = 0; k < plc.Runtime.Di.Length; k++)
                            if (plc.Runtime.Di[k]) h = (h * 31) + (k + 101);
                        for (int k = 0; k < plc.Runtime.Dq.Length; k++)
                            if (plc.Runtime.Dq[k]) h = (h * 31) + (k + 201);
                        break;
                    case ContactorComponent cont:
                        h = (h * 31) + (cont.IsCoilEnergized ? 7 : 3) + ((int)cont.SupplyStatus << 4);
                        break;
                    case IntermediateRelayComponent relay:
                        h = (h * 31) + (relay.IsCoilEnergized ? 9 : 3) + ((int)relay.SupplyStatus << 4);
                        break;
                    case TimerOnDelayComponent tm:
                        h = (h * 31) + (tm.IsCoilEnergized ? 1 : 0) + (tm.IsTimedOut ? 2 : 0) + (tm.IsStarActive ? 4 : 0)
                            + (tm.IsDeltaActive ? 8 : 0) + ((int)tm.SupplyStatus << 4) + (int)Math.Round(tm.RemainingSeconds * 10);
                        break;
                    case RotaryTimerAh3Component ah3:
                        h = (h * 31) + (ah3.IsCoilEnergized ? 1 : 0) + (ah3.IsTimeUp ? 2 : 0)
                            + ((int)ah3.SupplyStatus << 4) + (int)Math.Round(ah3.RemainingSeconds * 10)
                            + (int)Math.Round(ah3.DelaySeconds * 10);
                        break;
                    case PilotLightComponent lamp:
                        h = (h * 31) + (lamp.IsLit ? 11 : 5) + ((int)lamp.SupplyStatus << 4);
                        break;
                    case ResidentialLampComponent resLamp:
                        h = (h * 31) + (resLamp.IsLit ? 13 : 5) + ((int)resLamp.SupplyStatus << 4);
                        break;
                    case IlluminatedPushButtonComponent ipb:
                        h = (h * 31) + (ipb.IsLit ? 1 : 0) + (ipb.IsPressed ? 2 : 0) + ((int)ipb.SupplyStatus << 4);
                        break;
                    case FuseComponent fuse:
                        h = (h * 31) + (fuse.IsBlown ? 23 : 7);
                        break;
                    case ICircuitBreaker cb:
                        h = (h * 31) + (cb.IsOn ? 1 : 0) + (cb.IsTripped ? 2 : 0);
                        break;
                    case ThermalOverloadRelayComponent tr:
                        h = (h * 31) + (tr.IsTripped ? 19 : 7) + (int)Math.Round(tr.ThermalLoadRatio * 100) + (int)Math.Round(tr.MeasuredCurrentAmps * 10);
                        break;
                    case VfdComponent vfd:
                        h = (h * 31) + (vfd.IsPowered ? 1 : 0) + (vfd.IsRunning ? 2 : 0) + (vfd.HasFault ? 4 : 0)
                            + ((int)vfd.P01_RunSource << 4) + ((int)vfd.P02_FreqSource << 7)
                            + (int)Math.Round(vfd.CurrentSignedFreqHz * 10)
                            + (int)Math.Round(vfd.ComputeTargetFrequencyHz() * 10)
                            + (int)Math.Round(vfd.OutputCurrentAmps * 10);
                        break;
                    case VoltmeterComponent vm:
                        h = (h * 31) + (vm.IsOverRange ? 1 : 0) + (int)Math.Round(vm.MeasuredVoltage * 10);
                        break;
                    case AmmeterComponent am:
                        h = (h * 31) + (am.IsOverRange ? 1 : 0) + (int)Math.Round(am.DisplayedAmps * 10);
                        break;
                    case CurrentTransformerComponent ct:
                        h = (h * 31) + (int)Math.Round(ct.PrimaryCurrentAmps * 10) + ((int)Math.Round(ct.SecondaryCurrentAmps * 100) << 12);
                        break;
                    case IndustrialSensorComponent sensor:
                        h = (h * 31) + (sensor.IsPowered ? 1 : 0) + (sensor.IsOut1Closed ? 2 : 0) + (sensor.IsOut2Closed ? 4 : 0)
                            + (sensor.IsTargetDetected ? 8 : 0) + (sensor.IsReversePolarity ? 16 : 0) + (sensor.IsConductingNow ? 32 : 0);
                        break;
                    case MotorLinearTrackComponent mlt:
                        h = (h * 31) + (mlt.IsPhaseLost ? 1 : 0) + ((mlt.RotationDirection + 2) << 2)
                            + (mlt.IsLs1Actuated ? 16 : 0) + (mlt.IsLs2Actuated ? 32 : 0)
                            + (int)Math.Round(mlt.CarriagePosition * 100);
                        break;
                    case Motor3PhaseBaseComponent m3:
                        h = (h * 31) + (m3.IsPhaseLost ? 1 : 0) + ((m3.RotationDirection + 2) << 2)
                            + (m3.ConnectionModeLabel?.GetHashCode() ?? 0);
                        break;
                    case Motor1PhaseComponent m1:
                        h = (h * 31) + (m1.IsRunning ? 1 : 0) + (int)Math.Round(m1.CurrentRpmRatio * 100);
                        break;
                    case SwitchComponent sw:
                        h = (h * 31) + sw.Position;
                        break;
                    case PushButtonComponent pb:
                        h = (h * 31) + (pb.IsPressed ? 1 : 0);
                        break;
                    case EmergencyStopComponent es:
                        h = (h * 31) + (es.IsEngaged ? 1 : 0);
                        break;
                    case KnifeSwitchComponent knife:
                        h = (h * 31) + knife.Position;
                        break;
                    case CamSwitchComponent cam:
                        h = (h * 31) + cam.PositionIndex;
                        break;
                    case LimitSwitchComponent ls:
                        h = (h * 31) + (ls.IsActuated ? 1 : 0);
                        break;
                    case MicroSwitchComponent ms:
                        h = (h * 31) + (ms.IsActuated ? 1 : 0);
                        break;
                    case CylinderReedSwitchComponent reed:
                        h = (h * 31) + (reed.IsMagnetDetected ? 1 : 0);
                        break;
                    case ThermalSwitchComponent thermSw:
                        h = (h * 31) + (thermSw.IsOverheated ? 1 : 0);
                        break;
                    case FloatSwitchComponent floatSw:
                        h = (h * 31) + (floatSw.IsWaterFull ? 1 : 0);
                        break;
                    case DcSourceComponent dc:
                        h = (h * 31) + (int)Math.Round(dc.OutputVoltage * 10);
                        break;
                    case Ac3PhaseSourceComponent ac3:
                        h = (h * 31) + (ac3.IsL1Lost ? 1 : 0) + (ac3.IsL2Lost ? 2 : 0) + (ac3.IsL3Lost ? 4 : 0);
                        break;
                }
                if (c is ITwoWireSensorDevice twoWire && c is not IndustrialSensorComponent)
                {
                    h = (h * 31) + (twoWire.IsReversePolarity ? 1 : 0) + (twoWire.IsConductingNow ? 2 : 0) + (twoWire.IsDamaged ? 4 : 0);
                }
            }
            return h;
        }
    }

    // =========================================================================
    // QUẢN LÝ MẠCH, CHỌN / XÓA & ZOOM/PAN
    // =========================================================================

    private void AttachComponentHooks(ElectricalComponent comp)
    {
        comp.TerminalsChanged -= OnComponentTerminalsChanged;
        comp.TerminalsChanged += OnComponentTerminalsChanged;
    }

    private void DetachComponentHooks(ElectricalComponent comp)
    {
        comp.TerminalsChanged -= OnComponentTerminalsChanged;
    }

    private void OnComponentTerminalsChanged(ElectricalComponent comp)
    {
        _wires.RemoveAll(w =>
            (w.TerminalA.Owner == comp && !comp.Terminals.Contains(w.TerminalA)) ||
            (w.TerminalB.Owner == comp && !comp.Terminals.Contains(w.TerminalB)));

        if (_selectedWire is not null && !_wires.Contains(_selectedWire))
            SetSelection(null, null);

        RebuildWireRoutes();
        CircuitModified?.Invoke();
        InvalidateVisual();
    }

    private void SetSelection(ElectricalComponent? comp, WireModel? wire)
    {
        bool changed = _selectedComponent != comp || _selectedWire != wire;
        _selectedComponent = comp;
        _selectedWire = wire;
        if (changed)
        {
            _visualDirty = true;
            SelectionChanged?.Invoke();
        }
    }

    public void SetMode(AppMode mode)
    {
        CurrentMode = mode;
        _isActivelyAnimating = false;
        _visualDirty = true;
        CancelDraftWire();
        _dragGhostComponent = null;
        _dragGhostTypeKey = null;
        _draggingComponent = null;
        _draggingWaypointIndex = -1;
        _draggingParallelSegmentIndex = -1;
        ReleaseHeldControls();

        if (mode == AppMode.Design)
        {
            _activeFault = null;
        }
        else
        {
            SetSelection(null, null);
        }
        InvalidateVisual();
    }

    public void SetRoutingStyle(WireRoutingStyle style)
    {
        RoutingStyle = style;
        _wireGeometryCache.Clear();
        _curvedSpanCache.Clear();
        _visualDirty = true;
        RefreshWireTopology();
        InvalidateVisual();
    }

    public void SetFaultOverlay(ShortCircuitFaultInfo? fault)
    {
        if (ReferenceEquals(_activeFault, fault))
            return;
        _activeFault = fault;
        _visualDirty = true;
        InvalidateVisual();
    }

    public void LoadCircuit(IEnumerable<ElectricalComponent> components, IEnumerable<WireModel> wires, bool autoFit = false, bool raiseModified = true)
    {
        foreach (var old in _components) DetachComponentHooks(old);

        _components.Clear();
        _wires.Clear();
        _wireGeometryCache.Clear();
        _curvedSpanCache.Clear();
        _isActivelyAnimating = false;
        _visualDirty = true;
        CancelDraftWire();
        ReleaseHeldControls();
        _isPanning = false;
        _draggingComponent = null;
        _dragComponentMoved = false;
        _draggingWaypointIndex = -1;
        _draggingParallelSegmentIndex = -1;
        _draggingAh3Dial = null;
        _pendingWireDragBranchSource = null;
        SetSelection(null, null);
        _hoveredComponent = null;
        _hoveredTerminal = null;
        _hoveredWire = null;
        _activeFault = null;

        foreach (var comp in components)
        {
            AttachComponentHooks(comp);
            _components.Add(comp);
        }
        _wires.AddRange(wires);

        RebuildWireRoutes();
        if (autoFit) ResetOrFitView();
        if (raiseModified) CircuitModified?.Invoke();
        InvalidateVisual();
    }

    public void ClearAll(bool raiseModified = true)
    {
        foreach (var old in _components) DetachComponentHooks(old);
        _components.Clear();
        _wires.Clear();
        _wireGeometryCache.Clear();
        _curvedSpanCache.Clear();
        _isActivelyAnimating = false;
        _visualDirty = true;
        CancelDraftWire();
        ReleaseHeldControls();
        _isPanning = false;
        _draggingComponent = null;
        _dragComponentMoved = false;
        _draggingWaypointIndex = -1;
        _draggingParallelSegmentIndex = -1;
        _draggingAh3Dial = null;
        _pendingWireDragBranchSource = null;
        SetSelection(null, null);
        _hoveredComponent = null;
        _hoveredTerminal = null;
        _hoveredWire = null;
        _activeFault = null;
        _topology = new WireTopologyAnalysis();
        _topologyVersion++;
        _topologyDirty = false;
        if (raiseModified) CircuitModified?.Invoke();
        InvalidateVisual();
    }

    public void DeleteSelected()
    {
        if (CurrentMode != AppMode.Design) return;
        if (_selectedWire is not null) DeleteWire(_selectedWire);
        else if (_selectedComponent is not null) DeleteComponent(_selectedComponent);
    }

    public void AddComponentAtScreenPoint(string typeKey, Point screenPoint)
    {
        if (CurrentMode != AppMode.Design)
        {
            StatusMessageChanged?.Invoke(LocalizationManager.Get("Str.Status.LockedInSim"));
            return;
        }

        var comp = ComponentRegistry.Create(typeKey);
        Point canvasPt = ScreenToCanvas(screenPoint);
        double x = canvasPt.X - comp.Width / 2.0;
        double y = canvasPt.Y - comp.Height / 2.0;
        if (SnapToGridEnabled)
        {
            x = Snap(x);
            y = Snap(y);
        }

        comp.X = x;
        comp.Y = y;

        var desc = ComponentRegistry.FindDescriptor(typeKey);
        string prefix = desc?.DefaultTagPrefix ?? "D";
        int idx = 1;
        while (_components.Any(c => string.Equals(c.DisplayName, $"{prefix}{idx}", StringComparison.OrdinalIgnoreCase)))
            idx++;
        comp.DisplayName = $"{prefix}{idx}";

        AttachComponentHooks(comp);
        _components.Add(comp);
        SetSelection(comp, null);

        RebuildWireRoutes();
        CircuitModified?.Invoke();
        StatusMessageChanged?.Invoke(LocalizationManager.Format("Str.Status.AddedComp", comp.DisplayName, comp.X, comp.Y));
        InvalidateVisual();

        // Tự động mở trình lập trình Ladder ngay khi người dùng đặt khối PLC vào Canvas!
        if (comp is PlcControllerComponent plc)
        {
            OpenPlcLadderRequested?.Invoke(plc, false);
        }
    }

    public void DeleteComponent(ElectricalComponent comp)
    {
        if (CurrentMode != AppMode.Design) return;
        DetachComponentHooks(comp);
        _wires.RemoveAll(w => w.TerminalA.Owner == comp || w.TerminalB.Owner == comp);
        _components.Remove(comp);
        if (_selectedComponent == comp) SetSelection(null, null);
        if (_hoveredComponent == comp) _hoveredComponent = null;
        if (_selectedWire is not null && !_wires.Contains(_selectedWire)) SetSelection(null, null);

        RebuildWireRoutes();
        CleanupRedundantJunctions();
        CircuitModified?.Invoke();
        StatusMessageChanged?.Invoke(LocalizationManager.Format("Str.Status.DeletedComp", comp.DisplayName));
        InvalidateVisual();
    }

    public void DeleteWire(WireModel wire)
    {
        if (CurrentMode != AppMode.Design) return;
        _wires.Remove(wire);
        if (_selectedWire == wire) SetSelection(null, null);
        if (_hoveredWire == wire) _hoveredWire = null;

        CleanupRedundantJunctions();
        RebuildWireRoutes();
        CircuitModified?.Invoke();
        StatusMessageChanged?.Invoke(LocalizationManager.Format(
            "Str.Status.DeletedWire",
            $"{wire.TerminalA.Owner.DisplayName}:{wire.TerminalA.Name}",
            $"{wire.TerminalB.Owner.DisplayName}:{wire.TerminalB.Name}"));
        InvalidateVisual();
    }

    public void ZoomByStep(double factor)
    {
        Point center = new(ActualWidth > 0 ? ActualWidth / 2.0 : 500, ActualHeight > 0 ? ActualHeight / 2.0 : 350);
        ApplyZoomAtScreenPoint(ZoomScale * factor, center);
    }

    public void ResetOrFitView()
    {
        _visualDirty = true;
        if (_components.Count == 0 || ActualWidth < 50 || ActualHeight < 50)
        {
            ZoomScale = 1.0;
            PanOffset = new Vector(40, 20);
            ZoomChanged?.Invoke(ZoomScale);
            InvalidateVisual();
            return;
        }

        double minX = _components.Min(c => c.GetVisualBounds().Left) - 135;
        double minY = _components.Min(c => c.GetVisualBounds().Top) - 85;
        double maxX = _components.Max(c => c.GetVisualBounds().Right) + 70;
        double maxY = _components.Max(c => c.GetVisualBounds().Bottom) + 75;

        double contentW = Math.Max(200, maxX - minX);
        double contentH = Math.Max(200, maxY - minY);

        double scaleX = ActualWidth / contentW;
        double scaleY = ActualHeight / contentH;
        ZoomScale = Math.Clamp(Math.Min(scaleX, scaleY), 0.45, 1.15);

        PanOffset = new Vector(
            (ActualWidth - contentW * ZoomScale) / 2.0 - minX * ZoomScale,
            (ActualHeight - contentH * ZoomScale) / 2.0 - minY * ZoomScale + 14);

        ZoomChanged?.Invoke(ZoomScale);
        InvalidateVisual();
    }

    public void RebuildWireRoutes()
    {
        WireRouter.RouteAllWires(_wires, _components);
        RefreshWireTopology();
        PruneWireGeometryCache();
        _visualDirty = true;
    }

    private void RefreshWireTopology()
    {
        _topology = RoutingStyle == WireRoutingStyle.Orthogonal
            ? WireRouter.AnalyzeWireTopology(_wires, _components, RoutingStyle)
            : new WireTopologyAnalysis();
        _topologyVersion++;
        _topologyDirty = false;
        _visualDirty = true;
    }

    private void PruneWireGeometryCache()
    {
        if (_wireGeometryCache.Count > 0)
        {
            _wireCachePruneScratch.Clear();
            var liveSet = _wires.Count > 16 ? new HashSet<WireModel>(_wires) : null;
            foreach (var key in _wireGeometryCache.Keys)
            {
                bool exists = liveSet is not null ? liveSet.Contains(key) : _wires.Contains(key);
                if (!exists)
                    _wireCachePruneScratch.Add(key);
            }
            for (int i = 0; i < _wireCachePruneScratch.Count; i++)
                _wireGeometryCache.Remove(_wireCachePruneScratch[i]);
            _wireCachePruneScratch.Clear();
        }

        if (_curvedSpanCache.Count > 0)
        {
            _curvedSpanPruneScratch.Clear();
            HashSet<string>? liveIds = _wires.Count > 16 ? new HashSet<string>(_wires.Count, StringComparer.Ordinal) : null;
            if (liveIds is not null)
            {
                for (int i = 0; i < _wires.Count; i++)
                    liveIds.Add(_wires[i].Id);
            }

            foreach (var id in _curvedSpanCache.Keys)
            {
                bool exists = false;
                if (liveIds is not null)
                {
                    exists = liveIds.Contains(id);
                }
                else
                {
                    for (int i = 0; i < _wires.Count; i++)
                    {
                        if (string.Equals(_wires[i].Id, id, StringComparison.Ordinal))
                        {
                            exists = true;
                            break;
                        }
                    }
                }
                if (!exists)
                    _curvedSpanPruneScratch.Add(id);
            }
            for (int i = 0; i < _curvedSpanPruneScratch.Count; i++)
                _curvedSpanCache.Remove(_curvedSpanPruneScratch[i]);
            _curvedSpanPruneScratch.Clear();
        }
    }

    private IReadOnlyList<CubicBezierSpan> GetOrComputeCurvedSpans(WireModel wire, int wireIndex = -1)
    {
        if (wireIndex < 0)
            wireIndex = _wires.IndexOf(wire);
        int bundleSlot = wireIndex >= 0 ? (wireIndex % 5) : 0;
        TerminalSide startSide = wire.TerminalA.EffectiveSide;
        TerminalSide endSide = wire.TerminalB.EffectiveSide;
        Point startPos = new(wire.TerminalA.CanvasX, wire.TerminalA.CanvasY);
        Point endPos = new(wire.TerminalB.CanvasX, wire.TerminalB.CanvasY);

        if (_curvedSpanCache.TryGetValue(wire.Id, out var cached) &&
            cached.RouteVersion == wire.RouteVersion &&
            cached.BundleSlot == bundleSlot &&
            cached.StartSide == startSide &&
            cached.EndSide == endSide &&
            cached.StartPos == startPos &&
            cached.EndPos == endPos)
        {
            return cached.Spans;
        }

        var anchors = WireRouter.GetEffectiveAnchorPoints(wire, WireRoutingStyle.Curved);
        var spans = WireRouter.ComputeSmoothCurveSpans(anchors, startSide, endSide, bundleSlot);
        _curvedSpanCache[wire.Id] = new CachedCurveSpans(
            wire.Id,
            wire.RouteVersion,
            bundleSlot,
            startSide,
            endSide,
            startPos,
            endPos,
            spans);
        return spans;
    }

    private StreamGeometry GetOrBuildWireGeometry(WireModel wire, int index, bool isDark, out Rect wireBounds)
    {
        List<WireCrossingJump>? jumps = null;
        bool hasJumps = !_topologyDirty &&
                        RoutingStyle == WireRoutingStyle.Orthogonal &&
                        _topology.JumpsByWire.TryGetValue(wire, out jumps) &&
                        jumps is { Count: > 0 };
        int jumpsVersion = hasJumps ? _topologyVersion : 0;
        int bundleSlot = RoutingStyle == WireRoutingStyle.Curved ? (index % 5) : 0;

        if (_wireGeometryCache.TryGetValue(wire, out var cached) &&
            cached.RouteVersion == wire.RouteVersion &&
            cached.JumpsVersion == jumpsVersion &&
            cached.Style == RoutingStyle &&
            cached.BundleSlot == bundleSlot &&
            cached.IsDark == isDark)
        {
            wireBounds = cached.Bounds;
            return cached.Geometry;
        }

        StreamGeometry geom = RoutingStyle == WireRoutingStyle.Curved
            ? WireRouter.BuildCurvedGeometryFromSpans(GetOrComputeCurvedSpans(wire, index))
            : WireRouter.BuildWireGeometry(wire, RoutingStyle, bundleSlot, hasJumps ? jumps : null);
        if (geom.CanFreeze && !geom.IsFrozen)
            geom.Freeze();

        Rect bounds = geom.IsEmpty()
            ? Rect.Empty
            : Rect.Inflate(geom.Bounds, 16.0, 16.0);

        _wireGeometryCache[wire] = new CachedWireGeometry(
            wire.RouteVersion,
            jumpsVersion,
            RoutingStyle,
            bundleSlot,
            isDark,
            geom,
            bounds);

        wireBounds = bounds;
        return geom;
    }

    private bool IsHeldOrActiveComponent(ElectricalComponent comp) =>
        ReferenceEquals(comp, _selectedComponent) ||
        ReferenceEquals(comp, _hoveredComponent) ||
        ReferenceEquals(comp, _draggingComponent) ||
        ReferenceEquals(comp, _heldPushButton) ||
        ReferenceEquals(comp, _heldIllumPushButton) ||
        ReferenceEquals(comp, _heldLimitSwitch) ||
        ReferenceEquals(comp, _heldMicroSwitch) ||
        ReferenceEquals(comp, _heldSensor) ||
        ReferenceEquals(comp, _heldReedSwitch) ||
        ReferenceEquals(comp, _draggingAh3Dial) ||
        (_wireStartTerminal is not null && ReferenceEquals(comp, _wireStartTerminal.Owner)) ||
        (_hoveredTerminal is not null && ReferenceEquals(comp, _hoveredTerminal.Owner));

    // =========================================================================
    // KÉO THẢ CÓ BÓNG MỜ (VISUAL DRAG GHOST PREVIEW)
    // =========================================================================

    protected override void OnDragOver(DragEventArgs e)
    {
        base.OnDragOver(e);
        if (CurrentMode == AppMode.Design &&
            e.Data.GetData("WiringSim.ComponentTypeKey") is string typeKey)
        {
            e.Effects = DragDropEffects.Copy;

            if (_dragGhostComponent is null || !string.Equals(_dragGhostTypeKey, typeKey, StringComparison.OrdinalIgnoreCase))
            {
                _dragGhostTypeKey = typeKey;
                _dragGhostComponent = ComponentRegistry.Create(typeKey);
            }

            Point canvasPt = ScreenToCanvas(e.GetPosition(this));
            double gx = canvasPt.X - _dragGhostComponent.Width / 2.0;
            double gy = canvasPt.Y - _dragGhostComponent.Height / 2.0;
            if (SnapToGridEnabled)
            {
                gx = Snap(gx);
                gy = Snap(gy);
            }

            if (Math.Abs(gx - _dragGhostComponent.X) > 0.1 || Math.Abs(gy - _dragGhostComponent.Y) > 0.1)
            {
                _dragGhostComponent.X = gx;
                _dragGhostComponent.Y = gy;
            }
            InvalidateVisual();
        }
        else
        {
            e.Effects = DragDropEffects.None;
            _dragGhostComponent = null;
            _dragGhostTypeKey = null;
        }
        e.Handled = true;
    }

    protected override void OnDragLeave(DragEventArgs e)
    {
        base.OnDragLeave(e);
        _dragGhostComponent = null;
        _dragGhostTypeKey = null;
        InvalidateVisual();
    }

    protected override void OnDrop(DragEventArgs e)
    {
        base.OnDrop(e);
        _dragGhostComponent = null;
        _dragGhostTypeKey = null;

        if (CurrentMode == AppMode.Design &&
            e.Data.GetData("WiringSim.ComponentTypeKey") is string typeKey)
        {
            AddComponentAtScreenPoint(typeKey, e.GetPosition(this));
        }
        else
        {
            InvalidateVisual();
        }
        e.Handled = true;
    }

    // =========================================================================
    // SỰ KIỆN CHUỘT, WAYPOINTS, CONTROL HANDLES & MENU CHUỘT PHẢI
    // =========================================================================

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);

        Point canvasPt = ScreenToCanvas(e.GetPosition(this));
        var hz = FindHitZone(canvasPt);
        if (hz is { ActionId: "AH3_DIAL", Component: RotaryTimerAh3Component ah3 })
        {
            ah3.StepDial(e.Delta > 0 ? +1 : -1);
            _visualDirty = true;
            if (CurrentMode == AppMode.Simulation)
                UserInteractedInSimulation?.Invoke();
            else
                CircuitModified?.Invoke();
            StatusMessageChanged?.Invoke(LocalizationManager.Format("Str.Status.UpdatedProp", ah3.DisplayName, ah3.FormatDuration(ah3.DelaySeconds)));
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        if (hz is { ActionId: "CAM_PREV" or "CAM_NEXT", Component: CamSwitchComponent cam })
        {
            cam.StepPosition(e.Delta > 0 ? +1 : -1);
            _visualDirty = true;
            if (CurrentMode == AppMode.Simulation)
                UserInteractedInSimulation?.Invoke();
            else
                CircuitModified?.Invoke();
            StatusMessageChanged?.Invoke(LocalizationManager.Format("Str.Status.UpdatedProp", cam.DisplayName, cam.CurrentPositionLabel));
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        double factor = e.Delta > 0 ? 1.12 : (1.0 / 1.12);
        ApplyZoomAtScreenPoint(ZoomScale * factor, e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();

        Point screenPt = e.GetPosition(this);
        Point canvasPt = ScreenToCanvas(screenPt);
        _currentCanvasMousePos = canvasPt;

        if (e.ChangedButton == MouseButton.Middle ||
            (e.ChangedButton == MouseButton.Left && Keyboard.IsKeyDown(Key.Space)))
        {
            StartPanning(screenPt);
            e.Handled = true;
            return;
        }

        if (e.ChangedButton == MouseButton.Left)
        {
            HandleLeftMouseDown(screenPt, canvasPt, e.ClickCount);
            e.Handled = true;
            return;
        }

        if (e.ChangedButton == MouseButton.Right)
        {
            HandleRightMouseDown(canvasPt);
            e.Handled = true;
        }
    }

    private void HandleLeftMouseDown(Point screenPt, Point canvasPt, int clickCount)
    {
        if (CurrentMode == AppMode.Design && _wireStartTerminal is not null)
        {
            var destTerm = FindTerminalAt(canvasPt);
            if (destTerm is not null)
            {
                CompleteOrCancelWireOnTerminal(destTerm);
                return;
            }

            // Nếu người dùng bấm vào một điểm nằm trên thân một sợi dây đã có -> tạo T-Junction và nối nhánh ngay!
            if (TryFindWireBranchSnap(canvasPt, out var targetWire, out Point snapPt, out int splitIdx))
            {
                var junc = SplitWireAtPoint(targetWire, snapPt, splitIdx);
                CompleteOrCancelWireOnTerminal(junc.NodeTerminal);
                StatusMessageChanged?.Invoke(LocalizationManager.Get("Str.Status.BranchCreated"));
                return;
            }

            bool shift = IsShiftDown();
            if (RoutingStyle == WireRoutingStyle.Curved || shift)
            {
                Point wp = SnapIfEnabled(canvasPt, shift);
                if (_draftWaypoints.Count == 0 || (wp - _draftWaypoints[^1]).Length > 2.0)
                {
                    _draftWaypoints.Add(wp);
                    StatusMessageChanged?.Invoke(LocalizationManager.Format("Str.Status.WaypointAdded", _draftWaypoints.Count, wp.X, wp.Y));
                    InvalidateVisual();
                }
            }
            else
            {
                // Tự động bẻ góc vuông 90° theo đúng quỹ đạo xem trước khi click chốt góc
                Point anchor = GetCurrentDraftAnchor();
                Point target = SnapIfEnabled(canvasPt, false);
                var legPts = ComputeAutoOrthogonalLegPoints(anchor, target, _draftWaypoints.Count == 0 ? _wireStartTerminal.EffectiveSide : null);
                bool added = false;
                foreach (var pt in legPts)
                {
                    if ((pt - GetCurrentDraftAnchor()).Length > 2.0)
                    {
                        _draftWaypoints.Add(pt);
                        added = true;
                    }
                }
                if (added)
                {
                    // Đổi hướng ưu tiên sang trục vuông góc cho chặng tiếp theo để bẻ góc mượt liên tục
                    if (legPts.Count >= 2)
                        _draftHorizontalFirst = !(_draftHorizontalFirst ?? true);
                    else
                        _draftHorizontalFirst = null;
                    Point last = _draftWaypoints[^1];
                    StatusMessageChanged?.Invoke(LocalizationManager.Format("Str.Status.WaypointAdded", _draftWaypoints.Count, last.X, last.Y));
                    InvalidateVisual();
                }
            }
            return;
        }

        var hitZone = FindHitZone(canvasPt);
        if (hitZone.HasValue && (CurrentMode == AppMode.Simulation || hitZone.Value.AllowedInDesignMode))
        {
            ExecuteHitZoneAction(hitZone.Value);
            return;
        }

        if (CurrentMode == AppMode.Design)
        {
            if (_selectedWire is not null && TryBeginDragWireControlHandle(_selectedWire, canvasPt))
            {
                CaptureMouse();
                InvalidateVisual();
                return;
            }

            var term = FindTerminalAt(canvasPt);
            if (term is not null)
            {
                SetSelection(null, null);
                _wireStartTerminal = term;
                _draftWaypoints.Clear();
                _draftHorizontalFirst = null;
                StatusMessageChanged?.Invoke($"{LocalizationManager.Format("Str.Status.WireStarted", term.Owner.DisplayName, term.Name)}  •  {LocalizationManager.Get("Str.Status.WireDraftTip")}");
                InvalidateVisual();
                return;
            }

            var clickedWire = FindWireAt(canvasPt);
            if (clickedWire is not null)
            {
                // Ctrl + Click trên thân dây: tạo ngay nút rẽ nhánh T-Junction và bắt đầu kéo nhánh mới!
                if (Keyboard.Modifiers == ModifierKeys.Control && clickCount == 1)
                {
                    StartBranchFromWire(clickedWire, canvasPt);
                    return;
                }

                SetSelection(null, clickedWire);

                if (clickCount >= 2)
                {
                    InsertWaypointOnWire(clickedWire, canvasPt);
                }
                else
                {
                    // Cho phép kéo chuột trực tiếp từ thân dây (> 8px) để tự động rẽ nhánh dây mới!
                    _pendingWireDragBranchSource = clickedWire;
                    _pendingWireDragStartCanvasPt = canvasPt;
                    StatusMessageChanged?.Invoke(LocalizationManager.Get("Str.Status.WireSelected"));
                }
                InvalidateVisual();
                return;
            }

            var comp = FindComponentAt(canvasPt);
            if (comp is not null)
            {
                SetSelection(comp, null);
                _draggingComponent = comp;
                _dragComponentMoved = false;
                _dragComponentOffset = new Vector(canvasPt.X - comp.X, canvasPt.Y - comp.Y);
                CaptureMouse();
                StatusMessageChanged?.Invoke(LocalizationManager.Format("Str.Status.CompSelected", comp.DisplayName));
                InvalidateVisual();
                return;
            }

            SetSelection(null, null);
            StartPanning(screenPt);
            InvalidateVisual();
        }
        else
        {
            var comp = FindComponentAt(canvasPt);
            if (comp is ICircuitBreaker mcb)
            {
                mcb.ToggleManual();
                UserInteractedInSimulation?.Invoke();
                InvalidateVisual();
                return;
            }
            if (comp is SwitchComponent sw)
            {
                sw.ToggleOrStep();
                UserInteractedInSimulation?.Invoke();
                InvalidateVisual();
                return;
            }
            if (comp is PushButtonComponent pb)
            {
                if (pb.ActionMode == PushButtonActionMode.Latching)
                    pb.IsPressed = !pb.IsPressed;
                else
                {
                    _heldPushButton = pb;
                    pb.IsPressed = true;
                    CaptureMouse();
                }
                UserInteractedInSimulation?.Invoke();
                InvalidateVisual();
                return;
            }
            if (comp is LimitSwitchComponent ls)
            {
                if (ls.ActionMode == PushButtonActionMode.Latching)
                    ls.IsActuated = !ls.IsActuated;
                else
                {
                    _heldLimitSwitch = ls;
                    ls.IsActuated = true;
                    CaptureMouse();
                }
                UserInteractedInSimulation?.Invoke();
                InvalidateVisual();
                return;
            }
            if (comp is MicroSwitchComponent ms)
            {
                if (ms.ActionMode == PushButtonActionMode.Latching)
                    ms.IsActuated = !ms.IsActuated;
                else
                {
                    _heldMicroSwitch = ms;
                    ms.IsActuated = true;
                    CaptureMouse();
                }
                UserInteractedInSimulation?.Invoke();
                InvalidateVisual();
                return;
            }
            if (comp is IndustrialSensorComponent sens)
            {
                if (sens.TriggerMode == PushButtonActionMode.Latching)
                    sens.IsTargetDetected = !sens.IsTargetDetected;
                else
                {
                    _heldSensor = sens;
                    sens.IsTargetDetected = true;
                    CaptureMouse();
                }
                UserInteractedInSimulation?.Invoke();
                InvalidateVisual();
                return;
            }
            if (comp is CylinderReedSwitchComponent reed)
            {
                if (reed.TriggerMode == PushButtonActionMode.Latching)
                    reed.IsMagnetDetected = !reed.IsMagnetDetected;
                else
                {
                    _heldReedSwitch = reed;
                    reed.IsMagnetDetected = true;
                    CaptureMouse();
                }
                UserInteractedInSimulation?.Invoke();
                InvalidateVisual();
                return;
            }
            if (comp is ThermalSwitchComponent thermSw)
            {
                thermSw.ToggleOverheat();
                UserInteractedInSimulation?.Invoke();
                InvalidateVisual();
                return;
            }
            if (comp is FloatSwitchComponent floatSw)
            {
                floatSw.ToggleWaterLevel();
                UserInteractedInSimulation?.Invoke();
                InvalidateVisual();
                return;
            }
            if (comp is IlluminatedPushButtonComponent ipb)
            {
                if (ipb.ActionMode == PushButtonActionMode.Latching)
                    ipb.IsPressed = !ipb.IsPressed;
                else
                {
                    _heldIllumPushButton = ipb;
                    ipb.IsPressed = true;
                    CaptureMouse();
                }
                UserInteractedInSimulation?.Invoke();
                InvalidateVisual();
                return;
            }
            if (comp is EmergencyStopComponent es)
            {
                es.ToggleEngage();
                UserInteractedInSimulation?.Invoke();
                InvalidateVisual();
                return;
            }
            if (comp is KnifeSwitchComponent knife)
            {
                knife.ToggleOrStep();
                UserInteractedInSimulation?.Invoke();
                InvalidateVisual();
                return;
            }
            if (comp is CamSwitchComponent cam)
            {
                cam.StepPosition(+1);
                UserInteractedInSimulation?.Invoke();
                InvalidateVisual();
                return;
            }

            StartPanning(screenPt);
        }
    }

    private void CompleteOrCancelWireOnTerminal(Terminal clickedTerminal)
    {
        if (_wireStartTerminal is null) return;

        if (_wireStartTerminal == clickedTerminal)
        {
            CancelDraftWire();
            StatusMessageChanged?.Invoke(LocalizationManager.Get("Str.Status.WireCanceled"));
            InvalidateVisual();
            return;
        }

        var existing = _wires.FirstOrDefault(w => w.Connects(_wireStartTerminal, clickedTerminal));
        if (existing is not null)
        {
            existing.ColorPreset = ActiveWireColor;
            bool widthChanged = Math.Abs(existing.StrokeWidth - ActiveWireStrokeWidth) > 0.01;
            existing.StrokeWidth = ActiveWireStrokeWidth;
            if (widthChanged) RefreshWireTopology();
            CancelDraftWire();
            CircuitModified?.Invoke();
            InvalidateVisual();
            return;
        }

        List<Point>? customWaypoints = null;
        Point pEnd = new(clickedTerminal.CanvasX, clickedTerminal.CanvasY);
        if (RoutingStyle == WireRoutingStyle.Orthogonal && !IsShiftDown())
        {
            customWaypoints = new List<Point>(_draftWaypoints);
            Point anchor = GetCurrentDraftAnchor();
            var finalLeg = ComputeAutoOrthogonalLegPoints(anchor, pEnd, _draftWaypoints.Count == 0 ? _wireStartTerminal.EffectiveSide : null);
            // Chỉ lấy các góc gấp khúc trung gian (bỏ điểm cuối pEnd vì đó là TerminalB)
            for (int i = 0; i < finalLeg.Count - 1; i++)
            {
                if ((finalLeg[i] - anchor).Length > 1.5 && (finalLeg[i] - pEnd).Length > 1.5)
                    customWaypoints.Add(finalLeg[i]);
            }
            if (customWaypoints.Count == 0)
                customWaypoints = null;
        }
        else if (_draftWaypoints.Count > 0)
        {
            customWaypoints = new List<Point>(_draftWaypoints);
        }

        var newWire = new WireModel(_wireStartTerminal, clickedTerminal, ActiveWireColor, customWaypoints?.FromWpfList(), ActiveWireStrokeWidth);
        _wires.Add(newWire);
        SetSelection(null, newWire);

        string msg = LocalizationManager.Format(
            "Str.Status.WireCompleted",
            _wireStartTerminal.Owner.DisplayName,
            _wireStartTerminal.Name,
            clickedTerminal.Owner.DisplayName,
            clickedTerminal.Name);

        _pendingCreatedJunction = null;
        CancelDraftWire();
        RebuildWireRoutes();
        CircuitModified?.Invoke();
        StatusMessageChanged?.Invoke(msg);
        InvalidateVisual();
    }

    private void HandleRightMouseDown(Point canvasPt)
    {
        if (_wireStartTerminal is not null)
        {
            CancelDraftWire();
            StatusMessageChanged?.Invoke(LocalizationManager.Get("Str.Status.WireCanceled"));
            InvalidateVisual();
            return;
        }

        Window? ownerWin = Window.GetWindow(this);

        var wire = FindWireAt(canvasPt);
        if (wire is not null)
        {
            SetSelection(null, wire);
            InvalidateVisual();

            Point rightClickPt = canvasPt;
            var wireMenu = ContextMenuBuilder.BuildWireMenu(
                wire,
                CurrentMode,
                onChangeColor: newCol =>
                {
                    wire.ColorPreset = newCol;
                    if (wire.TerminalA.Owner is WireJunctionComponent jA) jA.DotColorPreset = newCol;
                    if (wire.TerminalB.Owner is WireJunctionComponent jB) jB.DotColorPreset = newCol;
                    CircuitModified?.Invoke();
                    InvalidateVisual();
                },
                onAddWaypointHere: () => InsertWaypointOnWire(wire, rightClickPt),
                onRemoveNearestWaypoint: () => RemoveNearestWaypointOnWire(wire, rightClickPt),
                onResetAutoRoute: () =>
                {
                    wire.ClearManualWaypoints();
                    RebuildWireRoutes();
                    CircuitModified?.Invoke();
                    InvalidateVisual();
                },
                onDeleteWire: () => DeleteWire(wire),
                onStartBranchHere: () => StartBranchFromWire(wire, rightClickPt),
                onChangeStrokeWidth: newWidth =>
                {
                    bool widthChanged = Math.Abs(wire.StrokeWidth - newWidth) > 0.01;
                    wire.StrokeWidth = newWidth;
                    if (widthChanged) RefreshWireTopology();
                    CircuitModified?.Invoke();
                    InvalidateVisual();
                });

            wireMenu.PlacementTarget = this;
            wireMenu.IsOpen = true;
            return;
        }

        var comp = FindComponentAt(canvasPt);
        if (comp is not null)
        {
            if (CurrentMode == AppMode.Design)
            {
                SetSelection(comp, null);
                InvalidateVisual();
            }

            var compMenu = ContextMenuBuilder.BuildComponentMenu(
                comp,
                CurrentMode,
                ownerWin,
                onChangedMessage: msg =>
                {
                    RebuildWireRoutes();
                    if (CurrentMode == AppMode.Simulation)
                        UserInteractedInSimulation?.Invoke();
                    else
                        CircuitModified?.Invoke();

                    StatusMessageChanged?.Invoke(msg);
                    InvalidateVisual();
                },
                onDeleteRequested: () => DeleteComponent(comp),
                onOpenVfdKeypad: vfd => OpenVfdKeypadRequested?.Invoke(vfd),
                onOpenPlcLadder: (plc, openTags) => OpenPlcLadderRequested?.Invoke(plc, openTags));

            compMenu.PlacementTarget = this;
            compMenu.IsOpen = true;
        }
    }

    // =========================================================================
    // KÉO NẮN CONTROL HANDLES (GIỮ NGUYÊN ĐƯỜNG CONG MƯỢT TRONG CHẾ ĐỘ CURVED!)
    // =========================================================================

    private bool TryBeginDragWireControlHandle(WireModel wire, Point canvasPt)
    {
        double hitRadius = HandleHitRadius / Math.Max(0.6, ZoomScale);

        if (RoutingStyle == WireRoutingStyle.Curved)
        {
            // 1. Kiểm tra chấm tròn tại các Waypoints hiện có của dây cong
            for (int i = 0; i < wire.Waypoints.Count; i++)
            {
                if ((wire.Waypoints[i].ToWpf() - canvasPt).Length <= hitRadius)
                {
                    _draggingWaypointIndex = i;
                    _draggingParallelSegmentIndex = -1;
                    return true;
                }
            }

            // 2. Kiểm tra chấm [+] tại trung điểm t=0.5 trên từng nhịp cong Catmull-Rom (tái dùng cache CubicBezierSpan)
            var spans = GetOrComputeCurvedSpans(wire);
            for (int s = 0; s < spans.Count; s++)
            {
                if ((spans[s].MidPoint - canvasPt).Length <= hitRadius)
                {
                    Point insertPt = SnapIfEnabled(spans[s].MidPoint, IsShiftDown());
                    wire.Waypoints.Insert(s, insertPt.FromWpf());
                    wire.SyncRoutedPointsFromWaypoints();
                    _draggingWaypointIndex = s;
                    _draggingParallelSegmentIndex = -1;
                    return true;
                }
            }

            return false;
        }

        // Chế độ Vuông góc (Orthogonal)
        var pts = wire.RoutedPoints;
        if (pts.Count < 2) return false;

        for (int i = 1; i < pts.Count - 1; i++)
        {
            if ((pts[i].ToWpf() - canvasPt).Length <= hitRadius)
            {
                wire.EnsureEditableWaypoints();
                _draggingWaypointIndex = i - 1;
                _draggingParallelSegmentIndex = -1;
                return true;
            }
        }

        for (int s = 0; s < pts.Count - 1; s++)
        {
            Point mid = new((pts[s].X + pts[s + 1].X) / 2.0, (pts[s].Y + pts[s + 1].Y) / 2.0);
            if ((mid - canvasPt).Length <= hitRadius)
            {
                wire.EnsureEditableWaypoints();

                bool isInteriorSegment = s >= 1 && s <= wire.Waypoints.Count - 1;
                bool isHoriz = Math.Abs(pts[s].Y - pts[s + 1].Y) < 1.0;
                bool isVert = Math.Abs(pts[s].X - pts[s + 1].X) < 1.0;

                if (isInteriorSegment && (isHoriz || isVert) && !IsShiftDown())
                {
                    _draggingParallelSegmentIndex = s - 1;
                    _draggingSegmentHorizontal = isHoriz;
                    _draggingWaypointIndex = -1;
                }
                else
                {
                    Point insertPt = SnapIfEnabled(mid, IsShiftDown());
                    wire.Waypoints.Insert(s, insertPt.FromWpf());
                    wire.SyncRoutedPointsFromWaypoints();
                    _draggingWaypointIndex = s;
                    _draggingParallelSegmentIndex = -1;
                }
                return true;
            }
        }

        return false;
    }

    private void InsertWaypointOnWire(WireModel wire, Point clickCanvasPt)
    {
        if (RoutingStyle == WireRoutingStyle.Curved)
        {
            int spanIdx = WireRouter.FindNearestSpanIndex(clickCanvasPt, wire, WireRoutingStyle.Curved, out Point onCurve);
            wire.Waypoints.Insert(Math.Clamp(spanIdx, 0, wire.Waypoints.Count), SnapIfEnabled(onCurve, IsShiftDown()).FromWpf());
            wire.SyncRoutedPointsFromWaypoints();
        }
        else
        {
            wire.EnsureEditableWaypoints();
            wire.SyncRoutedPointsFromWaypoints();
            int segIdx = WireRouter.FindNearestSegmentIndex(clickCanvasPt, wire.RoutedPoints.ToWpfList(), out Point proj);
            wire.Waypoints.Insert(Math.Clamp(segIdx, 0, wire.Waypoints.Count), SnapIfEnabled(proj, IsShiftDown()).FromWpf());
            wire.SyncRoutedPointsFromWaypoints();
        }

        RefreshWireTopology();
        CircuitModified?.Invoke();
        InvalidateVisual();
    }

    private void RemoveNearestWaypointOnWire(WireModel wire, Point refPt)
    {
        if (wire.Waypoints.Count == 0) return;

        int bestIdx = 0;
        double bestDist = double.MaxValue;
        for (int i = 0; i < wire.Waypoints.Count; i++)
        {
            double d = (wire.Waypoints[i].ToWpf() - refPt).Length;
            if (d < bestDist)
            {
                bestDist = d;
                bestIdx = i;
            }
        }

        wire.Waypoints.RemoveAt(bestIdx);
        RebuildWireRoutes();
        CircuitModified?.Invoke();
        InvalidateVisual();
    }

    private void ExecuteHitZoneAction(ComponentHitZone zone)
    {
        switch (zone.ActionId)
        {
            case "DC_MINUS" when zone.Component is DcSourceComponent dc:
                dc.StepVoltage(-1);
                break;
            case "DC_PLUS" when zone.Component is DcSourceComponent dc:
                dc.StepVoltage(+1);
                break;
            case "DC_CYCLE" when zone.Component is DcSourceComponent dc:
                dc.CycleStandardVoltage();
                break;
            case "TIMER_MINUS" when zone.Component is TimerOnDelayComponent tm:
                tm.AdjustDelay(-1.0);
                break;
            case "TIMER_PLUS" when zone.Component is TimerOnDelayComponent tm:
                tm.AdjustDelay(+1.0);
                break;
            case "THERMAL_TEST_TRIP" when zone.Component is ThermalOverloadRelayComponent rn:
                rn.TestTrip();
                break;
            case "THERMAL_RESET" when zone.Component is ThermalOverloadRelayComponent rn:
                rn.ManualResetAction();
                break;
            case "MCB_TOGGLE" when zone.Component is ICircuitBreaker cb:
                cb.ToggleManual();
                break;
            case "MCCB_TEST_TRIP" when zone.Component is MccbComponent mccb:
                mccb.TestTrip();
                break;
            case "SW_STEP" when zone.Component is SwitchComponent sw:
                sw.ToggleOrStep();
                break;
            case "SW_ROT_1" when zone.Component is SwitchComponent sw:
                sw.SetRotaryPosition(1);
                break;
            case "SW_ROT_0" when zone.Component is SwitchComponent sw:
                sw.SetRotaryPosition(0);
                break;
            case "SW_ROT_2" when zone.Component is SwitchComponent sw:
                sw.SetRotaryPosition(2);
                break;
            case "PUSHBUTTON_LATCH" when zone.Component is PushButtonComponent pb:
                pb.IsPressed = !pb.IsPressed;
                break;
            case "PUSHBUTTON_HOLD" when zone.Component is PushButtonComponent pb:
                _heldPushButton = pb;
                pb.IsPressed = true;
                CaptureMouse();
                break;
            case "LIMIT_TOGGLE" when zone.Component is LimitSwitchComponent ls:
                ls.IsActuated = !ls.IsActuated;
                break;
            case "LIMIT_HOLD" when zone.Component is LimitSwitchComponent ls:
                _heldLimitSwitch = ls;
                ls.IsActuated = true;
                CaptureMouse();
                break;
            case "MICRO_SW_TOGGLE" when zone.Component is MicroSwitchComponent ms:
                ms.IsActuated = !ms.IsActuated;
                break;
            case "MICRO_SW_HOLD" when zone.Component is MicroSwitchComponent ms:
                _heldMicroSwitch = ms;
                ms.IsActuated = true;
                CaptureMouse();
                break;
            case "SENSOR_TOGGLE" when zone.Component is IndustrialSensorComponent sens:
                sens.IsTargetDetected = !sens.IsTargetDetected;
                break;
            case "SENSOR_HOLD" when zone.Component is IndustrialSensorComponent sens:
                _heldSensor = sens;
                sens.IsTargetDetected = true;
                CaptureMouse();
                break;
            case "REED_TOGGLE" when zone.Component is CylinderReedSwitchComponent reed:
                reed.IsMagnetDetected = !reed.IsMagnetDetected;
                break;
            case "REED_HOLD" when zone.Component is CylinderReedSwitchComponent reed:
                _heldReedSwitch = reed;
                reed.IsMagnetDetected = true;
                CaptureMouse();
                break;
            case "THERMAL_SW_TOGGLE" when zone.Component is ThermalSwitchComponent thermSw:
                thermSw.ToggleOverheat();
                break;
            case "FLOAT_SW_TOGGLE" when zone.Component is FloatSwitchComponent floatSw:
                floatSw.ToggleWaterLevel();
                break;
            case "VFD_KEYPAD" when zone.Component is VfdComponent vfd:
                OpenVfdKeypadRequested?.Invoke(vfd);
                return;
            case "PLC_OPEN_LADDER" when zone.Component is PlcControllerComponent plc:
                OpenPlcLadderRequested?.Invoke(plc, false);
                return;
            case "ILLUM_PB_LATCH" when zone.Component is IlluminatedPushButtonComponent ipb:
                ipb.IsPressed = !ipb.IsPressed;
                break;
            case "ILLUM_PB_HOLD" when zone.Component is IlluminatedPushButtonComponent ipb:
                _heldIllumPushButton = ipb;
                ipb.IsPressed = true;
                CaptureMouse();
                break;
            case "ESTOP_TOGGLE" when zone.Component is EmergencyStopComponent es:
                es.ToggleEngage();
                break;
            case "KNIFE_TOGGLE" when zone.Component is KnifeSwitchComponent knife:
                knife.ToggleOrStep();
                break;
            case "KNIFE_POS_1" when zone.Component is KnifeSwitchComponent knife:
                knife.Position = 1;
                break;
            case "KNIFE_POS_0" when zone.Component is KnifeSwitchComponent knife:
                knife.Position = 0;
                break;
            case "KNIFE_POS_2" when zone.Component is KnifeSwitchComponent knife:
                knife.Position = 2;
                break;
            case "CAM_PREV" when zone.Component is CamSwitchComponent cam:
                cam.StepPosition(-1);
                break;
            case "CAM_NEXT" when zone.Component is CamSwitchComponent cam:
                cam.StepPosition(+1);
                break;
            case "AH3_DIAL" when zone.Component is RotaryTimerAh3Component ah3:
                _draggingAh3Dial = ah3;
                CaptureMouse();
                UpdateAh3DialFromCanvasPoint(ah3, _currentCanvasMousePos);
                break;
        }

        _visualDirty = true;
        if (CurrentMode == AppMode.Simulation)
            UserInteractedInSimulation?.Invoke();
        else
            CircuitModified?.Invoke();

        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Point screenPt = e.GetPosition(this);
        Point canvasPt = ScreenToCanvas(screenPt);
        _currentCanvasMousePos = canvasPt;

        if (_isPanning)
        {
            PanOffset = _panStartOffset + (screenPt - _panStartScreenPoint);
            _visualDirty = true;
            InvalidateVisual();
            return;
        }

        if (_draggingAh3Dial is not null)
        {
            UpdateAh3DialFromCanvasPoint(_draggingAh3Dial, canvasPt);
            _visualDirty = true;
            if (CurrentMode == AppMode.Simulation)
                UserInteractedInSimulation?.Invoke();
            StatusMessageChanged?.Invoke(LocalizationManager.Format("Str.Status.UpdatedProp", _draggingAh3Dial.DisplayName, _draggingAh3Dial.FormatDuration(_draggingAh3Dial.DelaySeconds)));
            InvalidateVisual();
            return;
        }

        if (CurrentMode == AppMode.Design && _pendingWireDragBranchSource is not null && e.LeftButton == MouseButtonState.Pressed)
        {
            if ((canvasPt - _pendingWireDragStartCanvasPt).Length >= 8.0)
            {
                var srcWire = _pendingWireDragBranchSource;
                Point startPt = _pendingWireDragStartCanvasPt;
                _pendingWireDragBranchSource = null;
                StartBranchFromWire(srcWire, startPt);
                return;
            }
        }

        if (CurrentMode == AppMode.Design && _selectedWire is not null)
        {
            if (_draggingWaypointIndex >= 0 && _draggingWaypointIndex < _selectedWire.Waypoints.Count)
            {
                _selectedWire.Waypoints[_draggingWaypointIndex] = SnapIfEnabled(canvasPt, IsShiftDown()).FromWpf();
                _selectedWire.SyncRoutedPointsFromWaypoints();
                _topologyDirty = true;
                InvalidateVisual();
                return;
            }

            if (_draggingParallelSegmentIndex >= 0 && _draggingParallelSegmentIndex + 1 < _selectedWire.Waypoints.Count)
            {
                Point snapped = SnapIfEnabled(canvasPt, IsShiftDown());
                int idxA = _draggingParallelSegmentIndex;
                int idxB = _draggingParallelSegmentIndex + 1;
                if (_draggingSegmentHorizontal)
                {
                    _selectedWire.Waypoints[idxA] = new SimPoint(_selectedWire.Waypoints[idxA].X, snapped.Y);
                    _selectedWire.Waypoints[idxB] = new SimPoint(_selectedWire.Waypoints[idxB].X, snapped.Y);
                }
                else
                {
                    _selectedWire.Waypoints[idxA] = new SimPoint(snapped.X, _selectedWire.Waypoints[idxA].Y);
                    _selectedWire.Waypoints[idxB] = new SimPoint(snapped.X, _selectedWire.Waypoints[idxB].Y);
                }
                _selectedWire.SyncRoutedPointsFromWaypoints();
                _topologyDirty = true;
                InvalidateVisual();
                return;
            }
        }

        if (_draggingComponent is not null && CurrentMode == AppMode.Design)
        {
            double nx = canvasPt.X - _dragComponentOffset.X;
            double ny = canvasPt.Y - _dragComponentOffset.Y;
            if (SnapToGridEnabled) { nx = Snap(nx); ny = Snap(ny); }

            if (Math.Abs(nx - _draggingComponent.X) > 0.1 || Math.Abs(ny - _draggingComponent.Y) > 0.1)
            {
                _draggingComponent.X = nx;
                _draggingComponent.Y = ny;
                _dragComponentMoved = true;
                WireRouter.RouteDirtyWires(_wires, _components, _draggingComponent);
                _topologyDirty = true;
                InvalidateVisual();
            }
            return;
        }

        var prevTerm = _hoveredTerminal;
        var prevWire = _hoveredWire;
        var prevComp = _hoveredComponent;
        var prevSnap = _hoveredBranchSnapPoint;

        _hoveredTerminal = FindTerminalAt(canvasPt);
        _hoveredWire = _hoveredTerminal is null ? FindWireAt(canvasPt) : null;
        _hoveredComponent = FindComponentAt(canvasPt);

        _hoveredBranchWire = null;
        _hoveredBranchSnapPoint = null;
        if (CurrentMode == AppMode.Design && _hoveredTerminal is null &&
            (_wireStartTerminal is not null || Keyboard.Modifiers == ModifierKeys.Control))
        {
            if (TryFindWireBranchSnap(canvasPt, out var bw, out Point sp, out int sIdx))
            {
                _hoveredBranchWire = bw;
                _hoveredBranchSnapPoint = sp;
                _hoveredBranchSplitIndex = sIdx;
            }
        }

        if (_wireStartTerminal is not null && CurrentMode == AppMode.Design && RoutingStyle == WireRoutingStyle.Orthogonal && !IsShiftDown())
        {
            UpdateDraftOrthogonalDirection(canvasPt);
        }

        UpdateCursorShape(canvasPt);

        if (_wireStartTerminal is not null || prevTerm != _hoveredTerminal || prevWire != _hoveredWire || prevComp != _hoveredComponent || prevSnap != _hoveredBranchSnapPoint)
        {
            _visualDirty = true;
            InvalidateVisual();
        }
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);

        if (_isPanning && (e.ChangedButton == MouseButton.Middle || e.ChangedButton == MouseButton.Left))
        {
            _isPanning = false;
            ReleaseMouseCapture();
            UpdateCursorShape(_currentCanvasMousePos);
        }

        if (e.ChangedButton == MouseButton.Left)
        {
            _pendingWireDragBranchSource = null;

            if (_draggingAh3Dial is not null)
            {
                _draggingAh3Dial = null;
                _visualDirty = true;
                ReleaseMouseCapture();
                if (CurrentMode == AppMode.Design)
                    CircuitModified?.Invoke();
                else
                    UserInteractedInSimulation?.Invoke();
                InvalidateVisual();
            }

            if (_draggingWaypointIndex >= 0 || _draggingParallelSegmentIndex >= 0)
            {
                _draggingWaypointIndex = -1;
                _draggingParallelSegmentIndex = -1;
                ReleaseMouseCapture();
                if (_topologyDirty) RefreshWireTopology();
                CircuitModified?.Invoke();
                InvalidateVisual();
            }

            if (_draggingComponent is not null)
            {
                bool moved = _dragComponentMoved;
                _draggingComponent = null;
                _dragComponentMoved = false;
                ReleaseMouseCapture();
                if (moved)
                    RebuildWireRoutes();
                else if (_topologyDirty)
                    RefreshWireTopology();
                if (moved) CircuitModified?.Invoke();
                InvalidateVisual();
            }

            if (_heldPushButton is not null || _heldIllumPushButton is not null || _heldLimitSwitch is not null || _heldMicroSwitch is not null || _heldSensor is not null || _heldReedSwitch is not null)
            {
                ReleaseHeldControls();
                ReleaseMouseCapture();
            }
        }
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        bool movedComponent = _draggingComponent is not null && _dragComponentMoved;
        bool editedWire = _draggingWaypointIndex >= 0 || _draggingParallelSegmentIndex >= 0;
        _isPanning = false;
        _draggingComponent = null;
        _dragComponentMoved = false;
        _draggingAh3Dial = null;
        _pendingWireDragBranchSource = null;
        _draggingWaypointIndex = -1;
        _draggingParallelSegmentIndex = -1;
        if (movedComponent)
        {
            RebuildWireRoutes();
            CircuitModified?.Invoke();
            InvalidateVisual();
        }
        else if (_topologyDirty || editedWire)
        {
            if (_topologyDirty) RefreshWireTopology();
            if (editedWire) CircuitModified?.Invoke();
            InvalidateVisual();
        }
        ReleaseHeldControls();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (e.Key == Key.Escape && _wireStartTerminal is not null)
        {
            CancelDraftWire();
            StatusMessageChanged?.Invoke(LocalizationManager.Get("Str.Status.WireCanceled"));
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Tab && _wireStartTerminal is not null && RoutingStyle == WireRoutingStyle.Orthogonal)
        {
            _draftHorizontalFirst = !(_draftHorizontalFirst ?? true);
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Back && _wireStartTerminal is not null && _draftWaypoints.Count > 0)
        {
            _draftWaypoints.RemoveAt(_draftWaypoints.Count - 1);
            _draftHorizontalFirst = null;
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.R && CurrentMode == AppMode.Design &&
            Keyboard.Modifiers == ModifierKeys.None && _selectedComponent is not null)
        {
            _selectedComponent.RotateCW();
            RebuildWireRoutes();
            CircuitModified?.Invoke();
            StatusMessageChanged?.Invoke(LocalizationManager.Format("Str.Status.UpdatedProp", _selectedComponent.DisplayName, $"{_selectedComponent.RotationAngle}°"));
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Delete && CurrentMode == AppMode.Design)
        {
            DeleteSelected();
            e.Handled = true;
        }
    }

    private void CancelDraftWire()
    {
        _wireStartTerminal = null;
        _draftWaypoints.Clear();
        _draftHorizontalFirst = null;
        _hoveredBranchWire = null;
        _hoveredBranchSnapPoint = null;
        if (_pendingCreatedJunction is not null)
        {
            _pendingCreatedJunction = null;
            CleanupRedundantJunctions();
            RebuildWireRoutes();
        }
    }

    private void ReleaseHeldControls()
    {
        bool changed = false;
        if (_heldPushButton is not null)
        {
            if (_heldPushButton.ActionMode == PushButtonActionMode.Momentary)
            {
                _heldPushButton.IsPressed = false;
                changed = true;
            }
            _heldPushButton = null;
        }
        if (_heldIllumPushButton is not null)
        {
            if (_heldIllumPushButton.ActionMode == PushButtonActionMode.Momentary)
            {
                _heldIllumPushButton.IsPressed = false;
                changed = true;
            }
            _heldIllumPushButton = null;
        }
        if (_heldLimitSwitch is not null)
        {
            if (_heldLimitSwitch.ActionMode == PushButtonActionMode.Momentary)
            {
                _heldLimitSwitch.IsActuated = false;
                changed = true;
            }
            _heldLimitSwitch = null;
        }
        if (_heldMicroSwitch is not null)
        {
            if (_heldMicroSwitch.ActionMode == PushButtonActionMode.Momentary)
            {
                _heldMicroSwitch.IsActuated = false;
                changed = true;
            }
            _heldMicroSwitch = null;
        }
        if (_heldSensor is not null)
        {
            if (_heldSensor.TriggerMode == PushButtonActionMode.Momentary)
            {
                _heldSensor.IsTargetDetected = false;
                changed = true;
            }
            _heldSensor = null;
        }
        if (_heldReedSwitch is not null)
        {
            if (_heldReedSwitch.TriggerMode == PushButtonActionMode.Momentary)
            {
                _heldReedSwitch.IsMagnetDetected = false;
                changed = true;
            }
            _heldReedSwitch = null;
        }

        if (changed)
        {
            _visualDirty = true;
            UserInteractedInSimulation?.Invoke();
            InvalidateVisual();
        }
    }

    private void StartPanning(Point screenPt)
    {
        _isPanning = true;
        _panStartScreenPoint = screenPt;
        _panStartOffset = PanOffset;
        Cursor = Cursors.ScrollAll;
        CaptureMouse();
    }

    private void ApplyZoomAtScreenPoint(double newScale, Point screenPivot)
    {
        if (!double.IsFinite(newScale)) return;
        double clamped = Math.Clamp(newScale, MinZoom, MaxZoom);
        Point beforeCanvas = ScreenToCanvas(screenPivot);
        ZoomScale = clamped;
        PanOffset = new Vector(
            screenPivot.X - beforeCanvas.X * ZoomScale,
            screenPivot.Y - beforeCanvas.Y * ZoomScale);

        _visualDirty = true;
        ZoomChanged?.Invoke(ZoomScale);
        InvalidateVisual();
    }

    private void UpdateCursorShape(Point canvasPt)
    {
        if (_isPanning) { Cursor = Cursors.ScrollAll; return; }
        if (CurrentMode == AppMode.Design && _selectedWire is not null && IsPointNearAnyWireHandle(_selectedWire, canvasPt))
        {
            Cursor = Cursors.SizeAll;
            return;
        }
        if (_hoveredTerminal is not null || _wireStartTerminal is not null) { Cursor = Cursors.Cross; return; }
        if (FindHitZone(canvasPt) is { } hz && (CurrentMode == AppMode.Simulation || hz.AllowedInDesignMode))
        {
            Cursor = Cursors.Hand;
            return;
        }
        if (CurrentMode == AppMode.Design && (_hoveredComponent is not null || _hoveredWire is not null))
        {
            Cursor = Cursors.Hand;
            return;
        }
        if (CurrentMode == AppMode.Simulation && _hoveredComponent is ICircuitBreaker or SwitchComponent or PushButtonComponent or IlluminatedPushButtonComponent or EmergencyStopComponent or KnifeSwitchComponent or CamSwitchComponent or RotaryTimerAh3Component or LimitSwitchComponent or MicroSwitchComponent or IndustrialSensorComponent or CylinderReedSwitchComponent or ThermalSwitchComponent or FloatSwitchComponent)
        {
            Cursor = Cursors.Hand;
            return;
        }
        Cursor = Cursors.Arrow;
    }

    // =========================================================================
    // KẾT XUẤT ĐỒ HỌA VECTOR (THEME SÁNG/TỐI, CURVED HANDLES, DRAG GHOST)
    // =========================================================================

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 1 || h <= 1) return;

        var theme = ThemeManager.CanvasColors;
        double dpiScale = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        dc.DrawRectangle(ComponentRenderer.CreateSolid(theme.CanvasBgHex), null, new Rect(0, 0, w, h));

        var matrix = new Matrix();
        matrix.Scale(ZoomScale, ZoomScale);
        matrix.Translate(PanOffset.X, PanOffset.Y);
        var matrixTransform = new MatrixTransform(matrix);
        matrixTransform.Freeze();

        dc.PushTransform(matrixTransform);

        // Khung nhìn hiện tại quy đổi sang tọa độ bản vẽ kèm vùng đệm an toàn 100px cho cắt tỉa ngoài khung nhìn (Viewport Culling)
        Point viewTopLeft = ScreenToCanvas(new Point(0, 0));
        Point viewBottomRight = ScreenToCanvas(new Point(w, h));
        Rect screenCanvasRect = new(
            Math.Min(viewTopLeft.X, viewBottomRight.X),
            Math.Min(viewTopLeft.Y, viewBottomRight.Y),
            Math.Abs(viewBottomRight.X - viewTopLeft.X),
            Math.Abs(viewBottomRight.Y - viewTopLeft.Y));
        Rect visibleCanvasRect = Rect.Inflate(screenCanvasRect, 100.0, 100.0);

        DrawDotGrid(dc, screenCanvasRect, theme);

        // Dùng cache _topology & _wireGeometryCache (tuyệt đối không chạy AnalyzeWireTopology hay dựng lại StreamGeometry trong OnRender)
        var wireTopology = _topologyDirty ? null : _topology;

        for (int i = 0; i < _wires.Count; i++)
        {
            var wire = _wires[i];
            var geom = GetOrBuildWireGeometry(wire, i, theme.IsDark, out Rect wireBounds);
            if (wireBounds.IsEmpty || !visibleCanvasRect.IntersectsWith(wireBounds))
                continue;
            DrawWire(dc, wire, geom, isHovered: wire == _hoveredWire, isSelected: wire == _selectedWire, theme);
        }

        // Tự động vẽ chấm tròn đặc (Contact / Junction Dot) tại mọi điểm rẽ nhánh chữ T giữa các dây cùng nút điện
        if (wireTopology is not null)
        {
            var dots = wireTopology.ImplicitJunctionDots;
            for (int i = 0; i < dots.Count; i++)
            {
                var jDot = dots[i];
                if (!visibleCanvasRect.Contains(jDot.Position))
                    continue;
                var refWire = jDot.RefWire;
                var (_, brightHex, glowHex) = GetWirePaletteColors(refWire.ColorPreset, theme.IsDark);
                bool isHot = CurrentMode == AppMode.Simulation && refWire.IsEnergized;
                if (isHot)
                    dc.DrawEllipse(ComponentRenderer.CreateRadialGlow(glowHex, "#00000000"), null, jDot.Position, 11, 11);

                double r = Math.Clamp(3.6 + refWire.StrokeWidth * 0.55, 4.4, 6.2);
                string fillHex = isHot ? brightHex : (theme.IsDark ? brightHex : theme.NameTagTextHex);
                Pen ring = ComponentRenderer.CreatePen(theme.CanvasBgHex, 1.1);
                dc.DrawEllipse(ComponentRenderer.CreateSolid(fillHex), ring, jDot.Position, r, r);
            }
        }

        if (CurrentMode == AppMode.Design && _selectedWire is not null)
        {
            DrawWireControlHandles(dc, _selectedWire, dpiScale);
        }

        if (CurrentMode == AppMode.Design && _wireStartTerminal is not null)
        {
            DrawDraftPolylinePreview(dc);
        }

        if (CurrentMode == AppMode.Design && _hoveredBranchSnapPoint.HasValue)
        {
            Point sp = _hoveredBranchSnapPoint.Value;
            string cyanHex = ThemeTokenCatalog.GetChromeTokens(theme.IsDark)["AccentCyanBrush"];
            dc.DrawEllipse(ComponentRenderer.CreateRadialGlow(WithAlpha(cyanHex, "AA"), WithAlpha(cyanHex, "00")), null, sp, 14, 14);
            dc.DrawEllipse(ComponentRenderer.CreateSolid(cyanHex), ComponentRenderer.CreatePen(theme.CanvasBgHex, 1.8), sp, 5.5, 5.5);
        }

        // _hitZones chỉ lưu thiết bị trong viewport +100px đệm (DEV-12, [VERIFY-20](a))
        _hitZones.Clear();
        bool isSimMode = CurrentMode == AppMode.Simulation;
        for (int i = 0; i < _components.Count; i++)
        {
            var comp = _components[i];
            if (!IsHeldOrActiveComponent(comp) && !visibleCanvasRect.IntersectsWith(comp.GetVisualBounds().ToWpf()))
                continue;

            ComponentRenderer.DrawComponent(
                dc,
                comp,
                isSelected: comp == _selectedComponent,
                isHovered: comp == _hoveredComponent,
                hoveredTerminal: _hoveredTerminal,
                activeWireStartTerminal: _wireStartTerminal,
                isSimulating: isSimMode,
                dpiScale: dpiScale,
                hitZones: _hitZones);
        }

        // Bóng mờ bán trong suốt (Visual Drag Ghost) bắt dính lưới khi kéo thiết bị từ Thư viện!
        if (_dragGhostComponent is not null && CurrentMode == AppMode.Design)
        {
            dc.PushOpacity(0.62);
            _ghostHitZonesScratch.Clear();
            ComponentRenderer.DrawComponent(
                dc, _dragGhostComponent, isSelected: true, isHovered: false,
                null, null, isSimulating: false, dpiScale: dpiScale, hitZones: _ghostHitZonesScratch);

            dc.DrawRoundedRectangle(null, GhostOutlinePen,
                new Rect(_dragGhostComponent.X - 3, _dragGhostComponent.Y - 3, _dragGhostComponent.Width + 6, _dragGhostComponent.Height + 6), 9, 9);
            dc.Pop();
        }

        if (_activeFault is not null)
        {
            DrawShortCircuitMarker(dc, _activeFault, dpiScale);
        }

        // Vẽ khung sáng Soi chéo (Cross-Probing) khi người dùng chọn ký hiệu trên cửa sổ Mạch nguyên lý
        if (!string.IsNullOrWhiteSpace(_crossProbedComponentId))
        {
            var cpComp = _components.FirstOrDefault(c => string.Equals(c.Id, _crossProbedComponentId, StringComparison.OrdinalIgnoreCase));
            if (cpComp is not null)
            {
                Rect vb = cpComp.GetVisualBounds().ToWpf();
                Rect ring = new(vb.X - 6, vb.Y - 6, vb.Width + 12, vb.Height + 12);
                string blueHex = ThemeTokenCatalog.GetChromeTokens(theme.IsDark)["AccentBlueBrush"];
                dc.DrawRoundedRectangle(ComponentRenderer.CreateSolid(WithAlpha(blueHex, "22")), ComponentRenderer.CreatePen(blueHex, 2.4), ring, 10, 10);
            }
        }

        // Vẽ vòng nổi bật chân/dây lỗi từ bảng kết quả Kiểm tra đấu dây (Netlist Check)
        if (_highlightedNetlistIssue is not null)
        {
            DrawNetlistIssueOverlay(dc, _highlightedNetlistIssue);
        }

        dc.Pop();

        if (_hoveredTerminal is not null)
        {
            DrawTerminalTooltipOverlay(dc, _hoveredTerminal, theme, dpiScale);
        }
    }

    private void DrawNetlistIssueOverlay(DrawingContext dc, NetlistIssueItem issue)
    {
        Terminal? FindTerm(string? compId, string? termId)
        {
            if (string.IsNullOrWhiteSpace(compId) || string.IsNullOrWhiteSpace(termId)) return null;
            var c = _components.FirstOrDefault(x => string.Equals(x.Id, compId, StringComparison.OrdinalIgnoreCase));
            return c?.GetTerminal(termId);
        }

        var tA = FindTerm(issue.FromComponentId, issue.FromTerminalId);
        var tB = FindTerm(issue.ToComponentId, issue.ToTerminalId);

        var tokens = ThemeTokenCatalog.GetChromeTokens(ThemeManager.CanvasColors.IsDark);
        string warnHex = tokens["AccentWarningBrush"];
        string dangerHex = tokens["DangerRedBrush"];

        if (issue.Kind == NetlistIssueKind.ExtraConnection && !string.IsNullOrWhiteSpace(issue.WiringWireId))
        {
            int badIdx = _wires.FindIndex(w => string.Equals(w.Id, issue.WiringWireId, StringComparison.OrdinalIgnoreCase));
            if (badIdx >= 0)
            {
                var badWire = _wires[badIdx];
                var geom = GetOrBuildWireGeometry(badWire, badIdx, ThemeManager.CanvasColors.IsDark, out _);
                dc.DrawGeometry(null, ComponentRenderer.CreatePen(WithAlpha(warnHex, "CC"), badWire.StrokeWidth + 6.0), geom);
            }
        }

        if (tA is not null && tB is not null && issue.Kind == NetlistIssueKind.MissingConnection)
        {
            dc.DrawLine(MissingConnDashPen, new Point(tA.CanvasX, tA.CanvasY), new Point(tB.CanvasX, tB.CanvasY));
        }

        string ringHex = issue.Kind == NetlistIssueKind.ExtraConnection ? warnHex : dangerHex;
        foreach (var t in new[] { tA, tB })
        {
            if (t is null) continue;
            Point pt = new(t.CanvasX, t.CanvasY);
            dc.DrawEllipse(ComponentRenderer.CreateRadialGlow(WithAlpha(ringHex, "AA"), "#00000000"), null, pt, 16, 16);
            dc.DrawEllipse(null, ComponentRenderer.CreatePen(ringHex, 2.4), pt, 9.0, 9.0);
        }
    }

    private void DrawDotGrid(DrawingContext dc, Rect screenCanvasRect, CanvasThemeColors theme)
    {
        if (ZoomScale < 0.42) return;

        bool showMinor = GridStep * ZoomScale >= 12.0;
        var gridBrush = GetCachedGridBrush(theme, showMinor);
        dc.DrawRectangle(gridBrush, null, Rect.Inflate(screenCanvasRect, GridStep, GridStep));
    }

    private void DrawWire(
        DrawingContext dc,
        WireModel wire,
        StreamGeometry geom,
        bool isHovered,
        bool isSelected,
        CanvasThemeColors theme)
    {
        if (geom.IsEmpty()) return;

        (string baseHex, string brightHex, string glowHex) = GetWirePaletteColors(wire.ColorPreset, theme.IsDark);
        double sw = wire.StrokeWidth;

        if (CurrentMode == AppMode.Simulation && wire.IsShortCircuitPath)
        {
            dc.DrawGeometry(null, GetCachedFaultGlowPen(Math.Max(9.0, sw + 6.5), _faultPulsePhase), geom);
            dc.DrawGeometry(null, ComponentRenderer.CreatePen("#EF4444", Math.Max(4.0, sw + 1.2)), geom);
            dc.DrawGeometry(null, GetCachedFaultDashPen(Math.Clamp(sw * 0.55, 1.5, 2.4), _dashPhase), geom);
            return;
        }

        if (CurrentMode == AppMode.Simulation && wire.HasCurrentFlow)
        {
            dc.DrawGeometry(null, ComponentRenderer.CreatePen(glowHex, sw + 6.0), geom);
            dc.DrawGeometry(null, ComponentRenderer.CreatePen(brightHex, sw + 0.8), geom);
            dc.DrawGeometry(null, GetCachedFlowDashPen(Math.Clamp(sw * 0.48, 1.2, 2.2), _dashPhase), geom);
            return;
        }

        if (CurrentMode == AppMode.Simulation && wire.IsEnergized)
        {
            dc.DrawGeometry(null, ComponentRenderer.CreatePen(glowHex, sw + 3.0), geom);
            dc.DrawGeometry(null, ComponentRenderer.CreatePen(brightHex, sw + 0.4), geom);
            return;
        }

        if (CurrentMode == AppMode.Design && isSelected)
        {
            string selHex = ThemeTokenCatalog.GetChromeTokens(theme.IsDark)["AccentBlueBrush"];
            dc.DrawGeometry(null, ComponentRenderer.CreatePen(WithAlpha(selHex, "77"), sw + 5.8), geom);
            dc.DrawGeometry(null, ComponentRenderer.CreatePen(brightHex, sw + 0.8), geom);
            return;
        }

        if (CurrentMode == AppMode.Design && isHovered)
        {
            string hovHex = ThemeTokenCatalog.GetChromeTokens(theme.IsDark)["AccentCyanBrush"];
            dc.DrawGeometry(null, ComponentRenderer.CreatePen(WithAlpha(hovHex, "44"), sw + 4.4), geom);
        }
        dc.DrawGeometry(null, ComponentRenderer.CreatePen(baseHex, isHovered ? sw + 0.6 : sw), geom);
    }

    private void DrawWireControlHandles(DrawingContext dc, WireModel wire, double dpiScale)
    {
        var theme = ThemeManager.CanvasColors;
        var tokens = ThemeTokenCatalog.GetChromeTokens(theme.IsDark);
        Brush plusBg = ComponentRenderer.CreateSolid(tokens["AccentPrimaryFillBrush"]);
        Pen plusRing = ComponentRenderer.CreatePen(theme.CanvasBgHex, 1.3);
        Brush vertexBg = ComponentRenderer.CreateSolid(tokens["AccentWarningBrush"]);
        Pen vertexRing = ComponentRenderer.CreatePen(theme.NameTagTextHex, 1.6);
        Brush vertexHalo = ComponentRenderer.CreateSolid(theme.CanvasBgHex);

        if (RoutingStyle == WireRoutingStyle.Curved)
        {
            // Chấm [+] nằm chính xác tại trung điểm t=0.5 trên mỗi nhịp đường cong mượt (tái dùng cache CubicBezierSpan)!
            var spans = GetOrComputeCurvedSpans(wire);

            foreach (var sp in spans)
            {
                DrawPlusHandle(dc, sp.MidPoint, plusBg, plusRing, dpiScale);
            }

            foreach (var wp in wire.Waypoints)
            {
                Point wpPt = wp.ToWpf();
                dc.DrawEllipse(vertexHalo, null, wpPt, 6.8, 6.8);
                dc.DrawEllipse(vertexBg, vertexRing, wpPt, 5.2, 5.2);
            }
            return;
        }

        // Chế độ Vuông góc (Orthogonal)
        var pts = wire.RoutedPoints;
        if (pts.Count < 2) return;

        for (int s = 0; s < pts.Count - 1; s++)
        {
            if (pts[s + 1].DistanceTo(pts[s]) < 18.0) continue;
            Point mid = new((pts[s].X + pts[s + 1].X) / 2.0, (pts[s].Y + pts[s + 1].Y) / 2.0);
            DrawPlusHandle(dc, mid, plusBg, plusRing, dpiScale);
        }

        for (int i = 1; i < pts.Count - 1; i++)
        {
            Point pt = pts[i].ToWpf();
            dc.DrawEllipse(vertexHalo, null, pt, 6.8, 6.8);
            dc.DrawEllipse(vertexBg, vertexRing, pt, 5.2, 5.2);
        }
    }

    private static void DrawPlusHandle(DrawingContext dc, Point center, Brush bg, Pen ring, double dpiScale)
    {
        dc.DrawEllipse(bg, ring, center, 6.2, 6.2);
        var plusFt = ComponentRenderer.FormatText("+", 9.2, PlusTypeface, Brushes.White, dpiScale);
        dc.DrawText(plusFt, new Point(center.X - plusFt.Width / 2.0, center.Y - plusFt.Height / 2.0 - 0.5));
    }

    private void DrawDraftPolylinePreview(DrawingContext dc)
    {
        if (_wireStartTerminal is null) return;

        var previewPts = new List<Point> { new(_wireStartTerminal.CanvasX, _wireStartTerminal.CanvasY) };
        previewPts.AddRange(_draftWaypoints);

        TerminalSide endSide = _hoveredTerminal?.EffectiveSide ?? TerminalSide.Top;
        Point anchor = previewPts[^1];
        Point targetPt;
        bool isExactTarget = false;

        if (_hoveredTerminal is not null && _hoveredTerminal != _wireStartTerminal)
        {
            targetPt = new Point(_hoveredTerminal.CanvasX, _hoveredTerminal.CanvasY);
            isExactTarget = true;
        }
        else if (_hoveredBranchSnapPoint.HasValue)
        {
            targetPt = _hoveredBranchSnapPoint.Value;
            isExactTarget = true;
        }
        else
        {
            targetPt = SnapIfEnabled(_currentCanvasMousePos, IsShiftDown());
        }

        Point? autoCorner = null;
        if (RoutingStyle == WireRoutingStyle.Orthogonal && !IsShiftDown())
        {
            var leg = ComputeAutoOrthogonalLegPoints(anchor, targetPt, _draftWaypoints.Count == 0 ? _wireStartTerminal.EffectiveSide : null);
            if (leg.Count == 2)
                autoCorner = leg[0];
            previewPts.AddRange(leg);
        }
        else
        {
            previewPts.Add(isExactTarget ? targetPt : SnapIfEnabled(_currentCanvasMousePos, IsShiftDown()));
        }

        var geom = WireRouter.BuildPreviewGeometry(previewPts, _wireStartTerminal.EffectiveSide, endSide, RoutingStyle);
        var (_, brightHex, _) = GetWirePaletteColors(ActiveWireColor, ThemeManager.IsEffectiveDark);

        Pen dashPen = GetCachedDraftDashPen(brightHex, ActiveWireStrokeWidth);
        dc.DrawGeometry(null, dashPen, geom);

        var theme = ThemeManager.CanvasColors;
        string cyanHex = ThemeTokenCatalog.GetChromeTokens(theme.IsDark)["AccentCyanBrush"];
        foreach (var wp in _draftWaypoints)
        {
            dc.DrawEllipse(ComponentRenderer.CreateSolid(cyanHex), ComponentRenderer.CreatePen(theme.CanvasBgHex, 1.3), wp, 4.5, 4.5);
        }
        if (autoCorner.HasValue)
        {
            dc.DrawEllipse(ComponentRenderer.CreateSolid(WithAlpha(cyanHex, "88")), ComponentRenderer.CreatePen(theme.CanvasBgHex, 1.0), autoCorner.Value, 3.6, 3.6);
        }
    }

    private void DrawShortCircuitMarker(DrawingContext dc, ShortCircuitFaultInfo fault, double dpiScale)
    {
        Point p = fault.FaultCanvasPoint.ToWpf();
        double pulse = (Math.Sin(_faultPulsePhase * 1.8) + 1.0) * 0.5;
        double outerRadius = 18.0 + pulse * 16.0;

        dc.DrawEllipse(ComponentRenderer.CreateRadialGlow("#AAEF4444", "#00EF4444"), null, p, outerRadius + 10, outerRadius + 10);
        dc.DrawEllipse(null, ComponentRenderer.CreatePen("#F87171", 2.4), p, outerRadius, outerRadius);
        dc.DrawEllipse(ComponentRenderer.CreateSolid("#DC2626"), ComponentRenderer.CreatePen("#FEF2F2", 2.0), p, 12, 12);

        var bolt = ComponentRenderer.FormatText("⚡", 12, ShortCircuitBoltTypeface, Brushes.White, dpiScale);
        dc.DrawText(bolt, new Point(p.X - bolt.Width / 2, p.Y - bolt.Height / 2));

        var tagFt = ComponentRenderer.FormatText(LocalizationManager.Get("Str.Vis.ShortPoint"), 10.5,
            ShortCircuitTagTypeface, Brushes.White, dpiScale);
        var tokens = ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);
        Rect callout = new(p.X - tagFt.Width / 2 - 8, p.Y - 42, tagFt.Width + 16, 22);
        dc.DrawRoundedRectangle(ComponentRenderer.CreateSolid(tokens["AccentDangerFillBrush"]), ComponentRenderer.CreatePen(tokens["DangerRedBrush"], 1.5), callout, 5, 5);
        dc.DrawText(tagFt, new Point(callout.X + 8, callout.Y + 3));
    }

    private void DrawTerminalTooltipOverlay(DrawingContext dc, Terminal term, CanvasThemeColors theme, double dpiScale)
    {
        Point screenPos = CanvasToScreen(new Point(term.CanvasX, term.CanvasY));
        string text = term.GetTooltipText();
        var ft = ComponentRenderer.FormatText(text, 11.5, TooltipTypeface, ComponentRenderer.CreateSolid(theme.TooltipTextHex), dpiScale);

        double padX = 10;
        double padY = 7;
        double boxW = ft.Width + padX * 2;
        double boxH = ft.Height + padY * 2;

        double x = screenPos.X + 16;
        double y = screenPos.Y - boxH - 10;
        if (x + boxW > ActualWidth - 8) x = screenPos.X - boxW - 14;
        if (y < 8) y = screenPos.Y + 16;

        Rect rect = new(x, y, boxW, boxH);
        string borderHex = ThemeTokenCatalog.GetChromeTokens(theme.IsDark)["AccentBlueBrush"];
        dc.DrawRoundedRectangle(ComponentRenderer.CreateSolid(theme.TooltipBgHex), ComponentRenderer.CreatePen(borderHex, 1.3), rect, 6, 6);
        dc.DrawText(ft, new Point(rect.X + padX, rect.Y + padY));
    }

    // =========================================================================
    // TƯƠNG TÁC NÚM XOAY AH3-3 & TÁCH DÂY TẠO NÚT RẼ NHÁNH (WIRE T-JUNCTION)
    // =========================================================================

    private static void UpdateAh3DialFromCanvasPoint(RotaryTimerAh3Component ah3, Point canvasPt)
    {
        Point center = ah3.TransformLocalPointToCanvas(ah3.Width / 2.0, ah3.Height / 2.0 + 4.0).ToWpf();
        double dx = canvasPt.X - center.X;
        double dy = canvasPt.Y - center.Y;
        if (dx * dx + dy * dy < 9.0) return;

        // Góc 0° ở 12 giờ, tăng dương theo chiều kim đồng hồ (bù góc xoay của thiết bị nếu đang xoay!)
        double rad = Math.Atan2(dx, -dy);
        double deg = rad * 180.0 / Math.PI - ah3.RotationAngle;
        ah3.SetDelayFromDialAngle(deg);
    }

    private bool TryFindWireBranchSnap(Point canvasPt, out WireModel bestWire, out Point bestPoint, out int bestSplitIdx)
    {
        bestWire = null!;
        bestPoint = canvasPt;
        bestSplitIdx = 0;

        double maxDist = 11.5 / Math.Max(0.6, ZoomScale);
        double minFound = maxDist;

        foreach (var wire in _wires)
        {
            double d = WireRouter.FindClosestPointOnWire(canvasPt, wire, RoutingStyle, out Point proj, out int idx);
            if (d < minFound)
            {
                // Bỏ qua nếu điểm bấm quá sát hai đầu mút (chân thiết bị sẽ xử lý trực tiếp)
                double dA = (proj - new Point(wire.TerminalA.CanvasX, wire.TerminalA.CanvasY)).Length;
                double dB = (proj - new Point(wire.TerminalB.CanvasX, wire.TerminalB.CanvasY)).Length;
                if (dA < 10.0 || dB < 10.0) continue;

                minFound = d;
                bestWire = wire;
                bestPoint = proj;
                bestSplitIdx = idx;
            }
        }

        return bestWire is not null;
    }

    public WireJunctionComponent SplitWireAtPoint(WireModel wire, Point splitPt, int splitIdx)
    {
        if (RoutingStyle == WireRoutingStyle.Orthogonal)
        {
            wire.EnsureEditableWaypoints();
            wire.SyncRoutedPointsFromWaypoints();
        }

        var junc = new WireJunctionComponent
        {
            CenterPoint = splitPt.FromWpf(),
            DotColorPreset = wire.ColorPreset
        };
        AttachComponentHooks(junc);
        _components.Add(junc);

        int clampedSplit = Math.Clamp(splitIdx, 0, wire.Waypoints.Count);
        var wpBefore = wire.Waypoints.Take(clampedSplit).ToList();
        var wpAfter = wire.Waypoints.Skip(clampedSplit).ToList();

        var w1 = new WireModel(wire.TerminalA, junc.NodeTerminal, wire.ColorPreset, wpBefore.Count > 0 ? wpBefore : null, wire.StrokeWidth);
        var w2 = new WireModel(junc.NodeTerminal, wire.TerminalB, wire.ColorPreset, wpAfter.Count > 0 ? wpAfter : null, wire.StrokeWidth);

        int origIndex = _wires.IndexOf(wire);
        if (origIndex >= 0)
        {
            _wires.RemoveAt(origIndex);
            _wires.Insert(origIndex, w2);
            _wires.Insert(origIndex, w1);
        }
        else
        {
            _wires.Add(w1);
            _wires.Add(w2);
        }

        if (_selectedWire == wire) SetSelection(null, null);
        if (_hoveredWire == wire) _hoveredWire = null;
        RebuildWireRoutes();
        return junc;
    }

    private void StartBranchFromWire(WireModel wire, Point clickCanvasPt)
    {
        if (CurrentMode != AppMode.Design) return;
        WireRouter.FindClosestPointOnWire(clickCanvasPt, wire, RoutingStyle, out Point proj, out int splitIdx);
        var junc = SplitWireAtPoint(wire, proj, splitIdx);
        _pendingCreatedJunction = junc;
        ActiveWireColor = wire.ColorPreset;
        ActiveWireStrokeWidth = wire.StrokeWidth;
        SetSelection(null, null);
        _wireStartTerminal = junc.NodeTerminal;
        _draftWaypoints.Clear();
        _draftHorizontalFirst = null;
        StatusMessageChanged?.Invoke(LocalizationManager.Get("Str.Status.BranchStarted"));
        InvalidateVisual();
    }

    /// <summary>
    /// Tự động dọn dẹp các nút rẽ nhánh (T-Junction) dư thừa:
    /// - Nếu chỉ còn 2 đoạn dây nối tiếp qua nút -> gộp liền lại thành 1 sợi dây duy nhất và xóa chấm Junction!
    /// - Nếu còn 0 hoặc 1 đoạn cụt -> xóa bỏ gọn gàng.
    /// </summary>
    public void CleanupRedundantJunctions()
    {
        bool changed = true;
        while (changed)
        {
            changed = false;
            var junctions = _components.OfType<WireJunctionComponent>().ToList();
            foreach (var junc in junctions)
            {
                if (junc == _pendingCreatedJunction) continue;

                var attached = _wires
                    .Where(w => w.TerminalA == junc.NodeTerminal || w.TerminalB == junc.NodeTerminal)
                    .ToList();

                if (attached.Count == 0)
                {
                    DetachComponentHooks(junc);
                    _components.Remove(junc);
                    changed = true;
                }
                else if (attached.Count == 1)
                {
                    _wires.Remove(attached[0]);
                    DetachComponentHooks(junc);
                    _components.Remove(junc);
                    changed = true;
                }
                else if (attached.Count == 2)
                {
                    var w1 = attached[0];
                    var w2 = attached[1];
                    Terminal endA = w1.TerminalA == junc.NodeTerminal ? w1.TerminalB : w1.TerminalA;
                    Terminal endB = w2.TerminalA == junc.NodeTerminal ? w2.TerminalB : w2.TerminalA;

                    var combinedWp = new List<SimPoint>();
                    if (w1.Waypoints.Count > 0)
                    {
                        var list1 = w1.TerminalB == junc.NodeTerminal ? w1.Waypoints : w1.Waypoints.AsEnumerable().Reverse().ToList();
                        combinedWp.AddRange(list1);
                    }
                    if (w2.Waypoints.Count > 0)
                    {
                        var list2 = w2.TerminalA == junc.NodeTerminal ? w2.Waypoints : w2.Waypoints.AsEnumerable().Reverse().ToList();
                        combinedWp.AddRange(list2);
                    }

                    _wires.Remove(w1);
                    _wires.Remove(w2);
                    if (endA != endB && !_wires.Any(w => w.Connects(endA, endB)))
                    {
                        _wires.Add(new WireModel(endA, endB, w1.ColorPreset, combinedWp.Count > 0 ? combinedWp : null, w1.StrokeWidth));
                    }

                    DetachComponentHooks(junc);
                    _components.Remove(junc);
                    changed = true;
                }
            }
        }
    }

    // =========================================================================
    // TOÁN HỌC BẮT DÍNH & VA CHẠM
    // =========================================================================

    private Point GetCurrentDraftAnchor() =>
        _draftWaypoints.Count > 0
            ? _draftWaypoints[^1]
            : new Point(_wireStartTerminal!.CanvasX, _wireStartTerminal.CanvasY);

    private void UpdateDraftOrthogonalDirection(Point rawCanvasPt)
    {
        Point anchor = GetCurrentDraftAnchor();
        double dx = Math.Abs(rawCanvasPt.X - anchor.X);
        double dy = Math.Abs(rawCanvasPt.Y - anchor.Y);

        if (dx < 8.0 && dy < 8.0)
        {
            // Khi kéo chuột quay lại gần điểm neo -> mở khóa để người dùng đổi hướng ngang/dọc tự nhiên
            _draftHorizontalFirst = null;
            return;
        }

        if (!_draftHorizontalFirst.HasValue)
        {
            _draftHorizontalFirst = dx >= dy;
        }
    }

    private List<Point> ComputeAutoOrthogonalLegPoints(Point anchor, Point target, TerminalSide? startSide)
    {
        double dx = Math.Abs(target.X - anchor.X);
        double dy = Math.Abs(target.Y - anchor.Y);
        if (dx <= 1.0 || dy <= 1.0)
            return [target];

        bool horizFirst = _draftHorizontalFirst ?? (startSide switch
        {
            TerminalSide.Left or TerminalSide.Right => true,
            TerminalSide.Top or TerminalSide.Bottom => false,
            _ => dx >= dy
        });

        Point corner = horizFirst
            ? new Point(target.X, anchor.Y)
            : new Point(anchor.X, target.Y);
        return [corner, target];
    }

    private Point SnapIfEnabled(Point pt, bool isShiftDown) =>
        SnapToGridEnabled && !isShiftDown ? new Point(Snap(pt.X), Snap(pt.Y)) : pt;

    private static bool IsShiftDown() =>
        Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift);

    private bool IsPointNearAnyWireHandle(WireModel wire, Point canvasPt)
    {
        double hitRadius = HandleHitRadius / Math.Max(0.6, ZoomScale);

        int wireIdx = _wires.IndexOf(wire);
        if (wireIdx >= 0)
        {
            GetOrBuildWireGeometry(wire, wireIdx, ThemeManager.CanvasColors.IsDark, out Rect bounds);
            if (!bounds.IsEmpty && !Rect.Inflate(bounds, hitRadius, hitRadius).Contains(canvasPt))
                return false;
        }

        if (RoutingStyle == WireRoutingStyle.Curved)
        {
            for (int i = 0; i < wire.Waypoints.Count; i++)
                if ((wire.Waypoints[i].ToWpf() - canvasPt).Length <= hitRadius) return true;
            var spans = GetOrComputeCurvedSpans(wire, wireIdx);
            for (int i = 0; i < spans.Count; i++)
                if ((spans[i].MidPoint - canvasPt).Length <= hitRadius) return true;
            return false;
        }

        var pts = wire.RoutedPoints;
        for (int i = 1; i < pts.Count - 1; i++)
            if ((pts[i].ToWpf() - canvasPt).Length <= hitRadius) return true;
        for (int s = 0; s < pts.Count - 1; s++)
        {
            Point mid = new((pts[s].X + pts[s + 1].X) / 2.0, (pts[s].Y + pts[s + 1].Y) / 2.0);
            if ((mid - canvasPt).Length <= hitRadius) return true;
        }
        return false;
    }

    public Point ScreenToCanvas(Point screenPt) =>
        new((screenPt.X - PanOffset.X) / ZoomScale, (screenPt.Y - PanOffset.Y) / ZoomScale);

    public Point CanvasToScreen(Point canvasPt) =>
        new(canvasPt.X * ZoomScale + PanOffset.X, canvasPt.Y * ZoomScale + PanOffset.Y);

    private static double Snap(double value) => Math.Round(value / GridStep) * GridStep;

    private Terminal? FindTerminalAt(Point canvasPt)
    {
        Terminal? best = null;
        double bestDist = TerminalHitRadius;

        foreach (var comp in _components)
        {
            foreach (var t in comp.Terminals)
            {
                double d = (new Point(t.CanvasX, t.CanvasY) - canvasPt).Length;
                if (d <= bestDist) { bestDist = d; best = t; }
            }
        }
        return best;
    }

    private ElectricalComponent? FindComponentAt(Point canvasPt)
    {
        for (int i = _components.Count - 1; i >= 0; i--)
        {
            var c = _components[i];
            if (c.GetVisualBounds().Contains(canvasPt.FromWpf()))
                return c;
        }
        return null;
    }

    private WireModel? FindWireAt(Point canvasPt)
    {
        bool isDark = ThemeManager.CanvasColors.IsDark;
        for (int i = _wires.Count - 1; i >= 0; i--)
        {
            var wire = _wires[i];
            var geom = GetOrBuildWireGeometry(wire, i, isDark, out Rect wireBounds);
            if (wireBounds.IsEmpty || !wireBounds.Contains(canvasPt))
                continue;
            if (geom.StrokeContains(WireHitTestPen, canvasPt))
                return wire;
        }
        return null;
    }

    private ComponentHitZone? FindHitZone(Point canvasPt)
    {
        for (int i = _hitZones.Count - 1; i >= 0; i--)
        {
            if (_hitZones[i].CanvasBounds.Contains(canvasPt))
                return _hitZones[i];
        }
        return null;
    }

    private static string WithAlpha(string hex, string alphaHex)
    {
        string clean = hex.TrimStart('#');
        if (clean.Length == 6) return $"#{alphaHex}{clean}";
        if (clean.Length == 8) return $"#{alphaHex}{clean[2..]}";
        return hex;
    }

    public static (string BaseHex, string BrightHex, string GlowHex) GetWirePaletteColors(WireColorPreset preset, bool isDark) => preset switch
    {
        WireColorPreset.Red_L1_DCPlus => ("#DC2626", "#FF4D4D", "#66EF4444"),
        WireColorPreset.Yellow_L2 => (isDark ? "#CA8A04" : "#B45309", "#FACC15", "#66FACC15"),
        WireColorPreset.Blue_L3 => ("#2563EB", "#60A5FA", "#663B82F6"),
        WireColorPreset.Black_N_DCMinus => (isDark ? "#6B655D" : "#24201C", isDark ? "#A8A095" : "#443F3A", "#557A7167"),
        WireColorPreset.Green_PE => ("#16A34A", "#4ADE80", "#6622C55E"),
        _ => ("#DC2626", "#FF4D4D", "#66EF4444")
    };
}
