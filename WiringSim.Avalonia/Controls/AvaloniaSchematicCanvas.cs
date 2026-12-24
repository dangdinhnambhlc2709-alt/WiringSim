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
using WiringSim.Models.Enums;
using WiringSim.Models.Schematic;
using WiringSim.Simulation;

namespace WiringSim.Avalonia.Controls;

/// <summary>
/// Canvas vẽ &amp; tương tác Mạch nguyên lý IEC 60617 trên Avalonia 11 / Skia:
/// - Tái sử dụng 100% <see cref="SchematicRenderer"/> và <see cref="WireRouter"/>.
/// - Hỗ trợ đa điểm cảm ứng (2 ngón Pinch Zoom + Pan, 1 ngón chạm/kéo ký hiệu &amp; nối dây pin-to-pin bán kính 18px).
/// - Đồng bộ mô phỏng 2 chiều trực tiếp với thiết bị vật lý trên Mạch đi dây.
/// </summary>
public sealed class AvaloniaSchematicCanvas : Control
{
    private const double GridStep = 20.0;
    private const double MinZoom = 0.25;
    private const double MaxZoom = 3.0;
    private const double TouchPinHitRadius = 18.0;
    private const double MousePinHitRadius = 11.0;

    private SchematicDocument _doc = new();
    private Func<IReadOnlyList<ElectricalComponent>> _wiringComponentsProvider = static () => Array.Empty<ElectricalComponent>();
    private WireRouter.SchematicWireTopologyAnalysis _topology = new();

    private SchematicSymbol? _selectedSymbol;
    private SchematicWire? _selectedWire;
    private SchematicPin? _hoveredPin;
    private SchematicPin? _wireStartPin;
    private Point _pointerCanvasPt;
    private bool _wireStartedByDrag;

    private string? _highlightedSymbolId;

    // Multi-touch state
    private readonly Dictionary<int, Point> _activePointers = new();
    private bool _isMultiTouchNavigating;
    private Point _prevPinchMid;
    private double _prevPinchDist;

    // Single-pointer state
    private int _primaryPointerId = -1;
    private Point _pressScreenPt;
    private Point _lastPanScreenPt;
    private bool _isPanning;
    private bool _isDraggingSymbol;
    private SchematicSymbol? _draggingSymbol;
    private Vector _dragOffset;
    private bool _dragMovedSignificantly;

    // Momentary hold in simulation
    private ElectricalComponent? _heldLinkedComp;

    public AppMode CurrentMode { get; set; } = AppMode.Design;
    public WireColorPreset ActiveWireColor { get; set; } = WireColorPreset.Red_L1_DCPlus;
    public double ActiveWireStrokeWidth { get; set; } = 2.0;

    public SchematicSymbol? SelectedSymbol => _selectedSymbol;
    public SchematicWire? SelectedWire => _selectedWire;
    public double ZoomScale { get; private set; } = 1.0;
    public Vector PanOffset { get; private set; } = new(40, 30);

    public event Action? SchematicModified;
    public event Action<SchematicSymbol?>? SymbolSelected;
    public event Action? SelectionChanged;
    public event Action? UserInteractedInSimulation;
    public event Action<string>? StatusMessageChanged;

    public AvaloniaSchematicCanvas()
    {
        ClipToBounds = true;
        Focusable = true;
        ThemeManager.ThemeChanged += InvalidateVisual;
        AddHandler(Gestures.PinchEvent, OnPinchGesture);
    }

    public void BindSource(SchematicDocument document, Func<IReadOnlyList<ElectricalComponent>> wiringComponentsProvider)
    {
        _doc = document;
        _wiringComponentsProvider = wiringComponentsProvider;
        _selectedSymbol = null;
        _selectedWire = null;
        _wireStartPin = null;
        _highlightedSymbolId = null;
        RebuildRoutes();
        Dispatcher.UIThread.Post(FitToContent, DispatcherPriority.Loaded);
        SymbolSelected?.Invoke(null);
        SelectionChanged?.Invoke();
        InvalidateVisual();
    }

    public void SetHighlightedSymbol(string? symbolId)
    {
        _highlightedSymbolId = symbolId;
        InvalidateVisual();
    }

    public void RebuildRoutes()
    {
        WireRouter.RouteAllSchematicWires(_doc.Wires, _doc.Symbols);
        _topology = WireRouter.AnalyzeSchematicTopology(_doc.Wires, _doc.Symbols);
    }

    public SchematicSymbol AddSymbolAtViewportCenter(SchematicSymbolType type)
    {
        Point center = ScreenToCanvas(new Point(
            Bounds.Width > 40 ? Bounds.Width / 2.0 : 380.0,
            Bounds.Height > 40 ? Bounds.Height / 2.0 : 220.0));

        var sym = SchematicSymbolFactory.Create(type, 0, 0);
        double x = Math.Round((center.X - sym.Width / 2.0) / GridStep) * GridStep;
        double y = Math.Round((center.Y - sym.Height / 2.0) / GridStep) * GridStep;
        int bump = 0;
        while (_doc.Symbols.Any(s => Math.Abs(s.X - x) < 16 && Math.Abs(s.Y - y) < 16) && bump < 12)
        {
            x += 20;
            y += 20;
            bump++;
        }
        sym.X = x;
        sym.Y = y;

        // Tự động liên kết nếu có đúng 1 thiết bị vật lý tương thích trên mạch đi dây
        var compat = SchematicComponentLinkHelper.GetCompatibleComponents(type, _wiringComponentsProvider());
        if (compat.Count == 1)
        {
            var presets = SchematicComponentLinkHelper.GetPinMappingPresets(type, compat[0]);
            if (presets.Count > 0)
                SchematicComponentLinkHelper.ApplyLink(sym, compat[0], presets[0]);
        }

        _doc.Symbols.Add(sym);
        SelectSymbol(sym);
        RebuildRoutes();
        SchematicModified?.Invoke();
        InvalidateVisual();
        return sym;
    }

    public void RotateSelected()
    {
        if (CurrentMode != AppMode.Design || _selectedSymbol is null) return;
        _selectedSymbol.RotateCW();
        RebuildRoutes();
        SchematicModified?.Invoke();
        InvalidateVisual();
    }

    public void DeleteSelected()
    {
        if (CurrentMode != AppMode.Design) return;

        if (_selectedWire is not null)
        {
            _doc.Wires.Remove(_selectedWire);
            _selectedWire = null;
            RebuildRoutes();
            SelectionChanged?.Invoke();
            SchematicModified?.Invoke();
            InvalidateVisual();
        }
        else if (_selectedSymbol is not null)
        {
            var rem = _selectedSymbol;
            _doc.Wires.RemoveAll(w => w.PinA.Owner == rem || w.PinB.Owner == rem);
            _doc.Symbols.Remove(rem);
            _selectedSymbol = null;
            RebuildRoutes();
            SymbolSelected?.Invoke(null);
            SelectionChanged?.Invoke();
            SchematicModified?.Invoke();
            InvalidateVisual();
        }
    }

    public void CancelDraftWire()
    {
        _wireStartPin = null;
        _wireStartedByDrag = false;
        InvalidateVisual();
    }

    public void FitToContent()
    {
        if (Bounds.Width < 20 || Bounds.Height < 20) return;

        if (_doc.Symbols.Count == 0)
        {
            ZoomScale = 1.0;
            PanOffset = new Vector(40, 30);
            InvalidateVisual();
            return;
        }

        double minX = double.MaxValue, minY = double.MaxValue;
        double maxX = double.MinValue, maxY = double.MinValue;
        foreach (var sym in _doc.Symbols)
        {
            Rect r = sym.GetVisualBounds().ToAvalonia();
            minX = Math.Min(minX, r.Left - 30);
            minY = Math.Min(minY, r.Top - 30);
            maxX = Math.Max(maxX, r.Right + 60);
            maxY = Math.Max(maxY, r.Bottom + 30);
        }

        double contentW = Math.Max(180, maxX - minX);
        double contentH = Math.Max(140, maxY - minY);
        double pad = 28.0;
        double scale = Math.Min((Bounds.Width - pad * 2) / contentW, (Bounds.Height - pad * 2) / contentH);
        ZoomScale = Math.Clamp(scale, MinZoom, 1.45);
        PanOffset = new Vector(
            (Bounds.Width - contentW * ZoomScale) / 2.0 - minX * ZoomScale,
            (Bounds.Height - contentH * ZoomScale) / 2.0 - minY * ZoomScale);
        InvalidateVisual();
    }

    public override void Render(DrawingContext dc)
    {
        var theme = ThemeManager.CanvasColors;
        Rect viewRect = new(0, 0, Bounds.Width, Bounds.Height);
        dc.DrawRectangle(SchematicRenderer.Solid(theme.CanvasBgHex), null, viewRect);

        DrawGrid(dc, viewRect, theme);

        var wiringComps = _wiringComponentsProvider();
        bool isSim = CurrentMode == AppMode.Simulation;

        Matrix world = Matrix.CreateScale(ZoomScale, ZoomScale) * Matrix.CreateTranslation(PanOffset.X, PanOffset.Y);
        using (dc.PushTransform(world))
        {
            SchematicRenderer.DrawSchematicWires(
                dc,
                _doc.Wires,
                _doc.Symbols,
                wiringComps,
                _topology,
                _selectedWire,
                hoveredWire: null,
                isSimulating: isSim,
                theme: theme);

            foreach (var sym in _doc.Symbols)
            {
                var linked = SchematicComponentLinkHelper.ResolveComponent(sym, wiringComps);
                bool hl = !string.IsNullOrWhiteSpace(_highlightedSymbolId) &&
                          string.Equals(sym.Id, _highlightedSymbolId, StringComparison.OrdinalIgnoreCase);

                SchematicRenderer.DrawSymbol(
                    dc,
                    sym,
                    linked,
                    theme,
                    isSelected: ReferenceEquals(sym, _selectedSymbol),
                    isHovered: false,
                    isCrossProbed: false,
                    isNetlistHighlighted: hl,
                    isSimulating: isSim,
                    hoveredPin: _hoveredPin,
                    activeWireStartPin: _wireStartPin,
                    dpiScale: 1.0);
            }

            if (CurrentMode == AppMode.Design && _wireStartPin is not null)
            {
                Point pA = new(_wireStartPin.CanvasX, _wireStartPin.CanvasY);
                Point pB = _hoveredPin is not null && _hoveredPin != _wireStartPin
                    ? new Point(_hoveredPin.CanvasX, _hoveredPin.CanvasY)
                    : _pointerCanvasPt;

                string accentBlue = ThemeTokenCatalog.GetChromeTokens(theme.IsDark)["AccentBlueBrush"];
                string blueRaw = accentBlue.TrimStart('#');
                dc.DrawEllipse(SchematicRenderer.Glow("#AA" + blueRaw, "#00" + blueRaw), null, pA, 15, 15);
                dc.DrawEllipse(SchematicRenderer.Solid(accentBlue), SchematicRenderer.Pen(theme.CanvasBgHex, 1.6), pA, 5.5, 5.5);

                if (Point.Distance(pA, pB) > 5.0)
                {
                    Point mid = new(pB.X, pA.Y);
                    var (_, brightHex, _) = ComponentRenderer.GetWirePaletteColors(ActiveWireColor, theme.IsDark);
                    var dash = new ImmutablePen(
                        SchematicRenderer.Solid(brightHex),
                        2.2,
                        new ImmutableDashStyle([4.0, 3.0], 0),
                        PenLineCap.Round,
                        PenLineJoin.Round);
                    dc.DrawLine(dash, pA, mid);
                    dc.DrawLine(dash, mid, pB);
                }
            }
        }
    }

    private void DrawGrid(DrawingContext dc, Rect viewRect, CanvasThemeColors theme)
    {
        double step = GridStep * ZoomScale;
        if (step < 8.0) return;

        double majorStep = step * 5.0;
        double sx = PanOffset.X % step; if (sx < 0) sx += step;
        double sy = PanOffset.Y % step; if (sy < 0) sy += step;
        var minor = SchematicRenderer.Solid(theme.GridDotHex);
        var major = SchematicRenderer.Solid(theme.MajorGridDotHex);

        for (double x = sx; x < viewRect.Width; x += step)
        {
            bool isMajorX = Math.Abs((x - PanOffset.X) % majorStep) < 1.0 || Math.Abs(majorStep - Math.Abs((x - PanOffset.X) % majorStep)) < 1.0;
            for (double y = sy; y < viewRect.Height; y += step)
            {
                bool isMajorY = Math.Abs((y - PanOffset.Y) % majorStep) < 1.0 || Math.Abs(majorStep - Math.Abs((y - PanOffset.Y) % majorStep)) < 1.0;
                if (isMajorX && isMajorY)
                    dc.DrawRectangle(major, null, new Rect(x - 1.3, y - 1.3, 2.6, 2.6));
                else
                    dc.DrawRectangle(minor, null, new Rect(x - 0.8, y - 0.8, 1.6, 1.6));
            }
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();

        Point screenPt = e.GetPosition(this);
        int pid = e.Pointer.Id;
        _activePointers[pid] = screenPt;
        e.Pointer.Capture(this);

        if (_activePointers.Count >= 2)
        {
            _isMultiTouchNavigating = true;
            _isDraggingSymbol = false;
            _draggingSymbol = null;
            _isPanning = false;
            ReleaseHeldLinkedComponent();
            var pts = _activePointers.Values.Take(2).ToArray();
            _prevPinchMid = new Point((pts[0].X + pts[1].X) / 2.0, (pts[0].Y + pts[1].Y) / 2.0);
            _prevPinchDist = Math.Max(10.0, Point.Distance(pts[0], pts[1]));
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

        if (CurrentMode == AppMode.Simulation)
        {
            var hitSym = HitTestSymbol(canvasPt, isTouch ? 6.0 : 4.0);
            if (hitSym is not null)
            {
                var linked = SchematicComponentLinkHelper.ResolveComponent(hitSym, _wiringComponentsProvider());
                if (linked is not null && SchematicComponentLinkHelper.IsInteractiveSymbol(hitSym, linked))
                {
                    TriggerLinkedComponentPress(linked);
                    UserInteractedInSimulation?.Invoke();
                    InvalidateVisual();
                    e.Handled = true;
                    return;
                }
            }
            _isPanning = true;
            e.Handled = true;
            return;
        }

        // Design mode: Pin hit -> Wire
        var hitPin = HitTestPin(canvasPt, isTouch);
        if (hitPin is not null)
        {
            _hoveredPin = hitPin;
            if (_wireStartPin is null)
            {
                _wireStartPin = hitPin;
                _wireStartedByDrag = true;
                StatusMessageChanged?.Invoke($"{hitPin.Owner.CustomTag}:{hitPin.DisplayLabel} → ...");
            }
            else if (_wireStartPin != hitPin)
            {
                CompleteSchematicWire(_wireStartPin, hitPin);
            }
            else
            {
                CancelDraftWire();
            }
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        if (_wireStartPin is not null)
            CancelDraftWire();

        var sym = HitTestSymbol(canvasPt, isTouch ? 6.0 : 4.0);
        if (sym is not null)
        {
            SelectSymbol(sym);
            _isDraggingSymbol = true;
            _draggingSymbol = sym;
            _dragOffset = new Vector(canvasPt.X - sym.X, canvasPt.Y - sym.Y);
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        var wire = HitTestWire(canvasPt, isTouch ? 14.0 : 8.0);
        if (wire is not null)
        {
            SelectWire(wire);
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        SelectSymbol(null);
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

        if (_isMultiTouchNavigating && _activePointers.Count >= 2)
        {
            var pts = _activePointers.Values.Take(2).ToArray();
            Point mid = new((pts[0].X + pts[1].X) / 2.0, (pts[0].Y + pts[1].Y) / 2.0);
            double dist = Math.Max(10.0, Point.Distance(pts[0], pts[1]));
            PanOffset += new Vector(mid.X - _prevPinchMid.X, mid.Y - _prevPinchMid.Y);
            if (_prevPinchDist > 10.0)
                ApplyZoomAtScreenPoint(ZoomScale * (dist / _prevPinchDist), mid);
            _prevPinchMid = mid;
            _prevPinchDist = dist;
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        Point canvasPt = ScreenToCanvas(screenPt);
        _pointerCanvasPt = canvasPt;
        bool isTouch = e.Pointer.Type != PointerType.Mouse;

        if (CurrentMode == AppMode.Design && _wireStartPin is not null && pid == _primaryPointerId)
        {
            if (Point.Distance(screenPt, _pressScreenPt) > 10.0)
                _dragMovedSignificantly = true;
            _hoveredPin = HitTestPin(canvasPt, isTouch);
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        if (_isDraggingSymbol && _draggingSymbol is not null && pid == _primaryPointerId)
        {
            if (Point.Distance(screenPt, _pressScreenPt) > 5.0)
                _dragMovedSignificantly = true;

            if (_dragMovedSignificantly)
            {
                _draggingSymbol.X = Math.Round((canvasPt.X - _dragOffset.X) / GridStep) * GridStep;
                _draggingSymbol.Y = Math.Round((canvasPt.Y - _dragOffset.Y) / GridStep) * GridStep;
                RebuildRoutes();
                InvalidateVisual();
            }
            e.Handled = true;
            return;
        }

        if (_isPanning && pid == _primaryPointerId)
        {
            PanOffset += new Vector(screenPt.X - _lastPanScreenPt.X, screenPt.Y - _lastPanScreenPt.Y);
            _lastPanScreenPt = screenPt;
            InvalidateVisual();
            e.Handled = true;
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

        if (pid != _primaryPointerId) return;

        bool isTouch = e.Pointer.Type != PointerType.Mouse;
        Point canvasPt = ScreenToCanvas(screenPt);

        if (CurrentMode == AppMode.Design && _wireStartPin is not null && _wireStartedByDrag)
        {
            _wireStartedByDrag = false;
            if (_dragMovedSignificantly)
            {
                var target = HitTestPin(canvasPt, isTouch);
                if (target is not null && target != _wireStartPin)
                    CompleteSchematicWire(_wireStartPin, target);
                else
                    CancelDraftWire();
            }
        }

        if (_isDraggingSymbol)
        {
            if (_dragMovedSignificantly)
                SchematicModified?.Invoke();
            _isDraggingSymbol = false;
            _draggingSymbol = null;
        }

        _isPanning = false;
        ReleaseHeldLinkedComponent();
        _primaryPointerId = -1;
        InvalidateVisual();
        e.Handled = true;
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

    private void ApplyZoomAtScreenPoint(double targetZoom, Point anchorScreen)
    {
        double clamped = Math.Clamp(targetZoom, MinZoom, MaxZoom);
        if (Math.Abs(clamped - ZoomScale) < 1e-4) return;
        Point before = ScreenToCanvas(anchorScreen);
        ZoomScale = clamped;
        PanOffset = new Vector(anchorScreen.X - before.X * ZoomScale, anchorScreen.Y - before.Y * ZoomScale);
    }

    private void CompleteSchematicWire(SchematicPin a, SchematicPin b)
    {
        if (a == b || _doc.Wires.Any(w => (w.PinA == a && w.PinB == b) || (w.PinA == b && w.PinB == a)))
        {
            CancelDraftWire();
            return;
        }
        var wire = new SchematicWire(a, b, ActiveWireColor, null, ActiveWireStrokeWidth);
        _doc.Wires.Add(wire);
        SelectWire(wire);
        CancelDraftWire();
        RebuildRoutes();
        SchematicModified?.Invoke();
        InvalidateVisual();
    }

    private void TriggerLinkedComponentPress(ElectricalComponent linked)
    {
        switch (linked)
        {
            case ICircuitBreaker cb:
                cb.ToggleManual();
                break;
            case SwitchComponent sw:
                sw.ToggleOrStep();
                break;
            case EmergencyStopComponent es:
                es.ToggleEngage();
                break;
            case PushButtonComponent pb:
                if (pb.ActionMode == PushButtonActionMode.Latching) pb.IsPressed = !pb.IsPressed;
                else { pb.IsPressed = true; _heldLinkedComp = pb; }
                break;
            case IlluminatedPushButtonComponent ipb:
                if (ipb.ActionMode == PushButtonActionMode.Latching) ipb.IsPressed = !ipb.IsPressed;
                else { ipb.IsPressed = true; _heldLinkedComp = ipb; }
                break;
            case LimitSwitchComponent ls:
                if (ls.ActionMode == PushButtonActionMode.Latching) ls.IsActuated = !ls.IsActuated;
                else { ls.IsActuated = true; _heldLinkedComp = ls; }
                break;
            case MicroSwitchComponent ms:
                if (ms.ActionMode == PushButtonActionMode.Latching) ms.IsActuated = !ms.IsActuated;
                else { ms.IsActuated = true; _heldLinkedComp = ms; }
                break;
            case IndustrialSensorComponent sens:
                sens.IsTargetDetected = !sens.IsTargetDetected;
                break;
            case CylinderReedSwitchComponent reed:
                reed.IsMagnetDetected = !reed.IsMagnetDetected;
                break;
            case ThermalSwitchComponent ts:
                ts.ToggleOverheat();
                break;
            case FloatSwitchComponent fs:
                fs.ToggleWaterLevel();
                break;
        }
    }

    private void ReleaseHeldLinkedComponent()
    {
        if (_heldLinkedComp is null) return;
        switch (_heldLinkedComp)
        {
            case PushButtonComponent pb: pb.IsPressed = false; break;
            case IlluminatedPushButtonComponent ipb: ipb.IsPressed = false; break;
            case LimitSwitchComponent ls: ls.IsActuated = false; break;
            case MicroSwitchComponent ms: ms.IsActuated = false; break;
        }
        _heldLinkedComp = null;
        UserInteractedInSimulation?.Invoke();
    }

    private void SelectSymbol(SchematicSymbol? sym)
    {
        _selectedSymbol = sym;
        _selectedWire = null;
        SymbolSelected?.Invoke(sym);
        SelectionChanged?.Invoke();
    }

    private void SelectWire(SchematicWire? wire)
    {
        _selectedWire = wire;
        _selectedSymbol = null;
        SymbolSelected?.Invoke(null);
        SelectionChanged?.Invoke();
    }

    public Point ScreenToCanvas(Point screenPt) =>
        new((screenPt.X - PanOffset.X) / ZoomScale, (screenPt.Y - PanOffset.Y) / ZoomScale);

    private SchematicPin? HitTestPin(Point canvasPt, bool isTouch)
    {
        double r = isTouch ? TouchPinHitRadius : MousePinHitRadius;
        double maxDist = Math.Max(r, r / Math.Clamp(ZoomScale, 0.35, 1.5));
        SchematicPin? best = null;
        double bestDist = maxDist;
        foreach (var sym in _doc.Symbols)
        {
            foreach (var pin in sym.Pins)
            {
                double d = Point.Distance(new Point(pin.CanvasX, pin.CanvasY), canvasPt);
                if (d <= bestDist) { bestDist = d; best = pin; }
            }
        }
        return best;
    }

    private SchematicSymbol? HitTestSymbol(Point canvasPt, double inflatePx)
    {
        double inf = inflatePx / Math.Clamp(ZoomScale, 0.4, 1.5);
        for (int i = _doc.Symbols.Count - 1; i >= 0; i--)
        {
            var sym = _doc.Symbols[i];
            if (sym.GetVisualBounds().ToAvalonia().Inflate(inf).Contains(canvasPt))
                return sym;
        }
        return null;
    }

    private SchematicWire? HitTestWire(Point canvasPt, double tolScreenPx)
    {
        double maxDist = tolScreenPx / Math.Clamp(ZoomScale, 0.4, 1.5);
        SchematicWire? best = null;
        double bestDist = maxDist;
        foreach (var w in _doc.Wires)
        {
            var pts = w.RoutedPoints.ToAvaloniaList();
            if (pts.Count < 2) continue;
            WireRouter.FindNearestSegmentIndex(canvasPt, pts, out Point proj);
            double d = Point.Distance(canvasPt, proj);
            if (d < bestDist) { bestDist = d; best = w; }
        }
        return best;
    }
}
