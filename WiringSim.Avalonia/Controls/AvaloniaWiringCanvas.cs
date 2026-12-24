using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Threading;
using WiringSim.Avalonia.Helpers;
using WiringSim.Avalonia.Services;
using WiringSim.Core.Services;
using WiringSim.Models;
using WiringSim.Models.Components.Control;
using WiringSim.Models.Components.Loads;
using WiringSim.Models.Components.Sources;
using WiringSim.Models.Enums;
using WiringSim.Models.Serialization;
using WiringSim.Simulation;

namespace WiringSim.Avalonia.Controls;

/// <summary>
/// Canvas đi dây &amp; mô phỏng đa nền tảng (Avalonia 11 / Skia) tối ưu cho màn hình cảm ứng Android (Landscape) lẫn chuột Desktop:
/// - 1 ngón chạm: chọn/kéo thiết bị, bật/tắt MCB/MCCB/cầu dao/công tắc, nhấn giữ/nhả nút nhấn LA38, E-Stop, cảm biến.
/// - Nối dây thân thiện ngón tay: bán kính bắt dính chân đấu nối >= 18px trên cảm ứng; hỗ trợ cả kéo A->B lẫn chạm A rồi chạm B.
/// - 2 ngón tay: chụm/mở để Zoom (Pinch) và kéo 2 ngón để Pan mượt mà.
/// </summary>
public sealed class AvaloniaWiringCanvas : Control
{
    private const double GridStep = 20.0;
    private const double MinZoom = 0.25;
    private const double MaxZoom = 3.0;
    private const double TouchTerminalHitRadiusPx = 18.0;
    private const double MouseTerminalHitRadiusPx = 12.0;

    private abstract record UndoEntry;
    private sealed record FullJsonUndoEntry(string Json) : UndoEntry;
    private sealed record ComponentTransformUndoEntry(
        string ComponentId,
        double BeforeX,
        double BeforeY,
        int BeforeRotation,
        double AfterX,
        double AfterY,
        int AfterRotation) : UndoEntry;

    private sealed record CachedWireGeometry(
        int RouteVersion,
        int JumpsVersion,
        WireRoutingStyle Style,
        int BundleSlot,
        bool IsDark,
        StreamGeometry Geometry,
        Rect Bounds);

    private readonly List<ElectricalComponent> _components = new();
    private readonly List<WireModel> _wires = new();
    private readonly List<ComponentHitZone> _hitZones = new();
    private readonly Dictionary<WireModel, CachedWireGeometry> _wireGeometryCache = new();
    private readonly List<WireModel> _wireCachePruneScratch = new();
    private readonly Stack<UndoEntry> _undoStack = new();
    private readonly Stack<UndoEntry> _redoStack = new();

    private WireTopologyAnalysis _topology = new();
    private int _topologyVersion = 1;
    private bool _topologyDirty;
    private ShortCircuitFaultInfo? _activeFault;

    private ElectricalComponent? _selectedComponent;
    private WireModel? _selectedWire;
    private ElectricalComponent? _hoveredComponent;
    private Terminal? _hoveredTerminal;
    private Terminal? _wireStartTerminal;
    private Point _pointerCanvasPt;
    private bool _wireStartedByDrag;

    // Rẽ nhánh trực tiếp từ/vào thân dây (T-Junction) & bắt dính từ tính (Magnetic Snap)
    private WireModel? _pendingWireDragBranchSource;
    private Point _pendingWireDragStartCanvasPt;
    private WireJunctionComponent? _pendingCreatedJunction;
    private WireModel? _hoveredBranchWire;
    private Point? _hoveredBranchSnapPoint;
    private int _hoveredBranchSplitIndex;
    private bool _snapSnapshotCapturedForBranch;

    // Multi-touch state (keyed by Pointer.Id)
    private readonly Dictionary<int, Point> _activePointers = new();
    private bool _isMultiTouchNavigating;
    private Point _prevPinchMid;
    private double _prevPinchDist;

    // Single-pointer interaction state
    private int _primaryPointerId = -1;
    private Point _pressScreenPt;
    private Point _lastPanScreenPt;
    private bool _isPanning;
    private bool _isDraggingComponent;
    private ElectricalComponent? _draggingComponent;
    private Vector _dragComponentOffset;
    private bool _dragMovedSignificantly;
    private double _dragStartX;
    private double _dragStartY;
    private int _dragStartRotation;
    private bool _hasPendingDragMove;
    private Point _pendingDragCanvasPt;
    private bool _dragMoveFlushScheduled;
    private int _dragFlushGeneration;
    private int _scheduledDragFlushGeneration;
    private Action<TimeSpan>? _dragFlushRafCallback;
    private Action? _dragFlushPostCallback;

    // Interactive simulation hold/dial state
    private ElectricalComponent? _heldComponent;
    private string? _heldActionId;
    private RotaryTimerAh3Component? _draggingAh3;

    // Double-tap tracking
    private DateTime _lastTapTime = DateTime.MinValue;
    private Point _lastTapScreenPt;
    private ElectricalComponent? _lastTappedComponent;

    // Long-press tracking (single reusable DispatcherTimer, 0 B alloc in OnPointerMoved)
    private const double LongPressSlopSquaredPx = 100.0; // 10 dp slop squared
    private readonly DispatcherTimer _longPressTimer;
    private int _longPressPointerId = -1;
    private Point _longPressStartScreenPt;
    private Point _longPressStartCanvasPt;
    private ElectricalComponent? _longPressTargetComponent;
    private WireModel? _longPressTargetWire;
    private bool _longPressTriggered;

    // Animation loop (60-120 FPS VSync via TopLevel.RequestAnimationFrame + 8ms fallback timer)
    private readonly DispatcherTimer _animTimer;
    private readonly Action<TimeSpan> _animationRafCallback;
    private bool _isAttached;
    private bool _isAnimationRunning;
    private bool _rafScheduled;
    private int _rafGeneration;
    private int _scheduledRafGeneration;
    private TopLevel? _rafTopLevel;
    private int _inFlightRafCount;
    private bool _isActivelyAnimating;
    private int _lastDiscreteSimVisualHash;
    private double _dashPhase;
    private double _faultPulsePhase;
    private DateTime _lastAnimTime = DateTime.UtcNow;

    private static readonly Typeface BadgeTypeface = new(AppFonts.Inter, FontStyle.Normal, FontWeight.Bold, FontStretch.Normal);

    private static readonly Dictionary<(string GridDotHex, string MajorGridDotHex, bool ShowMinor), DrawingBrush> GridBrushCache = new();
    private static readonly Dictionary<(int ThicknessTenths, int PhaseStep), IPen> FlowDashPenCache = new();
    private static readonly Dictionary<(int ThicknessTenths, int PhaseStep), IPen> FaultDashPenCache = new();
    private static readonly Dictionary<(int ThicknessTenths, byte AlphaBucket), IPen> FaultGlowPenCache = new();
    private static readonly Dictionary<(string Hex, int ThicknessTenths, int PhaseStep), IPen> DraftDashPenCache = new();

    private static IPen GetCachedFlowDashPen(double thickness, double dashPhase)
    {
        const double period = 8.0; // [2.5, 5.5]
        double wrapped = ((dashPhase % period) + period) % period;
        int phaseStep = (int)Math.Floor(wrapped * 4.0) % 32;
        int thickTenths = (int)Math.Round(thickness * 10.0);
        var key = (thickTenths, phaseStep);
        if (FlowDashPenCache.TryGetValue(key, out var cached))
            return cached;

        var p = new ImmutablePen(
            ComponentRenderer.CreateSolid("#FFFFFF"),
            thickTenths / 10.0,
            new ImmutableDashStyle([2.5, 5.5], phaseStep * 0.25),
            PenLineCap.Round,
            PenLineJoin.Round);
        FlowDashPenCache[key] = p;
        return p;
    }

    private static IPen GetCachedFaultDashPen(double thickness, double dashPhase)
    {
        const double period = 6.0; // [3.0, 3.0]
        double wrapped = ((dashPhase % period) + period) % period;
        int phaseStep = (int)Math.Floor(wrapped * 4.0) % 24;
        int thickTenths = (int)Math.Round(thickness * 10.0);
        var key = (thickTenths, phaseStep);
        if (FaultDashPenCache.TryGetValue(key, out var cached))
            return cached;

        var p = new ImmutablePen(
            ComponentRenderer.CreateSolid("#FEF2F2"),
            thickTenths / 10.0,
            new ImmutableDashStyle([3.0, 3.0], phaseStep * 0.25),
            PenLineCap.Round,
            PenLineJoin.Round);
        FaultDashPenCache[key] = p;
        return p;
    }

    private static IPen GetCachedFaultGlowPen(double thickness, double pulsePhase)
    {
        double pulse = 0.55 + 0.45 * Math.Sin(pulsePhase * 2.0);
        byte alpha = (byte)(((int)(160 * pulse + 60) / 4) * 4);
        int thickTenths = (int)Math.Round(thickness * 10.0);
        var key = (thickTenths, alpha);
        if (FaultGlowPenCache.TryGetValue(key, out var cached))
            return cached;

        var faultBrush = new ImmutableSolidColorBrush(Color.FromArgb(alpha, 239, 68, 68));
        var p = new ImmutablePen(faultBrush, thickTenths / 10.0, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        FaultGlowPenCache[key] = p;
        return p;
    }

    private static IPen GetCachedDraftDashPen(string brightHex, double thickness, double dashPhase)
    {
        const double period = 8.5; // [5.0, 3.5]
        double wrapped = ((dashPhase % period) + period) % period;
        int phaseStep = (int)Math.Floor(wrapped * 2.0) % 17;
        int thickTenths = (int)Math.Round(thickness * 10.0);
        var key = (brightHex, thickTenths, phaseStep);
        if (DraftDashPenCache.TryGetValue(key, out var cached))
            return cached;

        var p = new ImmutablePen(
            ComponentRenderer.CreateSolid(brightHex),
            thickTenths / 10.0,
            new ImmutableDashStyle([5.0, 3.5], phaseStep * 0.5),
            PenLineCap.Round,
            PenLineJoin.Round);
        DraftDashPenCache[key] = p;
        return p;
    }

    private static DrawingBrush GetCachedGridBrush(CanvasThemeColors theme, bool showMinor)
    {
        var key = (theme.GridDotHex, theme.MajorGridDotHex, showMinor);
        if (GridBrushCache.TryGetValue(key, out var cached))
            return cached;

        const double tile = GridStep * 5.0; // 100 canvas units
        const double pad = 10.0;            // Dịch tâm tile để chấm major nằm trọn trong [0, 100) x [0, 100), không bị cắt mép
        var minorBrush = ComponentRenderer.CreateSolid(theme.GridDotHex);
        var majorBrush = ComponentRenderer.CreateSolid(theme.MajorGridDotHex);

        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing
        {
            Brush = Brushes.Transparent,
            Geometry = new RectangleGeometry(new Rect(0, 0, tile, tile))
        });

        const double majorR = 1.7;
        group.Children.Add(new GeometryDrawing
        {
            Brush = majorBrush,
            Geometry = new EllipseGeometry(new Rect(pad - majorR, pad - majorR, majorR * 2.0, majorR * 2.0))
        });

        if (showMinor)
        {
            const double minorR = 1.05;
            var minorGeom = new GeometryGroup();
            for (int ix = 0; ix < 5; ix++)
            {
                for (int iy = 0; iy < 5; iy++)
                {
                    if (ix == 0 && iy == 0) continue;
                    double cx = pad + ix * GridStep;
                    double cy = pad + iy * GridStep;
                    minorGeom.Children.Add(new EllipseGeometry(new Rect(cx - minorR, cy - minorR, minorR * 2.0, minorR * 2.0)));
                }
            }

            group.Children.Add(new GeometryDrawing
            {
                Brush = minorBrush,
                Geometry = minorGeom
            });
        }

        var brush = new DrawingBrush(group)
        {
            TileMode = TileMode.Tile,
            SourceRect = new RelativeRect(0, 0, tile, tile, RelativeUnit.Absolute),
            DestinationRect = new RelativeRect(0, 0, tile, tile, RelativeUnit.Absolute),
            Stretch = Stretch.None
        };
        GridBrushCache[key] = brush;
        return brush;
    }

    public IReadOnlyList<ElectricalComponent> Components => _components;
    public IReadOnlyList<WireModel> Wires => _wires;
    public ElectricalComponent? SelectedComponent => _selectedComponent;
    public WireModel? SelectedWire => _selectedWire;
    public bool CanUndo => _undoStack.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;

    private AppMode _currentMode = AppMode.Design;
    public AppMode CurrentMode
    {
        get => _currentMode;
        set
        {
            if (_currentMode == value) return;
            _currentMode = value;
            if (_currentMode == AppMode.Simulation)
            {
                _lastDiscreteSimVisualHash = ComputeDiscreteSimVisualHash();
                WakeAnimationLoop();
            }
            else
            {
                _rafGeneration++;
                _animTimer.Stop();
                _rafScheduled = false;
                _isActivelyAnimating = false;
            }
        }
    }
    public WireColorPreset ActiveWireColor { get; set; } = WireColorPreset.Red_L1_DCPlus;
    public double ActiveWireStrokeWidth { get; set; } = WireModel.DefaultControlStrokeWidth;
    public WireRoutingStyle RoutingStyle { get; set; } = WireRoutingStyle.Orthogonal;
    public bool SnapToGridEnabled { get; set; } = true;

    public double ZoomScale { get; private set; } = 1.0;
    public Vector PanOffset { get; private set; } = new(40, 30);

    public event Action? CircuitModified;
    public event Action? SelectionChanged;
    public event Action? UserInteractedInSimulation;
    public event Action<string>? StatusMessageChanged;
    public event Action<double>? ZoomChanged;
    public event Action<VfdComponent>? VfdControlRequested;
    public event Action<PlcControllerComponent>? PlcControlRequested;
    public event Action<ElectricalComponent>? ComponentLongPressed;
    public event Action<WireModel, Point>? WireLongPressed;

    public AvaloniaWiringCanvas()
    {
        ClipToBounds = true;
        Focusable = true;

        _animationRafCallback = OnAnimationFrame;
        _animTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(8)
        };
        _animTimer.Tick += OnAnimationFallbackTick;

        _longPressTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(480)
        };
        _longPressTimer.Tick += OnLongPressTimerTick;

        // Also support native PinchGestureEvent if platform raises it
        AddHandler(Gestures.PinchEvent, OnPinchGesture);
    }

    private void OnCanvasThemeChanged()
    {
        _wireGeometryCache.Clear();
        InvalidateVisual();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _isAttached = true;
        ThemeManager.ThemeChanged -= OnCanvasThemeChanged;
        ThemeManager.ThemeChanged += OnCanvasThemeChanged;
        LocalizationManager.LanguageChanged -= InvalidateVisual;
        LocalizationManager.LanguageChanged += InvalidateVisual;
        WakeAnimationLoop();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _isAttached = false;
        _rafGeneration++;
        _animTimer.Stop();
        CancelLongPress();
        _longPressTriggered = false;
        _rafScheduled = false;
        _rafTopLevel = null;
        _inFlightRafCount = 0;
        _isActivelyAnimating = false;
        ThemeManager.ThemeChanged -= OnCanvasThemeChanged;
        LocalizationManager.LanguageChanged -= InvalidateVisual;
        ResetInteractionState();
    }

    public void ResetInteractionState()
    {
        CancelLongPress();
        _longPressTriggered = false;
        CancelDraftWire();
        ReleaseHeldComponent();
        _isDraggingComponent = false;
        _draggingComponent = null;
        _dragMovedSignificantly = false;
        _hasPendingDragMove = false;
        _dragMoveFlushScheduled = false;
        _dragFlushGeneration++;
        _draggingAh3 = null;
        _isPanning = false;
        _isMultiTouchNavigating = false;
        _activePointers.Clear();
        _primaryPointerId = -1;
        _pendingWireDragBranchSource = null;
        if (_topologyDirty)
            RefreshWireTopology();
    }

    private void CancelLongPress()
    {
        _longPressTimer.Stop();
        _longPressPointerId = -1;
        _longPressTargetComponent = null;
        _longPressTargetWire = null;
    }

    private void BeginLongPress(int pointerId, Point screenPt, Point canvasPt, ElectricalComponent? comp, WireModel? wire)
    {
        CancelLongPress();
        _longPressTriggered = false;
        _longPressPointerId = pointerId;
        _longPressStartScreenPt = screenPt;
        _longPressStartCanvasPt = canvasPt;
        _longPressTargetComponent = comp;
        _longPressTargetWire = wire;
        _longPressTimer.Start();
    }

    private void OnLongPressTimerTick(object? sender, EventArgs e)
    {
        _longPressTimer.Stop();

        if (_isMultiTouchNavigating || _activePointers.Count >= 2 || _wireStartTerminal is not null || _heldComponent is not null || _draggingAh3 is not null)
        {
            CancelLongPress();
            return;
        }

        var targetComp = _longPressTargetComponent;
        var targetWire = _longPressTargetWire;
        Point targetCanvasPt = _longPressStartCanvasPt;

        _longPressPointerId = -1;
        _longPressTargetComponent = null;
        _longPressTargetWire = null;

        if (targetComp is not null && _components.Contains(targetComp))
        {
            _longPressTriggered = true;
            _isDraggingComponent = false;
            _draggingComponent = null;
            _hasPendingDragMove = false;
            _dragMoveFlushScheduled = false;
            _dragFlushGeneration++;
            _pendingWireDragBranchSource = null;
            _isPanning = false;
            SelectComponent(targetComp);
            InvalidateVisual();
            ComponentLongPressed?.Invoke(targetComp);
            return;
        }

        if (targetWire is not null && _wires.Contains(targetWire))
        {
            _longPressTriggered = true;
            _isDraggingComponent = false;
            _draggingComponent = null;
            _hasPendingDragMove = false;
            _dragMoveFlushScheduled = false;
            _dragFlushGeneration++;
            _pendingWireDragBranchSource = null;
            _isPanning = false;
            SelectWire(targetWire);
            InvalidateVisual();
            WireLongPressed?.Invoke(targetWire, targetCanvasPt);
        }
    }

    public void SetAnimationRunning(bool running)
    {
        _isAnimationRunning = running;
        if (running)
        {
            _lastAnimTime = DateTime.UtcNow;
            _lastDiscreteSimVisualHash = ComputeDiscreteSimVisualHash();
            WakeAnimationLoop();
        }
        else
        {
            _rafGeneration++;
            _animTimer.Stop();
            _rafScheduled = false;
            _isActivelyAnimating = false;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Được MainView gọi sau mỗi nhịp mô phỏng: bỏ qua InvalidateVisual chồng chéo khi nhịp animation 60-120 FPS
    /// đang tự vẽ; khi mạch đứng yên thì chỉ vẽ lại &amp; đánh thức vòng RAF nếu có trạng thái rời rạc hoặc animation mới phát sinh.
    /// </summary>
    public void NotifySimulationTickCompleted()
    {
        if (CurrentMode != AppMode.Simulation) return;

        int nextHash = ComputeDiscreteSimVisualHash();
        bool stateChanged = nextHash != _lastDiscreteSimVisualHash;
        _lastDiscreteSimVisualHash = nextHash;

        if (_isAnimationRunning && _isActivelyAnimating)
            return;

        if (stateChanged || HasPotentialActiveAnimation())
        {
            if (stateChanged)
                InvalidateVisual();
            WakeAnimationLoop();
        }
    }

    private void WakeAnimationLoop()
    {
        if (!_isAnimationRunning || !_isAttached || CurrentMode != AppMode.Simulation)
            return;
        if (!_isActivelyAnimating && !_rafScheduled && !_animTimer.IsEnabled)
            _lastAnimTime = DateTime.UtcNow;
        ScheduleNextAnimationFrame();
    }

    private void NotifyUserInteractedInSimulation()
    {
        UserInteractedInSimulation?.Invoke();
        WakeAnimationLoop();
    }

    private bool HasPotentialActiveAnimation()
    {
        if (_activeFault is not null)
            return true;

        for (int i = 0; i < _wires.Count; i++)
        {
            var w = _wires[i];
            if (w.HasCurrentFlow || w.IsShortCircuitPath)
                return true;
        }

        for (int i = 0; i < _components.Count; i++)
        {
            switch (_components[i])
            {
                case Motor1PhaseComponent m1 when m1.IsRunning || m1.CurrentRpmRatio > 0.005:
                case Motor3PhaseBaseComponent m3 when (m3.RotationDirection != 0 && !m3.IsPhaseLost) || Math.Abs(m3.CurrentAngularVelocity) > 0.5:
                case PlcControllerComponent plc when plc.IsDownloading || plc.HasOutputShortFault || plc.HasCompileError || plc.CpuState == PlcCpuState.Error:
                case TimerOnDelayComponent tm when tm.IsCountingActive:
                case RotaryTimerAh3Component ah3 when ah3.IsCoilEnergized && !ah3.IsTimeUp:
                case VfdComponent vfd when vfd.IsRunning:
                    return true;
            }
        }

        return false;
    }

    private void ScheduleNextAnimationFrame()
    {
        if (!_isAnimationRunning || !_isAttached || CurrentMode != AppMode.Simulation) return;

        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is not null)
        {
            if (_animTimer.IsEnabled) _animTimer.Stop();
            if (_rafScheduled) return;
            _rafScheduled = true;
            _scheduledRafGeneration = _rafGeneration;
            if (ReferenceEquals(_rafTopLevel, topLevel) && _inFlightRafCount > 0)
                return;
            _rafTopLevel = topLevel;
            _inFlightRafCount++;
            topLevel.RequestAnimationFrame(_animationRafCallback);
        }
        else if (!_animTimer.IsEnabled)
        {
            _animTimer.Start();
        }
    }

    private void OnAnimationFrame(TimeSpan _)
    {
        if (_inFlightRafCount > 0) _inFlightRafCount--;
        if (_scheduledRafGeneration != _rafGeneration) return;
        if (!_rafScheduled) return;
        _rafScheduled = false;
        if (!_isAnimationRunning || !_isAttached || CurrentMode != AppMode.Simulation) return;

        bool needsRedraw = StepAnimationFrame(out bool hasActiveAnimation);
        if (needsRedraw || hasActiveAnimation)
            ScheduleNextAnimationFrame();
    }

    private void OnAnimationFallbackTick(object? sender, EventArgs e)
    {
        if (!_isAnimationRunning || !_isAttached || CurrentMode != AppMode.Simulation)
        {
            _animTimer.Stop();
            return;
        }

        bool needsRedraw = StepAnimationFrame(out bool hasActiveAnimation);
        if (!needsRedraw && !hasActiveAnimation)
        {
            _animTimer.Stop();
            return;
        }

        if (TopLevel.GetTopLevel(this) is not null)
        {
            _animTimer.Stop();
            ScheduleNextAnimationFrame();
        }
    }

    public void SetActiveFault(ShortCircuitFaultInfo? fault)
    {
        _activeFault = fault;
        if (fault is not null)
            WakeAnimationLoop();
        InvalidateVisual();
    }

    public void LoadCircuit(
        IEnumerable<ElectricalComponent> components,
        IEnumerable<WireModel> wires,
        bool autoFit = true,
        bool clearHistory = true)
    {
        ResetInteractionState();
        _selectedComponent = null;
        _selectedWire = null;
        _hoveredComponent = null;
        _hoveredTerminal = null;
        _activeFault = null;

        _components.Clear();
        _components.AddRange(components);
        _wires.Clear();
        _wireGeometryCache.Clear();
        _wires.AddRange(wires);

        if (clearHistory)
        {
            _undoStack.Clear();
            _redoStack.Clear();
        }

        RebuildWireRoutes();

        if (autoFit)
        {
            Dispatcher.UIThread.Post(FitToContent, DispatcherPriority.Loaded);
        }

        SelectionChanged?.Invoke();
        CircuitModified?.Invoke();
        InvalidateVisual();
    }

    public void ClearCircuit()
    {
        PushUndoSnapshot();
        LoadCircuit(Array.Empty<ElectricalComponent>(), Array.Empty<WireModel>(), autoFit: false, clearHistory: false);
    }

    public ElectricalComponent AddComponentAtViewportCenter(PaletteItemDescriptor descriptor)
    {
        PushUndoSnapshot();
        var comp = descriptor.Factory();
        comp.DisplayName = GenerateNextDisplayName(descriptor.DefaultTagPrefix);

        Point centerCanvas = ScreenToCanvas(new Point(
            Bounds.Width > 40 ? Bounds.Width / 2.0 : 400.0,
            Bounds.Height > 40 ? Bounds.Height / 2.0 : 240.0));

        double x = centerCanvas.X - comp.Width / 2.0;
        double y = centerCanvas.Y - comp.Height / 2.0;

        // Slightly offset if another component sits right there
        int bump = 0;
        while (_components.Any(c => Math.Abs(c.X - x) < 18 && Math.Abs(c.Y - y) < 18) && bump < 12)
        {
            x += 20;
            y += 20;
            bump++;
        }

        if (SnapToGridEnabled)
        {
            x = Snap(x);
            y = Snap(y);
        }

        comp.X = x;
        comp.Y = y;
        _components.Add(comp);
        SelectComponent(comp);
        RebuildWireRoutes();
        CircuitModified?.Invoke();
        InvalidateVisual();
        return comp;
    }

    public void RotateSelectedComponent()
    {
        if (CurrentMode != AppMode.Design || _selectedComponent is null)
            return;

        var comp = _selectedComponent;
        double x = comp.X;
        double y = comp.Y;
        int beforeRot = comp.RotationAngle;
        comp.RotateCW();
        _undoStack.Push(new ComponentTransformUndoEntry(comp.Id, x, y, beforeRot, comp.X, comp.Y, comp.RotationAngle));
        _redoStack.Clear();
        WireRouter.RouteDirtyWires(_wires, _components, comp);
        RefreshWireTopology();
        CircuitModified?.Invoke();
        InvalidateVisual();
    }

    public void DeleteSelected()
    {
        if (CurrentMode != AppMode.Design)
            return;

        if (_selectedWire is not null)
        {
            PushUndoSnapshot();
            _wires.Remove(_selectedWire);
            _selectedWire = null;
            CleanupRedundantJunctions();
            RebuildWireRoutes();
            SelectionChanged?.Invoke();
            CircuitModified?.Invoke();
            InvalidateVisual();
        }
        else if (_selectedComponent is not null)
        {
            PushUndoSnapshot();
            var toRemove = _selectedComponent;
            _wires.RemoveAll(w => w.TerminalA.Owner == toRemove || w.TerminalB.Owner == toRemove);
            _components.Remove(toRemove);
            _selectedComponent = null;
            CleanupRedundantJunctions();
            RebuildWireRoutes();
            SelectionChanged?.Invoke();
            CircuitModified?.Invoke();
            InvalidateVisual();
        }
    }

    public void PushUndoSnapshotForExternalEdit()
    {
        if (CurrentMode == AppMode.Design)
            PushUndoSnapshot();
    }

    public void CommitExternalCircuitChange(string? statusMessage = null, bool rebuildRoutes = true, bool markModified = true)
    {
        if (!string.IsNullOrWhiteSpace(statusMessage))
            StatusMessageChanged?.Invoke(statusMessage);

        if (rebuildRoutes)
            RebuildWireRoutes();
        else
            RefreshWireTopology();

        if (markModified)
            CircuitModified?.Invoke();

        InvalidateVisual();
    }

    public void StartBranchWireFromSheet(WireModel wire, Point canvasPt)
    {
        if (CurrentMode != AppMode.Design || !_wires.Contains(wire))
            return;

        CancelLongPress();
        _longPressTriggered = false;
        StartBranchFromWire(wire, canvasPt);
        _wireStartedByDrag = false;
    }

    public void AddWireWaypointAt(WireModel wire, Point canvasPt)
    {
        if (CurrentMode != AppMode.Design || !_wires.Contains(wire))
            return;

        PushUndoSnapshot();
        if (RoutingStyle == WireRoutingStyle.Curved)
        {
            int spanIdx = WireRouter.FindNearestSpanIndex(canvasPt, wire, WireRoutingStyle.Curved, out Point onCurve);
            Point insertPt = SnapToGridEnabled ? new Point(Snap(onCurve.X), Snap(onCurve.Y)) : onCurve;
            wire.Waypoints.Insert(Math.Clamp(spanIdx, 0, wire.Waypoints.Count), insertPt.FromAvalonia());
            wire.SyncRoutedPointsFromWaypoints();
        }
        else
        {
            wire.EnsureEditableWaypoints();
            wire.SyncRoutedPointsFromWaypoints();
            int segIdx = WireRouter.FindNearestSegmentIndex(canvasPt, wire.RoutedPoints.ToAvaloniaList(), out Point proj);
            Point insertPt = SnapToGridEnabled ? new Point(Snap(proj.X), Snap(proj.Y)) : proj;
            wire.Waypoints.Insert(Math.Clamp(segIdx, 0, wire.Waypoints.Count), insertPt.FromAvalonia());
            wire.SyncRoutedPointsFromWaypoints();
        }

        RefreshWireTopology();
        CircuitModified?.Invoke();
        InvalidateVisual();
    }

    public void RemoveNearestWireWaypoint(WireModel wire, Point canvasPt)
    {
        if (CurrentMode != AppMode.Design || !_wires.Contains(wire) || wire.Waypoints.Count == 0)
            return;

        PushUndoSnapshot();
        int bestIdx = 0;
        double bestDist = double.MaxValue;
        for (int i = 0; i < wire.Waypoints.Count; i++)
        {
            double d = Point.Distance(wire.Waypoints[i].ToAvalonia(), canvasPt);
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

    public void ResetWireToAutoRoute(WireModel wire)
    {
        if (CurrentMode != AppMode.Design || !_wires.Contains(wire))
            return;

        PushUndoSnapshot();
        wire.ClearManualWaypoints();
        RebuildWireRoutes();
        CircuitModified?.Invoke();
        InvalidateVisual();
    }

    public void DeleteWire(WireModel wire)
    {
        if (CurrentMode != AppMode.Design || !_wires.Contains(wire))
            return;

        PushUndoSnapshot();
        _wires.Remove(wire);
        if (ReferenceEquals(_selectedWire, wire))
            _selectedWire = null;
        CleanupRedundantJunctions();
        RebuildWireRoutes();
        SelectionChanged?.Invoke();
        CircuitModified?.Invoke();
        InvalidateVisual();
    }

    public void Undo()
    {
        if (CurrentMode != AppMode.Design || _undoStack.Count == 0)
            return;

        var entry = _undoStack.Pop();
        if (entry is ComponentTransformUndoEntry transform)
        {
            var comp = _components.FirstOrDefault(c => string.Equals(c.Id, transform.ComponentId, StringComparison.OrdinalIgnoreCase));
            if (comp is not null)
            {
                comp.X = transform.BeforeX;
                comp.Y = transform.BeforeY;
                comp.RotationAngle = transform.BeforeRotation;
                _redoStack.Push(transform);
                WireRouter.RouteDirtyWires(_wires, _components, comp);
                RefreshWireTopology();
                CircuitModified?.Invoke();
                InvalidateVisual();
                return;
            }
            // Nếu không tìm thấy thiết bị do trạng thái đã thay đổi, thử mục tiếp theo
            Undo();
            return;
        }

        if (entry is FullJsonUndoEntry full)
        {
            string currentJson = CircuitSerializer.SerializeToJsonString(_components, _wires, "UndoSnap", indented: false, includeTimestamp: false);
            _redoStack.Push(new FullJsonUndoEntry(currentJson));

            var (comps, wires, _) = CircuitSerializer.DeserializeFromJsonString(full.Json);
            LoadCircuit(comps, wires, autoFit: false, clearHistory: false);
        }
    }

    public void Redo()
    {
        if (CurrentMode != AppMode.Design || _redoStack.Count == 0)
            return;

        var entry = _redoStack.Pop();
        if (entry is ComponentTransformUndoEntry transform)
        {
            var comp = _components.FirstOrDefault(c => string.Equals(c.Id, transform.ComponentId, StringComparison.OrdinalIgnoreCase));
            if (comp is not null)
            {
                comp.X = transform.AfterX;
                comp.Y = transform.AfterY;
                comp.RotationAngle = transform.AfterRotation;
                _undoStack.Push(transform);
                WireRouter.RouteDirtyWires(_wires, _components, comp);
                RefreshWireTopology();
                CircuitModified?.Invoke();
                InvalidateVisual();
                return;
            }
            Redo();
            return;
        }

        if (entry is FullJsonUndoEntry full)
        {
            string currentJson = CircuitSerializer.SerializeToJsonString(_components, _wires, "RedoSnap", indented: false, includeTimestamp: false);
            _undoStack.Push(new FullJsonUndoEntry(currentJson));

            var (comps, wires, _) = CircuitSerializer.DeserializeFromJsonString(full.Json);
            LoadCircuit(comps, wires, autoFit: false, clearHistory: false);
        }
    }

    public void SetRoutingStyle(WireRoutingStyle style)
    {
        RoutingStyle = style;
        _wireGeometryCache.Clear();
        RebuildWireRoutes();
        InvalidateVisual();
    }

    public void CancelDraftWire()
    {
        bool hadPendingJunction = _pendingCreatedJunction is not null;
        bool popBranchSnapshot = hadPendingJunction && _snapSnapshotCapturedForBranch;
        _wireStartTerminal = null;
        _wireStartedByDrag = false;
        _pendingWireDragBranchSource = null;
        _hoveredBranchWire = null;
        _hoveredBranchSnapPoint = null;
        _snapSnapshotCapturedForBranch = false;

        if (hadPendingJunction)
        {
            _pendingCreatedJunction = null;
            CleanupRedundantJunctions();
            RebuildWireRoutes();
            if (popBranchSnapshot && _undoStack.Count > 0)
                _undoStack.Pop();
        }

        InvalidateVisual();
    }

    public void FitToContent()
    {
        if (Bounds.Width < 20 || Bounds.Height < 20)
            return;

        if (_components.Count == 0)
        {
            ZoomScale = 1.0;
            PanOffset = new Vector(40, 30);
            ZoomChanged?.Invoke(ZoomScale);
            InvalidateVisual();
            return;
        }

        double minX = _components.Min(c => c.GetVisualBounds().Left) - 60;
        double minY = _components.Min(c => c.GetVisualBounds().Top) - 60;
        double maxX = _components.Max(c => c.GetVisualBounds().Right) + 60;
        double maxY = _components.Max(c => c.GetVisualBounds().Bottom) + 60;

        double contentW = Math.Max(200, maxX - minX);
        double contentH = Math.Max(160, maxY - minY);

        double pad = 24.0;
        double scaleX = (Bounds.Width - pad * 2) / contentW;
        double scaleY = (Bounds.Height - pad * 2) / contentH;
        ZoomScale = Math.Clamp(Math.Min(scaleX, scaleY), MinZoom, 1.35);

        PanOffset = new Vector(
            (Bounds.Width - contentW * ZoomScale) / 2.0 - minX * ZoomScale,
            (Bounds.Height - contentH * ZoomScale) / 2.0 - minY * ZoomScale);

        ZoomChanged?.Invoke(ZoomScale);
        InvalidateVisual();
    }

    public void RebuildWireRoutes()
    {
        WireRouter.RouteAllWires(_wires, _components);
        RefreshWireTopology();
        PruneWireGeometryCache();
    }

    private void RefreshWireTopology()
    {
        _topology = RoutingStyle == WireRoutingStyle.Orthogonal
            ? WireRouter.AnalyzeWireTopology(_wires, _components, RoutingStyle)
            : new WireTopologyAnalysis();
        _topologyVersion++;
        _topologyDirty = false;
    }

    private void PruneWireGeometryCache()
    {
        if (_wireGeometryCache.Count == 0) return;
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

        var geom = WireRouter.BuildWireGeometry(wire, RoutingStyle, bundleSlot, hasJumps ? jumps : null);
        Rect rawBounds = geom.Bounds;
        Rect bounds = rawBounds.Width <= 0 && rawBounds.Height <= 0
            ? default
            : rawBounds.Inflate(16.0);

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
        ReferenceEquals(comp, _heldComponent) ||
        ReferenceEquals(comp, _draggingAh3) ||
        (_wireStartTerminal is not null && ReferenceEquals(comp, _wireStartTerminal.Owner)) ||
        (_hoveredTerminal is not null && ReferenceEquals(comp, _hoveredTerminal.Owner));

    private void PushUndoSnapshot()
    {
        string json = CircuitSerializer.SerializeToJsonString(_components, _wires, "Snap", indented: false, includeTimestamp: false);
        _undoStack.Push(new FullJsonUndoEntry(json));
        _redoStack.Clear();
    }

    private string GenerateNextDisplayName(string prefix)
    {
        int n = 1;
        while (_components.Any(c => string.Equals(c.DisplayName, $"{prefix}{n}", StringComparison.OrdinalIgnoreCase)))
            n++;
        return $"{prefix}{n}";
    }

    private void SelectComponent(ElectricalComponent? comp)
    {
        _selectedComponent = comp;
        _selectedWire = null;
        SelectionChanged?.Invoke();
    }

    private void SelectWire(WireModel? wire)
    {
        _selectedWire = wire;
        _selectedComponent = null;
        SelectionChanged?.Invoke();
    }

    private bool StepAnimationFrame(out bool hasActiveAnimation)
    {
        var now = DateTime.UtcNow;
        double dt = Math.Clamp((now - _lastAnimTime).TotalSeconds, 0.001, 0.1);
        _lastAnimTime = now;

        bool isSim = CurrentMode == AppMode.Simulation;
        if (!isSim)
        {
            _isActivelyAnimating = false;
            hasActiveAnimation = false;
            return false;
        }

        bool needsRedraw = _activeFault is not null;
        hasActiveAnimation = needsRedraw;

        if (!needsRedraw)
        {
            for (int i = 0; i < _wires.Count; i++)
            {
                var w = _wires[i];
                if (w.HasCurrentFlow || w.IsShortCircuitPath)
                {
                    needsRedraw = true;
                    hasActiveAnimation = true;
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
                    m1.UpdateVisualAnimation(dt, true);
                    if (m1.IsRunning || m1.CurrentRpmRatio > 0.005 || Math.Abs(m1.RotorAngle - prevAngle) > 0.001)
                    {
                        needsRedraw = true;
                        hasActiveAnimation = true;
                    }
                    break;
                }
                case Motor3PhaseBaseComponent m3:
                {
                    double prevAngle = m3.RotorAngle;
                    m3.UpdateVisualAnimation(dt, true);
                    if ((m3.RotationDirection != 0 && !m3.IsPhaseLost) || Math.Abs(m3.CurrentAngularVelocity) > 0.5 || Math.Abs(m3.RotorAngle - prevAngle) > 0.001)
                    {
                        needsRedraw = true;
                        hasActiveAnimation = true;
                    }
                    break;
                }
                case VoltmeterComponent vm:
                {
                    double prevNeedle = vm.NeedleRatio;
                    vm.UpdateVisualAnimation(dt, true);
                    if (Math.Abs(vm.NeedleRatio - prevNeedle) > 0.0005)
                    {
                        needsRedraw = true;
                        hasActiveAnimation = true;
                    }
                    break;
                }
                case AmmeterComponent am:
                {
                    double prevNeedle = am.NeedleRatio;
                    am.UpdateVisualAnimation(dt, true);
                    if (Math.Abs(am.NeedleRatio - prevNeedle) > 0.0005)
                    {
                        needsRedraw = true;
                        hasActiveAnimation = true;
                    }
                    break;
                }
                case PlcControllerComponent plc:
                {
                    bool blinking = plc.IsDownloading || plc.HasOutputShortFault || plc.HasCompileError || plc.CpuState == PlcCpuState.Error;
                    int prevHalfCycle = (int)Math.Floor(plc.LedBlinkPhase);
                    plc.UpdateVisualAnimation(dt, true);
                    if (blinking)
                    {
                        hasActiveAnimation = true;
                        if ((int)Math.Floor(plc.LedBlinkPhase) != prevHalfCycle)
                            needsRedraw = true;
                    }
                    break;
                }
                case TimerOnDelayComponent tm:
                    tm.UpdateVisualAnimation(dt, true);
                    if (tm.IsCountingActive)
                    {
                        needsRedraw = true;
                        hasActiveAnimation = true;
                    }
                    break;
                case RotaryTimerAh3Component ah3:
                    ah3.UpdateVisualAnimation(dt, true);
                    if (ah3.IsCoilEnergized && !ah3.IsTimeUp)
                    {
                        needsRedraw = true;
                        hasActiveAnimation = true;
                    }
                    break;
                case VfdComponent vfd:
                    vfd.UpdateVisualAnimation(dt, true);
                    if (vfd.IsRunning)
                    {
                        needsRedraw = true;
                        hasActiveAnimation = true;
                    }
                    break;
                default:
                    comp.UpdateVisualAnimation(dt, true);
                    break;
            }
        }

        bool wasActivelyAnimating = _isActivelyAnimating;
        _isActivelyAnimating = needsRedraw || hasActiveAnimation;
        if (needsRedraw)
        {
            _dashPhase = (_dashPhase - dt * 24.0) % 24.0;
            _faultPulsePhase = (_faultPulsePhase + dt * 4.5) % (Math.PI * 2.0);
            InvalidateVisual();
        }
        else if (wasActivelyAnimating && !hasActiveAnimation)
        {
            // Vẽ lại khung hình cuối cùng khi chuyển từ trạng thái đang chạy/dẫn dòng về trạng thái nghỉ
            InvalidateVisual();
        }

        return needsRedraw;
    }

    private int ComputeDiscreteSimVisualHash()
    {
        unchecked
        {
            int h = _activeFault is not null ? 17 : 1;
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
                            + ((int)tm.SupplyStatus << 4) + (int)Math.Round(tm.RemainingSeconds * 10);
                        break;
                    case RotaryTimerAh3Component ah3:
                        h = (h * 31) + (ah3.IsCoilEnergized ? 1 : 0) + (ah3.IsTimeUp ? 2 : 0)
                            + ((int)ah3.SupplyStatus << 4) + (int)Math.Round(ah3.RemainingSeconds * 10);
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
    // KẾT XUẤT ĐỒ HỌA SKIA / AVALONIA (TÁI SỬ DỤNG 100% COMPONENTRENDERER v1.4.0)
    // =========================================================================

    public override void Render(DrawingContext dc)
    {
        var theme = ThemeManager.CanvasColors;
        Rect viewRect = new(0, 0, Bounds.Width, Bounds.Height);

        // 1. Nền Canvas
        dc.DrawRectangle(ComponentRenderer.CreateSolid(theme.CanvasBgHex), null, viewRect);

        // 2. Không gian thế giới (Zoom + Pan) + Khung nhìn cắt tỉa (Viewport Culling kèm vùng đệm an toàn 100px)
        Point viewTopLeft = ScreenToCanvas(new Point(0, 0));
        Point viewBottomRight = ScreenToCanvas(new Point(Bounds.Width, Bounds.Height));
        Rect screenCanvasRect = new(
            Math.Min(viewTopLeft.X, viewBottomRight.X),
            Math.Min(viewTopLeft.Y, viewBottomRight.Y),
            Math.Abs(viewBottomRight.X - viewTopLeft.X),
            Math.Abs(viewBottomRight.Y - viewTopLeft.Y));
        Rect visibleCanvasRect = screenCanvasRect.Inflate(100.0);

        Matrix worldMatrix = Matrix.CreateScale(ZoomScale, ZoomScale) * Matrix.CreateTranslation(PanOffset.X, PanOffset.Y);
        using (dc.PushTransform(worldMatrix))
        {
            // 2A. Lưới chấm CAD 20px / 100px (1 draw call qua DrawingBrush tile cache, đồng bộ ngưỡng với WPF)
            DrawGrid(dc, screenCanvasRect, theme);

            // 3A. Vẽ dây dẫn trong khung nhìn (tái sử dụng StreamGeometry đã lưu đệm)
            for (int i = 0; i < _wires.Count; i++)
            {
                var wire = _wires[i];
                var geom = GetOrBuildWireGeometry(wire, i, theme.IsDark, out Rect wireBounds);
                if ((wireBounds.Width <= 0 && wireBounds.Height <= 0) || !visibleCanvasRect.Intersects(wireBounds))
                    continue;
                DrawWire(dc, wire, geom, theme);
            }

            // 3B. Chấm tròn rẽ nhánh T tự động (tạm ẩn trong lúc kéo thiết bị để tránh tính toán lại liên tục)
            if (!_topologyDirty)
            {
                var dots = _topology.ImplicitJunctionDots;
                for (int i = 0; i < dots.Count; i++)
                {
                    var jDot = dots[i];
                    if (!visibleCanvasRect.Contains(jDot.Position))
                        continue;

                    var refWire = jDot.RefWire;
                    var (_, brightHex, glowHex) = ComponentRenderer.GetWirePaletteColors(refWire.ColorPreset, theme.IsDark);
                    bool isHot = CurrentMode == AppMode.Simulation && refWire.IsEnergized;
                    if (isHot)
                        dc.DrawEllipse(ComponentRenderer.CreateRadialGlow(glowHex, "#00000000"), null, jDot.Position, 11, 11);

                    double r = Math.Clamp(3.6 + refWire.StrokeWidth * 0.55, 4.4, 6.2);
                    string fillHex = isHot ? brightHex : (theme.IsDark ? brightHex : theme.NameTagTextHex);
                    dc.DrawEllipse(
                        ComponentRenderer.CreateSolid(fillHex),
                        ComponentRenderer.CreatePen(theme.CanvasBgHex, 1.1),
                        jDot.Position, r, r);
                }
            }

            // 3C. Vẽ thiết bị trong khung nhìn & thu thập HitZones tương tác (luôn giữ các thiết bị đang chọn/giữ/kéo)
            // _hitZones chỉ lưu thiết bị trong viewport +100px đệm (DEV-12, [VERIFY-20](a))
            _hitZones.Clear();
            bool isSim = CurrentMode == AppMode.Simulation;
            for (int i = 0; i < _components.Count; i++)
            {
                var comp = _components[i];
                if (!IsHeldOrActiveComponent(comp) && !visibleCanvasRect.Intersects(comp.GetVisualBounds().ToAvalonia()))
                    continue;

                ComponentRenderer.DrawComponent(
                    dc,
                    comp,
                    isSelected: ReferenceEquals(comp, _selectedComponent),
                    isHovered: ReferenceEquals(comp, _hoveredComponent),
                    hoveredTerminal: _hoveredTerminal,
                    activeWireStartTerminal: _wireStartTerminal,
                    isSimulating: isSim,
                    dpiScale: 1.0,
                    hitZones: _hitZones);
            }

            // 3D. Vẽ dây nháp khi người dùng đang chạm chọn chân A hoặc kéo dây A -> B
            if (CurrentMode == AppMode.Design && _wireStartTerminal is not null)
            {
                DrawDraftWirePreview(dc, theme);
            }

            // 3E. Vòng chỉ thị vị trí sự cố ngắn mạch
            if (_activeFault is not null)
            {
                DrawShortCircuitMarker(dc, _activeFault);
            }
        }
    }

    private void DrawGrid(DrawingContext dc, Rect screenCanvasRect, CanvasThemeColors theme)
    {
        if (ZoomScale < 0.42) return;

        bool showMinor = GridStep * ZoomScale >= 12.0;
        var gridBrush = GetCachedGridBrush(theme, showMinor);

        const double tile = GridStep * 5.0; // 100 canvas units
        const double pad = 10.0;
        double minX = Math.Floor((screenCanvasRect.Left + pad) / tile) * tile;
        double minY = Math.Floor((screenCanvasRect.Top + pad) / tile) * tile;
        double maxX = Math.Ceiling((screenCanvasRect.Right + pad) / tile) * tile;
        double maxY = Math.Ceiling((screenCanvasRect.Bottom + pad) / tile) * tile;

        using (dc.PushTransform(Matrix.CreateTranslation(-pad, -pad)))
        {
            dc.FillRectangle(gridBrush, new Rect(minX, minY, maxX - minX, maxY - minY));
        }
    }

    private void DrawWire(DrawingContext dc, WireModel wire, StreamGeometry geom, CanvasThemeColors theme)
    {
        var (baseHex, brightHex, glowHex) = ComponentRenderer.GetWirePaletteColors(wire.ColorPreset, theme.IsDark);
        double sw = wire.StrokeWidth;

        if (CurrentMode == AppMode.Simulation && wire.IsShortCircuitPath)
        {
            dc.DrawGeometry(null, GetCachedFaultGlowPen(Math.Max(9.0, sw + 6.5), _faultPulsePhase), geom);
            dc.DrawGeometry(null, ComponentRenderer.CreatePen("#EF4444", Math.Max(4.0, sw + 1.2)), geom);
            dc.DrawGeometry(null, GetCachedFaultDashPen(Math.Clamp(sw * 0.55, 1.5, 2.4), _dashPhase), geom);
            return;
        }

        if (ReferenceEquals(wire, _selectedWire))
        {
            string selHex = ThemeTokenCatalog.GetChromeTokens(theme.IsDark)["AccentBlueBrush"];
            dc.DrawGeometry(null, ComponentRenderer.CreatePen("#66" + selHex.TrimStart('#'), sw + 7.0), geom);
        }

        if (CurrentMode == AppMode.Simulation && wire.HasCurrentFlow)
        {
            dc.DrawGeometry(null, ComponentRenderer.CreatePen(glowHex, sw + 5.5), geom);
            dc.DrawGeometry(null, ComponentRenderer.CreatePen(brightHex, sw + 0.5), geom);
            dc.DrawGeometry(null, GetCachedFlowDashPen(Math.Clamp(sw * 0.42, 1.0, 1.8), _dashPhase), geom);
            return;
        }

        bool energized = CurrentMode == AppMode.Simulation && wire.IsEnergized;
        dc.DrawGeometry(null, ComponentRenderer.CreatePen(energized ? brightHex : baseHex, energized ? sw + 0.4 : sw), geom);
    }

    private void DrawDraftWirePreview(DrawingContext dc, CanvasThemeColors theme)
    {
        if (_wireStartTerminal is null) return;

        Point start = new(_wireStartTerminal.CanvasX, _wireStartTerminal.CanvasY);
        bool hasSnapTerminal = _hoveredTerminal is not null && _hoveredTerminal != _wireStartTerminal;
        bool hasSnapBranch = !hasSnapTerminal && _hoveredBranchSnapPoint.HasValue;

        Point end = hasSnapTerminal
            ? new Point(_hoveredTerminal!.CanvasX, _hoveredTerminal.CanvasY)
            : (hasSnapBranch ? _hoveredBranchSnapPoint!.Value : _pointerCanvasPt);

        var tokens = ThemeTokenCatalog.GetChromeTokens(theme.IsDark);
        string accentBlue = tokens["AccentBlueBrush"];
        string blueRaw = accentBlue.TrimStart('#');

        // Vòng phát sáng quanh điểm bắt đầu
        dc.DrawEllipse(ComponentRenderer.CreateRadialGlow("#AA" + blueRaw, "#00" + blueRaw), null, start, 17, 17);
        dc.DrawEllipse(null, ComponentRenderer.CreatePen(accentBlue, 1.8), start, 12.5, 12.5);
        dc.DrawEllipse(ComponentRenderer.CreateSolid(accentBlue), ComponentRenderer.CreatePen(theme.CanvasBgHex, 1.8), start, 6.0, 6.0);

        if (Point.Distance(start, end) > 5.0)
        {
            var (_, brightHex, glowHex) = ComponentRenderer.GetWirePaletteColors(ActiveWireColor, theme.IsDark);
            List<Point> previewPts = RoutingStyle == WireRoutingStyle.Orthogonal
                ? BuildSmartPreviewPolyline(start, end, _wireStartTerminal.EffectiveSide, hasSnapTerminal ? _hoveredTerminal!.EffectiveSide : null)
                : [start, end];

            var geom = WireRouter.BuildPreviewGeometry(
                previewPts,
                _wireStartTerminal.EffectiveSide,
                hasSnapTerminal ? _hoveredTerminal!.EffectiveSide : TerminalSide.Top,
                RoutingStyle);

            // Hào quang nhẹ dưới dây xem trước để dễ nhìn dưới ngón tay
            dc.DrawGeometry(null, ComponentRenderer.CreatePen(glowHex, ActiveWireStrokeWidth + 5.0), geom);
            dc.DrawGeometry(null, GetCachedDraftDashPen(brightHex, ActiveWireStrokeWidth + 0.6, _dashPhase), geom);
        }

        // Vòng tròn bắt dính từ tính (Magnetic Snap Ring) + nhãn nổi phía trên để ngón tay không che khuất vị trí nối!
        if (hasSnapTerminal)
        {
            Point snapPt = new(_hoveredTerminal!.CanvasX, _hoveredTerminal.CanvasY);
            DrawMagneticSnapRing(dc, snapPt, tokens["AccentGreenBrush"], $"{_hoveredTerminal.Owner.DisplayName}:{_hoveredTerminal.Name}", theme);
        }
        else if (hasSnapBranch)
        {
            Point snapPt = _hoveredBranchSnapPoint!.Value;
            string label = LocalizationManager.Get("Str.Av.TBranch");
            DrawMagneticSnapRing(dc, snapPt, tokens["AccentWarningBrush"], label, theme);
        }
    }

    private static List<Point> BuildSmartPreviewPolyline(Point start, Point end, TerminalSide startSide, TerminalSide? endSide)
    {
        if (Math.Abs(start.X - end.X) < 1.5 || Math.Abs(start.Y - end.Y) < 1.5)
            return [start, end];

        bool startVert = startSide is TerminalSide.Top or TerminalSide.Bottom;
        if (endSide is { } es)
        {
            bool endVert = es is TerminalSide.Top or TerminalSide.Bottom;
            if (startVert && endVert)
            {
                double midY = (start.Y + end.Y) / 2.0;
                return [start, new Point(start.X, midY), new Point(end.X, midY), end];
            }
            if (!startVert && !endVert)
            {
                double midX = (start.X + end.X) / 2.0;
                return [start, new Point(midX, start.Y), new Point(midX, end.Y), end];
            }
        }

        return startVert
            ? [start, new Point(start.X, end.Y), end]
            : [start, new Point(end.X, start.Y), end];
    }

    private static void DrawMagneticSnapRing(DrawingContext dc, Point snapPt, string accentHex, string label, CanvasThemeColors theme)
    {
        string raw = accentHex.TrimStart('#');
        string glowHex = "#AA" + raw;
        string transparentHex = "#00" + raw;

        dc.DrawEllipse(ComponentRenderer.CreateRadialGlow(glowHex, transparentHex), null, snapPt, 26, 26);
        dc.DrawEllipse(null, ComponentRenderer.CreatePen(accentHex, 2.4), snapPt, 19.5, 19.5);
        dc.DrawEllipse(null, ComponentRenderer.CreateDashedPen(theme.CanvasBgHex, 1.3), snapPt, 13.5, 13.5);
        dc.DrawEllipse(ComponentRenderer.CreateSolid(accentHex), ComponentRenderer.CreatePen(theme.CanvasBgHex, 1.8), snapPt, 6.2, 6.2);

        // Nhãn nổi đặt cao hơn điểm bắt dính (Y - 38) để không bị đầu ngón tay che khuất
        var ft = ComponentRenderer.FormatText(label, 10.5, BadgeTypeface, ComponentRenderer.CreateSolid(theme.TooltipTextHex));
        double pillW = ft.Width + 14.0;
        double pillH = ft.Height + 6.0;
        Rect pill = new(snapPt.X - pillW / 2.0, snapPt.Y - 38.0 - pillH / 2.0, pillW, pillH);
        dc.DrawRoundedRectangle(ComponentRenderer.CreateSolid(theme.TooltipBgHex), ComponentRenderer.CreatePen(accentHex, 1.5), pill, 6, 6);
        dc.DrawText(ft, new Point(pill.X + 7.0, pill.Y + 3.0));
    }

    private void DrawShortCircuitMarker(DrawingContext dc, ShortCircuitFaultInfo fault)
    {
        var tokens = ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);
        string dangerFill = tokens["AccentDangerFillBrush"];
        string dangerBorder = tokens["DangerRedBrush"];
        Point p = fault.FaultCanvasPoint.ToAvalonia();
        double pulse = (Math.Sin(_faultPulsePhase * 1.8) + 1.0) * 0.5;
        double outerRadius = 18.0 + pulse * 14.0;

        dc.DrawEllipse(ComponentRenderer.CreateRadialGlow("#AAEF4444", "#00EF4444"), null, p, outerRadius + 10, outerRadius + 10);
        dc.DrawEllipse(null, ComponentRenderer.CreatePen(dangerBorder, 2.4), p, outerRadius, outerRadius);
        dc.DrawEllipse(ComponentRenderer.CreateSolid(dangerFill), ComponentRenderer.CreatePen("#FFFFFF", 2.0), p, 12, 12);

        var bolt = ComponentRenderer.FormatText("!", 13.0, BadgeTypeface, Brushes.White);
        dc.DrawText(bolt, new Point(p.X - bolt.Width / 2.0, p.Y - bolt.Height / 2.0));

        var tagFt = ComponentRenderer.FormatText(LocalizationManager.Get("Str.Vis.ShortPoint"), 10.5, BadgeTypeface, Brushes.White);
        Rect callout = new(p.X - tagFt.Width / 2.0 - 8, p.Y - 42, tagFt.Width + 16, 22);
        dc.DrawRoundedRectangle(ComponentRenderer.CreateSolid(dangerFill), ComponentRenderer.CreatePen(dangerBorder, 1.5), callout, 5, 5);
        dc.DrawText(tagFt, new Point(callout.X + 8, callout.Y + 3));
    }

    // =========================================================================
    // XỬ LÝ ĐA ĐIỂM CẢM ỨNG & CHUỘT (1 NGÓN CHẠM/KÉO + 2 NGÓN PINCH ZOOM / PAN)
    // =========================================================================

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();

        Point screenPt = e.GetPosition(this);
        int pid = e.Pointer.Id;
        _activePointers[pid] = screenPt;
        e.Pointer.Capture(this);

        // Kích hoạt chế độ 2 ngón (Pinch Zoom + Pan) ngay khi có từ 2 ngón trở lên
        if (_activePointers.Count >= 2)
        {
            BeginMultiTouchNavigation();
            e.Handled = true;
            return;
        }

        _primaryPointerId = pid;
        _pressScreenPt = screenPt;
        _lastPanScreenPt = screenPt;
        _dragMovedSignificantly = false;
        Point canvasPt = ScreenToCanvas(screenPt);
        _pointerCanvasPt = canvasPt;

        bool isTouch = e.Pointer.Type != PointerType.Mouse;
        var props = e.GetCurrentPoint(this).Properties;

        // Nút chuột giữa hoặc chuột phải -> Pan vùng vẽ
        if (!isTouch && (props.IsMiddleButtonPressed || props.IsRightButtonPressed))
        {
            _isPanning = true;
            e.Handled = true;
            return;
        }

        // Chế độ MÔ PHỎNG: kiểm tra HitZones tương tác thiết bị & double-tap mở VFD/PLC
        if (CurrentMode == AppMode.Simulation)
        {
            var hitZone = FindHitZoneAt(canvasPt, allowDesignOnly: false, expandPx: isTouch ? 6.0 : 0.0);
            if (hitZone is not null)
            {
                CancelLongPress();
                HandleSimulationHitZonePress(hitZone.Value, canvasPt);
                e.Handled = true;
                return;
            }

            var tappedComp = FindComponentAt(canvasPt);
            if (tappedComp is not null && CheckDoubleTap(screenPt, tappedComp))
            {
                CancelLongPress();
                if (tappedComp is VfdComponent vfd)
                {
                    VfdControlRequested?.Invoke(vfd);
                    e.Handled = true;
                    return;
                }
                if (tappedComp is PlcControllerComponent plc)
                {
                    PlcControlRequested?.Invoke(plc);
                    e.Handled = true;
                    return;
                }
            }

            if (tappedComp is not null && _heldComponent is null && _draggingAh3 is null)
            {
                BeginLongPress(pid, screenPt, canvasPt, tappedComp, null);
            }
            else if (tappedComp is null)
            {
                var simWire = FindWireAt(canvasPt, isTouch ? 16.0 : 9.0);
                if (simWire is not null)
                    BeginLongPress(pid, screenPt, canvasPt, null, simWire);
                else
                    CancelLongPress();
            }

            _isPanning = true;
            e.Handled = true;
            return;
        }

        // Chế độ THIẾT KẾ
        // 1. Ưu tiên bắt dính chân đấu nối (bán kính 18px trên màn hình cảm ứng!)
        Terminal? hitTerminal = FindTerminalAt(canvasPt, isTouch);
        if (hitTerminal is not null)
        {
            CancelLongPress();
            _hoveredTerminal = hitTerminal;
            _hoveredBranchWire = null;
            _hoveredBranchSnapPoint = null;

            if (_wireStartTerminal is null)
            {
                // Bắt đầu nối dây (hỗ trợ cả kéo A->B lẫn chạm A rồi chạm B)
                _wireStartTerminal = hitTerminal;
                _wireStartedByDrag = true;
                StatusMessageChanged?.Invoke(
                    TextSanitizer.Clean($"{hitTerminal.Owner.DisplayName}:{hitTerminal.Name} -> {LocalizationManager.Get("Str.Mode.Design")}"));
            }
            else if (_wireStartTerminal != hitTerminal)
            {
                // Chạm chọn chân B -> hoàn tất nối dây tự động!
                CompleteWireConnection(_wireStartTerminal, hitTerminal);
            }
            else
            {
                // Chạm lại chính chân A -> hủy nối dây
                CancelDraftWire();
            }

            InvalidateVisual();
            e.Handled = true;
            return;
        }

        // 1B. Nếu đang ở chế độ Tap-to-Tap (đã chọn chân A) và người dùng chạm vào thân một sợi dây -> Rẽ nhánh T-Junction ngay!
        if (_wireStartTerminal is not null)
        {
            if (TryFindWireBranchSnap(canvasPt, isTouch, out var targetWire, out Point snapPt, out int splitIdx))
            {
                CompleteWireToBranch(_wireStartTerminal, targetWire, snapPt, splitIdx);
                e.Handled = true;
                return;
            }

            // Chạm ra vùng trống -> hủy nối dây
            CancelDraftWire();
        }

        // 2. Kiểm tra chạm thiết bị (chọn & kéo di chuyển, double-tap mở VFD/PLC)
        var comp = FindComponentAt(canvasPt);
        if (comp is not null)
        {
            SelectComponent(comp);
            if (CheckDoubleTap(screenPt, comp))
            {
                CancelLongPress();
                if (comp is VfdComponent vfd)
                {
                    VfdControlRequested?.Invoke(vfd);
                    e.Handled = true;
                    return;
                }
                if (comp is PlcControllerComponent plc)
                {
                    PlcControlRequested?.Invoke(plc);
                    e.Handled = true;
                    return;
                }
            }

            _isDraggingComponent = true;
            _draggingComponent = comp;
            _dragStartX = comp.X;
            _dragStartY = comp.Y;
            _dragStartRotation = comp.RotationAngle;
            _hasPendingDragMove = false;
            _dragComponentOffset = new Vector(canvasPt.X - comp.X, canvasPt.Y - comp.Y);
            BeginLongPress(pid, screenPt, canvasPt, comp, null);
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        // 3. Kiểm tra chạm thân sợi dây dẫn:
        //    - Chạm nhanh (Tap) -> chọn dây để Xóa
        //    - Chạm và kéo (>= 10px) -> tự động rẽ nhánh T-Junction kéo dây mới từ thân dây!
        var wire = FindWireAt(canvasPt, isTouch ? 16.0 : 9.0);
        if (wire is not null)
        {
            SelectWire(wire);
            _pendingWireDragBranchSource = wire;
            _pendingWireDragStartCanvasPt = canvasPt;
            BeginLongPress(pid, screenPt, canvasPt, null, wire);
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        // 4. Chạm nền trống -> Bỏ chọn & bắt đầu Pan
        CancelLongPress();
        SelectComponent(null);
        _isPanning = true;
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);

        Point screenPt = e.GetPosition(this);
        int pid = e.Pointer.Id;
        if (_activePointers.ContainsKey(pid))
            _activePointers[pid] = screenPt;

        // Kiểm hủy bộ đếm ấn giữ (0 B cấp phát: dùng bình phương khoảng cách so với slop 10 dp)
        if (_longPressTimer.IsEnabled && pid == _longPressPointerId)
        {
            double lpDx = screenPt.X - _longPressStartScreenPt.X;
            double lpDy = screenPt.Y - _longPressStartScreenPt.Y;
            if (_activePointers.Count >= 2 ||
                _wireStartTerminal is not null ||
                _heldComponent is not null ||
                _draggingAh3 is not null ||
                (lpDx * lpDx + lpDy * lpDy) > LongPressSlopSquaredPx)
            {
                CancelLongPress();
            }
        }

        if (_longPressTriggered && pid == _primaryPointerId)
        {
            e.Handled = true;
            return;
        }

        // 1. Điều hướng 2 ngón (Pinch Zoom + Pan đồng thời — không cấp phát mảng LINQ trên đường nóng)
        if (_isMultiTouchNavigating && _activePointers.Count >= 2 && TryGetFirstTwoActivePointers(out Point p0, out Point p1))
        {
            Point mid = new((p0.X + p1.X) / 2.0, (p0.Y + p1.Y) / 2.0);
            double dist = Math.Max(10.0, Point.Distance(p0, p1));

            // Pan theo trung điểm 2 ngón
            PanOffset += new Vector(mid.X - _prevPinchMid.X, mid.Y - _prevPinchMid.Y);

            // Zoom theo tỷ lệ khoảng cách 2 ngón neo quanh trung điểm
            if (_prevPinchDist > 10.0)
            {
                double factor = dist / _prevPinchDist;
                ApplyZoomAtScreenPoint(ZoomScale * factor, mid);
            }

            _prevPinchMid = mid;
            _prevPinchDist = dist;
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        Point canvasPt = ScreenToCanvas(screenPt);
        _pointerCanvasPt = canvasPt;
        bool isTouch = e.Pointer.Type != PointerType.Mouse;

        // 2. Xoay núm timer AH3-3 trong mô phỏng
        if (_draggingAh3 is not null && pid == _primaryPointerId)
        {
            UpdateAh3DialFromCanvasPoint(_draggingAh3, canvasPt);
            NotifyUserInteractedInSimulation();
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        // 2B. Kéo từ thân sợi dây đang có (>= 10px) -> tự động chèn nút rẽ nhánh T-Junction & bắt đầu kéo dây mới!
        if (CurrentMode == AppMode.Design && _pendingWireDragBranchSource is not null && pid == _primaryPointerId)
        {
            if (Point.Distance(screenPt, _pressScreenPt) >= 10.0)
            {
                CancelLongPress();
                var srcWire = _pendingWireDragBranchSource;
                Point startPt = _pendingWireDragStartCanvasPt;
                _pendingWireDragBranchSource = null;
                StartBranchFromWire(srcWire, startPt);
                _wireStartedByDrag = true;
                _dragMovedSignificantly = true;
                UpdateDraftTargetSnap(canvasPt, isTouch);
                InvalidateVisual();
                e.Handled = true;
                return;
            }
        }

        // 3. Kéo nối dây từ chân A (hoặc nút T) sang chân B / thân dây đích
        if (CurrentMode == AppMode.Design && _wireStartTerminal is not null && pid == _primaryPointerId)
        {
            if (Point.Distance(screenPt, _pressScreenPt) > 10.0)
                _dragMovedSignificantly = true;

            UpdateDraftTargetSnap(canvasPt, isTouch);
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        // 4. Kéo di chuyển thiết bị (gộp sự kiện cảm ứng theo nhịp VSync khung hình + định tuyến tăng tiến)
        if (_isDraggingComponent && _draggingComponent is not null && pid == _primaryPointerId)
        {
            if (!_dragMovedSignificantly && Point.Distance(screenPt, _pressScreenPt) > 5.0)
            {
                _dragMovedSignificantly = true;
            }

            if (_dragMovedSignificantly)
            {
                _pendingDragCanvasPt = canvasPt;
                _hasPendingDragMove = true;
                ScheduleDragMoveFlush();
            }

            e.Handled = true;
            return;
        }

        // 5. Pan vùng vẽ bằng 1 ngón trên nền trống / chuột giữa
        if (_isPanning && pid == _primaryPointerId)
        {
            Vector delta = new(screenPt.X - _lastPanScreenPt.X, screenPt.Y - _lastPanScreenPt.Y);
            PanOffset += delta;
            _lastPanScreenPt = screenPt;
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        // 6. Hover desktop mouse (cũng cập nhật Magnetic Snap khi ở chế độ Tap-to-Tap bằng chuột)
        if (!isTouch && _activePointers.Count == 0)
        {
            if (CurrentMode == AppMode.Design && _wireStartTerminal is not null)
            {
                UpdateDraftTargetSnap(canvasPt, isTouch: false);
                InvalidateVisual();
                return;
            }

            var prevTerm = _hoveredTerminal;
            var prevComp = _hoveredComponent;
            _hoveredTerminal = CurrentMode == AppMode.Design ? FindTerminalAt(canvasPt, isTouch: false) : null;
            _hoveredComponent = FindComponentAt(canvasPt);
            if (prevTerm != _hoveredTerminal || prevComp != _hoveredComponent)
                InvalidateVisual();
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);

        Point screenPt = e.GetPosition(this);
        int pid = e.Pointer.Id;
        _activePointers.Remove(pid);
        if (e.Pointer.Captured == this)
            e.Pointer.Capture(null);

        if (_isMultiTouchNavigating)
        {
            if (_activePointers.Count < 2)
                _isMultiTouchNavigating = false;
            e.Handled = true;
            return;
        }

        if (pid != _primaryPointerId)
            return;

        CancelLongPress();
        if (_longPressTriggered)
        {
            _longPressTriggered = false;
            _isDraggingComponent = false;
            _draggingComponent = null;
            _hasPendingDragMove = false;
            _dragMoveFlushScheduled = false;
            _pendingWireDragBranchSource = null;
            _isPanning = false;
            _primaryPointerId = -1;
            e.Handled = true;
            return;
        }

        bool isTouch = e.Pointer.Type != PointerType.Mouse;
        Point canvasPt = ScreenToCanvas(screenPt);

        _pendingWireDragBranchSource = null;

        // Hoàn tất kéo nối dây A -> B (chân thiết bị hoặc rẽ nhánh vào thân dây) nếu đã kéo ngón tay/chuột
        if (CurrentMode == AppMode.Design && _wireStartTerminal is not null && _wireStartedByDrag)
        {
            _wireStartedByDrag = false;
            if (_dragMovedSignificantly)
            {
                Terminal? target = FindTerminalAt(canvasPt, isTouch);
                if (target is not null && target != _wireStartTerminal)
                {
                    CompleteWireConnection(_wireStartTerminal, target);
                }
                else if (TryFindWireBranchSnap(canvasPt, isTouch, out var branchWire, out Point snapPt, out int splitIdx))
                {
                    CompleteWireToBranch(_wireStartTerminal, branchWire, snapPt, splitIdx);
                }
                else
                {
                    CancelDraftWire();
                }
            }
            // Nếu chỉ chạm nhanh (<= 10px), giữ nguyên _wireStartTerminal để chạm tiếp chân B hoặc thân dây B!
        }

        if (_isDraggingComponent)
        {
            FinishComponentDrag();
        }

        _isPanning = false;
        _draggingAh3 = null;
        ReleaseHeldComponent();
        _primaryPointerId = -1;
        InvalidateVisual();
        e.Handled = true;
    }

    private void ScheduleDragMoveFlush()
    {
        if (_dragMoveFlushScheduled) return;
        _dragMoveFlushScheduled = true;
        _scheduledDragFlushGeneration = _dragFlushGeneration;
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is not null)
            topLevel.RequestAnimationFrame(_dragFlushRafCallback ??= OnDragMoveFlushAnimationFrame);
        else
            Dispatcher.UIThread.Post(_dragFlushPostCallback ??= OnDragMoveFlushDispatched, DispatcherPriority.Render);
    }

    private void OnDragMoveFlushAnimationFrame(TimeSpan _) =>
        FlushPendingDragMove(_scheduledDragFlushGeneration);

    private void OnDragMoveFlushDispatched() =>
        FlushPendingDragMove(_scheduledDragFlushGeneration);

    private void FlushPendingDragMove(int generation = -1)
    {
        if (generation >= 0 && generation != _dragFlushGeneration)
            return;

        _dragMoveFlushScheduled = false;
        if (!_hasPendingDragMove || !_isDraggingComponent || _draggingComponent is null)
            return;

        _hasPendingDragMove = false;
        double nx = _pendingDragCanvasPt.X - _dragComponentOffset.X;
        double ny = _pendingDragCanvasPt.Y - _dragComponentOffset.Y;
        if (SnapToGridEnabled)
        {
            nx = Snap(nx);
            ny = Snap(ny);
        }

        if (Math.Abs(nx - _draggingComponent.X) > 0.1 || Math.Abs(ny - _draggingComponent.Y) > 0.1)
        {
            _draggingComponent.X = nx;
            _draggingComponent.Y = ny;
            WireRouter.RouteDirtyWires(_wires, _components, _draggingComponent);
            _topologyDirty = true;
            InvalidateVisual();
        }
    }

    private void FinishComponentDrag()
    {
        if (_hasPendingDragMove)
            FlushPendingDragMove();
        _dragFlushGeneration++;

        var dragged = _draggingComponent;
        bool moved = _dragMovedSignificantly && dragged is not null &&
                     (Math.Abs(dragged.X - _dragStartX) > 0.01 || Math.Abs(dragged.Y - _dragStartY) > 0.01);

        _isDraggingComponent = false;
        _draggingComponent = null;
        _hasPendingDragMove = false;
        _dragMoveFlushScheduled = false;

        if (moved)
            RebuildWireRoutes();
        else if (_topologyDirty)
            RefreshWireTopology();

        if (moved && dragged is not null)
        {
            // Lưu ảnh chụp nhẹ (Id, X, Y, RotationAngle) cho Undo/Redo không gây khựng JSON
            _undoStack.Push(new ComponentTransformUndoEntry(
                dragged.Id, _dragStartX, _dragStartY, _dragStartRotation,
                dragged.X, dragged.Y, dragged.RotationAngle));
            _redoStack.Clear();
            CircuitModified?.Invoke();
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        CancelLongPress();
        _longPressTriggered = false;
        _activePointers.Remove(e.Pointer.Id);
        if (_activePointers.Count < 2)
            _isMultiTouchNavigating = false;
        if (e.Pointer.Id == _primaryPointerId)
        {
            if (_isDraggingComponent)
                FinishComponentDrag();
            _isPanning = false;
            _draggingAh3 = null;
            ReleaseHeldComponent();
            _primaryPointerId = -1;
            InvalidateVisual();
        }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        double factor = e.Delta.Y > 0 ? 1.14 : 1.0 / 1.14;
        ApplyZoomAtScreenPoint(ZoomScale * factor, e.GetPosition(this));
        InvalidateVisual();
        e.Handled = true;
    }

    private void OnPinchGesture(object? sender, PinchEventArgs e)
    {
        ApplyZoomAtScreenPoint(ZoomScale * e.Scale, e.ScaleOrigin);
        InvalidateVisual();
        e.Handled = true;
    }

    private void BeginMultiTouchNavigation()
    {
        CancelLongPress();
        _isMultiTouchNavigating = true;
        if (_isDraggingComponent)
            FinishComponentDrag();
        _isPanning = false;
        _draggingAh3 = null;
        ReleaseHeldComponent();
        if (_wireStartedByDrag)
            CancelDraftWire();

        if (TryGetFirstTwoActivePointers(out Point p0, out Point p1))
        {
            _prevPinchMid = new Point((p0.X + p1.X) / 2.0, (p0.Y + p1.Y) / 2.0);
            _prevPinchDist = Math.Max(10.0, Point.Distance(p0, p1));
        }
    }

    private bool TryGetFirstTwoActivePointers(out Point p0, out Point p1)
    {
        p0 = default;
        p1 = default;
        int idx = 0;
        foreach (var kv in _activePointers)
        {
            if (idx == 0)
            {
                p0 = kv.Value;
                idx = 1;
            }
            else
            {
                p1 = kv.Value;
                return true;
            }
        }
        return false;
    }

    private void ApplyZoomAtScreenPoint(double targetZoom, Point anchorScreen)
    {
        double clamped = Math.Clamp(targetZoom, MinZoom, MaxZoom);
        if (Math.Abs(clamped - ZoomScale) < 1e-4)
            return;

        Point beforeCanvas = ScreenToCanvas(anchorScreen);
        ZoomScale = clamped;
        PanOffset = new Vector(
            anchorScreen.X - beforeCanvas.X * ZoomScale,
            anchorScreen.Y - beforeCanvas.Y * ZoomScale);

        ZoomChanged?.Invoke(ZoomScale);
    }

    private bool CheckDoubleTap(Point screenPt, ElectricalComponent comp)
    {
        var now = DateTime.UtcNow;
        bool isDouble = ReferenceEquals(comp, _lastTappedComponent) &&
                        (now - _lastTapTime).TotalMilliseconds <= 380 &&
                        Point.Distance(screenPt, _lastTapScreenPt) <= 28.0;

        _lastTapTime = isDouble ? DateTime.MinValue : now;
        _lastTapScreenPt = screenPt;
        _lastTappedComponent = isDouble ? null : comp;
        return isDouble;
    }

    // =========================================================================
    // NỐI DÂY & TƯƠNG TÁC MÔ PHỎNG ĐẦY ĐỦ 30+ HÀNH ĐỘNG v1.4.0
    // =========================================================================

    private void UpdateDraftTargetSnap(Point canvasPt, bool isTouch)
    {
        var hitTerm = FindTerminalAt(canvasPt, isTouch);
        if (hitTerm is not null && hitTerm != _wireStartTerminal)
        {
            _hoveredTerminal = hitTerm;
            _hoveredBranchWire = null;
            _hoveredBranchSnapPoint = null;
            return;
        }

        _hoveredTerminal = hitTerm;
        if (TryFindWireBranchSnap(canvasPt, isTouch, out var bw, out Point sp, out int sIdx))
        {
            _hoveredBranchWire = bw;
            _hoveredBranchSnapPoint = sp;
            _hoveredBranchSplitIndex = sIdx;
        }
        else
        {
            _hoveredBranchWire = null;
            _hoveredBranchSnapPoint = null;
        }
    }

    private bool TryFindWireBranchSnap(Point canvasPt, bool isTouch, out WireModel bestWire, out Point bestPoint, out int bestSplitIdx)
    {
        bestWire = null!;
        bestPoint = canvasPt;
        bestSplitIdx = 0;

        double screenTol = isTouch ? 18.0 : 12.0;
        double maxDist = screenTol / Math.Clamp(ZoomScale, 0.45, 1.5);
        double minFound = maxDist;

        foreach (var wire in _wires)
        {
            // Bỏ qua 2 đoạn dây vừa tách ra xung quanh chính nút _pendingCreatedJunction (tránh tự nối vào chính mình)
            if (_pendingCreatedJunction is not null &&
                (wire.TerminalA == _pendingCreatedJunction.NodeTerminal || wire.TerminalB == _pendingCreatedJunction.NodeTerminal))
                continue;

            double d = WireRouter.FindClosestPointOnWire(canvasPt, wire, RoutingStyle, out Point proj, out int idx);
            if (d < minFound)
            {
                double dA = Point.Distance(proj, new Point(wire.TerminalA.CanvasX, wire.TerminalA.CanvasY));
                double dB = Point.Distance(proj, new Point(wire.TerminalB.CanvasX, wire.TerminalB.CanvasY));
                if (dA < 10.0 || dB < 10.0) continue;

                minFound = d;
                bestWire = wire;
                bestPoint = proj;
                bestSplitIdx = idx;
            }
        }

        return bestWire is not null;
    }

    private WireJunctionComponent SplitWireAtPoint(WireModel wire, Point splitPt, int splitIdx)
    {
        if (RoutingStyle == WireRoutingStyle.Orthogonal)
        {
            wire.EnsureEditableWaypoints();
            wire.SyncRoutedPointsFromWaypoints();
        }

        var junc = new WireJunctionComponent
        {
            CenterPoint = splitPt.FromAvalonia(),
            DotColorPreset = wire.ColorPreset
        };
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

        if (ReferenceEquals(_selectedWire, wire))
            SelectWire(null);

        RebuildWireRoutes();
        return junc;
    }

    private void StartBranchFromWire(WireModel wire, Point canvasPt)
    {
        if (CurrentMode != AppMode.Design) return;

        PushUndoSnapshot();
        _snapSnapshotCapturedForBranch = true;

        WireRouter.FindClosestPointOnWire(canvasPt, wire, RoutingStyle, out Point proj, out int splitIdx);
        var junc = SplitWireAtPoint(wire, proj, splitIdx);
        _pendingCreatedJunction = junc;
        ActiveWireColor = wire.ColorPreset;
        ActiveWireStrokeWidth = wire.StrokeWidth;
        SelectComponent(null);
        _wireStartTerminal = junc.NodeTerminal;
        StatusMessageChanged?.Invoke(TextSanitizer.Clean(LocalizationManager.Get("Str.Status.BranchStarted")));
        InvalidateVisual();
    }

    private void CompleteWireToBranch(Terminal startTerminal, WireModel targetWire, Point snapPt, int splitIdx)
    {
        if (!_snapSnapshotCapturedForBranch)
        {
            PushUndoSnapshot();
            _snapSnapshotCapturedForBranch = true;
        }

        var junc = SplitWireAtPoint(targetWire, snapPt, splitIdx);
        CompleteWireConnection(startTerminal, junc.NodeTerminal, customStatusMessage: TextSanitizer.Clean(LocalizationManager.Get("Str.Status.BranchCreated")));
    }

    private void CleanupRedundantJunctions()
    {
        bool changed = true;
        while (changed)
        {
            changed = false;
            var junctions = _components.OfType<WireJunctionComponent>().ToList();
            foreach (var junc in junctions)
            {
                if (ReferenceEquals(junc, _pendingCreatedJunction)) continue;

                var attached = _wires
                    .Where(w => w.TerminalA == junc.NodeTerminal || w.TerminalB == junc.NodeTerminal)
                    .ToList();

                if (attached.Count == 0)
                {
                    _components.Remove(junc);
                    changed = true;
                }
                else if (attached.Count == 1)
                {
                    _wires.Remove(attached[0]);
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

                    _components.Remove(junc);
                    changed = true;
                }
            }
        }
    }

    private void CompleteWireConnection(Terminal a, Terminal b, string? customStatusMessage = null)
    {
        if (a == b || _wires.Any(w => w.Connects(a, b)))
        {
            CancelDraftWire();
            return;
        }

        if (!_snapSnapshotCapturedForBranch)
            PushUndoSnapshot();

        var wire = new WireModel(a, b, ActiveWireColor, strokeWidth: ActiveWireStrokeWidth);
        _wires.Add(wire);
        _pendingCreatedJunction = null;
        _snapSnapshotCapturedForBranch = false;
        SelectWire(wire);
        CancelDraftWire();
        RebuildWireRoutes();
        CircuitModified?.Invoke();
        string msg = customStatusMessage ??
            TextSanitizer.Clean(LocalizationManager.Format("Str.Status.WireCompleted", a.Owner.DisplayName, a.Name, b.Owner.DisplayName, b.Name));
        StatusMessageChanged?.Invoke(msg);
        InvalidateVisual();
    }

    private void HandleSimulationHitZonePress(ComponentHitZone zone, Point canvasPt)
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
                pb.IsPressed = true;
                _heldComponent = pb;
                _heldActionId = zone.ActionId;
                break;
            case "ILLUM_PB_LATCH" when zone.Component is IlluminatedPushButtonComponent ipb:
                ipb.IsPressed = !ipb.IsPressed;
                break;
            case "ILLUM_PB_HOLD" when zone.Component is IlluminatedPushButtonComponent ipb:
                ipb.IsPressed = true;
                _heldComponent = ipb;
                _heldActionId = zone.ActionId;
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
            case "LIMIT_TOGGLE" when zone.Component is LimitSwitchComponent ls:
                ls.IsActuated = !ls.IsActuated;
                break;
            case "LIMIT_HOLD" when zone.Component is LimitSwitchComponent ls:
                ls.IsActuated = true;
                _heldComponent = ls;
                _heldActionId = zone.ActionId;
                break;
            case "MICRO_SW_TOGGLE" when zone.Component is MicroSwitchComponent ms:
                ms.IsActuated = !ms.IsActuated;
                break;
            case "MICRO_SW_HOLD" when zone.Component is MicroSwitchComponent ms:
                ms.IsActuated = true;
                _heldComponent = ms;
                _heldActionId = zone.ActionId;
                break;
            case "SENSOR_TOGGLE" when zone.Component is IndustrialSensorComponent sens:
                sens.IsTargetDetected = !sens.IsTargetDetected;
                break;
            case "SENSOR_HOLD" when zone.Component is IndustrialSensorComponent sens:
                sens.IsTargetDetected = true;
                _heldComponent = sens;
                _heldActionId = zone.ActionId;
                break;
            case "REED_TOGGLE" when zone.Component is CylinderReedSwitchComponent reed:
                reed.IsMagnetDetected = !reed.IsMagnetDetected;
                break;
            case "REED_HOLD" when zone.Component is CylinderReedSwitchComponent reed:
                reed.IsMagnetDetected = true;
                _heldComponent = reed;
                _heldActionId = zone.ActionId;
                break;
            case "THERMAL_SW_TOGGLE" when zone.Component is ThermalSwitchComponent thermSw:
                thermSw.ToggleOverheat();
                break;
            case "FLOAT_SW_TOGGLE" when zone.Component is FloatSwitchComponent floatSw:
                floatSw.ToggleWaterLevel();
                break;
            case "AH3_DIAL" when zone.Component is RotaryTimerAh3Component ah3:
                _draggingAh3 = ah3;
                UpdateAh3DialFromCanvasPoint(ah3, canvasPt);
                break;
            case "VFD_KEYPAD" when zone.Component is VfdComponent vfd:
                VfdControlRequested?.Invoke(vfd);
                return;
            case "PLC_OPEN_LADDER" when zone.Component is PlcControllerComponent plc:
                PlcControlRequested?.Invoke(plc);
                return;
        }

        NotifyUserInteractedInSimulation();
        InvalidateVisual();
    }

    private void ReleaseHeldComponent()
    {
        if (_heldComponent is null) return;

        switch (_heldActionId)
        {
            case "PUSHBUTTON_HOLD" when _heldComponent is PushButtonComponent pb:
                pb.IsPressed = false;
                break;
            case "ILLUM_PB_HOLD" when _heldComponent is IlluminatedPushButtonComponent ipb:
                ipb.IsPressed = false;
                break;
            case "LIMIT_HOLD" when _heldComponent is LimitSwitchComponent ls:
                ls.IsActuated = false;
                break;
            case "MICRO_SW_HOLD" when _heldComponent is MicroSwitchComponent ms:
                ms.IsActuated = false;
                break;
            case "SENSOR_HOLD" when _heldComponent is IndustrialSensorComponent sens:
                sens.IsTargetDetected = false;
                break;
            case "REED_HOLD" when _heldComponent is CylinderReedSwitchComponent reed:
                reed.IsMagnetDetected = false;
                break;
        }

        _heldComponent = null;
        _heldActionId = null;
        NotifyUserInteractedInSimulation();
    }

    private static void UpdateAh3DialFromCanvasPoint(RotaryTimerAh3Component ah3, Point canvasPt)
    {
        Point center = ah3.TransformLocalPointToCanvas(ah3.Width / 2.0, ah3.Height / 2.0 + 4.0).ToAvalonia();
        double dx = canvasPt.X - center.X;
        double dy = canvasPt.Y - center.Y;
        if (dx * dx + dy * dy < 9.0) return;

        double rad = Math.Atan2(dx, -dy);
        double deg = rad * 180.0 / Math.PI - ah3.RotationAngle;
        ah3.SetDelayFromDialAngle(deg);
    }

    // =========================================================================
    // HIT-TESTING & CHUYỂN ĐỔI TỌA ĐỘ
    // =========================================================================

    public Point ScreenToCanvas(Point screenPt) =>
        new((screenPt.X - PanOffset.X) / ZoomScale, (screenPt.Y - PanOffset.Y) / ZoomScale);

    public Point CanvasToScreen(Point canvasPt) =>
        new(canvasPt.X * ZoomScale + PanOffset.X, canvasPt.Y * ZoomScale + PanOffset.Y);

    private static double Snap(double value) => Math.Round(value / GridStep) * GridStep;

    private Terminal? FindTerminalAt(Point canvasPt, bool isTouch)
    {
        double screenRadius = isTouch ? TouchTerminalHitRadiusPx : MouseTerminalHitRadiusPx;
        double canvasRadius = Math.Max(screenRadius, screenRadius / Math.Clamp(ZoomScale, 0.35, 1.5));

        Terminal? best = null;
        double bestDist = canvasRadius;

        foreach (var comp in _components)
        {
            foreach (var t in comp.Terminals)
            {
                double d = Point.Distance(new Point(t.CanvasX, t.CanvasY), canvasPt);
                if (d <= bestDist)
                {
                    bestDist = d;
                    best = t;
                }
            }
        }
        return best;
    }

    private ElectricalComponent? FindComponentAt(Point canvasPt)
    {
        for (int i = _components.Count - 1; i >= 0; i--)
        {
            var c = _components[i];
            if (c.GetVisualBounds().Contains(canvasPt.FromAvalonia()))
                return c;
        }
        return null;
    }

    private WireModel? FindWireAt(Point canvasPt, double toleranceScreenPx)
    {
        double maxDist = toleranceScreenPx / Math.Clamp(ZoomScale, 0.4, 1.5);
        WireModel? best = null;
        double bestDist = maxDist;
        bool isDark = ThemeManager.CanvasColors.IsDark;

        for (int i = 0; i < _wires.Count; i++)
        {
            var w = _wires[i];
            GetOrBuildWireGeometry(w, i, isDark, out Rect wireBounds);
            if ((wireBounds.Width > 0 || wireBounds.Height > 0) && !wireBounds.Inflate(maxDist).Contains(canvasPt))
                continue;

            double d = WireRouter.FindClosestPointOnWire(canvasPt, w, RoutingStyle, out _, out _);
            if (d < bestDist)
            {
                bestDist = d;
                best = w;
            }
        }
        return best;
    }

    private ComponentHitZone? FindHitZoneAt(Point canvasPt, bool allowDesignOnly, double expandPx)
    {
        double inflate = expandPx / Math.Clamp(ZoomScale, 0.5, 1.5);
        for (int i = _hitZones.Count - 1; i >= 0; i--)
        {
            var z = _hitZones[i];
            if (allowDesignOnly && !z.AllowedInDesignMode) continue;
            if (z.CanvasBounds.Inflate(inflate).Contains(canvasPt))
                return z;
        }
        return null;
    }
}
