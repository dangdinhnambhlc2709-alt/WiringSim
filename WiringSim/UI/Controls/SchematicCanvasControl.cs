using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WiringSim.Models;
using WiringSim.Models.Components.Control;
using WiringSim.Models.Enums;
using WiringSim.Models.Schematic;
using WiringSim.Simulation;
using WiringSim.UI.Helpers;
using WiringSim.UI.Services;
using ThemeTokenCatalog = WiringSim.Core.Services.ThemeTokenCatalog;

namespace WiringSim.UI.Controls;

/// <summary>
/// Vùng vẽ CAD chuyên dụng cho Mạch nguyên lý chuẩn IEC 60617:
/// - Lưới chấm 20px, kéo thả ký hiệu, đi dây vuông góc tự động né cắt có cầu nhảy bán nguyệt.
/// - Chế độ Mô phỏng: đồng bộ trạng thái 2 chiều thời gian thực &amp; tác động ngược lên thiết bị gốc.
/// - Soi chéo (Cross-Probing) &amp; làm nổi bật lỗi Netlist Check trên cả 2 cửa sổ.
/// </summary>
public sealed class SchematicCanvasControl : FrameworkElement
{
    public const double GridSize = 20.0;
    private const double MinZoom = 0.35;
    private const double MaxZoom = 3.0;

    private SchematicDocument _doc = new();
    private Func<IReadOnlyList<ElectricalComponent>> _wiringComponentsProvider = static () => Array.Empty<ElectricalComponent>();

    public AppMode CurrentMode { get; private set; } = AppMode.Design;
    public WireColorPreset ActiveWireColor { get; set; } = WireColorPreset.Red_L1_DCPlus;
    public double ActiveWireStrokeWidth { get; set; } = 2.0;

    public double ZoomScale { get; private set; } = 1.0;
    public Vector PanOffset { get; private set; } = new(40, 30);

    private SchematicSymbol? _selectedSymbol;
    private SchematicSymbol? _hoveredSymbol;
    private SchematicWire? _selectedWire;
    private SchematicWire? _hoveredWire;
    private SchematicPin? _hoveredPin;

    private SchematicSymbol? _draggingSymbol;
    private Vector _dragStartOffset;

    private SchematicPin? _wireStartPin;
    private readonly List<Point> _draftWaypoints = new();
    private Point _currentCanvasMousePos;

    private bool _isPanning;
    private Point _panStartScreen;
    private Vector _panStartOffset;

    // Trạng thái giữ nút nhấn tạm thời (Momentary) khi tác động ngược từ Mạch nguyên lý
    private ElectricalComponent? _heldInteractiveComponent;

    // Trạng thái Soi chéo & Highlight lỗi Netlist
    private string? _crossProbedComponentId;
    private NetlistIssueItem? _highlightedNetlistIssue;

    private static readonly Pen WireHitPen = CreateHitPen();

    private static Pen CreateHitPen()
    {
        var p = new Pen(Brushes.Black, 12.0) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        p.Freeze();
        return p;
    }

    public SchematicDocument Document => _doc;
    public SchematicSymbol? SelectedSymbol => _selectedSymbol;
    public SchematicWire? SelectedWire => _selectedWire;
    public bool HasSelection => _selectedSymbol is not null || _selectedWire is not null;

    public event Action<string>? StatusMessageChanged;
    public event Action<double>? ZoomChanged;
    public event Action? SchematicModified;
    public event Action<SchematicSymbol?>? SymbolSelected;
    public event Action? UserInteractedInSimulation;

    public SchematicCanvasControl()
    {
        Focusable = true;
        ClipToBounds = true;
        AllowDrop = true;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
    }

    public void BindSource(SchematicDocument document, Func<IReadOnlyList<ElectricalComponent>> wiringComponentsProvider)
    {
        _doc = document;
        _wiringComponentsProvider = wiringComponentsProvider;
        _selectedSymbol = null;
        _selectedWire = null;
        _wireStartPin = null;
        _draftWaypoints.Clear();
        _highlightedNetlistIssue = null;
        WireRouter.RouteAllSchematicWires(_doc.Wires, _doc.Symbols);
        InvalidateVisual();
    }

    public void SetMode(AppMode mode)
    {
        CurrentMode = mode;
        CancelDraftWire();
        ReleaseHeldInteractive();
        if (mode == AppMode.Simulation)
        {
            _selectedSymbol = null;
            _selectedWire = null;
            SymbolSelected?.Invoke(null);
        }
        InvalidateVisual();
    }

    public void SetCrossProbedComponentId(string? componentId)
    {
        if (string.Equals(_crossProbedComponentId, componentId, StringComparison.OrdinalIgnoreCase))
            return;
        _crossProbedComponentId = componentId;
        InvalidateVisual();
    }

    public void HighlightNetlistIssue(NetlistIssueItem? issue)
    {
        _highlightedNetlistIssue = issue;
        InvalidateVisual();
    }

    public void AddSymbolAtScreenPoint(SchematicSymbolType type, Point screenPt)
    {
        if (CurrentMode != AppMode.Design) return;
        Point canvasPt = ScreenToCanvas(screenPt);
        double sx = Snap(canvasPt.X - 20);
        double sy = Snap(canvasPt.Y - 30);
        var sym = SchematicSymbolFactory.Create(type, sx, sy);

        // Tự động liên kết nhanh nếu trên mạch đi dây chỉ có duy nhất 1 thiết bị tương thích (trừ nguồn/tiếp điểm nhiều bản sao)
        var comps = _wiringComponentsProvider();
        var compatible = SchematicComponentLinkHelper.GetCompatibleComponents(type, comps);
        if (compatible.Count == 1)
        {
            var presets = SchematicComponentLinkHelper.GetPinMappingPresets(type, compatible[0]);
            if (presets.Count > 0)
                SchematicComponentLinkHelper.ApplyLink(sym, compatible[0], presets[0]);
        }

        _doc.Symbols.Add(sym);
        _selectedSymbol = sym;
        _selectedWire = null;
        SymbolSelected?.Invoke(sym);
        SchematicModified?.Invoke();
        InvalidateVisual();
    }

    public void RotateSelected(bool clockwise)
    {
        if (CurrentMode != AppMode.Design || _selectedSymbol is null) return;
        if (clockwise) _selectedSymbol.RotateCW(); else _selectedSymbol.RotateCCW();
        WireRouter.RouteAllSchematicWires(_doc.Wires, _doc.Symbols);
        SchematicModified?.Invoke();
        InvalidateVisual();
    }

    public void DeleteSelected()
    {
        if (CurrentMode != AppMode.Design) return;
        if (_selectedSymbol is not null)
        {
            var target = _selectedSymbol;
            _doc.Wires.RemoveAll(w => w.PinA.Owner == target || w.PinB.Owner == target);
            _doc.Symbols.Remove(target);
            _selectedSymbol = null;
            SymbolSelected?.Invoke(null);
            SchematicModified?.Invoke();
            InvalidateVisual();
        }
        else if (_selectedWire is not null)
        {
            _doc.Wires.Remove(_selectedWire);
            _selectedWire = null;
            SchematicModified?.Invoke();
            InvalidateVisual();
        }
    }

    public void ClearAll()
    {
        if (CurrentMode != AppMode.Design) return;
        _doc.Clear();
        _selectedSymbol = null;
        _selectedWire = null;
        _highlightedNetlistIssue = null;
        CancelDraftWire();
        SymbolSelected?.Invoke(null);
        SchematicModified?.Invoke();
        InvalidateVisual();
    }

    public void ZoomBy(double factor)
    {
        Point pivot = new(ActualWidth / 2.0, ActualHeight / 2.0);
        ApplyZoomAtScreenPoint(ZoomScale * factor, pivot);
    }

    public void ResetOrFitView()
    {
        if (_doc.Symbols.Count == 0 || ActualWidth <= 40 || ActualHeight <= 40)
        {
            ZoomScale = 1.0;
            PanOffset = new Vector(40, 30);
            ZoomChanged?.Invoke(ZoomScale);
            InvalidateVisual();
            return;
        }

        double minX = double.MaxValue, minY = double.MaxValue;
        double maxX = double.MinValue, maxY = double.MinValue;
        foreach (var sym in _doc.Symbols)
        {
            Rect r = sym.GetVisualBounds().ToWpf();
            minX = Math.Min(minX, r.Left - 24);
            minY = Math.Min(minY, r.Top - 24);
            maxX = Math.Max(maxX, r.Right + 56);
            maxY = Math.Max(maxY, r.Bottom + 24);
        }

        double contentW = Math.Max(160, maxX - minX);
        double contentH = Math.Max(140, maxY - minY);
        double pad = 36.0;
        double scale = Math.Min((ActualWidth - pad * 2) / contentW, (ActualHeight - pad * 2) / contentH);
        ZoomScale = Math.Clamp(scale, MinZoom, 1.45);
        PanOffset = new Vector(
            (ActualWidth - contentW * ZoomScale) / 2.0 - minX * ZoomScale,
            (ActualHeight - contentH * ZoomScale) / 2.0 - minY * ZoomScale);

        ZoomChanged?.Invoke(ZoomScale);
        InvalidateVisual();
    }

    // =========================================================================
    // TỌA ĐỘ, DRAG-DROP & SỰ KIỆN CHUỘT / PHÍM
    // =========================================================================

    private Point ScreenToCanvas(Point screenPt) =>
        new((screenPt.X - PanOffset.X) / ZoomScale, (screenPt.Y - PanOffset.Y) / ZoomScale);

    private static double Snap(double v) => Math.Round(v / GridSize) * GridSize;

    protected override void OnDragOver(DragEventArgs e)
    {
        base.OnDragOver(e);
        e.Effects = (CurrentMode == AppMode.Design && e.Data.GetDataPresent("WiringSim.SchematicSymbolType"))
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    protected override void OnDrop(DragEventArgs e)
    {
        base.OnDrop(e);
        if (CurrentMode == AppMode.Design &&
            e.Data.GetDataPresent("WiringSim.SchematicSymbolType") &&
            e.Data.GetData("WiringSim.SchematicSymbolType") is SchematicSymbolType symType)
        {
            AddSymbolAtScreenPoint(symType, e.GetPosition(this));
            e.Handled = true;
        }
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        double factor = e.Delta > 0 ? 1.12 : 1.0 / 1.12;
        ApplyZoomAtScreenPoint(ZoomScale * factor, e.GetPosition(this));
        e.Handled = true;
    }

    private void ApplyZoomAtScreenPoint(double newScale, Point screenPivot)
    {
        double clamped = Math.Clamp(newScale, MinZoom, MaxZoom);
        Point before = ScreenToCanvas(screenPivot);
        ZoomScale = clamped;
        PanOffset = new Vector(screenPivot.X - before.X * ZoomScale, screenPivot.Y - before.Y * ZoomScale);
        ZoomChanged?.Invoke(ZoomScale);
        InvalidateVisual();
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        Point screenPt = e.GetPosition(this);
        Point canvasPt = ScreenToCanvas(screenPt);

        if (e.ChangedButton == MouseButton.Middle)
        {
            _isPanning = true;
            _panStartScreen = screenPt;
            _panStartOffset = PanOffset;
            Cursor = Cursors.ScrollAll;
            CaptureMouse();
            e.Handled = true;
            return;
        }

        if (e.ChangedButton == MouseButton.Right)
        {
            if (_wireStartPin is not null)
            {
                CancelDraftWire();
                InvalidateVisual();
                e.Handled = true;
                return;
            }

            if (CurrentMode == AppMode.Design)
            {
                var hitSym = HitTestSymbol(canvasPt);
                if (hitSym is not null)
                {
                    _selectedSymbol = hitSym;
                    _selectedWire = null;
                    SymbolSelected?.Invoke(hitSym);
                    InvalidateVisual();
                    ShowSymbolContextMenu(hitSym);
                    e.Handled = true;
                    return;
                }

                var hitWire = HitTestWire(canvasPt);
                if (hitWire is not null)
                {
                    _selectedWire = hitWire;
                    _selectedSymbol = null;
                    SymbolSelected?.Invoke(null);
                    InvalidateVisual();
                    ShowWireContextMenu(hitWire);
                    e.Handled = true;
                    return;
                }
            }

            // Kéo chuột phải trên vùng trống để pan
            _isPanning = true;
            _panStartScreen = screenPt;
            _panStartOffset = PanOffset;
            Cursor = Cursors.ScrollAll;
            CaptureMouse();
            e.Handled = true;
            return;
        }

        if (e.ChangedButton != MouseButton.Left) return;

        // ---------------------------------------------------------------------
        // CHẾ ĐỘ MÔ PHỎNG: Tác động ngược trực tiếp vào thiết bị thật + Soi chéo
        // ---------------------------------------------------------------------
        if (CurrentMode == AppMode.Simulation)
        {
            var hitSym = HitTestSymbol(canvasPt);
            if (hitSym is not null)
            {
                SymbolSelected?.Invoke(hitSym);
                var linked = SchematicComponentLinkHelper.ResolveComponent(hitSym, _wiringComponentsProvider());
                if (linked is not null && TryTriggerSimulationInteraction(linked))
                {
                    UserInteractedInSimulation?.Invoke();
                    InvalidateVisual();
                }
            }
            else
            {
                SymbolSelected?.Invoke(null);
            }
            e.Handled = true;
            return;
        }

        // ---------------------------------------------------------------------
        // CHẾ ĐỘ THIẾT KẾ: Đi dây từ chân A -> điểm uốn -> chân B, hoặc kéo thả ký hiệu
        // ---------------------------------------------------------------------
        var hitPin = HitTestPin(canvasPt);
        if (hitPin is not null)
        {
            if (_wireStartPin is null)
            {
                _wireStartPin = hitPin;
                _draftWaypoints.Clear();
                _selectedSymbol = null;
                _selectedWire = null;
                SymbolSelected?.Invoke(null);
                StatusMessageChanged?.Invoke(LocalizationManager.Get("Str.Sch.Status.Wiring"));
            }
            else if (_wireStartPin != hitPin)
            {
                var wire = new SchematicWire(_wireStartPin, hitPin, ActiveWireColor, _draftWaypoints.FromWpfList(), ActiveWireStrokeWidth);
                _doc.Wires.Add(wire);
                WireRouter.RouteAllSchematicWires(_doc.Wires, _doc.Symbols);
                CancelDraftWire();
                SchematicModified?.Invoke();
            }
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        if (_wireStartPin is not null)
        {
            Point lastPt = _draftWaypoints.Count > 0
                ? _draftWaypoints[^1]
                : new Point(_wireStartPin.CanvasX, _wireStartPin.CanvasY);
            Point snapped = new(Snap(canvasPt.X), Snap(canvasPt.Y));
            Point ortho = Math.Abs(snapped.X - lastPt.X) >= Math.Abs(snapped.Y - lastPt.Y)
                ? new Point(snapped.X, lastPt.Y)
                : new Point(lastPt.X, snapped.Y);
            if ((ortho - lastPt).Length >= 4.0)
                _draftWaypoints.Add(ortho);
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        var sym = HitTestSymbol(canvasPt);
        if (sym is not null)
        {
            _selectedSymbol = sym;
            _selectedWire = null;
            _draggingSymbol = sym;
            _dragStartOffset = new Vector(canvasPt.X - sym.X, canvasPt.Y - sym.Y);
            CaptureMouse();
            SymbolSelected?.Invoke(sym);
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        var wireHit = HitTestWire(canvasPt);
        if (wireHit is not null)
        {
            _selectedWire = wireHit;
            _selectedSymbol = null;
            SymbolSelected?.Invoke(null);
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        _selectedSymbol = null;
        _selectedWire = null;
        SymbolSelected?.Invoke(null);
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
            PanOffset = _panStartOffset + (screenPt - _panStartScreen);
            InvalidateVisual();
            return;
        }

        if (_draggingSymbol is not null)
        {
            double nx = Snap(canvasPt.X - _dragStartOffset.X);
            double ny = Snap(canvasPt.Y - _dragStartOffset.Y);
            if (Math.Abs(nx - _draggingSymbol.X) > 0.5 || Math.Abs(ny - _draggingSymbol.Y) > 0.5)
            {
                _draggingSymbol.X = nx;
                _draggingSymbol.Y = ny;
                WireRouter.RouteAllSchematicWires(_doc.Wires, _doc.Symbols);
                InvalidateVisual();
            }
            return;
        }

        var prevPin = _hoveredPin;
        var prevSym = _hoveredSymbol;
        var prevWire = _hoveredWire;

        _hoveredPin = CurrentMode == AppMode.Design ? HitTestPin(canvasPt) : null;
        _hoveredSymbol = _hoveredPin is null ? HitTestSymbol(canvasPt) : null;
        _hoveredWire = (_hoveredPin is null && _hoveredSymbol is null) ? HitTestWire(canvasPt) : null;

        UpdateCursor();

        if (_wireStartPin is not null || prevPin != _hoveredPin || prevSym != _hoveredSymbol || prevWire != _hoveredWire)
            InvalidateVisual();
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        if (_isPanning && (e.ChangedButton == MouseButton.Middle || e.ChangedButton == MouseButton.Right))
        {
            _isPanning = false;
            ReleaseMouseCapture();
            UpdateCursor();
        }

        if (_draggingSymbol is not null && e.ChangedButton == MouseButton.Left)
        {
            _draggingSymbol = null;
            ReleaseMouseCapture();
            SchematicModified?.Invoke();
            InvalidateVisual();
        }

        if (_heldInteractiveComponent is not null && e.ChangedButton == MouseButton.Left)
        {
            ReleaseHeldInteractive();
            ReleaseMouseCapture();
        }
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _isPanning = false;
        _draggingSymbol = null;
        ReleaseHeldInteractive();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape && _wireStartPin is not null)
        {
            CancelDraftWire();
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Back && _wireStartPin is not null && _draftWaypoints.Count > 0)
        {
            _draftWaypoints.RemoveAt(_draftWaypoints.Count - 1);
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        if (CurrentMode == AppMode.Design && e.Key == Key.R && _selectedSymbol is not null)
        {
            RotateSelected(clockwise: true);
            e.Handled = true;
            return;
        }
        if (CurrentMode == AppMode.Design && e.Key == Key.Delete && HasSelection)
        {
            DeleteSelected();
            e.Handled = true;
        }
    }

    private void CancelDraftWire()
    {
        _wireStartPin = null;
        _draftWaypoints.Clear();
    }

    private bool TryTriggerSimulationInteraction(ElectricalComponent comp)
    {
        switch (comp)
        {
            case PushButtonComponent pb:
                if (pb.ActionMode == PushButtonActionMode.Latching)
                    pb.IsPressed = !pb.IsPressed;
                else
                {
                    _heldInteractiveComponent = pb;
                    pb.IsPressed = true;
                    CaptureMouse();
                }
                return true;

            case IlluminatedPushButtonComponent ipb:
                if (ipb.ActionMode == PushButtonActionMode.Latching)
                    ipb.IsPressed = !ipb.IsPressed;
                else
                {
                    _heldInteractiveComponent = ipb;
                    ipb.IsPressed = true;
                    CaptureMouse();
                }
                return true;

            case EmergencyStopComponent es:
                es.IsEngaged = !es.IsEngaged;
                return true;

            case SwitchComponent sw:
                sw.ToggleOrStep();
                return true;

            case ICircuitBreaker cb:
                cb.ToggleManual();
                return true;

            case KnifeSwitchComponent kn:
                kn.ToggleOrStep();
                return true;

            case LimitSwitchComponent ls:
                if (ls.ActionMode == PushButtonActionMode.Latching)
                    ls.IsActuated = !ls.IsActuated;
                else
                {
                    _heldInteractiveComponent = ls;
                    ls.IsActuated = true;
                    CaptureMouse();
                }
                return true;

            case MicroSwitchComponent ms:
                if (ms.ActionMode == PushButtonActionMode.Latching)
                    ms.IsActuated = !ms.IsActuated;
                else
                {
                    _heldInteractiveComponent = ms;
                    ms.IsActuated = true;
                    CaptureMouse();
                }
                return true;

            case IndustrialSensorComponent sens:
                if (sens.TriggerMode == PushButtonActionMode.Latching)
                    sens.IsTargetDetected = !sens.IsTargetDetected;
                else
                {
                    _heldInteractiveComponent = sens;
                    sens.IsTargetDetected = true;
                    CaptureMouse();
                }
                return true;

            case CylinderReedSwitchComponent reed:
                if (reed.TriggerMode == PushButtonActionMode.Latching)
                    reed.IsMagnetDetected = !reed.IsMagnetDetected;
                else
                {
                    _heldInteractiveComponent = reed;
                    reed.IsMagnetDetected = true;
                    CaptureMouse();
                }
                return true;

            case FloatSwitchComponent fl:
                fl.ToggleWaterLevel();
                return true;

            case ThermalOverloadRelayComponent rn:
                if (rn.IsTripped) rn.ManualResetAction(); else rn.TestTrip();
                return true;
        }
        return false;
    }

    private void ReleaseHeldInteractive()
    {
        if (_heldInteractiveComponent is null) return;
        bool changed = false;
        switch (_heldInteractiveComponent)
        {
            case PushButtonComponent pb when pb.ActionMode == PushButtonActionMode.Momentary:
                pb.IsPressed = false; changed = true; break;
            case IlluminatedPushButtonComponent ipb when ipb.ActionMode == PushButtonActionMode.Momentary:
                ipb.IsPressed = false; changed = true; break;
            case LimitSwitchComponent ls when ls.ActionMode == PushButtonActionMode.Momentary:
                ls.IsActuated = false; changed = true; break;
            case MicroSwitchComponent ms when ms.ActionMode == PushButtonActionMode.Momentary:
                ms.IsActuated = false; changed = true; break;
            case IndustrialSensorComponent sens when sens.TriggerMode == PushButtonActionMode.Momentary:
                sens.IsTargetDetected = false; changed = true; break;
            case CylinderReedSwitchComponent reed when reed.TriggerMode == PushButtonActionMode.Momentary:
                reed.IsMagnetDetected = false; changed = true; break;
        }
        _heldInteractiveComponent = null;
        if (changed)
        {
            UserInteractedInSimulation?.Invoke();
            InvalidateVisual();
        }
    }

    private void UpdateCursor()
    {
        if (_isPanning) { Cursor = Cursors.ScrollAll; return; }
        if (_hoveredPin is not null || _wireStartPin is not null) { Cursor = Cursors.Cross; return; }
        if (_hoveredSymbol is not null)
        {
            if (CurrentMode == AppMode.Design) { Cursor = Cursors.Hand; return; }
            var linked = SchematicComponentLinkHelper.ResolveComponent(_hoveredSymbol, _wiringComponentsProvider());
            Cursor = SchematicComponentLinkHelper.IsInteractiveSymbol(_hoveredSymbol, linked) ? Cursors.Hand : Cursors.Arrow;
            return;
        }
        Cursor = _hoveredWire is not null && CurrentMode == AppMode.Design ? Cursors.Hand : Cursors.Arrow;
    }

    // =========================================================================
    // HIT TESTING & CONTEXT MENU LIÊN KẾT THIẾT BỊ
    // =========================================================================

    private SchematicPin? HitTestPin(Point canvasPt)
    {
        const double hitR = 9.0;
        for (int i = _doc.Symbols.Count - 1; i >= 0; i--)
        {
            var sym = _doc.Symbols[i];
            foreach (var pin in sym.Pins)
            {
                double dx = canvasPt.X - pin.CanvasX;
                double dy = canvasPt.Y - pin.CanvasY;
                if (dx * dx + dy * dy <= hitR * hitR)
                    return pin;
            }
        }
        return null;
    }

    private SchematicSymbol? HitTestSymbol(Point canvasPt)
    {
        for (int i = _doc.Symbols.Count - 1; i >= 0; i--)
        {
            var sym = _doc.Symbols[i];
            Rect bounds = sym.GetVisualBounds().ToWpf();
            bounds.Inflate(sym.IsJunction ? 5 : 4, sym.IsJunction ? 5 : 4);
            if (bounds.Contains(canvasPt))
                return sym;
        }
        return null;
    }

    private SchematicWire? HitTestWire(Point canvasPt)
    {
        for (int i = _doc.Wires.Count - 1; i >= 0; i--)
        {
            var w = _doc.Wires[i];
            var geom = WireRouter.BuildSchematicWireGeometry(w);
            if (geom.StrokeContains(WireHitPen, canvasPt))
                return w;
        }
        return null;
    }

    private void ShowSymbolContextMenu(SchematicSymbol sym)
    {
        var menu = new ContextMenu();
        var comps = _wiringComponentsProvider();

        if (!sym.IsJunction)
        {
            var linkSub = new MenuItem { Header = LocalizationManager.Get("Str.Sch.Menu.LinkComponent") };
            var compatible = SchematicComponentLinkHelper.GetCompatibleComponents(sym.SymbolType, comps);

            if (compatible.Count == 0)
            {
                linkSub.Items.Add(new MenuItem
                {
                    Header = LocalizationManager.Get("Str.Sch.Menu.NoCompatible"),
                    IsEnabled = false
                });
            }
            else
            {
                foreach (var comp in compatible)
                {
                    var presets = SchematicComponentLinkHelper.GetPinMappingPresets(sym.SymbolType, comp);
                    bool isLinkedToThis = string.Equals(sym.LinkedComponentId, comp.Id, StringComparison.OrdinalIgnoreCase);

                    if (presets.Count == 1)
                    {
                        var p0 = presets[0];
                        var item = new MenuItem
                        {
                            Header = $"{comp.DisplayName}  [{p0.Label}]",
                            IsCheckable = true,
                            IsChecked = isLinkedToThis
                        };
                        item.Click += (_, _) =>
                        {
                            SchematicComponentLinkHelper.ApplyLink(sym, comp, p0);
                            SymbolSelected?.Invoke(sym);
                            SchematicModified?.Invoke();
                            InvalidateVisual();
                        };
                        linkSub.Items.Add(item);
                    }
                    else
                    {
                        var compSub = new MenuItem { Header = comp.DisplayName };
                        foreach (var pr in presets)
                        {
                            bool matchPins = isLinkedToThis && sym.Pins.All(p =>
                                pr.PinIdToTerminalId.TryGetValue(p.Id, out var tid) &&
                                string.Equals(p.LinkedTerminalId, tid, StringComparison.OrdinalIgnoreCase));
                            var pItem = new MenuItem
                            {
                                Header = pr.Label,
                                IsCheckable = true,
                                IsChecked = matchPins
                            };
                            pItem.Click += (_, _) =>
                            {
                                SchematicComponentLinkHelper.ApplyLink(sym, comp, pr);
                                SymbolSelected?.Invoke(sym);
                                SchematicModified?.Invoke();
                                InvalidateVisual();
                            };
                            compSub.Items.Add(pItem);
                        }
                        linkSub.Items.Add(compSub);
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(sym.LinkedComponentId))
            {
                linkSub.Items.Add(new Separator());
                var unlink = new MenuItem { Header = LocalizationManager.Get("Str.Sch.Menu.Unlink") };
                unlink.Click += (_, _) =>
                {
                    SchematicComponentLinkHelper.ClearLink(sym);
                    SymbolSelected?.Invoke(sym);
                    SchematicModified?.Invoke();
                    InvalidateVisual();
                };
                linkSub.Items.Add(unlink);
            }

            menu.Items.Add(linkSub);
            menu.Items.Add(new Separator());
        }

        var rotCw = new MenuItem { Header = LocalizationManager.Get("Str.Menu.RotateCW") };
        rotCw.Click += (_, _) => RotateSelected(clockwise: true);
        menu.Items.Add(rotCw);

        var rotCcw = new MenuItem { Header = LocalizationManager.Get("Str.Menu.RotateCCW") };
        rotCcw.Click += (_, _) => RotateSelected(clockwise: false);
        menu.Items.Add(rotCcw);

        menu.Items.Add(new Separator());

        var del = new MenuItem { Header = LocalizationManager.Get("Str.Menu.DeleteComp") };
        del.SetResourceReference(Control.ForegroundProperty, "DangerRedBrush");
        del.Click += (_, _) => DeleteSelected();
        menu.Items.Add(del);

        menu.IsOpen = true;
    }

    private void ShowWireContextMenu(SchematicWire wire)
    {
        var menu = new ContextMenu();
        var colorSub = new MenuItem { Header = LocalizationManager.Get("Str.Menu.WireChangeColor") };
        (WireColorPreset Preset, string Key)[] colors =
        [
            (WireColorPreset.Red_L1_DCPlus, "Str.Wire.FullRed"),
            (WireColorPreset.Yellow_L2, "Str.Wire.FullYellow"),
            (WireColorPreset.Blue_L3, "Str.Wire.FullBlue"),
            (WireColorPreset.Black_N_DCMinus, "Str.Wire.FullBlack"),
            (WireColorPreset.Green_PE, "Str.Wire.FullGreen")
        ];
        foreach (var (preset, key) in colors)
        {
            var mi = new MenuItem { Header = LocalizationManager.Get(key), IsCheckable = true, IsChecked = wire.ColorPreset == preset };
            mi.Click += (_, _) =>
            {
                wire.ColorPreset = preset;
                SchematicModified?.Invoke();
                InvalidateVisual();
            };
            colorSub.Items.Add(mi);
        }
        menu.Items.Add(colorSub);

        var reset = new MenuItem { Header = LocalizationManager.Get("Str.Menu.WireResetAuto") };
        reset.Click += (_, _) =>
        {
            wire.Waypoints.Clear();
            WireRouter.RouteAllSchematicWires(_doc.Wires, _doc.Symbols);
            SchematicModified?.Invoke();
            InvalidateVisual();
        };
        menu.Items.Add(reset);

        menu.Items.Add(new Separator());
        var del = new MenuItem { Header = LocalizationManager.Get("Str.Menu.DeleteWire") };
        del.SetResourceReference(Control.ForegroundProperty, "DangerRedBrush");
        del.Click += (_, _) => DeleteSelected();
        menu.Items.Add(del);

        menu.IsOpen = true;
    }

    // =========================================================================
    // KẾT XUẤT ĐỒ HỌA VECTOR (60 FPS, DARK / LIGHT MODE)
    // =========================================================================

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 1 || h <= 1) return;

        var theme = ThemeManager.CanvasColors;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        dc.DrawRectangle(SchematicRenderer.Solid(theme.CanvasBgHex), null, new Rect(0, 0, w, h));

        dc.PushTransform(new TranslateTransform(PanOffset.X, PanOffset.Y));
        dc.PushTransform(new ScaleTransform(ZoomScale, ZoomScale));

        // 1. Vẽ lưới kỹ thuật chấm 20px
        Point topLeft = ScreenToCanvas(new Point(0, 0));
        Point botRight = ScreenToCanvas(new Point(w, h));
        double startX = Math.Floor(topLeft.X / GridSize) * GridSize;
        double startY = Math.Floor(topLeft.Y / GridSize) * GridSize;

        var minorDot = SchematicRenderer.Solid(theme.GridDotHex);
        var majorDot = SchematicRenderer.Solid(theme.MajorGridDotHex);
        if (ZoomScale >= 0.45)
        {
            for (double gx = startX; gx <= botRight.X; gx += GridSize)
            {
                for (double gy = startY; gy <= botRight.Y; gy += GridSize)
                {
                    bool major = ((int)Math.Round(gx) % 100 == 0) && ((int)Math.Round(gy) % 100 == 0);
                    dc.DrawEllipse(major ? majorDot : minorDot, null, new Point(gx, gy), major ? 1.35 : 0.85, major ? 1.35 : 0.85);
                }
            }
        }

        // 2. Định tuyến & vẽ toàn bộ dây nguyên lý + cầu nhảy giao cắt
        var wiringComps = _wiringComponentsProvider();
        WireRouter.RouteAllSchematicWires(_doc.Wires, _doc.Symbols);
        var topology = WireRouter.AnalyzeSchematicTopology(_doc.Wires, _doc.Symbols);

        SchematicRenderer.DrawSchematicWires(
            dc,
            _doc.Wires,
            _doc.Symbols,
            wiringComps,
            topology,
            _selectedWire,
            _hoveredWire,
            CurrentMode == AppMode.Simulation,
            theme);

        // 3. Vẽ dây đang kéo dở (Draft Wire)
        if (_wireStartPin is not null)
        {
            var draftPts = new List<Point>(_draftWaypoints.Count + 2)
            {
                new(_wireStartPin.CanvasX, _wireStartPin.CanvasY)
            };
            draftPts.AddRange(_draftWaypoints);
            Point lastPt = draftPts[^1];
            Point snapped = new(Snap(_currentCanvasMousePos.X), Snap(_currentCanvasMousePos.Y));
            Point orthoEnd = Math.Abs(snapped.X - lastPt.X) >= Math.Abs(snapped.Y - lastPt.Y)
                ? new Point(snapped.X, lastPt.Y)
                : new Point(lastPt.X, snapped.Y);
            draftPts.Add(orthoEnd);

            string draftHex = ThemeTokenCatalog.GetChromeTokens(theme.IsDark)["AccentBlueBrush"];
            var draftPen = SchematicRenderer.Pen(draftHex, ActiveWireStrokeWidth, dashed: true);
            for (int i = 0; i < draftPts.Count - 1; i++)
                dc.DrawLine(draftPen, draftPts[i], draftPts[i + 1]);
        }

        // 4. Vẽ toàn bộ ký hiệu IEC 60617
        foreach (var sym in _doc.Symbols)
        {
            var linked = SchematicComponentLinkHelper.ResolveComponent(sym, wiringComps);
            bool isCross = !string.IsNullOrWhiteSpace(_crossProbedComponentId) &&
                           string.Equals(sym.LinkedComponentId, _crossProbedComponentId, StringComparison.OrdinalIgnoreCase);

            bool isNetlistHl = IsSymbolHighlightedByNetlist(sym);

            SchematicRenderer.DrawSymbol(
                dc,
                sym,
                linked,
                theme,
                isSelected: ReferenceEquals(sym, _selectedSymbol),
                isHovered: ReferenceEquals(sym, _hoveredSymbol),
                isCrossProbed: isCross,
                isNetlistHighlighted: isNetlistHl,
                isSimulating: CurrentMode == AppMode.Simulation,
                hoveredPin: _hoveredPin,
                activeWireStartPin: _wireStartPin,
                dpiScale: dpi);
        }

        // 5. Vẽ vòng tròn nhấp nháy nổi bật quanh 2 chân bị lỗi Netlist (nếu có)
        if (_highlightedNetlistIssue is not null)
        {
            DrawNetlistPinMarkers(dc, _highlightedNetlistIssue);
        }

        dc.Pop();
        dc.Pop();
    }

    private bool IsSymbolHighlightedByNetlist(SchematicSymbol sym)
    {
        if (_highlightedNetlistIssue is null || sym.IsJunction) return false;
        if (string.Equals(_highlightedNetlistIssue.SchematicSymbolId, sym.Id, StringComparison.OrdinalIgnoreCase))
            return true;
        if (!string.IsNullOrWhiteSpace(sym.LinkedComponentId))
        {
            if (string.Equals(sym.LinkedComponentId, _highlightedNetlistIssue.FromComponentId, StringComparison.OrdinalIgnoreCase) &&
                sym.Pins.Any(p => string.Equals(p.LinkedTerminalId, _highlightedNetlistIssue.FromTerminalId, StringComparison.OrdinalIgnoreCase)))
                return true;
            if (string.Equals(sym.LinkedComponentId, _highlightedNetlistIssue.ToComponentId, StringComparison.OrdinalIgnoreCase) &&
                sym.Pins.Any(p => string.Equals(p.LinkedTerminalId, _highlightedNetlistIssue.ToTerminalId, StringComparison.OrdinalIgnoreCase)))
                return true;
        }
        return false;
    }

    private void DrawNetlistPinMarkers(DrawingContext dc, NetlistIssueItem issue)
    {
        foreach (var sym in _doc.Symbols)
        {
            if (sym.IsJunction || string.IsNullOrWhiteSpace(sym.LinkedComponentId)) continue;
            foreach (var pin in sym.Pins)
            {
                bool matchFrom = string.Equals(sym.LinkedComponentId, issue.FromComponentId, StringComparison.OrdinalIgnoreCase) &&
                                 string.Equals(pin.LinkedTerminalId, issue.FromTerminalId, StringComparison.OrdinalIgnoreCase);
                bool matchTo = string.Equals(sym.LinkedComponentId, issue.ToComponentId, StringComparison.OrdinalIgnoreCase) &&
                               string.Equals(pin.LinkedTerminalId, issue.ToTerminalId, StringComparison.OrdinalIgnoreCase);
                if (matchFrom || matchTo)
                {
                    Point pt = new(pin.CanvasX, pin.CanvasY);
                    string dangerHex = ThemeTokenCatalog.GetChromeTokens(ThemeManager.CanvasColors.IsDark)["DangerRedBrush"];
                    string cleanDanger = dangerHex.TrimStart('#');
                    dc.DrawEllipse(SchematicRenderer.Glow($"#AA{cleanDanger}", $"#00{cleanDanger}"), null, pt, 12.0, 12.0);
                    dc.DrawEllipse(null, SchematicRenderer.Pen(dangerHex, 2.0), pt, 6.5, 6.5);
                }
            }
        }
    }
}
